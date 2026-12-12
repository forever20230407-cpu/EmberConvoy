using System.Collections.Generic;
using Godot;
using ConvoyArena.Convoy;
using ConvoyArena.Data;

namespace ConvoyArena.UI;

public partial class ShopOverlay
{
    private sealed record Part(int Id, string Name, int Tier, string Asset, int Sell, ShopSpecs Specs, bool Hull = false)
    {
        public static Part From(TractorPartInstance p, ConvoyUnit? unit = null) =>
            new(p.InstanceId, p.Def.DisplayName, p.Tier, p.Def.VisualAssetKey, p.SellPrice, ShopSpecs.From(p, unit));
        public static Part From(CarriageHullInstance h, ConvoyUnit unit) =>
            new(h.InstanceId, h.Def.DisplayName, h.Tier, h.Def.VisualAssetKey, h.SellPrice, ShopSpecs.From(h, unit), Hull: true);
        public static Part From(MountModuleInstance m, ConvoyUnit? unit = null, bool flashover = false) =>
            new(m.InstanceId, m.Def.DisplayName, m.Tier, m.Def.VisualTurretAssetKey, m.SellPrice, ShopSpecs.From(m, unit, flashover));
    }

    private Dictionary<Target, Part> _parts = new();
    private readonly Dictionary<Target, float> _pulses = new();
    private readonly ConvoyController _preview = new();
    private (Target Hot, Target Selection)? _lastPlan;
    private Part? _fittedPart;
    private Target _inspected;
    private Target _destination;
    private string _route = "";
    private string _consequence = "";
    private (string From, string To)? _reorder;
    private bool _warning;
    private bool _blocked;
    private int _salePrice;
    private readonly bool[] _pair = new bool[GameConfig.ShopSlotCount];
    private readonly string[] _unavailable = new string[GameConfig.ShopSlotCount];
    private float _orderFlashUntil;

    // 寻件只看实际点选的实例。备件悬停时可能预览二合一，不能把预览的高阶件下单。
    private (Part Part, FusionTargetKind Kind, string Id, int BaseCost)? SelectedOrder()
    {
        if (!_parts.TryGetValue(_selected, out var item)) return null;
        if (HeldModule is { } m)
            return (item, FusionTargetKind.MountModule, m.Def.Id, m.Def.BaseBuyCost);
        if (_selected.Kind == Hit.Vehicle && _fleet.Units[_selected.Index].Hull is { } hull)
            return (item, FusionTargetKind.CarriageHull, hull.Def.Id, hull.Def.BaseBuyCost);
        var gun = HoldingGun ? _fleet.SpareParts[_selected.Index].TractorPart! : _fleet.MainTractor!.TractorTurret!;
        return (item, FusionTargetKind.TractorPart, gun.Def.Id, gun.Def.BaseBuyCost);
    }

    // 只在数据改变时重新计算规格。重排后按实例跟踪选择，避免指向顶替原索引的另一件装备。
    private void RefreshParts()
    {
        var before = _parts;
        _parts = new();
        _rigHints.Clear();
        for (int i = 0; i < _shop.Offers.Length; i++)
        {
            var o = _shop.Offers[i];
            _fleet.CanBuyOffer(o, out _unavailable[i]);
            _pair[i] = o.Rig == null && o.Tier < 3 && _fleet.CountOwnedItems(o.FusionKind, o.DefId, o.Tier) > 0;
            if (o.Rig == null)
                _parts[new(Hit.Buy, i)] = new(0, o.DisplayName, o.Tier, o.VisualAssetKey, 0, ShopSpecs.From(o), o.Kind == ShopOfferKind.CarriageHull);
        }
        for (int i = 0; i < _fleet.Units.Count; i++)
        {
            var u = _fleet.Units[i];
            _parts[new(Hit.Vehicle, i)] = i == 0 ? Part.From(u.TractorTurret!, u) : Part.From(u.Hull!, u);
            for (int s = 0; s < u.MountedModules.Length; s++)
                if (u.MountedModules[s] is { } m) _parts[new(Hit.Socket, i, s)] = Part.From(m, u, _fleet.Run.Has(RigId.Flashover));
        }
        for (int i = 0; i < _fleet.SpareParts.Count; i++)
        {
            var spare = _fleet.SpareParts[i];
            _parts[new(Hit.Spare, i)] = spare.TractorPart is { } t ? Part.From(t) : Part.From(spare.MountModule!);
        }

        before.TryGetValue(_selected, out var selected);
        _selected = default;
        foreach (var (key, part) in _parts)
        {
            if (key.Kind == Hit.Buy) continue;
            if (key.Kind == Hit.Vehicle && part.Id == selected?.Id && selected.Tier == part.Tier)
                _selected = key;
            if (key.Kind != Hit.Vehicle && before.TryGetValue(key, out var same) &&
                part.Id == selected?.Id && same.Id == part.Id && same.Tier == part.Tier)
                _selected = key;
            if (before.Count > 0 && (!before.TryGetValue(key, out var old) || old.Id != part.Id || old.Tier != part.Tier))
                _pulses[key] = _elapsed;
        }
        if (before.Count == 0) _pulses.Clear();
        if (_selected == default) _preferredId = -1;
    }

    private float Pulse(Target target) => _pulses.TryGetValue(target, out float t)
        ? 1f - Mathf.SmoothStep(0, .64f, _elapsed - t) : 0;

    private void UpdateInspection()
    {
        if (_lastPlan == (_hot, _selected)) return;
        _lastPlan = (_hot, _selected);
        _fittedPart = null;
        _destination = _inspected = default;
        _route = _consequence = "";
        _reorder = null;
        _warning = _blocked = false;
        if (_viewingRigs || _hot.Kind == Hit.Order) return;
        if (_choosingFusion)
        {
            int candidate = _hot.Kind == Hit.Fuse ? _hot.Index : 0;
            if (candidate < _fusions.Count) PreviewFusion(_fusions[candidate]);
            return;
        }
        if (_hot.Kind is Hit.Buy or Hit.Lock or Hit.Browse && !_shop.Offers[_hot.Index].Sold)
        {
            _inspected = new(Hit.Buy, _hot.Index);
            PreviewPurchase(_shop.Offers[_hot.Index]);
            return;
        }
        _inspected = _selected != default ? _selected : _hot;
        if (!_parts.TryGetValue(_inspected, out var item)) return;

        _salePrice = item.Sell;
        int i = _inspected.Index;
        if (_inspected.Kind == Hit.Vehicle && i > 0)
        {
            _preview.CopyLoadoutFrom(_fleet);
            _preview.TrySellCarriage(i, out _salePrice, out _, out int saved);
            if (_hot.Kind is Hit.Forward or Hit.Backward)
            {
                int step = _hot.Kind == Hit.Forward ? -1 : 1;
                _preview.CopyLoadoutFrom(_fleet);
                if (_preview.TryMoveCarriage(i, step))
                {
                    _destination = new(Hit.Vehicle, i + step);
                    _route = $"移至 {i + step:00} 号车位";
                    _reorder = (FormationStats(_fleet.Units[i]), FormationStats(_preview.Units[i + step]));
                }
                return;
            }
            int recycled = _fleet.Units[i].MountedCount - saved;
            if (recycled > 0) _route = $"含 {recycled} 件模块折现";
            else if (saved > 0) _route = $"出售后 {saved} 件入库";
            if (_hot.Kind == Hit.Sell) PreviewCosts();
        }
        if (_selected == default) return;
        if (_hot.Kind is Hit.Sell or Hit.Unmount)
        {
            if (_selected.Kind == Hit.Socket)
            {
                _preview.CopyLoadoutFrom(_fleet);
                bool ok = _hot.Kind == Hit.Sell
                    ? _preview.TrySellMountedModule(i, _selected.Socket, out _, out _)
                    : _preview.TryUnmountModuleToSpare(i, _selected.Socket, out _);
                if (ok)
                {
                    _route = _hot.Kind == Hit.Sell ? "出售后" : "卸下后";
                    PreviewCosts();
                }
                else _route = "备件库已满";
            }
            return;
        }
        if (HoldingGun)
        {
            _preview.CopyLoadoutFrom(_fleet);
            _preview.TryEquipSpareTractorPart(i, out _, out bool fused);
            _route = fused ? $"合成主炮 T{item.Tier + 1}" : "主炮互换";
            _destination = new(Hit.Vehicle);
            ReadFittedPart();
            PreviewCosts();
        }
        else if (HeldModule != null)
        {
            if (_hot.Kind == Hit.Socket && _hot != _selected)
                PreviewMove(_hot);
            else if (_fleet.CarriageCount == 0)
                _route = "需先加挂车厢";
            else
                _route = _selected.Kind == Hit.Spare ? "选择装载位安装或替换" : "点选目标位";
        }
    }

    private static string FormationStats(ConvoyUnit u)
    {
        float damage = u.BuffDamageMul;
        if (u.MountedModules.Length > 0 && u.MountedModules[0] is { } module && module.Def.Category == ModuleCategory.Weapon)
        {
            damage *= u.CarriageWeaponDamageMul;
            if (module.Def.Weapon == WeaponPattern.CinderDrum && u.IsTail) damage *= 1.6f;
        }
        return $"射速 ×{u.BuffFireRateMul:0.##}  自动 ×{damage:0.##}  撞击 {u.RamDamage * u.BuffRamMul:0}  回盾 {u.ShieldRegenPerSec + u.BuffShieldRegenBonus:0.#}  承伤 {u.IncomingDamageMul:0%}";
    }

    private void PreviewMove(Target dst)
    {
        var src = _selected;
        _preview.CopyLoadoutFrom(_fleet);
        bool occupied = _fleet.Units[dst.Index].MountedModules[dst.Socket] != null;
        bool fused;
        if (src.Kind == Hit.Spare)
            _preview.TryMountSpareModule(src.Index, dst.Index, dst.Socket, out _, out fused);
        else
            _preview.TryMoveOrSwapMountedModule(src.Index, src.Socket, dst.Index, dst.Socket, out _, out fused);
        _destination = dst;
        ReadFittedPart();
        string op = fused ? $"合成 T{HeldModule!.Tier + 1}" : occupied ? "互换" : "安装";
        _route = $"{op} → {dst.Index:00} 号";
        PreviewCosts();
    }

    private void PreviewPurchase(ShopOffer offer)
    {
        _preview.CopyLoadoutFrom(_fleet);
        if (!_preview.TryBuyOffer(offer, Preferred, out string reason, out bool fused))
        {
            _blocked = true;
            _route = reason == "废铁不足" ? $"还差 {offer.Price - _fleet.Scrap} 废铁" : reason;
            return;
        }
        if (offer.Rig != null)
        {
            _route = $"购后剩余 {_preview.Scrap} 废铁";
            if (_preview.PowerSurplus != _fleet.PowerSurplus || _preview.TotalConvoyWeight != _fleet.TotalConvoyWeight ||
                _preview.TowCapacity != _fleet.TowCapacity)
                PreviewCosts();
            return;
        }
        if (offer.Kind == ShopOfferKind.TractorPart)
        {
            _destination = new(Hit.Vehicle);
            int refund = _preview.Scrap - _fleet.Scrap + offer.Price;
            _route = fused ? $"主炮合成 T{offer.Tier + 1}" :
                refund > 0 ? $"更换主炮 · 旧炮回收 +{refund}" : "更换主炮 · 旧炮入库";
        }
        else if (offer.Kind == ShopOfferKind.CarriageHull && !fused)
        {
            _route = $"挂接车尾 · {_preview.CarriageCount}/{_fleet.MaxCarriages} 节";
        }
        else
        {
            _destination = FindUpgradeOrMount();
            _route = _destination.Kind == Hit.Spare ? "送入备件库" : $"装入 {_destination.Index:00} 号车厢";
            if (fused)
            {
                string at = _destination.Kind == Hit.Spare ? "备件库" : $"{_destination.Index:00} 号车厢";
                _route = $"{at} · 直接合成 T{offer.Tier + 1}";
            }
        }
        if (fused || _destination.Kind is Hit.Socket or Hit.Vehicle) ReadFittedPart();
        PreviewCosts();
    }

    private void PreviewFusion(FusionCandidate candidate)
    {
        _preview.CopyLoadoutFrom(_fleet);
        if (!_preview.TryFuse(candidate.Kind, candidate.DefId, candidate.FromTier, out _)) return;
        _destination = FindUpgradeOrMount();
        _inspected = _destination;
        ReadFittedPart();
        int i = _destination.Index;
        _route = _destination.Kind == Hit.Spare ? "合成后留在备件库" : i == 0 ? "主炮升阶" : $"{i:00} 号车厢升阶";
        if (_destination.Kind == Hit.Socket) _route = $"{i:00} 号车厢 · 模块升阶";
        if (_preview.Scrap > _fleet.Scrap) _route += $" · 溢出回收 +{_preview.Scrap - _fleet.Scrap}";
        PreviewCosts();
    }

    private void ReadFittedPart()
    {
        int i = _destination.Index;
        _fittedPart = _destination.Kind switch
        {
            Hit.Vehicle when i == 0 => Part.From(_preview.Units[i].TractorTurret!, _preview.Units[i]),
            Hit.Vehicle => Part.From(_preview.Units[i].Hull!, _preview.Units[i]),
            Hit.Socket => Part.From(_preview.Units[i].MountedModules[_destination.Socket]!, _preview.Units[i], _preview.Run.Has(RigId.Flashover)),
            Hit.Spare => _preview.SpareParts[i].TractorPart is { } gun ? Part.From(gun) : Part.From(_preview.SpareParts[i].MountModule!),
            _ => null
        };
    }

    private Target FindUpgradeOrMount()
    {
        for (int i = 0; i < _preview.Units.Count; i++)
        {
            var after = _preview.Units[i];
            var before = _fleet.Units[i];
            if (after.Hull?.Tier > before.Hull?.Tier || after.TractorTurret?.Tier > before.TractorTurret?.Tier)
                return new(Hit.Vehicle, i);
            for (int j = 0; j < after.MountedModules.Length; j++)
                if ((after.MountedModules[j]?.Tier ?? 0) > (before.MountedModules[j]?.Tier ?? 0))
                    return new(Hit.Socket, i, j);
        }
        for (int i = 0; i < _preview.SpareParts.Count; i++)
            if (i >= _fleet.SpareParts.Count || _preview.SpareParts[i].Tier > _fleet.SpareParts[i].Tier)
                return new(Hit.Spare, i);
        return default;
    }

    private void PreviewCosts()
    {
        if (_destination.Kind == Hit.Spare)
        {
            _consequence = $"备件 {_preview.SpareParts.Count}/{GameConfig.MaxSpareItems}";
            return;
        }
        string energy = _preview.IsPowerDeficit ? $"欠电 {-_preview.PowerSurplus}" : $"余电 {_preview.PowerSurplus}";
        string weight = _preview.IsOverweight ? "超重" : "载重";
        _warning = _preview.IsPowerDeficit || _preview.IsOverweight;
        _consequence = $"{energy}   {weight} {_preview.TotalConvoyWeight}/{_preview.TowCapacity}";
    }
}
