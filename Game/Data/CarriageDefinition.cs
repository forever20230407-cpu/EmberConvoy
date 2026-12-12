using System;
using System.Collections.Generic;
using Godot;

namespace ConvoyArena.Data;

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
    PrismChain,
    CinderDrum,
    InductionCoil
}

/// <summary>
/// 零件、车厢平台与车载模块图鉴，负责提供全量静态定义及随机抽取工具。
/// </summary>
public static class PartCatalog
{
    public const string DefaultTractorChassisAssetKey = "ram_t1";
    public const string DefaultTurretId = "turret_flak_mortar";
    public const string DefaultStarterHullId = "hull_flatbed";
    public const string DefaultStarterModuleId = "mod_mg";

    public static IReadOnlyList<TractorPartDef> AllTractorParts { get; }
    public static IReadOnlyList<CarriageHullDef> AllCarriageHulls { get; }
    public static IReadOnlyList<MountModuleDef> AllMountModules { get; }

    private static readonly Dictionary<string, TractorPartDef> TractorPartMap = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, CarriageHullDef> CarriageHullMap = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, MountModuleDef> MountModuleMap = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<ModuleCategory, List<MountModuleDef>> ModulesByCategory = new();

    static PartCatalog()
    {
        TractorPartDef[] tractorParts = BuildTractorParts();
        CarriageHullDef[] carriageHulls = BuildCarriageHulls();
        MountModuleDef[] mountModules = BuildMountModules();

        AllTractorParts = tractorParts;
        AllCarriageHulls = carriageHulls;
        AllMountModules = mountModules;

        foreach (TractorPartDef part in tractorParts)
        {
            TractorPartMap[part.Id] = part;
        }

        foreach (CarriageHullDef hull in carriageHulls)
        {
            CarriageHullMap[hull.Id] = hull;
        }

        ModulesByCategory[ModuleCategory.Weapon] = new List<MountModuleDef>(6);
        ModulesByCategory[ModuleCategory.Generator] = new List<MountModuleDef>(4);
        ModulesByCategory[ModuleCategory.Support] = new List<MountModuleDef>(4);

        foreach (MountModuleDef module in mountModules)
        {
            MountModuleMap[module.Id] = module;
            ModulesByCategory[module.Category].Add(module);
        }
    }

    public static TractorPartDef GetTractorPart(string id) => TractorPartMap[id];
    public static CarriageHullDef GetCarriageHull(string id) => CarriageHullMap[id];
    public static MountModuleDef GetMountModule(string id) => MountModuleMap[id];

    public static IReadOnlyList<MountModuleDef> GetModulesByCategory(ModuleCategory category) => ModulesByCategory[category];

    public static string GetTierStars(int tier) => Mathf.Clamp(tier, 1, 3) switch
    {
        1 => "★",
        2 => "★★",
        _ => "★★★"
    };

    /// <summary>
    /// 按波次随机抽取商店刷新出的零件阶级（随波次推进逐步提高 2~3 阶出现率）。
    /// </summary>
    public static int RollOfferTier(int waveNumber)
    {
        float roll = GD.Randf();
        if (waveNumber >= 6 && roll < 0.14f)
        {
            return 3;
        }
        if (waveNumber >= 3 && roll < Mathf.Min(0.45f, 0.14f + (waveNumber - 2) * 0.07f))
        {
            return 2;
        }
        return 1;
    }

    /// <summary>
    /// 随机抽取零件废土词条（约 42% 概率带有特色词条，强化随机组装体验）。
    /// </summary>
    public static PartAffix RollRandomAffix(int waveNumber)
    {
        float chance = Mathf.Min(0.58f, 0.34f + waveNumber * 0.035f);
        if (GD.Randf() > chance)
        {
            return PartAffix.None;
        }

        int pick = (int)(GD.Randi() % 5u);
        return pick switch
        {
            0 => PartAffix.Overclocked,
            1 => PartAffix.Lightweight,
            2 => PartAffix.Reinforced,
            3 => PartAffix.Efficient,
            _ => PartAffix.Salvaged
        };
    }

    public static TractorPartDef PickRandomTractorPart()
    {
        return AllTractorParts[(int)(GD.Randi() % (uint)AllTractorParts.Count)];
    }

    public static CarriageHullDef PickRandomCarriageHull()
    {
        return AllCarriageHulls[(int)(GD.Randi() % (uint)AllCarriageHulls.Count)];
    }

    public static MountModuleDef PickRandomMountModule(ModuleCategory? preferredCategory = null)
    {
        IReadOnlyList<MountModuleDef> pool = preferredCategory.HasValue
            ? ModulesByCategory[preferredCategory.Value]
            : AllMountModules;
        return pool[(int)(GD.Randi() % (uint)pool.Count)];
    }

    private static TractorPartDef[] BuildTractorParts() => new[]
    {
        // ==================== 顶置主炮 (Turret) ====================
        new TractorPartDef
        {
            Id = DefaultTurretId,
            DisplayName = "双管霰弹迫击炮塔",
            Summary = "自动双管霰弹近防；左键发射高爆迫击炮（大范围击退，耗能 10）",
            AccentColor = Color.FromHtml("#FA7A38"),
            VisualAssetKey = "ram_t1",
            BaseBuyCost = 18,
            Weight = 1,
            PowerDraw = 0,
            AutoWeapon = WeaponPattern.MainFlak,
            AutoWeaponName = "双管霰弹炮",
            AutoRange = 175f,
            AutoFireInterval = 0.68f,
            AutoBaseDamage = 20f,
            ManualMode = ManualFireMode.MortarArtillery,
            ManualSkillName = "重型曲射迫击炮",
            ManualCooldown = 0.42f,
            ManualEnergyCost = 10f,
            ManualDamage = 78f,
            ManualSplashRadius = 74f,
            ManualRange = 420f
        },
        new TractorPartDef
        {
            Id = "turret_gatling",
            DisplayName = "六管转管机炮塔",
            Summary = "自动高速扇形扫射；左键倾泻低耗穿甲机炮弹幕（耗能 4，极速连射）",
            AccentColor = Color.FromHtml("#74E36B"),
            VisualAssetKey = "dps_t2",
            BaseBuyCost = 24,
            Weight = 1,
            PowerDraw = 1,
            AutoWeapon = WeaponPattern.GatlingFan,
            AutoWeaponName = "转管扫射机炮",
            AutoRange = 285f,
            AutoFireInterval = 0.22f,
            AutoBaseDamage = 18f,
            ManualMode = ManualFireMode.GatlingBarrage,
            ManualSkillName = "穿甲弹幕压制",
            ManualCooldown = 0.14f,
            ManualEnergyCost = 3.5f,
            ManualDamage = 32f,
            ManualSplashRadius = 22f,
            ManualRange = 390f
        },
        new TractorPartDef
        {
            Id = "turret_rail_laser",
            DisplayName = "光束导弹联装炮塔",
            Summary = "自动激光+追踪导弹；左键发射贯穿离子主炮与齐射导弹（耗能 12）",
            AccentColor = Color.FromHtml("#2EE6FF"),
            VisualAssetKey = "dps_t3",
            BaseBuyCost = 30,
            Weight = 2,
            PowerDraw = 2,
            AutoWeapon = WeaponPattern.LaserMissile,
            AutoWeaponName = "光束导弹联装",
            AutoRange = 340f,
            AutoFireInterval = 0.56f,
            AutoBaseDamage = 48f,
            ManualMode = ManualFireMode.IonRailBeam,
            ManualSkillName = "贯穿离子炮",
            ManualCooldown = 0.50f,
            ManualEnergyCost = 12f,
            ManualDamage = 110f,
            ManualSplashRadius = 46f,
            ManualRange = 460f
        },
        new TractorPartDef
        {
            Id = "turret_tesla_nova",
            DisplayName = "电弧震荡主炮塔",
            Summary = "自动高压减速电弧；左键定点释放电磁冲击波，大范围麻痹清场（耗能 10）",
            AccentColor = Color.FromHtml("#FFD447"),
            VisualAssetKey = "eng_t2",
            BaseBuyCost = 26,
            Weight = 1,
            PowerDraw = 1,
            AutoWeapon = WeaponPattern.ArcZap,
            AutoWeaponName = "高压电弧塔",
            AutoRange = 230f,
            AutoFireInterval = 0.52f,
            AutoBaseDamage = 24f,
            ManualMode = ManualFireMode.EmpNovaBurst,
            ManualSkillName = "定点电磁震爆",
            ManualCooldown = 0.46f,
            ManualEnergyCost = 10f,
            ManualDamage = 72f,
            ManualSplashRadius = 112f,
            ManualRange = 420f
        }
    };

    private static CarriageHullDef[] BuildCarriageHulls() => new[]
    {
        new CarriageHullDef
        {
            Id = DefaultStarterHullId,
            DisplayName = "标准平板车厢",
            RoleTag = "1 装载位",
            Summary = "轻便耐用的平板拖车，可安装机枪、发电机或辅助塔",
            AccentColor = Color.FromHtml("#75D66B"),
            VisualAssetKey = "car_gun_t1",
            BaseBuyCost = 18,
            Weight = 2,
            MaxHp = 155f,
            MaxShield = 35f,
            ShieldRegenPerSec = 3f,
            CollisionRadius = 14f,
            RamDamage = 24f,
            RamKnockback = 150f,
            Sockets = new[]
            {
                new MountSocketDef(-0.22f, 0f, 1.38f, 0.72f)
            }
        },
        new CarriageHullDef
        {
            Id = "hull_heavy_gunship",
            DisplayName = "重装火力驳车",
            RoleTag = "1 位·武器伤害+18%",
            Summary = "宽体重装平台，本厢武器模块伤害额外 +18%",
            AccentColor = Color.FromHtml("#6BEBFA"),
            VisualAssetKey = "car_gun_t3",
            BaseBuyCost = 32,
            Weight = 4,
            MaxHp = 275f,
            MaxShield = 75f,
            ShieldRegenPerSec = 6f,
            CollisionRadius = 19f,
            RamDamage = 48f,
            RamKnockback = 210f,
            IsArmored = true,
            WeaponDamageBonus = 0.18f,
            Sockets = new[]
            {
                new MountSocketDef(-0.28f, 0f, 1.92f, 0.68f)
            }
        },
        new CarriageHullDef
        {
            Id = "hull_power_bus",
            DisplayName = "超导能源车厢",
            RoleTag = "1 位·发电+50%",
            Summary = "内置超导母线：车厢上发电机产电 +50%，并向前后邻厢提供 +15% 射速",
            AccentColor = Color.FromHtml("#FFD447"),
            VisualAssetKey = "car_gen_t2",
            BaseBuyCost = 24,
            Weight = 3,
            MaxHp = 185f,
            MaxShield = 75f,
            ShieldRegenPerSec = 6f,
            CollisionRadius = 16f,
            RamDamage = 32f,
            RamKnockback = 175f,
            GeneratorOutputBonus = 0.50f,
            NeighborFireRateAura = 0.15f,
            Sockets = new[]
            {
                new MountSocketDef(-0.22f, 0f, 1.82f, 0.72f)
            }
        },
        new CarriageHullDef
        {
            Id = "hull_saw_whip",
            DisplayName = "侧翼锯刃甩尾车厢",
            RoleTag = "1 位·甩尾切割",
            Summary = "两侧自带重型旋转锯盘，急转甩尾大范围绞杀敌群，重甲抗撞",
            AccentColor = Color.FromHtml("#FA7A38"),
            VisualAssetKey = "car_saw_t2",
            BaseBuyCost = 24,
            Weight = 3,
            MaxHp = 245f,
            MaxShield = 85f,
            ShieldRegenPerSec = 8f,
            CollisionRadius = 17f,
            RamDamage = 96f,
            RamKnockback = 320f,
            IsWhipSpecialist = true,
            IsArmored = true,
            Sockets = new[]
            {
                new MountSocketDef(-0.26f, 0f, 1.76f, 0.70f)
            }
        },
        new CarriageHullDef
        {
            Id = "hull_aegis_relay",
            DisplayName = "维修护盾支援车厢",
            RoleTag = "1 位·维修光环",
            Summary = "自带纳米修复场持续治疗本厢与相邻车厢，辅助模块效果额外 +35%",
            AccentColor = Color.FromHtml("#42F5B8"),
            VisualAssetKey = "car_sup_t2",
            BaseBuyCost = 26,
            Weight = 3,
            MaxHp = 200f,
            MaxShield = 115f,
            ShieldRegenPerSec = 10f,
            CollisionRadius = 16f,
            RamDamage = 28f,
            RamKnockback = 165f,
            SupportBonusMul = 0.35f,
            NeighborHealAura = 7f,
            Sockets = new[]
            {
                new MountSocketDef(-0.22f, 0f, 1.76f, 0.72f)
            }
        }
    };

    private static MountModuleDef[] BuildMountModules() => new[]
    {
        // ==================== 武器类模块 ====================
        new MountModuleDef
        {
            Id = DefaultStarterModuleId,
            Category = ModuleCategory.Weapon,
            DisplayName = "自动机枪塔",
            Summary = "360° 独立索敌双联机枪，低耗电 (-1⚡) 且射速稳定，百搭火力核心",
            AccentColor = Color.FromHtml("#74E36B"),
            VisualTurretAssetKey = "car_gun_t1",
            BaseBuyCost = 14,
            Weight = 1,
            PowerDelta = -1,
            BonusHp = 15f,
            HasWeapon = true,
            Weapon = WeaponPattern.TwinMachineGun,
            WeaponRange = 255f,
            FireInterval = 0.28f,
            BaseDamage = 13f,
            RotatesIndependently = true
        },
        new MountModuleDef
        {
            Id = "mod_gatling",
            Category = ModuleCategory.Weapon,
            DisplayName = "六管转管机炮",
            Summary = "三发扇形高频弹幕倾泻 (-2⚡)，中距离压制大批尸潮",
            AccentColor = Color.FromHtml("#8AE86B"),
            VisualTurretAssetKey = "car_gun_t2",
            BaseBuyCost = 20,
            Weight = 2,
            PowerDelta = -2,
            BonusHp = 25f,
            HasWeapon = true,
            Weapon = WeaponPattern.GatlingFan,
            WeaponRange = 295f,
            FireInterval = 0.19f,
            BaseDamage = 16f,
            RotatesIndependently = true
        },
        new MountModuleDef
        {
            Id = "mod_flak",
            Category = ModuleCategory.Weapon,
            DisplayName = "爆破霰弹炮",
            Summary = "近中距三发爆破霰弹 (-1⚡)，附带溅射爆炸，近身防突脸利器",
            AccentColor = Color.FromHtml("#FA7A38"),
            VisualTurretAssetKey = "car_saw_t2",
            BaseBuyCost = 16,
            Weight = 1,
            PowerDelta = -1,
            BonusHp = 35f,
            BonusShield = 15f,
            HasWeapon = true,
            Weapon = WeaponPattern.SawShock,
            WeaponRange = 195f,
            FireInterval = 0.60f,
            BaseDamage = 26f,
            RotatesIndependently = true
        },
        new MountModuleDef
        {
            Id = "mod_mortar",
            Category = ModuleCategory.Weapon,
            DisplayName = "车载曲射迫击炮",
            Summary = "远程抛物线重型高爆炮弹 (-2⚡)，大范围轰炸密集敌群",
            AccentColor = Color.FromHtml("#FF5E2B"),
            VisualTurretAssetKey = "car_saw_t3",
            BaseBuyCost = 22,
            Weight = 2,
            PowerDelta = -2,
            BonusHp = 30f,
            HasWeapon = true,
            Weapon = WeaponPattern.SawMortar,
            WeaponRange = 290f,
            FireInterval = 0.98f,
            BaseDamage = 64f,
            RotatesIndependently = true
        },
        new MountModuleDef
        {
            Id = "mod_laser",
            Category = ModuleCategory.Weapon,
            DisplayName = "光束导弹联装塔",
            Summary = "高耗电终极重武 (-3⚡)：穿透激光与双联追踪导弹同步齐射",
            AccentColor = Color.FromHtml("#6BEBFA"),
            VisualTurretAssetKey = "car_gun_t3",
            BaseBuyCost = 28,
            Weight = 2,
            PowerDelta = -3,
            BonusHp = 30f,
            BonusShield = 25f,
            HasWeapon = true,
            Weapon = WeaponPattern.LaserMissile,
            WeaponRange = 365f,
            FireInterval = 0.56f,
            BaseDamage = 48f,
            RotatesIndependently = true
        },

        new MountModuleDef
        {
            Id = "mod_cinder",
            Category = ModuleCategory.Weapon,
            DisplayName = "熔渣绞盘",
            Summary = "沿本厢轨迹铺下熔渣，敌人靠近引爆，留存 3 秒。尾厢伤害 +60%",
            AccentColor = new Color("ff9f58"),
            VisualTurretAssetKey = "car_cinder",
            BaseBuyCost = 24,
            Weight = 2,
            PowerDelta = -1,
            BonusHp = 30f,
            HasWeapon = true,
            Weapon = WeaponPattern.CinderDrum,
            WeaponRange = 48f,
            FireInterval = .32f,
            BaseDamage = 64f,
            RotatesIndependently = false
        },
        new MountModuleDef
        {
            Id = "mod_coil",
            Category = ModuleCategory.Weapon,
            DisplayName = "跨厢感应线圈",
            Summary = "本厢与前后各一辆存活邻车同步放电，减速敌人，重叠区可重复命中",
            AccentColor = new Color("76e6d8"),
            VisualTurretAssetKey = "car_coil",
            BaseBuyCost = 29,
            Weight = 2,
            PowerDelta = -3,
            BonusShield = 36f,
            HasWeapon = true,
            Weapon = WeaponPattern.InductionCoil,
            WeaponRange = 80f,
            FireInterval = 1.65f,
            BaseDamage = 55f,
            RotatesIndependently = false
        },

        // ==================== 能源类模块（发电机） ====================
        new MountModuleDef
        {
            Id = "mod_generator",
            Category = ModuleCategory.Generator,
            DisplayName = "废土柴油发电机",
            Summary = "产出 +4⚡ 电力并激活本厢与邻厢直连超频，定时产废铁并释放减速电弧",
            AccentColor = Color.FromHtml("#FFD447"),
            VisualTurretAssetKey = "car_gen_t1",
            BaseBuyCost = 14,
            Weight = 1,
            PowerDelta = +4,
            BonusHp = 25f,
            BonusShield = 20f,
            HasWeapon = true,
            Weapon = WeaponPattern.ArcZap,
            WeaponRange = 185f,
            FireInterval = 0.90f,
            BaseDamage = 14f,
            RotatesIndependently = false,
            MagnetBonus = 65f,
            ScrapGenAmount = 1,
            ScrapGenInterval = 6f
        },
        new MountModuleDef
        {
            Id = "mod_reactor",
            Category = ModuleCategory.Generator,
            DisplayName = "聚变超频反应堆",
            Summary = "大功率产出 +7⚡ 电力！周期释放电磁冲击波，并赋予本厢武器灼烧/雷链",
            AccentColor = Color.FromHtml("#52F0E6"),
            VisualTurretAssetKey = "car_gen_t3",
            BaseBuyCost = 24,
            Weight = 2,
            PowerDelta = +7,
            BonusHp = 45f,
            BonusShield = 50f,
            BonusShieldRegen = 4f,
            HasWeapon = true,
            Weapon = WeaponPattern.EmpPulse,
            WeaponRange = 230f,
            FireInterval = 1.25f,
            BaseDamage = 32f,
            RotatesIndependently = false,
            MagnetBonus = 115f,
            ScrapGenAmount = 2,
            ScrapGenInterval = 7.5f,
            AuraElementLevel = 1
        },

        // ==================== 辅助类模块 ====================
        new MountModuleDef
        {
            Id = "mod_support_relay",
            Category = ModuleCategory.Support,
            DisplayName = "维修增压中继塔",
            Summary = "耗电 -1⚡：强化本厢与前后邻厢射速 +22%、持续回血回盾并扩大磁吸",
            AccentColor = Color.FromHtml("#42F5B8"),
            VisualTurretAssetKey = "car_sup_t2",
            BaseBuyCost = 18,
            Weight = 1,
            PowerDelta = -1,
            BonusHp = 25f,
            BonusShield = 40f,
            BonusShieldRegen = 5f,
            HasWeapon = true,
            Weapon = WeaponPattern.MedicBeam,
            WeaponRange = 210f,
            FireInterval = 0.72f,
            BaseDamage = 16f,
            RotatesIndependently = true,
            MagnetBonus = 85f,
            AuraFireRateBonus = 0.22f,
            AuraHealPerSec = 7f,
            AuraShieldRegenBonus = 5f,
            AuraElementLevel = 1
        }
    };
}
