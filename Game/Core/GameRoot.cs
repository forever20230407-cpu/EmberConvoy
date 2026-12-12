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
    private GroundHazardLayer _hazards = null!;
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
    private bool _manualAttackQueued;
    private bool _nitroBoostPlayedForHold;
    private float _hitstopTimer;
    private float _worldElapsed;
    private ColorRect? _sceneFadeRect;
    private float _sceneFadeAlpha = 1f;

    public override void _Ready()
    {
        GD.Randomize();

        _ui = new PixelUi();
        _assets = new SpriteAssetLibrary();
        _assets.LoadAll();
        _combat.VisualOutlet = _assets.ProjectOutlet;
        _arena = new ArenaBounds(GameConfig.ArenaHalfSize);

        CreateSceneChildren();
        WireAllEvents();

        GameSettings.ApplyAudioBuses();
        _sfx.Muted = GameSettings.Muted;
        _camera.ShakeEnabled = GameSettings.ShakeEnabled;

        CreateSceneFadeOverlay();
        StartNewRun();
#if DEBUG
        foreach (string arg in OS.GetCmdlineUserArgs())
            if (arg == "--boss-debug")
            {
                _showBossDebug = true;
                StartNewRun(3);
            }
        ArtReviewStart();
#endif
    }

    public override void _UnhandledInput(InputEvent @event)
    {
#if DEBUG
        if (@event is InputEventKey { Pressed: true, Echo: false } key && HandleBossDebugKey(key.Keycode)) return;
#endif
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && _phase == GamePhase.Combat)
        {
            SetPaused(!_isPaused);
            return;
        }

        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }
            && _phase == GamePhase.Combat
            && !_isPaused && !BossIntroPlaying && !BossDeathPlaying)
        {
            _manualAttackQueued = true;
        }
    }

    public override void _Process(double delta)
    {
        float deltaTime = Mathf.Min((float)delta, 0.05f);

        if (_phase == GamePhase.Combat && !_isPaused)
        {
            if (BossIntroPlaying)
            {
                StepBossIntro(deltaTime);
            }
            else if (BossDeathPlaying)
            {
                StepBossDeath(deltaTime);
            }
            else if (_hitstopTimer > 0f)
            {
                _hitstopTimer = Mathf.Max(0f, _hitstopTimer - deltaTime);
                _camera.StepFreezeShake(deltaTime);
            }
            else
            {
                StepCombatSimulation(deltaTime);
            }
        }

        if (!BossIntroPlaying && !BossDeathPlaying) _worldElapsed += deltaTime;
        UpdateBossPresentation(deltaTime);
        UpdateSceneFadeOverlay(deltaTime);

        _hazards.RenderFrame(
            _combat.AcidPools,
            _combat.Projectiles,
            _enemies.Enemies,
            _camera.GlobalPosition,
            _camera.CurrentZoomScalar,
            _worldElapsed);

        _worldRenderer.RenderFrame(
            _convoy.Units,
            _enemies.Enemies,
            _combat.Scraps,
            _camera.GlobalPosition,
            _camera.CurrentZoomScalar,
            _worldElapsed,
            _convoy.IsNitroActive,
            _boss);

        bool isActiveCombat = _phase == GamePhase.Combat && !_isPaused && !BossIntroPlaying && !BossDeathPlaying;

        float manualEnergyCost = _convoy.MainTractor?.TractorManualEnergyCost ?? GameConfig.ManualAttackEnergyCost;
        float manualSplashRadius = _convoy.MainTractor?.TractorManualSplashRadius ?? GameConfig.ManualAttackSplashRadius;
        bool hasManualEnergy = _convoy.NitroFuel >= manualEnergyCost;
        Vector2 reticlePos = GetClampedManualTargetPos();
        _overlayRenderer.RenderFrame(
            _convoy.Units,
            _enemies.Enemies,
            _combat.Projectiles,
            _combat.Effects,
            showBars: _phase == GamePhase.Combat,
            showAimReticle: isActiveCombat,
            aimWorldPos: reticlePos,
            isManualFiring: isActiveCombat && Input.IsMouseButtonPressed(MouseButton.Left),
            hasManualEnergy: hasManualEnergy,
            manualCooldownRatio: _combat.ManualAttackCooldownRatio,
            manualSplashRadius: manualSplashRadius,
            elapsedTime: _worldElapsed,
            boss: BossIntroPlaying ? null : _boss);
#if DEBUG
        ArtReviewStep();
#endif
    }

    private void CreateSceneChildren()
    {
        _arenaRenderer = AddChildNode<ArenaRenderer>("ArenaRenderer");
        _arenaRenderer.Initialize(_arena, _assets.ArenaFloorTile, _assets.OuterSandTile);

        _decals = AddChildNode<GroundDecalLayer>("GroundDecalLayer");
        _decals.Initialize();

        _hazards = AddChildNode<GroundHazardLayer>("GroundHazardLayer");
        _hazards.Initialize();

        _worldRenderer = AddChildNode<ConvoyWorldRenderer>("ConvoyWorldRenderer");
        _worldRenderer.Initialize(_assets);

        _overlayRenderer = AddChildNode<CombatOverlayRenderer>("CombatOverlayRenderer");
        _overlayRenderer.Initialize(_ui.PixelFont, _assets);

        _camera = AddChildNode<CameraRig>("CameraRig");
        _camera.Enabled = true;
        _camera.MakeCurrent();

        _sfx = AddChildNode<SoundSystem>("SoundSystem");
        _sfx.Initialize();

        _hud = AddChildNode<HudOverlay>("HudOverlay");
        _hud.Initialize(_ui);
        var bossLayer = new CanvasLayer { Name = "BossHudLayer", Layer = 11 };
        AddChild(bossLayer);
        _bossHud = new BossHud();
        bossLayer.AddChild(_bossHud);
        _bossHud.Initialize(_ui);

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
        {
            if (_boss?.Entity == enemy)
                BeginBossDeath();
            else
                _combat.HandleEnemyKilled(enemy, killDir, _convoy, _decals);
        };

        _enemies.OnBoomerPrimed += (position, _) =>
            _combat.HandleBoomerPrimed(position, _decals);

        _enemies.OnBoomerFuseVent += _combat.HandleBoomerFuseVent;

        _enemies.OnBoomerDetonated += (position, radius, enemyDamage, convoyDamage) =>
            _combat.HandleBoomerDetonated(position, radius, enemyDamage, convoyDamage, _convoy, _enemies, _decals);

        _enemies.OnSpitterFired += _combat.HandleSpitterFired;

        _enemies.OnChargerWindupStarted += (position, dir) =>
        {
            _combat.HandleChargerWindupStarted(position, dir);
            _sfx.Play(SoundCue.ChargerWindup, position);
        };

        _enemies.OnChargerDashStarted += (position, dir) =>
        {
            _combat.HandleChargerDashStarted(position, dir);
            _sfx.Play(SoundCue.ChargerDash, position);
        };

        _enemies.OnChargerDashTrail += _combat.HandleChargerDashTrail;

        _enemies.OnChargerWallCrashed += (position, wallNormal) =>
        {
            _combat.HandleChargerWallCrashed(position, wallNormal);
            _sfx.Play(SoundCue.ChargerWallSlam, position);
        };

        _combat.OnShakeRequested += _camera.AddShake;
        _combat.OnMassiveShakeRequested += _camera.AddMassiveShake;
        _combat.OnCameraPunchRequested += _camera.AddImpactPunch;
        _combat.OnHitstopRequested += TriggerHitstop;
        _combat.OnHeavyImpact += position => _sfx.Play(SoundCue.HeavyImpact, position);
        _combat.OnManualAttackFired += (position, mode) => _sfx.Play(mode switch
        {
            ManualFireMode.GatlingBarrage => SoundCue.ManualGatling,
            ManualFireMode.IonRailBeam => SoundCue.ManualMissile,
            ManualFireMode.EmpNovaBurst => SoundCue.ManualNova,
            _ => SoundCue.ManualCannon
        }, position);
        _combat.OnAutoWeaponFired += _sfx.PlayAutoWeapon;
        _combat.OnLargeExplosion += position => _sfx.Play(SoundCue.LargeExplosion, position);
        _combat.OnBossCannonFired += position => _sfx.Play(SoundCue.BossCannon, position);
        _combat.OnBossFatalHitAudio += position => _sfx.Play(SoundCue.BossFatalHit, position);
        _combat.OnBossGiantExplosionAudio += position => _sfx.Play(SoundCue.BossGiantExplosion, position);
        _combat.OnManualAttackInsufficientEnergy += () => _sfx.Play(SoundCue.UiError);

        _convoy.OnEngineerScrapGenerated += HandleEngineerScrapGenerated;
        _convoy.OnUnitDisabled += HandleConvoyUnitDisabled;
        _convoy.OnWallHit += HandleConvoyWallHit;
    }

    private void WireModalEvents()
    {
        _modals.OnStartRunClicked += () => StartNewRun();
        _modals.OnRestartRunClicked += () => StartNewRun();
        _modals.OnResumeClicked += HandleResumeClicked;
        _modals.OnToggleMuteClicked += HandleToggleMuteClicked;
        _modals.OnToggleShakeClicked += HandleToggleShakeClicked;
        _modals.OnReturnToMenuClicked += HandleReturnToMenuClicked;
    }

    private void WireShopEvents()
    {
        _shopUi.OnBuyOfferClicked += HandleShopBuy;
        _shopUi.OnToggleLockClicked += HandleShopToggleLock;
        _shopUi.OnRerollClicked += HandleShopReroll;
        _shopUi.OnRandomAssembleClicked += HandleRandomAssemble;
        _shopUi.OnFuseClicked += HandleShopFuse;
        _shopUi.OnEquipSpareTractorPartClicked += HandleEquipSpareTractorPart;
        _shopUi.OnMountSpareModuleClicked += HandleMountSpareModule;
        _shopUi.OnMoveOrSwapMountedModuleClicked += HandleMoveOrSwapMountedModule;
        _shopUi.OnUnmountModuleClicked += HandleUnmountModule;
        _shopUi.OnSellSpareItemClicked += HandleSellSpareItem;
        _shopUi.OnSellMountedModuleClicked += HandleSellMountedModule;
        _shopUi.OnSellCarriageClicked += HandleShopSellCarriage;
        _shopUi.OnMoveCarriageClicked += HandleShopMoveCarriage;
        _shopUi.OnNextWaveClicked += HandleNextWaveClicked;
    }

    private void StepCombatSimulation(float deltaTime)
    {
        if (HandleTimedSpawns()) return;

        Vector2 moveInput = ReadMoveInput();
        bool isNitroHeld = Input.IsKeyPressed(Key.Space) || Input.IsKeyPressed(Key.Shift);
        bool manualFireJustPressed = _manualAttackQueued;
        bool manualFireRequested = manualFireJustPressed || Input.IsMouseButtonPressed(MouseButton.Left);
        _manualAttackQueued = false;
        Vector2 aimWorldPos = GetGlobalMousePosition();

        _convoy.Update(moveInput, isNitroHeld, _arena, _decals, deltaTime);
        if (!isNitroHeld)
        {
            _nitroBoostPlayedForHold = false;
        }
        else if (_convoy.IsNitroActive && !_nitroBoostPlayedForHold)
        {
            _nitroBoostPlayedForHold = true;
            _sfx.Play(SoundCue.NitroBoost, _convoy.LeadPosition);
        }

        _enemies.Update(_convoy, _arena, _decals, deltaTime);
        if (BossDeathPlaying)
        {
            _camera.StepFreezeShake(0f);
            _hud.UpdateHud(_convoy, _enemies, deltaTime);
            return;
        }
        _combat.Update(_convoy, _enemies, _arena, _decals, aimWorldPos, manualFireRequested, manualFireJustPressed, deltaTime, _boss);
        if (BossDeathPlaying)
        {
            _camera.StepFreezeShake(0f);
            _hud.UpdateHud(_convoy, _enemies, deltaTime);
            return;
        }
        if (_bossRequired && _boss?.DeathFinished == true)
        {
            _bossRequired = false;
            _enemies.Spawner.CompleteObjective();
        }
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
        else if (_enemies.Spawner.CanClearWave)
        {
            EnterShopAfterWave();
        }
    }

    private void EnterTitleState()
    {
        ResetBossEncounter();
        _phase = GamePhase.Title;
        _isPaused = false;
        _manualAttackQueued = false;
        _hitstopTimer = 0f;
        _currentWave = 1;

        _convoy.ResetNewRun();
        _shopModel.ResetForNewRun();
        _enemies.ResetNewRun();
        _combat.ClearForWaveStart();
        _decals.ClearAll();

        _camera.SnapTo(new Vector2(-118f, 6f), 2.35f);
        _hud.SetHudVisible(false);
        _shopUi.Close();
        _modals.ShowTitle();
    }

    private void StartNewRun(int wave = 1)
    {
        _isPaused = false;
        _currentWave = 1;

        _convoy.ResetNewRun();
        _shopModel.ResetForNewRun();
        _enemies.ResetNewRun();
        _modals.HideAll();
        _shopUi.Close();

        BeginWave(wave);
    }

    private void BeginWave(int waveNumber)
    {
        ResetBossEncounter();
        _currentWave = waveNumber;
        _phase = GamePhase.Combat;
        _isPaused = false;
        _manualAttackQueued = false;
        _nitroBoostPlayedForHold = false;
        _hitstopTimer = 0f;

        _convoy.PrepareForWaveStart();
        _decals.ClearAll();
        _combat.ClearForWaveStart();
        _enemies.StartWave(waveNumber);

        _camera.SnapTo(Vector2.Zero, 1.95f);
        _hud.SetHudVisible(true);

        WaveDefinition wave = _enemies.Spawner.CurrentWave;
        string bannerText = $"第 {wave.WaveNumber} 波 · 持续 {wave.WaveDuration:0}s（生成 {wave.SpawnRate:0.0}/s · 上限 {wave.MaxPopulation}）";
        _hud.ShowBanner(bannerText, PixelUi.EmberBright, 2.5f);
    }

    private void EnterShopAfterWave()
    {
        ResetBossEncounter();
        _phase = GamePhase.Shop;
        _isPaused = false;

        int sweptScrap = _combat.CollectAllRemainingScrap(_convoy);
        int clearBonus = WaveConfig.GetWaveClearBonus(_currentWave);
        _convoy.Scrap += clearBonus;

        _enemies.ClearAll();
        _combat.ClearForWaveStart();
        _convoy.PrepareForWaveStart();

        _sfx.Play(SoundCue.WaveClear);
        _hud.SetHudVisible(false);
        _shopModel.OpenForWave(_currentWave);
        _shopUi.Open(_currentWave, _shopModel, _convoy);

        string extraText = sweptScrap > 0 ? $"（额外回收 +{sweptScrap} 废铁）" : "";
        _shopUi.ShowToast($"第 {_currentWave} 波完成，奖励 +{clearBonus} 废铁{extraText}", PixelUi.AuraMint);
    }

    private void EnterGameOver()
    {
        ResetBossEncounter();
        _phase = GamePhase.GameOver;
        _isPaused = false;
        _hud.SetHudVisible(false);
        _shopUi.Close();
        _modals.ShowGameOver(_currentWave, _enemies.TotalKills, _convoy.Units);
    }

    private void SetPaused(bool paused)
    {
        _isPaused = paused;
        _sfx.SetMusicPaused(paused);
        _manualAttackQueued = false;
        _hitstopTimer = 0f;
        if (paused)
        {
            _sfx.Play(SoundCue.UiInteract);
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

    private void HandleConvoyUnitDisabled(Vector2 position, ConvoyUnit unit)
    {
        _combat.SpawnExplosionFlash(position, 10f, 44f, new Color(1f, 0.45f, 0.16f, 0.95f), 0.30f);
        _combat.SpawnRing(position, 10f, 68f, new Color(1f, 0.62f, 0.22f, 0.90f), 4.0f, 0.32f);
        _camera.AddShake(0.36f);

        if (unit.IsMainTractor)
        {
            _sfx.Play(SoundCue.MainTractorDestroyed, position);
        }
        else
        {
            _combat.SpawnFloatingText(position, $"{unit.DisplayName} 暂时损毁!", new Color(1f, 0.42f, 0.32f));
        }
    }

    private void HandleConvoyWallHit(Vector2 position, float damage)
    {
        _sfx.Play(SoundCue.HeavyImpact, position);
        _camera.AddShake(0.24f);
        _combat.SpawnFloatingText(position, $"-{Mathf.CeilToInt(damage)}", new Color(1f, 0.36f, 0.28f));
    }

    private void HandleResumeClicked()
    {
        _sfx.Play(SoundCue.UiInteract);
        SetPaused(false);
    }

    private void HandleToggleMuteClicked()
    {
        GameSettings.Muted = !_sfx.Muted;
        _sfx.Muted = GameSettings.Muted;
        if (!_sfx.Muted)
        {
            _sfx.Play(SoundCue.UiInteract);
        }
        _modals.UpdatePauseButtons(_sfx.Muted, _camera.ShakeEnabled);
    }

    private void HandleToggleShakeClicked()
    {
        GameSettings.ShakeEnabled = !_camera.ShakeEnabled;
        _camera.ShakeEnabled = GameSettings.ShakeEnabled;
        _sfx.Play(SoundCue.UiInteract);
        _modals.UpdatePauseButtons(_sfx.Muted, _camera.ShakeEnabled);
    }

    private void HandleReturnToMenuClicked()
    {
        _sfx.StopBossMusic();
        GetTree().ChangeSceneToFile("res://Scenes/MainMenu.tscn");
    }

    private void CreateSceneFadeOverlay()
    {
        var layer = new CanvasLayer { Name = "SceneEntryFadeLayer", Layer = 60 };
        AddChild(layer);
        _sceneFadeRect = new ColorRect
        {
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Color = new Color(0f, 0f, 0f, 1f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        layer.AddChild(_sceneFadeRect);
        _sceneFadeAlpha = 1f;
    }

    private void UpdateSceneFadeOverlay(float dt)
    {
        if (_sceneFadeRect == null || _sceneFadeAlpha <= 0f)
        {
            return;
        }

        _sceneFadeAlpha = Mathf.Max(0f, _sceneFadeAlpha - dt / 0.55f);
        _sceneFadeRect.Color = new Color(0f, 0f, 0f, _sceneFadeAlpha * _sceneFadeAlpha);
        if (_sceneFadeAlpha <= 0f)
        {
            _sceneFadeRect.Visible = false;
        }
    }

    private void NotifyShopActionSucceeded(SoundCue cue, string message, Color toastColor)
    {
        _sfx.Play(cue);
        _shopUi.Refresh(_currentWave, _shopModel, _convoy);
        _shopUi.ShowToast(message, toastColor);
    }

    private void HandleShopBuy(int slotIndex, int preferredCarriageIndex)
    {
        if (slotIndex < 0 || slotIndex >= _shopModel.Offers.Length)
        {
            return;
        }

        ShopOffer offer = _shopModel.Offers[slotIndex];
        if (offer == null || offer.Sold)
        {
            return;
        }

        if (!_convoy.TryBuyOffer(offer, preferredCarriageIndex, out string message, out bool fused))
        {
            _sfx.Play(SoundCue.UiError);
            _shopUi.ShowToast(string.IsNullOrEmpty(message) ? "无法购买该商品" : message, PixelUi.AlertSoft);
            return;
        }

        offer.Sold = true;
        offer.Locked = false;
        NotifyShopActionSucceeded(
            fused ? SoundCue.ShopFuse : SoundCue.ShopBuy,
            message,
            fused ? PixelUi.FusionGold : PixelUi.IonBright);
    }

    private void HandleShopToggleLock(int slotIndex)
    {
        if (_shopModel.ToggleLock(slotIndex))
        {
            bool locked = _shopModel.Offers[slotIndex].Locked;
            NotifyShopActionSucceeded(
                SoundCue.UiInteract,
                locked ? $"已锁定 [{slotIndex + 1}] 号商品，刷新或下波时将保留" : $"已解除 [{slotIndex + 1}] 号商品锁定",
                locked ? PixelUi.FusionGold : PixelUi.TextSecondary);
        }
    }

    private void HandleShopSellCarriage(int unitIndex)
    {
        if (_convoy.TrySellCarriage(unitIndex, out int refund, out string soldName, out int rescuedCount))
        {
            string rescuedNote = rescuedCount > 0 ? $"，已将 {rescuedCount} 个模块退回备件库" : "";
            NotifyShopActionSucceeded(
                SoundCue.ShopSell,
                $"已拆解 {soldName}，回收 +{refund} 废铁{rescuedNote}",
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
                SoundCue.ShopRefresh,
                $"补给已刷新（-{rerollCost} 废铁）",
                PixelUi.IonBright);
        }
        else
        {
            _sfx.Play(SoundCue.UiError);
            _shopUi.ShowToast($"废铁不足，刷新需要 {rerollCost} 废铁", PixelUi.AlertSoft);
        }
    }

    private void HandleRandomAssemble()
    {
        if (_convoy.TryRandomAssemble(out string message))
        {
            NotifyShopActionSucceeded(SoundCue.ShopFuse, message, PixelUi.FusionGold);
        }
        else
        {
            _sfx.Play(SoundCue.UiError);
            _shopUi.ShowToast(message, PixelUi.AlertSoft);
        }
    }

    private void HandleShopMoveCarriage(int unitIndex, int delta)
    {
        if (_convoy.TryMoveCarriage(unitIndex, delta))
        {
            int newSlotNumber = unitIndex + delta + 1;
            NotifyShopActionSucceeded(
                SoundCue.UiInteract,
                $"车厢已移至 #{newSlotNumber} 号位，供电直连与相邻光环已更新",
                PixelUi.AuraMint);
        }
    }

    private void HandleShopFuse(FusionTargetKind kind, string defId, int fromTier)
    {
        if (_convoy.TryFuse(kind, defId, fromTier, out string upgradedName))
        {
            NotifyShopActionSucceeded(
                SoundCue.ShopFuse,
                $"二合一升阶完成：{upgradedName}！",
                PixelUi.FusionGold);
        }
    }

    private void HandleEquipSpareTractorPart(int spareIndex)
    {
        if (_convoy.TryEquipSpareTractorPart(spareIndex, out string message, out bool fused))
        {
            NotifyShopActionSucceeded(
                fused ? SoundCue.ShopFuse : SoundCue.ShopBuy,
                message,
                fused ? PixelUi.FusionGold : PixelUi.EmberBright);
        }
    }

    private void HandleMountSpareModule(int spareIndex, int unitIndex, int socketIndex)
    {
        if (_convoy.TryMountSpareModule(spareIndex, unitIndex, socketIndex, out string message, out bool fused))
        {
            NotifyShopActionSucceeded(
                fused ? SoundCue.ShopFuse : SoundCue.ShopBuy,
                message,
                fused ? PixelUi.FusionGold : PixelUi.GunLime);
        }
    }

    private void HandleMoveOrSwapMountedModule(int fromUnit, int fromSocket, int toUnit, int toSocket)
    {
        if (_convoy.TryMoveOrSwapMountedModule(fromUnit, fromSocket, toUnit, toSocket, out string message, out bool fused))
        {
            NotifyShopActionSucceeded(
                fused ? SoundCue.ShopFuse : SoundCue.UiInteract,
                message,
                fused ? PixelUi.FusionGold : PixelUi.IonBright);
        }
    }

    private void HandleUnmountModule(int unitIndex, int socketIndex)
    {
        if (_convoy.TryUnmountModuleToSpare(unitIndex, socketIndex, out string message))
        {
            NotifyShopActionSucceeded(SoundCue.UiInteract, message, PixelUi.TextPrimary);
        }
        else
        {
            _sfx.Play(SoundCue.UiError);
            _shopUi.ShowToast(message, PixelUi.AlertSoft);
        }
    }

    private void HandleSellSpareItem(int spareIndex)
    {
        if (_convoy.TrySellSpareItem(spareIndex, out int refund, out string soldName))
        {
            NotifyShopActionSucceeded(
                SoundCue.ShopSell,
                $"已拆卖备件 {soldName}，回收 +{refund} 废铁",
                PixelUi.EmberBright);
        }
    }

    private void HandleSellMountedModule(int unitIndex, int socketIndex)
    {
        if (_convoy.TrySellMountedModule(unitIndex, socketIndex, out int refund, out string soldName))
        {
            NotifyShopActionSucceeded(
                SoundCue.ShopSell,
                $"已拆卖模块 {soldName}，回收 +{refund} 废铁",
                PixelUi.EmberBright);
        }
    }

    private void HandleNextWaveClicked()
    {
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

    private void TriggerHitstop(float durationSec)
    {
        if (BossDeathPlaying) return;
        _hitstopTimer = Mathf.Max(_hitstopTimer, Mathf.Clamp(durationSec, 0f, 0.08f));
    }

    private Vector2 GetClampedManualTargetPos()
    {
        Vector2 cursorWorld = GetGlobalMousePosition();
        if (_convoy.MainTractor is not { IsAlive: true } tractor)
        {
            return cursorWorld;
        }

        Vector2 clampedOffset = (cursorWorld - tractor.Position).LimitLength(tractor.TractorManualRange);
        return _arena.ClampPoint(tractor.Position + clampedOffset, 12f);
    }
}
