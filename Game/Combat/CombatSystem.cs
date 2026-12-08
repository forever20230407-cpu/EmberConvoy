using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Arena;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Enemies;
using ConvoyArena.Rendering;

namespace ConvoyArena.Combat;

/// <summary>
/// Core combat engine:
/// - 360° auto-targeting weapons for Main Tractor + all 4 Carriage types (T1..T3)
/// - Vehicle ramming & Saw-carriage tail-whip crushing with airborne zombie launches
/// - Projectiles, homing missiles, mortar shells, chain lightning, acid pools, and scrap magnet drops
/// </summary>
public sealed class CombatSystem
{
    public const int MaxProjectiles = 320;
    public const int MaxScraps = 300;
    public const int MaxAcidPools = 40;
    public const int MaxEffects = 200;

    public ProjectileEntity[] Projectiles { get; } = new ProjectileEntity[MaxProjectiles];
    public ScrapDropEntity[] Scraps { get; } = new ScrapDropEntity[MaxScraps];
    public AcidPoolEntity[] AcidPools { get; } = new AcidPoolEntity[MaxAcidPools];
    public VisualEffectEntity[] Effects { get; } = new VisualEffectEntity[MaxEffects];

    private readonly List<int> _queryBuf = new(96);
    private readonly List<int> _aoeBuf = new(96);
    private readonly List<int> _chainBuf = new(32);
    private readonly bool[] _aliveSnap = new bool[16];

    private int _effectCursor;
    private int _acidCursor;
    private float _acidTickTimer;

    public event Action<float>? OnShakeRequested;
    public event Action<Vector2, bool, bool>? OnRamImpactAudio; // pos, heavy, fatal
    public event Action<Vector2>? OnShockwaveAudio;

    public CombatSystem()
    {
        for (int i = 0; i < MaxProjectiles; i++) Projectiles[i] = new ProjectileEntity();
        for (int i = 0; i < MaxScraps; i++) Scraps[i] = new ScrapDropEntity();
        for (int i = 0; i < MaxAcidPools; i++) AcidPools[i] = new AcidPoolEntity();
        for (int i = 0; i < MaxEffects; i++) Effects[i] = new VisualEffectEntity();
    }

    public void ClearForWaveStart()
    {
        for (int i = 0; i < MaxProjectiles; i++) Projectiles[i].Active = false;
        for (int i = 0; i < MaxScraps; i++) Scraps[i].Active = false;
        for (int i = 0; i < MaxAcidPools; i++) AcidPools[i].Active = false;
        for (int i = 0; i < MaxEffects; i++) Effects[i].Active = false;
        _acidTickTimer = 0f;
    }

    public void HandleEnemyKilled(EnemyEntity enemy, Vector2 killDir, ConvoyController convoy, GroundDecalLayer decals)
    {
        convoy.AddNitro(enemy.Spec.NitroOnKill);

        Color splatCol = enemy.Kind == EnemyKind.Boomer
            ? new Color(0.14f, 0.11f, 0.09f, 0.48f)
            : new Color(0.24f, 0.36f, 0.14f, 0.42f);
        decals.AddSplat(enemy.Position, enemy.Radius * 0.95f, splatCol, 14f);

        if (GD.Randf() <= enemy.Spec.ScrapDropChance)
        {
            SpawnScrapDrop(enemy.Position, enemy.Spec.ScrapDrop, killDir);
        }
    }

    public void HandleBoomerDetonated(
        Vector2 pos,
        float radius,
        float enemyDamage,
        float convoyDamage,
        ConvoyController convoy,
        EnemySystem enemies,
        GroundDecalLayer decals)
    {
        TriggerExplosion(pos, radius, enemyDamage, enemies, decals, new Color(1.0f, 0.42f, 0.14f, 0.95f));
        OnShockwaveAudio?.Invoke(pos);
        OnShakeRequested?.Invoke(0.32f);
        SpawnFloatingText(pos, "油罐自爆!", new Color(1.0f, 0.56f, 0.18f));

        for (int i = 0; i < convoy.Units.Count; i++)
        {
            var u = convoy.Units[i];
            if (!u.IsAlive) continue;
            float r = radius + u.Spec.CollisionRadius * 0.5f;
            if (u.Position.DistanceSquaredTo(pos) <= r * r)
            {
                float dmg = (u.IsMainTractor || u.CarriageType == CarriageType.Saw) ? convoyDamage * 0.55f : convoyDamage;
                u.ApplyDamage(dmg);
            }
        }
    }

    public void HandleSpitterFired(Vector2 origin, Vector2 targetPos, float damage)
    {
        float dist = origin.DistanceTo(targetPos);
        float flightTime = Mathf.Clamp(dist / 230f, 0.35f, 1.0f);
        Vector2 vel = (targetPos - origin) / flightTime;

        for (int i = 0; i < MaxProjectiles; i++)
        {
            if (Projectiles[i].Active) continue;
            var p = Projectiles[i];
            p.Active = true;
            p.IsEnemy = true;
            p.Kind = ProjectileKind.AcidGlob;
            p.Position = origin;
            p.Velocity = vel;
            p.TargetPos = targetPos;
            p.Damage = damage;
            p.Radius = 4.5f;
            p.SplashRadius = 40f;
            p.Life = 0f;
            p.MaxLife = flightTime;
            p.Color = new Color(0.54f, 1.0f, 0.24f);
            p.ApplyBurn = false;
            p.ApplyChainLightning = false;
            p.Homing = false;
            return;
        }
    }

    public int CollectAllRemainingScrap(ConvoyController convoy)
    {
        int collected = 0;
        for (int i = 0; i < MaxScraps; i++)
        {
            if (!Scraps[i].Active) continue;
            collected += Scraps[i].Value;
            Scraps[i].Active = false;
        }
        if (collected > 0)
        {
            convoy.Scrap += collected;
        }
        return collected;
    }

    public void Update(
        ConvoyController convoy,
        EnemySystem enemies,
        ArenaBounds arena,
        GroundDecalLayer decals,
        float dt)
    {
        int unitCount = Mathf.Min(convoy.Units.Count, _aliveSnap.Length);
        for (int i = 0; i < unitCount; i++)
        {
            _aliveSnap[i] = convoy.Units[i].IsAlive;
        }

        UpdateConvoyWeapons(convoy, enemies, decals, dt);
        UpdateVehicleEnemyCollisions(convoy, enemies, decals);
        UpdateProjectiles(convoy, enemies, arena, decals, dt);
        UpdateAcidPools(convoy, dt);
        UpdateScraps(convoy, arena, dt);
        UpdateEffects(dt);

        convoy.NotifyPotentialUnitDeaths(_aliveSnap);
    }

    // =========================================================================
    // 1. 360-DEGREE AUTO-TURRETS (ALL 4 CARRIAGE ROLES × T1..T3)
    // =========================================================================

    private void UpdateConvoyWeapons(ConvoyController convoy, EnemySystem enemies, GroundDecalLayer decals, float dt)
    {
        for (int i = 0; i < convoy.Units.Count; i++)
        {
            var u = convoy.Units[i];
            if (!u.IsAlive) continue;

            u.FireCooldown = Mathf.Max(0f, u.FireCooldown - dt);

            int targetIdx = enemies.FindNearestEnemy(u.Position, u.Spec.WeaponRange);
            if (targetIdx < 0)
            {
                u.TurretAngle = Mathf.LerpAngle(u.TurretAngle, u.Angle, 5f * dt);
                continue;
            }

            var target = enemies.Enemies[targetIdx];
            float desiredAngle = (target.Position - u.Position).Angle();
            u.TurretAngle = Mathf.LerpAngle(u.TurretAngle, desiredAngle, 15f * dt);

            if (u.FireCooldown > 0f) continue;

            float interval = Mathf.Max(0.06f, u.Spec.FireInterval / Mathf.Max(0.5f, u.BuffFireRateMul));
            u.FireCooldown = interval;
            u.TurretRecoil = 2.6f;

            FireUnitWeapon(u, targetIdx, enemies, decals);
        }
    }

    private void FireUnitWeapon(ConvoyUnit u, int targetIdx, EnemySystem enemies, GroundDecalLayer decals)
    {
        var target = enemies.Enemies[targetIdx];
        Vector2 muzzle = u.GetMuzzleWorldPos();
        Vector2 aimDir = (target.Position - muzzle).LengthSquared() > 1f
            ? (target.Position - muzzle).Normalized()
            : Vector2.FromAngle(u.TurretAngle);
        float aimAngle = aimDir.Angle();
        float dmg = u.Spec.BaseDamage;
        bool burn = u.BuffElementLevel >= 1;
        bool chain = u.BuffElementLevel >= 2;

        SpawnMuzzleFlash(muzzle, u.Spec.AccentColor);

        switch (u.Spec.Weapon)
        {
            case WeaponPattern.MainFlak:
            case WeaponPattern.SawFlak:
                for (int k = -1; k <= 1; k += 2)
                {
                    SpawnPlayerProjectile(ProjectileKind.Pellet, muzzle, Vector2.FromAngle(aimAngle + k * 0.11f) * 440f,
                        dmg, 3.2f, 0f, 0.45f, new Color(1.0f, 0.78f, 0.34f), burn, chain);
                }
                break;

            case WeaponPattern.SawShock:
                for (int k = -1; k <= 1; k++)
                {
                    SpawnPlayerProjectile(ProjectileKind.Pellet, muzzle, Vector2.FromAngle(aimAngle + k * 0.14f) * 460f,
                        dmg, 3.8f, 28f, 0.50f, new Color(1.0f, 0.58f, 0.22f), burn, chain);
                }
                break;

            case WeaponPattern.SawMortar:
                SpawnMortarShell(muzzle, target.Position, dmg, 72f, new Color(1.0f, 0.48f, 0.18f), burn);
                break;

            case WeaponPattern.TwinMachineGun:
            {
                Vector2 side = aimDir.Orthogonal() * 3.5f;
                SpawnPlayerProjectile(ProjectileKind.Bullet, muzzle - side, aimDir * 560f,
                    dmg, 2.8f, 0f, 0.65f, new Color(1.0f, 0.94f, 0.55f), burn, chain);
                SpawnPlayerProjectile(ProjectileKind.Bullet, muzzle + side, aimDir * 560f,
                    dmg, 2.8f, 0f, 0.65f, new Color(1.0f, 0.94f, 0.55f), burn, chain);
                break;
            }

            case WeaponPattern.GatlingFan:
                for (int k = -1; k <= 1; k++)
                {
                    float spread = k * 0.085f + (float)GD.RandRange(-0.025, 0.025);
                    SpawnPlayerProjectile(ProjectileKind.Bullet, muzzle, Vector2.FromAngle(aimAngle + spread) * 610f,
                        dmg, 3.0f, 0f, 0.68f, new Color(0.86f, 1.0f, 0.48f), burn, chain);
                }
                break;

            case WeaponPattern.LaserMissile:
            {
                // Instant piercing laser beam + twin homing missiles
                Vector2 laserEnd = muzzle + aimDir * u.Spec.WeaponRange;
                SpawnBeam(muzzle, laserEnd, new Color(0.38f, 0.96f, 1.0f, 0.95f), 4.5f, 0.16f);
                DamageEnemiesAlongLine(muzzle, laserEnd, 14f, dmg, burn, enemies);
                if (chain) TriggerChainLightning(targetIdx, dmg * 0.45f, 2, enemies);

                for (int k = -1; k <= 1; k += 2)
                {
                    SpawnPlayerProjectile(ProjectileKind.Missile, muzzle, Vector2.FromAngle(aimAngle + k * 0.42f) * 320f,
                        dmg * 0.85f, 4.2f, 46f, 1.35f, new Color(1.0f, 0.52f, 0.24f), burn, chain, homing: true);
                }
                break;
            }

            case WeaponPattern.ArcZap:
                SpawnBeam(muzzle, target.Position, new Color(1.0f, 0.88f, 0.32f, 0.95f), 2.6f, 0.13f);
                enemies.ApplyDamage(targetIdx, dmg, ignite: burn, slow: true, hitDir: aimDir);
                if (chain) TriggerChainLightning(targetIdx, dmg * 0.55f, 2, enemies);
                break;

            case WeaponPattern.EmpPulse:
                SpawnRing(u.Position, 16f, u.Spec.WeaponRange * 0.72f, new Color(0.44f, 0.94f, 1.0f, 0.88f), 4.2f, 0.34f);
                OnShockwaveAudio?.Invoke(u.Position);
                DamageEnemiesInRadius(u.Position, u.Spec.WeaponRange * 0.72f, dmg, burn, slow: true, knockback: 90f, enemies);
                break;

            case WeaponPattern.PlasmaOverload:
                SpawnRing(u.Position, 20f, u.Spec.WeaponRange * 0.78f, new Color(0.35f, 1.0f, 0.86f, 0.94f), 5.5f, 0.38f);
                SpawnExplosionFlash(u.Position, 16f, u.Spec.WeaponRange * 0.40f, new Color(0.32f, 0.96f, 0.86f, 0.38f), 0.24f);
                OnShockwaveAudio?.Invoke(u.Position);
                DamageEnemiesInRadius(u.Position, u.Spec.WeaponRange * 0.78f, dmg, ignite: true, slow: true, knockback: 185f, enemies);
                break;

            case WeaponPattern.MedicBeam:
                SpawnBeam(muzzle, target.Position, new Color(0.36f, 1.0f, 0.74f, 0.92f), 2.4f, 0.13f);
                enemies.ApplyDamage(targetIdx, dmg, ignite: burn, slow: false, hitDir: aimDir);
                break;

            case WeaponPattern.BurnBeam:
                SpawnBeam(muzzle, target.Position, new Color(0.45f, 1.0f, 0.82f, 0.95f), 3.4f, 0.16f);
                enemies.ApplyDamage(targetIdx, dmg, ignite: true, slow: false, hitDir: aimDir);
                TriggerChainLightning(targetIdx, dmg * 0.40f, 1, enemies);
                break;

            case WeaponPattern.PrismChain:
                SpawnBeam(muzzle, target.Position, new Color(0.62f, 1.0f, 0.90f, 0.96f), 4.0f, 0.18f);
                enemies.ApplyDamage(targetIdx, dmg, ignite: true, slow: false, hitDir: aimDir);
                TriggerChainLightning(targetIdx, dmg * 0.70f, 3, enemies);
                break;
        }
    }

    // =========================================================================
    // 2. VEHICLE RAMMING, TAIL-WHIP CRUSH & ENEMY MELEE CONTACT
    // =========================================================================

    private void UpdateVehicleEnemyCollisions(ConvoyController convoy, EnemySystem enemies, GroundDecalLayer decals)
    {
        for (int vi = 0; vi < convoy.Units.Count; vi++)
        {
            var u = convoy.Units[vi];
            if (!u.IsAlive) continue;

            bool whipCrush = u.Spec.IsWhipSpecialist && u.IsWhipCrushing;
            float crushRadius = u.Spec.CollisionRadius + (whipCrush ? 14f + (u.Tier - 1) * 4f : 3f);

            enemies.QueryGrid(u.Position, crushRadius + 16f, _queryBuf);
            for (int q = 0; q < _queryBuf.Count; q++)
            {
                int eIdx = _queryBuf[q];
                var e = enemies.Enemies[eIdx];
                if (!e.Active || e.IsLaunched) continue;

                float hitDist = crushRadius + e.Radius;
                Vector2 delta = e.Position - u.Position;
                float d2 = delta.LengthSquared();
                if (d2 > hitDist * hitDist) continue;

                Vector2 normal = d2 > 0.01f ? delta / Mathf.Sqrt(d2) : Vector2.FromAngle(u.Angle);
                float closingSpeed = Mathf.Max(0f, (u.Velocity - e.Velocity).Dot(normal));

                bool canRam = whipCrush
                    || (u.IsMainTractor && closingSpeed >= 52f)
                    || (u.Spec.IsWhipSpecialist && closingSpeed >= 68f)
                    || (convoy.IsNitroActive && closingSpeed >= 58f);

                if (canRam)
                {
                    float speedBonus = Mathf.Clamp(closingSpeed / 120f, 0.75f, 1.85f);
                    float ramDmg = u.Spec.RamDamage * speedBonus * (whipCrush ? 1.45f : 1f) * (convoy.IsNitroActive ? 1.30f : 1f);
                    bool fatal = e.Hp <= ramDmg;

                    enemies.ApplyDamage(eIdx, ramDmg, ignite: u.BuffElementLevel >= 1, hitDir: normal);

                    Vector2 knockDir = (normal + u.Velocity.Normalized() * 0.55f).Normalized();
                    float knockSpeed = (u.Spec.RamKnockback / Mathf.Max(0.6f, e.Mass)) * (convoy.IsNitroActive ? 1.25f : 1f);
                    enemies.LaunchEnemy(eIdx, knockDir * knockSpeed, velZ: (float)GD.RandRange(125, 195), spinSpeed: (float)GD.RandRange(-16, 16));

                    u.BounceVelZ = Mathf.Max(u.BounceVelZ, 26f);
                    OnRamImpactAudio?.Invoke(e.Position, e.Kind == EnemyKind.Brute || whipCrush, fatal);
                    OnShakeRequested?.Invoke(e.Kind == EnemyKind.Brute ? 0.24f : (whipCrush ? 0.14f : 0.09f));

                    // Heavy Brutes still deal partial collision shock if not killed outright
                    if (e.Kind == EnemyKind.Brute && !fatal && e.DamageCooldown <= 0f)
                    {
                        e.DamageCooldown = 0.60f;
                        u.ApplyDamage(e.ContactDamage * 0.45f);
                    }
                    continue;
                }

                // Regular zombie melee contact damage
                if (e.DamageCooldown <= 0f)
                {
                    e.DamageCooldown = 0.65f;
                    u.ApplyDamage(e.ContactDamage);
                    // Small pushback so zombie doesn't stack inside the hull
                    e.Position += normal * 6f;
                }
            }
        }
    }

    // =========================================================================
    // 3. PROJECTILES, ACID POOLS, SCRAPS & EFFECTS
    // =========================================================================

    private void UpdateProjectiles(
        ConvoyController convoy,
        EnemySystem enemies,
        ArenaBounds arena,
        GroundDecalLayer decals,
        float dt)
    {
        for (int i = 0; i < MaxProjectiles; i++)
        {
            var p = Projectiles[i];
            if (!p.Active) continue;

            p.Life += dt;

            // Homing missile steering
            if (!p.IsEnemy && p.Homing)
            {
                int nearest = enemies.FindNearestEnemy(p.Position, 260f);
                if (nearest >= 0)
                {
                    Vector2 desired = (enemies.Enemies[nearest].Position - p.Position).Normalized() * p.Velocity.Length();
                    p.Velocity = p.Velocity.Lerp(desired, 7.5f * dt);
                }
            }

            p.Position += p.Velocity * dt;

            if (p.Life >= p.MaxLife)
            {
                if (p.Kind == ProjectileKind.AcidGlob)
                {
                    SpawnAcidPool(p.TargetPos, p.SplashRadius, p.Damage);
                    SpawnRing(p.TargetPos, 6f, p.SplashRadius, new Color(0.55f, 1.0f, 0.24f, 0.72f), 2.4f, 0.28f);
                }
                else if (p.Kind == ProjectileKind.MortarShell)
                {
                    TriggerExplosion(p.Position, p.SplashRadius, p.Damage, enemies, decals, new Color(1.0f, 0.52f, 0.16f, 0.94f), p.ApplyBurn);
                    OnShockwaveAudio?.Invoke(p.Position);
                    OnShakeRequested?.Invoke(0.20f);
                }
                p.Active = false;
                continue;
            }

            if (p.IsEnemy || p.Kind == ProjectileKind.MortarShell) continue;

            if (arena.IsOutside(p.Position, -24f))
            {
                p.Active = false;
                continue;
            }

            // Player projectile vs enemies
            enemies.QueryGrid(p.Position, p.Radius + 16f, _queryBuf);
            for (int q = 0; q < _queryBuf.Count; q++)
            {
                int eIdx = _queryBuf[q];
                var e = enemies.Enemies[eIdx];
                if (!e.Active) continue;

                float hitR = p.Radius + e.Radius;
                if (p.Position.DistanceSquaredTo(e.Position) > hitR * hitR) continue;

                if (p.SplashRadius > 1f)
                {
                    TriggerExplosion(p.Position, p.SplashRadius, p.Damage, enemies, decals, p.Color, p.ApplyBurn);
                }
                else
                {
                    enemies.ApplyDamage(eIdx, p.Damage, ignite: p.ApplyBurn, hitDir: p.Velocity.Normalized());
                    if (p.ApplyChainLightning)
                    {
                        TriggerChainLightning(eIdx, p.Damage * 0.45f, 2, enemies);
                    }
                }

                p.Active = false;
                break;
            }
        }
    }

    private void UpdateAcidPools(ConvoyController convoy, float dt)
    {
        bool tickDamage = false;
        _acidTickTimer -= dt;
        if (_acidTickTimer <= 0f)
        {
            _acidTickTimer = 0.45f;
            tickDamage = true;
        }

        for (int i = 0; i < MaxAcidPools; i++)
        {
            var pool = AcidPools[i];
            if (!pool.Active) continue;

            pool.Age += dt;
            if (pool.Age >= pool.Duration)
            {
                pool.Active = false;
                continue;
            }

            if (!tickDamage) continue;

            for (int u = 0; u < convoy.Units.Count; u++)
            {
                var unit = convoy.Units[u];
                if (!unit.IsAlive) continue;
                float r = pool.Radius + unit.Spec.CollisionRadius * 0.6f;
                if (unit.Position.DistanceSquaredTo(pool.Position) <= r * r)
                {
                    unit.ApplyDamage(pool.DamagePerSec * 0.45f);
                }
            }
        }
    }

    private void UpdateScraps(ConvoyController convoy, ArenaBounds arena, float dt)
    {
        float magnetR = convoy.GetTotalMagnetRadius();
        float magnetR2 = magnetR * magnetR;

        for (int i = 0; i < MaxScraps; i++)
        {
            var s = Scraps[i];
            if (!s.Active) continue;

            s.Age += dt;
            s.Position = arena.ClampPoint(s.Position + s.Velocity * dt, 10f);
            s.Velocity *= Mathf.Exp(-6.5f * dt);

            // Attract toward closest alive convoy unit
            ConvoyUnit? closest = null;
            float bestD2 = float.MaxValue;
            for (int u = 0; u < convoy.Units.Count; u++)
            {
                if (!convoy.Units[u].IsAlive) continue;
                float d2 = s.Position.DistanceSquaredTo(convoy.Units[u].Position);
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    closest = convoy.Units[u];
                }
            }

            if (closest == null) continue;

            if (bestD2 <= 26f * 26f)
            {
                convoy.Scrap += s.Value;
                SpawnFloatingText(closest.Position + new Vector2(0f, -14f), $"+{s.Value}", new Color(1.0f, 0.86f, 0.34f));
                s.Active = false;
                continue;
            }

            if (bestD2 <= magnetR2)
            {
                Vector2 dir = (closest.Position - s.Position).Normalized();
                float pullSpeed = Mathf.Lerp(170f, 440f, 1f - Mathf.Sqrt(bestD2) / magnetR);
                s.Position += dir * pullSpeed * dt;
            }
        }
    }

    private void UpdateEffects(float dt)
    {
        for (int i = 0; i < MaxEffects; i++)
        {
            var fx = Effects[i];
            if (!fx.Active) continue;
            fx.Age += dt;
            if (fx.Age >= fx.Duration)
            {
                fx.Active = false;
            }
        }
    }

    // =========================================================================
    // HELPERS: EXPLOSIONS, CHAIN LIGHTNING, SPAWNING
    // =========================================================================

    private void TriggerExplosion(
        Vector2 pos,
        float radius,
        float damage,
        EnemySystem enemies,
        GroundDecalLayer decals,
        Color color,
        bool ignite = false)
    {
        SpawnExplosionFlash(pos, 8f, radius, color, 0.24f);
        SpawnRing(pos, 10f, radius * 1.15f, color, 3.6f, 0.28f);
        decals.AddSplat(pos, radius * 0.42f, new Color(0.10f, 0.08f, 0.07f, 0.35f), 14f);

        DamageEnemiesInRadius(pos, radius, damage, ignite, slow: false, knockback: 180f, enemies);
    }

    private void DamageEnemiesInRadius(
        Vector2 center,
        float radius,
        float damage,
        bool ignite,
        bool slow,
        float knockback,
        EnemySystem enemies)
    {
        enemies.QueryGrid(center, radius + 16f, _aoeBuf);
        for (int q = 0; q < _aoeBuf.Count; q++)
        {
            int idx = _aoeBuf[q];
            var e = enemies.Enemies[idx];
            if (!e.Active) continue;

            float r = radius + e.Radius;
            Vector2 delta = e.Position - center;
            float d2 = delta.LengthSquared();
            if (d2 > r * r) continue;

            Vector2 dir = d2 > 0.01f ? delta / Mathf.Sqrt(d2) : Vector2.Right;
            enemies.ApplyDamage(idx, damage, ignite, slow, dir);
            if (knockback > 0f && e.Active)
            {
                enemies.LaunchEnemy(idx, dir * (knockback / Mathf.Max(0.7f, e.Mass)), 110f, (float)GD.RandRange(-12, 12));
            }
        }
    }

    private void DamageEnemiesAlongLine(Vector2 a, Vector2 b, float halfWidth, float damage, bool ignite, EnemySystem enemies)
    {
        Vector2 ab = b - a;
        float lenSq = ab.LengthSquared();
        if (lenSq < 1f) return;

        for (int i = 0; i < EnemySystem.PoolSize; i++)
        {
            var e = enemies.Enemies[i];
            if (!e.Active) continue;

            float t = Mathf.Clamp((e.Position - a).Dot(ab) / lenSq, 0f, 1f);
            Vector2 closest = a + ab * t;
            float r = halfWidth + e.Radius;
            if (e.Position.DistanceSquaredTo(closest) <= r * r)
            {
                enemies.ApplyDamage(i, damage, ignite, slow: false, hitDir: ab.Normalized());
            }
        }
    }

    private void TriggerChainLightning(int startIdx, float damage, int jumps, EnemySystem enemies)
    {
        if (startIdx < 0 || startIdx >= EnemySystem.PoolSize) return;
        int current = startIdx;
        Vector2 fromPos = enemies.Enemies[startIdx].Position;

        var visited = new HashSet<int> { startIdx };
        for (int j = 0; j < jumps; j++)
        {
            enemies.QueryGrid(fromPos, 125f, _chainBuf);
            int best = -1;
            float bestD2 = 125f * 125f;

            for (int q = 0; q < _chainBuf.Count; q++)
            {
                int cand = _chainBuf[q];
                if (visited.Contains(cand)) continue;
                var e = enemies.Enemies[cand];
                if (!e.Active) continue;
                float d2 = fromPos.DistanceSquaredTo(e.Position);
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    best = cand;
                }
            }

            if (best < 0) break;
            visited.Add(best);
            Vector2 nextPos = enemies.Enemies[best].Position;
            SpawnBeam(fromPos, nextPos, new Color(0.54f, 0.94f, 1.0f, 0.95f), 2.5f, 0.14f);
            enemies.ApplyDamage(best, damage, ignite: false, slow: false, hitDir: (nextPos - fromPos).Normalized());
            current = best;
            fromPos = nextPos;
            damage *= 0.80f;
        }
    }

    private void SpawnPlayerProjectile(
        ProjectileKind kind,
        Vector2 pos,
        Vector2 vel,
        float damage,
        float radius,
        float splashRadius,
        float maxLife,
        Color color,
        bool burn,
        bool chain,
        bool homing = false)
    {
        for (int i = 0; i < MaxProjectiles; i++)
        {
            if (Projectiles[i].Active) continue;
            var p = Projectiles[i];
            p.Active = true;
            p.IsEnemy = false;
            p.Kind = kind;
            p.Position = pos;
            p.Velocity = vel;
            p.TargetPos = Vector2.Zero;
            p.Damage = damage;
            p.Radius = radius;
            p.SplashRadius = splashRadius;
            p.Life = 0f;
            p.MaxLife = maxLife;
            p.Color = color;
            p.ApplyBurn = burn;
            p.ApplyChainLightning = chain;
            p.Homing = homing;
            return;
        }
    }

    private void SpawnMortarShell(Vector2 origin, Vector2 targetPos, float damage, float splashRadius, Color color, bool burn)
    {
        float dist = origin.DistanceTo(targetPos);
        float flightTime = Mathf.Clamp(dist / 260f, 0.30f, 0.85f);
        Vector2 vel = (targetPos - origin) / flightTime;

        for (int i = 0; i < MaxProjectiles; i++)
        {
            if (Projectiles[i].Active) continue;
            var p = Projectiles[i];
            p.Active = true;
            p.IsEnemy = false;
            p.Kind = ProjectileKind.MortarShell;
            p.Position = origin;
            p.Velocity = vel;
            p.TargetPos = targetPos;
            p.Damage = damage;
            p.Radius = 5.5f;
            p.SplashRadius = splashRadius;
            p.Life = 0f;
            p.MaxLife = flightTime;
            p.Color = color;
            p.ApplyBurn = burn;
            p.ApplyChainLightning = false;
            p.Homing = false;
            return;
        }
    }

    private void SpawnAcidPool(Vector2 pos, float radius, float dps)
    {
        var pool = AcidPools[_acidCursor];
        _acidCursor = (_acidCursor + 1) % MaxAcidPools;
        pool.Active = true;
        pool.Position = pos;
        pool.Radius = radius;
        pool.DamagePerSec = dps;
        pool.Age = 0f;
        pool.Duration = 4.5f;
        pool.Seed = GD.Randf() * 100f;
    }

    private void SpawnScrapDrop(Vector2 pos, int value, Vector2 pushDir)
    {
        for (int i = 0; i < MaxScraps; i++)
        {
            if (Scraps[i].Active) continue;
            var s = Scraps[i];
            s.Active = true;
            s.Position = pos;
            Vector2 scatter = Vector2.FromAngle(GD.Randf() * Mathf.Tau) * (float)GD.RandRange(25, 70);
            s.Velocity = scatter + pushDir.LimitLength(60f);
            s.Angle = GD.Randf() * Mathf.Tau;
            s.Value = Mathf.Max(1, value);
            s.Age = 0f;
            return;
        }
    }

    public void SpawnRing(Vector2 pos, float startR, float endR, Color color, float width, float duration)
    {
        var fx = Effects[_effectCursor];
        _effectCursor = (_effectCursor + 1) % MaxEffects;
        fx.Active = true;
        fx.Kind = EffectKind.Ring;
        fx.StartPos = pos;
        fx.EndPos = pos;
        fx.StartRadius = startR;
        fx.EndRadius = endR;
        fx.Width = width;
        fx.Age = 0f;
        fx.Duration = duration;
        fx.Color = color;
        fx.Text = "";
    }

    public void SpawnBeam(Vector2 start, Vector2 end, Color color, float width, float duration)
    {
        var fx = Effects[_effectCursor];
        _effectCursor = (_effectCursor + 1) % MaxEffects;
        fx.Active = true;
        fx.Kind = EffectKind.Beam;
        fx.StartPos = start;
        fx.EndPos = end;
        fx.Width = width;
        fx.Age = 0f;
        fx.Duration = duration;
        fx.Color = color;
        fx.Text = "";
    }

    public void SpawnExplosionFlash(Vector2 pos, float startR, float endR, Color color, float duration)
    {
        var fx = Effects[_effectCursor];
        _effectCursor = (_effectCursor + 1) % MaxEffects;
        fx.Active = true;
        fx.Kind = EffectKind.Explosion;
        fx.StartPos = pos;
        fx.EndPos = pos;
        fx.StartRadius = startR;
        fx.EndRadius = endR;
        fx.Age = 0f;
        fx.Duration = duration;
        fx.Color = color;
        fx.Text = "";
    }

    public void SpawnFloatingText(Vector2 pos, string text, Color color)
    {
        var fx = Effects[_effectCursor];
        _effectCursor = (_effectCursor + 1) % MaxEffects;
        fx.Active = true;
        fx.Kind = EffectKind.FloatingText;
        fx.StartPos = pos;
        fx.EndPos = pos + new Vector2(0f, -26f);
        fx.Age = 0f;
        fx.Duration = 0.72f;
        fx.Color = color;
        fx.Text = text;
    }

    private void SpawnMuzzleFlash(Vector2 pos, Color color)
    {
        var fx = Effects[_effectCursor];
        _effectCursor = (_effectCursor + 1) % MaxEffects;
        fx.Active = true;
        fx.Kind = EffectKind.MuzzleFlash;
        fx.StartPos = pos;
        fx.StartRadius = 5.5f;
        fx.Age = 0f;
        fx.Duration = 0.06f;
        fx.Color = color;
        fx.Text = "";
    }
}
