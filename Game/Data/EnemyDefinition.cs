using System.Collections.Generic;

namespace ConvoyArena.Data;

public enum EnemyKind { Walker = 0, Runner = 1, Brute = 2, Boomer = 3, Spitter = 4 }

public sealed record EnemySpec(
    EnemyKind Kind, string AssetKey, string DisplayName,
    float MaxHp, float Radius, float MoveSpeed, float SpeedJitter,
    float ContactDamage, float Mass, int ScrapDrop, float ScrapDropChance, float NitroOnKill,
    float SpecialDamage = 0f, float SpecialRadius = 0f, float SpecialCooldown = 0f);

public static class EnemyCatalog
{
    private static readonly Dictionary<EnemyKind, EnemySpec> Specs = new()
    {
        [EnemyKind.Walker]  = new(EnemyKind.Walker,  "zombie_walker",  "普通行尸",   28f,  6.5f, 54f, 7f,  7f, 0.70f,  2, 0.55f, 1.2f),
        [EnemyKind.Runner]  = new(EnemyKind.Runner,  "zombie_runner",  "疾奔感染者", 22f,  6.5f, 98f, 9f, 10f, 0.65f,  3, 0.65f, 1.4f),
        [EnemyKind.Brute]   = new(EnemyKind.Brute,   "zombie_brute",   "重装暴君",  210f, 11.5f, 46f, 3f, 22f, 2.40f, 10, 1.00f, 7.0f),
        [EnemyKind.Boomer]  = new(EnemyKind.Boomer,  "zombie_boomer",  "自爆油罐怪", 44f,  9.0f, 50f, 5f, 11f, 0.95f,  5, 1.00f, 3.0f, 20f, 70f, 0.58f),
        [EnemyKind.Spitter] = new(EnemyKind.Spitter, "zombie_spitter", "酸液喷吐怪", 36f,  7.5f, 62f, 5f,  6f, 0.72f,  4, 1.00f, 1.8f,  7f, 40f, 6.20f)
    };

    public static EnemySpec Get(EnemyKind kind) => Specs[kind];
}
