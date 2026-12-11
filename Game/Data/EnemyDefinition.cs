using System.Collections.Generic;
using ConvoyArena.Enemies.Boss;

namespace ConvoyArena.Data;

/// <summary>
/// 敌人类型枚举。
/// </summary>
public enum EnemyKind
{
    Walker = 0,
    Runner = 1,
    Brute = 2,
    Boomer = 3,
    Spitter = 4,
    Charger = 5,
    SiegeBeast = 6
}

/// <summary>
/// 敌人的静态属性与特殊技能规格。
/// </summary>
public sealed record EnemySpec
{
    public required EnemyKind Kind { get; init; }
    public required string AssetKey { get; init; }
    public required string DisplayName { get; init; }
    public required float MaxHp { get; init; }
    public required float Radius { get; init; }
    public required float MoveSpeed { get; init; }
    public required float SpeedJitter { get; init; }
    public required float ContactDamage { get; init; }
    public required float Mass { get; init; }
    public required int ScrapDrop { get; init; }
    public required float ScrapDropChance { get; init; }
    public required float NitroOnKill { get; init; }

    public float SpecialDamage { get; init; }
    public float SpecialRadius { get; init; }
    public float SpecialCooldown { get; init; }
}

/// <summary>
/// 敌人图鉴，按类型返回对应属性定义。
/// </summary>
public static class EnemyCatalog
{
    private static readonly Dictionary<EnemyKind, EnemySpec> Specs = new()
    {
        [EnemyKind.SiegeBeast] = BossDefinition.Enemy,
        [EnemyKind.Walker] = new EnemySpec
        {
            Kind = EnemyKind.Walker,
            AssetKey = "zombie_walker",
            DisplayName = "感染者",
            MaxHp = 112f,
            Radius = 6.5f,
            MoveSpeed = 54f,
            SpeedJitter = 7f,
            ContactDamage = 10f,
            Mass = 0.70f,
            ScrapDrop = 1,
            ScrapDropChance = 0.3f,
            NitroOnKill = 0
        },
        [EnemyKind.Runner] = new EnemySpec
        {
            Kind = EnemyKind.Runner,
            AssetKey = "zombie_runner",
            DisplayName = "迅捷感染者",
            MaxHp = 88f,
            Radius = 6.5f,
            MoveSpeed = 98f,
            SpeedJitter = 9f,
            ContactDamage = 14f,
            Mass = 0.65f,
            ScrapDrop = 2,
            ScrapDropChance = 0.3f,
            NitroOnKill = 0
        },
        [EnemyKind.Brute] = new EnemySpec
        {
            Kind = EnemyKind.Brute,
            AssetKey = "zombie_brute",
            DisplayName = "重型突变体",
            MaxHp = 840f,
            Radius = 11.5f,
            MoveSpeed = 46f,
            SpeedJitter = 3f,
            ContactDamage = 30f,
            Mass = 2.40f,
            ScrapDrop = 5,
            ScrapDropChance = 1.00f,
            NitroOnKill = 0
        },
        [EnemyKind.Boomer] = new EnemySpec
        {
            Kind = EnemyKind.Boomer,
            AssetKey = "zombie_boomer",
            DisplayName = "燃料自爆体",
            MaxHp = 176f,
            Radius = 9.0f,
            MoveSpeed = 50f,
            SpeedJitter = 5f,
            ContactDamage = 15f,
            Mass = 0.95f,
            ScrapDrop = 3,
            ScrapDropChance = 1.00f,
            NitroOnKill = 0,
            SpecialDamage = 20f,
            SpecialRadius = 70f,
            SpecialCooldown = 0.58f
        },
        [EnemyKind.Spitter] = new EnemySpec
        {
            Kind = EnemyKind.Spitter,
            AssetKey = "zombie_spitter",
            DisplayName = "酸液喷吐体",
            MaxHp = 144f,
            Radius = 7.5f,
            MoveSpeed = 62f,
            SpeedJitter = 5f,
            ContactDamage = 9f,
            Mass = 0.72f,
            ScrapDrop = 3,
            ScrapDropChance = 1.00f,
            NitroOnKill = 0,
            SpecialDamage = 7f,
            SpecialRadius = CombatConfig.Acid.PoolRadius,
            SpecialCooldown = 6.20f
        },
        [EnemyKind.Charger] = new EnemySpec
        {
            Kind = EnemyKind.Charger,
            AssetKey = "zombie_charger",
            DisplayName = "冲锋者",
            MaxHp = 310f,
            Radius = 9.5f,
            MoveSpeed = 68f,
            SpeedJitter = 5f,
            ContactDamage = 16f,
            Mass = 1.65f,
            ScrapDrop = 5,
            ScrapDropChance = 1.00f,
            NitroOnKill = 0,
            SpecialDamage = 36f,
            SpecialRadius = GameConfig.ChargerDashDistance,
            SpecialCooldown = 3.60f
        }
    };

    public static EnemySpec Get(EnemyKind kind)
    {
        return Specs[kind];
    }
}
