using ConvoyArena.Data;
using ConvoyArena.Convoy;
using Godot;

namespace ConvoyArena.UI;

/// <summary>
/// 货架和备件用固有数值。装上车时按车厢、供电和邻车增益计算实际输出与冷却。
/// </summary>
internal sealed record ShopSpecs(string Role, string Brief, string Stats, string Effect, string Affix)
{
    public static ShopSpecs From(ShopOffer offer) => offer.Kind switch
    {
        ShopOfferKind.TractorPart => From(new TractorPartInstance(0, offer.TractorPart!, offer.Tier, offer.Affix)),
        ShopOfferKind.CarriageHull => From(new CarriageHullInstance(0, offer.CarriageHull!, offer.Tier, offer.Affix)),
        ShopOfferKind.MountModule => From(new MountModuleInstance(0, offer.MountModule!, offer.Tier, offer.Affix)),
        _ => throw new System.ArgumentException("仅装配件需要试装参数", nameof(offer))
    };

    public static ShopSpecs From(TractorPartInstance part, ConvoyUnit? unit = null)
    {
        var def = part.Def;
        var manual = WeaponConfig.GetManualAttack(def.ManualMode);
        var auto = WeaponConfig.GetAutoWeapon(def.AutoWeapon);
        var (brief, skill) = def.ManualMode switch
        {
            ManualFireMode.MortarArtillery => ("霰弹近防 · 高爆曲射", $"曲射击退，爆炸半径 {part.EffectiveManualSplashRadius:0}"),
            ManualFireMode.GatlingBarrage => ("扇形扫射 · 低耗连发", "连射爆破弹幕"),
            ManualFireMode.IonRailBeam when manual.Volley is { } missiles =>
                ("贯穿光束 · 导弹追踪", $"贯穿并齐射 {missiles.Count} 枚追踪导弹"),
            ManualFireMode.EmpNovaBurst => ("减速电弧 · 定点震爆", $"震退并减速，半径 {part.EffectiveManualSplashRadius:0}"),
            _ => (def.AutoWeaponName, def.ManualSkillName)
        };
        string autoDamage = Damage(part.EffectiveAutoDamage * (unit?.BuffDamageMul ?? 1), auto.Beam == null ? auto.Volley : null);
        string manualDamage = Damage(part.EffectiveManualDamage, manual.Beam == null ? manual.Volley : null);
        string stats = $"自动伤害 {autoDamage}  手动 {manualDamage}  耗电 {part.EffectivePowerDraw}  重量 {part.EffectiveWeight}  牵引 {part.EffectiveTowCapacity}";
        float cooldown = unit == null ? part.EffectiveManualCooldown : Mathf.Max(CombatConfig.Turret.ManualMinCooldownSec,
            part.EffectiveManualCooldown / Mathf.Max(CombatConfig.Turret.ManualMinFireRateMul, unit.BuffFireRateMul));
        string effect = $"左键{skill} · 耗能 {def.ManualEnergyCost:0.#} · 冷却 {cooldown:0.##} 秒";
        string affix = part.Affix switch
        {
            PartAffix.Lightweight => "重量 -1  牵引上限 +2",
            PartAffix.Reinforced => $"主车耐久 +{part.EffectiveBonusHp:0.#}  护盾 +{part.EffectiveBonusShield:0.#}",
            _ => PowerAffix(part.Affix, -def.PowerDraw)
        };
        return new("主炮", brief, stats, effect, Describe(part.Affix, affix));
    }

    public static ShopSpecs From(CarriageHullInstance hull, ConvoyUnit? unit = null)
    {
        var def = hull.Def;
        var (trait, effect) = def switch
        {
            { IsWhipSpecialist: true } => ("甩尾切割", $"急转甩尾时扩大撞击范围，冲撞伤害 ×{CombatConfig.Ram.WhipDamageMul:0.##}"),
            { WeaponDamageBonus: > 0 } => ($"武器 +{hull.EffectiveWeaponDamageBonus:0.#%}",
                $"装甲减轻冲撞反伤，本厢武器伤害合计 +{hull.EffectiveWeaponDamageBonus:0.#%}"),
            { GeneratorOutputBonus: > 0 } => ($"发电 +{hull.EffectiveGeneratorOutputBonus:0.#%}",
                $"本厢发电 +{hull.EffectiveGeneratorOutputBonus:0.#%}、射速 +{hull.EffectiveNeighborFireRateAura * PartScaling.SelfAuraMul:0.#%}，邻车射速 +{hull.EffectiveNeighborFireRateAura:0.#%}"),
            { SupportBonusMul: > 0 } => ("持续修复",
                $"每秒修复本厢 {hull.EffectiveNeighborHealAura * PartScaling.SelfAuraMul:0.#}、邻车 {hull.EffectiveNeighborHealAura:0.#}，本厢辅助光环 +{hull.EffectiveSupportBonus:0.#%}"),
            _ => ("轻型通用", "可装武器、能源或辅助模块，适合轻装扩编")
        };
        string brief = $"{def.Sockets.Length} 装载位 · {trait}";
        string stats = $"装载位 {def.Sockets.Length}  耐久 {hull.EffectiveMaxHp:0}  护盾 {hull.EffectiveMaxShield:0}  冲撞 {hull.EffectiveRamDamage * (unit?.BuffRamMul ?? 1):0}  重量 {hull.EffectiveWeight}";
        string affix = hull.Affix switch
        {
            PartAffix.Overclocked => $"本厢武器伤害 +{PartScaling.OverclockedHullWeaponBonus:0%}",
            PartAffix.Reinforced => "车厢耐久与护盾 +25%",
            PartAffix.Efficient => "车厢供电 +1",
            _ => ""
        };
        return new("车厢", brief, stats, effect, Describe(hull.Affix, affix));
    }

    public static ShopSpecs From(MountModuleInstance mod, ConvoyUnit? unit = null, bool flashover = false)
    {
        var def = mod.Def;
        string affix = PowerAffix(mod.Affix, def.PowerDelta);
        if (mod.Affix == PartAffix.Reinforced)
        {
            var normal = new MountModuleInstance(0, def, mod.Tier);
            affix = $"额外耐久 +{mod.EffectiveBonusHp - normal.EffectiveBonusHp:0.#}  护盾 +{mod.EffectiveBonusShield - normal.EffectiveBonusShield:0.#}";
        }
        affix = Describe(mod.Affix, affix);
        string cost = $"耗电 {mod.EffectivePowerDraw}  重量 {mod.EffectiveWeight}";
        if (def.Category == ModuleCategory.Generator)
        {
            int power = mod.GetPowerOutput(unit?.Hull?.EffectiveGeneratorOutputBonus ?? 0);
            string action = def.Weapon == WeaponPattern.EmpPulse ? "脉冲减速并点燃" : "电弧减速";
            return new("能源", $"发电 +{power} · 产铁 +{mod.EffectiveScrapGenAmount}",
                $"发电 +{power}  每 {def.ScrapGenInterval:0.#} 秒产 {mod.EffectiveScrapGenAmount} 废铁  磁吸 +{mod.EffectiveMagnetBonus:0}  重量 {mod.EffectiveWeight}",
                $"{action} · 足电时本车与邻车射速 +{GameConfig.PowerDirectLinkBonus:0%} · 全队每波最多产 {RunLoadout.FactoryLimit} 铁", affix);
        }
        if (def.Category == ModuleCategory.Support)
        {
            float boost = 1 + (unit?.Hull?.EffectiveSupportBonus ?? 0);
            string element = mod.EffectiveAuraElementLevel >= 2 ? "点燃与雷链" : "点燃";
            return new("辅助", $"修复 · 邻车射速 +{mod.EffectiveAuraFireRateBonus * boost:0.#%}",
                $"邻车射速 +{mod.EffectiveAuraFireRateBonus * boost:0.#%}  磁吸 +{mod.EffectiveMagnetBonus:0}  {cost}",
                $"邻车每秒修复 {mod.EffectiveAuraHealPerSec * boost:0.#}、回盾 +{mod.EffectiveAuraShieldRegenBonus * boost:0.#}，本车获 {PartScaling.SelfAuraMul:0%} 效果 · {element}", affix);
        }

        float actualDamage = mod.EffectiveDamage * (unit?.CarriageWeaponDamageMul ?? 1) * (unit?.BuffDamageMul ?? 1);
        float interval = unit == null ? mod.EffectiveFireInterval : Mathf.Max(CombatConfig.Turret.AutoMinFireIntervalSec,
            mod.EffectiveFireInterval / Mathf.Max(CombatConfig.Turret.AutoMinFireRateMul, unit.BuffFireRateMul));
        if (def.Weapon is WeaponPattern.CinderDrum or WeaponPattern.InductionCoil)
        {
            bool cinder = def.Weapon == WeaponPattern.CinderDrum;
            bool rearBonus = cinder && unit?.IsTail == true;
            if (rearBonus) actualDamage *= 1.6f;
            float radius = mod.EffectiveRange * (cinder && flashover ? 1.4f : 1);
            string brief = cinder ? "沿途铺火 · 尾厢 +60%" : "邻车同步放电 · 减速";
            string detail = cinder ? $"沿途留下熔渣 3 秒，近敌引爆 · 尾厢增伤 60%{(rearBonus ? " 已计入" : "")}" : def.Summary;
            return new("武器", brief, $"伤害 {actualDamage:0}  间隔 {interval:0.##} 秒  半径 {radius:0}  {cost}", detail, affix);
        }
        var spec = WeaponConfig.GetAutoWeapon(def.Weapon);
        var (pattern, effect) = def.Weapon switch
        {
            WeaponPattern.TwinMachineGun => ("双联速射", "双管平射，持续压制单个目标"),
            WeaponPattern.GatlingFan => ("扇形压制", "高速扇形扫射，覆盖成群目标"),
            WeaponPattern.SawShock when spec.Volley is { } pellets =>
                ("近距溅射", $"近距散射，每发溅射半径 {pellets.SplashRadius:0}"),
            WeaponPattern.SawMortar when spec.Mortar is { } mortar =>
                ("远程轰炸", $"曲射高爆弹，爆炸半径 {mortar.SplashRadius:0}"),
            WeaponPattern.LaserMissile when spec.Volley is { } missiles =>
                ("贯穿追击", $"光束贯穿，另射 {missiles.Count} 枚追踪弹，每枚伤害 {actualDamage * missiles.DamageMul:0}"),
            _ => ("自动索敌", def.Summary)
        };
        string damage = Damage(actualDamage, spec.Beam == null ? spec.Volley : null);
        return new("武器", $"{pattern} · 耗电 {mod.EffectivePowerDraw}",
            $"伤害 {damage}  间隔 {interval:0.##} 秒  索敌 {mod.EffectiveRange:0}  {cost}", effect, affix);
    }

    private static string Damage(float damage, ProjectileVolleySpec? volley) =>
        volley is { Count: > 1 } ? $"{damage * volley.DamageMul:0}×{volley.Count}" : $"{damage:0}";

    private static string PowerAffix(PartAffix affix, int power)
    {
        if (affix == PartAffix.Efficient)
            return power > 0 ? "发电 +1" : power < 0 ? "耗电 -1" : "基础耗电已为 0";
        if (affix != PartAffix.Overclocked) return "";
        string output = $"{PartScaling.OverclockedOutputMul - 1f:0%}";
        string extra = power > 0 ? $"  发电 +{output}" : power < 0 ? "  耗电 +1" : "";
        return $"伤害 +{output}  射速 +{PartScaling.OverclockedRateMul - 1f:0%}{extra}";
    }

    private static string Describe(PartAffix affix, string detail)
    {
        if (affix == PartAffix.None) return "";
        if (affix == PartAffix.Salvaged)
            detail = $"买价 -{1f - PartScaling.SalvagedBuyMul:0%}  回收价 -{1f - PartScaling.SalvagedSellMul:0%}";
        if (affix == PartAffix.Lightweight && detail.Length == 0) detail = "重量 -1";
        return $"{PartScaling.GetAffixTag(affix)} · {detail}";
    }
}
