#if DEBUG
using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using ConvoyArena.Data;
using ConvoyArena.Enemies;
using ConvoyArena.Enemies.Boss;

namespace ConvoyArena.Core;

/// <summary>
/// 调试运行 Main.tscn 并传入 -- --art-review 或 -- --shop-review，后接输出目录的绝对路径。
/// 固定随机种子、战斗步长，用真实商店、编队、战斗与首领演出生成可对照的实机帧。
/// </summary>
public partial class GameRoot
{
    private const float ReviewDt = 1f / 60f;
    private string _reviewDirectory = "";
    private IEnumerator<string>? _reviewFrames;
    private int _reviewWait;
    private float _reviewDelay;

    private void ArtReviewStart()
    {
        string[] args = OS.GetCmdlineUserArgs();
        if (Array.IndexOf(args, "--rig-test") >= 0 || Array.IndexOf(args, "--route-test") >= 0)
        {
            GD.Seed(0xec07);
            _sfx.Muted = true;
            _camera.ShakeEnabled = false;
            try
            {
                if (Array.IndexOf(args, "--rig-test") >= 0)
                {
                    ReviewRigCombat();
                    ReviewRigSupply();
                }
                if (Array.IndexOf(args, "--route-test") >= 0) ReviewRoutes();
                GD.Print("[RigTest] PASS");
                GetTree().Quit();
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[RigTest] FAIL {ex}");
                GetTree().Quit(1);
            }
            return;
        }
        int flag = Array.IndexOf(args, "--shop-review");
        bool shopOnly = flag >= 0;
        if (!shopOnly) flag = Array.IndexOf(args, "--art-review");
        if (flag < 0) return;
        if (flag + 1 >= args.Length || !Path.IsPathFullyQualified(args[flag + 1]))
        {
            GD.PrintErr("[ArtReview] Expected an absolute output directory");
            GetTree().Quit(2);
            return;
        }

        GD.Seed(0xEC07);
        _reviewDirectory = args[flag + 1];
        _reviewFrames = (shopOnly ? ReviewShop() : ReviewScenes()).GetEnumerator();
        _isPaused = true; // 每张截图之间单独推进所需的模拟步，避免不同渲染帧率影响测试。
        _sfx.Muted = true;
        _camera.ShakeEnabled = false;
        GetWindow().Size = new Vector2I(1280, 720);
        UpdateSceneFadeOverlay(1f);
    }

    private void ArtReviewStep()
    {
        if (_reviewFrames == null) return;
        try
        {
            if (_reviewDelay > 0f)
            {
                _reviewDelay -= Mathf.Min(.05f, (float)GetProcessDeltaTime());
                return;
            }
            // 空步骤只等待界面布局刷新，供下一个真实点击使用。
            if (_reviewWait > 0)
            {
                if (--_reviewWait > 0) return;
                if (_reviewFrames.Current is { Length: > 0 } name)
                {
                    using Image frame = GetViewport().GetTexture().GetImage();
                    ReviewAssert(frame.GetSize() == GetWindow().Size, $"viewport {frame.GetSize()}");
                    string path = Path.Combine(_reviewDirectory, name + ".png");
                    ReviewAssert(frame.SavePng(path) == Error.Ok, $"save {path}");
                    GD.Print($"[ArtReview] {name}  size={frame.GetSize()}  zoom={_camera.CurrentZoomScalar:F2}" +
                             $"  units={_convoy.Units.Count}  enemies={_enemies.ActiveCount}  boss={_boss?.State}");
                }
            }
            if (_reviewFrames.MoveNext())
            {
                _isPaused = true;
                _camera.ForceUpdateScroll();
                _reviewWait = 4; // 等待相机、Control 布局以及渲染线程提交。
                return;
            }
            _reviewFrames.Dispose();
            _reviewFrames = null;
            GD.Print("[ArtReview] PASS");
            GetTree().Quit();
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[ArtReview] FAIL {ex}");
            _reviewFrames = null;
            GetTree().Quit(1);
        }
    }

    private static void ReviewAssert(bool condition, string context)
    {
        if (!condition) throw new InvalidOperationException(context);
    }

    private IEnumerable<string> ReviewScenes()
    {
        Directory.CreateDirectory(_reviewDirectory);
        foreach (EnemyKind kind in Enum.GetValues<EnemyKind>())
            ReviewAssert(_assets.Enemies.ContainsKey(kind), $"missing {kind}");
        ReviewAssert(_assets.BossProjectiles.Count == 4 && _assets.BossFragment != null, "boss effects");
        ReviewAssert(_assets.ScrapPile != null && _assets.ArenaFloorTile != null && _assets.OuterSandTile != null, "arena assets");
        foreach (var part in PartCatalog.AllTractorParts)
            ReviewAssert(_assets.Vehicles[part.VisualAssetKey].HasTurret, part.Id);
        foreach (var hull in PartCatalog.AllCarriageHulls)
            ReviewAssert(_assets.Vehicles.ContainsKey(hull.VisualAssetKey), hull.Id);
        foreach (var mod in PartCatalog.AllMountModules)
            ReviewAssert(_assets.Vehicles[mod.VisualTurretAssetKey].HasTurret, mod.Id);

        // 四种手动攻击均从实际主车发出，检查转角、能源消耗和冷却。双车编组保持开局镜头倍率。
        float[] bearings = { -.39f, 2.79f, .48f, -2.57f };
        for (int i = 0; i < PartCatalog.AllTractorParts.Count; i++)
        {
            StartNewRun();
            _convoy.Scrap = 80;
            if (i > 0) ReviewBuy(PartCatalog.AllTractorParts[i].Id);
            ReviewDrive(38);
            Vector2 delta = Vector2.FromAngle(bearings[i]) * 166f;
            Vector2 aim = _convoy.LeadPosition + delta;
            for (int j = 0; j < 7; j++)
                _enemies.SpawnEnemy((EnemyKind)(j % 6), aim + Vector2.FromAngle(j * 2.4f) * (10 + 7 * j));
            float fuel = _convoy.NitroFuel;
            _enemies.Update(_convoy, _arena, _decals, ReviewDt, suppressSpawning: true);
            _combat.Update(_convoy, _enemies, _arena, _decals, aim, true, true, ReviewDt);
            ReviewAssert(_convoy.NitroFuel < fuel && _combat.ManualAttackCooldownRatio > 0f, "manual attack");
            ReviewAssert(Mathf.Abs(Mathf.AngleDifference(_convoy.Units[0].TurretAngle, delta.Angle())) < .01f, "aim");
            ReviewFrameConvoy();
            yield return $"0{i + 1}-{PartCatalog.AllTractorParts[i].Id}";
        }

        StartNewRun(5);
        EnterShopAfterWave();
        SettleReviewShop();
        _convoy.Scrap = 620;
        ReviewBuy(PartCatalog.DefaultStarterHullId);
        ReviewBuy(PartCatalog.DefaultStarterModuleId);
        _shopUi.Refresh(_currentWave, _shopModel, _convoy);
        SettleReviewShop();
        _reviewDelay = 1.5f; // 等待视图中的结算数字和入场动画结束。
        yield return "05-shop-before";
        HandleShopFuse(FusionTargetKind.CarriageHull, PartCatalog.DefaultStarterHullId, 1);
        HandleShopFuse(FusionTargetKind.MountModule, PartCatalog.DefaultStarterModuleId, 1);
        ReviewBuy(PartCatalog.DefaultTurretId);
        var flatbed = _convoy.Units[1];
        ReviewAssert(flatbed.Hull?.Tier == 2 && flatbed.MountedModules[0]?.Tier == 2 &&
                     _convoy.Units[0].TractorTurret?.Tier == 2, "hull / module / tractor fusion");
        _shopUi.Refresh(_currentWave, _shopModel, _convoy);
        SettleReviewShop();
        _reviewDelay = .7f;
        yield return "06-shop-fused";

        ReviewBuy("hull_heavy_gunship", 3);
        ReviewBuy("mod_laser", 3);
        ReviewBuy("hull_power_bus", 2);
        ReviewBuy("mod_reactor", 2);
        ReviewBuy("hull_aegis_relay");
        ReviewBuy("mod_support_relay");
        ReviewBuy("hull_saw_whip", 3);
        ReviewBuy("mod_mortar", 2);
        ReviewBuy("mod_generator");
        ReviewBuy("mod_flak");
        ReviewBuy("mod_gatling");
        ReviewAssert(_convoy.Units.Count == 6 && _convoy.GetTotalFreeModuleSockets() == 0, "convoy loadout");
        _shopUi.Refresh(_currentWave, _shopModel, _convoy);
        SettleReviewShop();
        _reviewDelay = .7f;
        yield return "07-shop-mixed";
        HandleNextWaveClicked();
        SettleReviewShop();
        ReviewDrive(133);
        ReviewFrameConvoy();
        yield return "08-convoy";

        // 固定椭圆分布覆盖同屏压力场景。随后使用正常敌群寻路、炮塔索敌和碰撞处理。
        Vector2 center = _convoy.GetConvoyCentroid();
        for (int i = 0; i < 156; i++)
        {
            float a = i * 2.39996f;
            float r = Mathf.Sqrt((i + 11f) / 167f);
            Vector2 pos = center + new Vector2(408f * Mathf.Cos(a), 217f * Mathf.Sin(a)) * r;
            _convoy.FindNearestAlive(pos, out float distSq);
            if (distSq < 68f * 68f) pos.Y += pos.Y < center.Y ? -85f : 85f;
            EnemyKind kind = WaveConfig.PickEnemyKind(9, GD.Randf());
            ReviewAssert(_enemies.SpawnEnemy(kind, pos), "enemy pool");
        }
        ulong start = Time.GetTicksUsec();
        ReviewSimulate(24);
        GD.Print($"[ArtReview] 156 spawned, 24 CPU simulation steps {(Time.GetTicksUsec()-start)/1000f:F2} ms");
        ReviewAssert(_enemies.ActiveCount > 100, "crowd");
        ReviewFrameConvoy();
        yield return "09-crowd";

        // 转用备件库里的三种短程模块。保证首领有时间展开弹幕，并实测模块换装及渲染。
        ReviewSwap(0, 3, "mod_generator");
        ReviewSwap(1, 2, "mod_flak");
        ReviewSwap(2, 5, "mod_gatling");
        BeginWave(3);
        ReviewDrive(129);
        ReviewFrameConvoy();
        BeginBossIntro(_enemies.Spawner.CurrentWave.TimedSpawns![0]);
        while (_introTime < 1.85f && BossIntroPlaying) StepBossIntro(ReviewDt);
        BossController boss = _boss ?? throw new InvalidOperationException("boss spawn");
        yield return "10-boss-intro";
        while (BossIntroPlaying)
        {
            StepBossIntro(ReviewDt);
            if (_introTime >= IntroHealthAt) _bossHud.Present(_introTime, boss, null, ReviewDt);
        }
        ReviewSimulate(10);
        ReviewAssert(boss.Entity.IsWalking, "boss approach");
        _camera.SnapTo(_convoy.GetConvoyCentroid().Lerp(boss.Entity.Position, .5f), _camera.BaseZoom);
        yield return "11-boss-approach";
        boss.ForceSkill(SiegeSkill.SweepBarrage, _convoy, _arena, _combat);
        ReviewSimulate(46);
        ReviewAssert(boss.State == SiegeState.Telegraph, "boss telegraph");
        yield return "12-boss-warning";
        ReviewSimulate(56);
        int rounds = 0;
        foreach (var p in _combat.Projectiles)
            if (p.Active && p.IsBossRound) rounds++;
        GD.Print($"[ArtReview] boss state={boss.State} hp={boss.Entity.Hp:F1} active rounds={rounds}");
        ReviewAssert(boss.State == SiegeState.Attack && rounds >= 3, "boss barrage");
        yield return "13-boss-attack";
        _enemies.ApplyDamage(EnemySystem.BossIndex, boss.Entity.Hp);
        ReviewAssert(BossDeathPlaying, "boss death");
        for (int i = 0; i < 86; i++) StepBossDeath(ReviewDt);
        yield return "14-boss-death";
    }

    private void ReviewSwap(int spare, int unit, string expected)
    {
        bool placed = _convoy.TryMountSpareModule(spare, unit, 0, out string message, out bool fused);
        ReviewAssert(placed && !fused && _convoy.Units[unit].MountedModules[0]?.Def.Id == expected, message);
    }

    private static ShopOffer ReviewOffer(string id, int tier = 1, PartAffix affix = PartAffix.None)
    {
        int Price(int cost) => PartScaling.GetTierBuyCost(cost, tier, affix);
        if (id.StartsWith("hull_", StringComparison.Ordinal))
        {
            var hull = PartCatalog.GetCarriageHull(id);
            return new ShopOffer { Kind = ShopOfferKind.CarriageHull, Tier = tier, Affix = affix, CarriageHull = hull, Price = Price(hull.BaseBuyCost) };
        }
        if (id.StartsWith("mod_", StringComparison.Ordinal))
        {
            var mod = PartCatalog.GetMountModule(id);
            return new ShopOffer { Kind = ShopOfferKind.MountModule, Tier = tier, Affix = affix, MountModule = mod, Price = Price(mod.BaseBuyCost) };
        }
        var part = PartCatalog.GetTractorPart(id);
        return new ShopOffer { Kind = ShopOfferKind.TractorPart, Tier = tier, Affix = affix, TractorPart = part, Price = Price(part.BaseBuyCost) };
    }

    private void ReviewBuy(string id, int tier = 1)
    {
        ShopOffer offer = ReviewOffer(id, tier);
        bool bought = _convoy.TryBuyOffer(offer, -1, out string message, out _);
        ReviewAssert(bought, $"{id} {message}");
    }

    private void ReviewDrive(int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            Vector2 input = Vector2.FromAngle(-.54f + .0083f * i);
            _convoy.Update(input, false, _arena, _decals, ReviewDt);
            _combat.Update(_convoy, _enemies, _arena, _decals, _convoy.LeadPosition, false, false, ReviewDt);
            _decals.Step(ReviewDt);
        }
    }

    private void ReviewSimulate(int count)
    {
        for (int i = 0; i < count; i++)
        {
            _convoy.Update(Vector2.FromAngle(.95f), false, _arena, _decals, ReviewDt);
            _enemies.Update(_convoy, _arena, _decals, ReviewDt, suppressSpawning: true);
            _combat.Update(_convoy, _enemies, _arena, _decals, _convoy.LeadPosition, false, false, ReviewDt, _boss);
            _decals.Step(ReviewDt);
            _worldElapsed += ReviewDt;
            if (_boss != null) _bossHud.Present(_introTime, _boss, null, ReviewDt);
        }
        _hud.UpdateHud(_convoy, _enemies, ReviewDt * count);
    }

    private void ReviewFrameConvoy()
    {
        Vector2 center = _convoy.GetConvoyCentroid();
        var target = _camera.ComputeDesiredPose(_convoy.LeadPosition, center, _convoy.LeadVelocity,
            _convoy.Units.Count, _convoy.GetHighestTier(), false, _arena.HalfSize);
        _camera.SnapTo(center, target.Zoom);
        _hud.UpdateHud(_convoy, _enemies, 3f);
    }
}
#endif
