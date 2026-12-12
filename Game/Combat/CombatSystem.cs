using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Arena;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Enemies;
using ConvoyArena.Enemies.Boss;
using ConvoyArena.Rendering;

namespace ConvoyArena.Combat;

/// <summary>
/// 战斗结算系统：负责武器索敌开火、车体撞击击飞、弹道命中、酸液腐蚀及废铁磁吸。
/// 武器弹道规格配置见 <see cref="WeaponConfig"/>，通用战斗数值见 <see cref="CombatConfig"/>，
/// 视觉特效对象池与粒子发射委托给 <see cref="CombatVfxSystem"/>。
/// </summary>
public sealed partial class CombatSystem
{
    public const int MaxProjectiles = CombatConfig.Pool.MaxProjectiles;
    public const int MaxScraps = CombatConfig.Pool.MaxScraps;
    public const int MaxAcidPools = CombatConfig.Pool.MaxAcidPools;
    public const int MaxEffects = CombatConfig.Pool.MaxEffects;

    public ProjectileEntity[] Projectiles { get; } = CreatePool<ProjectileEntity>(MaxProjectiles);
    public ScrapDropEntity[] Scraps { get; } = CreatePool<ScrapDropEntity>(MaxScraps);
    public AcidPoolEntity[] AcidPools { get; } = CreatePool<AcidPoolEntity>(MaxAcidPools);
    public VisualEffectEntity[] Effects => _vfx.Effects;

    // 独立于地面战斗坐标的投影发射点，-1 表示主车，其余为车厢挂点索引。
    public Func<ConvoyUnit, int, Vector2>? VisualOutlet { get; set; }

    private readonly CombatVfxSystem _vfx = new(MaxEffects);
    private readonly List<int> _queryBuffer = new(96);
    private readonly List<int> _aoeBuffer = new(96);
    private readonly List<int> _chainBuffer = new(32);
    private readonly HashSet<int> _chainVisited = new(8);
    private readonly bool[] _aliveSnapshot = new bool[16];

    private int _acidCursor;
    private float _acidTickTimer;
    private float _acidAmbientVfxTimer;
    private float _boomerTextCooldown;
    private float _manualAttackCooldown;
    private float _manualAttackDuration = GameConfig.ManualAttackCooldownSec;
    private float _manualAimHoldTimer;

    public float ManualAttackCooldownRatio =>
        _manualAttackDuration > 0.001f ? Mathf.Clamp(_manualAttackCooldown / _manualAttackDuration, 0f, 1f) : 0f;

    public event Action<float>? OnShakeRequested;
    public event Action<float>? OnMassiveShakeRequested;
    public event Action<Vector2, float, float>? OnCameraPunchRequested;
    public event Action<float>? OnHitstopRequested;
    public event Action<Vector2>? OnHeavyImpact;
    public event Action<Vector2, ManualFireMode>? OnManualAttackFired;
    public event Action<Vector2, WeaponPattern>? OnAutoWeaponFired;
    public event Action<Vector2>? OnLargeExplosion;
    public event Action<Vector2>? OnBossCannonFired;
    public event Action<Vector2>? OnBossFatalHitAudio;
    public event Action<Vector2>? OnBossGiantExplosionAudio;
    public event Action? OnManualAttackInsufficientEnergy;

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
        for (int i = 0; i < MaxProjectiles; i++)
        {
            Projectiles[i].Active = false;
            Projectiles[i].Salvo = null;
        }
        for (int i = 0; i < MaxScraps; i++) Scraps[i].Active = false;
        for (int i = 0; i < MaxAcidPools; i++) AcidPools[i].Active = false;
        ClearRigEffects();
        _vfx.Clear();

        _acidTickTimer = 0f;
        _acidAmbientVfxTimer = 0f;
        _boomerTextCooldown = 0f;
        _manualAttackCooldown = 0f;
        _manualAttackDuration = GameConfig.ManualAttackCooldownSec;
        _manualAimHoldTimer = 0f;
    }

    public void HandleEnemyKilled(EnemyEntity enemy, Vector2 killDir, ConvoyController convoy, GroundDecalLayer decals)
    {
        convoy.AddNitro(enemy.Spec.NitroOnKill);
        _vfx.SpawnEnemyDeathSplat(enemy, decals);

        int value = convoy.Run.RollSalvage(enemy);
        if (value > 0)
        {
            SpawnScrapDrop(enemy.Position, value, killDir);
        }
    }

    public void HandleBoomerPrimed(Vector2 position, GroundDecalLayer decals)
    {
        _vfx.SpawnBoomerPrimed(position, decals);
    }

    public void HandleBoomerFuseVent(Vector2 position, float fuseProgress)
    {
        _vfx.SpawnBoomerFuseVent(position, fuseProgress);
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
        TriggerExplosion(
            position,
            radius,
            enemyDamage,
            enemies,
            decals,
            CombatConfig.EnemySpecial.BoomerExplosionColor,
            useBrokenShockwave: true);
        OnLargeExplosion?.Invoke(position);
        OnShakeRequested?.Invoke(CombatConfig.EnemySpecial.BoomerDetonateShake);

        if (_boomerTextCooldown <= 0f)
        {
            _boomerTextCooldown = CombatConfig.EnemySpecial.BoomerTextCooldownSec;
            _vfx.SpawnFloatingText(position, "燃料殉爆!", new Color(1f, 0.56f, 0.18f));
        }

        for (int i = 0; i < convoy.Units.Count; i++)
        {
            ConvoyUnit unit = convoy.Units[i];
            if (!unit.IsAlive)
            {
                continue;
            }

            float hitRadius = radius + unit.CollisionRadius * CombatConfig.EnemySpecial.BoomerUnitRadiusFactor;
            if (unit.Position.DistanceSquaredTo(position) <= hitRadius * hitRadius)
            {
                float actualDamage = unit.IsArmoredRammer
                    ? convoyDamage * CombatConfig.EnemySpecial.BoomerArmoredDamageRatio
                    : convoyDamage;
                unit.ApplyDamage(actualDamage);
            }
        }
    }

    public void HandleSpitterFired(Vector2 origin, Vector2 targetPos, float damage)
    {
        float safeSpeed = Mathf.Max(1f, CombatConfig.Acid.GlobSpeed);
        float flightTime = Mathf.Clamp(
            origin.DistanceTo(targetPos) / safeSpeed,
            CombatConfig.Acid.GlobMinFlightSec,
            CombatConfig.Acid.GlobMaxFlightSec);
        Vector2 velocity = (targetPos - origin) / flightTime;

        SpawnProjectile(
            isEnemy: true,
            kind: ProjectileKind.AcidGlob,
            position: origin,
            velocity: velocity,
            damage: damage,
            radius: CombatConfig.Acid.GlobRadius,
            splashRadius: CombatConfig.Acid.PoolRadius,
            maxLife: flightTime,
            color: CombatConfig.Acid.GlobColor,
            targetPos: targetPos);

        _vfx.SpawnSpitterMuzzleSpray(origin, targetPos);
    }

    public void HandleChargerWindupStarted(Vector2 position, Vector2 chargeDir)
    {
        _vfx.SpawnChargerWindup(position, chargeDir);
    }

    public void HandleChargerDashStarted(Vector2 position, Vector2 chargeDir)
    {
        _vfx.SpawnChargerDash(position, chargeDir);
    }

    public void HandleChargerDashTrail(Vector2 position, Vector2 chargeDir)
    {
        _vfx.SpawnChargerDashTrail(position, chargeDir);
    }

    public void HandleChargerWallCrashed(Vector2 position, Vector2 wallNormal)
    {
        _vfx.SpawnChargerWallCrash(position, wallNormal);
        OnShakeRequested?.Invoke(CombatConfig.EnemySpecial.ChargerWallCrashShake);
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
    public void Update(
        ConvoyController convoy,
        EnemySystem enemies,
        ArenaBounds arena,
        GroundDecalLayer decals,
        Vector2 aimWorldPos,
        bool manualFireRequested,
        bool manualFireJustPressed,
        float deltaTime,
        BossController? boss = null)
    {
        int snapshotCount = Mathf.Min(convoy.Units.Count, _aliveSnapshot.Length);
        for (int i = 0; i < snapshotCount; i++)
        {
            _aliveSnapshot[i] = convoy.Units[i].IsAlive;
        }

        _boomerTextCooldown = Mathf.Max(0f, _boomerTextCooldown - deltaTime);

        UpdateManualAttack(convoy, enemies, arena, decals, aimWorldPos, manualFireRequested, manualFireJustPressed, deltaTime);
        UpdateConvoyWeapons(convoy, enemies, deltaTime);
        UpdateVehicleEnemyCollisions(convoy, enemies);
        UpdateCinders(convoy, enemies, deltaTime);
        boss?.Tick(convoy, arena, this, decals, deltaTime);
        UpdateProjectiles(convoy, enemies, arena, decals, deltaTime);
        UpdateAcidPools(convoy, deltaTime);
        UpdateScraps(convoy, arena, deltaTime);
        ShowRigRewards(convoy, deltaTime);
        _vfx.Update(deltaTime);

        convoy.NotifyPotentialUnitDeaths(_aliveSnapshot);
    }

    /// <summary>
    /// 首领死亡演出期间的分离时间步更新：场内残余弹道/酸液/废铁按慢动作推进，特效池按演出时间步推进，同时抑制杂乱开火与车体碰撞。
    /// </summary>
    public void UpdateDuringBossDeath(
        ConvoyController convoy,
        EnemySystem enemies,
        ArenaBounds arena,
        GroundDecalLayer decals,
        float simDt,
        float vfxDt)
    {
        if (simDt > 0f)
        {
            _boomerTextCooldown = Mathf.Max(0f, _boomerTextCooldown - simDt);
            UpdateProjectiles(convoy, enemies, arena, decals, simDt);
            UpdateAcidPools(convoy, simDt);
            UpdateScraps(convoy, arena, simDt);
        }

        if (vfxDt > 0f)
        {
            _vfx.Update(vfxDt);
        }
    }

    // ==================== 武器索敌与开火 ====================

    private void UpdateManualAttack(
        ConvoyController convoy,
        EnemySystem enemies,
        ArenaBounds arena,
        GroundDecalLayer decals,
        Vector2 aimWorldPos,
        bool manualFireRequested,
        bool manualFireJustPressed,
        float deltaTime)
    {
        _manualAttackCooldown = Mathf.Max(0f, _manualAttackCooldown - deltaTime);
        _manualAimHoldTimer = Mathf.Max(0f, _manualAimHoldTimer - deltaTime);

        ConvoyUnit? tractor = convoy.MainTractor;
        if (tractor == null || !tractor.IsAlive)
        {
            return;
        }

        Vector2 toCursor = aimWorldPos - tractor.Position;
        Vector2 aimDir = toCursor.LengthSquared() > 4f
            ? toCursor.Normalized()
            : Vector2.FromAngle(tractor.Angle);
        float aimAngle = aimDir.Angle();

        if (!manualFireRequested)
        {
            if (_manualAimHoldTimer > 0f)
            {
                tractor.TurretAngle = Mathf.LerpAngle(
                    tractor.TurretAngle,
                    aimAngle,
                    Mathf.Min(1f, CombatConfig.Turret.ManualHoldAimLerp * deltaTime));
            }
            return;
        }

        _manualAimHoldTimer = GameConfig.ManualAimHoldSec;
        tractor.TurretAngle = Mathf.LerpAngle(
            tractor.TurretAngle,
            aimAngle,
            Mathf.Min(1f, CombatConfig.Turret.ManualActiveAimLerp * deltaTime));

        if (_manualAttackCooldown > 0f)
        {
            return;
        }

        ManualAttackSpec spec = WeaponConfig.GetManualAttack(tractor.TractorManualMode);
        if (!HasRoomForSalvo(spec)) return;
        float paid = tractor.TractorManualEnergyCost;
        if (!convoy.TryConsumeNitro(paid))
        {
            if (manualFireJustPressed)
            {
                OnManualAttackInsufficientEnergy?.Invoke();
            }
            return;
        }

        convoy.Run.ManualShots++;
        ManualSalvo? salvo = convoy.Run.Has(RigId.Siphon) ? new(convoy, paid) : null;

        tractor.TurretAngle = aimAngle;
        float effectiveFireRate = Mathf.Max(CombatConfig.Turret.ManualMinFireRateMul, tractor.BuffFireRateMul);
        _manualAttackDuration = Mathf.Max(CombatConfig.Turret.ManualMinCooldownSec, tractor.TractorManualCooldown / effectiveFireRate);
        _manualAttackCooldown = _manualAttackDuration;
        tractor.TurretRecoil = spec.TurretRecoil;

        Vector2 muzzle = tractor.GetMuzzleWorldPos();
        Vector2 visualMuzzle = VisualOutlet?.Invoke(tractor, -1) ?? muzzle;
        Vector2 clampedOffset = toCursor.LimitLength(tractor.TractorManualRange);
        Vector2 targetPos = arena.ClampPoint(tractor.Position + clampedOffset, CombatConfig.Turret.ManualTargetArenaMargin);

        bool applyBurn = tractor.BuffElementLevel >= 1;
        bool applyChain = tractor.BuffElementLevel >= 2;
        float damage = ChargeManualAttack(convoy, tractor, visualMuzzle);
        float splashRadius = tractor.TractorManualSplashRadius;

        Vector2 flashEnd = spec.TargetedNova != null ? visualMuzzle : visualMuzzle + aimDir * 14f;
        _vfx.SpawnMuzzleFlash(visualMuzzle, flashEnd, 10f, 0.09f, tractor.TractorTurret?.Def.AccentColor ?? tractor.AccentColor);
        _vfx.SpawnMuzzleBlast(visualMuzzle, aimDir, spec.Beam != null || spec.TargetedNova != null);

        float shakeToRequest = spec.FireShake;

        if (spec.Beam != null)
        {
            FireBeamAttack(
                spec.Beam,
                muzzle,
                visualMuzzle,
                aimDir,
                tractor.TractorManualRange,
                damage,
                applyBurn,
                applyChain,
                targetIndex: -1,
                targetPos,
                enemies,
                salvo);
        }

        if (spec.Volley != null)
        {
            FireProjectileVolley(spec.Volley, muzzle, visualMuzzle, aimDir, damage, splashRadius, applyBurn, applyChain, salvo);
        }

        if (spec.Mortar != null)
        {
            FireMortarArc(spec.Mortar, muzzle, visualMuzzle, targetPos, damage, splashRadius, applyBurn, applyChain, salvo);
        }

        if (spec.TargetedNova != null)
        {
            (int novaHits, int novaKills) = FireTargetedNova(
                spec.TargetedNova,
                visualMuzzle,
                targetPos,
                splashRadius,
                damage,
                applyBurn,
                enemies,
                decals);
            CreditManualKills(salvo, novaKills);
            if (novaHits > 0)
            {
                shakeToRequest = spec.TargetedNova.HitShake;
            }
            if (novaKills >= spec.TargetedNova.HitstopKillThreshold)
            {
                OnHitstopRequested?.Invoke(spec.TargetedNova.HitstopSec);
            }
        }

        if (convoy.Run.Has(RigId.Echo) && convoy.Run.ManualShots % 3 == 0 && convoy.Tail is { IsAlive: true } tail)
            FireEcho(tail, targetPos, damage, splashRadius, enemies);

        ManualFireMode mode = tractor.TractorManualMode;
        OnManualAttackFired?.Invoke(mode == ManualFireMode.EmpNovaBurst ? targetPos : muzzle, mode);

        if (shakeToRequest > 0f)
        {
            OnShakeRequested?.Invoke(shakeToRequest);
        }

        if (spec.CameraPunchForce > 0f || spec.CameraPunchZoom > 0f)
        {
            OnCameraPunchRequested?.Invoke(muzzle, spec.CameraPunchForce, spec.CameraPunchZoom);
        }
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

            if (unit.IsMainTractor)
            {
                UpdateMainTractorAutoWeapon(convoy, unit, enemies, deltaTime);
            }
            else
            {
                UpdateCarriageMountedWeapons(convoy, i, enemies, deltaTime);
            }
        }
    }

    private void UpdateMainTractorAutoWeapon(ConvoyController convoy, ConvoyUnit tractor, EnemySystem enemies, float deltaTime)
    {
        tractor.FireCooldown = Mathf.Max(0f, tractor.FireCooldown - deltaTime);
        if (_manualAimHoldTimer > 0f)
        {
            return;
        }

        int targetIndex = enemies.FindNearestEnemy(tractor.Position, tractor.TractorAutoRange);
        if (targetIndex < 0)
        {
            tractor.TurretAngle = Mathf.LerpAngle(
                tractor.TurretAngle,
                tractor.Angle,
                CombatConfig.Turret.AutoIdleReturnLerp * deltaTime);
            return;
        }

        float aimAngle = (enemies.Enemies[targetIndex].Position - tractor.Position).Angle();
        tractor.TurretAngle = Mathf.LerpAngle(
            tractor.TurretAngle,
            aimAngle,
            CombatConfig.Turret.TractorAutoAimLerp * deltaTime);

        if (tractor.FireCooldown > 0f)
        {
            return;
        }

        float effectiveFireRate = Mathf.Max(CombatConfig.Turret.AutoMinFireRateMul, tractor.BuffFireRateMul);
        tractor.FireCooldown = Mathf.Max(
            CombatConfig.Turret.AutoMinFireIntervalSec,
            tractor.TractorAutoFireInterval / effectiveFireRate);
        tractor.TurretRecoil = CombatConfig.Turret.TractorAutoRecoil;

        Vector2 muzzle = tractor.GetMuzzleWorldPos();
        FireWeaponPattern(
            weapon: tractor.TractorAutoWeapon,
            unitPosition: tractor.Position,
            muzzle: muzzle,
            visualMuzzle: VisualOutlet?.Invoke(tractor, -1) ?? muzzle,
            turretAngle: tractor.TurretAngle,
            weaponRange: tractor.TractorAutoRange,
            damage: tractor.TractorAutoBaseDamage * tractor.BuffDamageMul,
            accentColor: tractor.TractorTurret?.Def.AccentColor ?? tractor.AccentColor,
            applyBurn: tractor.BuffElementLevel >= 1,
            applyChain: tractor.BuffElementLevel >= 2,
            targetIndex: targetIndex,
            enemies: enemies);
        CountAutoShot(convoy, tractor, tractor.TractorTurret!.InstanceId, enemies);
    }

    private void UpdateCarriageMountedWeapons(ConvoyController convoy, int unitIndex, EnemySystem enemies, float deltaTime)
    {
        ConvoyUnit carriage = convoy.Units[unitIndex];
        MountSocketDef[]? sockets = carriage.Hull?.Def.Sockets;
        float cosBody = Mathf.Cos(carriage.Angle);
        float sinBody = Mathf.Sin(carriage.Angle);

        for (int s = 0; s < carriage.MountedModules.Length; s++)
        {
            MountModuleInstance? mod = carriage.MountedModules[s];
            if (mod == null || !mod.Def.HasWeapon)
            {
                continue;
            }

            mod.FireCooldown = Mathf.Max(0f, mod.FireCooldown - deltaTime);

            // 计算该装载位在世界平面中的大致坐标（使每挺机枪从各自挂点发射弹道）
            Vector2 mountWorldPos = carriage.Position;
            if (sockets != null && s < sockets.Length)
            {
                float worldScale = CombatConfig.Turret.CarriageSocketWorldScale * carriage.VisualScale;
                float lx = sockets[s].LocalX * worldScale;
                float ly = sockets[s].LocalY * worldScale;
                mountWorldPos += new Vector2(lx * cosBody + ly * sinBody, lx * sinBody - ly * cosBody);
            }

            float range = mod.EffectiveRange;
            bool fixedEmitter = mod.Def.Weapon is WeaponPattern.CinderDrum or WeaponPattern.InductionCoil;
            int targetIndex = fixedEmitter ? -1 : enemies.FindNearestEnemy(mountWorldPos, range);
            if (!fixedEmitter && targetIndex < 0)
            {
                mod.TurretAngle = mod.Def.RotatesIndependently
                    ? Mathf.LerpAngle(mod.TurretAngle, carriage.Angle, CombatConfig.Turret.AutoIdleReturnLerp * deltaTime)
                    : carriage.Angle;
                continue;
            }

            float aimAngle = fixedEmitter ? carriage.Angle : (enemies.Enemies[targetIndex].Position - mountWorldPos).Angle();
            mod.TurretAngle = mod.Def.RotatesIndependently
                ? Mathf.LerpAngle(mod.TurretAngle, aimAngle, CombatConfig.Turret.CarriageAutoAimLerp * deltaTime)
                : carriage.Angle;

            if (mod.FireCooldown > 0f)
            {
                continue;
            }

            float effectiveFireRate = Mathf.Max(CombatConfig.Turret.AutoMinFireRateMul, carriage.BuffFireRateMul);
            mod.FireCooldown = Mathf.Max(
                CombatConfig.Turret.AutoMinFireIntervalSec,
                mod.EffectiveFireInterval / effectiveFireRate);
            mod.TurretRecoil = mod.Def.RotatesIndependently
                ? CombatConfig.Turret.CarriageRotatingRecoil
                : CombatConfig.Turret.CarriageFixedRecoil;

            float damage = mod.EffectiveDamage * carriage.BuffDamageMul
                * (mod.Def.Category == ModuleCategory.Weapon ? carriage.CarriageWeaponDamageMul : 1f);
            if (fixedEmitter)
            {
                if (mod.Def.Weapon == WeaponPattern.CinderDrum)
                    LayCinder(convoy, carriage, range, damage * (carriage == convoy.Tail ? 1.6f : 1f));
                else
                    FireInductionCoil(convoy, unitIndex, s, range, damage, enemies);
                CountAutoShot(convoy, carriage, mod.InstanceId, enemies);
                continue;
            }

            float muzzleOffset = CombatConfig.Turret.CarriageMuzzleBaseOffset
                + (mod.Tier - 1) * CombatConfig.Turret.CarriageMuzzleOffsetPerTier;
            Vector2 muzzle = mountWorldPos + Vector2.FromAngle(aimAngle) * muzzleOffset;

            FireWeaponPattern(
                weapon: mod.Def.Weapon,
                unitPosition: mountWorldPos,
                muzzle: muzzle,
                visualMuzzle: VisualOutlet?.Invoke(carriage, s) ?? muzzle,
                turretAngle: aimAngle,
                weaponRange: range,
                damage: damage,
                accentColor: mod.Def.AccentColor,
                applyBurn: carriage.BuffElementLevel >= 1,
                applyChain: carriage.BuffElementLevel >= 2,
                targetIndex: targetIndex,
                enemies: enemies);
            CountAutoShot(convoy, carriage, mod.InstanceId, enemies);
        }
    }

    private void FireWeaponPattern(
        WeaponPattern weapon,
        Vector2 unitPosition,
        Vector2 muzzle,
        Vector2 visualMuzzle,
        float turretAngle,
        float weaponRange,
        float damage,
        Color accentColor,
        bool applyBurn,
        bool applyChain,
        int targetIndex,
        EnemySystem enemies)
    {
        EnemyEntity target = enemies.Enemies[targetIndex];
        Vector2 toTarget = target.Position - muzzle;
        Vector2 aimDir = toTarget.LengthSquared() > 1f
            ? toTarget.Normalized()
            : Vector2.FromAngle(turretAngle);

        WeaponFireSpec spec = WeaponConfig.GetAutoWeapon(weapon);
        bool pulse = spec.Pulse != null || weapon == WeaponPattern.ArcZap;
        Vector2 flashEnd = pulse ? visualMuzzle : visualMuzzle + aimDir * 9f;
        _vfx.SpawnMuzzleFlash(visualMuzzle, flashEnd, 5.2f, 0.06f, accentColor);

        if (spec.Beam != null)
        {
            FireBeamAttack(
                spec.Beam,
                muzzle,
                visualMuzzle,
                aimDir,
                weaponRange,
                damage,
                applyBurn,
                applyChain,
                targetIndex,
                target.Position,
                enemies);
        }

        if (spec.Volley != null)
        {
            FireProjectileVolley(spec.Volley, muzzle, visualMuzzle, aimDir, damage, unitSplashRadius: null, applyBurn, applyChain);
        }

        if (spec.Mortar != null)
        {
            FireMortarArc(spec.Mortar, muzzle, visualMuzzle, target.Position, damage, unitSplashRadius: null, applyBurn, applyChain);
        }

        if (spec.Pulse != null)
        {
            FireRadialPulse(spec.Pulse, unitPosition, weaponRange, damage, applyBurn, enemies);
        }

        OnAutoWeaponFired?.Invoke(muzzle, weapon);
    }

    private void FireProjectileVolley(
        ProjectileVolleySpec spec,
        Vector2 muzzle,
        Vector2 visualMuzzle,
        Vector2 aimDir,
        float baseDamage,
        float? unitSplashRadius,
        bool applyBurn,
        bool applyChain,
        ManualSalvo? salvo = null)
    {
        int count = Mathf.Max(1, spec.Count);
        float centerAngle = aimDir.Angle();
        Vector2 sideAxis = aimDir.Orthogonal();
        float damage = baseDamage * spec.DamageMul;
        float splashRadius = spec.UseUnitSplashRadius && unitSplashRadius.HasValue
            ? unitSplashRadius.Value
            : spec.SplashRadius;

        for (int i = 0; i < count; i++)
        {
            // 在 [-1, +1] 上均匀分布：单发为 0；双发为 -1/+1；多发自动等分扇面或平行炮口
            float normalizedOffset = count == 1 ? 0f : (float)i / (count - 1) * 2f - 1f;
            float jitterOffset = spec.JitterRad > 0f
                ? (float)GD.RandRange(-spec.JitterRad, spec.JitterRad)
                : 0f;
            float angle = centerAngle + normalizedOffset * spec.SpreadRad + jitterOffset;
            Vector2 spawnPos = spec.BarrelSideOffset > 0f
                ? muzzle + sideAxis * (spec.BarrelSideOffset * normalizedOffset)
                : muzzle;

            SpawnProjectile(
                isEnemy: false,
                kind: spec.Kind,
                position: spawnPos,
                velocity: Vector2.FromAngle(angle) * spec.Speed,
                damage: damage,
                radius: spec.Radius,
                splashRadius: splashRadius,
                maxLife: spec.LifeSec,
                color: spec.Color,
                applyBurn: applyBurn,
                applyChainLightning: applyChain,
                homing: spec.Homing,
                knockback: spec.Knockback,
                launchVisualOffset: visualMuzzle - spawnPos,
                salvo: salvo);
        }
    }

    private void FireMortarArc(
        MortarArcSpec spec,
        Vector2 muzzle,
        Vector2 visualMuzzle,
        Vector2 targetPos,
        float damage,
        float? unitSplashRadius,
        bool applyBurn,
        bool applyChain,
        ManualSalvo? salvo = null)
    {
        float safeSpeed = Mathf.Max(1f, spec.Speed);
        float flightTime = Mathf.Clamp(
            muzzle.DistanceTo(targetPos) / safeSpeed,
            spec.MinFlightSec,
            spec.MaxFlightSec);
        Vector2 velocity = (targetPos - muzzle) / flightTime;
        float splashRadius = spec.UseUnitSplashRadius && unitSplashRadius.HasValue
            ? unitSplashRadius.Value
            : spec.SplashRadius;

        SpawnProjectile(
            isEnemy: false,
            kind: ProjectileKind.MortarShell,
            position: muzzle,
            velocity: velocity,
            damage: damage,
            radius: spec.Radius,
            splashRadius: splashRadius,
            maxLife: flightTime,
            color: spec.Color,
            applyBurn: applyBurn,
            applyChainLightning: spec.AllowChainLightning && applyChain,
            targetPos: targetPos,
            knockback: spec.Knockback,
            launchVelZ: spec.LaunchVelZ,
            isManualArtillery: spec.IsHeavyArtillery,
            launchVisualOffset: visualMuzzle - muzzle,
            salvo: salvo);
    }

    private void FireBeamAttack(
        BeamAttackSpec spec,
        Vector2 muzzle,
        Vector2 visualMuzzle,
        Vector2 aimDir,
        float weaponRange,
        float damage,
        bool applyBurn,
        bool applyChain,
        int targetIndex,
        Vector2 targetPos,
        EnemySystem enemies,
        ManualSalvo? salvo = null)
    {
        bool ignite = spec.ForceIgnite || applyBurn;
        int chainJumps = applyChain
            ? Mathf.Max(spec.BaseChainJumps, spec.BuffedChainJumps)
            : spec.BaseChainJumps;

        if (spec.PiercingHalfWidth > 0f)
        {
            Vector2 beamEnd = muzzle + aimDir * weaponRange;
            _vfx.SpawnBeam(visualMuzzle, beamEnd, spec.Color, spec.VisualWidth, spec.DurationSec, arc: false);
            int kills = DamageEnemiesAlongLine(muzzle, beamEnd, spec.PiercingHalfWidth, damage, ignite, enemies);
            CreditManualKills(salvo, kills);

            if (chainJumps > 0 && targetIndex >= 0)
            {
                TriggerChainLightning(targetIndex, damage * spec.ChainDamageMul, chainJumps, enemies);
            }
            return;
        }

        if (targetIndex < 0)
        {
            return;
        }

        _vfx.SpawnBeam(visualMuzzle, targetPos, spec.Color, spec.VisualWidth, spec.DurationSec, arc: spec.ApplySlow);
        if (DealDirectDamage(enemies, targetIndex, damage, ignite, spec.ApplySlow, aimDir))
            CreditManualKills(salvo, 1);

        if (chainJumps > 0)
        {
            TriggerChainLightning(targetIndex, damage * spec.ChainDamageMul, chainJumps, enemies);
        }
    }

    private void FireRadialPulse(
        RadialPulseSpec spec,
        Vector2 center,
        float weaponRange,
        float damage,
        bool applyBurn,
        EnemySystem enemies)
    {
        if (spec.FlashStartRadius > 0f && spec.FlashDurationSec > 0f)
        {
            _vfx.SpawnExplosionFlash(
                center,
                spec.FlashStartRadius,
                weaponRange * spec.FlashRangeRatio,
                spec.FlashColor,
                spec.FlashDurationSec);
        }

        float endRadius = weaponRange * spec.RangeRatio;
        _vfx.SpawnRing(center, spec.StartRadius, endRadius, spec.RingColor, spec.RingWidth, spec.DurationSec);
        DamageEnemiesInRadius(
            center,
            endRadius,
            damage,
            ignite: spec.ForceIgnite || applyBurn,
            slow: spec.ApplySlow,
            knockback: spec.Knockback,
            enemies);
    }

    private (int HitCount, int KillCount) FireTargetedNova(
        TargetedNovaSpec spec,
        Vector2 visualMuzzle,
        Vector2 targetPos,
        float splashRadius,
        float damage,
        bool applyBurn,
        EnemySystem enemies,
        GroundDecalLayer decals)
    {
        _vfx.SpawnBeam(visualMuzzle, targetPos, spec.BeamColor, spec.BeamWidth, spec.BeamDurationSec);
        _vfx.SpawnExplosionFlash(
            targetPos,
            spec.FlashStartRadius,
            splashRadius * spec.FlashRadiusRatio,
            spec.FlashColor,
            spec.FlashDurationSec);
        _vfx.SpawnRing(
            targetPos,
            spec.OuterRingStartRadius,
            splashRadius,
            spec.OuterRingColor,
            spec.OuterRingWidth,
            spec.OuterRingDurationSec);
        _vfx.SpawnRing(
            targetPos,
            spec.InnerRingStartRadius,
            splashRadius * spec.InnerRingRadiusRatio,
            spec.InnerRingColor,
            spec.InnerRingWidth,
            spec.InnerRingDurationSec);

        (int hits, int kills) = DamageEnemiesInRadius(
            targetPos,
            splashRadius,
            damage,
            ignite: applyBurn,
            slow: spec.ApplySlow,
            knockback: spec.Knockback,
            enemies,
            launchVelZ: spec.LaunchVelZ,
            triggerChain: spec.TriggerChain);
        decals.AddCrater(targetPos, splashRadius * spec.CraterRadiusRatio, maxAge: spec.CraterMaxAgeSec);
        return (hits, kills);
    }

    // ==================== 车体冲撞与敌车交互 ====================

    private void UpdateVehicleEnemyCollisions(ConvoyController convoy, EnemySystem enemies)
    {
        for (int i = 0; i < convoy.Units.Count; i++)
        {
            ConvoyUnit unit = convoy.Units[i];
            if (!unit.IsAlive)
            {
                continue;
            }

            bool isWhipCrushing = unit.IsWhipSpecialist && unit.IsWhipCrushing;
            float extraRadius = isWhipCrushing
                ? CombatConfig.Ram.WhipExtraRadiusBase + (unit.DisplayTier - 1) * CombatConfig.Ram.WhipExtraRadiusPerTier
                : CombatConfig.Ram.NormalExtraRadius;
            float crushRadius = unit.CollisionRadius + extraRadius;

            enemies.QueryGrid(unit.Position, crushRadius + CombatConfig.Ram.QueryPadding, _queryBuffer);
            for (int q = 0; q < _queryBuffer.Count; q++)
            {
                int enemyIndex = _queryBuffer[q];
                TryResolveUnitEnemyCollision(unit, enemyIndex, crushRadius, isWhipCrushing, convoy, enemies);
                if (!unit.IsAlive)
                {
                    break;
                }
            }
        }
    }

    private void TryResolveUnitEnemyCollision(
        ConvoyUnit unit,
        int enemyIndex,
        float crushRadius,
        bool isWhipCrushing,
        ConvoyController convoy,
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

        if (enemy.IsChargingActive)
        {
            float dashHitDistance = unit.CollisionRadius + CombatConfig.EnemySpecial.ChargerDashHitExtraRadius + enemy.Radius;
            if (distanceSq <= dashHitDistance * dashHitDistance)
            {
                ApplyChargerDashImpact(unit, enemyIndex, enemy, hitNormal, isWhipCrushing, enemies);
            }
            return;
        }

        float closingSpeed = Mathf.Max(0f, (unit.Velocity - enemy.Velocity).Dot(hitNormal));
        bool canRam = isWhipCrushing
            || (unit.IsMainTractor && closingSpeed >= CombatConfig.Ram.MainTractorMinClosingSpeed)
            || (unit.IsWhipSpecialist && closingSpeed >= CombatConfig.Ram.WhipSpecialistMinClosingSpeed)
            || (convoy.IsNitroActive && closingSpeed >= CombatConfig.Ram.NitroMinClosingSpeed);

        if (canRam && (enemy.Kind != EnemyKind.SiegeBeast || enemy.DamageCooldown <= 0f))
        {
            if (enemy.Kind == EnemyKind.SiegeBeast) enemy.DamageCooldown = CombatConfig.Ram.EnemyContactDamageCooldownSec;
            ApplyRamImpact(unit, enemyIndex, enemy, hitNormal, closingSpeed, isWhipCrushing, convoy, enemies);
        }
        else if (enemy.DamageCooldown <= 0f)
        {
            enemy.DamageCooldown = CombatConfig.Ram.EnemyContactDamageCooldownSec;
            unit.ApplyDamage(enemy.ContactDamage);
            if (enemy.Kind != EnemyKind.SiegeBeast)
                enemy.Position += hitNormal * CombatConfig.Ram.EnemyContactPushbackDist;
        }
    }

    private void ApplyRamImpact(
        ConvoyUnit unit,
        int enemyIndex,
        EnemyEntity enemy,
        Vector2 hitNormal,
        float closingSpeed,
        bool isWhipCrushing,
        ConvoyController convoy,
        EnemySystem enemies)
    {
        float speedScale = Mathf.Clamp(
            closingSpeed / CombatConfig.Ram.SpeedScaleRefSpeed,
            CombatConfig.Ram.SpeedScaleMin,
            CombatConfig.Ram.SpeedScaleMax);
        float whipMultiplier = isWhipCrushing ? CombatConfig.Ram.WhipDamageMul : 1f;
        float nitroDmgMultiplier = convoy.IsNitroActive ? (CombatConfig.Ram.NitroBaseDamageMul + unit.NitroRamDamageBonus) : 1f;
        float ramDamage = unit.RamDamage * unit.BuffRamMul * speedScale * whipMultiplier * nitroDmgMultiplier;

        float nitroKbMultiplier = convoy.IsNitroActive ? CombatConfig.Ram.NitroKnockbackMul : 1f;
        float knockbackSpeed = (unit.RamKnockback / Mathf.Max(CombatConfig.Ram.MinEnemyMass, enemy.Mass)) * nitroKbMultiplier;
        Vector2 launchDir = (hitNormal + unit.Velocity.Normalized() * CombatConfig.Ram.LaunchVelocityInheritWeight).Normalized();

        // 先设置浮空状态再结算伤害，确保被撞飞的非自爆怪在落地时再结算死亡。
        enemies.LaunchEnemy(
            enemyIndex,
            launchDir * knockbackSpeed,
            (float)GD.RandRange(CombatConfig.Ram.LaunchVelZMin, CombatConfig.Ram.LaunchVelZMax),
            (float)GD.RandRange(CombatConfig.Ram.LaunchSpinMin, CombatConfig.Ram.LaunchSpinMax));
        bool killed = DealDirectDamage(
            enemies,
            enemyIndex,
            ramDamage,
            ignite: unit.RamIgnites || unit.BuffElementLevel >= 1,
            slow: unit.RamSlows,
            hitDir: hitNormal);
        if (killed && convoy.Run.Has(RigId.Scrapper) && convoy.Run.RamBounty < 30)
        {
            convoy.Run.RamBounty += 2;
            convoy.Scrap += 2;
            _pendingBounty += 2;
        }

        if (unit.RamShieldGain > 0f)
        {
            unit.RestoreShield(unit.RamShieldGain);
        }

        unit.BounceVelZ = Mathf.Max(unit.BounceVelZ, CombatConfig.Ram.UnitBounceVelZ);

        if (enemy.Kind is EnemyKind.Brute or EnemyKind.Charger or EnemyKind.SiegeBeast || isWhipCrushing)
            OnHeavyImpact?.Invoke(enemy.Position);

        float shakeAmount = enemy.Kind == EnemyKind.Brute
            ? CombatConfig.Ram.ShakeBrute
            : enemy.Kind == EnemyKind.Charger
                ? CombatConfig.Ram.ShakeCharger
                : isWhipCrushing ? CombatConfig.Ram.ShakeWhip : CombatConfig.Ram.ShakeNormal;
        OnShakeRequested?.Invoke(shakeAmount);

        ApplyRamRecoilDamage(unit, enemy);
    }

    private void ApplyChargerDashImpact(
        ConvoyUnit unit,
        int enemyIndex,
        EnemyEntity enemy,
        Vector2 hitNormal,
        bool isWhipCrushing,
        EnemySystem enemies)
    {
        Vector2 impactPos = unit.Position.Lerp(enemy.Position, 0.55f);
        float baseDamage = enemy.Spec.SpecialDamage > 0f
            ? enemy.Spec.SpecialDamage
            : CombatConfig.EnemySpecial.ChargerFallbackDamage;
        float damage = unit.IsArmoredRammer ? baseDamage * GameConfig.ChargerArmoredDamageRatio : baseDamage;
        float appliedDamage = unit.ApplyDamage(damage);

        unit.BounceVelZ = Mathf.Max(unit.BounceVelZ, CombatConfig.EnemySpecial.ChargerImpactBounceVelZ);
        unit.HitFlashTimer = Mathf.Max(unit.HitFlashTimer, CombatConfig.EnemySpecial.ChargerImpactHitFlashSec);

        // 撞击后冲锋者反弹进入恢复硬直，避免单次冲锋连续贯穿整支车队。
        enemies.InterruptChargeOnImpact(
            enemyIndex,
            hitNormal * CombatConfig.EnemySpecial.ChargerImpactReboundSpeed,
            GameConfig.ChargerImpactRecoverySec);

        // 主车头或锯刃甩尾正面迎撞仍会对冲锋者造成反震伤害（受车头前装反制倍率加成）。
        if (unit.IsMainTractor || isWhipCrushing)
        {
            float counterDamage = unit.RamDamage * unit.ChargerCounterMul;
            enemies.ApplyDamage(
                enemyIndex,
                counterDamage,
                ignite: unit.RamIgnites || unit.BuffElementLevel >= 1,
                slow: unit.RamSlows,
                hitDir: hitNormal);
        }

        _vfx.SpawnRing(impactPos, 8f, 44f, new Color(1f, 0.34f, 0.18f, 0.92f), 3.6f, 0.24f);
        _vfx.SpawnEnemyHitSparks(impactPos, -hitNormal, isFatal: true);
        _vfx.SpawnEnemyHitSparks(impactPos, hitNormal, isFatal: false);

        OnHeavyImpact?.Invoke(impactPos);
        OnShakeRequested?.Invoke(CombatConfig.EnemySpecial.ChargerImpactShake);
        OnCameraPunchRequested?.Invoke(
            impactPos,
            CombatConfig.EnemySpecial.ChargerImpactPunchForce,
            CombatConfig.EnemySpecial.ChargerImpactPunchZoom);
        OnHitstopRequested?.Invoke(CombatConfig.EnemySpecial.ChargerImpactHitstopSec);

        if (appliedDamage > 0f)
        {
            _vfx.SpawnFloatingText(
                unit.Position + new Vector2(0f, -16f),
                $"冲锋重撞 -{Mathf.CeilToInt(appliedDamage)}",
                new Color(1f, 0.34f, 0.22f));
        }
    }

    private static void ApplyRamRecoilDamage(ConvoyUnit unit, EnemyEntity enemy)
    {
        if (enemy.DamageCooldown > 0f)
        {
            return;
        }

        float baseRatio = unit.RamSelfDamageRatio;
        if (enemy.Kind == EnemyKind.Brute)
        {
            baseRatio = Mathf.Min(GameConfig.RamSelfDamageMaxRatio, baseRatio * GameConfig.RamSelfDamageBruteMul);
        }

        float minComboMul = enemy.Kind == EnemyKind.Brute
            ? GameConfig.RamRecoilBruteMinMultiplier
            : GameConfig.RamRecoilMinMultiplier;
        float comboMultiplier = Mathf.Max(
            minComboMul,
            Mathf.Pow(GameConfig.RamRecoilDecayPerHit, unit.RamRecoilHeat));

        float recoilDamage = enemy.ContactDamage * baseRatio * comboMultiplier;
        if (unit.ApplyDamage(recoilDamage) > 0f)
        {
            enemy.DamageCooldown = GameConfig.RamEnemyDamageCooldownSec;
            unit.RamRecoilHeat = Mathf.Min(GameConfig.RamRecoilMaxHeat, unit.RamRecoilHeat + 1f);
        }
    }

    // ==================== 弹道推进与命中结算 ====================

    public bool HasBossAreaHazards
    {
        get
        {
            foreach (ProjectileEntity shot in Projectiles)
                if (shot.Active && shot.Kind is ProjectileKind.SiegeSpore or ProjectileKind.SiegeMine)
                    return true;
            return false;
        }
    }

    public void ClearBossHazards()
    {
        foreach (ProjectileEntity shot in Projectiles)
            if (shot.Active && shot.IsBossRound) shot.Active = false;
    }

    public void FireBossRound(ProjectileKind kind, Vector2 origin, Vector2 velocity,
        float damage, float radius, float life, Color color, Vector2 visualOffset = default) =>
        SpawnProjectile(true, kind, origin, velocity, damage, radius, 0f, life, color, launchVisualOffset: visualOffset);

    public void FireBossLob(Vector2 origin, Vector2 visualOrigin, Vector2 target, float flight, float radius, float damage, float fuse = 0f) =>
        SpawnProjectile(true, ProjectileKind.SiegeSpore, origin, (target - origin) / flight,
            damage, 6f, radius, flight, BossDefinition.BioColor, targetPos: target, mineFuse: fuse,
            launchVisualOffset: visualOrigin - origin);

    public void PlayBossCannon(Vector2 position, Vector2 flash, Vector2 direction)
    {
        _vfx.SpawnMuzzleFlash(flash, flash + direction * (13f * BossDefinition.BodyScale),
            9f * BossDefinition.BodyScale, 0.11f, BossDefinition.HeavyColor);
        OnBossCannonFired?.Invoke(position);
    }

    public void PlayBossFatalHit(EnemyEntity boss)
    {
        _vfx.SpawnBossFatalHitBurst(boss.Position, boss.Radius);
        OnBossFatalHitAudio?.Invoke(boss.Position);
        OnShakeRequested?.Invoke(0.48f);
        OnCameraPunchRequested?.Invoke(boss.Position, 6.8f, 0.048f);
    }

    public void EmitBossDeathMalfunctionVent(EnemyEntity boss, float heat)
    {
        _vfx.SpawnBossMalfunctionVent(boss.Position, boss.Radius, heat);
    }

    public void PlayBossDeathChainBeat(EnemyEntity boss, int beat, int totalBeats, GroundDecalLayer decals)
    {
        float intensity = totalBeats > 1 ? (float)beat / (totalBeats - 1) : 1f;
        float angle = boss.Angle + beat * 2.39996f + (float)GD.RandRange(-0.22, 0.22);
        float distFactor = Mathf.Lerp(0.84f, 0.24f, intensity * 0.72f) * (float)GD.RandRange(0.76, 1.08);
        Vector2 position = boss.Position + Vector2.FromAngle(angle) * (boss.Radius * distFactor);
        float blastRadius = Mathf.Lerp(36f, 70f, intensity);

        _vfx.SpawnBossChainExplosion(position, blastRadius, intensity);
        if (beat % 2 == 0)
        {
            decals.AddCrater(position, blastRadius * 0.42f, maxAge: 28f);
        }
        else
        {
            decals.AddSplat(position, blastRadius * 0.40f, new Color(0.11f, 0.09f, 0.07f, 0.48f), 26f);
        }

        OnShakeRequested?.Invoke(Mathf.Lerp(0.20f, 0.42f, intensity));
        OnCameraPunchRequested?.Invoke(position, Mathf.Lerp(2.4f, 5.2f, intensity), Mathf.Lerp(0.010f, 0.022f, intensity));
    }

    public void PlayBossDeathGiantExplosion(EnemyEntity boss, EnemySystem enemies, GroundDecalLayer decals)
    {
        Vector2 center = boss.Position;

        // 地面巨型焦痕弹坑 + 中心腐化油渍
        decals.AddBossScorch(center, boss.Radius * 1.92f, maxAge: 52f);
        decals.AddSplat(center, boss.Radius * 1.15f, new Color(0.13f, 0.14f, 0.08f, 0.42f), 40f);

        _vfx.SpawnBossGiantExplosion(center, boss.Radius);
        OnBossGiantExplosionAudio?.Invoke(center);
        OnMassiveShakeRequested?.Invoke(1.48f);
        OnCameraPunchRequested?.Invoke(center, 11f, 0.075f);

        // 冲击波将附近普通敌人震开，增强巨型爆炸的空间压迫感
        float shockwavePushRadius = boss.Radius * 4.2f;
        enemies.QueryGrid(center, shockwavePushRadius, _aoeBuffer);
        for (int q = 0; q < _aoeBuffer.Count; q++)
        {
            int enemyIndex = _aoeBuffer[q];
            EnemyEntity other = enemies.Enemies[enemyIndex];
            if (!other.Active || other.Kind == EnemyKind.SiegeBeast) continue;
            Vector2 delta = other.Position - center;
            float distSq = delta.LengthSquared();
            if (distSq > shockwavePushRadius * shockwavePushRadius) continue;
            Vector2 pushDir = distSq > 1f ? delta / Mathf.Sqrt(distSq) : Vector2.FromAngle(GD.Randf() * Mathf.Tau);
            float falloff = 1f - Mathf.Sqrt(distSq) / shockwavePushRadius;
            enemies.ApplyKnockback(enemyIndex, pushDir * Mathf.Lerp(140f, 360f, falloff), staggerDuration: 0.45f);
        }
    }

    public void PlayBossDeathAftershock(EnemyEntity boss)
    {
        _vfx.SpawnBossAftershock(boss.Position, boss.Radius);
        OnMassiveShakeRequested?.Invoke(1.08f);
    }

    public void PlayBossDeathDebrisScatter(EnemyEntity boss, GroundDecalLayer decals)
    {
        _vfx.SpawnBossDebrisScatter(boss.Position, boss.Radius);
        OnShakeRequested?.Invoke(0.34f);

        // 喷射首领掉落的废铁堆
        const int pileCount = 9;
        int perPile = Mathf.Max(1, boss.Spec.ScrapDrop / pileCount);
        int remainder = Mathf.Max(0, boss.Spec.ScrapDrop - perPile * pileCount);
        for (int pile = 0; pile < pileCount; pile++)
        {
            float angle = pile * (Mathf.Tau / pileCount) + (float)GD.RandRange(-0.18, 0.18);
            Vector2 dir = Vector2.FromAngle(angle);
            int value = perPile + (pile < remainder ? 1 : 0);
            SpawnScrapDrop(boss.Position + dir * (float)GD.RandRange(14, 34), value, dir * 135f);
        }
    }

    public void PlayBossDeathDebrisGroundImpact(EnemyEntity boss, int impactIndex, GroundDecalLayer decals)
    {
        float angle = impactIndex * 2.39996f + boss.Angle + (float)GD.RandRange(-0.26, 0.26);
        float dist = boss.Radius * (float)GD.RandRange(1.22, 2.08);
        Vector2 impactPos = boss.Position + Vector2.FromAngle(angle) * dist;

        decals.AddCrater(impactPos, (float)GD.RandRange(18, 28), maxAge: 36f);
        decals.AddSplat(impactPos, (float)GD.RandRange(14, 22), new Color(0.08f, 0.06f, 0.05f, 0.52f), 34f);
        _vfx.SpawnBossDebrisGroundImpact(impactPos);
        OnShakeRequested?.Invoke(0.18f);
    }

    public void EmitBossCraterAftermath(Vector2 center)
    {
        _vfx.SpawnBossCraterAftermath(center, BossDefinition.CollisionRadius * 1.35f);
    }

    private void UpdateBossProjectile(ProjectileEntity shot, ConvoyController convoy, ArenaBounds arena,
        GroundDecalLayer decals, float dt)
    {
        shot.Life = Mathf.Min(shot.Life + dt, shot.MaxLife);
        if (shot.Kind is ProjectileKind.SiegeSpore or ProjectileKind.SiegeMine)
        {
            shot.Position = shot.StartPos + shot.Velocity * shot.Life;
            if (shot.Life < shot.MaxLife) return;

            if (shot.Kind == ProjectileKind.SiegeSpore && shot.MineFuse > 0f)
            {
                shot.Kind = ProjectileKind.SiegeMine;
                shot.StartPos = shot.TargetPos;
                shot.Position = shot.TargetPos;
                shot.Velocity = Vector2.Zero;
                shot.Life = 0f;
                shot.MaxLife = shot.MineFuse;
                return;
            }

            shot.Active = false;
            ShowExplosion(shot.TargetPos, shot.SplashRadius, decals, BossDefinition.HeavyColor, useBrokenShockwave: true);
            foreach (ConvoyUnit unit in convoy.Units)
            {
                float reach = shot.SplashRadius + unit.CollisionRadius;
                if (unit.IsAlive && unit.Position.DistanceSquaredTo(shot.TargetPos) <= reach * reach)
                    unit.ApplyDamage(shot.Damage);
            }
            return;
        }

        Vector2 movement = shot.Velocity * dt;
        ConvoyUnit? hit = null;
        float firstContact = float.PositiveInfinity;
        foreach (ConvoyUnit unit in convoy.Units)
        {
            if (!unit.IsAlive) continue;
            float reach = unit.CollisionRadius + shot.Radius;
            Vector2 unitMotion = unit.Velocity * dt;
            Vector2 start = shot.Position - (unit.Position - unitMotion);
            Vector2 relativeMotion = movement - unitMotion;
            float c = start.LengthSquared() - reach * reach;
            float a = relativeMotion.LengthSquared();
            float b = start.Dot(relativeMotion);
            float discriminant = b * b - a * c;
            float contact = c <= 0f ? 0f : a > 0.0001f && discriminant >= 0f
                ? (-b - Mathf.Sqrt(discriminant)) / a : -1f;
            if (contact < 0f || contact > 1f || contact >= firstContact) continue;
            hit = unit;
            firstContact = contact;
        }

        if (hit != null)
        {
            hit.ApplyDamage(shot.Damage);
            shot.Active = false;
            _vfx.SpawnRing(shot.Position + movement * firstContact, 2f, shot.Radius * 2f, shot.Color, 1.2f, 0.15f);
            return;
        }

        shot.Position += movement;
        shot.Active = shot.Life < shot.MaxLife && !arena.IsOutside(shot.Position, -shot.Radius);
    }

    private void UpdateProjectiles(ConvoyController convoy, EnemySystem enemies, ArenaBounds arena, GroundDecalLayer decals, float deltaTime)
    {
        for (int i = 0; i < MaxProjectiles; i++)
        {
            ProjectileEntity projectile = Projectiles[i];
            if (!projectile.Active)
            {
                continue;
            }

            if (projectile.IsBossRound)
                UpdateBossProjectile(projectile, convoy, arena, decals, deltaTime);
            else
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
            int nearIndex = enemies.FindNearestEnemy(projectile.Position, CombatConfig.Projectile.HomingSeekRange);
            if (nearIndex >= 0)
            {
                Vector2 desiredVelocity = (enemies.Enemies[nearIndex].Position - projectile.Position).Normalized()
                    * projectile.Velocity.Length();
                projectile.Velocity = projectile.Velocity.Lerp(
                    desiredVelocity,
                    CombatConfig.Projectile.HomingTurnRate * deltaTime);
            }
        }

        projectile.Position += projectile.Velocity * deltaTime;

        if (projectile.Kind == ProjectileKind.MortarShell)
        {
            _vfx.EmitMortarShellTrail(projectile, deltaTime);
        }
        else if (projectile.Kind == ProjectileKind.AcidGlob)
        {
            _vfx.EmitAcidGlobTrail(projectile, deltaTime);
        }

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

        if (arena.IsOutside(projectile.Position, CombatConfig.Projectile.ArenaDespawnMargin))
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
            _vfx.SpawnAcidImpact(projectile.TargetPos, projectile.SplashRadius, decals);
        }
        else if (projectile.Kind == ProjectileKind.MortarShell)
        {
            float knockback = projectile.Knockback > 0f ? projectile.Knockback : CombatConfig.Explosion.DefaultKnockback;
            float launchVelZ = projectile.LaunchVelZ;
            bool isHeavyArtillery = projectile.IsManualArtillery;

            (int hitCount, int killCount) = TriggerExplosion(
                projectile.Position,
                projectile.SplashRadius,
                projectile.Damage,
                enemies,
                decals,
                projectile.Color,
                projectile.ApplyBurn,
                knockback,
                launchVelZ,
                projectile.ApplyChainLightning,
                isHeavyArtillery);
            CreditManualKills(projectile.Salvo, killCount);

            if (isHeavyArtillery)
            {
                OnLargeExplosion?.Invoke(projectile.Position);

                bool isMultiKill = killCount >= CombatConfig.Explosion.ArtilleryMultiKillThreshold;
                float hitstop = isMultiKill
                    ? CombatConfig.Explosion.ArtilleryHitstopMultiKillSec
                    : hitCount > 0 ? CombatConfig.Explosion.ArtilleryHitstopHitSec : CombatConfig.Explosion.ArtilleryHitstopMissSec;
                float shake = isMultiKill
                    ? CombatConfig.Explosion.ArtilleryShakeMultiKill
                    : hitCount > 0 ? CombatConfig.Explosion.ArtilleryShakeHit : CombatConfig.Explosion.ArtilleryShakeMiss;
                float punchPush = hitCount > 0
                    ? CombatConfig.Explosion.ArtilleryPunchPushHit
                    : CombatConfig.Explosion.ArtilleryPunchPushMiss;
                float zoomPunch = hitCount > 0
                    ? CombatConfig.Explosion.ArtilleryZoomPunchHit
                    : CombatConfig.Explosion.ArtilleryZoomPunchMiss;

                OnHitstopRequested?.Invoke(hitstop);
                OnShakeRequested?.Invoke(shake);
                OnCameraPunchRequested?.Invoke(projectile.Position, punchPush, zoomPunch);
            }
            else
            {
                OnShakeRequested?.Invoke(CombatConfig.Explosion.AutoMortarShake);
            }
        }
    }

    private void TryHitEnemyWithProjectile(ProjectileEntity projectile, EnemySystem enemies, GroundDecalLayer decals)
    {
        enemies.QueryGrid(projectile.Position, projectile.Radius + CombatConfig.Projectile.HitQueryPadding, _queryBuffer);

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
                float knockback = projectile.Knockback > 0f ? projectile.Knockback : CombatConfig.Explosion.DefaultKnockback;
                var result = TriggerExplosion(
                    projectile.Position,
                    projectile.SplashRadius,
                    projectile.Damage,
                    enemies,
                    decals,
                    projectile.Color,
                    projectile.ApplyBurn,
                    knockback);
                CreditManualKills(projectile.Salvo, result.KillCount);
            }
            else
            {
                bool killed = DealDirectDamage(
                    enemies,
                    enemyIndex,
                    projectile.Damage,
                    ignite: projectile.ApplyBurn,
                    slow: false,
                    hitDir: projectile.Velocity.Normalized());
                if (killed) CreditManualKills(projectile.Salvo, 1);

                if (projectile.ApplyChainLightning)
                {
                    TriggerChainLightning(
                        enemyIndex,
                        projectile.Damage * CombatConfig.ChainLightning.DefaultDamageMul,
                        CombatConfig.ChainLightning.DefaultJumps,
                        enemies);
                }
            }

            projectile.Active = false;
            break;
        }
    }

    // ==================== 酸液腐蚀池与废铁磁吸 ====================

    private void UpdateAcidPools(ConvoyController convoy, float deltaTime)
    {
        _acidTickTimer -= deltaTime;
        bool shouldTickDamage = _acidTickTimer <= 0f;
        if (shouldTickDamage)
        {
            _acidTickTimer = CombatConfig.Acid.DamageTickIntervalSec;
        }

        int activePoolCount = 0;
        int chosenPoolIndex = -1;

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

            if (pool.Duration - pool.Age > CombatConfig.Acid.AmbientVfxMinRemainingSec)
            {
                activePoolCount++;
                // 蓄水池抽样：无论场上同时有几滩酸液，始终按全局节流均匀挑选一滩冒出升腾毒雾
                if (GD.Randf() * activePoolCount < 1f)
                {
                    chosenPoolIndex = i;
                }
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

                float hitRadius = pool.Radius + unit.CollisionRadius * CombatConfig.Acid.UnitRadiusFactor;
                if (unit.Position.DistanceSquaredTo(pool.Position) <= hitRadius * hitRadius)
                {
                    unit.ApplyDamage(pool.DamagePerSec * CombatConfig.Acid.DamageTickIntervalSec);
                }
            }
        }

        _acidAmbientVfxTimer -= deltaTime;
        if (_acidAmbientVfxTimer <= 0f && chosenPoolIndex >= 0)
        {
            _acidAmbientVfxTimer = activePoolCount >= CombatConfig.Acid.AmbientVfxDensePoolThreshold
                ? CombatConfig.Acid.AmbientVfxDenseIntervalSec
                : CombatConfig.Acid.AmbientVfxNormalIntervalSec;
            _vfx.EmitAmbientAcidGas(AcidPools[chosenPoolIndex]);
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
        scrap.Position = arena.ClampPoint(scrap.Position + scrap.Velocity * deltaTime, CombatConfig.Scrap.ArenaMargin);
        scrap.Velocity *= Mathf.Exp(-CombatConfig.Scrap.GroundDrag * deltaTime);

        ConvoyUnit? nearestUnit = convoy.FindNearestAlive(scrap.Position, out float bestDistanceSq);
        if (nearestUnit == null)
        {
            return;
        }

        float pickupRadiusSq = CombatConfig.Scrap.PickupRadius * CombatConfig.Scrap.PickupRadius;
        if (bestDistanceSq <= pickupRadiusSq)
        {
            convoy.Scrap += scrap.Value;
            scrap.Active = false;
            _vfx.SpawnFloatingText(
                nearestUnit.Position + new Vector2(0f, -14f),
                $"+{scrap.Value}",
                new Color(1f, 0.86f, 0.34f));
            return;
        }

        if (bestDistanceSq <= magnetRadiusSq)
        {
            float distance = Mathf.Sqrt(bestDistanceSq);
            float pullFactor = 1f - distance / magnetRadius;
            float pullSpeed = Mathf.Lerp(CombatConfig.Scrap.MagnetMinSpeed, CombatConfig.Scrap.MagnetMaxSpeed, pullFactor);
            Vector2 pullDir = (nearestUnit.Position - scrap.Position).Normalized();
            scrap.Position += pullDir * (pullSpeed * deltaTime);
        }
    }

    // ==================== 范围伤害、直线穿透与连锁闪电 ====================

    private (int HitCount, int KillCount) TriggerExplosion(
        Vector2 position,
        float radius,
        float damage,
        EnemySystem enemies,
        GroundDecalLayer decals,
        Color color,
        bool ignite = false,
        float knockback = CombatConfig.Explosion.DefaultKnockback,
        float launchVelZ = 0f,
        bool triggerChain = false,
        bool isHeavyArtillery = false,
        bool useBrokenShockwave = false)
    {
        ShowExplosion(position, radius, decals, color, isHeavyArtillery, useBrokenShockwave);
        return DamageEnemiesInRadius(position, radius, damage, ignite, slow: false, knockback, enemies, launchVelZ, triggerChain);
    }

    private void ShowExplosion(Vector2 position, float radius, GroundDecalLayer decals, Color color,
        bool isHeavyArtillery = false, bool useBrokenShockwave = false)
    {
        float craterRadius = radius * (isHeavyArtillery
            ? CombatConfig.Explosion.HeavyCraterRadiusRatio
            : CombatConfig.Explosion.NormalCraterRadiusRatio);
        float craterAge = isHeavyArtillery
            ? CombatConfig.Explosion.HeavyCraterMaxAgeSec
            : CombatConfig.Explosion.NormalCraterMaxAgeSec;
        decals.AddCrater(position, craterRadius, maxAge: craterAge);
        _vfx.SpawnRichExplosion(position, radius, color, isHeavyArtillery, useBrokenShockwave);
    }

    private (int HitCount, int KillCount) DamageEnemiesInRadius(
        Vector2 center,
        float radius,
        float damage,
        bool ignite,
        bool slow,
        float knockback,
        EnemySystem enemies,
        float launchVelZ = 0f,
        bool triggerChain = false)
    {
        enemies.QueryGrid(center, radius + CombatConfig.Explosion.QueryPadding, _aoeBuffer);
        int chainSeedIndex = -1;
        int hitCount = 0;
        int killCount = 0;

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

            hitCount++;
            Vector2 enemyPos = enemy.Position;
            Vector2 hitDir = distanceSq > 0.01f
                ? delta / Mathf.Sqrt(distanceSq)
                : Vector2.FromAngle(GD.Randf() * Mathf.Tau);
            float radialRatio = Mathf.Clamp(
                Mathf.Sqrt(distanceSq) / Mathf.Max(1f, hitRadius),
                0f,
                CombatConfig.Explosion.RadialFalloffMaxDistanceRatio);
            float radialFactor = 1f - radialRatio * CombatConfig.Explosion.RadialFalloffWeight;

            if (knockback > 0f && enemy.Active)
            {
                Vector2 pushVel = hitDir * (knockback * radialFactor / Mathf.Max(CombatConfig.Explosion.MinEnemyMass, enemy.Mass));
                if (launchVelZ > 0f)
                {
                    float verticalSpeed = launchVelZ * (float)GD.RandRange(
                        CombatConfig.Explosion.LaunchVelZScaleMin,
                        CombatConfig.Explosion.LaunchVelZScaleMax);
                    float spinSpeed = (float)GD.RandRange(
                        CombatConfig.Explosion.LaunchSpinMin,
                        CombatConfig.Explosion.LaunchSpinMax);
                    enemies.LaunchEnemy(enemyIndex, pushVel, verticalSpeed, spinSpeed);
                }
                else
                {
                    float staggerSec = Mathf.Clamp(
                        CombatConfig.Explosion.KnockbackStaggerBaseSec
                            + CombatConfig.Explosion.KnockbackStaggerRadialBonusSec * radialFactor,
                        CombatConfig.Explosion.KnockbackStaggerMinSec,
                        CombatConfig.Explosion.KnockbackStaggerMaxSec);
                    enemies.ApplyKnockback(enemyIndex, pushVel, staggerSec);
                }
            }

            bool killed = DealDirectDamage(enemies, enemyIndex, damage, ignite, slow, hitDir);
            if (killed)
            {
                killCount++;
            }

            _vfx.SpawnEnemyHitSparks(enemyPos, hitDir, killed);

            if (chainSeedIndex < 0)
            {
                chainSeedIndex = enemyIndex;
            }
        }

        if (triggerChain && chainSeedIndex >= 0)
        {
            TriggerChainLightning(
                chainSeedIndex,
                damage * CombatConfig.ChainLightning.DefaultDamageMul,
                CombatConfig.ChainLightning.DefaultJumps,
                enemies);
        }

        return (hitCount, killCount);
    }

    private int DamageEnemiesAlongLine(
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
            return 0;
        }

        Vector2 direction = segment.Normalized();
        int kills = 0;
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
                if (DealDirectDamage(enemies, i, damage, ignite, slow: false, hitDir: direction)) kills++;
            }
        }
        return kills;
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

        float searchRange = CombatConfig.ChainLightning.SearchRange;
        float searchRangeSq = searchRange * searchRange;

        for (int jump = 0; jump < jumps; jump++)
        {
            enemies.QueryGrid(currentPos, searchRange, _chainBuffer);

            int bestIndex = -1;
            float bestDistanceSq = searchRangeSq;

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

            _vfx.SpawnBeam(
                currentPos,
                nextPos,
                CombatConfig.ChainLightning.BeamColor,
                CombatConfig.ChainLightning.BeamWidth,
                CombatConfig.ChainLightning.BeamDurationSec);
            enemies.ApplyDamage(bestIndex, damage, hitDir: (nextPos - currentPos).Normalized());

            currentPos = nextPos;
            damage *= CombatConfig.ChainLightning.JumpDamageDecay;
        }
    }

    // ==================== 对象池分配与外部特效转发 ====================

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
        Vector2 targetPos = default,
        float knockback = CombatConfig.Explosion.DefaultKnockback,
        float launchVelZ = 0f,
        bool isManualArtillery = false,
        float mineFuse = 0f,
        Vector2 launchVisualOffset = default,
        ManualSalvo? salvo = null)
    {
        int first = kind >= ProjectileKind.SiegeBio ? MaxProjectiles - 1 : 0;
        int step = first == 0 ? 1 : -1;
        for (int i = first; i >= 0 && i < MaxProjectiles; i += step)
        {
            if (Projectiles[i].Active)
            {
                continue;
            }

            ProjectileEntity projectile = Projectiles[i];
            projectile.Active = true;
            projectile.IsEnemy = isEnemy;
            projectile.IsManualArtillery = isManualArtillery;
            projectile.Salvo = salvo;
            projectile.Kind = kind;
            projectile.StartPos = position;
            projectile.Position = position;
            projectile.Velocity = velocity;
            projectile.TargetPos = targetPos;
            projectile.LaunchVisualOffset = launchVisualOffset;
            projectile.Damage = damage;
            projectile.Radius = radius;
            projectile.SplashRadius = splashRadius;
            projectile.Knockback = knockback;
            projectile.LaunchVelZ = launchVelZ;
            projectile.Life = 0f;
            projectile.MaxLife = maxLife;
            projectile.TrailTimer = 0f;
            projectile.MineFuse = mineFuse;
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
        pool.Duration = CombatConfig.Acid.PoolDurationSec;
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

            float scatterSpeed = (float)GD.RandRange(
                CombatConfig.Scrap.DropScatterSpeedMin,
                CombatConfig.Scrap.DropScatterSpeedMax);
            Vector2 scatterVelocity = Vector2.FromAngle(GD.Randf() * Mathf.Tau) * scatterSpeed;
            scrap.Velocity = scatterVelocity + pushDir.LimitLength(CombatConfig.Scrap.DropPushMaxSpeed);
            return;
        }
    }

    public void SpawnRing(Vector2 position, float startRadius, float endRadius, Color color, float width, float duration)
    {
        _vfx.SpawnRing(position, startRadius, endRadius, color, width, duration);
    }

    public void SpawnBeam(Vector2 startPos, Vector2 endPos, Color color, float width, float duration)
    {
        _vfx.SpawnBeam(startPos, endPos, color, width, duration);
    }

    public void SpawnExplosionFlash(Vector2 position, float startRadius, float endRadius, Color color, float duration)
    {
        _vfx.SpawnExplosionFlash(position, startRadius, endRadius, color, duration);
    }

    public void SpawnFloatingText(Vector2 position, string text, Color color)
    {
        _vfx.SpawnFloatingText(position, text, color);
    }
}
