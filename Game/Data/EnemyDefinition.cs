using System.Collections.Generic;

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
    Spitter = 4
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
        [EnemyKind.Walker] = new EnemySpec
        {
            Kind = EnemyKind.Walker,
            AssetKey = "zombie_walker",
            DisplayName = "普通行尸",
            MaxHp = 28f,
            Radius = 6.5f,
            MoveSpeed = 54f,
            SpeedJitter = 7f,
            ContactDamage = 7f,
            Mass = 0.70f,
            ScrapDrop = 2,
            ScrapDropChance = 0.55f,
            NitroOnKill = 1.2f
        },
        [EnemyKind.Runner] = new EnemySpec
        {
            Kind = EnemyKind.Runner,
            AssetKey = "zombie_runner",
            DisplayName = "疾奔感染者",
            MaxHp = 22f,
            Radius = 6.5f,
            MoveSpeed = 98f,
            SpeedJitter = 9f,
            ContactDamage = 10f,
            Mass = 0.65f,
            ScrapDrop = 3,
            ScrapDropChance = 0.65f,
            NitroOnKill = 1.4f
        },
        [EnemyKind.Brute] = new EnemySpec
        {
            Kind = EnemyKind.Brute,
            AssetKey = "zombie_brute",
            DisplayName = "重装暴君",
            MaxHp = 210f,
            Radius = 11.5f,
            MoveSpeed = 46f,
            SpeedJitter = 3f,
            ContactDamage = 22f,
            Mass = 2.40f,
            ScrapDrop = 10,
            ScrapDropChance = 1.00f,
            NitroOnKill = 7.0f
        },
        [EnemyKind.Boomer] = new EnemySpec
        {
            Kind = EnemyKind.Boomer,
            AssetKey = "zombie_boomer",
            DisplayName = "自爆油罐怪",
            MaxHp = 44f,
            Radius = 9.0f,
            MoveSpeed = 50f,
            SpeedJitter = 5f,
            ContactDamage = 11f,
            Mass = 0.95f,
            ScrapDrop = 5,
            ScrapDropChance = 1.00f,
            NitroOnKill = 3.0f,
            SpecialDamage = 20f,
            SpecialRadius = 70f,
            SpecialCooldown = 0.58f
        },
        [EnemyKind.Spitter] = new EnemySpec
        {
            Kind = EnemyKind.Spitter,
            AssetKey = "zombie_spitter",
            DisplayName = "酸液喷吐怪",
            MaxHp = 36f,
            Radius = 7.5f,
            MoveSpeed = 62f,
            SpeedJitter = 5f,
            ContactDamage = 6f,
            Mass = 0.72f,
            ScrapDrop = 4,
            ScrapDropChance = 1.00f,
            NitroOnKill = 1.8f,
            SpecialDamage = 7f,
            SpecialRadius = 40f,
            SpecialCooldown = 6.20f
        }
    };

    public static EnemySpec Get(EnemyKind kind)
    {
        return Specs[kind];
    }
}
