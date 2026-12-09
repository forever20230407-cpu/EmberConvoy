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

    private T AddNode<T>(string name) where T : Node, new() { var n = new T { Name = name }; AddChild(n); return n; }

    public override void _Ready()
    {
        GD.Randomize();
        _ui = new(); (_assets = new()).LoadAll(); _arena = new(GameConfig.ArenaHalfSize);
        (_arenaRenderer = AddNode<ArenaRenderer>("ArenaRenderer")).Initialize(_arena, _assets.ArenaFloorTile, _assets.OuterSandTile);
        (_decals = AddNode<GroundDecalLayer>("GroundDecalLayer")).Initialize();
        (_worldRenderer = AddNode<ConvoyWorldRenderer>("ConvoyWorldRenderer")).Initialize(_assets);
        (_overlayRenderer = AddNode<CombatOverlayRenderer>("CombatOverlayRenderer")).Initialize(_ui.PixelFont);
        _camera = AddNode<CameraRig>("CameraRig"); _camera.Enabled = true; _camera.MakeCurrent();
        (_sfx = AddNode<SoundSystem>("SoundSystem")).Initialize();
        (_hud = AddNode<HudOverlay>("HudOverlay")).Initialize(_ui);
        (_shopUi = AddNode<ShopOverlay>("ShopOverlay")).Initialize(_ui, _assets);
        (_modals = AddNode<EndScreenOverlay>("EndScreenOverlay")).Initialize(_ui);
        WireEvents();
        EnterTitleState();
    }

    private void WireEvents()
    {
        _enemies.OnEnemyKilled += (e, dir) => _combat.HandleEnemyKilled(e, dir, _convoy, _decals);
        _enemies.OnBoomerPrimed += (pos, r) => _combat.SpawnRing(pos, 8f, r, new(1f, 0.36f, 0.16f, 0.62f), 2.5f, 0.42f);
        _enemies.OnBoomerDetonated += (pos, r, eDmg, cDmg) => _combat.HandleBoomerDetonated(pos, r, eDmg, cDmg, _convoy, _enemies, _decals);
        _enemies.OnSpitterFired += _combat.HandleSpitterFired;
        _combat.OnShakeRequested += _camera.AddShake;
        _combat.OnRamImpactAudio += _sfx.PlayRamHit;
        _combat.OnShockwaveAudio += _sfx.PlayShockwave;
        _convoy.OnEngineerScrapGenerated += (pos, amt) => _combat.SpawnFloatingText(pos + new Vector2(0f, -18f), $"+{amt} 废铁", new(1f, 0.88f, 0.36f));
        _convoy.OnUnitDisabled += (pos, spec) =>
        {
            _combat.SpawnExplosionFlash(pos, 10f, 44f, new(1f, 0.45f, 0.16f, 0.95f), 0.30f);
            _combat.SpawnRing(pos, 10f, 68f, new(1f, 0.62f, 0.22f, 0.90f), 4.0f, 0.32f);
            _sfx.PlayShockwave(pos); _camera.AddShake(0.36f);
            if (!spec.IsMainTractor) _combat.SpawnFloatingText(pos, $"{spec.DisplayName} 暂时损毁!", new(1f, 0.42f, 0.32f));
        };

        _modals.OnStartRunClicked += StartNewRun;
        _modals.OnRestartRunClicked += StartNewRun;
        _modals.OnResumeClicked += () => { _sfx.PlayMechSwitch(); SetPaused(false); };
        _modals.OnToggleMuteClicked += () => { _sfx.Muted = !_sfx.Muted; if (!_sfx.Muted) _sfx.PlayMechSwitch(); _modals.UpdatePauseButtons(_sfx.Muted, _camera.ShakeEnabled); };
        _modals.OnToggleShakeClicked += () => { _camera.ShakeEnabled = !_camera.ShakeEnabled; _sfx.PlayMechSwitch(); _modals.UpdatePauseButtons(_sfx.Muted, _camera.ShakeEnabled); };

        _shopUi.OnBuyOfferClicked += HandleShopBuy;
        _shopUi.OnSellCarriageClicked += idx => { if (_convoy.TrySellCarriage(idx, out int r, out string n)) ShopOk(_sfx.PlayDismantle, $"已拆解回收 {n}，返还 +{r} 废铁", PixelUi.EmberBright); };
        _shopUi.OnRerollClicked += HandleShopReroll;
        _shopUi.OnMoveCarriageClicked += (idx, d) => { if (_convoy.TryMoveCarriage(idx, d)) ShopOk(_sfx.PlayRailSlide, $"车厢已移至 #{idx + d + 1} 号位，邻位光环已重算", PixelUi.AuraMint); };
        _shopUi.OnMergeClicked += (t, tier) => { if (_convoy.TryMergeCarriages(t, tier, out var up) && up != null) ShopOk(_sfx.PlayFusionWeld, $"三合一聚变完成：{up.DisplayName} (T{up.Tier}) 已升级并腾出 2 槽位！", PixelUi.FusionGold); };
        _shopUi.OnNextWaveClicked += () => { _sfx.PlayLaunchIgnition(); _shopUi.Close(); BeginWave(_currentWave + 1); };
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && _phase == GamePhase.Combat) SetPaused(!_isPaused);
    }

    public override void _Process(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.05f); _elapsed += dt;
        if (_phase == GamePhase.Combat && !_isPaused)
        {
            _convoy.Update(ReadMoveInput(), Input.IsKeyPressed(Key.Space) || Input.IsKeyPressed(Key.Shift), _arena, _decals, dt);
            _enemies.Update(_convoy, _arena, _decals, dt);
            _combat.Update(_convoy, _enemies, _arena, _decals, dt);
            _decals.Step(dt);
            _camera.UpdateCamera(_convoy.LeadPosition, _convoy.GetConvoyCentroid(), _convoy.LeadVelocity,
                _convoy.Units.Count, _convoy.GetHighestTier(), _convoy.IsNitroActive, _arena.HalfSize, dt);
            _hud.UpdateHud(_convoy, _enemies, dt);
            if (!_convoy.IsMainTractorAlive) EnterGameOver();
            else if (_enemies.Spawner.IsWaveFinished) EnterShopAfterWave();
        }
        _worldRenderer.RenderFrame(_convoy.Units, _enemies.Enemies, _combat.Scraps, _combat.AcidPools, _camera.GlobalPosition, _camera.CurrentZoomScalar, _elapsed, _convoy.IsNitroActive);
        _overlayRenderer.RenderFrame(_convoy.Units, _enemies.Enemies, _combat.Projectiles, _combat.Effects, _phase == GamePhase.Combat);
    }

    private void EnterTitleState()
    {
        _phase = GamePhase.Title; _isPaused = false; _currentWave = 1;
        _convoy.ResetNewRun(); _enemies.ResetNewRun(); _combat.ClearForWaveStart(); _decals.ClearAll();
        _camera.SnapTo(new(-118f, 6f), 2.35f);
        _hud.SetHudVisible(false); _shopUi.Close(); _modals.ShowTitle();
    }

    private void StartNewRun()
    {
        _sfx.PlayLaunchIgnition(); _isPaused = false; _currentWave = 1;
        _convoy.ResetNewRun(); _enemies.ResetNewRun(); _modals.HideAll(); _shopUi.Close();
        BeginWave(1);
    }

    private void BeginWave(int wave)
    {
        _currentWave = wave; _phase = GamePhase.Combat; _isPaused = false;
        _convoy.PrepareForWaveStart(); _decals.ClearAll(); _combat.ClearForWaveStart(); _enemies.StartWave(wave);
        _camera.SnapTo(Vector2.Zero, 1.95f); _hud.SetHudVisible(true);
        var w = _enemies.Spawner.CurrentWave;
        _hud.ShowBanner($"第 {w.WaveNumber} 波出击 · 坚持 {w.WaveDuration:0}s（刷怪 {w.SpawnRate:0.0}/s · 上限 {w.MaxPopulation}）", PixelUi.EmberBright, 2.5f);
    }

    private void EnterShopAfterWave()
    {
        _phase = GamePhase.Shop; _isPaused = false;
        int swept = _combat.CollectAllRemainingScrap(_convoy), bonus = WaveConfig.GetWaveClearBonus(_currentWave);
        _convoy.Scrap += bonus;
        _enemies.ClearAll(); _combat.ClearForWaveStart(); _convoy.PrepareForWaveStart();
        _sfx.PlayWaveClear(); _hud.SetHudVisible(false);
        _shopModel.OpenForWave(); _shopUi.Open(_currentWave, _shopModel, _convoy);
        _shopUi.ShowToast($"第 {_currentWave} 波通关奖励 +{bonus} 废铁{(swept > 0 ? $"（另回收战场废铁 +{swept}）" : "")}", PixelUi.AuraMint);
    }

    private void EnterGameOver()
    {
        _phase = GamePhase.GameOver; _isPaused = false; _hud.SetHudVisible(false); _shopUi.Close();
        _modals.ShowGameOver(_currentWave, _enemies.TotalKills, _convoy.Units);
    }

    private void SetPaused(bool paused)
    {
        _isPaused = paused;
        if (paused) { _sfx.PlayMechSwitch(); _modals.ShowPause(_sfx.Muted, _camera.ShakeEnabled); }
        else _modals.HideAll();
    }

    private void ShopOk(Action sfx, string msg, Color col) { sfx(); _shopUi.Refresh(_currentWave, _shopModel, _convoy); _shopUi.ShowToast(msg, col); }

    private void HandleShopBuy(int slot)
    {
        if (slot < 0 || slot >= _shopModel.Offers.Length || _shopModel.Offers[slot].Sold) return;
        var offer = _shopModel.Offers[slot];
        if (!_convoy.TryBuyCarriage(offer.Type, offer.Price, out bool merged, out var spec))
        {
            _sfx.PlayErrorBuzz(); _shopUi.ShowToast("废铁不足或车队槽位已满（可凑 3 节聚变腾槽）！", PixelUi.AlertSoft); return;
        }
        offer.Sold = true;
        if (spec == null) { _shopUi.Refresh(_currentWave, _shopModel, _convoy); return; }
        if (merged) ShopOk(_sfx.PlayFusionWeld, $"满编直合完成：聚变为 {spec.DisplayName} (T{spec.Tier})！", PixelUi.FusionGold);
        else ShopOk(_sfx.PlayDockLatch, $"已接入 {spec.DisplayName}（-{offer.Price} 废铁）", PixelUi.IonBright);
    }

    private void HandleShopReroll()
    {
        int scrap = _convoy.Scrap, cost = _shopModel.CurrentRerollCost;
        if (_shopModel.TryReroll(ref scrap)) { _convoy.Scrap = scrap; ShopOk(_sfx.PlayConveyorReroll, $"补给商店已刷新（-{cost} 废铁）", PixelUi.IonBright); }
        else { _sfx.PlayErrorBuzz(); _shopUi.ShowToast($"废铁不足，刷新补给需要 {cost} 废铁", PixelUi.AlertSoft); }
    }

    private static Vector2 ReadMoveInput()
    {
        Vector2 v = new(
            (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right) ? 1f : 0f) - (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left) ? 1f : 0f),
            (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down) ? 1f : 0f) - (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up) ? 1f : 0f));
        return v.LengthSquared() > 0.01f ? v.Normalized() : Vector2.Zero;
    }
}
