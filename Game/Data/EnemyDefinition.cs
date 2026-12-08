using System.Collections.Generic;

namespace ConvoyArena.Data;

public enum EnemyKind
{
    Walker = 0,
    Runner = 1,
    Brute = 2,
    Boomer = 3,
    Spitter = 4
}

public sealed class EnemySpec
{
    public EnemyKind Kind { get; init; }
    public string AssetKey { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public float MaxHp { get; init; }
    public float Radius { get; init; }
    public float MoveSpeed { get; init; }
    public float SpeedJitter { get; init; }
    public float ContactDamage { get; init; }
    public float Mass { get; init; }
    public int ScrapDrop { get; init; }
    public float ScrapDropChance { get; init; } = 1f;
    public float NitroOnKill { get; init; }
    public float SpecialDamage { get; init; }
    public float SpecialRadius { get; init; }
    public float SpecialCooldown { get; init; }
}

public static class EnemyCatalog
{
    private static readonly Dictionary<EnemyKind, EnemySpec> Specs = new()
    {
        [EnemyKind.Walker] = new()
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
        [EnemyKind.Runner] = new()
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
        [EnemyKind.Brute] = new()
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
            ScrapDropChance = 1.0f,
            NitroOnKill = 7.0f
        },
        [EnemyKind.Boomer] = new()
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
            ScrapDropChance = 1.0f,
            NitroOnKill = 3.0f,
            SpecialDamage = 20f,
            SpecialRadius = 70f,
            SpecialCooldown = 0.58f
        },
        [EnemyKind.Spitter] = new()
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
            ScrapDropChance = 1.0f,
            NitroOnKill = 1.8f,
            SpecialDamage = 7f,
            SpecialRadius = 40f,
            SpecialCooldown = 6.2f
        }
    };

    public static EnemySpec Get(EnemyKind kind) => Specs[kind];
}
