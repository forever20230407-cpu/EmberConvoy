using System;
using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Convoy;

/// <summary>
/// 车队中的单个作战单位：
/// 主车拥有固定基础车体与可更换顶置主炮；车厢平台提供模块装载位。
/// </summary>
public sealed class ConvoyUnit
{
    public int Id { get; }
    public bool IsMainTractor { get; }

    // 组合装配数据
    public TractorPartInstance? TractorTurret { get; set; }
    public CarriageHullInstance? Hull { get; }
    public MountModuleInstance?[] MountedModules { get; }

    // 派生汇总属性（每次装配改动或升阶后由 RebuildDerivedStats 重算）
    public string DisplayName { get; private set; } = "";
    public Color AccentColor { get; private set; } = Colors.White;
    public string ChassisAssetKey { get; private set; } = "ram_t1";
    public string? TractorTurretAssetKey { get; private set; }
    public float VisualScale { get; private set; } = 1.0f;
    public int DisplayTier { get; private set; } = 1;

    public float CollisionRadius { get; private set; } = 15f;
    public float RearHitchOffset { get; private set; } = 15f;
    public float FrontHitchOffset { get; private set; } = 14f;

    public float MaxHp { get; private set; }
    public float MaxShield { get; private set; }
    public float ShieldRegenPerSec { get; private set; }

    public float RamDamage { get; private set; }
    public float RamKnockback { get; private set; }
    public float RamSelfDamageRatio { get; private set; } = GameConfig.RamSelfDamageRatioNormal;
    public float NitroRamDamageBonus { get; private set; }
    public float RamShieldGain { get; private set; }
    public bool RamIgnites { get; private set; }
    public bool RamSlows { get; private set; }
    public float ChargerCounterMul { get; private set; } = 0.45f;
    public bool IsArmoredRammer { get; private set; }
    public bool IsWhipSpecialist { get; private set; }

    // 主车机动与载重属性
    public float CruiseSpeed { get; private set; } = GameConfig.BaseCruiseSpeed;
    public float TurnRate { get; private set; } = GameConfig.BaseTurnRate;
    public float NitroSpeedMul { get; private set; } = GameConfig.NitroSpeedMul;
    public float NitroBurnMul { get; private set; } = 1f;
    public float DriftNitroMul { get; private set; } = 1f;
    public float WallDamageMul { get; private set; } = 1f;
    public int TowCapacity { get; private set; } = 12;
    public int MaxCarriages { get; private set; } = 5;

    // 主车炮台（自动副炮 + 左键主动）
    public WeaponPattern TractorAutoWeapon { get; private set; } = WeaponPattern.MainFlak;
    public float TractorAutoRange { get; private set; } = 175f;
    public float TractorAutoFireInterval { get; private set; } = 0.68f;
    public float TractorAutoBaseDamage { get; private set; } = 20f;
    public ManualFireMode TractorManualMode { get; private set; } = ManualFireMode.MortarArtillery;
    public float TractorManualCooldown { get; private set; } = GameConfig.ManualAttackCooldownSec;
    public float TractorManualEnergyCost { get; private set; } = GameConfig.ManualAttackEnergyCost;
    public float TractorManualDamage { get; private set; } = GameConfig.ManualAttackDamage;
    public float TractorManualSplashRadius { get; private set; } = GameConfig.ManualAttackSplashRadius;
    public float TractorManualRange { get; private set; } = GameConfig.ManualAttackMaxRange;

    // 车厢平台与模块汇总能力
    public float CarriageWeaponDamageMul { get; private set; } = 1f;
    public int PowerOutput { get; private set; }
    public int PowerDraw { get; private set; }
    public int TotalWeight { get; private set; }
    public bool HasActiveGenerator { get; private set; }
    public float MagnetBonus { get; private set; }
    public int TractorScrapGenAmount { get; private set; }
    public float TractorScrapGenInterval { get; private set; }
    public float LocalAuraFireRateBonus { get; private set; }
    public float LocalAuraHealPerSec { get; private set; }
    public float LocalAuraShieldRegenBonus { get; private set; }
    public int LocalAuraElementLevel { get; private set; }

    public bool IsAlive => Hp > 0f;

    // 位置与运动学状态
    public Vector2 Position;
    public Vector2 Velocity;
    public float Angle;
    public float VisualSlipAngle;
    public float TurretAngle;
    public float TurretRecoil;
    public float BounceZ;
    public float BounceVelZ;

    // 编队循迹与甩尾状态
    public float CurrentTrailDist;
    public float TargetTrailDist;
    public float WhipOffset;
    public float ActualSpeed;
    public float LateralWhipSpeed;
    public bool IsWhipCrushing;

    // 生命、护盾与计时器
    public float Hp;
    public float Shield;
    public float ShieldRegenDelay;
    public float FireCooldown;
    public float ScrapGenTimer;
    public float InvulnTimer;
    public bool CinematicProtected;
    public float HitFlashTimer;
    public float MergeGlowTimer;
    public float RamRecoilHeat;

    // 来自电网与相邻车厢的实时战斗增益
    public float BuffFireRateMul = 1f;
    public float BuffHealPerSec;
    public float BuffShieldRegenBonus;
    public int BuffElementLevel;
    public bool IsPowerLinked;

    /// <summary>
    /// 构造主车单位（固定整车底板 + 独立顶置主炮）。
    /// </summary>
    public ConvoyUnit(int id, TractorPartInstance turret, Vector2 position, float angle)
    {
        Id = id;
        IsMainTractor = true;
        TractorTurret = turret;
        MountedModules = Array.Empty<MountModuleInstance?>();
        Position = position;
        Angle = angle;
        TurretAngle = angle;
        RebuildDerivedStats(resetVitals: true);
    }

    /// <summary>
    /// 构造挂接车厢单位（自带车厢平台与若干装载位）。
    /// </summary>
    public ConvoyUnit(int id, CarriageHullInstance hull, Vector2 position, float angle)
    {
        Id = id;
        IsMainTractor = false;
        Hull = hull;
        MountedModules = new MountModuleInstance?[hull.Def.Sockets.Length];
        Position = position;
        Angle = angle;
        TurretAngle = angle;
        RebuildDerivedStats(resetVitals: true);
    }

    public int MountedCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < MountedModules.Length; i++)
            {
                if (MountedModules[i] != null)
                {
                    count++;
                }
            }
            return count;
        }
    }

    public int FindFirstEmptySocket()
    {
        for (int i = 0; i < MountedModules.Length; i++)
        {
            if (MountedModules[i] == null)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>
    /// 根据当前装配的零件/车厢平台/装载模块重新汇总全部战斗与物理参数。
    /// </summary>
    public void RebuildDerivedStats(bool resetVitals = false)
    {
        if (IsMainTractor && TractorTurret != null)
        {
            RebuildTractorStats();
        }
        else if (Hull != null)
        {
            RebuildCarriageStats();
        }

        if (resetVitals)
        {
            Hp = MaxHp;
            Shield = MaxShield;
            ScrapGenTimer = TractorScrapGenInterval > 0f ? TractorScrapGenInterval * 0.6f : 0f;
        }
        else
        {
            Hp = Mathf.Min(Hp, MaxHp);
            Shield = Mathf.Min(Shield, MaxShield);
        }
    }

    public void TriggerUpgradeFeedback()
    {
        BounceZ = 20f;
        BounceVelZ = 55f;
        MergeGlowTimer = 1.0f;
    }

    /// <summary>
    /// 在进入新一波战斗前恢复满血满盾并重置所有装载位临时战斗状态。
    /// </summary>
    public void RestoreForNextWave()
    {
        RebuildDerivedStats(resetVitals: true);

        InvulnTimer = 0.6f;
        CinematicProtected = false;
        IsWhipCrushing = false;
        ShieldRegenDelay = 0f;
        FireCooldown = 0f;
        HitFlashTimer = 0f;
        RamRecoilHeat = 0f;
        BounceZ = 0f;
        BounceVelZ = 0f;
        WhipOffset = 0f;
        LateralWhipSpeed = 0f;

        for (int i = 0; i < MountedModules.Length; i++)
        {
            MountModuleInstance? mod = MountedModules[i];
            if (mod == null)
            {
                continue;
            }

            mod.TurretAngle = Angle;
            mod.TurretRecoil = 0f;
            mod.FireCooldown = i * 0.08f;
            mod.ScrapGenTimer = mod.Def.ScrapGenInterval > 0f ? mod.Def.ScrapGenInterval * 0.6f : 0f;
        }
    }

    public Vector2 GetRearHitchWorldPos()
    {
        return Position - Vector2.FromAngle(Angle + VisualSlipAngle) * RearHitchOffset;
    }

    public Vector2 GetFrontHitchWorldPos()
    {
        return IsMainTractor
            ? Position
            : Position + Vector2.FromAngle(Angle) * FrontHitchOffset;
    }

    public Vector2 GetMuzzleWorldPos()
    {
        float muzzleForwardOffset = 10f + (DisplayTier - 1) * 2.5f;
        return Position + Vector2.FromAngle(TurretAngle) * muzzleForwardOffset;
    }

    /// <summary>
    /// 承受伤害：优先由护盾吸收，溢出部分扣减车体装甲生命值，返回实际生效伤害量。
    /// </summary>
    public float ApplyDamage(float damage)
    {
        if (!IsAlive || InvulnTimer > 0f || CinematicProtected || damage <= 0f)
        {
            return 0f;
        }

        float prevVital = Hp + Shield;
        ShieldRegenDelay = GameConfig.ShieldRegenDelaySec;
        HitFlashTimer = 0.10f;

        if (Shield > 0f)
        {
            float absorbed = Mathf.Min(Shield, damage);
            Shield -= absorbed;
            damage -= absorbed;
        }

        if (damage > 0f)
        {
            Hp = Mathf.Max(0f, Hp - damage);
        }

        return prevVital - (Hp + Shield);
    }

    public void Heal(float amount)
    {
        if (!IsAlive || amount <= 0f)
        {
            return;
        }

        Hp = Mathf.Min(MaxHp, Hp + amount);
    }

    public void RestoreShield(float amount)
    {
        if (!IsAlive || amount <= 0f || MaxShield <= 0f)
        {
            return;
        }

        Shield = Mathf.Min(MaxShield, Shield + amount);
    }

    private void RebuildTractorStats()
    {
        TractorPartInstance turret = TractorTurret!;

        float turretDmgMul = PartScaling.GetTierStatMul(turret.Tier) * (turret.Affix == PartAffix.Overclocked ? 1.18f : 1f);
        float turretRateMul = PartScaling.GetTierFireRateMul(turret.Tier) * (turret.Affix == PartAffix.Overclocked ? 1.10f : 1f);

        DisplayName = "重装牵引主车";
        AccentColor = Color.FromHtml("#FA7A38");
        ChassisAssetKey = PartCatalog.DefaultTractorChassisAssetKey;
        TractorTurretAssetKey = turret.Def.VisualAssetKey;
        DisplayTier = turret.Tier;
        VisualScale = 1.10f;

        CollisionRadius = 16.5f;
        RearHitchOffset = MathF.Round(CollisionRadius * 0.96f, 1);
        FrontHitchOffset = 0f;

        // 保留主战车原有基础生存数值（325 血 / 70 盾 / 2.5 回盾），叠加炮台附带耐久与重甲词条
        float hp = 325f + ScaleVitalPart(turret.Def.BonusHp, turret.Tier, turret.Affix);
        float shield = 70f + ScaleVitalPart(turret.Def.BonusShield, turret.Tier, turret.Affix);

        MaxHp = Mathf.Max(140f, hp);
        MaxShield = Mathf.Max(0f, shield);
        ShieldRegenPerSec = 2.5f + turret.Def.BonusShieldRegen * PartScaling.GetTierStatMul(turret.Tier);

        // 保留主战车基础机动与牵引参数（随主炮升阶小幅扩容牵引载重，开放全车厢编队上限）
        CruiseSpeed = GameConfig.BaseCruiseSpeed;
        TurnRate = GameConfig.BaseTurnRate;
        NitroSpeedMul = GameConfig.NitroSpeedMul;
        NitroBurnMul = 1f;
        DriftNitroMul = 1f;
        WallDamageMul = 1f;
        TowCapacity = 16 + (turret.Tier - 1) * 4 + (turret.Affix == PartAffix.Lightweight ? 2 : 0);
        MaxCarriages = GameConfig.MaxCarriages;

        // 保留主战车基础冲撞参数
        RamDamage = 66f;
        RamKnockback = 295f;
        RamSelfDamageRatio = GameConfig.RamSelfDamageRatioArmored;
        NitroRamDamageBonus = 0f;
        RamShieldGain = 0f;
        RamIgnites = false;
        RamSlows = false;
        ChargerCounterMul = 0.50f;
        IsArmoredRammer = true;
        IsWhipSpecialist = false;

        // 主车顶置炮台参数（自动炮台 + 左键手动重炮）
        TractorAutoWeapon = turret.Def.AutoWeapon;
        TractorAutoRange = turret.Def.AutoRange * (1f + (turret.Tier - 1) * 0.10f);
        TractorAutoFireInterval = Mathf.Max(0.08f, turret.Def.AutoFireInterval / turretRateMul);
        TractorAutoBaseDamage = turret.Def.AutoBaseDamage * turretDmgMul;

        TractorManualMode = turret.Def.ManualMode;
        TractorManualCooldown = Mathf.Max(0.10f, turret.Def.ManualCooldown / turretRateMul);
        TractorManualEnergyCost = turret.Def.ManualEnergyCost;
        TractorManualDamage = turret.Def.ManualDamage * turretDmgMul;
        TractorManualSplashRadius = turret.Def.ManualSplashRadius * (1f + (turret.Tier - 1) * 0.08f);
        TractorManualRange = turret.Def.ManualRange * (1f + (turret.Tier - 1) * 0.06f);

        // 保留主战车基础供电 (+4⚡) 与自重
        PowerOutput = 4;
        PowerDraw = turret.EffectivePowerDraw;
        TotalWeight = 2 + turret.EffectiveWeight;
        HasActiveGenerator = false;

        MagnetBonus = 0f;
        TractorScrapGenAmount = 0;
        TractorScrapGenInterval = 0f;

        LocalAuraFireRateBonus = 0f;
        LocalAuraHealPerSec = 0f;
        LocalAuraShieldRegenBonus = 0f;
        LocalAuraElementLevel = 0;
        CarriageWeaponDamageMul = 1f;
    }

    private void RebuildCarriageStats()
    {
        CarriageHullInstance hull = Hull!;
        CarriageHullDef def = hull.Def;
        float hullTierMul = PartScaling.GetTierStatMul(hull.Tier);

        DisplayName = hull.FullDisplayName;
        AccentColor = def.AccentColor;
        ChassisAssetKey = def.VisualAssetKey;
        TractorTurretAssetKey = null;
        DisplayTier = hull.Tier;
        VisualScale = 1.0f + (hull.Tier - 1) * 0.07f;

        CollisionRadius = def.CollisionRadius * (1f + (hull.Tier - 1) * 0.06f);
        RearHitchOffset = MathF.Round(CollisionRadius * 0.94f, 1);
        FrontHitchOffset = MathF.Round(CollisionRadius * 0.98f, 1);

        float hp = hull.EffectiveMaxHp;
        float shield = hull.EffectiveMaxShield;
        float shieldRegen = def.ShieldRegenPerSec * hullTierMul;

        float hullWeaponBonus = def.WeaponDamageBonus * (1f + (hull.Tier - 1) * 0.4f);
        if (hull.Affix == PartAffix.Overclocked)
        {
            hullWeaponBonus += 0.14f;
        }
        CarriageWeaponDamageMul = 1f + hullWeaponBonus;

        float genBonus = def.GeneratorOutputBonus * (1f + (hull.Tier - 1) * 0.35f);
        float supportMul = 1f + def.SupportBonusMul * (1f + (hull.Tier - 1) * 0.35f);

        int powerOut = hull.Affix == PartAffix.Efficient ? 1 : 0;
        int powerDraw = 0;
        int weight = hull.EffectiveWeight;
        float magnet = 0f;

        float auraFireRate = def.NeighborFireRateAura * (1f + (hull.Tier - 1) * 0.35f);
        float auraHeal = def.NeighborHealAura * hullTierMul;
        float auraShieldRegen = 0f;
        int auraElemLevel = 0;

        for (int i = 0; i < MountedModules.Length; i++)
        {
            MountModuleInstance? mod = MountedModules[i];
            if (mod == null)
            {
                continue;
            }

            DisplayTier = Mathf.Max(DisplayTier, mod.Tier);
            hp += mod.EffectiveBonusHp;
            shield += mod.EffectiveBonusShield;
            shieldRegen += mod.Def.BonusShieldRegen * PartScaling.GetTierStatMul(mod.Tier);

            powerOut += mod.GetPowerOutput(genBonus);
            powerDraw += mod.EffectivePowerDraw;
            weight += mod.EffectiveWeight;
            magnet += mod.EffectiveMagnetBonus;

            float modTierMul = PartScaling.GetTierStatMul(mod.Tier);
            float modSupportScale = mod.Def.Category == ModuleCategory.Support ? supportMul : 1f;
            auraFireRate += mod.Def.AuraFireRateBonus * (1f + (mod.Tier - 1) * 0.4f) * modSupportScale;
            auraHeal += mod.Def.AuraHealPerSec * modTierMul * modSupportScale;
            auraShieldRegen += mod.Def.AuraShieldRegenBonus * modTierMul * modSupportScale;

            if (mod.Def.AuraElementLevel > 0)
            {
                int elem = mod.Def.AuraElementLevel + (mod.Tier >= 3 ? 1 : 0);
                auraElemLevel = Mathf.Max(auraElemLevel, elem);
            }
        }

        MaxHp = hp;
        MaxShield = shield;
        ShieldRegenPerSec = shieldRegen;

        RamDamage = def.RamDamage * hullTierMul;
        RamKnockback = def.RamKnockback * (1f + (hull.Tier - 1) * 0.12f);
        IsWhipSpecialist = def.IsWhipSpecialist;
        IsArmoredRammer = def.IsArmored || def.IsWhipSpecialist;
        RamSelfDamageRatio = IsArmoredRammer ? GameConfig.RamSelfDamageRatioArmored : GameConfig.RamSelfDamageRatioNormal;
        NitroRamDamageBonus = 0f;
        RamShieldGain = 0f;
        RamIgnites = false;
        RamSlows = false;
        ChargerCounterMul = 0.45f;

        PowerOutput = powerOut;
        PowerDraw = powerDraw;
        TotalWeight = weight;
        HasActiveGenerator = powerOut >= 3;
        MagnetBonus = magnet;
        TractorScrapGenAmount = 0;
        TractorScrapGenInterval = 0f;

        LocalAuraFireRateBonus = auraFireRate;
        LocalAuraHealPerSec = auraHeal;
        LocalAuraShieldRegenBonus = auraShieldRegen;
        LocalAuraElementLevel = auraElemLevel;
    }

    private static float ScaleVitalPart(float baseValue, int tier, PartAffix affix)
    {
        if (baseValue <= 0f)
        {
            return affix == PartAffix.Reinforced ? 24f * PartScaling.GetTierStatMul(tier) : 0f;
        }

        float scaled = baseValue * PartScaling.GetTierStatMul(tier);
        if (affix == PartAffix.Reinforced)
        {
            scaled *= 1.25f;
        }
        return scaled;
    }
}
