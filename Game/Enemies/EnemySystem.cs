using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Arena;
using ConvoyArena.Convoy;
using ConvoyArena.Core;
using ConvoyArena.Data;
using ConvoyArena.Rendering;

namespace ConvoyArena.Enemies;

/// <summary>
/// 敌人对象池与 AI 行为系统：管理刷怪、受击、击飞落地结算、燃烧、自爆与酸液喷吐。
/// </summary>
public sealed class EnemySystem
{
    public const int PoolSize = 512;

    public EnemyEntity[] Enemies { get; } = new EnemyEntity[PoolSize];
    public WaveSpawner Spawner { get; } = new();
    public int ActiveCount { get; private set; }
    public int TotalKills { get; private set; }
    public int WaveKills { get; private set; }

    private readonly SpatialHashGrid _grid = new(56f);
    private readonly List<int> _separationBuffer = new(32);

    public event Action<EnemyEntity, Vector2>? OnEnemyKilled;
    public event Action<Vector2, float, float, float>? OnBoomerDetonated;
    public event Action<Vector2, Vector2, float>? OnSpitterFired;
    public event Action<Vector2, float>? OnBoomerPrimed;

    public EnemySystem()
    {
        for (int i = 0; i < PoolSize; i++)
        {
            Enemies[i] = new EnemyEntity();
        }
    }

    public void ResetNewRun()
    {
        ClearAll();
        TotalKills = 0;
        WaveKills = 0;
    }

    public void StartWave(int waveNumber)
    {
        ClearAll();
        WaveKills = 0;
        Spawner.StartWave(waveNumber);
    }

    public void ClearAll()
    {
        for (int i = 0; i < PoolSize; i++)
        {
            Enemies[i].Active = false;
        }

        ActiveCount = 0;
        _grid.Clear();
    }

    public void QueryGrid(Vector2 center, float radius, List<int> results)
    {
        _grid.Query(center, radius, results);
    }

    public int FindNearestEnemy(Vector2 origin, float maxRange)
    {
        float bestDistanceSq = maxRange * maxRange;
        int bestIndex = -1;

        for (int i = 0; i < PoolSize; i++)
        {
            EnemyEntity enemy = Enemies[i];
            if (!enemy.Active || enemy.Hp <= 0f)
            {
                continue;
            }

            float distanceSq = origin.DistanceSquaredTo(enemy.Position);
            if (distanceSq < bestDistanceSq)
            {
                bestDistanceSq = distanceSq;
                bestIndex = i;
            }
        }

        return bestIndex;
    }

    /// <summary>
    /// 对指定下标敌人施加伤害和异常状态；浮空非自爆怪在落地瞬间结算死亡。
    /// </summary>
    public bool ApplyDamage(int index, float damage, bool ignite = false, bool slow = false, Vector2 hitDir = default)
    {
        if (index < 0 || index >= PoolSize || !Enemies[index].Active)
        {
            return false;
        }

        EnemyEntity enemy = Enemies[index];
        enemy.Hp -= damage;
        enemy.HitFlashTimer = 0.09f;

        if (ignite)
        {
            enemy.BurnTimer = Mathf.Max(enemy.BurnTimer, 3.0f);
        }

        if (slow)
        {
            enemy.SlowTimer = Mathf.Max(enemy.SlowTimer, 2.2f);
        }

        if (enemy.Hp > 0f)
        {
            return false;
        }

        if (enemy.Kind == EnemyKind.Boomer && !enemy.IsPrimed)
        {
            PrimeBoomer(enemy);
            return false;
        }

        if (!enemy.IsLaunched)
        {
            KillEnemy(index, hitDir);
            return true;
        }

        return false;
    }

    public void LaunchEnemy(int index, Vector2 launchVelocity, float verticalSpeed, float spinSpeed)
    {
        if (index < 0 || index >= PoolSize || !Enemies[index].Active)
        {
            return;
        }

        EnemyEntity enemy = Enemies[index];
        enemy.IsLaunched = true;
        enemy.Velocity = launchVelocity;
        enemy.SpinSpeed = spinSpeed;
        enemy.VelZ = Mathf.Max(enemy.VelZ, verticalSpeed);
        enemy.JumpZ = Mathf.Max(enemy.JumpZ, 2f);
    }

    public void PrimeBoomer(EnemyEntity enemy)
    {
        if (!enemy.Active || enemy.Kind != EnemyKind.Boomer || enemy.IsPrimed)
        {
            return;
        }

        enemy.IsPrimed = true;
        enemy.HitFlashTimer = 0.14f;
        enemy.FuseTimer = enemy.Spec.SpecialCooldown > 0f ? enemy.Spec.SpecialCooldown : 0.58f;
        OnBoomerPrimed?.Invoke(enemy.Position, enemy.Spec.SpecialRadius);
    }

    /// <summary>
    /// 推进波次刷怪、更新全部活跃敌人并重建空间哈希表。
    /// </summary>
    public void Update(ConvoyController convoy, ArenaBounds arena, GroundDecalLayer decals, float deltaTime)
    {
        RebuildGridAndCount();
        SpawnWaveEnemies(convoy, arena, deltaTime);

        for (int i = 0; i < PoolSize; i++)
        {
            EnemyEntity enemy = Enemies[i];
            if (!enemy.Active)
            {
                continue;
            }

            UpdateSingleEnemy(i, enemy, convoy, arena, decals, deltaTime);
        }

        RebuildGridAndCount();
    }

    private void SpawnWaveEnemies(ConvoyController convoy, ArenaBounds arena, float deltaTime)
    {
        int spawnCount = Spawner.StepAndComputeSpawnCount(ActiveCount, deltaTime);
        int waveNumber = Spawner.CurrentWave.WaveNumber;

        for (int s = 0; s < spawnCount; s++)
        {
            EnemyKind kind = WaveConfig.PickEnemyKind(waveNumber, GD.Randf());
            Vector2 spawnPos = arena.SamplePerimeterSpawn(convoy.LeadPosition, 270f);

            if (SpawnEnemy(kind, spawnPos))
            {
                ActiveCount++;
            }
        }
    }

    private void UpdateSingleEnemy(
        int index,
        EnemyEntity enemy,
        ConvoyController convoy,
        ArenaBounds arena,
        GroundDecalLayer decals,
        float deltaTime)
    {
        enemy.IsWalking = false;
        TickStatusTimers(enemy, deltaTime);

        if (ApplyBurnDamageOverTime(index, enemy, deltaTime))
        {
            return;
        }

        if (enemy.Kind == EnemyKind.Boomer && enemy.IsPrimed)
        {
            enemy.FuseTimer -= deltaTime;
            if (enemy.FuseTimer <= 0f)
            {
                DetonateBoomer(index);
                return;
            }
        }

        if (enemy.IsLaunched)
        {
            UpdateLaunchedEnemy(index, enemy, arena, decals, deltaTime);
            return;
        }

        ConvoyUnit? target = convoy.FindNearestAlive(enemy.Position, out float bestDistanceSq);
        if (target == null)
        {
            return;
        }

        if (enemy.Kind == EnemyKind.Boomer && enemy.IsPrimed)
        {
            enemy.Velocity *= Mathf.Exp(-8.5f * deltaTime);
            enemy.Position = arena.ClampPoint(enemy.Position + enemy.Velocity * deltaTime, enemy.Radius);
            return;
        }

        if (enemy.Kind == EnemyKind.Boomer && bestDistanceSq <= 42f * 42f)
        {
            PrimeBoomer(enemy);
            return;
        }

        if (enemy.Kind == EnemyKind.Spitter)
        {
            UpdateSpitter(enemy, target, bestDistanceSq, arena, deltaTime);
            return;
        }

        UpdateChasingEnemy(index, enemy, target, arena, deltaTime);
    }

    private static void TickStatusTimers(EnemyEntity enemy, float deltaTime)
    {
        enemy.HitFlashTimer = Mathf.Max(0f, enemy.HitFlashTimer - deltaTime);
        enemy.SlowTimer = Mathf.Max(0f, enemy.SlowTimer - deltaTime);
        enemy.DamageCooldown = Mathf.Max(0f, enemy.DamageCooldown - deltaTime);
    }

    private bool ApplyBurnDamageOverTime(int index, EnemyEntity enemy, float deltaTime)
    {
        if (enemy.BurnTimer <= 0f)
        {
            return false;
        }

        enemy.BurnTimer -= deltaTime;
        enemy.Hp -= 24f * deltaTime;

        if (enemy.Hp > 0f)
        {
            return false;
        }

        if (enemy.Kind == EnemyKind.Boomer)
        {
            PrimeBoomer(enemy);
            return false;
        }

        if (!enemy.IsLaunched)
        {
            KillEnemy(index, enemy.Velocity);
            return true;
        }

        return false;
    }

    private void UpdateLaunchedEnemy(
        int index,
        EnemyEntity enemy,
        ArenaBounds arena,
        GroundDecalLayer decals,
        float deltaTime)
    {
        enemy.Position = arena.ClampPoint(enemy.Position + enemy.Velocity * deltaTime, enemy.Radius);
        enemy.Velocity *= Mathf.Exp(-2.3f * deltaTime);
        enemy.Angle += enemy.SpinSpeed * deltaTime;
        enemy.VelZ -= 460f * deltaTime;
        enemy.JumpZ += enemy.VelZ * deltaTime;

        if (enemy.JumpZ > 0f)
        {
            return;
        }

        enemy.JumpZ = 0f;
        enemy.VelZ = 0f;
        enemy.IsLaunched = false;

        if (enemy.Kind == EnemyKind.Boomer && enemy.IsPrimed)
        {
            enemy.FuseTimer = Mathf.Min(enemy.FuseTimer, 0.10f);
        }
        else if (enemy.Hp <= 0f)
        {
            KillEnemy(index, enemy.Velocity);
        }
        else
        {
            decals.AddSplat(enemy.Position, 4.5f, new Color(0.28f, 0.42f, 0.16f, 0.36f), 10f);
        }
    }

    private void UpdateChasingEnemy(
        int index,
        EnemyEntity enemy,
        ConvoyUnit target,
        ArenaBounds arena,
        float deltaTime)
    {
        Vector2 toTarget = target.Position - enemy.Position;
        Vector2 moveDir = Vector2.Zero;

        if (toTarget.LengthSquared() > 4f)
        {
            moveDir = toTarget.Normalized();
            float speedMul = enemy.SlowTimer > 0f ? 0.42f : 1f;
            Vector2 desiredVelocity = moveDir * (enemy.MoveSpeed * speedMul);

            enemy.Velocity = enemy.Velocity.Lerp(desiredVelocity, 6f * deltaTime);
            enemy.Angle = Mathf.LerpAngle(enemy.Angle, moveDir.Angle(), 8f * deltaTime);
        }

        Vector2 separation = ComputeSeparationForce(index, enemy);
        Vector2 stepVelocity = enemy.Velocity + separation;

        enemy.Position = arena.ClampPoint(enemy.Position + stepVelocity * deltaTime, enemy.Radius);

        float forwardWalkSpeed = Mathf.Min(enemy.Velocity.Dot(moveDir), stepVelocity.Dot(moveDir));
        if (forwardWalkSpeed > 2f)
        {
            enemy.IsWalking = true;
            enemy.WalkDistance += forwardWalkSpeed * deltaTime;
        }
    }

    private Vector2 ComputeSeparationForce(int selfIndex, EnemyEntity self)
    {
        _grid.Query(self.Position, self.Radius * 2.1f, _separationBuffer);

        Vector2 separation = Vector2.Zero;
        int checkedNeighbors = 0;

        for (int q = 0; q < _separationBuffer.Count && checkedNeighbors < 4; q++)
        {
            int otherIndex = _separationBuffer[q];
            if (otherIndex == selfIndex)
            {
                continue;
            }

            EnemyEntity other = Enemies[otherIndex];
            if (!other.Active || other.IsLaunched)
            {
                continue;
            }

            Vector2 offset = self.Position - other.Position;
            float minDistance = self.Radius + other.Radius;
            float distanceSq = offset.LengthSquared();

            if (distanceSq > 0.01f && distanceSq < minDistance * minDistance)
            {
                float distance = Mathf.Sqrt(distanceSq);
                Vector2 pushDir = offset / distance;
                separation += pushDir * ((minDistance - distance) * 4.5f);
                checkedNeighbors++;
            }
        }

        return separation;
    }

    private void UpdateSpitter(EnemyEntity enemy, ConvoyUnit target, float bestDistanceSq, ArenaBounds arena, float deltaTime)
    {
        float distance = Mathf.Sqrt(bestDistanceSq);
        float speed = enemy.MoveSpeed * (enemy.SlowTimer > 0f ? 0.42f : 1f);
        Vector2 toTargetDir = distance > 1f ? (target.Position - enemy.Position) / distance : Vector2.Right;

        // 酸液喷吐怪保持中距离风筝走位：太远上前、太近后撤、射程内横向绕行。
        Vector2 desiredVelocity;
        if (distance > 225f)
        {
            desiredVelocity = toTargetDir * speed;
        }
        else if (distance < 115f)
        {
            desiredVelocity = -toTargetDir * (speed * 0.78f);
        }
        else
        {
            var strafeDir = new Vector2(-toTargetDir.Y, toTargetDir.X);
            desiredVelocity = strafeDir * (enemy.StrafeSign * speed * 0.65f);
        }

        enemy.Velocity = enemy.Velocity.Lerp(desiredVelocity, 5.5f * deltaTime);
        enemy.Angle = Mathf.LerpAngle(enemy.Angle, toTargetDir.Angle(), 9f * deltaTime);
        enemy.Position = arena.ClampPoint(enemy.Position + enemy.Velocity * deltaTime, enemy.Radius);

        enemy.ActionTimer -= deltaTime;
        if (enemy.ActionTimer <= 0f && distance <= 270f)
        {
            enemy.ActionTimer = enemy.Spec.SpecialCooldown * (float)GD.RandRange(0.85, 1.25);

            Vector2 scatter = Vector2.FromAngle(GD.Randf() * Mathf.Tau) * 14f;
            Vector2 predictedTarget = arena.ClampPoint(target.Position + target.Velocity * 0.48f + scatter, 32f);
            OnSpitterFired?.Invoke(enemy.Position, predictedTarget, enemy.Spec.SpecialDamage);
        }
    }

    private bool SpawnEnemy(EnemyKind kind, Vector2 position)
    {
        EnemySpec spec = EnemyCatalog.Get(kind);
        for (int i = 0; i < PoolSize; i++)
        {
            if (!Enemies[i].Active)
            {
                Enemies[i].Reset(spec, position);
                return true;
            }
        }

        return false;
    }

    private void KillEnemy(int index, Vector2 killDir)
    {
        EnemyEntity enemy = Enemies[index];
        if (!enemy.Active)
        {
            return;
        }

        enemy.Active = false;
        enemy.IsPrimed = false;
        TotalKills++;
        WaveKills++;
        OnEnemyKilled?.Invoke(enemy, killDir);
    }

    private void DetonateBoomer(int index)
    {
        EnemyEntity enemy = Enemies[index];
        if (!enemy.Active)
        {
            return;
        }

        Vector2 position = enemy.Position;
        float explosionRadius = enemy.Spec.SpecialRadius > 0f ? enemy.Spec.SpecialRadius : 70f;
        float convoyDamage = enemy.Spec.SpecialDamage > 0f ? enemy.Spec.SpecialDamage : 20f;

        KillEnemy(index, Vector2.Zero);
        OnBoomerDetonated?.Invoke(position, explosionRadius, 68f, convoyDamage);
    }

    private void RebuildGridAndCount()
    {
        _grid.Clear();
        int count = 0;

        for (int i = 0; i < PoolSize; i++)
        {
            if (Enemies[i].Active)
            {
                count++;
                _grid.Insert(i, Enemies[i].Position);
            }
        }

        ActiveCount = count;
    }
}
