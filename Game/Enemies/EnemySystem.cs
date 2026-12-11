using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Arena;
using ConvoyArena.Convoy;
using ConvoyArena.Core;
using ConvoyArena.Data;
using ConvoyArena.Enemies.Boss;
using ConvoyArena.Rendering;

namespace ConvoyArena.Enemies;

/// <summary>
/// 敌人对象池与 AI 行为系统：管理刷怪、受击、击飞落地结算、燃烧、自爆、酸液喷吐与冲锋者突袭。
/// </summary>
public sealed class EnemySystem
{
    public const int PoolSize = 512;

    public EnemyEntity[] Enemies { get; } = new EnemyEntity[PoolSize];
    public WaveSpawner Spawner { get; } = new();
    public const int BossIndex = PoolSize - 1;
    public EnemyEntity? ActiveBoss => Enemies[BossIndex].Active ? Enemies[BossIndex] : null;

    public EnemyEntity SpawnBoss(EnemyKind kind, ConvoyController convoy, ArenaBounds arena)
    {
        EnemyEntity boss = Enemies[BossIndex];
        boss.Reset(EnemyCatalog.Get(kind), BossController.FindSpawn(convoy, arena));
        boss.Angle = (convoy.LeadPosition - boss.Position).Angle();
        return boss;
    }

    public int ActiveCount { get; private set; }
    public int TotalKills { get; private set; }
    public int WaveKills { get; private set; }

    private readonly SpatialHashGrid _grid = new(56f);
    private readonly List<int> _separationBuffer = new(32);
    // 冲锋者从开始蓄力到结束冲锋期间占用一个攻击令牌。
    private readonly HashSet<int> _chargerAttackTokens = new(GameConfig.ChargerMaxSimultaneousActive);

    public event Action<EnemyEntity, Vector2>? OnEnemyKilled;
    public event Action<Vector2, float, float, float>? OnBoomerDetonated;
    public event Action<Vector2, Vector2, float>? OnSpitterFired;
    public event Action<Vector2, float>? OnBoomerPrimed;
    public event Action<Vector2, float>? OnBoomerFuseVent;
    public event Action<Vector2, Vector2>? OnChargerWindupStarted;
    public event Action<Vector2, Vector2>? OnChargerDashStarted;
    public event Action<Vector2, Vector2>? OnChargerDashTrail;
    public event Action<Vector2, Vector2>? OnChargerWallCrashed;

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
        _chargerAttackTokens.Clear();
        _grid.Clear();
    }

    public void QueryGrid(Vector2 center, float radius, List<int> results)
    {
        EnemyEntity? boss = ActiveBoss;
        // 保留普通敌人的网格查询范围，单独补入体型扩大后可命中的首领。
        _grid.Query(center, radius + (boss != null ? BossDefinition.BaseCollisionRadius : 0f), results);
        if (boss != null) AppendBossWithinReach(boss, center, radius, results);
    }

    private static void AppendBossWithinReach(EnemyEntity boss, Vector2 center, float radius, List<int> results)
    {
        float bossReach = radius + boss.Radius;
        if (center.DistanceSquaredTo(boss.Position) <= bossReach * bossReach && !results.Contains(BossIndex))
        {
            results.Add(BossIndex);
        }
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
        if (enemy.Kind == EnemyKind.SiegeBeast) return;

        enemy.IsLaunched = true;
        enemy.KnockbackStaggerTimer = 0f;
        enemy.Velocity = launchVelocity;
        enemy.SpinSpeed = spinSpeed;
        enemy.VelZ = Mathf.Max(enemy.VelZ, verticalSpeed);
        enemy.JumpZ = Mathf.Max(enemy.JumpZ, 2f);

        if (enemy.Kind == EnemyKind.Charger)
        {
            _chargerAttackTokens.Remove(index);
            enemy.ChargeState = ChargerState.Approaching;
            enemy.ChargeTimer = 0f;
            enemy.ChargeDuration = 0f;
            enemy.ChargeHitWall = false;
            enemy.ActionTimer = Mathf.Max(enemy.ActionTimer, 1.15f);
        }
    }

    /// <summary>
    /// 对敌人施加贴地击退冲量与短暂硬直，不产生高空浮空。
    /// </summary>
    public void ApplyKnockback(int index, Vector2 knockbackVelocity, float staggerDuration = 0.26f)
    {
        if (index < 0 || index >= PoolSize || !Enemies[index].Active)
        {
            return;
        }

        EnemyEntity enemy = Enemies[index];
        if (enemy.Kind == EnemyKind.SiegeBeast) return;

        if (enemy.IsChargingActive)
        {
            // 冲锋者进入高速直线冲锋时具备霸体，仅触发受击闪白，不被击退打断路线。
            enemy.HitFlashTimer = Mathf.Max(enemy.HitFlashTimer, 0.10f);
            return;
        }

        if (enemy.IsChargerWindingUp)
        {
            _chargerAttackTokens.Remove(index);
            enemy.ChargeState = ChargerState.Approaching;
            enemy.ChargeTimer = 0f;
            enemy.ChargeDuration = 0f;
            enemy.ChargeHitWall = false;
            enemy.ActionTimer = Mathf.Max(enemy.ActionTimer, 1.35f);
        }

        if (enemy.IsLaunched)
        {
            enemy.Velocity += knockbackVelocity * 0.35f;
            return;
        }

        enemy.Velocity = knockbackVelocity;
        enemy.KnockbackStaggerTimer = Mathf.Max(enemy.KnockbackStaggerTimer, staggerDuration);
        enemy.HitFlashTimer = Mathf.Max(enemy.HitFlashTimer, 0.14f);
    }

    /// <summary>
    /// 当冲锋者在高速冲锋途中撞击车队单位时结束本次冲锋并反弹进入硬直恢复期。
    /// </summary>
    public void InterruptChargeOnImpact(int index, Vector2 reboundVelocity, float recoveryDuration)
    {
        if (index < 0 || index >= PoolSize || !Enemies[index].Active)
        {
            return;
        }

        EnemyEntity enemy = Enemies[index];
        _chargerAttackTokens.Remove(index);
        enemy.ChargeState = ChargerState.Recovering;
        enemy.ChargeDuration = recoveryDuration;
        enemy.ChargeTimer = recoveryDuration;
        enemy.ChargeHitWall = false;
        enemy.Velocity = reboundVelocity;
        enemy.DamageCooldown = 0.75f;
        enemy.ActionTimer = enemy.Spec.SpecialCooldown * (float)GD.RandRange(0.90, 1.20);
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
        enemy.FuseVentTimer = 0.06f;
        OnBoomerPrimed?.Invoke(enemy.Position, enemy.Spec.SpecialRadius);
    }

    /// <summary>
    /// 推进波次刷怪、更新全部活跃敌人并重建空间哈希表。
    /// </summary>
    public void Update(ConvoyController convoy, ArenaBounds arena, GroundDecalLayer decals, float deltaTime, bool suppressSpawning = false)
    {
        RebuildGridAndCount();
        if (!suppressSpawning)
        {
            SpawnWaveEnemies(convoy, arena, deltaTime);
        }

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
        bool bossAlive = ActiveBoss != null;
        int spawnCount = Spawner.StepAndComputeSpawnCount(ActiveCount - (bossAlive ? 1 : 0), deltaTime, bossAlive);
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

        if (enemy.Kind == EnemyKind.SiegeBeast) return;

        if (enemy.Kind == EnemyKind.Boomer && enemy.IsPrimed)
        {
            enemy.FuseTimer -= deltaTime;
            if (enemy.FuseTimer <= 0f)
            {
                DetonateBoomer(index);
                return;
            }

            enemy.FuseVentTimer -= deltaTime;
            if (enemy.FuseVentTimer <= 0f)
            {
                float fuseDuration = enemy.Spec.SpecialCooldown > 0.05f ? enemy.Spec.SpecialCooldown : 0.58f;
                float fuseProgress = 1f - Mathf.Clamp(enemy.FuseTimer / fuseDuration, 0f, 1f);
                enemy.FuseVentTimer = Mathf.Lerp(0.11f, 0.055f, fuseProgress);
                OnBoomerFuseVent?.Invoke(enemy.Position + new Vector2(0f, -enemy.JumpZ), fuseProgress);
            }
        }

        if (enemy.IsLaunched)
        {
            UpdateLaunchedEnemy(index, enemy, arena, decals, deltaTime);
            return;
        }

        if (enemy.KnockbackStaggerTimer > 0f)
        {
            UpdateKnockedBackEnemy(enemy, arena, decals, deltaTime);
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

        if (enemy.Kind == EnemyKind.Charger)
        {
            UpdateCharger(index, enemy, target, bestDistanceSq, arena, decals, deltaTime);
            return;
        }

        UpdateChasingEnemy(index, enemy, target, arena, deltaTime);
    }

    private static void TickStatusTimers(EnemyEntity enemy, float deltaTime)
    {
        enemy.HitFlashTimer = Mathf.Max(0f, enemy.HitFlashTimer - deltaTime);
        enemy.SlowTimer = Mathf.Max(0f, enemy.SlowTimer - deltaTime);
        enemy.DamageCooldown = Mathf.Max(0f, enemy.DamageCooldown - deltaTime);
        enemy.KnockbackStaggerTimer = Mathf.Max(0f, enemy.KnockbackStaggerTimer - deltaTime);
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

    private static void UpdateKnockedBackEnemy(
        EnemyEntity enemy,
        ArenaBounds arena,
        GroundDecalLayer decals,
        float deltaTime)
    {
        Vector2 prevPos = enemy.Position;
        enemy.Position = arena.ClampPoint(enemy.Position + enemy.Velocity * deltaTime, enemy.Radius);
        enemy.Velocity *= Mathf.Exp(-9.5f * deltaTime);

        if (enemy.Velocity.LengthSquared() > 9500f && prevPos.DistanceSquaredTo(enemy.Position) > 4f)
        {
            decals.AddTireTrack(prevPos, enemy.Position, isDrifting: true, isNitroActive: false);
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
        if (ActiveBoss is { } boss)
            AppendBossWithinReach(boss, self.Position, self.Radius, _separationBuffer);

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

    private void UpdateCharger(
        int index,
        EnemyEntity enemy,
        ConvoyUnit target,
        float bestDistanceSq,
        ArenaBounds arena,
        GroundDecalLayer decals,
        float deltaTime)
    {
        switch (enemy.ChargeState)
        {
            case ChargerState.Approaching:
            {
                enemy.ActionTimer = Mathf.Max(0f, enemy.ActionTimer - deltaTime);
                UpdateChasingEnemy(index, enemy, target, arena, deltaTime);

                float triggerRange = GameConfig.ChargerTriggerRange;
                if (enemy.ActionTimer > 0f || bestDistanceSq > triggerRange * triggerRange)
                {
                    return;
                }

                if (_chargerAttackTokens.Count >= GameConfig.ChargerMaxSimultaneousActive)
                {
                    enemy.ActionTimer = 0.45f;
                    return;
                }

                Vector2 aimPoint = ComputeChargerAimPoint(enemy.Position, target, arena);
                Vector2 toAim = aimPoint - enemy.Position;
                Vector2 dir = toAim.LengthSquared() > 1f
                    ? toAim.Normalized()
                    : Vector2.FromAngle(enemy.Angle);

                float dashDistance = GetChargerDashDistance(enemy);
                Vector2 projectedEnd = arena.RaycastSegmentToBounds(enemy.Position, dir, dashDistance, enemy.Radius);
                if (enemy.Position.DistanceSquaredTo(projectedEnd) < 55f * 55f)
                {
                    enemy.ActionTimer = 0.35f;
                    return;
                }

                _chargerAttackTokens.Add(index);
                enemy.ChargeState = ChargerState.Windup;
                enemy.ChargeDuration = GameConfig.ChargerWindupSec;
                enemy.ChargeTimer = GameConfig.ChargerWindupSec;
                enemy.ChargeDir = dir;
                enemy.ChargeStartPos = enemy.Position;
                enemy.ChargeEndPos = projectedEnd;
                enemy.ChargeTrailTimer = 0f;
                enemy.ChargeHitWall = false;
                enemy.Angle = dir.Angle();

                OnChargerWindupStarted?.Invoke(enemy.Position, dir);
                break;
            }

            case ChargerState.Windup:
            {
                enemy.ChargeTimer -= deltaTime;
                float progress = enemy.ChargerWindupProgress;

                // 蓄力前段微调追踪目标，后段彻底锁定直线路径，确保玩家有清晰的转向躲避窗口。
                if (progress < GameConfig.ChargerTrackLockRatio)
                {
                    Vector2 aimPoint = ComputeChargerAimPoint(enemy.Position, target, arena);
                    Vector2 toAim = aimPoint - enemy.Position;
                    if (toAim.LengthSquared() > 4f)
                    {
                        float nextAngle = Mathf.LerpAngle(enemy.ChargeDir.Angle(), toAim.Angle(), 9.5f * deltaTime);
                        enemy.ChargeDir = Vector2.FromAngle(nextAngle);
                    }
                }

                enemy.Angle = enemy.ChargeDir.Angle();
                enemy.Velocity *= Mathf.Exp(-12f * deltaTime);

                Vector2 coilBack = progress is > 0.22f and < 0.84f
                    ? -enemy.ChargeDir * (14f * deltaTime)
                    : Vector2.Zero;
                enemy.Position = arena.ClampPoint(enemy.Position + enemy.Velocity * deltaTime + coilBack, enemy.Radius);
                enemy.ChargeStartPos = enemy.Position;
                enemy.ChargeEndPos = arena.RaycastSegmentToBounds(
                    enemy.Position,
                    enemy.ChargeDir,
                    GetChargerDashDistance(enemy),
                    enemy.Radius);

                if (enemy.ChargeTimer > 0f)
                {
                    return;
                }

                float dashDistance = GetChargerDashDistance(enemy);
                float slowMul = enemy.SlowTimer > 0f ? 0.78f : 1f;
                float dashSpeed = GameConfig.ChargerDashSpeed * slowMul;
                float dashDuration = dashDistance / Mathf.Max(120f, dashSpeed);

                enemy.ChargeState = ChargerState.Charging;
                enemy.ChargeDuration = dashDuration;
                enemy.ChargeTimer = dashDuration;
                enemy.ChargeStartPos = enemy.Position;
                enemy.ChargeEndPos = arena.RaycastSegmentToBounds(enemy.Position, enemy.ChargeDir, dashDistance, enemy.Radius);
                enemy.ChargeTrailTimer = 0f;
                enemy.ChargeHitWall = false;
                enemy.Velocity = enemy.ChargeDir * dashSpeed;

                OnChargerDashStarted?.Invoke(enemy.Position, enemy.ChargeDir);
                break;
            }

            case ChargerState.Charging:
            {
                enemy.ChargeTimer -= deltaTime;
                float slowMul = enemy.SlowTimer > 0f ? 0.78f : 1f;
                float dashSpeed = GameConfig.ChargerDashSpeed * slowMul;
                enemy.Velocity = enemy.ChargeDir * dashSpeed;
                enemy.Angle = enemy.ChargeDir.Angle();

                Vector2 prevPos = enemy.Position;
                Vector2 nextPos = prevPos + enemy.Velocity * deltaTime;
                bool hitWall = arena.TryResolveWallHit(nextPos, enemy.Radius, out Vector2 clampedPos, out Vector2 wallNormals);
                enemy.Position = clampedPos;

                float movedDist = prevPos.DistanceTo(clampedPos);
                if (movedDist > 0.2f)
                {
                    enemy.IsWalking = true;
                    enemy.WalkDistance += movedDist * 1.35f;

                    Vector2 sideOffset = enemy.ChargeDir.Orthogonal() * 4.2f;
                    decals.AddTireTrack(prevPos - sideOffset, clampedPos - sideOffset, isDrifting: true, isNitroActive: false);
                    decals.AddTireTrack(prevPos + sideOffset, clampedPos + sideOffset, isDrifting: true, isNitroActive: false);
                }

                enemy.ChargeTrailTimer -= deltaTime;
                if (enemy.ChargeTrailTimer <= 0f)
                {
                    enemy.ChargeTrailTimer = 0.042f;
                    OnChargerDashTrail?.Invoke(enemy.Position - enemy.ChargeDir * (enemy.Radius * 0.65f), enemy.ChargeDir);
                }

                if (hitWall)
                {
                    Vector2 inwardNormal = wallNormals.LengthSquared() > 0.01f
                        ? wallNormals.Normalized()
                        : -enemy.ChargeDir;

                    _chargerAttackTokens.Remove(index);
                    enemy.ChargeState = ChargerState.Recovering;
                    enemy.ChargeDuration = GameConfig.ChargerWallStunSec;
                    enemy.ChargeTimer = GameConfig.ChargerWallStunSec;
                    enemy.ChargeHitWall = true;
                    enemy.Velocity = inwardNormal * 88f;
                    enemy.ActionTimer = enemy.Spec.SpecialCooldown * (float)GD.RandRange(0.95, 1.25);

                    decals.AddCrater(enemy.Position, 16f, maxAge: 12f);
                    OnChargerWallCrashed?.Invoke(enemy.Position, inwardNormal);
                    return;
                }

                if (enemy.ChargeTimer <= 0f)
                {
                    _chargerAttackTokens.Remove(index);
                    enemy.ChargeState = ChargerState.Recovering;
                    enemy.ChargeDuration = GameConfig.ChargerRecoverySec;
                    enemy.ChargeTimer = GameConfig.ChargerRecoverySec;
                    enemy.ChargeHitWall = false;
                    enemy.Velocity *= 0.68f;
                    enemy.ActionTimer = enemy.Spec.SpecialCooldown * (float)GD.RandRange(0.85, 1.15);
                }
                break;
            }

            case ChargerState.Recovering:
            {
                enemy.ChargeTimer -= deltaTime;
                Vector2 prevPos = enemy.Position;
                enemy.Velocity *= Mathf.Exp(-6.8f * deltaTime);
                enemy.Position = arena.ClampPoint(enemy.Position + enemy.Velocity * deltaTime, enemy.Radius);

                if (enemy.Velocity.LengthSquared() > 4500f && prevPos.DistanceSquaredTo(enemy.Position) > 2f)
                {
                    decals.AddTireTrack(prevPos, enemy.Position, isDrifting: true, isNitroActive: false);
                }

                if (enemy.ChargeTimer <= 0f)
                {
                    enemy.ChargeState = ChargerState.Approaching;
                    enemy.ChargeHitWall = false;
                }
                break;
            }
        }
    }

    private static float GetChargerDashDistance(EnemyEntity enemy)
    {
        return enemy.Spec.SpecialRadius > 10f ? enemy.Spec.SpecialRadius : GameConfig.ChargerDashDistance;
    }

    private static Vector2 ComputeChargerAimPoint(Vector2 chargerPos, ConvoyUnit target, ArenaBounds arena)
    {
        float distance = chargerPos.DistanceTo(target.Position);
        float leadTime = Mathf.Clamp(distance / 750f, 0.08f, 0.24f);
        Vector2 leadOffset = (target.Velocity * leadTime).LimitLength(42f);
        return arena.ClampPoint(target.Position + leadOffset, 18f);
    }

    public bool SpawnEnemy(EnemyKind kind, Vector2 position, bool required = false)
    {
        EnemySpec spec = EnemyCatalog.Get(kind);
        for (int i = 0; i < BossIndex; i++)
        {
            if (!Enemies[i].Active)
            {
                Enemies[i].Reset(spec, position);
                Enemies[i].RequiredForWave = required;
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
        _chargerAttackTokens.Remove(index);
        enemy.ChargeState = ChargerState.Approaching;
        enemy.ChargeTimer = 0f;
        enemy.ChargeHitWall = false;
        TotalKills++;
        WaveKills++;
        if (enemy.RequiredForWave) Spawner.CompleteObjective();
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
