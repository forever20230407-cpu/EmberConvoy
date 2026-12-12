#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using Godot;

namespace ConvoyArena.Core;

public partial class GameRoot
{
    private IEnumerable<string> ReviewRigScenes()
    {
        GetWindow().Size = new Vector2I(1280, 720);
        yield return "";
        StartNewRun(4);
        EnterShopAfterWave();
        SettleReviewShop();
        _convoy.Scrap = 2500;
        ReviewBuy("hull_power_bus", 2);
        ReviewBuy("mod_generator");
        ReviewBuy("hull_heavy_gunship", 2);
        ReviewBuy("mod_coil", 2);
        ReviewBuy("hull_saw_whip", 2);
        ReviewBuy("mod_cinder", 2);
        void Fit(RigId id) => ReviewAssert(_convoy.TryBuyOffer(ShopOffer.ForRig(RigCatalog.Get(id)), -1,
            out _, out _), $"equip {id}");
        foreach (var id in new[] { RigId.Afterburn, RigId.Piston, RigId.Echo, RigId.Rearguard,
            RigId.Distributor, RigId.BloodCell, RigId.Flashover, RigId.LongHaul, RigId.Freight })
            Fit(id);
        var stock = _shopModel.Offers;
        stock[0] = ReviewOffer("mod_coil", 2);
        stock[1] = ShopOffer.ForRig(RigCatalog.Get(RigId.Crossfeed));
        stock[2] = ReviewOffer("hull_saw_whip", 1, PartAffix.Reinforced);
        stock[3] = ReviewOffer("mod_cinder", 2);
        stock[4] = ShopOffer.ForRig(RigCatalog.Get(RigId.Surge));
        stock[5] = ShopOffer.ForRig(RigCatalog.Get(RigId.ColdShot));
        _convoy.Scrap = 73;
        _shopUi.Refresh(_currentWave, _shopModel, _convoy);
        SettleReviewShop();
        _reviewDelay = 1.6f;
        yield return "16-devices";
        void Keypress(Key key)
        {
            GetViewport().PushInput(new InputEventKey { Keycode = key, Pressed = true }, true);
            GetViewport().PushInput(new InputEventKey { Keycode = key }, true);
        }
        Keypress(Key.Tab);
        yield return "17-ledger";
        Keypress(Key.Escape);
        HandleNextWaveClicked();
        SettleReviewShop();
        GD.Seed(74);
        for (int frame = 0; frame < 84; ++frame)
        {
            if (frame == 67)
            {
                for (int i = 0; i < 32; i++)
                {
                    Vector2 center = _convoy.LeadPosition;
                    var pos = center + Vector2.FromAngle(i * 2.4f) * (110f + i * 4f);
                    _enemies.SpawnEnemy(WaveConfig.PickEnemyKind(5, GD.Randf()), pos);
                }
            }
            Vector2 input = frame < 52 ? Vector2.Right : Vector2.Down;
            _convoy.Update(input, frame >= 36, _arena, _decals, ReviewDt);
            _enemies.Update(_convoy, _arena, _decals, ReviewDt, suppressSpawning: true);
            _combat.Update(_convoy, _enemies, _arena, _decals, _convoy.LeadPosition + Vector2.Down * 140,
                false, false, ReviewDt);
            _decals.Step(ReviewDt);
            _worldElapsed += ReviewDt;
        }
        ReviewFrameConvoy();
        yield return "18-firetrail";
        SetPaused(true);
        yield return "19-pause";
        SetPaused(false);
        _convoy.Scrap = 2000;
        foreach (var rig in RigCatalog.All) if (!_convoy.Run.Has(rig.Id)) Fit(rig.Id);
        EnterGameOver();
        yield return "20-maximal-report";
        StartNewRun();
        EnterShopAfterWave();
        SettleReviewShop();
        _convoy.Scrap = 2000;
        foreach (var rig in RigCatalog.All) if (rig.Id != RigId.Escort) Fit(rig.Id);
        _shopUi.Refresh(_currentWave, _shopModel, _convoy);
        Keypress(Key.Tab);
        yield return "";
        Keypress(Key.Right);
        yield return "21-second-page";
        Keypress(Key.Right);
        yield return "22-last-page";
    }

    // --rig-test，在真实引擎中验证货源与跨阶段不变量，不依赖渲染帧。
    private void ReviewRigSupply()
    {
        GD.Seed(713);
        StartNewRun();
        EnterShopAfterWave();
        SettleReviewShop();
        var stock = _shopModel.Offers;
        var units = _convoy.Units;
        var run = _convoy.Run;
        _convoy.Scrap = 2000;
        void Buy(RigId id) => ReviewAssert(_convoy.TryBuyOffer(ShopOffer.ForRig(RigCatalog.Get(id)), -1,
            out string reason, out bool fused) && !fused, $"buy {id} {reason}");
        foreach (RigId id in Enum.GetValues<RigId>())
        {
            var (tex, region) = _assets.RigIcon(id);
            ReviewAssert(RigCatalog.Get(id).Id == id && new Rect2(Vector2.Zero, tex.GetSize()).Encloses(region), $"icon {id}");
        }
        foreach (var mod in PartCatalog.AllMountModules)
            ReviewAssert(_assets.Vehicles[mod.VisualTurretAssetKey].HasTurret, $"module {mod.Id}");

        var coverage = new int[stock.Length];
        int matches = 0, rigs = 0;
        for (int i = 0; i < 600; i++)
        {
            _shopModel.OpenForWave(i % 8 + 1, _convoy);
            for (int s = 0; s < stock.Length; ++s)
            {
                var offer = stock[s];
                coverage[s] |= 1 << (int)offer.Kind;
                if (offer.Rig != null) rigs++;
            }
            if (stock.Any(o => o.Rig == null && _convoy.CountOwnedItems(o.FusionKind, o.DefId, o.Tier) > 0)) matches++;
            ReviewAssert(stock.Any(o => o.CarriageHull != null) && stock.Any(o => o.MountModule != null) &&
                stock.Any(o => o.Rig is { Temporary: false }) && stock.Select(o => o.DefId).Distinct().Count() == stock.Length,
                "mixed supply");
        }
        GD.Print($"[RigTest] 600 shelves, {matches} with a fusion, {rigs} rigs, kinds per slot {string.Join(',', coverage)}");
        ReviewAssert(coverage.All(c => c == 15) && matches > 250, "per-position coverage / fusion access");
        int cash = 100;
        for (int i = 0; i < stock.Length; i++) _shopModel.ToggleLock(i);
        ReviewAssert(!_shopModel.TryReroll(ref cash) && cash == 100, "all locked");
        for (int i = 1; i < stock.Length; i++) _shopModel.ToggleLock(i);
        var kept = stock[0];
        Buy(RigId.Broker);
        ReviewAssert(_shopModel.TryReroll(ref cash) && cash == 100 && _shopModel.CurrentRerollCost == GameConfig.BaseRerollCost,
            "same visit broker");
        _shopModel.OpenForWave(3, _convoy, bossCleared: true);
        ReviewAssert(stock[0] == kept && _shopModel.FreeRerolls == 3, "boss reward and locked price");
        for (int i = 0; i < 4; i++) _shopModel.TryReroll(ref cash);
        ReviewAssert(cash == 100 - GameConfig.BaseRerollCost, "free refresh count");

        ReviewBuy("hull_power_bus");
        ReviewBuy("mod_generator");
        ReviewBuy("hull_flatbed");
        ReviewBuy("mod_coil");
        Buy(RigId.Rearguard);
        Buy(RigId.Distributor);
        Buy(RigId.Crossfeed);
        Buy(RigId.LongHaul);
        Buy(RigId.Freight);
        Buy(RigId.Escort);
        Buy(RigId.Battery);
        Buy(RigId.Reserve);
        Buy(RigId.Ceramic);
        var preview = new ConvoyController();
        preview.CopyLoadoutFrom(_convoy);
        var previewRig = ShopOffer.ForRig(RigCatalog.Get(RigId.Rectifier));
        ReviewAssert(preview.TryBuyOffer(previewRig, -1, out _, out _) && !run.Has(RigId.Rectifier) &&
            preview.Run.Has(RigId.Battery) && preview.TotalConvoyWeight == _convoy.TotalConvoyWeight, "isolated preview");
        int balance = _convoy.Scrap;
        ReviewAssert(!_convoy.TryBuyOffer(ShopOffer.ForRig(RigCatalog.Get(RigId.Battery)), -1, out _, out _) &&
            balance == _convoy.Scrap, "duplicate without charge");
        for (int i = 0; i < 500; i++) _convoy.RecalculatePowerAndSupportNetwork();
        ReviewAssert(units[1].BuffDamageMul == 1.4f && units[3].BuffShieldRegenBonus == 12 &&
            units[3].BuffDamageMul == 1.65f && _convoy.TotalPowerOutput == 16, "directional buffs do not accumulate");
        ReviewAssert(_convoy.TryMoveCarriage(2, 1) && units[1].BuffDamageMul == 1 && units[2].BuffDamageMul == 1.4f &&
            units[3].BuffShieldRegenBonus == 0 && units[3].IsTail, "reorder");
        ReviewBuy("mod_coil");
        ReviewAssert(_convoy.TryFuse(FusionTargetKind.MountModule, "mod_coil", 1, out _) &&
            units[2].BuffDamageMul == 1.4f, "fusion retains rig buffs");
        int weight = _convoy.TotalConvoyWeight;
        _convoy.Scrap = 77;
        SettleReviewShop(600);
        ReviewAssert(_convoy.Scrap == 77 && run.Has(RigId.Freight) && !run.InWave, "parking");
        HandleNextWaveClicked();
        SettleReviewShop();
        ReviewAssert(run.InWave && run.Interest == 15 && Mathf.IsEqualApprox(units[0].IncomingDamageMul, .6f * .82f), "depart once");
        units[0].Shield = 0;
        for (int i = 0; i < 62; i++) _convoy.Update(Vector2.Right, false, _arena, _decals, ReviewDt);
        ReviewAssert(units[0].Shield >= 15 && units[1].Shield < units[1].MaxShield, "shield relay");
        int money = _convoy.Scrap;
        EnterShopAfterWave();
        SettleReviewShop();
        ReviewAssert(_convoy.Scrap == money + WaveConfig.GetWaveClearBonus(2) + 15 + 48 + 54 &&
            !run.Has(RigId.Ceramic) && !run.Has(RigId.Escort) && run.Has(RigId.Broker) &&
            Mathf.IsEqualApprox(units[0].IncomingDamageMul, .82f) && _convoy.TotalConvoyWeight == weight - 9 &&
            _convoy.TotalPowerOutput == 10 && _convoy.SettleRunGoods().Income == 0, "settle once and expire supplies");
        Buy(RigId.Escort);
        BeginWave(4);
        units[3].Hp = 0;
        _convoy.RecalculatePowerAndSupportNetwork();
        ReviewAssert(units[2].IsTail && units[2].BuffDamageMul == 1.65f, "live tail after loss");
        ReviewAssert(_convoy.SettleRunGoods().Note.Contains("押金没收"), "failed delivery before repair");
        StartNewRun();
        ReviewAssert(run.Owned.Count == 0 && run.Earnings == 0 && _shopModel.Offers.All(o => o == null) &&
            _convoy.Scrap == GameConfig.StartingScrap, "run reset");
        GD.Print("[RigTest] supply PASS");
    }
}
#endif
