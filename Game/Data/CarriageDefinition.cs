using System;
using System.Collections.Generic;
using Godot;

namespace ConvoyArena.Data;

public enum CarriageType { Gun = 0, Saw = 1, Gen = 2, Sup = 3 }
public enum WeaponPattern { MainFlak = 0, TwinMachineGun, GatlingFan, LaserMissile, SawFlak, SawShock, SawMortar, ArcZap, EmpPulse, PlasmaOverload, MedicBeam, BurnBeam, PrismChain }

public sealed record UnitSpec(
    CarriageType CarriageType, int Tier, string AssetKey, string DisplayName, string RoleTag, string Summary,
    Color AccentColor, int BuyCost, int SellPrice, float MaxHp, float MaxShield, float ShieldRegenPerSec,
    float CollisionRadius, float RearHitchOffset, float FrontHitchOffset, float RamDamage, float RamKnockback,
    WeaponPattern Weapon, string WeaponName, float WeaponRange, float FireInterval, float BaseDamage,
    bool IsMainTractor = false, float VisualScale = 1.0f, bool IsWhipSpecialist = false,
    float MagnetBonus = 0f, int ScrapGenAmount = 0, float ScrapGenInterval = 0f,
    float AuraFireRateBonus = 0f, float AuraHealPerSec = 0f, float AuraShieldRegenBonus = 0f, int AuraElementLevel = 0);

public static class CarriageCatalog
{
    public static readonly CarriageType[] AllCarriageTypes = { CarriageType.Gun, CarriageType.Saw, CarriageType.Gen, CarriageType.Sup };

    public static UnitSpec MainTractor { get; } = new(
        CarriageType.Saw, 1, "ram_t1", "破城战犀·主车头", "主车头",
        "重装甲牵引车头，前铲高伤撞飞尸群并配备双管霰弹塔", Color.FromHtml("#FA7A38"),
        0, 0, 320f, 90f, 9f, 16.5f, 15.8f, 0f, 64f, 290f,
        WeaponPattern.MainFlak, "破城双管霰弹", 165f, 0.72f, 20f, IsMainTractor: true, VisualScale: 1.12f);

    private static readonly Dictionary<(CarriageType, int), UnitSpec> Carriages = BuildCarriages();
    public static UnitSpec GetCarriage(CarriageType type, int tier) => Carriages[(type, Mathf.Clamp(tier, 1, 3))];
    public static string GetTierStars(int tier) => Mathf.Clamp(tier, 1, 3) switch { 1 => "★", 2 => "★★", _ => "★★★" };

    private static UnitSpec Make(
        CarriageType type, int tier, string name, string summary, string hex,
        float hp, float shield, float shRegen, float radius, float ramDmg, float ramKb,
        WeaponPattern weapon, string wName, float range, float interval, float dmg,
        float magnet = 0f, int scrapAmt = 0, float scrapInt = 0f,
        float auraRoF = 0f, float auraHeal = 0f, float auraSh = 0f, int auraElem = 0)
    {
        int cost = type switch { CarriageType.Gen => 18, CarriageType.Sup => 22, _ => 20 };
        int copies = tier == 1 ? 1 : tier == 2 ? 3 : 9;
        string role = type switch { CarriageType.Gun => "火力", CarriageType.Saw => "旋锯", CarriageType.Gen => "工程", _ => "辅助" };
        return new(type, tier, $"car_{type.ToString().ToLowerInvariant()}_t{tier}", name, role, summary, Color.FromHtml(hex),
            cost, Mathf.Max(1, Mathf.RoundToInt(cost * copies * GameConfig.SellRefundRatio)),
            hp, shield, shRegen, radius, MathF.Round(radius * 0.92f, 1), MathF.Round(radius * 0.96f, 1),
            ramDmg, ramKb, weapon, wName, range, interval, dmg, IsWhipSpecialist: type == CarriageType.Saw,
            MagnetBonus: magnet, ScrapGenAmount: scrapAmt, ScrapGenInterval: scrapInt,
            AuraFireRateBonus: auraRoF, AuraHealPerSec: auraHeal, AuraShieldRegenBonus: auraSh, AuraElementLevel: auraElem);
    }

    private static Dictionary<(CarriageType, int), UnitSpec> BuildCarriages()
    {
        UnitSpec[] list =
        {
            Make(CarriageType.Gun, 1, "火神炮塔车厢", "360° 自动索敌双联机枪，稳定倾泻远程弹幕", "#75D66B", 135f, 20f, 2f, 13f, 20f, 140f, WeaponPattern.TwinMachineGun, "双联速射机枪", 250f, 0.28f, 14f),
            Make(CarriageType.Gun, 2, "加特林重装车厢", "六管加特林高速扇形扫射，中距离压制尸潮", "#85E070", 300f, 60f, 6f, 17f, 44f, 200f, WeaponPattern.GatlingFan, "六管加特林扇扫", 305f, 0.16f, 22f),
            Make(CarriageType.Gun, 3, "激光导弹驳车", "穿透激光束 + 双联追踪导弹齐发，终极清屏火力", "#6BEBFA", 660f, 150f, 14f, 23f, 95f, 280f, WeaponPattern.LaserMissile, "激光导弹发射巢", 375f, 0.48f, 76f),
            Make(CarriageType.Saw, 1, "旋锯甩尾车厢", "重甲侧刃车厢，放车尾漂移甩尾可大范围绞杀僵尸", "#FA7A38", 210f, 60f, 6f, 15f, 58f, 270f, WeaponPattern.SawFlak, "旋锯破甲霰弹", 150f, 0.80f, 19f),
            Make(CarriageType.Saw, 2, "履带双锯绞肉厢", "强化甩尾锯刃范围与爆裂霰弹，撕裂前排与巨尸", "#FF8C3A", 460f, 155f, 15f, 20f, 132f, 370f, WeaponPattern.SawShock, "震荡爆裂霰弹塔", 185f, 0.62f, 38f),
            Make(CarriageType.Saw, 3, "碎骨熔炉巨锯厢", "巨型熔炉旋锯 + 高爆攻城迫击炮，甩尾瞬间清场", "#FF5E2B", 1020f, 360f, 32f, 25f, 290f, 480f, WeaponPattern.SawMortar, "碎骨攻城迫击炮", 245f, 0.96f, 104f),
            Make(CarriageType.Gen, 1, "磁力工程车厢", "扩大废铁磁吸、定时产出废铁，电弧减速周围僵尸", "#FAD142", 155f, 30f, 3f, 14f, 24f, 150f, WeaponPattern.ArcZap, "磁能减速电弧", 185f, 0.85f, 16f, 95f, 4, 5.5f),
            Make(CarriageType.Gen, 2, "聚变回收车厢", "广域磁吸与高额产废铁，释放环状 EMP 震荡控场", "#FFE05C", 340f, 85f, 8f, 18f, 52f, 210f, WeaponPattern.EmpPulse, "EMP 脉冲线圈", 225f, 1.15f, 36f, 175f, 10, 4.8f),
            Make(CarriageType.Gen, 3, "核熔炉工程巨驳", "全场级磁吸与爆量废铁，等离子过载大范围灼烧击退", "#52F0E6", 740f, 200f, 18f, 24f, 115f, 290f, WeaponPattern.PlasmaOverload, "等离子熔炉过载", 280f, 1.05f, 84f, 300f, 22, 4.0f),
            Make(CarriageType.Sup, 1, "战地支援车厢", "强化前后相邻车厢：射速 +25%、持续维修与回盾", "#5CF5C7", 145f, 45f, 6f, 13f, 18f, 130f, WeaponPattern.MedicBeam, "脉冲维修射线", 195f, 0.78f, 14f, auraRoF: 0.25f, auraHeal: 7f, auraSh: 4f, auraElem: 0),
            Make(CarriageType.Sup, 2, "光棱中继车厢", "前后邻厢射速 +45%、强力维修，并赋予攻击灼烧附魔", "#70FFCF", 320f, 115f, 14f, 17f, 40f, 190f, WeaponPattern.BurnBeam, "超频灼烧光束", 245f, 0.58f, 32f, auraRoF: 0.45f, auraHeal: 16f, auraSh: 10f, auraElem: 1),
            Make(CarriageType.Sup, 3, "圣盾光棱堡垒", "前后邻厢射速 +75%、极速回血回盾 + 连锁闪电附魔", "#9EFFDB", 700f, 260f, 28f, 23f, 82f, 250f, WeaponPattern.PrismChain, "末日光棱折射塔", 310f, 0.50f, 70f, auraRoF: 0.75f, auraHeal: 34f, auraSh: 24f, auraElem: 2)
        };
        var dict = new Dictionary<(CarriageType, int), UnitSpec>(list.Length);
        foreach (var s in list) dict[(s.CarriageType, s.Tier)] = s;
        return dict;
    }
}
