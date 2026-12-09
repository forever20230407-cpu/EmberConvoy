using System;
using System.Collections.Generic;
using Godot;

namespace ConvoyArena.Data;

/// <summary>
/// 车厢功能分类。
/// </summary>
public enum CarriageType
{
    Gun = 0,
    Saw = 1,
    Gen = 2,
    Sup = 3
}

/// <summary>
/// 车载武器攻击模式。
/// </summary>
public enum WeaponPattern
{
    MainFlak = 0,
    TwinMachineGun,
    GatlingFan,
    LaserMissile,
    SawFlak,
    SawShock,
    SawMortar,
    ArcZap,
    EmpPulse,
    PlasmaOverload,
    MedicBeam,
    BurnBeam,
    PrismChain
}

/// <summary>
/// 主车头或各阶车厢的静态属性规格。
/// </summary>
public sealed record UnitSpec
{
    public required CarriageType CarriageType { get; init; }
    public required int Tier { get; init; }
    public required string AssetKey { get; init; }
    public required string DisplayName { get; init; }
    public required string RoleTag { get; init; }
    public required string Summary { get; init; }
    public required Color AccentColor { get; init; }

    public required int BuyCost { get; init; }
    public required int SellPrice { get; init; }

    public required float MaxHp { get; init; }
    public required float MaxShield { get; init; }
    public required float ShieldRegenPerSec { get; init; }
    public required float CollisionRadius { get; init; }
    public required float RearHitchOffset { get; init; }
    public required float FrontHitchOffset { get; init; }
    public required float RamDamage { get; init; }
    public required float RamKnockback { get; init; }

    public required WeaponPattern Weapon { get; init; }
    public required string WeaponName { get; init; }
    public required float WeaponRange { get; init; }
    public required float FireInterval { get; init; }
    public required float BaseDamage { get; init; }

    public bool IsMainTractor { get; init; }
    public float VisualScale { get; init; } = 1.0f;
    public bool IsWhipSpecialist { get; init; }

    public float MagnetBonus { get; init; }
    public int ScrapGenAmount { get; init; }
    public float ScrapGenInterval { get; init; }

    public float AuraFireRateBonus { get; init; }
    public float AuraHealPerSec { get; init; }
    public float AuraShieldRegenBonus { get; init; }
    public int AuraElementLevel { get; init; }
}

/// <summary>
/// 车队单位图鉴，提供主车头与全部车厢各阶数据查询。
/// </summary>
public static class CarriageCatalog
{
    public static readonly CarriageType[] AllCarriageTypes =
    {
        CarriageType.Gun,
        CarriageType.Saw,
        CarriageType.Gen,
        CarriageType.Sup
    };

    public static UnitSpec MainTractor { get; } = new()
    {
        CarriageType = CarriageType.Saw,
        Tier = 1,
        AssetKey = "ram_t1",
        DisplayName = "破城战犀·主车头",
        RoleTag = "主车头",
        Summary = "重装甲牵引车头，前铲高伤撞飞尸群并配备双管霰弹塔",
        AccentColor = Color.FromHtml("#FA7A38"),
        BuyCost = 0,
        SellPrice = 0,
        MaxHp = 320f,
        MaxShield = 90f,
        ShieldRegenPerSec = 9f,
        CollisionRadius = 16.5f,
        RearHitchOffset = 15.8f,
        FrontHitchOffset = 0f,
        RamDamage = 64f,
        RamKnockback = 290f,
        Weapon = WeaponPattern.MainFlak,
        WeaponName = "破城双管霰弹",
        WeaponRange = 165f,
        FireInterval = 0.72f,
        BaseDamage = 20f,
        IsMainTractor = true,
        VisualScale = 1.12f
    };

    private static readonly Dictionary<(CarriageType Type, int Tier), UnitSpec> Carriages = BuildCarriages();

    /// <summary>
    /// 按类型和阶级获取车厢规格，阶级自动限制在 1~3 之间。
    /// </summary>
    public static UnitSpec GetCarriage(CarriageType type, int tier)
    {
        int clampedTier = Mathf.Clamp(tier, 1, 3);
        return Carriages[(type, clampedTier)];
    }

    /// <summary>
    /// 返回对应阶级的星级文本表示。
    /// </summary>
    public static string GetTierStars(int tier)
    {
        int clampedTier = Mathf.Clamp(tier, 1, 3);
        return clampedTier switch
        {
            1 => "★",
            2 => "★★",
            _ => "★★★"
        };
    }

    private static UnitSpec CreateCarriage(
        CarriageType type,
        int tier,
        string displayName,
        string summary,
        string accentHex,
        float maxHp,
        float maxShield,
        float shieldRegenPerSec,
        float collisionRadius,
        float ramDamage,
        float ramKnockback,
        WeaponPattern weapon,
        string weaponName,
        float weaponRange,
        float fireInterval,
        float baseDamage,
        float magnetBonus = 0f,
        int scrapGenAmount = 0,
        float scrapGenInterval = 0f,
        float auraFireRateBonus = 0f,
        float auraHealPerSec = 0f,
        float auraShieldRegenBonus = 0f,
        int auraElementLevel = 0)
    {
        int buyCost = type switch
        {
            CarriageType.Gen => 18,
            CarriageType.Sup => 22,
            _ => 20
        };

        int equivalentTier1Copies = tier switch
        {
            1 => 1,
            2 => 3,
            _ => 9
        };

        string roleTag = type switch
        {
            CarriageType.Gun => "火力",
            CarriageType.Saw => "旋锯",
            CarriageType.Gen => "工程",
            _ => "辅助"
        };

        string assetKey = $"car_{type.ToString().ToLowerInvariant()}_t{tier}";
        int sellPrice = Mathf.Max(1, Mathf.RoundToInt(buyCost * equivalentTier1Copies * GameConfig.SellRefundRatio));

        return new UnitSpec
        {
            CarriageType = type,
            Tier = tier,
            AssetKey = assetKey,
            DisplayName = displayName,
            RoleTag = roleTag,
            Summary = summary,
            AccentColor = Color.FromHtml(accentHex),
            BuyCost = buyCost,
            SellPrice = sellPrice,
            MaxHp = maxHp,
            MaxShield = maxShield,
            ShieldRegenPerSec = shieldRegenPerSec,
            CollisionRadius = collisionRadius,
            RearHitchOffset = MathF.Round(collisionRadius * 0.92f, 1),
            FrontHitchOffset = MathF.Round(collisionRadius * 0.96f, 1),
            RamDamage = ramDamage,
            RamKnockback = ramKnockback,
            Weapon = weapon,
            WeaponName = weaponName,
            WeaponRange = weaponRange,
            FireInterval = fireInterval,
            BaseDamage = baseDamage,
            IsWhipSpecialist = type == CarriageType.Saw,
            MagnetBonus = magnetBonus,
            ScrapGenAmount = scrapGenAmount,
            ScrapGenInterval = scrapGenInterval,
            AuraFireRateBonus = auraFireRateBonus,
            AuraHealPerSec = auraHealPerSec,
            AuraShieldRegenBonus = auraShieldRegenBonus,
            AuraElementLevel = auraElementLevel
        };
    }

    private static Dictionary<(CarriageType Type, int Tier), UnitSpec> BuildCarriages()
    {
        UnitSpec[] entries =
        {
            // 火力型车厢 (Gun)
            CreateCarriage(
                type: CarriageType.Gun,
                tier: 1,
                displayName: "火神炮塔车厢",
                summary: "360° 自动索敌双联机枪，稳定倾泻远程弹幕",
                accentHex: "#75D66B",
                maxHp: 135f,
                maxShield: 20f,
                shieldRegenPerSec: 2f,
                collisionRadius: 13f,
                ramDamage: 20f,
                ramKnockback: 140f,
                weapon: WeaponPattern.TwinMachineGun,
                weaponName: "双联速射机枪",
                weaponRange: 250f,
                fireInterval: 0.28f,
                baseDamage: 14f),

            CreateCarriage(
                type: CarriageType.Gun,
                tier: 2,
                displayName: "加特林重装车厢",
                summary: "六管加特林高速扇形扫射，中距离压制尸潮",
                accentHex: "#85E070",
                maxHp: 300f,
                maxShield: 60f,
                shieldRegenPerSec: 6f,
                collisionRadius: 17f,
                ramDamage: 44f,
                ramKnockback: 200f,
                weapon: WeaponPattern.GatlingFan,
                weaponName: "六管加特林扇扫",
                weaponRange: 305f,
                fireInterval: 0.16f,
                baseDamage: 22f),

            CreateCarriage(
                type: CarriageType.Gun,
                tier: 3,
                displayName: "激光导弹驳车",
                summary: "穿透激光束 + 双联追踪导弹齐发，终极清屏火力",
                accentHex: "#6BEBFA",
                maxHp: 660f,
                maxShield: 150f,
                shieldRegenPerSec: 14f,
                collisionRadius: 23f,
                ramDamage: 95f,
                ramKnockback: 280f,
                weapon: WeaponPattern.LaserMissile,
                weaponName: "激光导弹发射巢",
                weaponRange: 375f,
                fireInterval: 0.48f,
                baseDamage: 76f),

            // 旋锯型车厢 (Saw)
            CreateCarriage(
                type: CarriageType.Saw,
                tier: 1,
                displayName: "旋锯甩尾车厢",
                summary: "重甲侧刃车厢，放车尾漂移甩尾可大范围绞杀僵尸",
                accentHex: "#FA7A38",
                maxHp: 210f,
                maxShield: 60f,
                shieldRegenPerSec: 6f,
                collisionRadius: 15f,
                ramDamage: 58f,
                ramKnockback: 270f,
                weapon: WeaponPattern.SawFlak,
                weaponName: "旋锯破甲霰弹",
                weaponRange: 150f,
                fireInterval: 0.80f,
                baseDamage: 19f),

            CreateCarriage(
                type: CarriageType.Saw,
                tier: 2,
                displayName: "履带双锯绞肉厢",
                summary: "强化甩尾锯刃范围与爆裂霰弹，撕裂前排与巨尸",
                accentHex: "#FF8C3A",
                maxHp: 460f,
                maxShield: 155f,
                shieldRegenPerSec: 15f,
                collisionRadius: 20f,
                ramDamage: 132f,
                ramKnockback: 370f,
                weapon: WeaponPattern.SawShock,
                weaponName: "震荡爆裂霰弹塔",
                weaponRange: 185f,
                fireInterval: 0.62f,
                baseDamage: 38f),

            CreateCarriage(
                type: CarriageType.Saw,
                tier: 3,
                displayName: "碎骨熔炉巨锯厢",
                summary: "巨型熔炉旋锯 + 高爆攻城迫击炮，甩尾瞬间清场",
                accentHex: "#FF5E2B",
                maxHp: 1020f,
                maxShield: 360f,
                shieldRegenPerSec: 32f,
                collisionRadius: 25f,
                ramDamage: 290f,
                ramKnockback: 480f,
                weapon: WeaponPattern.SawMortar,
                weaponName: "碎骨攻城迫击炮",
                weaponRange: 245f,
                fireInterval: 0.96f,
                baseDamage: 104f),

            // 工程型车厢 (Gen)
            CreateCarriage(
                type: CarriageType.Gen,
                tier: 1,
                displayName: "磁力工程车厢",
                summary: "扩大废铁磁吸、定时产出废铁，电弧减速周围僵尸",
                accentHex: "#FAD142",
                maxHp: 155f,
                maxShield: 30f,
                shieldRegenPerSec: 3f,
                collisionRadius: 14f,
                ramDamage: 24f,
                ramKnockback: 150f,
                weapon: WeaponPattern.ArcZap,
                weaponName: "磁能减速电弧",
                weaponRange: 185f,
                fireInterval: 0.85f,
                baseDamage: 16f,
                magnetBonus: 95f,
                scrapGenAmount: 4,
                scrapGenInterval: 5.5f),

            CreateCarriage(
                type: CarriageType.Gen,
                tier: 2,
                displayName: "聚变回收车厢",
                summary: "广域磁吸与高额产废铁，释放环状 EMP 震荡控场",
                accentHex: "#FFE05C",
                maxHp: 340f,
                maxShield: 85f,
                shieldRegenPerSec: 8f,
                collisionRadius: 18f,
                ramDamage: 52f,
                ramKnockback: 210f,
                weapon: WeaponPattern.EmpPulse,
                weaponName: "EMP 脉冲线圈",
                weaponRange: 225f,
                fireInterval: 1.15f,
                baseDamage: 36f,
                magnetBonus: 175f,
                scrapGenAmount: 10,
                scrapGenInterval: 4.8f),

            CreateCarriage(
                type: CarriageType.Gen,
                tier: 3,
                displayName: "核熔炉工程巨驳",
                summary: "全场级磁吸与爆量废铁，等离子过载大范围灼烧击退",
                accentHex: "#52F0E6",
                maxHp: 740f,
                maxShield: 200f,
                shieldRegenPerSec: 18f,
                collisionRadius: 24f,
                ramDamage: 115f,
                ramKnockback: 290f,
                weapon: WeaponPattern.PlasmaOverload,
                weaponName: "等离子熔炉过载",
                weaponRange: 280f,
                fireInterval: 1.05f,
                baseDamage: 84f,
                magnetBonus: 300f,
                scrapGenAmount: 22,
                scrapGenInterval: 4.0f),

            // 辅助型车厢 (Sup)
            CreateCarriage(
                type: CarriageType.Sup,
                tier: 1,
                displayName: "战地支援车厢",
                summary: "强化前后相邻车厢：射速 +25%、持续维修与回盾",
                accentHex: "#5CF5C7",
                maxHp: 145f,
                maxShield: 45f,
                shieldRegenPerSec: 6f,
                collisionRadius: 13f,
                ramDamage: 18f,
                ramKnockback: 130f,
                weapon: WeaponPattern.MedicBeam,
                weaponName: "脉冲维修射线",
                weaponRange: 195f,
                fireInterval: 0.78f,
                baseDamage: 14f,
                auraFireRateBonus: 0.25f,
                auraHealPerSec: 7f,
                auraShieldRegenBonus: 4f,
                auraElementLevel: 0),

            CreateCarriage(
                type: CarriageType.Sup,
                tier: 2,
                displayName: "光棱中继车厢",
                summary: "前后邻厢射速 +45%、强力维修，并赋予攻击灼烧附魔",
                accentHex: "#70FFCF",
                maxHp: 320f,
                maxShield: 115f,
                shieldRegenPerSec: 14f,
                collisionRadius: 17f,
                ramDamage: 40f,
                ramKnockback: 190f,
                weapon: WeaponPattern.BurnBeam,
                weaponName: "超频灼烧光束",
                weaponRange: 245f,
                fireInterval: 0.58f,
                baseDamage: 32f,
                auraFireRateBonus: 0.45f,
                auraHealPerSec: 16f,
                auraShieldRegenBonus: 10f,
                auraElementLevel: 1),

            CreateCarriage(
                type: CarriageType.Sup,
                tier: 3,
                displayName: "圣盾光棱堡垒",
                summary: "前后邻厢射速 +75%、极速回血回盾 + 连锁闪电附魔",
                accentHex: "#9EFFDB",
                maxHp: 700f,
                maxShield: 260f,
                shieldRegenPerSec: 28f,
                collisionRadius: 23f,
                ramDamage: 82f,
                ramKnockback: 250f,
                weapon: WeaponPattern.PrismChain,
                weaponName: "末日光棱折射塔",
                weaponRange: 310f,
                fireInterval: 0.50f,
                baseDamage: 70f,
                auraFireRateBonus: 0.75f,
                auraHealPerSec: 34f,
                auraShieldRegenBonus: 24f,
                auraElementLevel: 2)
        };

        var catalog = new Dictionary<(CarriageType Type, int Tier), UnitSpec>(entries.Length);
        foreach (UnitSpec spec in entries)
        {
            catalog[(spec.CarriageType, spec.Tier)] = spec;
        }
        return catalog;
    }
}
