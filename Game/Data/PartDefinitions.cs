using System;
using Godot;

namespace ConvoyArena.Data;

/// <summary>
/// 车厢装载位模块的功能大类。
/// </summary>
public enum ModuleCategory
{
    Weapon = 0,    // 武器类（机枪、机炮、霰弹、迫击炮、激光）
    Generator = 1, // 能源类（发电机、聚变反应堆）
    Support = 2    // 辅助类（维修、护盾、增压中继）
}

/// <summary>
/// 主车左键手动开火模式（由装配的顶置主炮决定）。
/// </summary>
public enum ManualFireMode
{
    MortarArtillery = 0, // 重型曲射迫击炮（高范围爆破）
    GatlingBarrage = 1,  // 穿甲机炮扫射（低耗高频连射）
    IonRailBeam = 2,     // 贯穿离子光束 + 追踪导弹
    EmpNovaBurst = 3     // 电磁震荡冲击波（大范围控场清潮）
}

/// <summary>
/// 零件废土随机词条，让商店随机拼装更具变化性。
/// </summary>
public enum PartAffix
{
    None = 0,
    Overclocked, // 超频：提升武器输出或产电，耗电设备增加耗电
    Lightweight, // 轻量化：重量 -1（最低 0），机动更轻盈
    Reinforced,  // 强化装甲：额外生命与护盾
    Efficient,   // 节能改造：耗电 -1（或产电 +1）
    Salvaged     // 废土淘货：售价便宜 25%
}

/// <summary>
/// 车厢底板上的单个三维挂点定义（对应 38° 俯视预渲染投影坐标系）。
/// </summary>
public readonly record struct MountSocketDef(
    float LocalX,
    float LocalY,
    float LocalZ,
    float Scale = 0.80f);

/// <summary>
/// 主车顶置主炮的静态规格模板（自动炮台 + 左键手动重炮）。
/// </summary>
public sealed record TractorPartDef
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required string Summary { get; init; }
    public required Color AccentColor { get; init; }
    public required string VisualAssetKey { get; init; }
    public required int BaseBuyCost { get; init; }
    public int Weight { get; init; }

    // 附带耐久与耗电
    public float BonusHp { get; init; }
    public float BonusShield { get; init; }
    public float BonusShieldRegen { get; init; }
    public int PowerDraw { get; init; }

    // 炮台属性（自动炮台 + 左键主动）
    public WeaponPattern AutoWeapon { get; init; } = WeaponPattern.MainFlak;
    public string AutoWeaponName { get; init; } = "";
    public float AutoRange { get; init; } = 175f;
    public float AutoFireInterval { get; init; } = 0.72f;
    public float AutoBaseDamage { get; init; } = 20f;

    public ManualFireMode ManualMode { get; init; } = ManualFireMode.MortarArtillery;
    public string ManualSkillName { get; init; } = "";
    public float ManualCooldown { get; init; } = GameConfig.ManualAttackCooldownSec;
    public float ManualEnergyCost { get; init; } = GameConfig.ManualAttackEnergyCost;
    public float ManualDamage { get; init; } = GameConfig.ManualAttackDamage;
    public float ManualSplashRadius { get; init; } = GameConfig.ManualAttackSplashRadius;
    public float ManualRange { get; init; } = GameConfig.ManualAttackMaxRange;
}

/// <summary>
/// 可挂接在车队后的车厢平台规格（自带若干装载位与平台特性）。
/// </summary>
public sealed record CarriageHullDef
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required string RoleTag { get; init; }
    public required string Summary { get; init; }
    public required Color AccentColor { get; init; }
    public required string VisualAssetKey { get; init; }
    public required int BaseBuyCost { get; init; }
    public required int Weight { get; init; }

    public required float MaxHp { get; init; }
    public required float MaxShield { get; init; }
    public required float ShieldRegenPerSec { get; init; }
    public required float CollisionRadius { get; init; }
    public required float RamDamage { get; init; }
    public required float RamKnockback { get; init; }
    public required MountSocketDef[] Sockets { get; init; }

    public bool IsWhipSpecialist { get; init; }
    public bool IsArmored { get; init; }
    public float WeaponDamageBonus { get; init; }
    public float GeneratorOutputBonus { get; init; }
    public float SupportBonusMul { get; init; }
    public float NeighborFireRateAura { get; init; }
    public float NeighborHealAura { get; init; }
}

/// <summary>
/// 车厢装载位上可安装的模块规格（机枪、发电机、维修塔等）。
/// </summary>
public sealed record MountModuleDef
{
    public required string Id { get; init; }
    public required ModuleCategory Category { get; init; }
    public required string DisplayName { get; init; }
    public required string Summary { get; init; }
    public required Color AccentColor { get; init; }
    public required string VisualTurretAssetKey { get; init; }
    public required int BaseBuyCost { get; init; }
    public required int Weight { get; init; }

    /// <summary>
    /// 电力变化：正数表示发电（发电机），负数表示耗电（机枪/重炮/辅助）。
    /// </summary>
    public int PowerDelta { get; init; }

    public float BonusHp { get; init; }
    public float BonusShield { get; init; }
    public float BonusShieldRegen { get; init; }

    // 武器开火参数（Weapon / Generator / Support 均允许带主武器或自卫攻击）
    public bool HasWeapon { get; init; }
    public WeaponPattern Weapon { get; init; } = WeaponPattern.TwinMachineGun;
    public float WeaponRange { get; init; } = 240f;
    public float FireInterval { get; init; } = 0.35f;
    public float BaseDamage { get; init; } = 15f;
    public bool RotatesIndependently { get; init; } = true;

    // 能源、经济与辅助光环参数
    public float MagnetBonus { get; init; }
    public int ScrapGenAmount { get; init; }
    public float ScrapGenInterval { get; init; }
    public float AuraFireRateBonus { get; init; }
    public float AuraHealPerSec { get; init; }
    public float AuraShieldRegenBonus { get; init; }
    public int AuraElementLevel { get; init; }
}

/// <summary>
/// 零件词条与阶级缩放计算工具。
/// </summary>
public static class PartScaling
{
    public const float OverclockedOutputMul = 1.18f;
    public const float OverclockedRateMul = 1.10f;
    public const float OverclockedHullWeaponBonus = 0.14f;
    public const float SelfAuraMul = 0.65f;
    public const float SalvagedBuyMul = 0.75f;
    public const float SalvagedSellMul = 0.85f;

    public static float GetTierStatMul(int tier) => Mathf.Clamp(tier, 1, 3) switch
    {
        1 => 1.0f,
        2 => 1.62f,
        _ => 2.55f
    };

    public static float GetTierFireRateMul(int tier) => Mathf.Clamp(tier, 1, 3) switch
    {
        1 => 1.0f,
        2 => 1.24f,
        _ => 1.52f
    };

    public static float GetTierPowerMul(int tier) => Mathf.Clamp(tier, 1, 3) switch
    {
        1 => 1.0f,
        2 => 1.75f,
        _ => 2.75f
    };

    public static int GetTierBuyCost(int baseCost, int tier, PartAffix affix)
    {
        float tierMul = Mathf.Clamp(tier, 1, 3) switch
        {
            1 => 1.0f,
            2 => 1.85f,
            _ => 3.30f
        };

        float affixMul = affix == PartAffix.Salvaged ? SalvagedBuyMul : affix == PartAffix.None ? 1.0f : 1.12f;
        return Mathf.Max(5, Mathf.RoundToInt(baseCost * tierMul * affixMul));
    }

    public static int GetSellPrice(int baseCost, int tier, PartAffix affix)
    {
        int copies = Mathf.Clamp(tier, 1, 3) switch
        {
            1 => 1,
            2 => 2,
            _ => 4
        };
        float affixMul = affix == PartAffix.Salvaged ? SalvagedSellMul : 1.0f;
        return Mathf.Max(2, Mathf.RoundToInt(baseCost * copies * affixMul * GameConfig.SellRefundRatio));
    }

    public static string GetAffixTag(PartAffix affix) => affix switch
    {
        PartAffix.Overclocked => "超频",
        PartAffix.Lightweight => "轻量化",
        PartAffix.Reinforced => "重甲",
        PartAffix.Efficient => "节能",
        PartAffix.Salvaged => "淘货",
        _ => ""
    };

    public static PartAffix PickBetterAffix(PartAffix a, PartAffix b)
    {
        if (a == PartAffix.None) return b;
        if (b == PartAffix.None) return a;
        if (a == PartAffix.Salvaged) return b;
        return a;
    }
}

/// <summary>
/// 主车顶置主炮的运行时实例（带阶级与词条）。
/// </summary>
public sealed class TractorPartInstance
{
    public int InstanceId { get; }
    public TractorPartDef Def { get; }
    public int Tier { get; set; }
    public PartAffix Affix { get; set; }

    public TractorPartInstance(int instanceId, TractorPartDef def, int tier = 1, PartAffix affix = PartAffix.None)
    {
        InstanceId = instanceId;
        Def = def;
        Tier = Mathf.Clamp(tier, 1, 3);
        Affix = affix;
    }

    public int EffectiveWeight => Mathf.Max(0, Def.Weight - (Affix == PartAffix.Lightweight ? 1 : 0));
    public int EffectiveTowCapacity => 16 + (Tier - 1) * 4 + (Affix == PartAffix.Lightweight ? 2 : 0);
    public float EffectiveBonusHp => ScaleVital(Def.BonusHp);
    public float EffectiveBonusShield => ScaleVital(Def.BonusShield);

    private float DamageMul => PartScaling.GetTierStatMul(Tier) *
        (Affix == PartAffix.Overclocked ? PartScaling.OverclockedOutputMul : 1f);
    private float RateMul => PartScaling.GetTierFireRateMul(Tier) *
        (Affix == PartAffix.Overclocked ? PartScaling.OverclockedRateMul : 1f);

    public float EffectiveAutoDamage => Def.AutoBaseDamage * DamageMul;
    public float EffectiveAutoFireInterval => Mathf.Max(0.08f, Def.AutoFireInterval / RateMul);
    public float EffectiveManualDamage => Def.ManualDamage * DamageMul;
    public float EffectiveManualCooldown => Mathf.Max(0.10f, Def.ManualCooldown / RateMul);
    public float EffectiveManualSplashRadius => Def.ManualSplashRadius * (1f + (Tier - 1) * 0.08f);

    private float ScaleVital(float baseValue)
    {
        float scale = PartScaling.GetTierStatMul(Tier);
        if (baseValue <= 0f)
            return Affix == PartAffix.Reinforced ? 24f * scale : 0f;
        return baseValue * scale * (Affix == PartAffix.Reinforced ? 1.25f : 1f);
    }

    public int EffectivePowerDraw
    {
        get
        {
            int draw = Def.PowerDraw;
            if (Affix == PartAffix.Overclocked && draw > 0) draw += 1;
            if (Affix == PartAffix.Efficient) draw = Mathf.Max(0, draw - 1);
            return draw;
        }
    }

    public int SellPrice => PartScaling.GetSellPrice(Def.BaseBuyCost, Tier, Affix);

    public string FullDisplayName
    {
        get
        {
            string prefix = PartScaling.GetAffixTag(Affix);
            return prefix.Length > 0 ? $"{prefix}·{Def.DisplayName}" : Def.DisplayName;
        }
    }
}

/// <summary>
/// 车厢装载模块的运行时实例（机枪、发电机、维修塔等）。
/// </summary>
public sealed class MountModuleInstance
{
    public int InstanceId { get; }
    public MountModuleDef Def { get; }
    public int Tier { get; set; }
    public PartAffix Affix { get; set; }

    // 战斗中每个装载位的独立状态
    public float TurretAngle;
    public float TurretRecoil;
    public float FireCooldown;
    public float ScrapGenTimer;

    public MountModuleInstance(int instanceId, MountModuleDef def, int tier = 1, PartAffix affix = PartAffix.None)
    {
        InstanceId = instanceId;
        Def = def;
        Tier = Mathf.Clamp(tier, 1, 3);
        Affix = affix;
    }

    public int EffectiveWeight => Mathf.Max(0, Def.Weight - (Affix == PartAffix.Lightweight ? 1 : 0));

    /// <summary>
    /// 发电模块的产电量（受阶级、词条及所在车厢能源加成影响）。
    /// </summary>
    public int GetPowerOutput(float hullGeneratorBonus = 0f)
    {
        if (Def.PowerDelta <= 0)
        {
            return 0;
        }

        float raw = Def.PowerDelta * PartScaling.GetTierPowerMul(Tier) * (1f + hullGeneratorBonus);
        if (Affix == PartAffix.Overclocked) raw *= PartScaling.OverclockedOutputMul;
        int val = Mathf.RoundToInt(raw);
        if (Affix == PartAffix.Efficient) val += 1;
        return val;
    }

    /// <summary>
    /// 耗电模块的耗电量（正整数）。
    /// </summary>
    public int EffectivePowerDraw
    {
        get
        {
            if (Def.PowerDelta >= 0)
            {
                return 0;
            }

            int draw = -Def.PowerDelta;
            if (Affix == PartAffix.Overclocked) draw += 1;
            if (Affix == PartAffix.Efficient) draw = Mathf.Max(0, draw - 1);
            return draw;
        }
    }

    public float EffectiveDamage
    {
        get
        {
            float dmg = Def.BaseDamage * PartScaling.GetTierStatMul(Tier);
            if (Affix == PartAffix.Overclocked) dmg *= PartScaling.OverclockedOutputMul;
            return dmg;
        }
    }

    public float EffectiveFireInterval
    {
        get
        {
            float rateMul = PartScaling.GetTierFireRateMul(Tier);
            if (Affix == PartAffix.Overclocked) rateMul *= PartScaling.OverclockedRateMul;
            return Mathf.Max(0.07f, Def.FireInterval / rateMul);
        }
    }

    public float EffectiveRange => Def.WeaponRange * (1f + (Tier - 1) * 0.10f);

    public float EffectiveBonusHp
    {
        get
        {
            float hp = Def.BonusHp * PartScaling.GetTierStatMul(Tier);
            if (Affix == PartAffix.Reinforced) hp = (hp + 25f) * 1.25f;
            return hp;
        }
    }

    public float EffectiveBonusShield
    {
        get
        {
            float sh = Def.BonusShield * PartScaling.GetTierStatMul(Tier);
            if (Affix == PartAffix.Reinforced) sh = (sh + 12f) * 1.25f;
            return sh;
        }
    }

    public int EffectiveScrapGenAmount => Def.ScrapGenAmount > 0
        ? Mathf.RoundToInt(Def.ScrapGenAmount * PartScaling.GetTierStatMul(Tier))
        : 0;

    public float EffectiveMagnetBonus => Def.MagnetBonus * (1f + (Tier - 1) * 0.45f);
    public float EffectiveAuraFireRateBonus => Def.AuraFireRateBonus * (1f + (Tier - 1) * 0.4f);
    public float EffectiveAuraHealPerSec => Def.AuraHealPerSec * PartScaling.GetTierStatMul(Tier);
    public float EffectiveAuraShieldRegenBonus => Def.AuraShieldRegenBonus * PartScaling.GetTierStatMul(Tier);
    public int EffectiveAuraElementLevel => Def.AuraElementLevel > 0
        ? Def.AuraElementLevel + (Tier >= 3 ? 1 : 0)
        : 0;

    public int SellPrice => PartScaling.GetSellPrice(Def.BaseBuyCost, Tier, Affix);

    public string FullDisplayName
    {
        get
        {
            string prefix = PartScaling.GetAffixTag(Affix);
            return prefix.Length > 0 ? $"{prefix}·{Def.DisplayName}" : Def.DisplayName;
        }
    }
}

/// <summary>
/// 车厢平台的运行时实例。
/// </summary>
public sealed class CarriageHullInstance
{
    public int InstanceId { get; }
    public CarriageHullDef Def { get; }
    public int Tier { get; set; }
    public PartAffix Affix { get; set; }

    public CarriageHullInstance(int instanceId, CarriageHullDef def, int tier = 1, PartAffix affix = PartAffix.None)
    {
        InstanceId = instanceId;
        Def = def;
        Tier = Mathf.Clamp(tier, 1, 3);
        Affix = affix;
    }

    public int EffectiveWeight => Mathf.Max(1, Def.Weight - (Affix == PartAffix.Lightweight ? 1 : 0));
    public float EffectiveRamDamage => Def.RamDamage * PartScaling.GetTierStatMul(Tier);
    public float EffectiveWeaponDamageBonus => Def.WeaponDamageBonus * (1f + (Tier - 1) * 0.4f)
        + (Affix == PartAffix.Overclocked ? PartScaling.OverclockedHullWeaponBonus : 0f);
    private float UtilityMul => 1f + (Tier - 1) * 0.35f;
    public float EffectiveGeneratorOutputBonus => Def.GeneratorOutputBonus * UtilityMul;
    public float EffectiveSupportBonus => Def.SupportBonusMul * UtilityMul;
    public float EffectiveNeighborFireRateAura => Def.NeighborFireRateAura * UtilityMul;
    public float EffectiveNeighborHealAura => Def.NeighborHealAura * PartScaling.GetTierStatMul(Tier);

    public float EffectiveMaxHp
    {
        get
        {
            float hp = Def.MaxHp * PartScaling.GetTierStatMul(Tier);
            if (Affix == PartAffix.Reinforced) hp *= 1.25f;
            return hp;
        }
    }

    public float EffectiveMaxShield
    {
        get
        {
            float shield = Def.MaxShield * PartScaling.GetTierStatMul(Tier);
            if (Affix == PartAffix.Reinforced) shield *= 1.25f;
            return shield;
        }
    }

    public int SellPrice => PartScaling.GetSellPrice(Def.BaseBuyCost, Tier, Affix);

    public string FullDisplayName
    {
        get
        {
            string prefix = PartScaling.GetAffixTag(Affix);
            return prefix.Length > 0 ? $"{prefix}·{Def.DisplayName}" : Def.DisplayName;
        }
    }
}

/// <summary>
/// 备件库条目类型。
/// </summary>
public enum SpareItemKind
{
    TractorPart = 0,
    MountModule = 1
}

/// <summary>
/// 备件库中存放的未装配零件或模块。
/// </summary>
public sealed class SpareItem
{
    public SpareItemKind Kind { get; }
    public TractorPartInstance? TractorPart { get; }
    public MountModuleInstance? MountModule { get; }

    public SpareItem(TractorPartInstance part)
    {
        Kind = SpareItemKind.TractorPart;
        TractorPart = part;
    }

    public SpareItem(MountModuleInstance module)
    {
        Kind = SpareItemKind.MountModule;
        MountModule = module;
    }

    public int Tier => Kind == SpareItemKind.TractorPart ? TractorPart!.Tier : MountModule!.Tier;
    public PartAffix Affix => Kind == SpareItemKind.TractorPart ? TractorPart!.Affix : MountModule!.Affix;
    public string DefId => Kind == SpareItemKind.TractorPart ? TractorPart!.Def.Id : MountModule!.Def.Id;
    public string DisplayName => Kind == SpareItemKind.TractorPart ? TractorPart!.FullDisplayName : MountModule!.FullDisplayName;
    public int SellPrice => Kind == SpareItemKind.TractorPart ? TractorPart!.SellPrice : MountModule!.SellPrice;
    public Color AccentColor => Kind == SpareItemKind.TractorPart ? TractorPart!.Def.AccentColor : MountModule!.Def.AccentColor;
}

/// <summary>
/// 可执行二合一升阶的候选分组（支持主车零件、车厢平台与装载模块）。
/// </summary>
public enum FusionTargetKind
{
    TractorPart = 0,
    CarriageHull = 1,
    MountModule = 2
}

public readonly record struct FusionCandidate(
    FusionTargetKind Kind,
    string DefId,
    string DisplayName,
    int FromTier)
{
    public int ToTier => FromTier + 1;
}
