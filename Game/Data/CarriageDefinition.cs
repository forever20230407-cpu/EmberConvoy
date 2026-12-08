using System;
using System.Collections.Generic;
using Godot;

namespace ConvoyArena.Data;

public enum CarriageType
{
    Gun = 0, // 火力炮塔车厢 (car_gun)
    Saw = 1, // 旋锯甩尾车厢 (car_saw)
    Gen = 2, // 工程采集车厢 (car_gen)
    Sup = 3  // 辅助光环车厢 (car_sup)
}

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

public sealed class UnitSpec
{
    public bool IsMainTractor { get; init; }
    public CarriageType CarriageType { get; init; }
    public int Tier { get; init; } = 1; // 1..3
    public string AssetKey { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string RoleTag { get; init; } = "";
    public string Summary { get; init; } = "";
    public Color AccentColor { get; init; } = Colors.White;

    // Shop Economy
    public int BuyCost { get; init; }
    public int SellPrice { get; init; }

    // Hull & Kinematics
    public float MaxHp { get; init; }
    public float MaxShield { get; init; }
    public float ShieldRegenPerSec { get; init; }
    public float CollisionRadius { get; init; }
    public float RearHitchOffset { get; init; }
    public float FrontHitchOffset { get; init; }
    public float VisualScale { get; init; } = 1.0f;

    // Ram & Weapon
    public bool IsWhipSpecialist { get; init; }
    public float RamDamage { get; init; }
    public float RamKnockback { get; init; }
    public WeaponPattern Weapon { get; init; }
    public string WeaponName { get; init; } = "";
    public float WeaponRange { get; init; }
    public float FireInterval { get; init; }
    public float BaseDamage { get; init; }

    // Role Passives (Engineer & Support)
    public float MagnetBonus { get; init; }
    public int ScrapGenAmount { get; init; }
    public float ScrapGenInterval { get; init; }
    public float AuraFireRateBonus { get; init; }
    public float AuraHealPerSec { get; init; }
    public float AuraShieldRegenBonus { get; init; }
    public int AuraElementLevel { get; init; } // 0 = none, 1 = burn, 2 = chain lightning
}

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
        IsMainTractor = true,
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
        VisualScale = 1.12f,
        IsWhipSpecialist = false,
        RamDamage = 64f,
        RamKnockback = 290f,
        Weapon = WeaponPattern.MainFlak,
        WeaponName = "破城双管霰弹",
        WeaponRange = 165f,
        FireInterval = 0.72f,
        BaseDamage = 20f
    };

    private static readonly Dictionary<(CarriageType, int), UnitSpec> Carriages = BuildCarriages();

    public static UnitSpec GetCarriage(CarriageType type, int tier)
    {
        int clamped = Mathf.Clamp(tier, 1, 3);
        return Carriages[(type, clamped)];
    }

    public static string GetTierStars(int tier) => Mathf.Clamp(tier, 1, 3) switch
    {
        1 => "★",
        2 => "★★",
        _ => "★★★"
    };

    public static Color GetTierColor(int tier) => Mathf.Clamp(tier, 1, 3) switch
    {
        1 => new Color(0.86f, 0.90f, 0.94f),
        2 => new Color(0.50f, 0.88f, 1.00f),
        _ => new Color(1.00f, 0.82f, 0.28f)
    };

    private static int CalcSellPrice(int t1Cost, int tier)
    {
        int copies = tier switch
        {
            1 => 1,
            2 => 3,
            _ => 9
        };
        return Mathf.Max(1, Mathf.RoundToInt(t1Cost * copies * GameConfig.SellRefundRatio));
    }

    private static Dictionary<(CarriageType, int), UnitSpec> BuildCarriages()
    {
        const int gunCost = 20;
        const int sawCost = 20;
        const int genCost = 18;
        const int supCost = 22;

        return new Dictionary<(CarriageType, int), UnitSpec>
        {
            // =================================================================
            // 1. 火力炮塔车厢 (Gun: car_gun_t1..t3)
            // =================================================================
            [(CarriageType.Gun, 1)] = new()
            {
                CarriageType = CarriageType.Gun,
                Tier = 1,
                AssetKey = "car_gun_t1",
                DisplayName = "火神炮塔车厢",
                RoleTag = "火力",
                Summary = "360° 自动索敌双联机枪，稳定倾泻远程弹幕",
                AccentColor = Color.FromHtml("#75D66B"),
                BuyCost = gunCost,
                SellPrice = CalcSellPrice(gunCost, 1),
                MaxHp = 135f,
                MaxShield = 20f,
                ShieldRegenPerSec = 2f,
                CollisionRadius = 13f,
                RearHitchOffset = 12.0f,
                FrontHitchOffset = 12.5f,
                VisualScale = 1.0f,
                RamDamage = 20f,
                RamKnockback = 140f,
                Weapon = WeaponPattern.TwinMachineGun,
                WeaponName = "双联速射机枪",
                WeaponRange = 250f,
                FireInterval = 0.28f,
                BaseDamage = 14f
            },
            [(CarriageType.Gun, 2)] = new()
            {
                CarriageType = CarriageType.Gun,
                Tier = 2,
                AssetKey = "car_gun_t2",
                DisplayName = "加特林重装车厢",
                RoleTag = "火力",
                Summary = "六管加特林高速扇形扫射，中距离压制尸潮",
                AccentColor = Color.FromHtml("#85E070"),
                BuyCost = gunCost,
                SellPrice = CalcSellPrice(gunCost, 2),
                MaxHp = 300f,
                MaxShield = 60f,
                ShieldRegenPerSec = 6f,
                CollisionRadius = 17f,
                RearHitchOffset = 15.6f,
                FrontHitchOffset = 16.3f,
                VisualScale = 1.0f,
                RamDamage = 44f,
                RamKnockback = 200f,
                Weapon = WeaponPattern.GatlingFan,
                WeaponName = "六管加特林扇扫",
                WeaponRange = 305f,
                FireInterval = 0.16f,
                BaseDamage = 22f
            },
            [(CarriageType.Gun, 3)] = new()
            {
                CarriageType = CarriageType.Gun,
                Tier = 3,
                AssetKey = "car_gun_t3",
                DisplayName = "激光导弹驳车",
                RoleTag = "火力",
                Summary = "穿透激光束 + 双联追踪导弹齐发，终极清屏火力",
                AccentColor = Color.FromHtml("#6BEBFA"),
                BuyCost = gunCost,
                SellPrice = CalcSellPrice(gunCost, 3),
                MaxHp = 660f,
                MaxShield = 150f,
                ShieldRegenPerSec = 14f,
                CollisionRadius = 23f,
                RearHitchOffset = 21.2f,
                FrontHitchOffset = 22.1f,
                VisualScale = 1.0f,
                RamDamage = 95f,
                RamKnockback = 280f,
                Weapon = WeaponPattern.LaserMissile,
                WeaponName = "激光导弹发射巢",
                WeaponRange = 375f,
                FireInterval = 0.48f,
                BaseDamage = 76f
            },

            // =================================================================
            // 2. 旋锯甩尾车厢 (Saw: car_saw_t1..t3)
            // =================================================================
            [(CarriageType.Saw, 1)] = new()
            {
                CarriageType = CarriageType.Saw,
                Tier = 1,
                AssetKey = "car_saw_t1",
                DisplayName = "旋锯甩尾车厢",
                RoleTag = "旋锯",
                Summary = "重甲侧刃车厢，放车尾漂移甩尾可大范围绞杀僵尸",
                AccentColor = Color.FromHtml("#FA7A38"),
                BuyCost = sawCost,
                SellPrice = CalcSellPrice(sawCost, 1),
                MaxHp = 210f,
                MaxShield = 60f,
                ShieldRegenPerSec = 6f,
                CollisionRadius = 15f,
                RearHitchOffset = 13.8f,
                FrontHitchOffset = 14.4f,
                VisualScale = 1.0f,
                IsWhipSpecialist = true,
                RamDamage = 58f,
                RamKnockback = 270f,
                Weapon = WeaponPattern.SawFlak,
                WeaponName = "旋锯破甲霰弹",
                WeaponRange = 150f,
                FireInterval = 0.80f,
                BaseDamage = 19f
            },
            [(CarriageType.Saw, 2)] = new()
            {
                CarriageType = CarriageType.Saw,
                Tier = 2,
                AssetKey = "car_saw_t2",
                DisplayName = "履带双锯绞肉厢",
                RoleTag = "旋锯",
                Summary = "强化甩尾锯刃范围与爆裂霰弹，撕裂前排与巨尸",
                AccentColor = Color.FromHtml("#FF8C3A"),
                BuyCost = sawCost,
                SellPrice = CalcSellPrice(sawCost, 2),
                MaxHp = 460f,
                MaxShield = 155f,
                ShieldRegenPerSec = 15f,
                CollisionRadius = 20f,
                RearHitchOffset = 18.4f,
                FrontHitchOffset = 19.2f,
                VisualScale = 1.0f,
                IsWhipSpecialist = true,
                RamDamage = 132f,
                RamKnockback = 370f,
                Weapon = WeaponPattern.SawShock,
                WeaponName = "震荡爆裂霰弹塔",
                WeaponRange = 185f,
                FireInterval = 0.62f,
                BaseDamage = 38f
            },
            [(CarriageType.Saw, 3)] = new()
            {
                CarriageType = CarriageType.Saw,
                Tier = 3,
                AssetKey = "car_saw_t3",
                DisplayName = "碎骨熔炉巨锯厢",
                RoleTag = "旋锯",
                Summary = "巨型熔炉旋锯 + 高爆攻城迫击炮，甩尾瞬间清场",
                AccentColor = Color.FromHtml("#FF5E2B"),
                BuyCost = sawCost,
                SellPrice = CalcSellPrice(sawCost, 3),
                MaxHp = 1020f,
                MaxShield = 360f,
                ShieldRegenPerSec = 32f,
                CollisionRadius = 25f,
                RearHitchOffset = 23.0f,
                FrontHitchOffset = 24.0f,
                VisualScale = 1.0f,
                IsWhipSpecialist = true,
                RamDamage = 290f,
                RamKnockback = 480f,
                Weapon = WeaponPattern.SawMortar,
                WeaponName = "碎骨攻城迫击炮",
                WeaponRange = 245f,
                FireInterval = 0.96f,
                BaseDamage = 104f
            },

            // =================================================================
            // 3. 工程采集车厢 (Gen: car_gen_t1..t3)
            // =================================================================
            [(CarriageType.Gen, 1)] = new()
            {
                CarriageType = CarriageType.Gen,
                Tier = 1,
                AssetKey = "car_gen_t1",
                DisplayName = "磁力工程车厢",
                RoleTag = "工程",
                Summary = "扩大废铁磁吸、定时产出废铁，电弧减速周围僵尸",
                AccentColor = Color.FromHtml("#FAD142"),
                BuyCost = genCost,
                SellPrice = CalcSellPrice(genCost, 1),
                MaxHp = 155f,
                MaxShield = 30f,
                ShieldRegenPerSec = 3f,
                CollisionRadius = 14f,
                RearHitchOffset = 12.9f,
                FrontHitchOffset = 13.4f,
                VisualScale = 1.0f,
                RamDamage = 24f,
                RamKnockback = 150f,
                Weapon = WeaponPattern.ArcZap,
                WeaponName = "磁能减速电弧",
                WeaponRange = 185f,
                FireInterval = 0.85f,
                BaseDamage = 16f,
                MagnetBonus = 95f,
                ScrapGenAmount = 4,
                ScrapGenInterval = 5.5f
            },
            [(CarriageType.Gen, 2)] = new()
            {
                CarriageType = CarriageType.Gen,
                Tier = 2,
                AssetKey = "car_gen_t2",
                DisplayName = "聚变回收车厢",
                RoleTag = "工程",
                Summary = "广域磁吸与高额产废铁，释放环状 EMP 震荡控场",
                AccentColor = Color.FromHtml("#FFE05C"),
                BuyCost = genCost,
                SellPrice = CalcSellPrice(genCost, 2),
                MaxHp = 340f,
                MaxShield = 85f,
                ShieldRegenPerSec = 8f,
                CollisionRadius = 18f,
                RearHitchOffset = 16.6f,
                FrontHitchOffset = 17.3f,
                VisualScale = 1.0f,
                RamDamage = 52f,
                RamKnockback = 210f,
                Weapon = WeaponPattern.EmpPulse,
                WeaponName = "EMP 脉冲线圈",
                WeaponRange = 225f,
                FireInterval = 1.15f,
                BaseDamage = 36f,
                MagnetBonus = 175f,
                ScrapGenAmount = 10,
                ScrapGenInterval = 4.8f
            },
            [(CarriageType.Gen, 3)] = new()
            {
                CarriageType = CarriageType.Gen,
                Tier = 3,
                AssetKey = "car_gen_t3",
                DisplayName = "核熔炉工程巨驳",
                RoleTag = "工程",
                Summary = "全场级磁吸与爆量废铁，等离子过载大范围灼烧击退",
                AccentColor = Color.FromHtml("#52F0E6"),
                BuyCost = genCost,
                SellPrice = CalcSellPrice(genCost, 3),
                MaxHp = 740f,
                MaxShield = 200f,
                ShieldRegenPerSec = 18f,
                CollisionRadius = 24f,
                RearHitchOffset = 22.1f,
                FrontHitchOffset = 23.0f,
                VisualScale = 1.0f,
                RamDamage = 115f,
                RamKnockback = 290f,
                Weapon = WeaponPattern.PlasmaOverload,
                WeaponName = "等离子熔炉过载",
                WeaponRange = 280f,
                FireInterval = 1.05f,
                BaseDamage = 84f,
                MagnetBonus = 300f,
                ScrapGenAmount = 22,
                ScrapGenInterval = 4.0f
            },

            // =================================================================
            // 4. 辅助光环车厢 (Sup: car_sup_t1..t3)
            // =================================================================
            [(CarriageType.Sup, 1)] = new()
            {
                CarriageType = CarriageType.Sup,
                Tier = 1,
                AssetKey = "car_sup_t1",
                DisplayName = "战地支援车厢",
                RoleTag = "辅助",
                Summary = "强化前后相邻车厢：射速 +25%、持续维修与回盾",
                AccentColor = Color.FromHtml("#5CF5C7"),
                BuyCost = supCost,
                SellPrice = CalcSellPrice(supCost, 1),
                MaxHp = 145f,
                MaxShield = 45f,
                ShieldRegenPerSec = 6f,
                CollisionRadius = 13f,
                RearHitchOffset = 12.0f,
                FrontHitchOffset = 12.5f,
                VisualScale = 1.0f,
                RamDamage = 18f,
                RamKnockback = 130f,
                Weapon = WeaponPattern.MedicBeam,
                WeaponName = "脉冲维修射线",
                WeaponRange = 195f,
                FireInterval = 0.78f,
                BaseDamage = 14f,
                AuraFireRateBonus = 0.25f,
                AuraHealPerSec = 7f,
                AuraShieldRegenBonus = 4f,
                AuraElementLevel = 0
            },
            [(CarriageType.Sup, 2)] = new()
            {
                CarriageType = CarriageType.Sup,
                Tier = 2,
                AssetKey = "car_sup_t2",
                DisplayName = "光棱中继车厢",
                RoleTag = "辅助",
                Summary = "前后邻厢射速 +45%、强力维修，并赋予攻击灼烧附魔",
                AccentColor = Color.FromHtml("#70FFCF"),
                BuyCost = supCost,
                SellPrice = CalcSellPrice(supCost, 2),
                MaxHp = 320f,
                MaxShield = 115f,
                ShieldRegenPerSec = 14f,
                CollisionRadius = 17f,
                RearHitchOffset = 15.6f,
                FrontHitchOffset = 16.3f,
                VisualScale = 1.0f,
                RamDamage = 40f,
                RamKnockback = 190f,
                Weapon = WeaponPattern.BurnBeam,
                WeaponName = "超频灼烧光束",
                WeaponRange = 245f,
                FireInterval = 0.58f,
                BaseDamage = 32f,
                AuraFireRateBonus = 0.45f,
                AuraHealPerSec = 16f,
                AuraShieldRegenBonus = 10f,
                AuraElementLevel = 1
            },
            [(CarriageType.Sup, 3)] = new()
            {
                CarriageType = CarriageType.Sup,
                Tier = 3,
                AssetKey = "car_sup_t3",
                DisplayName = "圣盾光棱堡垒",
                RoleTag = "辅助",
                Summary = "前后邻厢射速 +75%、极速回血回盾 + 连锁闪电附魔",
                AccentColor = Color.FromHtml("#9EFFDB"),
                BuyCost = supCost,
                SellPrice = CalcSellPrice(supCost, 3),
                MaxHp = 700f,
                MaxShield = 260f,
                ShieldRegenPerSec = 28f,
                CollisionRadius = 23f,
                RearHitchOffset = 21.2f,
                FrontHitchOffset = 22.1f,
                VisualScale = 1.0f,
                RamDamage = 82f,
                RamKnockback = 250f,
                Weapon = WeaponPattern.PrismChain,
                WeaponName = "末日光棱折射塔",
                WeaponRange = 310f,
                FireInterval = 0.50f,
                BaseDamage = 70f,
                AuraFireRateBonus = 0.75f,
                AuraHealPerSec = 34f,
                AuraShieldRegenBonus = 24f,
                AuraElementLevel = 2
            }
        };
    }
}
