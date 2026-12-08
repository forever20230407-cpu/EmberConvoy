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
/// Main scene root orchestrating the clean v1 core loop:
/// Title -> Square Arena Wave Combat -> Wave-End Carriage Shop (Buy/Sell/Reroll/Reorder/3-in-1 Merge) -> Next Wave -> GameOver.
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

    private UiSystemContext _ui = null!;
    private UiFxOverlay _uiFx = null!;
    private HudOverlay _hud = null!;
    private ShopOverlay _shopUi = null!;
    private EndScreenOverlay _modals = null!;

    private ConvoyController _convoy = null!;
    private EnemySystem _enemies = null!;
    private CombatSystem _combat = null!;
    private ShopModel _shopModel = null!;

    private GamePhase _phase = GamePhase.Title;
    private int _currentWave = 1;
    private bool _isPaused;
    private float _elapsed;

    public override void _Ready()
    {
        GD.Randomize();

        var uiTheme = new WastelandTheme();
        var uiAtlas = new UiAtlas();
        uiAtlas.LoadAll();

        _uiFx = new UiFxOverlay { Name = "UiFxOverlay" };
        AddChild(_uiFx);
        _uiFx.Initialize();

        _ui = new UiSystemContext(uiTheme, uiAtlas, _uiFx);

        _assets = new SpriteAssetLibrary();
        _assets.LoadAll();

        _arena = new ArenaBounds(GameConfig.ArenaHalfSize);

        _arenaRenderer = new ArenaRenderer { Name = "ArenaRenderer" };
        AddChild(_arenaRenderer);
        _arenaRenderer.Initialize(_arena, _assets.ArenaFloorTile, _assets.OuterSandTile);

        _decals = new GroundDecalLayer { Name = "GroundDecalLayer" };
        AddChild(_decals);
        _decals.Initialize();

        _worldRenderer = new ConvoyWorldRenderer { Name = "ConvoyWorldRenderer" };
        AddChild(_worldRenderer);
        _worldRenderer.Initialize(_assets);

        _overlayRenderer = new CombatOverlayRenderer { Name = "CombatOverlayRenderer" };
        AddChild(_overlayRenderer);
        _overlayRenderer.Initialize(uiTheme.PixelFont);

        _camera = new CameraRig { Name = "CameraRig", Enabled = true };
        AddChild(_camera);
        _camera.MakeCurrent();

        _sfx = new SoundSystem { Name = "SoundSystem" };
        AddChild(_sfx);
        _sfx.Initialize();

        _hud = new HudOverlay { Name = "HudOverlay" };
        AddChild(_hud);
        _hud.Initialize(_ui);

        _shopUi = new ShopOverlay { Name = "ShopOverlay" };
        AddChild(_shopUi);
        _shopUi.Initialize(_ui, _assets);

        _modals = new EndScreenOverlay { Name = "EndScreenOverlay" };
        AddChild(_modals);
        _modals.Initialize(_ui);

        _convoy = new ConvoyController();
        _enemies = new EnemySystem();
        _combat = new CombatSystem();
        _shopModel = new ShopModel();

        WireEvents();
        EnterTitleState();
    }

    private void WireEvents()
    {
        // Combat & Enemy cross-events
        _enemies.OnEnemyKilled += (enemy, dir) => _combat.HandleEnemyKilled(enemy, dir, _convoy, _decals);
        _enemies.OnBoomerPrimed += (pos, r) => _combat.SpawnRing(pos, 8f, r, new Color(1.0f, 0.36f, 0.16f, 0.62f), 2.5f, 0.42f);
        _enemies.OnBoomerDetonated += (pos, r, eDmg, cDmg) => _combat.HandleBoomerDetonated(pos, r, eDmg, cDmg, _convoy, _enemies, _decals);
        _enemies.OnSpitterFired += (origin, target, dmg) => _combat.HandleSpitterFired(origin, target, dmg);

        _combat.OnShakeRequested += amount => _camera.AddShake(amount);
        _combat.OnRamImpactAudio += (pos, heavy, fatal) => _sfx.PlayRamHit(pos, heavy, fatal);
        _combat.OnShockwaveAudio += pos => _sfx.PlayShockwave(pos);

        // Convoy events
        _convoy.OnEngineerScrapGenerated += (pos, amount) =>
        {
            _combat.SpawnFloatingText(pos + new Vector2(0f, -18f), $"+{amount} 废铁", new Color(1.0f, 0.88f, 0.36f));
        };
        _convoy.OnUnitDisabled += (pos, spec) =>
        {
            _combat.SpawnExplosionFlash(pos, 10f, 44f, new Color(1.0f, 0.45f, 0.16f, 0.95f), 0.30f);
            _combat.SpawnRing(pos, 10f, 68f, new Color(1.0f, 0.62f, 0.22f, 0.90f), 4.0f, 0.32f);
            _sfx.PlayShockwave(pos);
            _camera.AddShake(0.36f);
            if (!spec.IsMainTractor)
            {
                _combat.SpawnFloatingText(pos, $"{spec.DisplayName} 暂时损毁!", new Color(1.0f, 0.42f, 0.32f));
            }
        };

        // Modals
        _modals.OnStartRunClicked += StartNewRun;
        _modals.OnRestartRunClicked += StartNewRun;
        _modals.OnResumeClicked += () =>
        {
            _sfx.PlayMechSwitch();
            SetPaused(false);
        };
        _modals.OnToggleMuteClicked += () =>
        {
            _sfx.Muted = !_sfx.Muted;
            if (!_sfx.Muted) _sfx.PlayMechSwitch();
            _modals.UpdatePauseButtons(_sfx.Muted, _camera.ShakeEnabled);
        };
        _modals.OnToggleShakeClicked += () =>
        {
            _camera.ShakeEnabled = !_camera.ShakeEnabled;
            _sfx.PlayMechSwitch();
            _modals.UpdatePauseButtons(_sfx.Muted, _camera.ShakeEnabled);
        };

        // Assembly Platform Core Operations + Drag-and-Drop + Next Wave
        _shopUi.OnBuyOfferClicked += HandleShopBuy;
        _shopUi.OnSellCarriageClicked += HandleShopSell;
        _shopUi.OnRerollClicked += HandleShopReroll;
        _shopUi.OnMoveCarriageClicked += HandleShopReorder;
        _shopUi.OnMoveCarriageToClicked += HandleShopReorderTo;
        _shopUi.OnMergeClicked += HandleShopMerge;
        _shopUi.OnNextWaveClicked += StartNextWaveFromShop;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
        {
            if (_phase == GamePhase.Combat)
            {
                SetPaused(!_isPaused);
            }
        }
    }

    public override void _Process(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.05f);
        _elapsed += dt;

        if (_phase == GamePhase.Combat && !_isPaused)
        {
            Vector2 moveInput = ReadMoveInput();
            bool nitroHeld = Input.IsKeyPressed(Key.Space) || Input.IsKeyPressed(Key.Shift);

            _convoy.Update(moveInput, nitroHeld, _arena, _decals, dt);
            _enemies.Update(_convoy, _arena, _decals, dt);
            _combat.Update(_convoy, _enemies, _arena, _decals, dt);
            _decals.Step(dt);

            _camera.UpdateCamera(
                _convoy.LeadPosition,
                _convoy.GetConvoyCentroid(),
                _convoy.LeadVelocity,
                _convoy.Units.Count,
                _convoy.GetHighestTier(),
                _convoy.IsNitroActive,
                _arena.HalfSize,
                dt);

            _hud.UpdateHud(_convoy, _enemies, dt);

            if (!_convoy.IsMainTractorAlive)
            {
                EnterGameOver();
            }
            else if (_enemies.Spawner.IsWaveFinished)
            {
                EnterShopAfterWave();
            }
        }

        // Keep world rendered crisply in all phases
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
            showOverheadBars: _phase == GamePhase.Combat);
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
        // Frame the live Main Tractor cleanly on the right-hand open arena beside the left Command Deck!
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

        BeginWave(_currentWave);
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
        var w = _enemies.Spawner.CurrentWave;
        _hud.ShowBanner($"第 {w.WaveNumber} 波出击 · 坚持 {w.WaveDuration:0}s（刷怪 {w.SpawnRate:0.0}/s · 上限 {w.MaxPopulation}）",
            WastelandTheme.EmberBright, 2.5f);
    }

    private void EnterShopAfterWave()
    {
        _phase = GamePhase.Shop;
        _isPaused = false;

        int sweptScrap = _combat.CollectAllRemainingScrap(_convoy);
        int clearBonus = WaveConfig.GetWaveClearBonus(_currentWave);
        _convoy.Scrap += clearBonus;

        // Clean arena & restore fleet previews before opening assembly platform
        _enemies.ClearAll();
        _combat.ClearForWaveStart();
        _convoy.PrepareForWaveStart();

        _sfx.PlayWaveClear();
        _hud.SetHudVisible(false);

        _shopModel.OpenForWave();
        _shopUi.Open(_currentWave, _shopModel, _convoy);
        string extra = sweptScrap > 0 ? $"（另回收战场废铁 +{sweptScrap}）" : "";
        _shopUi.ShowToast($"第 {_currentWave} 波通关奖励 +{clearBonus} 废铁{extra}", WastelandTheme.AuraMint, LedState.Mint);
    }

    private void StartNextWaveFromShop()
    {
        _sfx.PlayLaunchIgnition();
        _shopUi.Close();
        BeginWave(_currentWave + 1);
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

    // =========================================================================
    // ASSEMBLY PLATFORM CORE HANDLERS (BUY / SELL / REROLL / REORDER / FUSION)
    // =========================================================================

    private void HandleShopBuy(int slotIndex, int preferredInsertIndex)
    {
        if (slotIndex < 0 || slotIndex >= _shopModel.Offers.Length) return;
        var offer = _shopModel.Offers[slotIndex];
        if (offer.Sold) return;

        var preSources = _shopUi.CaptureUnitCenters(offer.Type, 1);

        if (_convoy.TryBuyCarriage(offer.Type, offer.Price, out bool autoMerged, out var spec))
        {
            offer.Sold = true;
            int targetIdx = _convoy.Units.Count - 1;

            // If player dragged supply bay onto a specific gantry bay, place it right there!
            if (!autoMerged && preferredInsertIndex > 0 && preferredInsertIndex < _convoy.Units.Count)
            {
                if (_convoy.TryMoveCarriageTo(targetIdx, preferredInsertIndex))
                {
                    targetIdx = preferredInsertIndex;
                }
            }
            else if (autoMerged)
            {
                // Locate the upgraded anchor unit for fusion spark landing
                for (int i = 1; i < _convoy.Units.Count; i++)
                {
                    if (_convoy.Units[i].CarriageType == offer.Type && _convoy.Units[i].Tier >= 2)
                    {
                        targetIdx = i;
                        break;
                    }
                }
            }

            _shopUi.Refresh(_currentWave, _shopModel, _convoy);

            if (autoMerged && spec != null)
            {
                _sfx.PlayFusionWeld();
                _shopUi.PlayBuyDockFx(targetIdx, autoMerged: true, preSources);
                _shopUi.ShowToast($"满编直合完成：聚变为 {spec.DisplayName} (T{spec.Tier})！",
                    WastelandTheme.FusionGold, LedState.Gold);
            }
            else if (spec != null)
            {
                _sfx.PlayDockLatch();
                _shopUi.PlayBuyDockFx(targetIdx, autoMerged: false);
                _shopUi.ShowToast($"已接入 {spec.DisplayName} 至 #{targetIdx + 1} 舱位（-{offer.Price} 废铁）",
                    WastelandTheme.IonBright, LedState.Ion);
            }
        }
        else
        {
            _sfx.PlayErrorBuzz();
            _shopUi.ShowToast("废铁不足或车队龙门轨已满载（可凑 3 节聚变腾槽）！", WastelandTheme.AlertSoft, LedState.Crimson);
        }
    }

    private void HandleShopSell(int unitIndex)
    {
        Vector2 burstPos = _shopUi.GetGantrySlotCenter(unitIndex);
        if (_convoy.TrySellCarriage(unitIndex, out int refund, out string soldName))
        {
            _sfx.PlayDismantle();
            _shopUi.Refresh(_currentWave, _shopModel, _convoy);
            _shopUi.PlayDismantleFx(burstPos);
            _shopUi.ShowToast($"已拆解回收 {soldName}，返还 +{refund} 废铁", WastelandTheme.EmberBright, LedState.Ember);
        }
    }

    private void HandleShopReroll()
    {
        int scrap = _convoy.Scrap;
        int cost = _shopModel.CurrentRerollCost;
        if (_shopModel.TryReroll(ref scrap))
        {
            _convoy.Scrap = scrap;
            _sfx.PlayConveyorReroll();
            _shopUi.Refresh(_currentWave, _shopModel, _convoy);
            _shopUi.PlayRerollFx();
            _shopUi.ShowToast($"补给传送带已刷新（-{cost} 废铁）", WastelandTheme.IonBright, LedState.Ion);
        }
        else
        {
            _sfx.PlayErrorBuzz();
            _shopUi.ShowToast($"废铁不足，刷新补给需要 {cost} 废铁", WastelandTheme.AlertSoft, LedState.Crimson);
        }
    }

    private void HandleShopReorder(int unitIndex, int delta)
    {
        int targetIdx = unitIndex + delta;
        if (_convoy.TryMoveCarriage(unitIndex, delta))
        {
            _sfx.PlayRailSlide();
            _shopUi.Refresh(_currentWave, _shopModel, _convoy);
            _shopUi.PlayReorderFx(targetIdx);
            _shopUi.ShowToast($"模块已移至 #{targetIdx + 1} 舱位，邻位能源管线已重算", WastelandTheme.AuraMint, LedState.Mint);
        }
    }

    private void HandleShopReorderTo(int fromIndex, int toIndex)
    {
        if (_convoy.TryMoveCarriageTo(fromIndex, toIndex))
        {
            _sfx.PlayDockLatch();
            _shopUi.Refresh(_currentWave, _shopModel, _convoy);
            _shopUi.PlayReorderFx(toIndex);
            _shopUi.ShowToast($"龙门拖拽锁止至 #{toIndex + 1} 舱位，光环链路已更新", WastelandTheme.AuraMint, LedState.Mint);
        }
    }

    private void HandleShopMerge(CarriageType type, int fromTier)
    {
        var sourceCenters = _shopUi.CaptureUnitCenters(type, fromTier);
        int anchorIdx = -1;
        for (int i = 1; i < _convoy.Units.Count; i++)
        {
            if (_convoy.Units[i].CarriageType == type && _convoy.Units[i].Tier == fromTier)
            {
                anchorIdx = i;
                break;
            }
        }

        if (_convoy.TryMergeCarriages(type, fromTier, out var upgraded) && upgraded != null)
        {
            _sfx.PlayFusionWeld();
            _shopUi.Refresh(_currentWave, _shopModel, _convoy);
            if (anchorIdx > 0)
            {
                _shopUi.PlayFusionFx(sourceCenters, anchorIdx);
            }
            _shopUi.ShowToast($"三合一聚变完成：{upgraded.DisplayName} (T{upgraded.Tier}) 已锁止并腾出 2 舱位！",
                WastelandTheme.FusionGold, LedState.Gold);
        }
    }

    private static Vector2 ReadMoveInput()
    {
        Vector2 v = Vector2.Zero;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) v.Y -= 1f;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) v.Y += 1f;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) v.X -= 1f;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) v.X += 1f;
        return v.LengthSquared() > 0.01f ? v.Normalized() : Vector2.Zero;
    }
}
