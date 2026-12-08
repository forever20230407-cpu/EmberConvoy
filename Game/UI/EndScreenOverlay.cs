using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Convoy;
using ConvoyArena.Data;

namespace ConvoyArena.UI;

/// <summary>
/// Wasteland Modularism Title Screen, Pause Terminal, and Black-Box Game Over Diagnostics:
/// - Title: Live arena stage with idling war rig visible on the right + left-bolted 45° armored Command Deck
///   featuring pixel metallic emblem, official 《余烬车队 · EMBER CONVOY》 title, modular brief & Ignition Latch.
/// - Pause: Compact tactical diagnostics terminal with physical status toggle switches.
/// - Game Over: Black-box damage report showing wave reached, kills, and final Convoy Module Chain snapshot.
/// </summary>
public partial class EndScreenOverlay : CanvasLayer
{
    public event Action? OnStartRunClicked;
    public event Action? OnRestartRunClicked;
    public event Action? OnResumeClicked;
    public event Action? OnToggleMuteClicked;
    public event Action? OnToggleShakeClicked;

    private UiSystemContext _ui = null!;
    private Control _root = null!;
    private ColorRect _modalBackdrop = null!;
    private Control _titleStageLayer = null!;
    private Control _titleDeck = null!;

    private CenterContainer _modalCenter = null!;
    private ArmorPanel _pausePanel = null!;
    private MechButton _muteBtn = null!;
    private MechButton _shakeBtn = null!;

    private ArmorPanel _gameOverPanel = null!;
    private Label _goWaveVal = null!;
    private Label _goKillsVal = null!;
    private Label _goFleetVal = null!;
    private HBoxContainer _goChainRow = null!;

    private sealed partial class TitleLeftScrim : Control
    {
        public override void _Draw()
        {
            // Subtle stepped dark-steel gradient scrim on the left half so the live arena + rig stay crisp on the right!
            const int bands = 16;
            float maxW = Size.X * 0.62f;
            float bandW = maxW / bands;
            for (int i = 0; i < bands; i++)
            {
                float f = (float)i / bands;
                float alpha = Mathf.Pow(1f - f, 1.45f) * 0.84f;
                DrawRect(new Rect2(i * bandW, 0f, bandW + 1f, Size.Y), new Color(0.04f, 0.05f, 0.07f, alpha));
            }

            // Crisp tactical framing rail along top & bottom left edge
            DrawRect(new Rect2(0f, 0f, Size.X, 4f), new Color(WastelandTheme.ArmorOutline.R, WastelandTheme.ArmorOutline.G, WastelandTheme.ArmorOutline.B, 0.85f));
            DrawRect(new Rect2(0f, Size.Y - 4f, Size.X, 4f), new Color(WastelandTheme.ArmorOutline.R, WastelandTheme.ArmorOutline.G, WastelandTheme.ArmorOutline.B, 0.85f));
        }
    }

    public void Initialize(UiSystemContext ui)
    {
        _ui = ui;
        Layer = 30;
        ProcessMode = ProcessModeEnum.Always;

        _root = new Control
        {
            Name = "ModalRoot",
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Theme = ui.Theme.BaseTheme,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            Visible = false
        };
        AddChild(_root);

        // 1. Live-Stage Title Layer (scrim on left, live war rig visible on right)
        _titleStageLayer = new Control
        {
            Name = "TitleStageLayer",
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Visible = false
        };
        _root.AddChild(_titleStageLayer);

        var leftScrim = new TitleLeftScrim
        {
            AnchorRight = 1f,
            AnchorBottom = 1f,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _titleStageLayer.AddChild(leftScrim);

        BuildTitleCommandDeck(_titleStageLayer);

        // 2. Modal Backdrop & Center Host (for Pause & Game Over)
        _modalBackdrop = new ColorRect
        {
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Color = new Color(0.03f, 0.04f, 0.06f, 0.78f),
            MouseFilter = Control.MouseFilterEnum.Stop,
            Visible = false
        };
        _root.AddChild(_modalBackdrop);

        _modalCenter = new CenterContainer
        {
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Visible = false
        };
        _root.AddChild(_modalCenter);

        BuildPauseTerminal(_modalCenter);
        BuildGameOverTerminal(_modalCenter);
    }

    private void BuildTitleCommandDeck(Control parent)
    {
        var deck = ArmorPanel.Create(
            _ui.Atlas,
            _ui.Theme,
            panelKey: "panel_armor_main",
            sliceMargin: 28f,
            padX: 26f,
            padY: 22f,
            headerTag: "SYS.ONLINE // MODULAR WAR-RIG TERMINAL",
            led: LedState.Ember,
            accentColor: WastelandTheme.EmberCore,
            drawSideLugs: true);

        deck.AnchorLeft = 0f;
        deck.AnchorTop = 0.5f;
        deck.AnchorBottom = 0.5f;
        deck.OffsetLeft = 48f;
        deck.OffsetRight = 564f;
        deck.OffsetTop = -268f;
        deck.OffsetBottom = 268f;
        _titleDeck = deck;
        parent.AddChild(deck);

        var body = deck.Body;
        body.AddThemeConstantOverride("separation", 12);

        // Emblem + Brand Identity Block
        var brandRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        brandRow.AddThemeConstantOverride("separation", 14);
        body.AddChild(brandRow);

        var emblem = new TextureRect
        {
            Texture = _ui.Atlas.Get("emblem_ember_convoy"),
            CustomMinimumSize = new Vector2(96f, 48f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        brandRow.AddChild(emblem);

        var titleCol = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        titleCol.AddThemeConstantOverride("separation", 4);
        brandRow.AddChild(titleCol);

        var mainTitle = _ui.Theme.CreatePixelLabel("余烬车队", 36, WastelandTheme.EmberBright);
        titleCol.AddChild(mainTitle);

        var enSub = _ui.Theme.CreatePixelLabel("EMBER CONVOY  ·  WASTELAND RIG", 12, WastelandTheme.IonCore, useNumeric: true);
        titleCol.AddChild(enSub);

        body.AddChild(UiFactory.CreateHazardStrip(_ui.Atlas, 8f));

        // Worldview & Core Loop Modular Briefing
        var briefPanel = ArmorPanel.Create(
            _ui.Atlas,
            _ui.Theme,
            panelKey: "panel_inspector",
            sliceMargin: 24f,
            padX: 14f,
            padY: 12f,
            headerTag: "战术简报 // MISSION BRIEF",
            led: LedState.Ion,
            accentColor: WastelandTheme.IonCore);
        body.AddChild(briefPanel);

        briefPanel.Body.AddThemeConstantOverride("separation", 8);
        AddBriefLine(briefPanel.Body, "icon_convoy", "牵引作战", "驾驶重装主车头突围尸潮，急转漂移触发尾车甩尾绞杀。");
        AddBriefLine(briefPanel.Body, "icon_fusion", "模块装配", "每波后进入龙门装配平台，自由拖挂调序、激活邻位光环并三合一聚变升阶。");
        AddBriefLine(briefPanel.Body, "icon_nitro", "氮气冲撞", "按住 Space / Shift 释放余烬氮气过载，撞碎尸群防线并回收废铁。");

        // Keycap compact strip
        var keyRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        keyRow.AddThemeConstantOverride("separation", 14);
        body.AddChild(keyRow);
        keyRow.AddChild(UiFactory.CreateKeycapHint(_ui.Theme, "WASD", "驾驶转向"));
        keyRow.AddChild(UiFactory.CreateKeycapHint(_ui.Theme, "SPACE", "氮气冲撞"));
        keyRow.AddChild(UiFactory.CreateKeycapHint(_ui.Theme, "ESC", "战术暂停"));

        var spacer = new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        body.AddChild(spacer);

        // Primary Ember Energy Ignition Master Latch
        var startBtn = MechButton.Create(
            _ui.Atlas,
            _ui.Theme,
            "点火出击 · 启动车队",
            MechButtonTone.Ember,
            iconKey: "icon_launch",
            hotkeyTag: "ENTER",
            fontSize: 18,
            padX: 20f,
            padY: 12f,
            showLed: true);
        startBtn.CustomMinimumSize = new Vector2(0f, 54f);
        startBtn.Material = _ui.Atlas.CreateArmorSheenMaterial(new Color(1f, 0.94f, 0.72f, 0.24f), 0.55f, 3.6f);
        startBtn.Pressed += () =>
        {
            _ui.Fx.EmitSparks(startBtn.GetGlobalRect().GetCenter(), WastelandTheme.EmberCore, 16, 220f, 0.30f);
            OnStartRunClicked?.Invoke();
        };
        body.AddChild(startBtn);

        // Right-bottom live war-rig callout badge over the open arena
        var rigBadge = ArmorPanel.Create(
            _ui.Atlas,
            _ui.Theme,
            panelKey: "panel_armor_sub",
            sliceMargin: 20f,
            padX: 12f,
            padY: 8f,
            headerTag: "UNIT #01 STANDBY",
            led: LedState.Ember,
            accentColor: WastelandTheme.EmberBright);
        rigBadge.AnchorLeft = 1f;
        rigBadge.AnchorRight = 1f;
        rigBadge.AnchorTop = 1f;
        rigBadge.AnchorBottom = 1f;
        rigBadge.OffsetLeft = -286f;
        rigBadge.OffsetRight = -26f;
        rigBadge.OffsetTop = -98f;
        rigBadge.OffsetBottom = -24f;
        rigBadge.MouseFilter = Control.MouseFilterEnum.Ignore;
        parent.AddChild(rigBadge);

        rigBadge.Body.AddThemeConstantOverride("separation", 2);
        rigBadge.Body.AddChild(_ui.Theme.CreatePixelLabel("破城战犀 · 重装甲牵引车头", 13, WastelandTheme.TextPrimary));
        rigBadge.Body.AddChild(_ui.Theme.CreateBodyLabel("装甲 320 · 离子盾 90 · 引擎待命", 12, WastelandTheme.TextSecondary));
    }

    private void AddBriefLine(VBoxContainer parent, string iconKey, string heading, string desc)
    {
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 10);
        parent.AddChild(row);

        var icon = _ui.Atlas.CreateIcon(iconKey, 22f);
        icon.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        row.AddChild(icon);

        var col = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 2);
        row.AddChild(col);

        col.AddChild(_ui.Theme.CreatePixelLabel(heading, 13, WastelandTheme.EmberBright));
        col.AddChild(_ui.Theme.CreateBodyLabel(desc, 12, WastelandTheme.TextSecondary, wrap: true));
    }

    private void BuildPauseTerminal(Control parent)
    {
        _pausePanel = ArmorPanel.Create(
            _ui.Atlas,
            _ui.Theme,
            panelKey: "panel_armor_main",
            sliceMargin: 28f,
            padX: 24f,
            padY: 20f,
            headerTag: "SYSTEM PAUSED // 战术挂起终端",
            led: LedState.Ion,
            accentColor: WastelandTheme.IonCore,
            drawSideLugs: true);
        _pausePanel.CustomMinimumSize = new Vector2(390f, 0f);
        _pausePanel.Visible = false;
        parent.AddChild(_pausePanel);

        var v = _pausePanel.Body;
        v.AddThemeConstantOverride("separation", 10);

        v.AddChild(_ui.Theme.CreatePixelLabel("作战已暂停", 24, WastelandTheme.TextPrimary, HorizontalAlignment.Center));
        v.AddChild(UiFactory.CreatePixelDivider());

        var resumeBtn = MechButton.Create(
            _ui.Atlas, _ui.Theme, "恢复作战", MechButtonTone.Ember,
            iconKey: "icon_launch", hotkeyTag: "ESC", fontSize: 15, padX: 16f, padY: 10f, showLed: true);
        resumeBtn.Pressed += () => OnResumeClicked?.Invoke();
        v.AddChild(resumeBtn);

        _muteBtn = MechButton.Create(
            _ui.Atlas, _ui.Theme, "声学模块：在线", MechButtonTone.Ion,
            fontSize: 14, padX: 14f, padY: 8f, showLed: true);
        _muteBtn.Pressed += () => OnToggleMuteClicked?.Invoke();
        v.AddChild(_muteBtn);

        _shakeBtn = MechButton.Create(
            _ui.Atlas, _ui.Theme, "冲击震动：开启", MechButtonTone.Ion,
            fontSize: 14, padX: 14f, padY: 8f, showLed: true);
        _shakeBtn.Pressed += () => OnToggleShakeClicked?.Invoke();
        v.AddChild(_shakeBtn);

        v.AddChild(UiFactory.CreatePixelDivider());

        var restartBtn = MechButton.Create(
            _ui.Atlas, _ui.Theme, "重置本局作战", MechButtonTone.Danger,
            iconKey: "icon_reroll", fontSize: 14, padX: 14f, padY: 8f, showLed: true);
        restartBtn.Pressed += () => OnRestartRunClicked?.Invoke();
        v.AddChild(restartBtn);
    }

    private void BuildGameOverTerminal(Control parent)
    {
        _gameOverPanel = ArmorPanel.Create(
            _ui.Atlas,
            _ui.Theme,
            panelKey: "panel_armor_alert",
            sliceMargin: 28f,
            padX: 26f,
            padY: 22f,
            headerTag: "BLACK-BOX // 牵引主核失联",
            led: LedState.Crimson,
            accentColor: WastelandTheme.AlertCrimson,
            drawSideLugs: true);
        _gameOverPanel.CustomMinimumSize = new Vector2(520f, 0f);
        _gameOverPanel.Visible = false;
        parent.AddChild(_gameOverPanel);

        var v = _gameOverPanel.Body;
        v.AddThemeConstantOverride("separation", 12);

        v.AddChild(_ui.Theme.CreatePixelLabel("主车头已被摧毁", 26, WastelandTheme.AlertSoft, HorizontalAlignment.Center));
        v.AddChild(UiFactory.CreateHazardStrip(_ui.Atlas, 8f));

        // 3 Telemetry Metric Pods
        var statGrid = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        statGrid.AddThemeConstantOverride("separation", 10);
        v.AddChild(statGrid);

        _goWaveVal = AddTelemetryStatPod(statGrid, "icon_wave", "抵达波次", "W-01", WastelandTheme.EmberBright);
        _goKillsVal = AddTelemetryStatPod(statGrid, "icon_skull", "累计清除", "0", WastelandTheme.AlertSoft);
        _goFleetVal = AddTelemetryStatPod(statGrid, "icon_convoy", "最终编队", "1+0", WastelandTheme.IonCore);

        // Final Convoy Module Chain snapshot
        var chainBox = ArmorPanel.Create(
            _ui.Atlas, _ui.Theme,
            panelKey: "panel_inspector", sliceMargin: 24f, padX: 12f, padY: 10f,
            headerTag: "FINAL CONVOY CHAIN // 最终编组档案",
            led: LedState.Ember, accentColor: WastelandTheme.EmberCore);
        v.AddChild(chainBox);

        _goChainRow = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _goChainRow.AddThemeConstantOverride("separation", 4);
        chainBox.Body.AddChild(_goChainRow);

        var retryBtn = MechButton.Create(
            _ui.Atlas, _ui.Theme, "重新部署车队", MechButtonTone.Ember,
            iconKey: "icon_launch", hotkeyTag: "ENTER", fontSize: 16, padX: 18f, padY: 10f, showLed: true);
        retryBtn.CustomMinimumSize = new Vector2(0f, 48f);
        retryBtn.Pressed += () =>
        {
            _ui.Fx.EmitSparks(retryBtn.GetGlobalRect().GetCenter(), WastelandTheme.EmberCore, 16, 220f, 0.30f);
            OnRestartRunClicked?.Invoke();
        };
        v.AddChild(retryBtn);
    }

    private Label AddTelemetryStatPod(HBoxContainer parent, string iconKey, string caption, string initial, Color valueCol)
    {
        var pod = ArmorPanel.Create(_ui.Atlas, _ui.Theme, "panel_armor_sub", 20f, 10f, 8f);
        pod.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        parent.AddChild(pod);

        var top = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        top.AddThemeConstantOverride("separation", 6);
        pod.Body.AddChild(top);
        top.AddChild(_ui.Atlas.CreateIcon(iconKey, 16f));
        top.AddChild(_ui.Theme.CreateBodyLabel(caption, 12, WastelandTheme.TextSecondary));

        var val = _ui.Theme.CreatePixelLabel(initial, 20, valueCol, HorizontalAlignment.Center, useNumeric: true);
        pod.Body.AddChild(val);
        return val;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!_root.Visible) return;
        if (@event is InputEventKey key && key.Pressed && !key.Echo &&
            (key.Keycode == Key.Enter || key.Keycode == Key.KpEnter || key.Keycode == Key.Space))
        {
            if (_titleStageLayer.Visible)
            {
                OnStartRunClicked?.Invoke();
                GetViewport().SetInputAsHandled();
            }
            else if (_gameOverPanel.Visible)
            {
                OnRestartRunClicked?.Invoke();
                GetViewport().SetInputAsHandled();
            }
        }
    }

    public void ShowTitle()
    {
        _root.Visible = true;
        _titleStageLayer.Visible = true;
        _modalBackdrop.Visible = false;
        _modalCenter.Visible = false;
        _pausePanel.Visible = false;
        _gameOverPanel.Visible = false;
        UiAnim.PlayPanelReveal(_titleDeck, 0.22f);
    }

    public void ShowPause(bool muted, bool shakeEnabled)
    {
        _root.Visible = true;
        _titleStageLayer.Visible = false;
        _modalBackdrop.Visible = true;
        _modalCenter.Visible = true;
        _pausePanel.Visible = true;
        _gameOverPanel.Visible = false;
        UpdatePauseButtons(muted, shakeEnabled);
        UiAnim.PlayPanelReveal(_pausePanel, 0.16f);
    }

    public void UpdatePauseButtons(bool muted, bool shakeEnabled)
    {
        _muteBtn.SetCaption(muted ? "声学模块：静音" : "声学模块：在线");
        _muteBtn.SetTone(muted ? MechButtonTone.Neutral : MechButtonTone.Ion, 14f, 8f);

        _shakeBtn.SetCaption(shakeEnabled ? "冲击震动：开启" : "冲击震动：关闭");
        _shakeBtn.SetTone(shakeEnabled ? MechButtonTone.Ion : MechButtonTone.Neutral, 14f, 8f);
    }

    public void ShowGameOver(int waveReached, int totalKills, IReadOnlyList<ConvoyUnit> finalUnits)
    {
        _root.Visible = true;
        _titleStageLayer.Visible = false;
        _modalBackdrop.Visible = true;
        _modalCenter.Visible = true;
        _pausePanel.Visible = false;
        _gameOverPanel.Visible = true;

        int carriages = Mathf.Max(0, finalUnits.Count - 1);
        _goWaveVal.Text = $"W-{waveReached:00}";
        _goKillsVal.Text = totalKills.ToString();
        _goFleetVal.Text = $"1+{carriages}";

        RebuildFinalChain(finalUnits);
        UiAnim.PlayPanelReveal(_gameOverPanel, 0.20f);
    }

    private void RebuildFinalChain(IReadOnlyList<ConvoyUnit> units)
    {
        for (int i = _goChainRow.GetChildCount() - 1; i >= 0; i--)
        {
            var c = _goChainRow.GetChild(i);
            _goChainRow.RemoveChild(c);
            c.QueueFree();
        }

        for (int i = 0; i < units.Count; i++)
        {
            if (i > 0)
            {
                var cpl = new TextureRect
                {
                    Texture = _ui.Atlas.Get("coupler_hitch_active"),
                    CustomMinimumSize = new Vector2(18f, 16f),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                    SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                _goChainRow.AddChild(cpl);
            }

            var u = units[i];
            var badge = ArmorPanel.Create(
                _ui.Atlas, _ui.Theme,
                u.IsMainTractor ? "panel_slot_tractor" : "panel_slot_active",
                24f, 6f, 6f);
            badge.CustomMinimumSize = new Vector2(52f, 52f);
            _goChainRow.AddChild(badge);

            badge.Body.AddThemeConstantOverride("separation", 3);
            var ic = _ui.Atlas.CreateIcon(
                u.IsMainTractor ? "icon_convoy" : GetRoleIconKey(u.CarriageType),
                20f);
            ic.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
            badge.Body.AddChild(ic);

            string tag = u.IsMainTractor ? "CMD" : $"T{u.Tier}";
            Color tagCol = u.IsMainTractor ? WastelandTheme.EmberBright : WastelandTheme.GetTierEnergyColor(u.Tier);
            badge.Body.AddChild(_ui.Theme.CreatePixelLabel(tag, 10, tagCol, HorizontalAlignment.Center, useNumeric: true));
        }
    }

    private static string GetRoleIconKey(CarriageType type) => type switch
    {
        CarriageType.Gun => "icon_role_gun",
        CarriageType.Saw => "icon_role_saw",
        CarriageType.Gen => "icon_role_gen",
        CarriageType.Sup => "icon_role_sup",
        _ => "icon_convoy"
    };

    public void HideAll()
    {
        _root.Visible = false;
    }
}
