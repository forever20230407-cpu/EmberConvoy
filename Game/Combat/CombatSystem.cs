using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Arena;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Enemies;
using ConvoyArena.Rendering;

namespace ConvoyArena.Combat;

public sealed class CombatSystem
{
    public const int MaxProjectiles = 320, MaxScraps = 300, MaxAcidPools = 40, MaxEffects = 200;

    public ProjectileEntity[] Projectiles { get; } = Pool<ProjectileEntity>(MaxProjectiles);
    public ScrapDropEntity[] Scraps { get; } = Pool<ScrapDropEntity>(MaxScraps);
    public AcidPoolEntity[] AcidPools { get; } = Pool<AcidPoolEntity>(MaxAcidPools);
    public VisualEffectEntity[] Effects { get; } = Pool<VisualEffectEntity>(MaxEffects);

    private readonly List<int> _queryBuf = new(96), _aoeBuf = new(96), _chainBuf = new(32);
    private readonly HashSet<int> _chainVisited = new(8);
    private readonly bool[] _aliveSnap = new bool[16];
    private int _effectCursor, _acidCursor;
    private float _acidTickTimer;

    public event Action<float>? OnShakeRequested;
    public event Action<Vector2, bool, bool>? OnRamImpactAudio;
    public event Action<Vector2>? OnShockwaveAudio;

    private static T[] Pool<T>(int n) where T : new() { var a = new T[n]; for (int i = 0; i < n; i++) a[i] = new(); return a; }

    public void ClearForWaveStart()
    {
        for (int i = 0; i < MaxProjectiles; i++) Projectiles[i].Active = false;
        for (int i = 0; i < MaxScraps; i++) Scraps[i].Active = false;
        for (int i = 0; i < MaxAcidPools; i++) AcidPools[i].Active = false;
        for (int i = 0; i < MaxEffects; i++) Effects[i].Active = false;
        _acidTickTimer = 0f;
    }

    public void HandleEnemyKilled(EnemyEntity e, Vector2 killDir, ConvoyController convoy, GroundDecalLayer decals)
    {
        convoy.AddNitro(e.Spec.NitroOnKill);
        decals.AddSplat(e.Position, e.Radius * 0.95f, e.Kind == EnemyKind.Boomer ? new(0.14f, 0.11f, 0.09f, 0.48f) : new(0.24f, 0.36f, 0.14f, 0.42f), 14f);
        if (GD.Randf() <= e.Spec.ScrapDropChance) SpawnScrapDrop(e.Position, e.Spec.ScrapDrop, killDir);
    }

    public void HandleBoomerDetonated(Vector2 pos, float r, float enemyDmg, float convoyDmg, ConvoyController convoy, EnemySystem enemies, GroundDecalLayer decals)
    {
        TriggerExplosion(pos, r, enemyDmg, enemies, decals, new(1f, 0.42f, 0.14f, 0.95f));
        OnShockwaveAudio?.Invoke(pos); OnShakeRequested?.Invoke(0.32f);
        SpawnFloatingText(pos, "油罐自爆!", new(1f, 0.56f, 0.18f));
        for (int i = 0; i < convoy.Units.Count; i++)
        {
            var u = convoy.Units[i];
            float hr = r + u.Spec.CollisionRadius * 0.5f;
            if (u.IsAlive && u.Position.DistanceSquaredTo(pos) <= hr * hr)
                u.ApplyDamage((u.IsMainTractor || u.CarriageType == CarriageType.Saw) ? convoyDmg * 0.55f : convoyDmg);
        }
    }

    public void HandleSpitterFired(Vector2 origin, Vector2 targetPos, float damage)
    {
        float t = Mathf.Clamp(origin.DistanceTo(targetPos) / 230f, 0.35f, 1.0f);
        SpawnProjectile(true, ProjectileKind.AcidGlob, origin, (targetPos - origin) / t, damage, 4.5f, 40f, t, new(0.54f, 1f, 0.24f), targetPos: targetPos);
    }

    public int CollectAllRemainingScrap(ConvoyController convoy)
    {
        int total = 0;
        for (int i = 0; i < MaxScraps; i++) if (Scraps[i].Active) { total += Scraps[i].Value; Scraps[i].Active = false; }
        convoy.Scrap += total;
        return total;
    }

    public void Update(ConvoyController convoy, EnemySystem enemies, ArenaBounds arena, GroundDecalLayer decals, float dt)
    {
        for (int i = 0, n = Mathf.Min(convoy.Units.Count, _aliveSnap.Length); i < n; i++) _aliveSnap[i] = convoy.Units[i].IsAlive;
        UpdateConvoyWeapons(convoy, enemies, dt);
        UpdateVehicleEnemyCollisions(convoy, enemies);
        UpdateProjectiles(enemies, arena, decals, dt);
        UpdateAcidPools(convoy, dt);
        UpdateScraps(convoy, arena, dt);
        for (int i = 0; i < MaxEffects; i++) if (Effects[i].Active && (Effects[i].Age += dt) >= Effects[i].Duration) Effects[i].Active = false;
        convoy.NotifyPotentialUnitDeaths(_aliveSnap);
    }

    private void UpdateConvoyWeapons(ConvoyController convoy, EnemySystem enemies, float dt)
    {
        for (int i = 0; i < convoy.Units.Count; i++)
        {
            var u = convoy.Units[i];
            if (!u.IsAlive) continue;
            u.FireCooldown = Mathf.Max(0f, u.FireCooldown - dt);
            int tIdx = enemies.FindNearestEnemy(u.Position, u.Spec.WeaponRange);
            if (tIdx < 0) { u.TurretAngle = Mathf.LerpAngle(u.TurretAngle, u.Angle, 5f * dt); continue; }
            u.TurretAngle = Mathf.LerpAngle(u.TurretAngle, (enemies.Enemies[tIdx].Position - u.Position).Angle(), 15f * dt);
            if (u.FireCooldown > 0f) continue;
            u.FireCooldown = Mathf.Max(0.06f, u.Spec.FireInterval / Mathf.Max(0.5f, u.BuffFireRateMul));
            u.TurretRecoil = 2.6f;
            FireUnitWeapon(u, tIdx, enemies);
        }
    }

    private void FireUnitWeapon(ConvoyUnit u, int tIdx, EnemySystem enemies)
    {
        var target = enemies.Enemies[tIdx];
        Vector2 muzzle = u.GetMuzzleWorldPos(), delta = target.Position - muzzle;
        Vector2 dir = delta.LengthSquared() > 1f ? delta.Normalized() : Vector2.FromAngle(u.TurretAngle);
        float ang = dir.Angle(), dmg = u.Spec.BaseDamage;
        bool burn = u.BuffElementLevel >= 1, chain = u.BuffElementLevel >= 2;

        AllocEffect(EffectKind.MuzzleFlash, muzzle, muzzle, 5.5f, 0f, 0f, 0.06f, u.Spec.AccentColor);
        switch (u.Spec.Weapon)
        {
            case WeaponPattern.MainFlak or WeaponPattern.SawFlak:
                FireFan(ProjectileKind.Pellet, muzzle, ang, 2, 0.11f, 440f, dmg, 3.2f, 0f, 0.45f, new(1f, 0.78f, 0.34f), burn, chain); break;
            case WeaponPattern.SawShock:
                FireFan(ProjectileKind.Pellet, muzzle, ang, 3, 0.14f, 460f, dmg, 3.8f, 28f, 0.50f, new(1f, 0.58f, 0.22f), burn, chain); break;
            case WeaponPattern.SawMortar:
                float ft = Mathf.Clamp(muzzle.DistanceTo(target.Position) / 260f, 0.30f, 0.85f);
                SpawnProjectile(false, ProjectileKind.MortarShell, muzzle, (target.Position - muzzle) / ft, dmg, 5.5f, 72f, ft, new(1f, 0.48f, 0.18f), burn, targetPos: target.Position); break;
            case WeaponPattern.TwinMachineGun:
                Vector2 side = dir.Orthogonal() * 3.5f;
                for (int s = -1; s <= 1; s += 2) SpawnProjectile(false, ProjectileKind.Bullet, muzzle + side * s, dir * 560f, dmg, 2.8f, 0f, 0.65f, new(1f, 0.94f, 0.55f), burn, chain); break;
            case WeaponPattern.GatlingFan:
                FireFan(ProjectileKind.Bullet, muzzle, ang, 3, 0.085f, 610f, dmg, 3.0f, 0f, 0.68f, new(0.86f, 1f, 0.48f), burn, chain, 0.025f); break;
            case WeaponPattern.LaserMissile:
                Vector2 end = muzzle + dir * u.Spec.WeaponRange;
                SpawnBeam(muzzle, end, new(0.38f, 0.96f, 1f, 0.95f), 4.5f, 0.16f);
                DamageEnemiesAlongLine(muzzle, end, 14f, dmg, burn, enemies);
                if (chain) TriggerChainLightning(tIdx, dmg * 0.45f, 2, enemies);
                FireFan(ProjectileKind.Missile, muzzle, ang, 2, 0.42f, 320f, dmg * 0.85f, 4.2f, 46f, 1.35f, new(1f, 0.52f, 0.24f), burn, chain, homing: true); break;
            case WeaponPattern.ArcZap: FireBeam(muzzle, tIdx, target.Position, dir, dmg, new(1f, 0.88f, 0.32f, 0.95f), 2.6f, 0.13f, burn, true, chain ? 2 : 0, 0.55f, enemies); break;
            case WeaponPattern.EmpPulse: FirePulse(u.Position, 16f, u.Spec.WeaponRange * 0.72f, new(0.44f, 0.94f, 1f, 0.88f), 4.2f, 0.34f, dmg, burn, 90f, enemies); break;
            case WeaponPattern.PlasmaOverload:
                SpawnExplosionFlash(u.Position, 16f, u.Spec.WeaponRange * 0.40f, new(0.32f, 0.96f, 0.86f, 0.38f), 0.24f);
                FirePulse(u.Position, 20f, u.Spec.WeaponRange * 0.78f, new(0.35f, 1f, 0.86f, 0.94f), 5.5f, 0.38f, dmg, true, 185f, enemies); break;
            case WeaponPattern.MedicBeam: FireBeam(muzzle, tIdx, target.Position, dir, dmg, new(0.36f, 1f, 0.74f, 0.92f), 2.4f, 0.13f, burn, false, 0, 0f, enemies); break;
            case WeaponPattern.BurnBeam: FireBeam(muzzle, tIdx, target.Position, dir, dmg, new(0.45f, 1f, 0.82f, 0.95f), 3.4f, 0.16f, true, false, 1, 0.40f, enemies); break;
            case WeaponPattern.PrismChain: FireBeam(muzzle, tIdx, target.Position, dir, dmg, new(0.62f, 1f, 0.90f, 0.96f), 4.0f, 0.18f, true, false, 3, 0.70f, enemies); break;
        }
    }

    private void FireFan(ProjectileKind kind, Vector2 muzzle, float ang, int count, float spread, float spd, float dmg, float r, float splash, float life, Color col, bool burn, bool chain, float jitter = 0f, bool homing = false)
    {
        for (int k = -1; k <= 1; k += count == 2 ? 2 : 1)
        {
            float a = ang + k * spread + (jitter > 0f ? (float)GD.RandRange(-jitter, jitter) : 0f);
            SpawnProjectile(false, kind, muzzle, Vector2.FromAngle(a) * spd, dmg, r, splash, life, col, burn, chain, homing);
        }
    }

    private void FireBeam(Vector2 muzzle, int tIdx, Vector2 tPos, Vector2 dir, float dmg, Color col, float w, float dur, bool ignite, bool slow, int jumps, float chainMul, EnemySystem enemies)
    {
        SpawnBeam(muzzle, tPos, col, w, dur);
        enemies.ApplyDamage(tIdx, dmg, ignite, slow, dir);
        if (jumps > 0) TriggerChainLightning(tIdx, dmg * chainMul, jumps, enemies);
    }

    private void FirePulse(Vector2 pos, float r0, float r1, Color col, float w, float dur, float dmg, bool ignite, float kb, EnemySystem enemies)
    {
        SpawnRing(pos, r0, r1, col, w, dur); OnShockwaveAudio?.Invoke(pos);
        DamageEnemiesInRadius(pos, r1, dmg, ignite, true, kb, enemies);
    }

    private void UpdateVehicleEnemyCollisions(ConvoyController convoy, EnemySystem enemies)
    {
        for (int vi = 0; vi < convoy.Units.Count; vi++)
        {
            var u = convoy.Units[vi];
            if (!u.IsAlive) continue;
            bool whip = u.Spec.IsWhipSpecialist && u.IsWhipCrushing;
            float crushR = u.Spec.CollisionRadius + (whip ? 14f + (u.Tier - 1) * 4f : 3f);

            enemies.QueryGrid(u.Position, crushR + 16f, _queryBuf);
            for (int q = 0; q < _queryBuf.Count; q++)
            {
                int eIdx = _queryBuf[q]; var e = enemies.Enemies[eIdx];
                if (!e.Active || e.IsLaunched) continue;
                Vector2 delta = e.Position - u.Position;
                float hitDist = crushR + e.Radius, d2 = delta.LengthSquared();
                if (d2 > hitDist * hitDist) continue;

                Vector2 n = d2 > 0.01f ? delta / Mathf.Sqrt(d2) : Vector2.FromAngle(u.Angle);
                float closing = Mathf.Max(0f, (u.Velocity - e.Velocity).Dot(n));
                if (whip || (u.IsMainTractor && closing >= 52f) || (u.Spec.IsWhipSpecialist && closing >= 68f) || (convoy.IsNitroActive && closing >= 58f))
                {
                    float ramDmg = u.Spec.RamDamage * Mathf.Clamp(closing / 120f, 0.75f, 1.85f) * (whip ? 1.45f : 1f) * (convoy.IsNitroActive ? 1.30f : 1f);
                    bool fatal = e.Hp <= ramDmg;
                    enemies.ApplyDamage(eIdx, ramDmg, u.BuffElementLevel >= 1, hitDir: n);
                    float kSpd = (u.Spec.RamKnockback / Mathf.Max(0.6f, e.Mass)) * (convoy.IsNitroActive ? 1.25f : 1f);
                    enemies.LaunchEnemy(eIdx, (n + u.Velocity.Normalized() * 0.55f).Normalized() * kSpd, (float)GD.RandRange(125, 195), (float)GD.RandRange(-16, 16));
                    u.BounceVelZ = Mathf.Max(u.BounceVelZ, 26f);
                    OnRamImpactAudio?.Invoke(e.Position, e.Kind == EnemyKind.Brute || whip, fatal);
                    OnShakeRequested?.Invoke(e.Kind == EnemyKind.Brute ? 0.24f : whip ? 0.14f : 0.09f);
                    if (e.Kind == EnemyKind.Brute && !fatal && e.DamageCooldown <= 0f) { e.DamageCooldown = 0.60f; u.ApplyDamage(e.ContactDamage * 0.45f); }
                }
                else if (e.DamageCooldown <= 0f) { e.DamageCooldown = 0.65f; u.ApplyDamage(e.ContactDamage); e.Position += n * 6f; }
            }
        }
    }

    private void UpdateProjectiles(EnemySystem enemies, ArenaBounds arena, GroundDecalLayer decals, float dt)
    {
        for (int i = 0; i < MaxProjectiles; i++)
        {
            var p = Projectiles[i];
            if (!p.Active) continue;
            p.Life += dt;
            if (!p.IsEnemy && p.Homing && enemies.FindNearestEnemy(p.Position, 260f) is >= 0 and var near)
                p.Velocity = p.Velocity.Lerp((enemies.Enemies[near].Position - p.Position).Normalized() * p.Velocity.Length(), 7.5f * dt);

            p.Position += p.Velocity * dt;
            if (p.Life >= p.MaxLife)
            {
                if (p.Kind == ProjectileKind.AcidGlob) { SpawnAcidPool(p.TargetPos, p.SplashRadius, p.Damage); SpawnRing(p.TargetPos, 6f, p.SplashRadius, new(0.55f, 1f, 0.24f, 0.72f), 2.4f, 0.28f); }
                else if (p.Kind == ProjectileKind.MortarShell) { TriggerExplosion(p.Position, p.SplashRadius, p.Damage, enemies, decals, new(1f, 0.52f, 0.16f, 0.94f), p.ApplyBurn); OnShockwaveAudio?.Invoke(p.Position); OnShakeRequested?.Invoke(0.20f); }
                p.Active = false; continue;
            }
            if (p.IsEnemy || p.Kind == ProjectileKind.MortarShell) continue;
            if (arena.IsOutside(p.Position, -24f)) { p.Active = false; continue; }

            enemies.QueryGrid(p.Position, p.Radius + 16f, _queryBuf);
            for (int q = 0; q < _queryBuf.Count; q++)
            {
                int eIdx = _queryBuf[q]; var e = enemies.Enemies[eIdx];
                float r = p.Radius + e.Radius;
                if (!e.Active || p.Position.DistanceSquaredTo(e.Position) > r * r) continue;
                if (p.SplashRadius > 1f) TriggerExplosion(p.Position, p.SplashRadius, p.Damage, enemies, decals, p.Color, p.ApplyBurn);
                else { enemies.ApplyDamage(eIdx, p.Damage, p.ApplyBurn, hitDir: p.Velocity.Normalized()); if (p.ApplyChainLightning) TriggerChainLightning(eIdx, p.Damage * 0.45f, 2, enemies); }
                p.Active = false; break;
            }
        }
    }

    private void UpdateAcidPools(ConvoyController convoy, float dt)
    {
        bool tick = (_acidTickTimer -= dt) <= 0f;
        if (tick) _acidTickTimer = 0.45f;
        for (int i = 0; i < MaxAcidPools; i++)
        {
            var pool = AcidPools[i];
            if (!pool.Active) continue;
            if ((pool.Age += dt) >= pool.Duration) { pool.Active = false; continue; }
            if (!tick) continue;
            for (int u = 0; u < convoy.Units.Count; u++)
            {
                var unit = convoy.Units[u];
                float r = pool.Radius + unit.Spec.CollisionRadius * 0.6f;
                if (unit.IsAlive && unit.Position.DistanceSquaredTo(pool.Position) <= r * r) unit.ApplyDamage(pool.DamagePerSec * 0.45f);
            }
        }
    }

    private void UpdateScraps(ConvoyController convoy, ArenaBounds arena, float dt)
    {
        float magR = convoy.GetTotalMagnetRadius(), magR2 = magR * magR;
        for (int i = 0; i < MaxScraps; i++)
        {
            var s = Scraps[i];
            if (!s.Active) continue;
            s.Age += dt; s.Position = arena.ClampPoint(s.Position + s.Velocity * dt, 10f); s.Velocity *= Mathf.Exp(-6.5f * dt);
            var best = convoy.FindNearestAlive(s.Position, out float bestD2);
            if (best == null) continue;
            if (bestD2 <= 26f * 26f)
            {
                convoy.Scrap += s.Value; s.Active = false;
                SpawnFloatingText(best.Position + new Vector2(0f, -14f), $"+{s.Value}", new(1f, 0.86f, 0.34f));
            }
            else if (bestD2 <= magR2)
                s.Position += (best.Position - s.Position).Normalized() * Mathf.Lerp(170f, 440f, 1f - Mathf.Sqrt(bestD2) / magR) * dt;
        }
    }

    private void TriggerExplosion(Vector2 pos, float r, float dmg, EnemySystem enemies, GroundDecalLayer decals, Color col, bool ignite = false)
    {
        SpawnExplosionFlash(pos, 8f, r, col, 0.24f); SpawnRing(pos, 10f, r * 1.15f, col, 3.6f, 0.28f);
        decals.AddSplat(pos, r * 0.42f, new(0.10f, 0.08f, 0.07f, 0.35f), 14f);
        DamageEnemiesInRadius(pos, r, dmg, ignite, false, 180f, enemies);
    }

    private void DamageEnemiesInRadius(Vector2 center, float radius, float dmg, bool ignite, bool slow, float kb, EnemySystem enemies)
    {
        enemies.QueryGrid(center, radius + 16f, _aoeBuf);
        for (int q = 0; q < _aoeBuf.Count; q++)
        {
            int idx = _aoeBuf[q]; var e = enemies.Enemies[idx];
            if (!e.Active) continue;
            Vector2 delta = e.Position - center; float r = radius + e.Radius, d2 = delta.LengthSquared();
            if (d2 > r * r) continue;
            Vector2 dir = d2 > 0.01f ? delta / Mathf.Sqrt(d2) : Vector2.Right;
            enemies.ApplyDamage(idx, dmg, ignite, slow, dir);
            if (kb > 0f && e.Active) enemies.LaunchEnemy(idx, dir * (kb / Mathf.Max(0.7f, e.Mass)), 110f, (float)GD.RandRange(-12, 12));
        }
    }

    private void DamageEnemiesAlongLine(Vector2 a, Vector2 b, float halfW, float dmg, bool ignite, EnemySystem enemies)
    {
        Vector2 ab = b - a; float lenSq = ab.LengthSquared();
        if (lenSq < 1f) return;
        Vector2 dir = ab.Normalized();
        for (int i = 0; i < EnemySystem.PoolSize; i++)
        {
            var e = enemies.Enemies[i];
            if (!e.Active) continue;
            float r = halfW + e.Radius;
            if (e.Position.DistanceSquaredTo(a + ab * Mathf.Clamp((e.Position - a).Dot(ab) / lenSq, 0f, 1f)) <= r * r)
                enemies.ApplyDamage(i, dmg, ignite, false, dir);
        }
    }

    private void TriggerChainLightning(int startIdx, float dmg, int jumps, EnemySystem enemies)
    {
        if (startIdx < 0 || startIdx >= EnemySystem.PoolSize) return;
        Vector2 fromPos = enemies.Enemies[startIdx].Position;
        _chainVisited.Clear(); _chainVisited.Add(startIdx);
        for (int j = 0; j < jumps; j++)
        {
            enemies.QueryGrid(fromPos, 125f, _chainBuf);
            int best = -1; float bestD2 = 125f * 125f;
            for (int q = 0; q < _chainBuf.Count; q++)
            {
                int cand = _chainBuf[q];
                if (_chainVisited.Contains(cand) || !enemies.Enemies[cand].Active) continue;
                float d2 = fromPos.DistanceSquaredTo(enemies.Enemies[cand].Position);
                if (d2 < bestD2) { bestD2 = d2; best = cand; }
            }
            if (best < 0) break;
            _chainVisited.Add(best);
            Vector2 next = enemies.Enemies[best].Position;
            SpawnBeam(fromPos, next, new(0.54f, 0.94f, 1f, 0.95f), 2.5f, 0.14f);
            enemies.ApplyDamage(best, dmg, hitDir: (next - fromPos).Normalized());
            fromPos = next; dmg *= 0.80f;
        }
    }

    private void SpawnProjectile(bool isEnemy, ProjectileKind kind, Vector2 pos, Vector2 vel, float dmg, float r, float splash, float maxLife, Color col,
        bool burn = false, bool chain = false, bool homing = false, Vector2 targetPos = default)
    {
        for (int i = 0; i < MaxProjectiles; i++)
            if (!Projectiles[i].Active)
            {
                var p = Projectiles[i];
                p.Active = true; p.IsEnemy = isEnemy; p.Kind = kind; p.Position = pos; p.Velocity = vel; p.TargetPos = targetPos;
                p.Damage = dmg; p.Radius = r; p.SplashRadius = splash; p.Life = 0f; p.MaxLife = maxLife;
                p.Color = col; p.ApplyBurn = burn; p.ApplyChainLightning = chain; p.Homing = homing;
                return;
            }
    }

    private void SpawnAcidPool(Vector2 pos, float radius, float dps)
    {
        var p = AcidPools[_acidCursor]; _acidCursor = (_acidCursor + 1) % MaxAcidPools;
        p.Active = true; p.Position = pos; p.Radius = radius; p.DamagePerSec = dps; p.Age = 0f; p.Duration = 4.5f; p.Seed = GD.Randf() * 100f;
    }

    private void SpawnScrapDrop(Vector2 pos, int val, Vector2 pushDir)
    {
        for (int i = 0; i < MaxScraps; i++)
            if (!Scraps[i].Active)
            {
                var s = Scraps[i];
                s.Active = true; s.Position = pos; s.Age = 0f; s.Value = Mathf.Max(1, val); s.Angle = GD.Randf() * Mathf.Tau;
                s.Velocity = Vector2.FromAngle(GD.Randf() * Mathf.Tau) * (float)GD.RandRange(25, 70) + pushDir.LimitLength(60f);
                return;
            }
    }

    private void AllocEffect(EffectKind kind, Vector2 start, Vector2 end, float r0, float r1, float w, float dur, Color col, string text = "")
    {
        var fx = Effects[_effectCursor]; _effectCursor = (_effectCursor + 1) % MaxEffects;
        fx.Active = true; fx.Kind = kind; fx.StartPos = start; fx.EndPos = end;
        fx.StartRadius = r0; fx.EndRadius = r1; fx.Width = w; fx.Age = 0f; fx.Duration = dur; fx.Color = col; fx.Text = text;
    }

    public void SpawnRing(Vector2 pos, float r0, float r1, Color col, float w, float dur) => AllocEffect(EffectKind.Ring, pos, pos, r0, r1, w, dur, col);
    public void SpawnBeam(Vector2 a, Vector2 b, Color col, float w, float dur) => AllocEffect(EffectKind.Beam, a, b, 0f, 0f, w, dur, col);
    public void SpawnExplosionFlash(Vector2 pos, float r0, float r1, Color col, float dur) => AllocEffect(EffectKind.Explosion, pos, pos, r0, r1, 0f, dur, col);
    public void SpawnFloatingText(Vector2 pos, string text, Color col) => AllocEffect(EffectKind.FloatingText, pos, pos + new Vector2(0f, -26f), 0f, 0f, 0f, 0.72f, col, text);
}
