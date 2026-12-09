using System;
using Godot;
using ConvoyArena.Arena;
using ConvoyArena.Combat;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Enemies;
using ConvoyArena.Rendering;
using ConvoyArena.UI;

namespace ConvoyArena.Core;

/// <summary>
/// 场景根节点与游戏主控：负责组装子系统、驱动主循环以及调度各游戏阶段切换。
/// </summary>
public partial class GameRoot : Node2D
{
    private SpriteAssetLibrary _assets = null!;
    private ArenaBounds _arena = null!;
    private ArenaRenderer _arenaRenderer = null!;
    private GroundDecalLayer _decals = null!;
    private ConvoyWorldRenderer _worldRenderer = null!;
    private CombatOverlayRenderer _overlayRenderer = null!;
    private CameraRig _camera = null!;
    private SoundSystem _sfx = null!;
    private PixelUi _ui = null!;
    private HudOverlay _hud = null!;
    private ShopOverlay _shopUi = null!;
    private EndScreenOverlay _modals = null!;

    private readonly ConvoyController _convoy = new();
    private readonly EnemySystem _enemies = new();
    private readonly CombatSystem _combat = new();
    private readonly ShopModel _shopModel = new();

    private GamePhase _phase = GamePhase.Title;
    private int _currentWave = 1;
    private bool _isPaused;
    private float _elapsed;

    public override void _Ready()
    {
        GD.Randomize();

        _ui = new PixelUi();
        _assets = new SpriteAssetLibrary();
        _assets.LoadAll();
        _arena = new ArenaBounds(GameConfig.ArenaHalfSize);

        CreateSceneChildren();
        WireAllEvents();
        EnterTitleState();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && _phase == GamePhase.Combat)
        {
            SetPaused(!_isPaused);
        }
    }

    public override void _Process(double delta)
    {
        float deltaTime = Mathf.Min((float)delta, 0.05f);
        _elapsed += deltaTime;

        if (_phase == GamePhase.Combat && !_isPaused)
        {
            StepCombatSimulation(deltaTime);
        }

        _worldRenderer.RenderFrame(
            _convoy.Units,
            _enemies.Enemies,
            _combat.Scraps,
            _combat.AcidPools,
            _camera.GlobalPosition,
            _camera.CurrentZoomScalar,
            _elapsed,
            _convoy.IsNitroActive);

        _overlayRenderer.RenderFrame(
            _convoy.Units,
            _enemies.Enemies,
            _combat.Projectiles,
            _combat.Effects,
            showBars: _phase == GamePhase.Combat);
    }

    private void CreateSceneChildren()
    {
        _arenaRenderer = AddChildNode<ArenaRenderer>("ArenaRenderer");
        _arenaRenderer.Initialize(_arena, _assets.ArenaFloorTile, _assets.OuterSandTile);

        _decals = AddChildNode<GroundDecalLayer>("GroundDecalLayer");
        _decals.Initialize();

        _worldRenderer = AddChildNode<ConvoyWorldRenderer>("ConvoyWorldRenderer");
        _worldRenderer.Initialize(_assets);

        _overlayRenderer = AddChildNode<CombatOverlayRenderer>("CombatOverlayRenderer");
        _overlayRenderer.Initialize(_ui.PixelFont);

        _camera = AddChildNode<CameraRig>("CameraRig");
        _camera.Enabled = true;
        _camera.MakeCurrent();

        _sfx = AddChildNode<SoundSystem>("SoundSystem");
        _sfx.Initialize();

        _hud = AddChildNode<HudOverlay>("HudOverlay");
        _hud.Initialize(_ui);

        _shopUi = AddChildNode<ShopOverlay>("ShopOverlay");
        _shopUi.Initialize(_ui, _assets);

        _modals = AddChildNode<EndScreenOverlay>("EndScreenOverlay");
        _modals.Initialize(_ui);
    }

    private T AddChildNode<T>(string nodeName) where T : Node, new()
    {
        var node = new T { Name = nodeName };
        AddChild(node);
        return node;
    }

    private void WireAllEvents()
    {
        WireCombatAndWorldEvents();
        WireModalEvents();
        WireShopEvents();
    }

    private void WireCombatAndWorldEvents()
    {
        _enemies.OnEnemyKilled += (enemy, killDir) =>
            _combat.HandleEnemyKilled(enemy, killDir, _convoy, _decals);

        _enemies.OnBoomerPrimed += (position, radius) =>
            _combat.SpawnRing(position, 8f, radius, new Color(1f, 0.36f, 0.16f, 0.62f), 2.5f, 0.42f);

        _enemies.OnBoomerDetonated += (position, radius, enemyDamage, convoyDamage) =>
            _combat.HandleBoomerDetonated(position, radius, enemyDamage, convoyDamage, _convoy, _enemies, _decals);

        _enemies.OnSpitterFired += _combat.HandleSpitterFired;

        _combat.OnShakeRequested += _camera.AddShake;
        _combat.OnRamImpactAudio += _sfx.PlayRamHit;
        _combat.OnShockwaveAudio += _sfx.PlayShockwave;

        _convoy.OnEngineerScrapGenerated += HandleEngineerScrapGenerated;
        _convoy.OnUnitDisabled += HandleConvoyUnitDisabled;
    }

    private void WireModalEvents()
    {
        _modals.OnStartRunClicked += StartNewRun;
        _modals.OnRestartRunClicked += StartNewRun;
        _modals.OnResumeClicked += HandleResumeClicked;
        _modals.OnToggleMuteClicked += HandleToggleMuteClicked;
        _modals.OnToggleShakeClicked += HandleToggleShakeClicked;
    }

    private void WireShopEvents()
    {
        _shopUi.OnBuyOfferClicked += HandleShopBuy;
        _shopUi.OnSellCarriageClicked += HandleShopSell;
        _shopUi.OnRerollClicked += HandleShopReroll;
        _shopUi.OnMoveCarriageClicked += HandleShopMove;
        _shopUi.OnMergeClicked += HandleShopMerge;
        _shopUi.OnNextWaveClicked += HandleNextWaveClicked;
    }

    private void StepCombatSimulation(float deltaTime)
    {
        Vector2 moveInput = ReadMoveInput();
        bool isNitroHeld = Input.IsKeyPressed(Key.Space) || Input.IsKeyPressed(Key.Shift);

        _convoy.Update(moveInput, isNitroHeld, _arena, _decals, deltaTime);
        _enemies.Update(_convoy, _arena, _decals, deltaTime);
        _combat.Update(_convoy, _enemies, _arena, _decals, deltaTime);
        _decals.Step(deltaTime);

        _camera.UpdateCamera(
            _convoy.LeadPosition,
            _convoy.GetConvoyCentroid(),
            _convoy.LeadVelocity,
            _convoy.Units.Count,
            _convoy.GetHighestTier(),
            _convoy.IsNitroActive,
            _arena.HalfSize,
            deltaTime);

        _hud.UpdateHud(_convoy, _enemies, deltaTime);

        if (!_convoy.IsMainTractorAlive)
        {
            EnterGameOver();
        }
        else if (_enemies.Spawner.IsWaveFinished)
        {
            EnterShopAfterWave();
        }
    }

    private void EnterTitleState()
    {
        _phase = GamePhase.Title;
        _isPaused = false;
        _currentWave = 1;

        _convoy.ResetNewRun();
        _enemies.ResetNewRun();
        _combat.ClearForWaveStart();
        _decals.ClearAll();

        _camera.SnapTo(new Vector2(-118f, 6f), 2.35f);
        _hud.SetHudVisible(false);
        _shopUi.Close();
        _modals.ShowTitle();
    }

    private void StartNewRun()
    {
        _sfx.PlayLaunchIgnition();
        _isPaused = false;
        _currentWave = 1;

        _convoy.ResetNewRun();
        _enemies.ResetNewRun();
        _modals.HideAll();
        _shopUi.Close();

        BeginWave(1);
    }

    private void BeginWave(int waveNumber)
    {
        _currentWave = waveNumber;
        _phase = GamePhase.Combat;
        _isPaused = false;

        _convoy.PrepareForWaveStart();
        _decals.ClearAll();
        _combat.ClearForWaveStart();
        _enemies.StartWave(waveNumber);

        _camera.SnapTo(Vector2.Zero, 1.95f);
        _hud.SetHudVisible(true);

        WaveDefinition wave = _enemies.Spawner.CurrentWave;
        string bannerText = $"第 {wave.WaveNumber} 波出击 · 坚持 {wave.WaveDuration:0}s（刷怪 {wave.SpawnRate:0.0}/s · 上限 {wave.MaxPopulation}）";
        _hud.ShowBanner(bannerText, PixelUi.EmberBright, 2.5f);
    }

    private void EnterShopAfterWave()
    {
        _phase = GamePhase.Shop;
        _isPaused = false;

        int sweptScrap = _combat.CollectAllRemainingScrap(_convoy);
        int clearBonus = WaveConfig.GetWaveClearBonus(_currentWave);
        _convoy.Scrap += clearBonus;

        _enemies.ClearAll();
        _combat.ClearForWaveStart();
        _convoy.PrepareForWaveStart();

        _sfx.PlayWaveClear();
        _hud.SetHudVisible(false);
        _shopModel.OpenForWave();
        _shopUi.Open(_currentWave, _shopModel, _convoy);

        string extraText = sweptScrap > 0 ? $"（另回收战场废铁 +{sweptScrap}）" : "";
        _shopUi.ShowToast($"第 {_currentWave} 波通关奖励 +{clearBonus} 废铁{extraText}", PixelUi.AuraMint);
    }

    private void EnterGameOver()
    {
        _phase = GamePhase.GameOver;
        _isPaused = false;
        _hud.SetHudVisible(false);
        _shopUi.Close();
        _modals.ShowGameOver(_currentWave, _enemies.TotalKills, _convoy.Units);
    }

    private void SetPaused(bool paused)
    {
        _isPaused = paused;
        if (paused)
        {
            _sfx.PlayMechSwitch();
            _modals.ShowPause(_sfx.Muted, _camera.ShakeEnabled);
        }
        else
        {
            _modals.HideAll();
        }
    }

    private void HandleEngineerScrapGenerated(Vector2 position, int amount)
    {
        _combat.SpawnFloatingText(
            position + new Vector2(0f, -18f),
            $"+{amount} 废铁",
            new Color(1f, 0.88f, 0.36f));
    }

    private void HandleConvoyUnitDisabled(Vector2 position, UnitSpec spec)
    {
        _combat.SpawnExplosionFlash(position, 10f, 44f, new Color(1f, 0.45f, 0.16f, 0.95f), 0.30f);
        _combat.SpawnRing(position, 10f, 68f, new Color(1f, 0.62f, 0.22f, 0.90f), 4.0f, 0.32f);
        _sfx.PlayShockwave(position);
        _camera.AddShake(0.36f);

        if (!spec.IsMainTractor)
        {
            _combat.SpawnFloatingText(position, $"{spec.DisplayName} 暂时损毁!", new Color(1f, 0.42f, 0.32f));
        }
    }

    private void HandleResumeClicked()
    {
        _sfx.PlayMechSwitch();
        SetPaused(false);
    }

    private void HandleToggleMuteClicked()
    {
        _sfx.Muted = !_sfx.Muted;
        if (!_sfx.Muted)
        {
            _sfx.PlayMechSwitch();
        }
        _modals.UpdatePauseButtons(_sfx.Muted, _camera.ShakeEnabled);
    }

    private void HandleToggleShakeClicked()
    {
        _camera.ShakeEnabled = !_camera.ShakeEnabled;
        _sfx.PlayMechSwitch();
        _modals.UpdatePauseButtons(_sfx.Muted, _camera.ShakeEnabled);
    }

    private void NotifyShopActionSucceeded(Action playSfx, string message, Color toastColor)
    {
        playSfx();
        _shopUi.Refresh(_currentWave, _shopModel, _convoy);
        _shopUi.ShowToast(message, toastColor);
    }

    private void HandleShopBuy(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= _shopModel.Offers.Length)
        {
            return;
        }

        ShopOffer offer = _shopModel.Offers[slotIndex];
        if (offer.Sold)
        {
            return;
        }

        if (!_convoy.TryBuyCarriage(offer.Type, offer.Price, out bool autoMerged, out UnitSpec? resultSpec))
        {
            _sfx.PlayErrorBuzz();
            _shopUi.ShowToast("废铁不足或车队槽位已满（可凑 3 节聚变腾槽）！", PixelUi.AlertSoft);
            return;
        }

        offer.Sold = true;
        if (resultSpec == null)
        {
            _shopUi.Refresh(_currentWave, _shopModel, _convoy);
            return;
        }

        if (autoMerged)
        {
            NotifyShopActionSucceeded(
                _sfx.PlayFusionWeld,
                $"满编直合完成：聚变为 {resultSpec.DisplayName} (T{resultSpec.Tier})！",
                PixelUi.FusionGold);
        }
        else
        {
            NotifyShopActionSucceeded(
                _sfx.PlayDockLatch,
                $"已接入 {resultSpec.DisplayName}（-{offer.Price} 废铁）",
                PixelUi.IonBright);
        }
    }

    private void HandleShopSell(int unitIndex)
    {
        if (_convoy.TrySellCarriage(unitIndex, out int refund, out string soldName))
        {
            NotifyShopActionSucceeded(
                _sfx.PlayDismantle,
                $"已拆解回收 {soldName}，返还 +{refund} 废铁",
                PixelUi.EmberBright);
        }
    }

    private void HandleShopReroll()
    {
        int scrap = _convoy.Scrap;
        int rerollCost = _shopModel.CurrentRerollCost;

        if (_shopModel.TryReroll(ref scrap))
        {
            _convoy.Scrap = scrap;
            NotifyShopActionSucceeded(
                _sfx.PlayConveyorReroll,
                $"补给商店已刷新（-{rerollCost} 废铁）",
                PixelUi.IonBright);
        }
        else
        {
            _sfx.PlayErrorBuzz();
            _shopUi.ShowToast($"废铁不足，刷新补给需要 {rerollCost} 废铁", PixelUi.AlertSoft);
        }
    }

    private void HandleShopMove(int unitIndex, int delta)
    {
        if (_convoy.TryMoveCarriage(unitIndex, delta))
        {
            int newSlotNumber = unitIndex + delta + 1;
            NotifyShopActionSucceeded(
                _sfx.PlayRailSlide,
                $"车厢已移至 #{newSlotNumber} 号位，邻位光环已重算",
                PixelUi.AuraMint);
        }
    }

    private void HandleShopMerge(CarriageType type, int fromTier)
    {
        if (_convoy.TryMergeCarriages(type, fromTier, out UnitSpec? upgradedSpec) && upgradedSpec != null)
        {
            NotifyShopActionSucceeded(
                _sfx.PlayFusionWeld,
                $"三合一聚变完成：{upgradedSpec.DisplayName} (T{upgradedSpec.Tier}) 已升级并腾出 2 槽位！",
                PixelUi.FusionGold);
        }
    }

    private void HandleNextWaveClicked()
    {
        _sfx.PlayLaunchIgnition();
        _shopUi.Close();
        BeginWave(_currentWave + 1);
    }

    private static Vector2 ReadMoveInput()
    {
        bool right = Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right);
        bool left = Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left);
        bool down = Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down);
        bool up = Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up);

        float axisX = (right ? 1f : 0f) - (left ? 1f : 0f);
        float axisY = (down ? 1f : 0f) - (up ? 1f : 0f);
        var direction = new Vector2(axisX, axisY);

        return direction.LengthSquared() > 0.01f ? direction.Normalized() : Vector2.Zero;
    }
}
