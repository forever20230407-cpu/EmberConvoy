using Godot;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Enemies;
using ConvoyArena.Rendering;

namespace ConvoyArena.UI;

/// <summary>
/// 战斗平视显示器（HUD）：实时显示主车头血盾氮气、废铁余量、波次倒计时与提示横幅。
/// </summary>
public partial class HudOverlay : CanvasLayer
{
    private PixelUi _ui = null!;
    private Control _root = null!;

    private ProgressBar _hpBar = null!;
    private ProgressBar _shieldBar = null!;
    private ProgressBar _nitroBar = null!;
    private ProgressBar _waveBar = null!;

    private Label _hpLbl = null!;
    private Label _shieldLbl = null!;
    private Label _nitroLbl = null!;
    private Label _scrapLbl = null!;
    private Label _powerLbl = null!;
    private Label _weightLbl = null!;
    private Label _waveLbl = null!;
    private Label _timerLbl = null!;
    private Label _statsLbl = null!;
    private Label _bannerLbl = null!;

    private PanelContainer _bannerPanel = null!;
    private HBoxContainer _hintRow = null!;
    private float _bannerTimer;
    private float _hintElapsed;

    private SpriteAssetLibrary _assets = null!;
    private ConvoyController? _fleet;
    private Control _instruments = null!;

    public void Initialize(PixelUi ui, SpriteAssetLibrary assets)
    {
        _ui = ui;
        _assets = assets;
        Layer = 10;
        _root = PixelUi.AddChildNode(this, ui.CreateRootControl("HudRoot", visible: true, passInput: true));

        BuildVitalAndScrapCluster();
        BuildWaveStatusPanel();
        BuildBannerPanel();
        BuildControlsHintRow();
        _instruments = PixelUi.AddChildNode(_root, ui.CreateRootControl("RigIndicators", visible: true, passInput: true));
        _instruments.Draw += DrawInstruments;
    }

    public void SetHudVisible(bool visible)
    {
        _root.Visible = visible;
        if (visible)
        {
            _hintElapsed = 0f;
            _hintRow.Modulate = new Color(1f, 1f, 1f, 0.88f);
        }
    }

    public void ShowBanner(string text, Color color, float duration = 2.4f)
    {
        _bannerLbl.Text = text;
        _bannerLbl.AddThemeColorOverride("font_color", color);
        _bannerPanel.Visible = true;
        _bannerTimer = duration;
    }

    public void UpdateHud(ConvoyController convoy, EnemySystem enemies, float deltaTime)
    {
        _fleet = convoy;
        _instruments.QueueRedraw();
        if (_bannerTimer > 0f)
        {
            _bannerTimer -= deltaTime;
            if (_bannerTimer <= 0f)
            {
                _bannerPanel.Visible = false;
            }
        }

        _hintElapsed += deltaTime;
        if (_hintElapsed > 6f)
        {
            float fadeT = Mathf.Clamp((_hintElapsed - 6f) / 2f, 0f, 1f);
            _hintRow.Modulate = new Color(1f, 1f, 1f, Mathf.Lerp(0.88f, 0.34f, fadeT));
        }

        _scrapLbl.Text = convoy.Scrap.ToString();

        int pOut = convoy.TotalPowerOutput;
        int pDem = convoy.TotalPowerDemand;
        string pwrState = convoy.IsPowerDeficit
            ? $"欠电 {pOut}/{pDem}"
            : convoy.PowerSurplus > 0
                ? $"{pOut}/{pDem} (+{Mathf.RoundToInt((convoy.GlobalPowerFireRateMul - 1f) * 100f)}%)"
                : $"{pOut}/{pDem}";
        _powerLbl.Text = $"⚡ {pwrState}";
        _powerLbl.AddThemeColorOverride(
            "font_color",
            convoy.IsPowerDeficit ? PixelUi.AlertSoft : convoy.PowerSurplus > 0 ? PixelUi.FusionGold : PixelUi.AuraMint);

        _weightLbl.Text = $"⚖ {convoy.TotalConvoyWeight}/{convoy.TowCapacity}";
        _weightLbl.AddThemeColorOverride(
            "font_color",
            convoy.IsOverweight ? PixelUi.AlertSoft : PixelUi.IonBright);

        if (convoy.MainTractor is { } tractor)
        {
            _hpBar.MaxValue = Mathf.Max(1f, tractor.MaxHp);
            _hpBar.Value = tractor.Hp;
            _hpLbl.Text = $"{Mathf.CeilToInt(tractor.Hp)}/{Mathf.CeilToInt(tractor.MaxHp)}";

            _shieldBar.MaxValue = Mathf.Max(1f, tractor.MaxShield);
            _shieldBar.Value = tractor.Shield;
            _shieldLbl.Text = $"{Mathf.CeilToInt(tractor.Shield)}";
        }

        _nitroBar.Value = convoy.NitroFuel;
        _nitroLbl.Text = $"{Mathf.RoundToInt(convoy.NitroFuel)}%";

        WaveDefinition wave = enemies.Spawner.CurrentWave;
        float remaining = enemies.Spawner.RemainingTime;

        _waveLbl.Text = $"第 {wave.WaveNumber} 波 · W-{wave.WaveNumber:00}";
        _timerLbl.Text = $"{remaining:0.0}s";
        _timerLbl.AddThemeColorOverride("font_color", remaining <= 5f ? PixelUi.AlertSoft : PixelUi.TextPrimary);

        _waveBar.MaxValue = Mathf.Max(0.1f, wave.WaveDuration);
        _waveBar.Value = remaining;
        if (wave.TimedSpawns != null)
        {
            bool bossAlive = enemies.ActiveBoss != null;
            float spawnRate = enemies.Spawner.GetSpawnRate(bossAlive);
            _statsLbl.Text = enemies.Spawner.IsWaveFinished && !enemies.Spawner.CanClearWave
                ? (bossAlive ? "倒计时结束 · 击杀首领以通关" : "首领已击杀 · 战斗结算中")
                : $"敌方 {enemies.ActiveCount - (bossAlive ? 1 : 0)}/{wave.MaxPopulation}  ·  {spawnRate:0.0}/s  ·  击杀 {enemies.WaveKills}";
        }
        else
        {
            _statsLbl.Text = $"敌方 {enemies.ActiveCount}/{wave.MaxPopulation}  ·  {wave.SpawnRate:0.0}/s  ·  击杀 {enemies.WaveKills}";
        }
    }

    // 右上角只放需要把握时机的状态。不会用真实时钟推进蓄压或合约。
    private void DrawInstruments()
    {
        if (_fleet is not { } fleet || fleet.MainTractor is not { } cab) return;
        var run = fleet.Run;
        float x = _instruments.Size.X - 164, y = 16;
        void Gauge(RigId id, string text, float amount, bool ready)
        {
            var (atlas, src) = _assets.RigIcon(id);
            Color color = RigCatalog.Get(id).Accent;
            _instruments.DrawRect(new Rect2(x, y, 148, 28), new Color("120f11ce"));
            _instruments.DrawTextureRectRegion(atlas, new Rect2(x + 4, y + 3, 24, 20), src);
            _instruments.DrawString(_ui.PixelFont, new Vector2(x + 32, y + 18), text,
                fontSize: 14, modulate: ready ? color : PixelUi.TextPrimary);
            _instruments.DrawRect(new Rect2(x, y + 26, 148 * Mathf.Clamp(amount, 0, 1), 2), color);
            y += 32;
        }
        if (run.Has(RigId.Piston))
            Gauge(RigId.Piston, run.Charged ? "蓄炮就绪 ×2.2" : "冲刺蓄压", run.Charged ? 1 : run.BoostTime / .65f, run.Charged);
        if (run.Has(RigId.Echo))
            Gauge(RigId.Echo, run.ManualShots % 3 == 2 ? "下一发联射" : $"尾炮  {run.ManualShots % 3}/3",
                (run.ManualShots % 3) / 3f, run.ManualShots % 3 == 2);
        if (run.Has(RigId.BloodCell))
            Gauge(RigId.BloodCell, cab.Shield >= 12 ? "燃盾 ×1.85" : "等待护盾", cab.Shield / 12f, cab.Shield >= 12);
        if (run.Has(RigId.Scrapper))
            Gauge(RigId.Scrapper, $"撞收  {run.RamBounty}/30", run.RamBounty / 30f, run.RamBounty >= 30);
        if (run.Has(RigId.Escort))
        {
            bool safe = fleet.CarriageCount >= 3 && fleet.Units.TrueForAll(u => u.IsAlive);
            Gauge(RigId.Escort, safe ? "押运中  +54" : "押金已失", safe ? 1 : 0, safe);
        }
    }

    private void BuildVitalAndScrapCluster()
    {
        HBoxContainer cluster = PixelUi.AddChildNode(_root, PixelUi.CreateHBox(0, passInput: true));
        cluster.Position = new Vector2(14f, 12f);

        PanelContainer vitalsPanel = PixelUi.AddChildNode(
            cluster,
            _ui.CreatePanel("panel_armor_sub", 20f, 12f, 8f, out VBoxContainer vitalsBody, separation: 5, passInput: true));
        vitalsPanel.CustomMinimumSize = new Vector2(276f, 0f);

        (_hpBar, _hpLbl) = AddVitalBarRow(vitalsBody, "icon_convoy", PixelUi.EmberCore, 15f);
        (_shieldBar, _shieldLbl) = AddVitalBarRow(vitalsBody, "icon_shield", PixelUi.IonCore, 12f);
        (_nitroBar, _nitroLbl) = AddVitalBarRow(vitalsBody, "icon_nitro", PixelUi.FusionGold, 12f);

        cluster.AddChild(_ui.CreateIcon("coupler_hitch_active", 20f, 16f));

        PanelContainer scrapPod = PixelUi.AddChildNode(
            cluster,
            _ui.CreatePanel("panel_armor_sub", 20f, 10f, 8f, out VBoxContainer scrapBody, separation: 2, passInput: true));
        scrapPod.CustomMinimumSize = new Vector2(158f, 0f);
        scrapPod.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;

        scrapBody.AddChild(_ui.CreateLabel("SCRAP", 10, PixelUi.TextMuted, useNumericFont: true, align: HorizontalAlignment.Center));

        HBoxContainer scrapRow = PixelUi.AddChildNode(
            scrapBody,
            PixelUi.CreateHBox(6, BoxContainer.AlignmentMode.Center, passInput: true));
        scrapRow.AddChild(_ui.CreateIcon("icon_scrap", 18f));
        _scrapLbl = PixelUi.AddChildNode(scrapRow, _ui.CreateLabel("0", 18, PixelUi.FusionGold, useNumericFont: true));

        HBoxContainer rigTelemetryRow = PixelUi.AddChildNode(
            scrapBody,
            PixelUi.CreateHBox(8, BoxContainer.AlignmentMode.Center, passInput: true));
        _powerLbl = PixelUi.AddChildNode(rigTelemetryRow, _ui.CreateLabel("⚡ 4/1", 10, PixelUi.FusionGold, usePixelFont: false));
        _weightLbl = PixelUi.AddChildNode(rigTelemetryRow, _ui.CreateLabel("⚖ 5/12", 10, PixelUi.IonBright, usePixelFont: false));
    }

    private void BuildWaveStatusPanel()
    {
        var anchor = new CenterContainer
        {
            AnchorRight = 1f,
            OffsetTop = 12f,
            OffsetBottom = 98f,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _root.AddChild(anchor);

        PanelContainer wavePanel = PixelUi.AddChildNode(
            anchor,
            _ui.CreatePanel("panel_armor_sub", 20f, 16f, 8f, out VBoxContainer waveBody, separation: 5, passInput: true));
        wavePanel.CustomMinimumSize = new Vector2(348f, 0f);

        HBoxContainer topRow = PixelUi.AddChildNode(waveBody, PixelUi.CreateHBox(8, passInput: true));
        topRow.AddChild(_ui.CreateIcon("icon_wave", 18f));

        _waveLbl = PixelUi.AddChildNode(topRow, _ui.CreateLabel("第 1 波 · W-01", 14, PixelUi.EmberBright));
        _waveLbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        _timerLbl = PixelUi.AddChildNode(topRow, _ui.CreateLabel("28.0s", 16, PixelUi.TextPrimary, useNumericFont: true));
        _waveBar = PixelUi.AddChildNode(waveBody, _ui.CreateProgressBar(PixelUi.EmberCore, 11f));
        _statsLbl = PixelUi.AddChildNode(
            waveBody,
            _ui.CreateLabel("敌方 0/24  ·  1.6/s  ·  击杀 0", 11, PixelUi.TextSecondary, align: HorizontalAlignment.Center));
    }

    private void BuildBannerPanel()
    {
        var anchor = new CenterContainer
        {
            AnchorRight = 1f,
            OffsetTop = 108f,
            OffsetBottom = 154f,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _root.AddChild(anchor);

        _bannerPanel = PixelUi.AddChildNode(
            anchor,
            _ui.CreatePanel("panel_armor_sub", 20f, 18f, 8f, out VBoxContainer bannerBody, separation: 0, passInput: true));
        _bannerPanel.Visible = false;

        _bannerLbl = PixelUi.AddChildNode(
            bannerBody,
            _ui.CreateLabel("", 14, PixelUi.EmberBright, align: HorizontalAlignment.Center));
    }

    private void BuildControlsHintRow()
    {
        var anchor = new CenterContainer
        {
            AnchorRight = 1f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetTop = -32f,
            OffsetBottom = -8f,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _root.AddChild(anchor);

        _hintRow = PixelUi.AddChildNode(
            anchor,
            PixelUi.CreateHBox(16, BoxContainer.AlignmentMode.Center, passInput: true));
        _hintRow.AddChild(_ui.CreateKeycapHint("WASD", "转向"));
        _hintRow.AddChild(_ui.CreateKeycapHint("LMB", "主炮主动技"));
        _hintRow.AddChild(_ui.CreateKeycapHint("SPACE", "氮气"));
        _hintRow.AddChild(_ui.CreateKeycapHint("ESC", "暂停"));
    }

    private (ProgressBar Bar, Label ValueLabel) AddVitalBarRow(
        VBoxContainer parent,
        string iconKey,
        Color fillColor,
        float height)
    {
        HBoxContainer row = PixelUi.AddChildNode(parent, PixelUi.CreateHBox(6, passInput: true));
        row.AddChild(_ui.CreateIcon(iconKey, 16f));

        ProgressBar bar = PixelUi.AddChildNode(row, _ui.CreateProgressBar(fillColor, height));
        Label valueLabel = PixelUi.AddChildNode(
            row,
            _ui.CreateLabel("100", 11, PixelUi.TextPrimary, useNumericFont: true, align: HorizontalAlignment.Right));
        valueLabel.CustomMinimumSize = new Vector2(64f, 0f);

        return (bar, valueLabel);
    }
}
