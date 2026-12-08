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
/// Pre-allocated zombie pool, spatial hash queries, 3-parameter WaveSpawner driver,
/// crowd separation, airborne launch physics, and Boomer/Spitter behaviors.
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
    private readonly List<int> _sepBuf = new(32);

    public event Action<EnemyEntity, Vector2>? OnEnemyKilled;
    public event Action<Vector2, float, float, float>? OnBoomerDetonated; // pos, radius, enemyDmg, convoyDmg
    public event Action<Vector2, Vector2, float>? OnSpitterFired;         // origin, targetPos, damage
    public event Action<Vector2, float>? OnBoomerPrimed;                  // pos, radius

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
        => _grid.Query(center, radius, results);

    public int FindNearestEnemy(Vector2 origin, float maxRange)
    {
        float bestD2 = maxRange * maxRange;
        int bestIdx = -1;

        for (int i = 0; i < PoolSize; i++)
        {
            var e = Enemies[i];
            if (!e.Active || e.Hp <= 0f) continue;
            float d2 = origin.DistanceSquaredTo(e.Position);
            if (d2 < bestD2)
            {
                bestD2 = d2;
                bestIdx = i;
            }
        }
        return bestIdx;
    }

    public bool ApplyDamage(int idx, float dmg, bool ignite = false, bool slow = false, Vector2 hitDir = default)
    {
        if (idx < 0 || idx >= PoolSize) return false;
        var e = Enemies[idx];
        if (!e.Active) return false;

        e.Hp -= dmg;
        e.HitFlashTimer = 0.09f;
        if (ignite) e.BurnTimer = Mathf.Max(e.BurnTimer, 3.0f);
        if (slow) e.SlowTimer = Mathf.Max(e.SlowTimer, 2.2f);

        if (e.Hp <= 0f)
        {
            if (e.Kind == EnemyKind.Boomer && !e.IsPrimed)
            {
                PrimeBoomer(e);
                return false;
            }
            if (!e.IsLaunched)
            {
                KillEnemy(idx, hitDir);
                return true;
            }
        }

        return false;
    }

    public void LaunchEnemy(int idx, Vector2 launchVel, float velZ, float spinSpeed)
    {
        if (idx < 0 || idx >= PoolSize) return;
        var e = Enemies[idx];
        if (!e.Active) return;

        e.IsLaunched = true;
        e.Velocity = launchVel;
        e.VelZ = Mathf.Max(e.VelZ, velZ);
        e.JumpZ = Mathf.Max(e.JumpZ, 2f);
        e.SpinSpeed = spinSpeed;
    }

    public void PrimeBoomer(EnemyEntity e)
    {
        if (!e.Active || e.Kind != EnemyKind.Boomer || e.IsPrimed) return;
        e.IsPrimed = true;
        e.FuseTimer = e.Spec.SpecialCooldown > 0f ? e.Spec.SpecialCooldown : 0.58f;
        e.HitFlashTimer = 0.14f;
        OnBoomerPrimed?.Invoke(e.Position, e.Spec.SpecialRadius);
    }

    public void Update(ConvoyController convoy, ArenaBounds arena, GroundDecalLayer decals, float dt)
    {
        // 1. Rebuild spatial hash and recount active enemies
        RebuildGridAndCount();

        // 2. Drive the 3-parameter WaveSpawner (SpawnRate, MaxPopulation, WaveDuration)
        int toSpawn = Spawner.StepAndComputeSpawnCount(ActiveCount, dt);
        for (int s = 0; s < toSpawn; s++)
        {
            var kind = WaveConfig.PickEnemyKind(Spawner.CurrentWave.WaveNumber, GD.Randf());
            Vector2 spawnPos = arena.SamplePerimeterSpawn(convoy.LeadPosition, minDistFromAvoid: 270f);
            if (SpawnEnemy(kind, spawnPos))
            {
                ActiveCount++;
            }
        }

        // 3. Simulate all active enemies
        var units = convoy.Units;
        for (int i = 0; i < PoolSize; i++)
        {
            var e = Enemies[i];
            if (!e.Active) continue;

            e.IsWalking = false;
            e.HitFlashTimer = Mathf.Max(0f, e.HitFlashTimer - dt);
            e.SlowTimer = Mathf.Max(0f, e.SlowTimer - dt);
            e.DamageCooldown = Mathf.Max(0f, e.DamageCooldown - dt);

            // Burn DoT
            if (e.BurnTimer > 0f)
            {
                e.BurnTimer -= dt;
                e.Hp -= 24f * dt;
                if (e.Hp <= 0f)
                {
                    if (e.Kind == EnemyKind.Boomer)
                    {
                        PrimeBoomer(e);
                    }
                    else if (!e.IsLaunched)
                    {
                        KillEnemy(i, e.Velocity);
                        continue;
                    }
                }
            }

            // Primed Boomer fuse countdown (ticks even while airborne!)
            if (e.Kind == EnemyKind.Boomer && e.IsPrimed)
            {
                e.FuseTimer -= dt;
                if (e.FuseTimer <= 0f)
                {
                    DetonateBoomer(i);
                    continue;
                }
            }

            // Airborne launched tumble physics
            if (e.IsLaunched)
            {
                e.Position += e.Velocity * dt;
                e.Position = arena.ClampPoint(e.Position, e.Radius);
                e.Velocity *= Mathf.Exp(-2.3f * dt);
                e.Angle += e.SpinSpeed * dt;
                e.VelZ -= 460f * dt;
                e.JumpZ += e.VelZ * dt;

                if (e.JumpZ <= 0f)
                {
                    e.JumpZ = 0f;
                    e.VelZ = 0f;
                    e.IsLaunched = false;
                    if (e.Kind == EnemyKind.Boomer && e.IsPrimed)
                    {
                        e.FuseTimer = Mathf.Min(e.FuseTimer, 0.10f);
                    }
                    else if (e.Hp <= 0f)
                    {
                        KillEnemy(i, e.Velocity);
                        continue;
                    }
                    else
                    {
                        decals.AddSplat(e.Position, 4.5f, new Color(0.28f, 0.42f, 0.16f, 0.36f), 10f);
                    }
                }
                continue;
            }

            // Find nearest alive convoy unit
            ConvoyUnit? target = null;
            float bestD2 = float.MaxValue;
            for (int u = 0; u < units.Count; u++)
            {
                if (!units[u].IsAlive) continue;
                float d2 = e.Position.DistanceSquaredTo(units[u].Position);
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    target = units[u];
                }
            }
            if (target == null) continue;

            // Primed grounded Boomer stops & swells
            if (e.Kind == EnemyKind.Boomer && e.IsPrimed)
            {
                e.Velocity *= Mathf.Exp(-8.5f * dt);
                e.Position = arena.ClampPoint(e.Position + e.Velocity * dt, e.Radius);
                continue;
            }

            if (e.Kind == EnemyKind.Boomer && bestD2 <= 42f * 42f)
            {
                PrimeBoomer(e);
                continue;
            }

            // Acid Spitter standoff kiting
            if (e.Kind == EnemyKind.Spitter)
            {
                UpdateSpitter(e, target, bestD2, convoy, arena, dt);
                continue;
            }

            Vector2 toTarget = target.Position - e.Position;
            Vector2 moveDir = Vector2.Zero;
            if (toTarget.LengthSquared() > 4f)
            {
                moveDir = toTarget.Normalized();
                float spd = e.MoveSpeed * (e.SlowTimer > 0f ? 0.42f : 1f);
                e.Velocity = e.Velocity.Lerp(moveDir * spd, 6f * dt);
                e.Angle = Mathf.LerpAngle(e.Angle, moveDir.Angle(), 8f * dt);
            }

            // Local spatial separation (check up to 4 neighbors)
            _grid.Query(e.Position, e.Radius * 2.1f, _sepBuf);
            Vector2 sep = Vector2.Zero;
            int checkedN = 0;
            for (int q = 0; q < _sepBuf.Count && checkedN < 4; q++)
            {
                int otherIdx = _sepBuf[q];
                if (otherIdx == i) continue;
                var o = Enemies[otherIdx];
                if (!o.Active || o.IsLaunched) continue;
                Vector2 diff = e.Position - o.Position;
                float minD = e.Radius + o.Radius;
                float d2 = diff.LengthSquared();
                if (d2 > 0.01f && d2 < minD * minD)
                {
                    float d = Mathf.Sqrt(d2);
                    sep += diff / d * ((minD - d) * 4.5f);
                    checkedN++;
                }
            }

            Vector2 step = e.Velocity + sep;
            e.Position = arena.ClampPoint(e.Position + step * dt, e.Radius);

            float walkSpeed = Mathf.Min(e.Velocity.Dot(moveDir), step.Dot(moveDir));
            if (walkSpeed > 2f)
            {
                e.IsWalking = true;
                e.WalkDistance += walkSpeed * dt;
            }
        }

        RebuildGridAndCount();
    }

    private void UpdateSpitter(EnemyEntity e, ConvoyUnit target, float bestD2, ConvoyController convoy, ArenaBounds arena, float dt)
    {
        float dist = Mathf.Sqrt(bestD2);
        Vector2 toTarget = target.Position - e.Position;
        Vector2 dir = dist > 1f ? toTarget / dist : Vector2.Right;
        float spd = e.MoveSpeed * (e.SlowTimer > 0f ? 0.42f : 1f);

        Vector2 desiredVel;
        if (dist > 225f)
        {
            desiredVel = dir * spd;
        }
        else if (dist < 115f)
        {
            desiredVel = -dir * (spd * 0.78f);
        }
        else
        {
            Vector2 strafe = new(-dir.Y, dir.X);
            desiredVel = strafe * (e.StrafeSign * spd * 0.65f);
        }

        e.Velocity = e.Velocity.Lerp(desiredVel, 5.5f * dt);
        e.Angle = Mathf.LerpAngle(e.Angle, dir.Angle(), 9f * dt);
        e.Position = arena.ClampPoint(e.Position + e.Velocity * dt, e.Radius);

        e.ActionTimer -= dt;
        if (e.ActionTimer <= 0f && dist <= 270f)
        {
            e.ActionTimer = e.Spec.SpecialCooldown * (float)GD.RandRange(0.85, 1.25);
            Vector2 leadSpot = target.Position + target.Velocity * 0.48f + Vector2.FromAngle(GD.Randf() * Mathf.Tau) * 14f;
            leadSpot = arena.ClampPoint(leadSpot, 32f);
            OnSpitterFired?.Invoke(e.Position, leadSpot, e.Spec.SpecialDamage);
        }
    }

    private bool SpawnEnemy(EnemyKind kind, Vector2 pos)
    {
        for (int i = 0; i < PoolSize; i++)
        {
            if (Enemies[i].Active) continue;
            Enemies[i].Reset(EnemyCatalog.Get(kind), pos);
            return true;
        }
        return false;
    }

    private void KillEnemy(int idx, Vector2 killDir)
    {
        var e = Enemies[idx];
        if (!e.Active) return;

        e.Active = false;
        e.IsPrimed = false;
        TotalKills++;
        WaveKills++;
        OnEnemyKilled?.Invoke(e, killDir);
    }

    private void DetonateBoomer(int idx)
    {
        var e = Enemies[idx];
        if (!e.Active) return;

        Vector2 pos = e.Position;
        float radius = e.Spec.SpecialRadius > 0f ? e.Spec.SpecialRadius : 70f;
        float convoyDmg = e.Spec.SpecialDamage > 0f ? e.Spec.SpecialDamage : 20f;
        KillEnemy(idx, Vector2.Zero);
        OnBoomerDetonated?.Invoke(pos, radius, 68f, convoyDmg);
    }

    private void RebuildGridAndCount()
    {
        _grid.Clear();
        int count = 0;
        for (int i = 0; i < PoolSize; i++)
        {
            if (!Enemies[i].Active) continue;
            count++;
            _grid.Insert(i, Enemies[i].Position);
        }
        ActiveCount = count;
    }
}
