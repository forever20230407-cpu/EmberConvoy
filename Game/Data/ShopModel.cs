using System;
using System.Collections.Generic;
using System.Linq;
using ConvoyArena.Convoy;
using Godot;

namespace ConvoyArena.Data;

/// <summary>
/// 商店货架商品分类。
/// </summary>
public enum ShopOfferKind
{
    TractorPart = 0,
    CarriageHull = 1,
    MountModule = 2,
    Rig = 3
}

/// <summary>
/// 装备走阶级与词条，车队改装按定义唯一购买。
/// </summary>
public sealed class ShopOffer
{
    public required ShopOfferKind Kind { get; init; }
    public TractorPartDef? TractorPart { get; init; }
    public CarriageHullDef? CarriageHull { get; init; }
    public MountModuleDef? MountModule { get; init; }
    public RigDef? Rig { get; init; }
    public static ShopOffer ForRig(RigDef rig) => new() { Kind = ShopOfferKind.Rig, Rig = rig, Price = rig.Price };

    public int Tier { get; init; } = 1;
    public PartAffix Affix { get; init; } = PartAffix.None;
    public int Price { get; init; }
    public bool Sold { get; set; }
    public bool Locked { get; set; }
    public bool Ordered { get; internal set; }

    public string DefId => Kind switch
    {
        ShopOfferKind.Rig => $"rig_{Rig!.Id}",
        ShopOfferKind.TractorPart => TractorPart!.Id,
        ShopOfferKind.CarriageHull => CarriageHull!.Id,
        _ => MountModule!.Id
    };

    public FusionTargetKind FusionKind => Kind switch
    {
        ShopOfferKind.Rig => throw new InvalidOperationException("车队改装不能合成"),
        ShopOfferKind.TractorPart => FusionTargetKind.TractorPart,
        ShopOfferKind.CarriageHull => FusionTargetKind.CarriageHull,
        _ => FusionTargetKind.MountModule
    };

    public string DisplayName => Kind switch
    {
        ShopOfferKind.Rig => Rig!.Name,
        ShopOfferKind.TractorPart => TractorPart!.DisplayName,
        ShopOfferKind.CarriageHull => CarriageHull!.DisplayName,
        _ => MountModule!.DisplayName
    };

    public string FullDisplayName
    {
        get
        {
            string tag = PartScaling.GetAffixTag(Affix);
            return tag.Length > 0 ? $"{tag}·{DisplayName}" : DisplayName;
        }
    }

    public string VisualAssetKey => Kind switch
    {
        ShopOfferKind.Rig => DefId,
        ShopOfferKind.TractorPart => TractorPart!.VisualAssetKey,
        ShopOfferKind.CarriageHull => CarriageHull!.VisualAssetKey,
        _ => MountModule!.VisualTurretAssetKey
    };
}

/// <summary>
/// 先按车队状态选出一批货，再随机分配到未锁定位置。所有格子共用同一个候选池。
/// </summary>
public sealed class ShopModel
{
    public ShopOffer[] Offers { get; } = new ShopOffer[GameConfig.ShopSlotCount];
    public int RerollCountThisVisit { get; private set; }
    public int CurrentWaveNumber { get; private set; } = 1;
    public string VisitNote { get; private set; } = "";
    private ConvoyController? _fleet;
    private int _paidRolls;
    private int _bonusRolls;
    public int FreeRerolls => _bonusRolls + (_fleet?.Run.Has(RigId.Broker) == true ? 1 : 0)
        - (RerollCountThisVisit - _paidRolls);
    public int CurrentRerollCost => FreeRerolls > 0 ? 0 : GameConfig.BaseRerollCost + _paidRolls * GameConfig.RerollCostStep;
    public bool AllLocked => Offers.All(o => o is { Sold: false, Locked: true });
    public const int OrderFee = 6;
    public ShopOffer? Order { get; private set; }

    public bool CanOrder(FusionTargetKind kind, string defId, int tier, out string reason)
    {
        reason = "";
        if (Order != null) reason = "本站已委托寻件";
        else if (tier is < 1 or >= 3) reason = "最高阶无需寻件";
        else if (_fleet == null || _fleet.CountOwnedItems(kind, defId, tier) <= 0) reason = "请先选中已有装备";
        else if (AllLocked) reason = "请解锁一个空位收货";
        else if (_fleet.Scrap < OrderFee) reason = $"寻件还差 {OrderFee - _fleet.Scrap} 废铁";
        return reason.Length == 0;
    }

    public bool TryOrder(FusionTargetKind kind, string defId, int tier, out string reason)
    {
        if (!CanOrder(kind, defId, tier, out reason)) return false;
        Order = kind switch
        {
            FusionTargetKind.TractorPart => BuildTractorPartOffer(PartCatalog.GetTractorPart(defId), tier, PartAffix.None),
            FusionTargetKind.CarriageHull => BuildCarriageHullOffer(PartCatalog.GetCarriageHull(defId), tier, PartAffix.None),
            _ => BuildMountModuleOffer(PartCatalog.GetMountModule(defId), tier, PartAffix.None)
        };
        Order.Ordered = true;
        _fleet!.Scrap -= OrderFee;
        return true;
    }

    public void OpenForWave(int waveNumber, ConvoyController fleet, string receipts = "", bool bossCleared = false)
    {
        _fleet = fleet;
        CurrentWaveNumber = Math.Max(1, waveNumber);
        RerollCountThisVisit = _paidRolls = 0;
        _bonusRolls = bossCleared ? 2 : 0;
        VisitNote = (bossCleared ? "首领战利品 · 免刷两次  " : "") + receipts;
        var delivery = Order;
        Order = null;
        RollOffers(respectLocks: true, delivery);
    }

    public void ResetForNewRun()
    {
        _fleet = null;
        Order = null;
        CurrentWaveNumber = 1;
        VisitNote = "";
        RerollCountThisVisit = _bonusRolls = _paidRolls = 0;
        Array.Clear(Offers);
    }

    public bool ToggleLock(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= Offers.Length || Offers[slotIndex] is not { Sold: false } offer)
            return false;
        if (Order != null && !offer.Locked && Offers.Count(o => !o.Locked || o.Sold) <= 1)
            return false;
        offer.Locked = !offer.Locked;
        return true;
    }

    public bool TryReroll(ref int scrap)
    {
        int cost = CurrentRerollCost;
        if (_fleet == null || AllLocked || scrap < cost) return false;
        scrap -= cost;
        if (cost > 0) _paidRolls++;
        RerollCountThisVisit++;
        RollOffers(respectLocks: true);
        return true;
    }

    private sealed record Candidate(ShopOffer Offer, float Weight, bool Pair = false)
    {
        public bool IsRig => Offer.Rig != null;
        public bool IsGenerator => Offer.MountModule?.Category == ModuleCategory.Generator;
        public bool IsHull => Offer.CarriageHull != null;
        public bool IsPivot => Offer.Rig is { Temporary: false } || Offer.MountModule?.Weapon is
            WeaponPattern.CinderDrum or WeaponPattern.InductionCoil;
    }

    public void RollOffers(bool respectLocks = false, ShopOffer? delivery = null)
    {
        if (_fleet is not { } fleet) return;
        var spaces = new List<int>();
        var kept = new List<ShopOffer>();
        var previous = new HashSet<string>();
        for (int i = 0; i < Offers.Length; i++)
        {
            if (respectLocks && Offers[i] is { Locked: true, Sold: false } item) kept.Add(item);
            else
            {
                spaces.Add(i);
                if (Offers[i] != null) previous.Add(Offers[i].DefId);
            }
        }
        if (spaces.Count == 0) return;
        // Fisher-Yates 只打散空位，锁货保留原实例、原价与原位。
        for (int i = spaces.Count - 1; i > 0; i--)
        {
            int j = (int)(GD.Randi() % (uint)(i + 1));
            (spaces[i], spaces[j]) = (spaces[j], spaces[i]);
        }

        if (delivery != null)
        {
            Offers[spaces[^1]] = delivery;
            spaces.RemoveAt(spaces.Count - 1);
            kept.Add(delivery);
        }
        var pool = Supply(fleet);
        pool.RemoveAll(c => kept.Exists(o => o.DefId == c.Offer.DefId));
        int cursor = 0;
        int rigCount = kept.Count(o => o.Rig != null);
        int temporaryCount = kept.Count(o => o.Rig is { Temporary: true });
        bool stockGenerator = kept.Exists(o => o.MountModule?.Category == ModuleCategory.Generator);
        bool stockHull = kept.Exists(o => o.CarriageHull != null);
        bool stockModule = kept.Exists(o => o.MountModule != null);

        void Take(Func<Candidate, bool> predicate)
        {
            if (cursor == spaces.Count) return;
            // 指数竞赛：相对权重越大越容易中选。上轮未锁的同款降低权重而非完全剔除。
            Candidate? pick = null;
            double best = double.MaxValue;
            foreach (var item in pool)
            {
                if (!predicate(item)) continue;
                float weight = item.Weight * (previous.Contains(item.Offer.DefId) ? .32f : 1f);
                double score = -Math.Log(Math.Max(1e-9, GD.Randf())) / weight;
                if (score < best) { pick = item; best = score; }
            }
            if (pick == null) return;
            Offers[spaces[cursor++]] = pick.Offer;
            pool.Remove(pick);
            if (pick.IsRig) rigCount++;
            if (pick.Offer.Rig is { Temporary: true }) temporaryCount++;
            stockGenerator |= pick.IsGenerator;
            stockHull |= pick.IsHull;
            stockModule |= pick.Offer.MountModule != null;
        }

        bool opening = RerollCountThisVisit == 0;
        bool needHull = fleet.CarriageCount < fleet.MaxCarriages && fleet.GetTotalFreeModuleSockets() == 0;
        if (!stockGenerator && fleet.IsPowerDeficit && (opening || GD.Randf() < .75f))
            Take(c => c.IsGenerator);
        if (!stockHull && needHull && (fleet.CarriageCount == 0 || opening || GD.Randf() < .58f))
            Take(c => c.IsHull);
        if (rigCount == 0 && (spaces.Count >= 3 || GD.Randf() < .38f))
            Take(c => c.IsRig && !c.Offer.Rig!.Temporary);
        if (!stockModule && (spaces.Count >= 4 || fleet.GetTotalFreeModuleSockets() > 0))
            Take(c => c.Offer.MountModule != null);
        if (GD.Randf() < (opening ? .72f : .54f))
            Take(c => c.Pair);
        if (CurrentWaveNumber == 1 && opening && rigCount < 2)
            Take(c => c.IsPivot);
        // 至少半架装备；新物资一架至多一件，避免补给挤掉长期方向。
        while (cursor < spaces.Count)
        {
            int before = cursor;
            Take(c => !c.IsRig || (rigCount < 3 && (!c.Offer.Rig!.Temporary || temporaryCount == 0)));
            // 全部满阶又满仓时可能只剩主炮，放开物资数量限制，最后允许不同阶的同款主炮。
            if (cursor == before) Take(_ => true);
            if (cursor == before) Offers[cursor++] = BuildTractorPartOffer(PartCatalog.PickRandomTractorPart(),
                PartCatalog.RollOfferTier(CurrentWaveNumber), PartCatalog.RollRandomAffix(CurrentWaveNumber));
        }
    }

    private List<Candidate> Supply(ConvoyController fleet)
    {
        int wave = CurrentWaveNumber;
        var pool = new List<Candidate>();
        void Equipment(FusionTargetKind kind, string id, float weight, Func<int, PartAffix, ShopOffer> build)
        {
            int tier = PartCatalog.RollOfferTier(wave);
            int match = fleet.CountOwnedItems(kind, id, 2) > 0 ? 2 : fleet.CountOwnedItems(kind, id, 1) > 0 ? 1 : 0;
            bool full = kind == FusionTargetKind.CarriageHull && fleet.CarriageCount == fleet.MaxCarriages ||
                kind == FusionTargetKind.MountModule && fleet.GetTotalFreeModuleSockets() == 0 &&
                fleet.SpareParts.Count == GameConfig.MaxSpareItems;
            if (full && match == 0) return;
            if (match > 0 && (full || GD.Randf() < .74f)) tier = match;
            var offer = build(tier, PartCatalog.RollRandomAffix(wave));
            bool pair = tier < 3 && fleet.CountOwnedItems(kind, id, tier) > 0;
            pool.Add(new(offer, weight * (pair ? 1.45f : 1f), pair));
        }

        foreach (var turret in PartCatalog.AllTractorParts)
            Equipment(FusionTargetKind.TractorPart, turret.Id, 1f, (t, a) => BuildTractorPartOffer(turret, t, a));
        foreach (var hull in PartCatalog.AllCarriageHulls)
            Equipment(FusionTargetKind.CarriageHull, hull.Id, .95f, (t, a) => BuildCarriageHullOffer(hull, t, a));
        foreach (var mod in PartCatalog.AllMountModules)
        {
            float weight = mod.Category == ModuleCategory.Weapon ? 1f : 1.55f;
            if (mod.Category == ModuleCategory.Generator && fleet.PowerSurplus <= 1) weight *= 1.7f;
            if (mod.Weapon == WeaponPattern.CinderDrum && fleet.Run.Has(RigId.Flashover)) weight *= 2;
            Equipment(FusionTargetKind.MountModule, mod.Id, weight, (t, a) => BuildMountModuleOffer(mod, t, a));
        }
        foreach (var rig in RigCatalog.All)
        {
            if (fleet.Run.Has(rig.Id) || rig.MinWave > wave || rig.Id == RigId.Escort && fleet.CarriageCount < 3)
                continue;
            float weight = rig.Temporary ? .72f : .52f;
            if (rig.Risky && !rig.Temporary) weight *= wave < 3 ? .65f : 1.2f;
            if (fleet.Run.Owned.Any(o => !o.Temporary && o.Family == rig.Family)) weight *= 1.55f;
            pool.Add(new(ShopOffer.ForRig(rig), weight));
        }
        return pool;
    }

    private static ShopOffer BuildTractorPartOffer(TractorPartDef def, int tier, PartAffix affix) => new()
    {
        Kind = ShopOfferKind.TractorPart,
        TractorPart = def,
        Tier = tier,
        Affix = affix,
        Price = PartScaling.GetTierBuyCost(def.BaseBuyCost, tier, affix)
    };

    private static ShopOffer BuildCarriageHullOffer(CarriageHullDef def, int tier, PartAffix affix) => new()
    {
        Kind = ShopOfferKind.CarriageHull,
        CarriageHull = def,
        Tier = tier,
        Affix = affix,
        Price = PartScaling.GetTierBuyCost(def.BaseBuyCost, tier, affix)
    };

    private static ShopOffer BuildMountModuleOffer(MountModuleDef def, int tier, PartAffix affix) => new()
    {
        Kind = ShopOfferKind.MountModule,
        MountModule = def,
        Tier = tier,
        Affix = affix,
        Price = PartScaling.GetTierBuyCost(def.BaseBuyCost, tier, affix)
    };
}
