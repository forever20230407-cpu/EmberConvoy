using System;
using System.Collections.Generic;
using ConvoyArena.Data;
using ConvoyArena.Enemies;
using Godot;

namespace ConvoyArena.Convoy;

/// <summary>归属车队的局内清单。只有实际出发和结算会改变合约、补给的生命周期。</summary>
public sealed class RunLoadout
{
    private readonly HashSet<RigId> _ids = new();
    private readonly List<RigDef> _owned = new();
    public IReadOnlyList<RigDef> Owned => _owned;
    public bool Has(RigId id) => _ids.Contains(id);

    public bool Charged { get; set; }
    public int ManualShots { get; set; }
    public int RamBounty { get; set; }
    public float BoostTime { get; internal set; }
    public float TransferTime { get; internal set; }
    public int Interest { get; private set; }
    public int Salvaged { get; private set; }
    public int SalvageLimit { get; private set; }
    public const int FactoryLimit = 32;
    public int Fabricated { get; private set; }
    public int Earnings { get; private set; }
    public bool InWave { get; private set; }

    internal bool Install(RigDef rig)
    {
        if (!_ids.Add(rig.Id)) return false;
        _owned.Add(rig);
        return true;
    }

    internal void Reset()
    {
        _ids.Clear();
        _owned.Clear();
        InWave = false;
        Interest = Earnings = SalvageLimit = 0;
        ResetCounters();
    }

    internal void CopyShoppingList(RunLoadout source)
    {
        Reset();
        foreach (var rig in source.Owned) Install(rig);
    }

    private void ResetCounters()
    {
        Charged = false;
        ManualShots = RamBounty = Salvaged = Fabricated = 0;
        BoostTime = TransferTime = 0f;
    }

    internal void Depart(int wave, int scrap)
    {
        ResetCounters();
        InWave = true;
        Interest = Has(RigId.Reserve) ? Math.Min(20, scrap / 5) : 0;
        SalvageLimit = 36 + Math.Min(36, wave * 4);
    }

    // 与首领战利品、合约、撞杀赏金分账。数量随波次增长，避免无尽模式高密度掉落挤满对象池。
    public int RollSalvage(EnemyEntity enemy)
    {
        if (!InWave || Salvaged >= SalvageLimit || GD.Randf() > enemy.Spec.ScrapDropChance) return 0;
        int value = Math.Min(SalvageLimit - Salvaged, enemy.Spec.ScrapDrop);
        Salvaged += value;
        return value;
    }

    internal int Produce(int amount)
    {
        if (!InWave) return 0;
        int value = Math.Min(FactoryLimit - Fabricated, amount);
        Fabricated += value;
        return value;
    }

    internal (int Income, string Note) Settle(bool delivered)
    {
        if (!InWave) return (0, "");
        InWave = false;
        int payout = Interest;
        var lines = new List<string>();
        if (Has(RigId.Reserve)) lines.Add($"利息 +{Interest}");
        if (Has(RigId.Freight))
        {
            payout += 48;
            lines.Add("运费 +48");
        }
        if (Has(RigId.Escort))
        {
            if (delivered) payout += 54;
            lines.Add(delivered ? "押运 +54" : "押金没收");
        }
        Earnings += payout + RamBounty + Fabricated;
        for (int i = _owned.Count - 1; i >= 0; --i)
        {
            if (!_owned[i].Temporary) continue;
            _ids.Remove(_owned[i].Id);
            _owned.RemoveAt(i);
        }
        Interest = 0;
        return (payout, string.Join("  ", lines));
    }
}
