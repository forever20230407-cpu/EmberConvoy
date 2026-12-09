using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Arena;
using ConvoyArena.Convoy;
using ConvoyArena.Core;
using ConvoyArena.Data;
using ConvoyArena.Rendering;

namespace ConvoyArena.Enemies;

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
    public event Action<Vector2, float, float, float>? OnBoomerDetonated;
    public event Action<Vector2, Vector2, float>? OnSpitterFired;
    public event Action<Vector2, float>? OnBoomerPrimed;

    public EnemySystem() { for (int i = 0; i < PoolSize; i++) Enemies[i] = new(); }

    public void ResetNewRun() { ClearAll(); TotalKills = WaveKills = 0; }
    public void StartWave(int waveNumber) { ClearAll(); WaveKills = 0; Spawner.StartWave(waveNumber); }
    public void ClearAll() { for (int i = 0; i < PoolSize; i++) Enemies[i].Active = false; ActiveCount = 0; _grid.Clear(); }
    public void QueryGrid(Vector2 center, float radius, List<int> results) => _grid.Query(center, radius, results);

    public int FindNearestEnemy(Vector2 origin, float maxRange)
    {
        float bestD2 = maxRange * maxRange; int best = -1;
        for (int i = 0; i < PoolSize; i++)
        {
            var e = Enemies[i];
            if (!e.Active || e.Hp <= 0f) continue;
            float d2 = origin.DistanceSquaredTo(e.Position);
            if (d2 < bestD2) { bestD2 = d2; best = i; }
        }
        return best;
    }

    public bool ApplyDamage(int idx, float dmg, bool ignite = false, bool slow = false, Vector2 hitDir = default)
    {
        if (idx < 0 || idx >= PoolSize || !Enemies[idx].Active) return false;
        var e = Enemies[idx];
        e.Hp -= dmg; e.HitFlashTimer = 0.09f;
        if (ignite) e.BurnTimer = Mathf.Max(e.BurnTimer, 3.0f);
        if (slow) e.SlowTimer = Mathf.Max(e.SlowTimer, 2.2f);
        if (e.Hp > 0f) return false;
        if (e.Kind == EnemyKind.Boomer && !e.IsPrimed) { PrimeBoomer(e); return false; }
        if (!e.IsLaunched) { KillEnemy(idx, hitDir); return true; }
        return false;
    }

    public void LaunchEnemy(int idx, Vector2 launchVel, float velZ, float spinSpeed)
    {
        if (idx < 0 || idx >= PoolSize || !Enemies[idx].Active) return;
        var e = Enemies[idx];
        e.IsLaunched = true; e.Velocity = launchVel; e.SpinSpeed = spinSpeed;
        e.VelZ = Mathf.Max(e.VelZ, velZ); e.JumpZ = Mathf.Max(e.JumpZ, 2f);
    }

    public void PrimeBoomer(EnemyEntity e)
    {
        if (!e.Active || e.Kind != EnemyKind.Boomer || e.IsPrimed) return;
        e.IsPrimed = true; e.HitFlashTimer = 0.14f;
        e.FuseTimer = e.Spec.SpecialCooldown > 0f ? e.Spec.SpecialCooldown : 0.58f;
        OnBoomerPrimed?.Invoke(e.Position, e.Spec.SpecialRadius);
    }

    public void Update(ConvoyController convoy, ArenaBounds arena, GroundDecalLayer decals, float dt)
    {
        RebuildGridAndCount();
        for (int s = 0, n = Spawner.StepAndComputeSpawnCount(ActiveCount, dt); s < n; s++)
            if (SpawnEnemy(WaveConfig.PickEnemyKind(Spawner.CurrentWave.WaveNumber, GD.Randf()), arena.SamplePerimeterSpawn(convoy.LeadPosition, 270f)))
                ActiveCount++;

        for (int i = 0; i < PoolSize; i++)
        {
            var e = Enemies[i];
            if (!e.Active) continue;
            e.IsWalking = false;
            e.HitFlashTimer = Mathf.Max(0f, e.HitFlashTimer - dt); e.SlowTimer = Mathf.Max(0f, e.SlowTimer - dt); e.DamageCooldown = Mathf.Max(0f, e.DamageCooldown - dt);

            if (e.BurnTimer > 0f)
            {
                e.BurnTimer -= dt; e.Hp -= 24f * dt;
                if (e.Hp <= 0f)
                {
                    if (e.Kind == EnemyKind.Boomer) PrimeBoomer(e);
                    else if (!e.IsLaunched) { KillEnemy(i, e.Velocity); continue; }
                }
            }
            if (e.Kind == EnemyKind.Boomer && e.IsPrimed && (e.FuseTimer -= dt) <= 0f) { DetonateBoomer(i); continue; }

            if (e.IsLaunched)
            {
                e.Position = arena.ClampPoint(e.Position + e.Velocity * dt, e.Radius);
                e.Velocity *= Mathf.Exp(-2.3f * dt); e.Angle += e.SpinSpeed * dt; e.VelZ -= 460f * dt; e.JumpZ += e.VelZ * dt;
                if (e.JumpZ <= 0f)
                {
                    e.JumpZ = e.VelZ = 0f; e.IsLaunched = false;
                    if (e.Kind == EnemyKind.Boomer && e.IsPrimed) e.FuseTimer = Mathf.Min(e.FuseTimer, 0.10f);
                    else if (e.Hp <= 0f) KillEnemy(i, e.Velocity);
                    else decals.AddSplat(e.Position, 4.5f, new(0.28f, 0.42f, 0.16f, 0.36f), 10f);
                }
                continue;
            }

            var target = convoy.FindNearestAlive(e.Position, out float bestD2);
            if (target == null) continue;
            if (e.Kind == EnemyKind.Boomer && e.IsPrimed) { e.Velocity *= Mathf.Exp(-8.5f * dt); e.Position = arena.ClampPoint(e.Position + e.Velocity * dt, e.Radius); continue; }
            if (e.Kind == EnemyKind.Boomer && bestD2 <= 42f * 42f) { PrimeBoomer(e); continue; }
            if (e.Kind == EnemyKind.Spitter) { UpdateSpitter(e, target, bestD2, arena, dt); continue; }

            Vector2 toTarget = target.Position - e.Position, moveDir = Vector2.Zero;
            if (toTarget.LengthSquared() > 4f)
            {
                moveDir = toTarget.Normalized();
                e.Velocity = e.Velocity.Lerp(moveDir * e.MoveSpeed * (e.SlowTimer > 0f ? 0.42f : 1f), 6f * dt);
                e.Angle = Mathf.LerpAngle(e.Angle, moveDir.Angle(), 8f * dt);
            }

            _grid.Query(e.Position, e.Radius * 2.1f, _sepBuf);
            Vector2 sep = Vector2.Zero;
            for (int q = 0, checkedN = 0; q < _sepBuf.Count && checkedN < 4; q++)
            {
                int oIdx = _sepBuf[q];
                if (oIdx == i || !Enemies[oIdx].Active || Enemies[oIdx].IsLaunched) continue;
                Vector2 diff = e.Position - Enemies[oIdx].Position;
                float minD = e.Radius + Enemies[oIdx].Radius, d2 = diff.LengthSquared();
                if (d2 > 0.01f && d2 < minD * minD) { float d = Mathf.Sqrt(d2); sep += diff / d * ((minD - d) * 4.5f); checkedN++; }
            }

            Vector2 step = e.Velocity + sep;
            e.Position = arena.ClampPoint(e.Position + step * dt, e.Radius);
            float walkSpd = Mathf.Min(e.Velocity.Dot(moveDir), step.Dot(moveDir));
            if (walkSpd > 2f) { e.IsWalking = true; e.WalkDistance += walkSpd * dt; }
        }
        RebuildGridAndCount();
    }

    private void UpdateSpitter(EnemyEntity e, ConvoyUnit target, float bestD2, ArenaBounds arena, float dt)
    {
        float dist = Mathf.Sqrt(bestD2), spd = e.MoveSpeed * (e.SlowTimer > 0f ? 0.42f : 1f);
        Vector2 dir = dist > 1f ? (target.Position - e.Position) / dist : Vector2.Right;
        Vector2 desired = dist > 225f ? dir * spd : dist < 115f ? -dir * (spd * 0.78f) : new Vector2(-dir.Y, dir.X) * (e.StrafeSign * spd * 0.65f);
        e.Velocity = e.Velocity.Lerp(desired, 5.5f * dt); e.Angle = Mathf.LerpAngle(e.Angle, dir.Angle(), 9f * dt);
        e.Position = arena.ClampPoint(e.Position + e.Velocity * dt, e.Radius);

        if ((e.ActionTimer -= dt) <= 0f && dist <= 270f)
        {
            e.ActionTimer = e.Spec.SpecialCooldown * (float)GD.RandRange(0.85, 1.25);
            OnSpitterFired?.Invoke(e.Position, arena.ClampPoint(target.Position + target.Velocity * 0.48f + Vector2.FromAngle(GD.Randf() * Mathf.Tau) * 14f, 32f), e.Spec.SpecialDamage);
        }
    }

    private bool SpawnEnemy(EnemyKind kind, Vector2 pos)
    {
        for (int i = 0; i < PoolSize; i++) if (!Enemies[i].Active) { Enemies[i].Reset(EnemyCatalog.Get(kind), pos); return true; }
        return false;
    }

    private void KillEnemy(int idx, Vector2 killDir)
    {
        var e = Enemies[idx];
        if (!e.Active) return;
        e.Active = e.IsPrimed = false; TotalKills++; WaveKills++;
        OnEnemyKilled?.Invoke(e, killDir);
    }

    private void DetonateBoomer(int idx)
    {
        var e = Enemies[idx];
        if (!e.Active) return;
        Vector2 pos = e.Position;
        float r = e.Spec.SpecialRadius > 0f ? e.Spec.SpecialRadius : 70f, cDmg = e.Spec.SpecialDamage > 0f ? e.Spec.SpecialDamage : 20f;
        KillEnemy(idx, Vector2.Zero);
        OnBoomerDetonated?.Invoke(pos, r, 68f, cDmg);
    }

    private void RebuildGridAndCount()
    {
        _grid.Clear(); int c = 0;
        for (int i = 0; i < PoolSize; i++) if (Enemies[i].Active) { c++; _grid.Insert(i, Enemies[i].Position); }
        ActiveCount = c;
    }
}
