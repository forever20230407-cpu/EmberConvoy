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
/// 战斗结算系统：负责武器索敌开火、车体撞击击飞、弹道命中、酸液腐蚀、废铁磁吸及特效池维护。
/// </summary>
public sealed class CombatSystem
{
    public const int MaxProjectiles = 320;
    public const int MaxScraps = 300;
    public const int MaxAcidPools = 40;
    public const int MaxEffects = 200;

    public ProjectileEntity[] Projectiles { get; } = CreatePool<ProjectileEntity>(MaxProjectiles);
    public ScrapDropEntity[] Scraps { get; } = CreatePool<ScrapDropEntity>(MaxScraps);
    public AcidPoolEntity[] AcidPools { get; } = CreatePool<AcidPoolEntity>(MaxAcidPools);
    public VisualEffectEntity[] Effects { get; } = CreatePool<VisualEffectEntity>(MaxEffects);

    private readonly List<int> _queryBuffer = new(96);
    private readonly List<int> _aoeBuffer = new(96);
    private readonly List<int> _chainBuffer = new(32);
    private readonly HashSet<int> _chainVisited = new(8);
    private readonly bool[] _aliveSnapshot = new bool[16];

    private int _effectCursor;
    private int _acidCursor;
    private float _acidTickTimer;

    public event Action<float>? OnShakeRequested;
    public event Action<Vector2, bool, bool>? OnRamImpactAudio;
    public event Action<Vector2>? OnShockwaveAudio;

    private static T[] CreatePool<T>(int capacity) where T : new()
    {
        var pool = new T[capacity];
        for (int i = 0; i < capacity; i++)
        {
            pool[i] = new T();
        }
        return pool;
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

        Color splatColor = enemy.Kind == EnemyKind.Boomer
            ? new Color(0.14f, 0.11f, 0.09f, 0.48f)
            : new Color(0.24f, 0.36f, 0.14f, 0.42f);
        decals.AddSplat(enemy.Position, enemy.Radius * 0.95f, splatColor, 14f);

        if (GD.Randf() <= enemy.Spec.ScrapDropChance)
        {
            SpawnScrapDrop(enemy.Position, enemy.Spec.ScrapDrop, killDir);
        }
    }

    public void HandleBoomerDetonated(
        Vector2 position,
        float radius,
        float enemyDamage,
        float convoyDamage,
        ConvoyController convoy,
        EnemySystem enemies,
        GroundDecalLayer decals)
    {
        TriggerExplosion(position, radius, enemyDamage, enemies, decals, new Color(1f, 0.42f, 0.14f, 0.95f));
        OnShockwaveAudio?.Invoke(position);
        OnShakeRequested?.Invoke(0.32f);
        SpawnFloatingText(position, "油罐自爆!", new Color(1f, 0.56f, 0.18f));

        for (int i = 0; i < convoy.Units.Count; i++)
        {
            ConvoyUnit unit = convoy.Units[i];
            if (!unit.IsAlive)
            {
                continue;
            }

            float hitRadius = radius + unit.Spec.CollisionRadius * 0.5f;
            if (unit.Position.DistanceSquaredTo(position) <= hitRadius * hitRadius)
            {
                bool isArmoredRammer = unit.IsMainTractor || unit.CarriageType == CarriageType.Saw;
                float actualDamage = isArmoredRammer ? convoyDamage * 0.55f : convoyDamage;
                unit.ApplyDamage(actualDamage);
            }
        }
    }

    public void HandleSpitterFired(Vector2 origin, Vector2 targetPos, float damage)
    {
        float flightTime = Mathf.Clamp(origin.DistanceTo(targetPos) / 230f, 0.35f, 1.0f);
        Vector2 velocity = (targetPos - origin) / flightTime;

        SpawnProjectile(
            isEnemy: true,
            kind: ProjectileKind.AcidGlob,
            position: origin,
            velocity: velocity,
            damage: damage,
            radius: 4.5f,
            splashRadius: 40f,
            maxLife: flightTime,
            color: new Color(0.54f, 1f, 0.24f),
            targetPos: targetPos);
    }

    public int CollectAllRemainingScrap(ConvoyController convoy)
    {
        int totalValue = 0;
        for (int i = 0; i < MaxScraps; i++)
        {
            if (Scraps[i].Active)
            {
                totalValue += Scraps[i].Value;
                Scraps[i].Active = false;
            }
        }

        convoy.Scrap += totalValue;
        return totalValue;
    }

    /// <summary>
    /// 推进单帧全部战斗交互并在帧末检测是否有车厢损毁。
    /// </summary>
    public void Update(ConvoyController convoy, EnemySystem enemies, ArenaBounds arena, GroundDecalLayer decals, float deltaTime)
    {
        int snapshotCount = Mathf.Min(convoy.Units.Count, _aliveSnapshot.Length);
        for (int i = 0; i < snapshotCount; i++)
        {
            _aliveSnapshot[i] = convoy.Units[i].IsAlive;
        }

        UpdateConvoyWeapons(convoy, enemies, deltaTime);
        UpdateVehicleEnemyCollisions(convoy, enemies);
        UpdateProjectiles(enemies, arena, decals, deltaTime);
        UpdateAcidPools(convoy, deltaTime);
        UpdateScraps(convoy, arena, deltaTime);
        UpdateEffects(deltaTime);

        convoy.NotifyPotentialUnitDeaths(_aliveSnapshot);
    }

    private void UpdateConvoyWeapons(ConvoyController convoy, EnemySystem enemies, float deltaTime)
    {
        for (int i = 0; i < convoy.Units.Count; i++)
        {
            ConvoyUnit unit = convoy.Units[i];
            if (!unit.IsAlive)
            {
                continue;
            }

            unit.FireCooldown = Mathf.Max(0f, unit.FireCooldown - deltaTime);

            int targetIndex = enemies.FindNearestEnemy(unit.Position, unit.Spec.WeaponRange);
            if (targetIndex < 0)
            {
                unit.TurretAngle = Mathf.LerpAngle(unit.TurretAngle, unit.Angle, 5f * deltaTime);
                continue;
            }

            float aimAngle = (enemies.Enemies[targetIndex].Position - unit.Position).Angle();
            unit.TurretAngle = Mathf.LerpAngle(unit.TurretAngle, aimAngle, 15f * deltaTime);

            if (unit.FireCooldown > 0f)
            {
                continue;
            }

            float effectiveFireRate = Mathf.Max(0.5f, unit.BuffFireRateMul);
            unit.FireCooldown = Mathf.Max(0.06f, unit.Spec.FireInterval / effectiveFireRate);
            unit.TurretRecoil = 2.6f;
            FireUnitWeapon(unit, targetIndex, enemies);
        }
    }

    private void FireUnitWeapon(ConvoyUnit unit, int targetIndex, EnemySystem enemies)
    {
        EnemyEntity target = enemies.Enemies[targetIndex];
        Vector2 muzzle = unit.GetMuzzleWorldPos();
        Vector2 toTarget = target.Position - muzzle;
        Vector2 aimDir = toTarget.LengthSquared() > 1f
            ? toTarget.Normalized()
            : Vector2.FromAngle(unit.TurretAngle);

        float aimAngle = aimDir.Angle();
        float damage = unit.Spec.BaseDamage;
        bool applyBurn = unit.BuffElementLevel >= 1;
        bool applyChain = unit.BuffElementLevel >= 2;

        AllocateEffect(EffectKind.MuzzleFlash, muzzle, muzzle, 5.5f, 0f, 0f, 0.06f, unit.Spec.AccentColor);

        switch (unit.Spec.Weapon)
        {
            case WeaponPattern.MainFlak or WeaponPattern.SawFlak:
                FireProjectileFan(
                    ProjectileKind.Pellet, muzzle, aimAngle, count: 2, spreadRad: 0.11f, speed: 440f,
                    damage, radius: 3.2f, splashRadius: 0f, life: 0.45f,
                    new Color(1f, 0.78f, 0.34f), applyBurn, applyChain);
                break;

            case WeaponPattern.SawShock:
                FireProjectileFan(
                    ProjectileKind.Pellet, muzzle, aimAngle, count: 3, spreadRad: 0.14f, speed: 460f,
                    damage, radius: 3.8f, splashRadius: 28f, life: 0.50f,
                    new Color(1f, 0.58f, 0.22f), applyBurn, applyChain);
                break;

            case WeaponPattern.SawMortar:
                float mortarFlightTime = Mathf.Clamp(muzzle.DistanceTo(target.Position) / 260f, 0.30f, 0.85f);
                Vector2 mortarVelocity = (target.Position - muzzle) / mortarFlightTime;
                SpawnProjectile(
                    isEnemy: false,
                    kind: ProjectileKind.MortarShell,
                    position: muzzle,
                    velocity: mortarVelocity,
                    damage: damage,
                    radius: 5.5f,
                    splashRadius: 72f,
                    maxLife: mortarFlightTime,
                    color: new Color(1f, 0.48f, 0.18f),
                    applyBurn: applyBurn,
                    targetPos: target.Position);
                break;

            case WeaponPattern.TwinMachineGun:
                Vector2 barrelSideOffset = aimDir.Orthogonal() * 3.5f;
                for (int side = -1; side <= 1; side += 2)
                {
                    SpawnProjectile(
                        isEnemy: false,
                        kind: ProjectileKind.Bullet,
                        position: muzzle + barrelSideOffset * side,
                        velocity: aimDir * 560f,
                        damage: damage,
                        radius: 2.8f,
                        splashRadius: 0f,
                        maxLife: 0.65f,
                        color: new Color(1f, 0.94f, 0.55f),
                        applyBurn: applyBurn,
                        applyChainLightning: applyChain);
                }
                break;

            case WeaponPattern.GatlingFan:
                FireProjectileFan(
                    ProjectileKind.Bullet, muzzle, aimAngle, count: 3, spreadRad: 0.085f, speed: 610f,
                    damage, radius: 3.0f, splashRadius: 0f, life: 0.68f,
                    new Color(0.86f, 1f, 0.48f), applyBurn, applyChain, jitterRad: 0.025f);
                break;

            case WeaponPattern.LaserMissile:
                Vector2 laserEnd = muzzle + aimDir * unit.Spec.WeaponRange;
                SpawnBeam(muzzle, laserEnd, new Color(0.38f, 0.96f, 1f, 0.95f), 4.5f, 0.16f);
                DamageEnemiesAlongLine(muzzle, laserEnd, halfWidth: 14f, damage, applyBurn, enemies);

                if (applyChain)
                {
                    TriggerChainLightning(targetIndex, damage * 0.45f, jumps: 2, enemies);
                }

                FireProjectileFan(
                    ProjectileKind.Missile, muzzle, aimAngle, count: 2, spreadRad: 0.42f, speed: 320f,
                    damage * 0.85f, radius: 4.2f, splashRadius: 46f, life: 1.35f,
                    new Color(1f, 0.52f, 0.24f), applyBurn, applyChain, homing: true);
                break;

            case WeaponPattern.ArcZap:
                FireTargetedBeam(
                    muzzle, targetIndex, target.Position, aimDir, damage,
                    new Color(1f, 0.88f, 0.32f, 0.95f), width: 2.6f, duration: 0.13f,
                    ignite: applyBurn, slow: true, chainJumps: applyChain ? 2 : 0, chainDamageMul: 0.55f, enemies);
                break;

            case WeaponPattern.EmpPulse:
                FireRadialPulse(
                    unit.Position, startRadius: 16f, endRadius: unit.Spec.WeaponRange * 0.72f,
                    new Color(0.44f, 0.94f, 1f, 0.88f), width: 4.2f, duration: 0.34f,
                    damage, ignite: applyBurn, knockback: 90f, enemies);
                break;

            case WeaponPattern.PlasmaOverload:
                SpawnExplosionFlash(
                    unit.Position, 16f, unit.Spec.WeaponRange * 0.40f,
                    new Color(0.32f, 0.96f, 0.86f, 0.38f), 0.24f);
                FireRadialPulse(
                    unit.Position, startRadius: 20f, endRadius: unit.Spec.WeaponRange * 0.78f,
                    new Color(0.35f, 1f, 0.86f, 0.94f), width: 5.5f, duration: 0.38f,
                    damage, ignite: true, knockback: 185f, enemies);
                break;

            case WeaponPattern.MedicBeam:
                FireTargetedBeam(
                    muzzle, targetIndex, target.Position, aimDir, damage,
                    new Color(0.36f, 1f, 0.74f, 0.92f), width: 2.4f, duration: 0.13f,
                    ignite: applyBurn, slow: false, chainJumps: 0, chainDamageMul: 0f, enemies);
                break;

            case WeaponPattern.BurnBeam:
                FireTargetedBeam(
                    muzzle, targetIndex, target.Position, aimDir, damage,
                    new Color(0.45f, 1f, 0.82f, 0.95f), width: 3.4f, duration: 0.16f,
                    ignite: true, slow: false, chainJumps: 1, chainDamageMul: 0.40f, enemies);
                break;

            case WeaponPattern.PrismChain:
                FireTargetedBeam(
                    muzzle, targetIndex, target.Position, aimDir, damage,
                    new Color(0.62f, 1f, 0.90f, 0.96f), width: 4.0f, duration: 0.18f,
                    ignite: true, slow: false, chainJumps: 3, chainDamageMul: 0.70f, enemies);
                break;
        }
    }

    private void FireProjectileFan(
        ProjectileKind kind,
        Vector2 muzzle,
        float centerAngle,
        int count,
        float spreadRad,
        float speed,
        float damage,
        float radius,
        float splashRadius,
        float life,
        Color color,
        bool burn,
        bool chain,
        float jitterRad = 0f,
        bool homing = false)
    {
        int step = count == 2 ? 2 : 1;
        for (int k = -1; k <= 1; k += step)
        {
            float jitterOffset = jitterRad > 0f ? (float)GD.RandRange(-jitterRad, jitterRad) : 0f;
            float angle = centerAngle + k * spreadRad + jitterOffset;

            SpawnProjectile(
                isEnemy: false,
                kind: kind,
                position: muzzle,
                velocity: Vector2.FromAngle(angle) * speed,
                damage: damage,
                radius: radius,
                splashRadius: splashRadius,
                maxLife: life,
                color: color,
                applyBurn: burn,
                applyChainLightning: chain,
                homing: homing);
        }
    }

    private void FireTargetedBeam(
        Vector2 muzzle,
        int targetIndex,
        Vector2 targetPos,
        Vector2 aimDir,
        float damage,
        Color color,
        float width,
        float duration,
        bool ignite,
        bool slow,
        int chainJumps,
        float chainDamageMul,
        EnemySystem enemies)
    {
        SpawnBeam(muzzle, targetPos, color, width, duration);
        enemies.ApplyDamage(targetIndex, damage, ignite, slow, aimDir);

        if (chainJumps > 0)
        {
            TriggerChainLightning(targetIndex, damage * chainDamageMul, chainJumps, enemies);
        }
    }

    private void FireRadialPulse(
        Vector2 center,
        float startRadius,
        float endRadius,
        Color color,
        float width,
        float duration,
        float damage,
        bool ignite,
        float knockback,
        EnemySystem enemies)
    {
        SpawnRing(center, startRadius, endRadius, color, width, duration);
        OnShockwaveAudio?.Invoke(center);
        DamageEnemiesInRadius(center, endRadius, damage, ignite, slow: true, knockback, enemies);
    }

    private void UpdateVehicleEnemyCollisions(ConvoyController convoy, EnemySystem enemies)
    {
        for (int i = 0; i < convoy.Units.Count; i++)
        {
            ConvoyUnit unit = convoy.Units[i];
            if (!unit.IsAlive)
            {
                continue;
            }

            bool isWhipCrushing = unit.Spec.IsWhipSpecialist && unit.IsWhipCrushing;
            float extraRadius = isWhipCrushing ? 14f + (unit.Tier - 1) * 4f : 3f;
            float crushRadius = unit.Spec.CollisionRadius + extraRadius;

            enemies.QueryGrid(unit.Position, crushRadius + 16f, _queryBuffer);
            for (int q = 0; q < _queryBuffer.Count; q++)
            {
                int enemyIndex = _queryBuffer[q];
                TryResolveUnitEnemyCollision(unit, enemyIndex, crushRadius, isWhipCrushing, convoy.IsNitroActive, enemies);
            }
        }
    }

    private void TryResolveUnitEnemyCollision(
        ConvoyUnit unit,
        int enemyIndex,
        float crushRadius,
        bool isWhipCrushing,
        bool isNitroActive,
        EnemySystem enemies)
    {
        EnemyEntity enemy = enemies.Enemies[enemyIndex];
        if (!enemy.Active || enemy.IsLaunched)
        {
            return;
        }

        Vector2 delta = enemy.Position - unit.Position;
        float hitDistance = crushRadius + enemy.Radius;
        float distanceSq = delta.LengthSquared();

        if (distanceSq > hitDistance * hitDistance)
        {
            return;
        }

        Vector2 hitNormal = distanceSq > 0.01f
            ? delta / Mathf.Sqrt(distanceSq)
            : Vector2.FromAngle(unit.Angle);

        float closingSpeed = Mathf.Max(0f, (unit.Velocity - enemy.Velocity).Dot(hitNormal));
        bool canRam = isWhipCrushing
            || (unit.IsMainTractor && closingSpeed >= 52f)
            || (unit.Spec.IsWhipSpecialist && closingSpeed >= 68f)
            || (isNitroActive && closingSpeed >= 58f);

        if (canRam)
        {
            ApplyRamImpact(unit, enemyIndex, enemy, hitNormal, closingSpeed, isWhipCrushing, isNitroActive, enemies);
        }
        else if (enemy.DamageCooldown <= 0f)
        {
            enemy.DamageCooldown = 0.65f;
            unit.ApplyDamage(enemy.ContactDamage);
            enemy.Position += hitNormal * 6f;
        }
    }

    private void ApplyRamImpact(
        ConvoyUnit unit,
        int enemyIndex,
        EnemyEntity enemy,
        Vector2 hitNormal,
        float closingSpeed,
        bool isWhipCrushing,
        bool isNitroActive,
        EnemySystem enemies)
    {
        float speedScale = Mathf.Clamp(closingSpeed / 120f, 0.75f, 1.85f);
        float whipMultiplier = isWhipCrushing ? 1.45f : 1f;
        float nitroDmgMultiplier = isNitroActive ? 1.30f : 1f;
        float ramDamage = unit.Spec.RamDamage * speedScale * whipMultiplier * nitroDmgMultiplier;

        bool isFatal = enemy.Hp <= ramDamage;

        float nitroKbMultiplier = isNitroActive ? 1.25f : 1f;
        float knockbackSpeed = (unit.Spec.RamKnockback / Mathf.Max(0.6f, enemy.Mass)) * nitroKbMultiplier;
        Vector2 launchDir = (hitNormal + unit.Velocity.Normalized() * 0.55f).Normalized();

        // 先设置浮空状态再结算伤害，确保被撞飞的非自爆怪在落地时再结算死亡。
        enemies.LaunchEnemy(
            enemyIndex,
            launchDir * knockbackSpeed,
            (float)GD.RandRange(125, 195),
            (float)GD.RandRange(-16, 16));
        enemies.ApplyDamage(enemyIndex, ramDamage, ignite: unit.BuffElementLevel >= 1, hitDir: hitNormal);

        unit.BounceVelZ = Mathf.Max(unit.BounceVelZ, 26f);

        bool isHeavyImpact = enemy.Kind == EnemyKind.Brute || isWhipCrushing;
        OnRamImpactAudio?.Invoke(enemy.Position, isHeavyImpact, isFatal);

        float shakeAmount = enemy.Kind == EnemyKind.Brute ? 0.24f : isWhipCrushing ? 0.14f : 0.09f;
        OnShakeRequested?.Invoke(shakeAmount);

        if (enemy.Kind == EnemyKind.Brute && !isFatal && enemy.DamageCooldown <= 0f)
        {
            enemy.DamageCooldown = 0.60f;
            unit.ApplyDamage(enemy.ContactDamage * 0.45f);
        }
    }

    private void UpdateProjectiles(EnemySystem enemies, ArenaBounds arena, GroundDecalLayer decals, float deltaTime)
    {
        for (int i = 0; i < MaxProjectiles; i++)
        {
            ProjectileEntity projectile = Projectiles[i];
            if (!projectile.Active)
            {
                continue;
            }

            UpdateSingleProjectile(projectile, enemies, arena, decals, deltaTime);
        }
    }

    private void UpdateSingleProjectile(
        ProjectileEntity projectile,
        EnemySystem enemies,
        ArenaBounds arena,
        GroundDecalLayer decals,
        float deltaTime)
    {
        projectile.Life += deltaTime;

        if (!projectile.IsEnemy && projectile.Homing)
        {
            int nearIndex = enemies.FindNearestEnemy(projectile.Position, 260f);
            if (nearIndex >= 0)
            {
                Vector2 desiredVelocity = (enemies.Enemies[nearIndex].Position - projectile.Position).Normalized()
                    * projectile.Velocity.Length();
                projectile.Velocity = projectile.Velocity.Lerp(desiredVelocity, 7.5f * deltaTime);
            }
        }

        projectile.Position += projectile.Velocity * deltaTime;

        if (projectile.Life >= projectile.MaxLife)
        {
            HandleProjectileExpired(projectile, enemies, decals);
            projectile.Active = false;
            return;
        }

        if (projectile.IsEnemy || projectile.Kind == ProjectileKind.MortarShell)
        {
            return;
        }

        if (arena.IsOutside(projectile.Position, -24f))
        {
            projectile.Active = false;
            return;
        }

        TryHitEnemyWithProjectile(projectile, enemies, decals);
    }

    private void HandleProjectileExpired(ProjectileEntity projectile, EnemySystem enemies, GroundDecalLayer decals)
    {
        if (projectile.Kind == ProjectileKind.AcidGlob)
        {
            SpawnAcidPool(projectile.TargetPos, projectile.SplashRadius, projectile.Damage);
            SpawnRing(projectile.TargetPos, 6f, projectile.SplashRadius, new Color(0.55f, 1f, 0.24f, 0.72f), 2.4f, 0.28f);
        }
        else if (projectile.Kind == ProjectileKind.MortarShell)
        {
            TriggerExplosion(
                projectile.Position,
                projectile.SplashRadius,
                projectile.Damage,
                enemies,
                decals,
                new Color(1f, 0.52f, 0.16f, 0.94f),
                projectile.ApplyBurn);
            OnShockwaveAudio?.Invoke(projectile.Position);
            OnShakeRequested?.Invoke(0.20f);
        }
    }

    private void TryHitEnemyWithProjectile(ProjectileEntity projectile, EnemySystem enemies, GroundDecalLayer decals)
    {
        enemies.QueryGrid(projectile.Position, projectile.Radius + 16f, _queryBuffer);

        for (int q = 0; q < _queryBuffer.Count; q++)
        {
            int enemyIndex = _queryBuffer[q];
            EnemyEntity enemy = enemies.Enemies[enemyIndex];
            float hitRadius = projectile.Radius + enemy.Radius;

            if (!enemy.CanBeHit || projectile.Position.DistanceSquaredTo(enemy.Position) > hitRadius * hitRadius)
            {
                continue;
            }

            if (projectile.SplashRadius > 1f)
            {
                TriggerExplosion(
                    projectile.Position,
                    projectile.SplashRadius,
                    projectile.Damage,
                    enemies,
                    decals,
                    projectile.Color,
                    projectile.ApplyBurn);
            }
            else
            {
                enemies.ApplyDamage(
                    enemyIndex,
                    projectile.Damage,
                    ignite: projectile.ApplyBurn,
                    hitDir: projectile.Velocity.Normalized());

                if (projectile.ApplyChainLightning)
                {
                    TriggerChainLightning(enemyIndex, projectile.Damage * 0.45f, jumps: 2, enemies);
                }
            }

            projectile.Active = false;
            break;
        }
    }

    private void UpdateAcidPools(ConvoyController convoy, float deltaTime)
    {
        _acidTickTimer -= deltaTime;
        bool shouldTickDamage = _acidTickTimer <= 0f;
        if (shouldTickDamage)
        {
            _acidTickTimer = 0.45f;
        }

        for (int i = 0; i < MaxAcidPools; i++)
        {
            AcidPoolEntity pool = AcidPools[i];
            if (!pool.Active)
            {
                continue;
            }

            pool.Age += deltaTime;
            if (pool.Age >= pool.Duration)
            {
                pool.Active = false;
                continue;
            }

            if (!shouldTickDamage)
            {
                continue;
            }

            for (int u = 0; u < convoy.Units.Count; u++)
            {
                ConvoyUnit unit = convoy.Units[u];
                if (!unit.IsAlive)
                {
                    continue;
                }

                float hitRadius = pool.Radius + unit.Spec.CollisionRadius * 0.6f;
                if (unit.Position.DistanceSquaredTo(pool.Position) <= hitRadius * hitRadius)
                {
                    unit.ApplyDamage(pool.DamagePerSec * 0.45f);
                }
            }
        }
    }

    private void UpdateScraps(ConvoyController convoy, ArenaBounds arena, float deltaTime)
    {
        float magnetRadius = convoy.GetTotalMagnetRadius();
        float magnetRadiusSq = magnetRadius * magnetRadius;

        for (int i = 0; i < MaxScraps; i++)
        {
            ScrapDropEntity scrap = Scraps[i];
            if (!scrap.Active)
            {
                continue;
            }

            UpdateSingleScrap(scrap, convoy, arena, magnetRadius, magnetRadiusSq, deltaTime);
        }
    }

    private void UpdateSingleScrap(
        ScrapDropEntity scrap,
        ConvoyController convoy,
        ArenaBounds arena,
        float magnetRadius,
        float magnetRadiusSq,
        float deltaTime)
    {
        scrap.Age += deltaTime;
        scrap.Position = arena.ClampPoint(scrap.Position + scrap.Velocity * deltaTime, 10f);
        scrap.Velocity *= Mathf.Exp(-6.5f * deltaTime);

        ConvoyUnit? nearestUnit = convoy.FindNearestAlive(scrap.Position, out float bestDistanceSq);
        if (nearestUnit == null)
        {
            return;
        }

        if (bestDistanceSq <= 26f * 26f)
        {
            convoy.Scrap += scrap.Value;
            scrap.Active = false;
            SpawnFloatingText(
                nearestUnit.Position + new Vector2(0f, -14f),
                $"+{scrap.Value}",
                new Color(1f, 0.86f, 0.34f));
            return;
        }

        if (bestDistanceSq <= magnetRadiusSq)
        {
            float distance = Mathf.Sqrt(bestDistanceSq);
            float pullFactor = 1f - distance / magnetRadius;
            float pullSpeed = Mathf.Lerp(170f, 440f, pullFactor);
            Vector2 pullDir = (nearestUnit.Position - scrap.Position).Normalized();
            scrap.Position += pullDir * (pullSpeed * deltaTime);
        }
    }

    private void UpdateEffects(float deltaTime)
    {
        for (int i = 0; i < MaxEffects; i++)
        {
            VisualEffectEntity effect = Effects[i];
            if (!effect.Active)
            {
                continue;
            }

            effect.Age += deltaTime;
            if (effect.Age >= effect.Duration)
            {
                effect.Active = false;
            }
        }
    }

    private void TriggerExplosion(
        Vector2 position,
        float radius,
        float damage,
        EnemySystem enemies,
        GroundDecalLayer decals,
        Color color,
        bool ignite = false)
    {
        SpawnExplosionFlash(position, 8f, radius, color, 0.24f);
        SpawnRing(position, 10f, radius * 1.15f, color, 3.6f, 0.28f);
        decals.AddSplat(position, radius * 0.42f, new Color(0.10f, 0.08f, 0.07f, 0.35f), 14f);
        DamageEnemiesInRadius(position, radius, damage, ignite, slow: false, knockback: 180f, enemies);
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
        enemies.QueryGrid(center, radius + 16f, _aoeBuffer);

        for (int q = 0; q < _aoeBuffer.Count; q++)
        {
            int enemyIndex = _aoeBuffer[q];
            EnemyEntity enemy = enemies.Enemies[enemyIndex];
            if (!enemy.CanBeHit)
            {
                continue;
            }

            Vector2 delta = enemy.Position - center;
            float hitRadius = radius + enemy.Radius;
            float distanceSq = delta.LengthSquared();
            if (distanceSq > hitRadius * hitRadius)
            {
                continue;
            }

            Vector2 hitDir = distanceSq > 0.01f ? delta / Mathf.Sqrt(distanceSq) : Vector2.Right;
            enemies.ApplyDamage(enemyIndex, damage, ignite, slow, hitDir);

            if (knockback > 0f && enemy.Active)
            {
                Vector2 launchVel = hitDir * (knockback / Mathf.Max(0.7f, enemy.Mass));
                enemies.LaunchEnemy(enemyIndex, launchVel, 110f, (float)GD.RandRange(-12, 12));
            }
        }
    }

    private void DamageEnemiesAlongLine(
        Vector2 start,
        Vector2 end,
        float halfWidth,
        float damage,
        bool ignite,
        EnemySystem enemies)
    {
        Vector2 segment = end - start;
        float lengthSq = segment.LengthSquared();
        if (lengthSq < 1f)
        {
            return;
        }

        Vector2 direction = segment.Normalized();
        for (int i = 0; i < EnemySystem.PoolSize; i++)
        {
            EnemyEntity enemy = enemies.Enemies[i];
            if (!enemy.CanBeHit)
            {
                continue;
            }

            float hitRadius = halfWidth + enemy.Radius;
            float projectionT = Mathf.Clamp((enemy.Position - start).Dot(segment) / lengthSq, 0f, 1f);
            Vector2 closestPoint = start + segment * projectionT;

            if (enemy.Position.DistanceSquaredTo(closestPoint) <= hitRadius * hitRadius)
            {
                enemies.ApplyDamage(i, damage, ignite, slow: false, hitDir: direction);
            }
        }
    }

    private void TriggerChainLightning(int startIndex, float damage, int jumps, EnemySystem enemies)
    {
        if (startIndex < 0 || startIndex >= EnemySystem.PoolSize)
        {
            return;
        }

        Vector2 currentPos = enemies.Enemies[startIndex].Position;
        _chainVisited.Clear();
        _chainVisited.Add(startIndex);

        for (int jump = 0; jump < jumps; jump++)
        {
            enemies.QueryGrid(currentPos, 125f, _chainBuffer);

            int bestIndex = -1;
            float bestDistanceSq = 125f * 125f;

            for (int q = 0; q < _chainBuffer.Count; q++)
            {
                int candidateIndex = _chainBuffer[q];
                if (_chainVisited.Contains(candidateIndex) || !enemies.Enemies[candidateIndex].CanBeHit)
                {
                    continue;
                }

                float distanceSq = currentPos.DistanceSquaredTo(enemies.Enemies[candidateIndex].Position);
                if (distanceSq < bestDistanceSq)
                {
                    bestDistanceSq = distanceSq;
                    bestIndex = candidateIndex;
                }
            }

            if (bestIndex < 0)
            {
                break;
            }

            _chainVisited.Add(bestIndex);
            Vector2 nextPos = enemies.Enemies[bestIndex].Position;

            SpawnBeam(currentPos, nextPos, new Color(0.54f, 0.94f, 1f, 0.95f), 2.5f, 0.14f);
            enemies.ApplyDamage(bestIndex, damage, hitDir: (nextPos - currentPos).Normalized());

            currentPos = nextPos;
            damage *= 0.80f;
        }
    }

    private void SpawnProjectile(
        bool isEnemy,
        ProjectileKind kind,
        Vector2 position,
        Vector2 velocity,
        float damage,
        float radius,
        float splashRadius,
        float maxLife,
        Color color,
        bool applyBurn = false,
        bool applyChainLightning = false,
        bool homing = false,
        Vector2 targetPos = default)
    {
        for (int i = 0; i < MaxProjectiles; i++)
        {
            if (Projectiles[i].Active)
            {
                continue;
            }

            ProjectileEntity projectile = Projectiles[i];
            projectile.Active = true;
            projectile.IsEnemy = isEnemy;
            projectile.Kind = kind;
            projectile.Position = position;
            projectile.Velocity = velocity;
            projectile.TargetPos = targetPos;
            projectile.Damage = damage;
            projectile.Radius = radius;
            projectile.SplashRadius = splashRadius;
            projectile.Life = 0f;
            projectile.MaxLife = maxLife;
            projectile.Color = color;
            projectile.ApplyBurn = applyBurn;
            projectile.ApplyChainLightning = applyChainLightning;
            projectile.Homing = homing;
            return;
        }
    }

    private void SpawnAcidPool(Vector2 position, float radius, float damagePerSec)
    {
        AcidPoolEntity pool = AcidPools[_acidCursor];
        _acidCursor = (_acidCursor + 1) % MaxAcidPools;

        pool.Active = true;
        pool.Position = position;
        pool.Radius = radius;
        pool.DamagePerSec = damagePerSec;
        pool.Age = 0f;
        pool.Duration = 4.5f;
        pool.Seed = GD.Randf() * 100f;
    }

    private void SpawnScrapDrop(Vector2 position, int value, Vector2 pushDir)
    {
        for (int i = 0; i < MaxScraps; i++)
        {
            if (Scraps[i].Active)
            {
                continue;
            }

            ScrapDropEntity scrap = Scraps[i];
            scrap.Active = true;
            scrap.Position = position;
            scrap.Age = 0f;
            scrap.Value = Mathf.Max(1, value);
            scrap.Angle = GD.Randf() * Mathf.Tau;

            Vector2 scatterVelocity = Vector2.FromAngle(GD.Randf() * Mathf.Tau) * (float)GD.RandRange(25, 70);
            scrap.Velocity = scatterVelocity + pushDir.LimitLength(60f);
            return;
        }
    }

    private void AllocateEffect(
        EffectKind kind,
        Vector2 startPos,
        Vector2 endPos,
        float startRadius,
        float endRadius,
        float width,
        float duration,
        Color color,
        string text = "")
    {
        VisualEffectEntity effect = Effects[_effectCursor];
        _effectCursor = (_effectCursor + 1) % MaxEffects;

        effect.Active = true;
        effect.Kind = kind;
        effect.StartPos = startPos;
        effect.EndPos = endPos;
        effect.StartRadius = startRadius;
        effect.EndRadius = endRadius;
        effect.Width = width;
        effect.Age = 0f;
        effect.Duration = duration;
        effect.Color = color;
        effect.Text = text;
    }

    public void SpawnRing(Vector2 position, float startRadius, float endRadius, Color color, float width, float duration)
    {
        AllocateEffect(EffectKind.Ring, position, position, startRadius, endRadius, width, duration, color);
    }

    public void SpawnBeam(Vector2 startPos, Vector2 endPos, Color color, float width, float duration)
    {
        AllocateEffect(EffectKind.Beam, startPos, endPos, 0f, 0f, width, duration, color);
    }

    public void SpawnExplosionFlash(Vector2 position, float startRadius, float endRadius, Color color, float duration)
    {
        AllocateEffect(EffectKind.Explosion, position, position, startRadius, endRadius, 0f, duration, color);
    }

    public void SpawnFloatingText(Vector2 position, string text, Color color)
    {
        AllocateEffect(
            EffectKind.FloatingText,
            position,
            position + new Vector2(0f, -26f),
            0f,
            0f,
            0f,
            0.72f,
            color,
            text);
    }
}
