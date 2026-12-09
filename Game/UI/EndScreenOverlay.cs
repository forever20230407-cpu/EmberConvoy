using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Convoy;

namespace ConvoyArena.UI;

public partial class EndScreenOverlay : CanvasLayer
{
    public event Action? OnStartRunClicked, OnRestartRunClicked, OnResumeClicked, OnToggleMuteClicked, OnToggleShakeClicked;

    private PixelUi _ui = null!;
    private Control _root = null!, _titleLayer = null!;
    private ColorRect _modalBg = null!;
    private CenterContainer _modalCenter = null!;
    private PanelContainer _pausePanel = null!, _gameOverPanel = null!;
    private Button _muteBtn = null!, _shakeBtn = null!;
    private Label _goWaveLbl = null!, _goKillsLbl = null!, _goFleetLbl = null!;
    private HBoxContainer _goChainRow = null!;

    public void Initialize(PixelUi ui)
    {
        _ui = ui; Layer = 30; ProcessMode = ProcessModeEnum.Always;
        _root = PixelUi.Add(this, ui.Root("ModalRoot"));

        BuildTitleLayer();
        _modalBg = PixelUi.Add(_root, new ColorRect { AnchorRight = 1f, AnchorBottom = 1f, Color = new(0.03f, 0.04f, 0.06f, 0.78f), Visible = false });
        _modalCenter = PixelUi.Add(_root, new CenterContainer { AnchorRight = 1f, AnchorBottom = 1f, Visible = false });
        BuildPausePanel();
        BuildGameOverPanel();
    }

    private void BuildTitleLayer()
    {
        _titleLayer = PixelUi.Add(_root, new Control { AnchorRight = 1f, AnchorBottom = 1f, Visible = false });
        var deck = PixelUi.Add(_titleLayer, _ui.Panel("panel_armor_main", 28f, 26f, 22f, out var body, 12));
        deck.AnchorTop = deck.AnchorBottom = 0.5f;
        deck.OffsetLeft = 48f; deck.OffsetRight = 540f; deck.OffsetTop = -240f; deck.OffsetBottom = 240f;

        var brand = PixelUi.Add(body, PixelUi.HBox(14, passInput: true));
        brand.AddChild(_ui.Icon("emblem_ember_convoy", 92f, 46f));
        var titleCol = PixelUi.Add(brand, PixelUi.VBox(4, true, true));
        titleCol.AddChild(_ui.Lbl("余烬车队", 34, PixelUi.EmberBright));
        titleCol.AddChild(_ui.Lbl("EMBER CONVOY · WASTELAND RIG", 11, PixelUi.IonCore, numeric: true));
        body.AddChild(_ui.Hazard(8f));

        PixelUi.Add(body, _ui.Panel("panel_inspector", 24f, 14f, 12f, out var bb, 8, true));
        bb.AddChild(_ui.Lbl("▸ 驾驶重装牵引车突围尸潮，急转甩尾绞杀敌人。", 13, PixelUi.TextSecondary, false, wrap: true));
        bb.AddChild(_ui.Lbl("▸ 每波后进入车队商店，挂接车厢、调序光环并三合一升阶。", 13, PixelUi.TextSecondary, false, wrap: true));
        bb.AddChild(_ui.Lbl("▸ 按住 SPACE / SHIFT 氮气冲撞，撞碎尸群回收废铁。", 13, PixelUi.TextSecondary, false, wrap: true));

        var keys = PixelUi.Add(body, PixelUi.HBox(14, passInput: true));
        keys.AddChild(_ui.Keycap("WASD", "转向")); keys.AddChild(_ui.Keycap("SPACE", "氮气")); keys.AddChild(_ui.Keycap("ESC", "暂停"));
        body.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
        PixelUi.Add(body, _ui.Btn("点火出击 · 启动车队 [ENTER]", UiTone.Ember, "icon_launch", 17, 18f, 12f, () => OnStartRunClicked?.Invoke())).CustomMinimumSize = new(0f, 52f);
    }

    private void BuildPausePanel()
    {
        _pausePanel = PixelUi.Add(_modalCenter, _ui.Panel("panel_armor_main", 28f, 24f, 20f, out var v, 10));
        _pausePanel.CustomMinimumSize = new(360f, 0f); _pausePanel.Visible = false;
        v.AddChild(_ui.Lbl("作战已暂停", 22, PixelUi.TextPrimary, align: HorizontalAlignment.Center));
        v.AddChild(_ui.Hazard(6f));
        v.AddChild(_ui.Btn("恢复作战 [ESC]", UiTone.Ember, "icon_launch", 15, 16f, 10f, () => OnResumeClicked?.Invoke()));
        _muteBtn = PixelUi.Add(v, _ui.Btn("音效：开启", UiTone.Ion, null, 14, 14f, 8f, () => OnToggleMuteClicked?.Invoke()));
        _shakeBtn = PixelUi.Add(v, _ui.Btn("震动：开启", UiTone.Ion, null, 14, 14f, 8f, () => OnToggleShakeClicked?.Invoke()));
        v.AddChild(_ui.Btn("重新开始本局", UiTone.Danger, "icon_reroll", 14, 14f, 8f, () => OnRestartRunClicked?.Invoke()));
    }

    private void BuildGameOverPanel()
    {
        _gameOverPanel = PixelUi.Add(_modalCenter, _ui.Panel("panel_armor_alert", 28f, 24f, 20f, out var v, 12));
        _gameOverPanel.CustomMinimumSize = new(500f, 0f); _gameOverPanel.Visible = false;
        v.AddChild(_ui.Lbl("主车头已被摧毁", 24, PixelUi.AlertSoft, align: HorizontalAlignment.Center));
        v.AddChild(_ui.Hazard(8f));

        var grid = PixelUi.Add(v, PixelUi.HBox(10));
        _goWaveLbl = AddStatPod(grid, "icon_wave", "抵达波次", PixelUi.EmberBright);
        _goKillsLbl = AddStatPod(grid, "icon_skull", "累计击杀", PixelUi.AlertSoft);
        _goFleetLbl = AddStatPod(grid, "icon_convoy", "最终编队", PixelUi.IonCore);

        PixelUi.Add(v, _ui.Panel("panel_inspector", 24f, 10f, 10f, out var cb, 6));
        cb.AddChild(_ui.Lbl("最终车队编组", 11, PixelUi.TextMuted, align: HorizontalAlignment.Center));
        _goChainRow = PixelUi.Add(cb, PixelUi.HBox(4, BoxContainer.AlignmentMode.Center));
        PixelUi.Add(v, _ui.Btn("重新部署车队 [ENTER]", UiTone.Ember, "icon_launch", 16, 18f, 10f, () => OnRestartRunClicked?.Invoke())).CustomMinimumSize = new(0f, 48f);
    }

    private Label AddStatPod(HBoxContainer parent, string iconKey, string caption, Color col)
    {
        PixelUi.Add(parent, _ui.Panel("panel_armor_sub", 20f, 10f, 8f, out var b, 4)).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var hdr = PixelUi.Add(b, PixelUi.HBox(5, BoxContainer.AlignmentMode.Center));
        hdr.AddChild(_ui.Icon(iconKey, 15f)); hdr.AddChild(_ui.Lbl(caption, 12, PixelUi.TextSecondary, false));
        return PixelUi.Add(b, _ui.Lbl("0", 20, col, numeric: true, align: HorizontalAlignment.Center));
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!_root.Visible || @event is not InputEventKey { Pressed: true, Echo: false } k) return;
        if (k.Keycode is not (Key.Enter or Key.KpEnter or Key.Space)) return;
        if (_titleLayer.Visible) { OnStartRunClicked?.Invoke(); GetViewport().SetInputAsHandled(); }
        else if (_gameOverPanel.Visible) { OnRestartRunClicked?.Invoke(); GetViewport().SetInputAsHandled(); }
    }

    public void ShowTitle() => SetMode(true, false, false);
    public void HideAll() => _root.Visible = false;
    public void ShowPause(bool muted, bool shake) { SetMode(false, true, false); UpdatePauseButtons(muted, shake); }

    public void UpdatePauseButtons(bool muted, bool shake)
    {
        _muteBtn.Text = muted ? "音效：静音" : "音效：开启"; _ui.ApplyBtnTone(_muteBtn, muted ? UiTone.Neutral : UiTone.Ion, 14f, 8f);
        _shakeBtn.Text = shake ? "震动：开启" : "震动：关闭"; _ui.ApplyBtnTone(_shakeBtn, shake ? UiTone.Ion : UiTone.Neutral, 14f, 8f);
    }

    public void ShowGameOver(int wave, int kills, IReadOnlyList<ConvoyUnit> units)
    {
        SetMode(false, false, true);
        _goWaveLbl.Text = $"W-{wave:00}"; _goKillsLbl.Text = kills.ToString(); _goFleetLbl.Text = $"1+{Mathf.Max(0, units.Count - 1)}";
        PixelUi.ClearChildren(_goChainRow);
        for (int i = 0; i < units.Count; i++)
        {
            if (i > 0) _goChainRow.AddChild(_ui.Icon("coupler_hitch_active", 16f, 14f));
            var u = units[i];
            PixelUi.Add(_goChainRow, _ui.Panel(u.IsMainTractor ? "panel_slot_tractor" : "panel_slot_active", 24f, 6f, 6f, out var b, 2)).CustomMinimumSize = new(48f, 48f);
            PixelUi.Add(b, _ui.Icon(PixelUi.RoleIconKey(u.CarriageType, u.IsMainTractor), 18f)).SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
            b.AddChild(_ui.Lbl(u.IsMainTractor ? "CMD" : $"T{u.Tier}", 10, u.IsMainTractor ? PixelUi.EmberBright : PixelUi.TierColor(u.Tier), numeric: true, align: HorizontalAlignment.Center));
        }
    }

    private void SetMode(bool title, bool pause, bool gameOver)
    {
        _root.Visible = true; _titleLayer.Visible = title;
        _modalBg.Visible = _modalCenter.Visible = pause || gameOver;
        _pausePanel.Visible = pause; _gameOverPanel.Visible = gameOver;
    }
}
