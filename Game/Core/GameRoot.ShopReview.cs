#if DEBUG
using System.Collections.Generic;
using System.IO;
using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Core;

public partial class GameRoot
{
    private void SettleReviewShop(int frames = 72)
    {
        for (int i = 0; i < frames && _phase == GamePhase.Shop; i++)
            StepShopPresentation(ReviewDt);
    }

    // 用真实结算逻辑进店。只跳过刷怪计时，保留驾驶产生的车辙、相机位置及本局装备。
    private void ReviewClearWave()
    {
        ReviewDrive(55);
        ReviewFrameConvoy();
        _enemies.Spawner.StepAndComputeSpawnCount(0, _enemies.Spawner.RemainingTime, objectiveAlive: false);
        StepCombatSimulation(ReviewDt);
        ReviewAssert(_phase == GamePhase.Shop && _enemies.ActiveCount == 0, "enter shop");
    }

    private IEnumerable<string> ReviewShop()
    {
        Directory.CreateDirectory(_reviewDirectory);
        var viewport = GetViewport();
        viewport.NotifyMouseEntered();

        // 每次输入之后让布局与渲染线程更新，截图另等悬停和反馈动画。
        string Shot(string name, float delay = .45f)
        {
            _reviewDelay = delay;
            return name;
        }
        string Point(string kind = "", int index = 0, bool click = true)
        {
            Vector2 at = kind == "" ? new Vector2(8, 100) : _shopUi.ReviewPoint(kind, index);
            ReviewAssert(GetViewportRect().HasPoint(at), $"{kind}[{index}] outside viewport at {at}");
            viewport.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
            if (kind != "" && click)
            {
                foreach (bool down in new[] { true, false })
                    viewport.PushInput(new InputEventMouseButton
                    {
                        Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = down,
                        ButtonMask = down ? MouseButtonMask.Left : 0
                    }, true);
            }
            return "";
        }
        string Press(Key key)
        {
            viewport.PushInput(new InputEventKey { Keycode = key, Pressed = true }, true);
            viewport.PushInput(new InputEventKey { Keycode = key }, true);
            return "";
        }

        var stock = _shopModel.Offers;
        var fleet = _convoy.Units;
        var spares = _convoy.SpareParts;
        // 第一波完整跑完 30 秒，自然击杀、掉落、扫尾和结算。第二次进店才跳过战斗计时。
        Key[] route = { Key.W, Key.D, Key.S, Key.A };
        for (int leg = 0; leg < 16 && _phase == GamePhase.Combat; leg++)
        {
            Key direction = route[leg % route.Length];
            Input.ParseInputEvent(new InputEventKey { Keycode = direction, Pressed = true });
            Input.FlushBufferedEvents();
            for (int i = 0; i < 130 && _phase == GamePhase.Combat; i++)
            {
                StepCombatSimulation(ReviewDt);
                _worldElapsed += ReviewDt;
            }
            Input.ParseInputEvent(new InputEventKey { Keycode = direction, Pressed = false });
            Input.FlushBufferedEvents();
            if (leg == 12) yield return "00-combat";
        }
        ReviewAssert(_phase == GamePhase.Shop && _enemies.TotalKills > 0, "complete opening wave");
        GD.Print($"[ShopReview] first wave kills={_enemies.TotalKills} cash={_convoy.Scrap}");
        Press(Key.Space);
        Press(Key.Key1);
        ReviewAssert(!_departing && !stock[0].Sold, "input during entry");
        SettleReviewShop(31);
        yield return "00-arrival";
        SettleReviewShop();
        ReviewAssert(_shopUi.IsOpen, "show shop");
        Point();
        yield return Shot("01-short", 1.6f);
        GetWindow().Size = new Vector2I(1920, 1080);
        yield return Shot("01b-full-hd");
        GetWindow().Size = new Vector2I(1280, 720);
        yield return "";
        stock[3] = ReviewOffer("mod_coil");
        _shopUi.Refresh(_currentWave, _shopModel, _convoy);
        yield return "";
        var kept = stock[3];
        int scrap = _convoy.Scrap;
        yield return Point("Lock", 3);
        yield return Point("Reroll");
        var held = _shopUi.ReviewPoint("Buy", 0);
        viewport.PushInput(new InputEventMouseButton { Position = held, ButtonIndex = MouseButton.Left, Pressed = true }, true);
        Press(Key.R);
        viewport.PushInput(new InputEventMouseButton { Position = held, ButtonIndex = MouseButton.Left }, true);
        ReviewAssert(!stock[0].Sold, "reroll during click");
        yield return "";
        ReviewAssert(kept == stock[3] && kept.Locked && _shopModel.RerollCountThisVisit == 2 &&
            _convoy.Scrap == scrap - 2 * GameConfig.BaseRerollCost - GameConfig.RerollCostStep, "lock / reroll");

        // 固定不同类别与长词缀，测试同一批货从预览到缺钱、售出、上车和换回。
        stock[0] = ReviewOffer("turret_rail_laser", 2, PartAffix.Lightweight);
        stock[1] = ReviewOffer("hull_aegis_relay", 2, PartAffix.Lightweight);
        stock[2] = ReviewOffer("mod_laser", 1, PartAffix.Overclocked);
        stock[4] = ReviewOffer(PartCatalog.DefaultStarterModuleId);
        stock[5] = ShopOffer.ForRig(RigCatalog.Get(RigId.Piston));
        _convoy.Scrap = 0;
        _shopUi.Refresh(_currentWave, _shopModel, _convoy);
        yield return "";
        yield return Point("Buy", 1);
        ReviewAssert(_convoy.Scrap == 0 && !stock[1].Sold && fleet.Count == 2, "insufficient scrap");
        yield return Shot("02-insufficient", .12f);
        yield return Press(Key.R);
        ReviewAssert(_convoy.Scrap == 0 && _shopModel.RerollCountThisVisit == 2, "unaffordable reroll");
        _convoy.Scrap = 240;
        _shopUi.Refresh(_currentWave, _shopModel, _convoy);
        yield return "";
        Point("Buy", 1, click: false);
        yield return Shot("03-inspect", 1.6f);
        yield return Press(Key.Key2);
        SettleReviewShop();
        Point("Buy", 2, click: false);
        yield return Shot("03b-auto-fit");
        yield return Point("Buy", 2);
        yield return Press(Key.Key1);
        SettleReviewShop();
        Point();
        ReviewAssert(stock[0].Sold && stock[1].Sold && stock[2].Sold &&
            _convoy.Scrap == 240 - stock[0].Price - stock[1].Price - stock[2].Price &&
            fleet[0].TractorTurret?.Def.Id == stock[0].DefId && fleet[2].Hull?.Def.Id == stock[1].DefId &&
            fleet[2].MountedModules[0]?.Def.Id == stock[2].DefId && _convoy.IsPowerDeficit, "buy / auto mount");
        yield return Shot("04-sold");

        yield return Point("Spare");
        yield return Point("Equip");
        ReviewAssert(fleet[0].TractorTurret?.Def.Id == PartCatalog.DefaultTurretId, "replace main turret");
        var laser = fleet[2].MountedModules[0];
        var gun = fleet[1].MountedModules[0];
        yield return Point("Socket", 2);
        yield return Point("Socket", 1);
        ReviewAssert(fleet[1].MountedModules[0] == laser && fleet[2].MountedModules[0] == gun, "swap");
        yield return Press(Key.Escape);
        yield return Point("Socket", 1);
        yield return Point("Unmount");
        ReviewAssert(spares[1].MountModule == laser && fleet[1].MountedModules[0] == null, "unmount");
        yield return Press(Key.Escape);
        yield return Point("Socket", 2);
        yield return Point("Socket", 1);
        ReviewAssert(fleet[1].MountedModules[0] == gun && fleet[2].MountedModules[0] == null, "move");
        yield return Point("Spare", 1);
        Point("Socket", 2, click: false);
        yield return Shot("05-install");
        yield return Point("Socket", 2);
        ReviewAssert(fleet[2].MountedModules[0] == laser && spares.Count == 1, "mount");
        yield return Point("Buy", 4);
        yield return Point("Fusions");
        Point("Fuse", click: false);
        yield return Shot("06-fusions");
        yield return Point("Fuse");
        ReviewAssert(gun?.Tier == 2 && spares.Count == 1, "fuse");

        yield return Press(Key.Escape);
        Point("Buy", 5, click: false);
        yield return Shot("06a-piston");
        yield return Press(Key.Key6);
        ReviewAssert(stock[5].Sold && _convoy.Run.Has(RigId.Piston), "buy rig by hotkey");
        yield return Press(Key.Tab);
        yield return Shot("06b-rigs");
        yield return Press(Key.Escape);
        yield return Point("Socket", 1);
        Point("Order", click: false);
        yield return Shot("06c-order");
        int previousCash = _convoy.Scrap;
        yield return Point("Order");
        ReviewAssert(_shopModel.Order is { Tier: 2, Ordered: true } ordered && ordered.DefId == gun!.Def.Id &&
            _convoy.Scrap == previousCash - ShopModel.OrderFee, "order equipped module");
        yield return Press(Key.Escape);
        yield return Point("Vehicle", 2);
        yield return Point("Forward");
        ReviewAssert(fleet[1].MountedModules[0] == laser, "forward");
        yield return Press(Key.Escape);
        yield return Point("Vehicle", 1);
        yield return Point("Backward");
        ReviewAssert(fleet[2].MountedModules[0] == laser, "backward");
        int expected = _convoy.Scrap + spares[0].SellPrice + laser!.SellPrice +
            fleet[2].Hull!.SellPrice + fleet[1].Hull!.SellPrice;
        yield return Point("Spare");
        yield return Point("Sell");
        yield return Point("Socket", 2);
        yield return Point("Sell");
        for (int i = 2; i > 0; i--)
        {
            yield return Point("Vehicle", i);
            yield return Point("Sell");
            SettleReviewShop();
        }
        ReviewAssert(_convoy.Scrap == expected && fleet.Count == 1 && spares[0].MountModule == gun, "sell / rescue");
        Point();
        yield return Shot("07-solo");
        Point("Depart");
        Press(Key.R);
        ReviewAssert(_departing && _shopModel.RerollCountThisVisit == 2, "input during departure");
        SettleReviewShop(7);
        yield return "07b-departing";
        SettleReviewShop();
        ReviewAssert(_phase == GamePhase.Combat && !_shopUi.IsOpen && _currentWave == 2, "depart");
        yield return Shot("08-next-wave");

        ReviewClearWave();
        SettleReviewShop();
        ReviewAssert(kept == stock[3] && kept.Locked && _shopModel.RerollCountThisVisit == 0, "next shop lock");
        ReviewAssert(_shopModel.Order == null && System.Array.Exists(stock, o => o.Ordered && o.DefId == gun!.Def.Id &&
            o.Tier == 2 && o.Affix == PartAffix.None && o.Price == PartScaling.GetTierBuyCost(gun.Def.BaseBuyCost, 2, o.Affix)),
            "delivery in free slot");
        Point();
        yield return Shot("08b-delivered");
        _convoy.Scrap = 1500;
        ReviewBuy("hull_heavy_gunship", 3);
        ReviewBuy("mod_laser", 2);
        ReviewBuy("hull_power_bus", 2);
        ReviewBuy("mod_reactor", 2);
        ReviewBuy("hull_aegis_relay");
        ReviewBuy("mod_support_relay");
        ReviewBuy("hull_saw_whip", 3);
        ReviewBuy("mod_mortar", 2);
        ReviewBuy("hull_flatbed");
        ReviewBuy("mod_gatling");
        ReviewBuy("hull_heavy_gunship", 2);
        ReviewBuy("mod_mg");
        foreach (string id in new[] { "mod_mortar", "mod_flak", "mod_generator", "mod_laser",
                                      "mod_support_relay", "mod_gatling", "mod_reactor" })
            ReviewBuy(id);
        _convoy.Scrap = 146;
        stock[0] = ReviewOffer("turret_tesla_nova", 2, PartAffix.Reinforced);
        stock[1] = ReviewOffer("hull_saw_whip", 1, PartAffix.Lightweight);
        stock[2] = ReviewOffer("mod_laser", 3, PartAffix.Efficient);
        stock[4] = ReviewOffer("mod_mg", 1, PartAffix.Overclocked);
        _shopUi.Refresh(_currentWave, _shopModel, _convoy);
        SettleReviewShop();
        Point();
        yield return Shot("09-long", 1.6f);
        yield return Point("Fusions");
        Point("Fuse", 1, click: false);
        yield return Shot("09b-options");
        yield return Press(Key.Escape);
        Point("Buy", 0, click: false);
        yield return Shot("09c-refund");
        ReviewAssert(_convoy.CarriageCount == _convoy.MaxCarriages && _convoy.IsOverweight &&
            _convoy.GetTotalFreeModuleSockets() == 0 && spares.Count == GameConfig.MaxSpareItems, "full convoy");
        yield return Point("Buy", 1);
        yield return Shot("10-full-convoy", .12f);
        yield return Point("Buy", 2);
        yield return Shot("11-full-storage", .12f);
        yield return Point("Socket", 6);
        yield return Point("Unmount");
        ReviewAssert(!stock[1].Sold && !stock[2].Sold && _convoy.Scrap == 146 &&
            fleet[6].MountedModules[0] != null && spares.Count == GameConfig.MaxSpareItems, "capacity limits");
        yield return Press(Key.Escape);
        yield return Press(Key.Key5);
        ReviewAssert(stock[4].Sold && fleet[6].MountedModules[0]?.Tier == 2, "full storage auto fuse");

        GetWindow().Size = new Vector2I(1024, 768);
        yield return "";
        SettleReviewShop();
        yield return "";
        yield return Point("Spare", 7);
        Point("Socket", 6, click: false);
        yield return Shot("12-narrow");
        var reactor = spares[7].MountModule;
        yield return Point("Socket", 6);
        ReviewAssert(fleet[6].MountedModules[0] == reactor, "resized socket alignment");
        GetWindow().Size = new Vector2I(1600, 720);
        yield return "";
        SettleReviewShop();
        yield return Press(Key.Escape);
        yield return Point("Vehicle", 1);
        yield return Shot("13-wide");
        Point("Sell", click: false);
        yield return Shot("13b-recycle");
        GD.Seed(0xEC07);
        var previousOrder = fleet.ConvertAll(unit => (unit.Id, unit.IsMainTractor ? null : unit.MountedModules[0]));
        yield return Point("Random");
        bool reordered = false;
        for (int i = 1; i < fleet.Count; i++) reordered |= (fleet[i].Id, fleet[i].MountedModules[0]) != previousOrder[i];
        ReviewAssert(reordered && fleet.Count == 7 && spares.Count == GameConfig.MaxSpareItems &&
            _convoy.GetTotalFreeModuleSockets() == 0, "random assembly");
        SettleReviewShop();
        Point();
        yield return Shot("14-random");

        // 仓满时更换主炮与拆车都会折现，按被替换的真实实例核账，再用空位接回车厢。
        expected = _convoy.Scrap - stock[0].Price + fleet[0].TractorTurret!.SellPrice;
        yield return Point("Buy", 0);
        ReviewAssert(_convoy.Scrap == expected && fleet[0].TractorTurret?.Def.Id == stock[0].DefId &&
            spares.Count == GameConfig.MaxSpareItems, "full storage turret refund");
        expected += fleet[1].Hull!.SellPrice + fleet[1].MountedModules[0]!.SellPrice;
        yield return Point("Vehicle", 1);
        yield return Point("Sell");
        ReviewAssert(_convoy.Scrap == expected && fleet.Count == 6 &&
            spares.Count == GameConfig.MaxSpareItems, "full storage module refund");
        yield return Point("Buy", 1);
        yield return Point("Buy", 3);
        ReviewAssert(fleet.Count == 7 && fleet[6].MountedModules[0]?.Def.Id == kept.DefId &&
            kept.Sold && !kept.Locked, "immediate refit and buy locked stock");
        SettleReviewShop();
        ReviewHeldDeparture();
        yield return Shot("15-departed");
        foreach (var frame in ReviewRigScenes()) yield return frame;
    }

    // PushInput 只触发控件逻辑。跨阶段长按还要覆盖战斗循环读取的 Input 全局状态。
    private void ReviewHeldDeparture()
    {
        static void Hold(bool down)
        {
            Input.ParseInputEvent(new InputEventKey { Keycode = Key.W, Pressed = down });
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down });
            Input.ParseInputEvent(new InputEventKey { Keycode = Key.Space, Pressed = down });
            Input.FlushBufferedEvents();
        }
        try
        {
            Hold(true);
            SettleReviewShop();
            ReviewAssert(_phase == GamePhase.Combat && _currentWave == 3 && !_shopUi.IsOpen &&
                Input.IsMouseButtonPressed(MouseButton.Left) && Input.IsKeyPressed(Key.W) &&
                Input.IsKeyPressed(Key.Space), "held departure");
            float angle = _convoy.Units[0].Angle;
            for (int i = 0; i < 10; i++) StepCombatSimulation(ReviewDt);
            ReviewAssert(!_manualAttackQueued && !_convoy.IsNitroActive && _combat.ManualAttackCooldownRatio == 0f &&
                Mathf.IsEqualApprox(angle, _convoy.Units[0].Angle), "shop input leaked into combat");
            Hold(false);
            StepCombatSimulation(ReviewDt);
            Hold(true);
            StepCombatSimulation(ReviewDt);
            ReviewAssert(_convoy.IsNitroActive && _combat.ManualAttackCooldownRatio > 0f &&
                !Mathf.IsEqualApprox(angle, _convoy.Units[0].Angle), "combat input after release");
        }
        finally { Hold(false); }
    }
}
#endif
