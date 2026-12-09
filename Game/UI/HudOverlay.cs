using Godot;
using ConvoyArena.Convoy;
using ConvoyArena.Enemies;

namespace ConvoyArena.UI;

public partial class HudOverlay : CanvasLayer
{
    private PixelUi _ui = null!;
    private Control _root = null!;
    private ProgressBar _hpBar = null!, _shieldBar = null!, _nitroBar = null!, _waveBar = null!;
    private Label _hpLbl = null!, _shieldLbl = null!, _nitroLbl = null!, _scrapLbl = null!, _waveLbl = null!, _timerLbl = null!, _statsLbl = null!, _bannerLbl = null!;
    private PanelContainer _bannerPanel = null!;
    private HBoxContainer _hintRow = null!;
    private float _bannerTimer, _hintElapsed;

    public void Initialize(PixelUi ui)
    {
        _ui = ui; Layer = 10;
        _root = PixelUi.Add(this, ui.Root("HudRoot", visible: true, passInput: true));

        var cluster = PixelUi.Add(_root, PixelUi.HBox(0, passInput: true));
        cluster.Position = new(14f, 12f);
        PixelUi.Add(cluster, ui.Panel("panel_armor_sub", 20f, 12f, 8f, out var vb, 5, true)).CustomMinimumSize = new(276f, 0f);
        (_hpBar, _hpLbl) = AddBarRow(vb, "icon_convoy", PixelUi.EmberCore, 15f);
        (_shieldBar, _shieldLbl) = AddBarRow(vb, "icon_shield", PixelUi.IonCore, 12f);
        (_nitroBar, _nitroLbl) = AddBarRow(vb, "icon_nitro", PixelUi.FusionGold, 12f);

        cluster.AddChild(ui.Icon("coupler_hitch_active", 20f, 16f));
        var scrapPod = PixelUi.Add(cluster, ui.Panel("panel_armor_sub", 20f, 10f, 8f, out var sb, 2, true));
        scrapPod.CustomMinimumSize = new(102f, 0f); scrapPod.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        sb.AddChild(ui.Lbl("SCRAP", 10, PixelUi.TextMuted, numeric: true, align: HorizontalAlignment.Center));
        var sRow = PixelUi.Add(sb, PixelUi.HBox(6, BoxContainer.AlignmentMode.Center, true));
        sRow.AddChild(ui.Icon("icon_scrap", 18f));
        _scrapLbl = PixelUi.Add(sRow, ui.Lbl("0", 18, PixelUi.FusionGold, numeric: true));

        var wAnchor = PixelUi.Add(_root, new CenterContainer { AnchorRight = 1f, OffsetTop = 12f, OffsetBottom = 98f, MouseFilter = Control.MouseFilterEnum.Ignore });
        PixelUi.Add(wAnchor, ui.Panel("panel_armor_sub", 20f, 16f, 8f, out var wb, 5, true)).CustomMinimumSize = new(348f, 0f);
        var wTop = PixelUi.Add(wb, PixelUi.HBox(8, passInput: true));
        wTop.AddChild(ui.Icon("icon_wave", 18f));
        (_waveLbl = PixelUi.Add(wTop, ui.Lbl("第 1 波 · W-01", 14, PixelUi.EmberBright))).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _timerLbl = PixelUi.Add(wTop, ui.Lbl("28.0s", 16, PixelUi.TextPrimary, numeric: true));
        _waveBar = PixelUi.Add(wb, ui.Bar(PixelUi.EmberCore, 11f));
        _statsLbl = PixelUi.Add(wb, ui.Lbl("敌人 0/24  ·  1.6/s  ·  击杀 0", 11, PixelUi.TextSecondary, align: HorizontalAlignment.Center));

        var bAnchor = PixelUi.Add(_root, new CenterContainer { AnchorRight = 1f, OffsetTop = 108f, OffsetBottom = 154f, MouseFilter = Control.MouseFilterEnum.Ignore });
        _bannerPanel = PixelUi.Add(bAnchor, ui.Panel("panel_armor_sub", 20f, 18f, 8f, out var bb, 0, true));
        _bannerPanel.Visible = false;
        _bannerLbl = PixelUi.Add(bb, ui.Lbl("", 14, PixelUi.EmberBright, align: HorizontalAlignment.Center));

        var hAnchor = PixelUi.Add(_root, new CenterContainer { AnchorRight = 1f, AnchorTop = 1f, AnchorBottom = 1f, OffsetTop = -32f, OffsetBottom = -8f, MouseFilter = Control.MouseFilterEnum.Ignore });
        _hintRow = PixelUi.Add(hAnchor, PixelUi.HBox(16, BoxContainer.AlignmentMode.Center, true));
        _hintRow.AddChild(ui.Keycap("WASD", "驾驶转向"));
        _hintRow.AddChild(ui.Keycap("SPACE", "氮气冲撞"));
        _hintRow.AddChild(ui.Keycap("ESC", "暂停"));
    }

    private (ProgressBar, Label) AddBarRow(VBoxContainer parent, string iconKey, Color col, float h)
    {
        var row = PixelUi.Add(parent, PixelUi.HBox(6, passInput: true));
        row.AddChild(_ui.Icon(iconKey, 16f));
        var bar = PixelUi.Add(row, _ui.Bar(col, h));
        var lbl = PixelUi.Add(row, _ui.Lbl("100", 11, PixelUi.TextPrimary, numeric: true, align: HorizontalAlignment.Right));
        lbl.CustomMinimumSize = new(64f, 0f);
        return (bar, lbl);
    }

    public void SetHudVisible(bool visible)
    {
        _root.Visible = visible;
        if (visible) { _hintElapsed = 0f; _hintRow.Modulate = new(1f, 1f, 1f, 0.88f); }
    }

    public void ShowBanner(string text, Color color, float duration = 2.4f)
    {
        _bannerLbl.Text = text; _bannerLbl.AddThemeColorOverride("font_color", color);
        _bannerPanel.Visible = true; _bannerTimer = duration;
    }

    public void UpdateHud(ConvoyController convoy, EnemySystem enemies, float dt)
    {
        if (_bannerTimer > 0f && (_bannerTimer -= dt) <= 0f) _bannerPanel.Visible = false;
        if ((_hintElapsed += dt) > 6f)
            _hintRow.Modulate = new(1f, 1f, 1f, Mathf.Lerp(0.88f, 0.34f, Mathf.Clamp((_hintElapsed - 6f) / 2f, 0f, 1f)));

        _scrapLbl.Text = convoy.Scrap.ToString();
        if (convoy.MainTractor is { } t)
        {
            _hpBar.MaxValue = Mathf.Max(1f, t.MaxHp); _hpBar.Value = t.Hp; _hpLbl.Text = $"{Mathf.CeilToInt(t.Hp)}/{Mathf.CeilToInt(t.MaxHp)}";
            _shieldBar.MaxValue = Mathf.Max(1f, t.MaxShield); _shieldBar.Value = t.Shield; _shieldLbl.Text = $"{Mathf.CeilToInt(t.Shield)}";
        }
        _nitroBar.Value = convoy.NitroFuel; _nitroLbl.Text = $"{Mathf.RoundToInt(convoy.NitroFuel)}%";

        var w = enemies.Spawner.CurrentWave; float rem = enemies.Spawner.RemainingTime;
        _waveLbl.Text = $"第 {w.WaveNumber} 波 · W-{w.WaveNumber:00}";
        _timerLbl.Text = $"{rem:0.0}s";
        _timerLbl.AddThemeColorOverride("font_color", rem <= 5f ? PixelUi.AlertSoft : PixelUi.TextPrimary);
        _waveBar.MaxValue = Mathf.Max(0.1f, w.WaveDuration); _waveBar.Value = rem;
        _statsLbl.Text = $"敌人 {enemies.ActiveCount}/{w.MaxPopulation}  ·  {w.SpawnRate:0.0}/s  ·  击杀 {enemies.WaveKills}";
    }
}
