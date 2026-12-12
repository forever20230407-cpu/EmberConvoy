using System;
using Godot;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Rendering;

namespace ConvoyArena.UI;

/// <summary>
/// 游戏主菜单、暂停弹窗与战败结算界面的叠加层控制器。
/// </summary>
public partial class EndScreenOverlay : CanvasLayer
{
    public event Action? OnStartRunClicked;
    public event Action? OnRestartRunClicked;
    public event Action? OnResumeClicked;
    public event Action? OnToggleMuteClicked;
    public event Action? OnToggleShakeClicked;
    public event Action? OnReturnToMenuClicked;

    private PixelUi _ui = null!;
    private Control _root = null!;
    private Control _titleLayer = null!;
    private ColorRect _modalBg = null!;
    private CenterContainer _modalCenter = null!;
    private PanelContainer _pausePanel = null!;
    private PanelContainer _gameOverPanel = null!;

    private Button _muteBtn = null!;
    private Button _shakeBtn = null!;
    private Label _goWaveLbl = null!;
    private Label _goKillsLbl = null!;
    private Label _goFleetLbl = null!;
    private HBoxContainer _goChainRow = null!;
    private HBoxContainer _modalRow = null!;
    private PanelContainer _report = null!;
    private VBoxContainer _reportBody = null!;
    private SpriteAssetLibrary _assets = null!;

    public void Initialize(PixelUi ui, SpriteAssetLibrary assets)
    {
        _assets = assets;
        _ui = ui;
        Layer = 30;
        ProcessMode = ProcessModeEnum.Always;

        _root = PixelUi.AddChildNode(this, ui.CreateRootControl("ModalRoot"));

        BuildTitleLayer();

        _modalBg = PixelUi.AddChildNode(_root, new ColorRect
        {
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Color = new Color(0.03f, 0.04f, 0.06f, 0.78f),
            Visible = false
        });

        _modalCenter = PixelUi.AddChildNode(_root, new CenterContainer
        {
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Visible = false
        });

        _modalRow = PixelUi.AddChildNode(_modalCenter, PixelUi.CreateHBox(18));
        BuildPausePanel();
        BuildGameOverPanel();
        _pausePanel.SizeFlagsVertical = _gameOverPanel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _report = PixelUi.AddChildNode(_modalRow,
            _ui.CreatePanel("panel_armor_main", 28f, 18f, 16f, out _reportBody, separation: 8));
        _report.CustomMinimumSize = new Vector2(472, 0);
        _report.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!_root.Visible || @event is not InputEventKey { Pressed: true, Echo: false } keyEvent)
        {
            return;
        }

        if (keyEvent.Keycode is not (Key.Enter or Key.KpEnter or Key.Space))
        {
            return;
        }

        if (_titleLayer.Visible)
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

    public void ShowTitle()
    {
        SetOverlayMode(showTitle: true, showPause: false, showGameOver: false);
    }

    public void HideAll()
    {
        _root.Visible = false;
    }

    public void ShowPause(bool muted, bool shakeEnabled, ConvoyController fleet)
    {
        SetOverlayMode(showTitle: false, showPause: true, showGameOver: false);
        BuildReport(fleet, false);
        UpdatePauseButtons(muted, shakeEnabled);
    }

    private void BuildReport(ConvoyController fleet, bool ended)
    {
        PixelUi.ClearChildren(_reportBody);
        RunLoadout run = fleet.Run;
        _reportBody.AddChild(_ui.CreateLabel(ended ? "最后的装车清单" : "随车清单", 18, PixelUi.EmberBright));
        _reportBody.AddChild(_ui.CreateLabel(
            $"本波拾荒 {run.Salvaged}/{run.SalvageLimit}   产铁 {run.Fabricated}/{RunLoadout.FactoryLimit}   手动开火 {run.ManualShots}",
            14, PixelUi.TextSecondary));
        _reportBody.AddChild(_ui.CreateLabel(
            $"累计经营收入  +{run.Earnings + run.RamBounty + run.Fabricated} 废铁    ·    发电机、撞收及合约",
            13, PixelUi.FusionGold));
        _reportBody.AddChild(_ui.CreateHazardStrip(5f));
        if (run.Owned.Count == 0)
        {
            _reportBody.AddChild(_ui.CreateLabel("通过一波后进站，可购买改装或为装备寻件", 14, PixelUi.TextSecondary));
            return;
        }

        var list = PixelUi.AddChildNode(_reportBody, new GridContainer { Columns = 2 });
        list.AddThemeConstantOverride("h_separation", 8);
        list.AddThemeConstantOverride("v_separation", run.Owned.Count > 22 ? 2 : 6);
        for (int i = run.Owned.Count - 1; i >= 0; i--)
        {
            var rig = run.Owned[i];
            var row = PixelUi.AddChildNode(list, PixelUi.CreateHBox(5));
            row.CustomMinimumSize = new Vector2(213, 36);
            row.TooltipText = rig.Detail;
            var (atlas, src) = _assets.RigIcon(rig.Id);
            AddPreview(row, atlas, src, 40, 34);
            var labels = PixelUi.AddChildNode(row, PixelUi.CreateVBox(0, passInput: true));
            labels.AddChild(_ui.CreateLabel(rig.Name + (rig.Temporary ? " · 本波" : ""), 15, rig.Accent));
            labels.AddChild(_ui.CreateLabel(rig.Brief, 13, PixelUi.TextSecondary));
        }
    }

    private static void AddPreview(Control parent, Texture2D tex, Rect2 src, int width, int height)
    {
        parent.AddChild(new TextureRect
        {
            Texture = new AtlasTexture { Atlas = tex, Region = src },
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(width, height),
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            MouseFilter = Control.MouseFilterEnum.Ignore
        });
    }

    public void UpdatePauseButtons(bool muted, bool shakeEnabled)
    {
        _muteBtn.Text = muted ? "音效：静音" : "音效：开启";
        _ui.ApplyButtonTone(_muteBtn, muted ? UiTone.Neutral : UiTone.Ion, 14f, 8f);

        _shakeBtn.Text = shakeEnabled ? "震动：开启" : "震动：关闭";
        _ui.ApplyButtonTone(_shakeBtn, shakeEnabled ? UiTone.Ion : UiTone.Neutral, 14f, 8f);
    }

    public void ShowGameOver(int wave, int kills, ConvoyController fleet)
    {
        SetOverlayMode(showTitle: false, showPause: false, showGameOver: true);
        BuildReport(fleet, true);
        var units = fleet.Units;

        _goWaveLbl.Text = $"W-{wave:00}";
        _goKillsLbl.Text = kills.ToString();
        _goFleetLbl.Text = $"1+{Mathf.Max(0, units.Count - 1)}";

        PixelUi.ClearChildren(_goChainRow);
        for (int i = 0; i < units.Count; i++)
        {
            if (i > 0)
            {
                _goChainRow.AddChild(_ui.CreateIcon("coupler_hitch_active", 16f, 14f));
            }

            ConvoyUnit unit = units[i];
            string slotTexture = unit.IsMainTractor ? "panel_slot_tractor" : "panel_slot_active";
            PanelContainer pod = PixelUi.AddChildNode(
                _goChainRow,
                _ui.CreatePanel(slotTexture, 24f, 6f, 6f, out VBoxContainer podBody, separation: 2));
            pod.CustomMinimumSize = new Vector2(48f, 48f);

            var mod = unit.IsMainTractor ? null : unit.MountedModules[0];
            string? key = unit.TractorTurretAssetKey ?? mod?.Def.VisualTurretAssetKey;
            int tier = unit.TractorTurret?.Tier ?? mod?.Tier ?? unit.Hull!.Tier;
            var (tex, src) = _assets.PreviewFrame(key ?? unit.ChassisAssetKey, key == null, tier, 0);
            AddPreview(podBody, tex, src, 34, 28);
            string tierText = $"T{tier}";
            Color tierColor = unit.IsMainTractor ? PixelUi.EmberBright : PixelUi.GetTierColor(unit.DisplayTier);
            podBody.AddChild(_ui.CreateLabel(
                tierText,
                10,
                tierColor,
                useNumericFont: true,
                align: HorizontalAlignment.Center));
        }
    }

    private void BuildTitleLayer()
    {
        _titleLayer = PixelUi.AddChildNode(_root, new Control
        {
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Visible = false
        });

        PanelContainer deck = PixelUi.AddChildNode(
            _titleLayer,
            _ui.CreatePanel("panel_armor_main", 28f, 26f, 22f, out VBoxContainer body, separation: 12));
        deck.AnchorTop = 0.5f;
        deck.AnchorBottom = 0.5f;
        deck.OffsetLeft = 48f;
        deck.OffsetRight = 540f;
        deck.OffsetTop = -240f;
        deck.OffsetBottom = 240f;

        HBoxContainer brandRow = PixelUi.AddChildNode(body, PixelUi.CreateHBox(14, passInput: true));
        brandRow.AddChild(_ui.CreateIcon("emblem_ember_convoy", 92f, 46f));

        VBoxContainer titleColumn = PixelUi.AddChildNode(
            brandRow,
            PixelUi.CreateVBox(4, expandHorizontal: true, passInput: true));
        titleColumn.AddChild(_ui.CreateLabel("余烬车队", 34, PixelUi.EmberBright));
        titleColumn.AddChild(_ui.CreateLabel("EMBER CONVOY · WASTELAND RIG", 11, PixelUi.IonCore, useNumericFont: true));

        body.AddChild(_ui.CreateHazardStrip(8f));

        PixelUi.AddChildNode(
            body,
            _ui.CreatePanel("panel_inspector", 24f, 14f, 12f, out VBoxContainer briefingBody, separation: 8, passInput: true));
        briefingBody.AddChild(_ui.CreateLabel("▸ 主战车可更换多种顶置主炮（自动开火 + 左键主动重炮）并支持二合一升阶。", 13, PixelUi.TextSecondary, usePixelFont: false, wrap: true));
        briefingBody.AddChild(_ui.CreateLabel("▸ 商店购入车厢平台与装载模块：在车厢装载位自由加装机枪、重炮与发电机。", 13, PixelUi.TextSecondary, usePixelFont: false, wrap: true));
        briefingBody.AddChild(_ui.CreateLabel("▸ 搭配发电机与超导车厢建立富余供电超频，注意主战车的牵引载重上限。", 13, PixelUi.TextSecondary, usePixelFont: false, wrap: true));
        briefingBody.AddChild(_ui.CreateLabel("▸ 左键释放主车炮台主动技，SPACE / SHIFT 氮气冲锋并二合一升阶零件。", 13, PixelUi.TextSecondary, usePixelFont: false, wrap: true));

        HBoxContainer keysRow = PixelUi.AddChildNode(body, PixelUi.CreateHBox(14, passInput: true));
        keysRow.AddChild(_ui.CreateKeycapHint("WASD", "转向"));
        keysRow.AddChild(_ui.CreateKeycapHint("LMB", "炮击 (-10能量)"));
        keysRow.AddChild(_ui.CreateKeycapHint("SPACE", "氮气"));
        keysRow.AddChild(_ui.CreateKeycapHint("ESC", "暂停"));

        body.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });

        Button startBtn = PixelUi.AddChildNode(
            body,
            _ui.CreateButton("启动车队 [ENTER]", UiTone.Ember, "icon_launch", 17, 18f, 12f, () => OnStartRunClicked?.Invoke()));
        startBtn.CustomMinimumSize = new Vector2(0f, 52f);
    }

    private void BuildPausePanel()
    {
        _pausePanel = PixelUi.AddChildNode(
            _modalRow,
            _ui.CreatePanel("panel_armor_main", 28f, 24f, 20f, out VBoxContainer body, separation: 10));
        _pausePanel.CustomMinimumSize = new Vector2(360f, 0f);
        _pausePanel.Visible = false;

        body.AddChild(_ui.CreateLabel("已暂停", 22, PixelUi.TextPrimary, align: HorizontalAlignment.Center));
        body.AddChild(_ui.CreateHazardStrip(6f));
        body.AddChild(_ui.CreateButton("继续游戏 [ESC]", UiTone.Ember, "icon_launch", 15, 16f, 10f, () => OnResumeClicked?.Invoke()));

        _muteBtn = PixelUi.AddChildNode(
            body,
            _ui.CreateButton("音效：开启", UiTone.Ion, null, 14, 14f, 8f, () => OnToggleMuteClicked?.Invoke()));
        _shakeBtn = PixelUi.AddChildNode(
            body,
            _ui.CreateButton("震动：开启", UiTone.Ion, null, 14, 14f, 8f, () => OnToggleShakeClicked?.Invoke()));

        body.AddChild(_ui.CreateButton("重新开始", UiTone.Danger, "icon_reroll", 14, 14f, 8f, () => OnRestartRunClicked?.Invoke()));
        body.AddChild(_ui.CreateButton("返回主菜单", UiTone.Neutral, null, 14, 14f, 8f, () => OnReturnToMenuClicked?.Invoke()));
    }

    private void BuildGameOverPanel()
    {
        _gameOverPanel = PixelUi.AddChildNode(
            _modalRow,
            _ui.CreatePanel("panel_armor_alert", 28f, 24f, 20f, out VBoxContainer body, separation: 12));
        _gameOverPanel.CustomMinimumSize = new Vector2(500f, 0f);
        _gameOverPanel.Visible = false;

        body.AddChild(_ui.CreateLabel("牵引车已被摧毁", 24, PixelUi.AlertSoft, align: HorizontalAlignment.Center));
        body.AddChild(_ui.CreateHazardStrip(8f));

        HBoxContainer statsGrid = PixelUi.AddChildNode(body, PixelUi.CreateHBox(10));
        _goWaveLbl = AddGameOverStatPod(statsGrid, "icon_wave", "到达波次", PixelUi.EmberBright);
        _goKillsLbl = AddGameOverStatPod(statsGrid, "icon_skull", "击杀数量", PixelUi.AlertSoft);
        _goFleetLbl = AddGameOverStatPod(statsGrid, "icon_convoy", "最终编组", PixelUi.IonCore);

        PixelUi.AddChildNode(
            body,
            _ui.CreatePanel("panel_inspector", 24f, 10f, 10f, out VBoxContainer chainBody, separation: 6));
        chainBody.AddChild(_ui.CreateLabel("最终车队编组", 11, PixelUi.TextMuted, align: HorizontalAlignment.Center));
        _goChainRow = PixelUi.AddChildNode(chainBody, PixelUi.CreateHBox(4, BoxContainer.AlignmentMode.Center));

        Button restartBtn = PixelUi.AddChildNode(
            body,
            _ui.CreateButton("重新开始 [ENTER]", UiTone.Ember, "icon_launch", 16, 18f, 10f, () => OnRestartRunClicked?.Invoke()));
        restartBtn.CustomMinimumSize = new Vector2(0f, 48f);

        body.AddChild(_ui.CreateButton("返回主菜单", UiTone.Neutral, null, 14, 14f, 8f, () => OnReturnToMenuClicked?.Invoke()));
    }

    private Label AddGameOverStatPod(HBoxContainer parent, string iconKey, string caption, Color valueColor)
    {
        PanelContainer pod = PixelUi.AddChildNode(
            parent,
            _ui.CreatePanel("panel_armor_sub", 20f, 10f, 8f, out VBoxContainer podBody, separation: 4));
        pod.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        HBoxContainer headerRow = PixelUi.AddChildNode(podBody, PixelUi.CreateHBox(5, BoxContainer.AlignmentMode.Center));
        headerRow.AddChild(_ui.CreateIcon(iconKey, 15f));
        headerRow.AddChild(_ui.CreateLabel(caption, 12, PixelUi.TextSecondary, usePixelFont: false));

        return PixelUi.AddChildNode(
            podBody,
            _ui.CreateLabel("0", 20, valueColor, useNumericFont: true, align: HorizontalAlignment.Center));
    }

    private void SetOverlayMode(bool showTitle, bool showPause, bool showGameOver)
    {
        _root.Visible = true;
        _titleLayer.Visible = showTitle;
        _modalBg.Visible = showPause || showGameOver;
        _modalCenter.Visible = showPause || showGameOver;
        _pausePanel.Visible = showPause;
        _gameOverPanel.Visible = showGameOver;
    }
}
