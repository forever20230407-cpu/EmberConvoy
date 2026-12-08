using Godot;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Enemies;

namespace ConvoyArena.UI;

/// <summary>
/// Wasteland Modularism Combat HUD:
/// - Top-Left: Coupled Hardware Vitals Pod (Segmented Energy Cell HP / Shield / Nitro) + Scrap Counter Pod
/// - Top-Center: Armored Wave Tactical Module (Segmented Countdown Chain + Iconified Telemetry)
/// - Bottom-Left: Live Convoy Module Chain Strip (Tractor + attached carriages, live HP/aura/disabled LEDs)
/// - Center-Top: Armored Tactical Wave Banner (180ms slide reveal)
/// - Bottom-Center: Compact Pixel Keycap Controls Hint (softly fades after 6s so battlefield stays clear)
/// </summary>
public partial class HudOverlay : CanvasLayer
{
    private UiSystemContext _ui = null!;
    private Control _root = null!;

    private ArmorPanel _vitalsPod = null!;
    private SegmentedEnergyBar _hpBar = null!;
    private Label _hpValLabel = null!;
    private SegmentedEnergyBar _shieldBar = null!;
    private Label _shieldValLabel = null!;
    private SegmentedEnergyBar _nitroBar = null!;
    private Label _nitroValLabel = null!;
    private Label _scrapValLabel = null!;

    private ArmorPanel _wavePod = null!;
    private Label _waveBadgeLabel = null!;
    private Label _waveTimerLabel = null!;
    private SegmentedEnergyBar _waveTimeBar = null!;
    private Label _popValLabel = null!;
    private Label _rateValLabel = null!;
    private Label _killsValLabel = null!;

    private ConvoyChainHudStrip _chainStrip = null!;

    private ArmorPanel _bannerPanel = null!;
    private Label _bannerLabel = null!;
    private float _bannerTimer;

    private HBoxContainer _hintRow = null!;
    private float _waveHintElapsed;

    private int _lastScrap = -1;

    public void Initialize(UiSystemContext ui)
    {
        _ui = ui;
        Layer = 10;

        _root = new Control
        {
            Name = "HudRoot",
            AnchorRight = 1f,
            AnchorBottom = 1f,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Theme = ui.Theme.BaseTheme,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest
        };
        AddChild(_root);

        BuildTopLeftHardwarePods();
        BuildTopCenterWaveModule();
        BuildBottomLeftConvoyChain();
        BuildCenterBanner();
        BuildBottomKeycapHints();
    }

    private void BuildTopLeftHardwarePods()
    {
        var cluster = new HBoxContainer
        {
            Position = new Vector2(14f, 12f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        cluster.AddThemeConstantOverride("separation", 0);
        _root.AddChild(cluster);

        // Pod A: Main Tractor Vitals (Segmented Energy Cell Chains)
        _vitalsPod = ArmorPanel.Create(
            _ui.Atlas, _ui.Theme,
            panelKey: "panel_armor_sub",
            sliceMargin: 20f, padX: 12f, padY: 8f,
            headerTag: "RIG-01 // 主车核心",
            led: LedState.Ember,
            accentColor: WastelandTheme.EmberCore);
        _vitalsPod.CustomMinimumSize = new Vector2(286f, 0f);
        _vitalsPod.MouseFilter = Control.MouseFilterEnum.Ignore;
        cluster.AddChild(_vitalsPod);

        _vitalsPod.Body.AddThemeConstantOverride("separation", 5);

        // HP Row
        (_hpBar, _hpValLabel) = AddEnergyBarRow(
            _vitalsPod.Body, "icon_convoy", 14,
            WastelandTheme.EmberCore, WastelandTheme.EmberBright,
            barHeight: 16f, alertThreshold: 0.30f);

        // Shield Row
        (_shieldBar, _shieldValLabel) = AddEnergyBarRow(
            _vitalsPod.Body, "icon_shield", 10,
            WastelandTheme.IonCore, WastelandTheme.IonBright,
            barHeight: 12f, alertThreshold: 0f);
        _shieldBar.EnableAlertPulse = false;

        // Nitro Row
        (_nitroBar, _nitroValLabel) = AddEnergyBarRow(
            _vitalsPod.Body, "icon_nitro", 12,
            WastelandTheme.FusionGold, WastelandTheme.FusionBright,
            barHeight: 12f, alertThreshold: 0f);
        _nitroBar.EnableAlertPulse = false;

        // Mechanical hitch coupler joining Vitals Pod <-> Scrap Resource Pod!
        var coupler = new TextureRect
        {
            Texture = _ui.Atlas.Get("coupler_hitch_active"),
            CustomMinimumSize = new Vector2(20f, 16f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        cluster.AddChild(coupler);

        // Pod B: Scrap Resource Pod
        var scrapPod = ArmorPanel.Create(
            _ui.Atlas, _ui.Theme,
            panelKey: "panel_armor_sub",
            sliceMargin: 20f, padX: 10f, padY: 8f,
            headerTag: "SCRAP",
            led: LedState.Gold,
            accentColor: WastelandTheme.FusionGold);
        scrapPod.CustomMinimumSize = new Vector2(106f, 0f);
        scrapPod.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        scrapPod.MouseFilter = Control.MouseFilterEnum.Ignore;
        cluster.AddChild(scrapPod);

        var scrapRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        scrapRow.AddThemeConstantOverride("separation", 6);
        scrapPod.Body.AddChild(scrapRow);

        scrapRow.AddChild(_ui.Atlas.CreateIcon("icon_scrap", 20f));
        _scrapValLabel = _ui.Theme.CreatePixelLabel("0", 18, WastelandTheme.FusionGold, HorizontalAlignment.Right, useNumeric: true);
        scrapRow.AddChild(_scrapValLabel);
    }

    private (SegmentedEnergyBar Bar, Label ValLabel) AddEnergyBarRow(
        VBoxContainer parent,
        string iconKey,
        int segments,
        Color fill,
        Color bright,
        float barHeight,
        float alertThreshold)
    {
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 6);
        parent.AddChild(row);

        var ic = _ui.Atlas.CreateIcon(iconKey, 16f);
        ic.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(ic);

        var bar = new SegmentedEnergyBar
        {
            SegmentCount = segments,
            FillColor = fill,
            BrightColor = bright,
            AlertThresholdRatio = alertThreshold,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            CustomMinimumSize = new Vector2(150f, barHeight)
        };
        row.AddChild(bar);

        var val = _ui.Theme.CreatePixelLabel("100", 11, WastelandTheme.TextPrimary, HorizontalAlignment.Right, useNumeric: true);
        val.CustomMinimumSize = new Vector2(68f, 0f);
        val.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(val);

        return (bar, val);
    }

    private void BuildTopCenterWaveModule()
    {
        var anchor = new CenterContainer
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            OffsetTop = 12f,
            OffsetBottom = 104f,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _root.AddChild(anchor);

        _wavePod = ArmorPanel.Create(
            _ui.Atlas, _ui.Theme,
            panelKey: "panel_armor_sub",
            sliceMargin: 20f, padX: 16f, padY: 8f,
            drawSideLugs: true);
        _wavePod.CustomMinimumSize = new Vector2(368f, 0f);
        _wavePod.MouseFilter = Control.MouseFilterEnum.Ignore;
        anchor.AddChild(_wavePod);

        _wavePod.Body.AddThemeConstantOverride("separation", 5);

        // Top row: WAVE 01 + Countdown
        var topRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        topRow.AddThemeConstantOverride("separation", 8);
        _wavePod.Body.AddChild(topRow);

        topRow.AddChild(_ui.Atlas.CreateIcon("icon_wave", 18f));
        _waveBadgeLabel = _ui.Theme.CreatePixelLabel("第 1 波 · WAVE 01", 14, WastelandTheme.EmberBright);
        _waveBadgeLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        topRow.AddChild(_waveBadgeLabel);

        _waveTimerLabel = _ui.Theme.CreatePixelLabel("28.0s", 16, WastelandTheme.TextPrimary, HorizontalAlignment.Right, useNumeric: true);
        topRow.AddChild(_waveTimerLabel);

        // Segmented Wave Countdown Chain
        _waveTimeBar = new SegmentedEnergyBar
        {
            SegmentCount = 20,
            FillColor = WastelandTheme.EmberCore,
            BrightColor = WastelandTheme.EmberBright,
            AlertThresholdRatio = 0.20f,
            CustomMinimumSize = new Vector2(332f, 12f)
        };
        _wavePod.Body.AddChild(_waveTimeBar);

        // Bottom compact iconified spawner telemetry row
        var statsRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        statsRow.AddThemeConstantOverride("separation", 14);
        _wavePod.Body.AddChild(statsRow);

        _popValLabel = AddTelemetryPill(statsRow, "icon_skull", "0/24", WastelandTheme.TextSecondary);
        _rateValLabel = AddTelemetryPill(statsRow, "icon_wave", "1.6/s", WastelandTheme.IonBright);
        _killsValLabel = AddTelemetryPill(statsRow, "icon_role_saw", "击杀 0", WastelandTheme.EmberBright);
    }

    private Label AddTelemetryPill(HBoxContainer parent, string iconKey, string text, Color col)
    {
        var box = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 4);
        parent.AddChild(box);
        box.AddChild(_ui.Atlas.CreateIcon(iconKey, 13f));
        var lbl = _ui.Theme.CreatePixelLabel(text, 11, col, useNumeric: false);
        box.AddChild(lbl);
        return lbl;
    }

    private void BuildBottomLeftConvoyChain()
    {
        _chainStrip = new ConvoyChainHudStrip
        {
            Name = "ConvoyChainHudStrip",
            AnchorLeft = 0f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetLeft = 14f,
            OffsetTop = -92f,
            OffsetBottom = -14f
        };
        _chainStrip.Initialize(_ui.Atlas, _ui.Theme);
        _root.AddChild(_chainStrip);
    }

    private void BuildCenterBanner()
    {
        var anchor = new CenterContainer
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            OffsetTop = 114f,
            OffsetBottom = 166f,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _root.AddChild(anchor);

        _bannerPanel = ArmorPanel.Create(
            _ui.Atlas, _ui.Theme,
            panelKey: "panel_armor_sub",
            sliceMargin: 20f, padX: 20f, padY: 8f,
            drawSideLugs: true);
        _bannerPanel.Visible = false;
        _bannerPanel.MouseFilter = Control.MouseFilterEnum.Ignore;
        anchor.AddChild(_bannerPanel);

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 8);
        _bannerPanel.Body.AddChild(row);
        row.AddChild(_ui.Atlas.CreateIcon("icon_launch", 16f));

        _bannerLabel = _ui.Theme.CreatePixelLabel("", 15, WastelandTheme.EmberBright, HorizontalAlignment.Center);
        row.AddChild(_bannerLabel);
    }

    private void BuildBottomKeycapHints()
    {
        var anchor = new CenterContainer
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetTop = -34f,
            OffsetBottom = -8f,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _root.AddChild(anchor);

        _hintRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _hintRow.AddThemeConstantOverride("separation", 18);
        anchor.AddChild(_hintRow);

        _hintRow.AddChild(UiFactory.CreateKeycapHint(_ui.Theme, "WASD", "驾驶转向"));
        _hintRow.AddChild(UiFactory.CreateKeycapHint(_ui.Theme, "SPACE", "氮气冲撞"));
        _hintRow.AddChild(UiFactory.CreateKeycapHint(_ui.Theme, "DRIFT", "急转甩尾绞杀"));
        _hintRow.AddChild(UiFactory.CreateKeycapHint(_ui.Theme, "ESC", "暂停"));
    }

    public void SetHudVisible(bool visible)
    {
        if (_root != null) _root.Visible = visible;
        if (visible)
        {
            _waveHintElapsed = 0f;
            if (_hintRow != null) _hintRow.Modulate = new Color(1f, 1f, 1f, 0.88f);
        }
    }

    public void ShowBanner(string text, Color color, float duration = 2.4f)
    {
        _bannerLabel.Text = text;
        _bannerLabel.AddThemeColorOverride("font_color", color);
        _bannerPanel.Visible = true;
        _bannerTimer = duration;
        UiAnim.PlayPanelReveal(_bannerPanel, UiAnim.BannerDuration);
    }

    public void UpdateHud(ConvoyController convoy, EnemySystem enemies, float dt)
    {
        if (_bannerTimer > 0f)
        {
            _bannerTimer -= dt;
            if (_bannerTimer <= 0f)
            {
                _bannerPanel.Visible = false;
            }
        }

        // Gently fade bottom keycap hint to unobtrusive 0.34 alpha after 6s into the wave
        _waveHintElapsed += dt;
        if (_waveHintElapsed > 6.0f && _hintRow != null)
        {
            float targetA = Mathf.Lerp(0.88f, 0.34f, Mathf.Clamp((_waveHintElapsed - 6.0f) / 2.2f, 0f, 1f));
            _hintRow.Modulate = new Color(1f, 1f, 1f, targetA);
        }

        // Scrap pop feedback
        if (convoy.Scrap != _lastScrap)
        {
            if (_lastScrap >= 0 && convoy.Scrap > _lastScrap)
            {
                UiAnim.PlayCounterPop(_scrapValLabel, WastelandTheme.FusionBright, 0.18f);
            }
            _lastScrap = convoy.Scrap;
            _scrapValLabel.Text = convoy.Scrap.ToString();
        }

        var tractor = convoy.MainTractor;
        if (tractor != null)
        {
            _hpBar.SetValues(tractor.Hp, tractor.MaxHp);
            _hpValLabel.Text = $"{Mathf.CeilToInt(tractor.Hp)}/{Mathf.CeilToInt(tractor.MaxHp)}";

            float hpRatio = tractor.Hp / Mathf.Max(1f, tractor.MaxHp);
            _vitalsPod.SetLed(hpRatio <= 0.30f ? LedState.Crimson : LedState.Ember);

            _shieldBar.SetValues(tractor.Shield, Mathf.Max(1f, tractor.MaxShield));
            _shieldValLabel.Text = $"{Mathf.CeilToInt(tractor.Shield)}";
        }

        _nitroBar.SetValues(convoy.NitroFuel, 100f);
        _nitroBar.OverdriveGlow = convoy.IsNitroActive;
        _nitroValLabel.Text = $"{Mathf.RoundToInt(convoy.NitroFuel)}%";

        var wave = enemies.Spawner.CurrentWave;
        float rem = enemies.Spawner.RemainingTime;
        _waveBadgeLabel.Text = $"第 {wave.WaveNumber} 波  ·  W-{wave.WaveNumber:00}";
        _waveTimerLabel.Text = $"{rem:0.0}s";
        _waveTimerLabel.AddThemeColorOverride("font_color", rem <= 5.0f ? WastelandTheme.AlertSoft : WastelandTheme.TextPrimary);
        _waveTimeBar.SetValues(rem, Mathf.Max(0.1f, wave.WaveDuration), snapTrail: true);

        _popValLabel.Text = $"{enemies.ActiveCount}/{wave.MaxPopulation}";
        _rateValLabel.Text = $"{wave.SpawnRate:0.0}/s";
        _killsValLabel.Text = $"击杀 {enemies.WaveKills}";

        _chainStrip.UpdateChain(convoy, dt);
    }
}
