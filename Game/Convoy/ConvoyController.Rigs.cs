using System;
using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Convoy;

public sealed partial class ConvoyController
{
    public RunLoadout Run { get; } = new();
    public ConvoyUnit Tail => FindAdjacentAlive(Units, Units.Count, -1) ?? Units[0];
    public bool IsDrifting => _drifting;
    public event Action<ConvoyUnit, ConvoyUnit>? ShieldTransferred;
    public event Action<Vector2>? PistonReady;

    private bool InstallRig(RigDef rig, out string message)
    {
        if (!Run.Install(rig))
        {
            message = "已装配同款";
            return false;
        }
        message = rig.Name;
        RecalculatePowerAndSupportNetwork();
        return true;
    }

    public (int Income, string Note) SettleRunGoods()
    {
        var result = Run.Settle(CarriageCount >= 3 && Units.TrueForAll(u => u.IsAlive));
        Scrap += result.Income;
        return result;
    }

    private void GenerateScrap(Vector2 position, int amount)
    {
        int paid = Run.Produce(amount);
        if (paid == 0) return;
        Scrap += paid;
        OnEngineerScrapGenerated?.Invoke(position, paid);
    }

    // 放在电网、支援光环之后。每帧从当前装配计算，不写回装备或随阶级缩放的基础数值。
    private void ApplyRigs(int intact)
    {
        bool shortRig = Run.Has(RigId.Sprint) && CarriageCount <= 2;
        if (shortRig)
        {
            WeightSpeedFactor *= 1.12f;
            GlobalPowerNitroRegenBonus += 4;
        }
        if (Run.Has(RigId.Coolant)) GlobalPowerNitroRegenBonus += 12;
        var first = FindAdjacentAlive(Units, 0, 1);
        var last = Tail;
        int escorts = Run.Has(RigId.LongHaul) && intact >= 3 ? intact : 0;
        float rate = escorts * .07f;
        if (Run.Has(RigId.Surge) && IsNitroActive) rate += 1f;
        float damage = shortRig ? 1.45f : 1f;
        if (Run.Has(RigId.Rectifier)) damage *= 1 + Mathf.Clamp(PowerSurplus, 0, 12) * .08f;
        bool blackout = Run.Has(RigId.Blackout) && IsPowerDeficit;
        if (blackout) damage *= 2f;
        float ram = Run.Has(RigId.Ballast) ? 1 + TotalConvoyWeight * .04f +
            Math.Max(0, TotalConvoyWeight - TowCapacity) * .08f : 1;
        bool bullbar = Run.Has(RigId.Bullbar);

        for (int i = 0; i < Units.Count; ++i)
        {
            var unit = Units[i];
            unit.IsTail = unit == last && unit.IsAlive;
            unit.BuffDamageMul = damage;
            unit.BuffRamMul = ram * (bullbar && IsNitroActive ? 1.45f : 1f);
            unit.RamShieldGain = bullbar ? 5 : 0;
            unit.IncomingDamageMul = Run.Has(RigId.Ceramic) ? .6f : 1f;
            if (unit.IsMainTractor) unit.IncomingDamageMul *= 1f - escorts * .06f;
            unit.BuffFireRateMul += rate;
            if (blackout) unit.BuffElementLevel = Math.Max(1, unit.BuffElementLevel);
            if (!unit.IsAlive) continue;

            if (Run.Has(RigId.Rearguard))
            {
                if (unit == first) unit.IncomingDamageMul *= .7f;
                if (unit.IsTail && !unit.IsMainTractor) unit.BuffDamageMul *= 1.65f;
            }
            if (unit.IsTail && !unit.IsMainTractor && Run.Has(RigId.Pendulum)) unit.BuffRamMul *= 2f;
            if (Run.Has(RigId.Distributor) && unit.HasActiveGenerator)
            {
                // 前车已完成重算，后车的回盾基值由主电网统一清零。
                if (FindAdjacentAlive(Units, i, -1) is { } front) front.BuffDamageMul += .4f;
                if (FindAdjacentAlive(Units, i, 1) is { } back) back.BuffShieldRegenBonus += 12f;
            }
        }
    }

    private void StepRigs(float dt)
    {
        if (!Run.InWave) return;
        if (IsNitroActive && Run.Has(RigId.Piston) && !Run.Charged)
        {
            Run.BoostTime += dt;
            if (Run.BoostTime >= .65f)
            {
                Run.BoostTime = 0;
                Run.Charged = true;
                PistonReady?.Invoke(LeadPosition);
            }
        }
        if (!Run.Has(RigId.Crossfeed)) return;
        Run.TransferTime += dt;
        if (Run.TransferTime < 1f) return;
        Run.TransferTime -= 1f;
        for (int i = Units.Count - 1; i > 0; --i)
        {
            var back = Units[i];
            if (!back.IsAlive || FindAdjacentAlive(Units, i, -1) is not { } front) continue;
            float transfer = Mathf.Min(15f, Mathf.Min(back.Shield - back.MaxShield * .5f, front.MaxShield - front.Shield));
            if (transfer <= 0) continue;
            back.Shield -= transfer;
            front.RestoreShield(transfer);
            if (transfer >= 1) ShieldTransferred?.Invoke(back, front);
        }
    }

    // 悬停时使用真实车队给出搭配线索；不消耗随机数或改变合约状态。
    public string RigHint(RigId id)
    {
        string gun = MainTractor!.TractorTurret!.Def.AutoWeaponName;
        string rear = CarriageCount > 0 ? $"尾厢 · {Tail.Hull?.Def.DisplayName}" : "单车时车头兼作车尾";
        return id switch
        {
            RigId.Piston => $"左键蓄力伤害 {MainTractor.TractorManualDamage * 2.2f:0} · 不额外耗氮",
            RigId.Siphon => $"当前主炮单次最多返还 {MainTractor.TractorManualEnergyCost * .8f:0.#} 氮",
            RigId.Echo => $"尾车跟随{gun}的手动瞄点",
            RigId.BloodCell => $"车头满盾可供 {Mathf.FloorToInt(MainTractor.MaxShield / 12)} 发 · 逆流护盾可补给",
            RigId.Afterburn or RigId.Flashover => Run.Has(RigId.Flashover) || Run.Has(RigId.Afterburn)
                ? "急转与冲刺可配合熔渣绞盘" : rear,
            RigId.Pendulum => CarriageCount == 0 ? "需加挂车厢 · 推荐锯刃车厢" : rear,
            RigId.Rearguard => CarriageCount == 0 ? "需加挂车厢" : rear,
            RigId.Distributor => $"已装 {Units.FindAll(u => u.HasActiveGenerator).Count} 台发电机 · 放在中段可兼顾两侧",
            RigId.Rectifier => $"当前余电可换取 +{Mathf.Clamp(PowerSurplus, 0, 12) * 8}% 自动伤害",
            RigId.Crossfeed => CarriageCount == 0 ? "需要后车供盾" : $"尾厢满盾可调出 {Tail.MaxShield * .5f:0} 盾",
            RigId.Blackout => PowerSurplus < (Run.Has(id) ? 0 : 4) ? "当前配装可触发欠电" : "需增加耗电或减少发电",
            RigId.Sprint => CarriageCount <= 2 ? "当前编队满足条件" : $"需减少 {CarriageCount - 2} 节车厢",
            RigId.LongHaul => CarriageCount >= 3 ? $"满编出发射速 +{CarriageCount * 7}% · 车头承伤 −{CarriageCount * 6}%" : $"还差 {3 - CarriageCount} 节触发护航",
            RigId.Freight or RigId.Ballast => $"当前载重 {TotalConvoyWeight} / {TowCapacity} · 配重与运单可叠加",
            RigId.Escort => CarriageCount >= 3 ? "保护所有车厢 · 建议带维修中继" : "出发前至少挂接三厢",
            RigId.Reserve => $"现在{(Run.Has(id) ? "出发" : "买下就走")}可获利息 {Math.Clamp((Scrap - (Run.Has(id) ? 0 : RigCatalog.Get(id).Price)) / 5, 0, 20)}",
            RigId.Broker => "锁住好货再刷新 · 免费次数不跨站",
            RigId.Bullbar or RigId.Scrapper => "配合锯刃甩尾与氮气冲撞",
            RigId.Battery => $"当前供电 {TotalPowerOutput} · 耗电 {TotalPowerDemand}",
            RigId.ColdShot => "配合机枪与转管机炮频繁触发",
            RigId.Ceramic => "护盾也受保护 · 可配合断后指令",
            _ => $"当前巡航回氮 {GameConfig.NitroRegenPerSec + GlobalPowerNitroRegenBonus:0.#}/秒"
        };
    }
}
