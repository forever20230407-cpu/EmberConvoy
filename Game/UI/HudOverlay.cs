using Godot;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Enemies;

namespace ConvoyArena.UI;

/// <summary>
/// Minimalist combat HUD:
/// - Top-Left: Scrap, Convoy count, Main Tractor HP/Shield, Nitro bar
/// - Top-Center: Wave number, countdown timer bar, and live 3-param spawner readout (Population / MaxPopulation, SpawnRate)
/// - Bottom-Center: Compact controls hint & fading wave banner
/// </summary>
public partial class HudOverlay : CanvasLayer
{
    private Control _root = null!;

    private Label _scrapFleetLabel = null!;
    private ProgressBar _hpBar = null!;
    private Label _hpText = null!;
    private ProgressBar _shieldBar = null!;
    private ProgressBar _nitroBar = null!;

    private Label _waveTitleLabel = null!;
    private ProgressBar _waveTimeBar = null!;
    private Label _spawnerStatsLabel = null!;

    private PanelContainer _bannerPanel = null!;
    private Label _bannerLabel = null!;
    private float _bannerTimer;

    public void Initialize(Font font)
    {
        Layer = 10;

        _root = new Control
        {
            Name = "HudRoot",
            AnchorRight = 1f,
            AnchorBottom = 1f,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Theme = UiFactory.CreateTheme(font, 14)
        };
        AddChild(_root);

        var barBg = UiFactory.MakeBox(new Color(0.12f, 0.11f, 0.10f, 0.94f), new Color(0.25f, 0.24f, 0.22f, 0.7f), 3, 1, 0, 0);

        // =====================================================================
        // TOP-LEFT: Scrap, Fleet Count, Main Tractor Vitals & Nitro
        // =====================================================================
        var leftPanel = UiFactory.CreatePanel(
            new Color(0.09f, 0.09f, 0.10f, 0.86f),
            new Color(0.86f, 0.56f, 0.22f, 0.78f),
            6, 1, 10, 8);
        leftPanel.Position = new Vector2(14f, 14f);
        leftPanel.MouseFilter = Control.MouseFilterEnum.Ignore;
        _root.AddChild(leftPanel);

        var leftVBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(280f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        leftVBox.AddThemeConstantOverride("separation", 5);
        leftPanel.AddChild(leftVBox);

        _scrapFleetLabel = new Label
        {
            Text = "⚙ 废铁 0   |   🚂 1主 + 0/6厢",
            Modulate = new Color(1.0f, 0.92f, 0.72f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _scrapFleetLabel.AddThemeFontSizeOverride("font_size", 14);
        leftVBox.AddChild(_scrapFleetLabel);

        var hpRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        hpRow.AddThemeConstantOverride("separation", 6);
        leftVBox.AddChild(hpRow);

        var hpCap = new Label { Text = "主车", Modulate = new Color(0.95f, 0.76f, 0.52f), MouseFilter = Control.MouseFilterEnum.Ignore };
        hpCap.AddThemeFontSizeOverride("font_size", 12);
        hpRow.AddChild(hpCap);

        _hpBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 100,
            Value = 100,
            ShowPercentage = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(140f, 14f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _hpBar.AddThemeStyleboxOverride("background", barBg);
        _hpBar.AddThemeStyleboxOverride("fill", UiFactory.MakeBox(new Color(0.94f, 0.44f, 0.18f), Colors.Transparent, 3, 0, 0, 0));
        hpRow.AddChild(_hpBar);

        _hpText = new Label { Text = "320/320", CustomMinimumSize = new Vector2(68f, 0f), HorizontalAlignment = HorizontalAlignment.Right, MouseFilter = Control.MouseFilterEnum.Ignore };
        _hpText.AddThemeFontSizeOverride("font_size", 12);
        hpRow.AddChild(_hpText);

        var shRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        shRow.AddThemeConstantOverride("separation", 6);
        leftVBox.AddChild(shRow);

        var shCap = new Label { Text = "护盾", Modulate = new Color(0.50f, 0.88f, 1.0f), MouseFilter = Control.MouseFilterEnum.Ignore };
        shCap.AddThemeFontSizeOverride("font_size", 12);
        shRow.AddChild(shCap);

        _shieldBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 100,
            Value = 100,
            ShowPercentage = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(140f, 10f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _shieldBar.AddThemeStyleboxOverride("background", barBg);
        _shieldBar.AddThemeStyleboxOverride("fill", UiFactory.MakeBox(new Color(0.32f, 0.82f, 1.0f), Colors.Transparent, 3, 0, 0, 0));
        shRow.AddChild(_shieldBar);

        var nitroRow = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        nitroRow.AddThemeConstantOverride("separation", 6);
        leftVBox.AddChild(nitroRow);

        var nitroCap = new Label { Text = "氮气", Modulate = new Color(1.0f, 0.78f, 0.30f), MouseFilter = Control.MouseFilterEnum.Ignore };
        nitroCap.AddThemeFontSizeOverride("font_size", 12);
        nitroRow.AddChild(nitroCap);

        _nitroBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 100,
            Value = 100,
            ShowPercentage = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(140f, 10f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _nitroBar.AddThemeStyleboxOverride("background", barBg);
        _nitroBar.AddThemeStyleboxOverride("fill", UiFactory.MakeBox(new Color(1.0f, 0.64f, 0.16f), Colors.Transparent, 3, 0, 0, 0));
        nitroRow.AddChild(_nitroBar);

        // =====================================================================
        // TOP-CENTER: Wave Countdown & 3-Parameter Spawner Readout
        // =====================================================================
        var waveAnchor = new CenterContainer
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            OffsetTop = 12f,
            OffsetBottom = 92f,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _root.AddChild(waveAnchor);

        var wavePanel = UiFactory.CreatePanel(
            new Color(0.09f, 0.09f, 0.10f, 0.86f),
            new Color(0.86f, 0.56f, 0.22f, 0.78f),
            6, 1, 14, 7);
        wavePanel.MouseFilter = Control.MouseFilterEnum.Ignore;
        waveAnchor.AddChild(wavePanel);

        var waveVBox = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(360f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        waveVBox.AddThemeConstantOverride("separation", 4);
        wavePanel.AddChild(waveVBox);

        _waveTitleLabel = new Label
        {
            Text = "第 1 波  ·  剩余 28.0s",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = new Color(1.0f, 0.94f, 0.78f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _waveTitleLabel.AddThemeFontSizeOverride("font_size", 16);
        waveVBox.AddChild(_waveTitleLabel);

        _waveTimeBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 100,
            Value = 100,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(340f, 8f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _waveTimeBar.AddThemeStyleboxOverride("background", barBg);
        _waveTimeBar.AddThemeStyleboxOverride("fill", UiFactory.MakeBox(new Color(0.95f, 0.68f, 0.20f), Colors.Transparent, 3, 0, 0, 0));
        waveVBox.AddChild(_waveTimeBar);

        _spawnerStatsLabel = new Label
        {
            Text = "场上僵尸 0/24  |  刷怪 1.6/秒  |  本波击杀 0",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = new Color(0.82f, 0.88f, 0.92f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _spawnerStatsLabel.AddThemeFontSizeOverride("font_size", 12);
        waveVBox.AddChild(_spawnerStatsLabel);

        // =====================================================================
        // CENTER BANNER
        // =====================================================================
        var bannerAnchor = new CenterContainer
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            OffsetTop = 106f,
            OffsetBottom = 152f,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _root.AddChild(bannerAnchor);

        _bannerPanel = UiFactory.CreatePanel(
            new Color(0.08f, 0.08f, 0.09f, 0.88f),
            new Color(1.0f, 0.76f, 0.28f, 0.90f),
            6, 1, 18, 6);
        _bannerPanel.Visible = false;
        _bannerPanel.MouseFilter = Control.MouseFilterEnum.Ignore;
        bannerAnchor.AddChild(_bannerPanel);

        _bannerLabel = new Label
        {
            Text = "",
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _bannerLabel.AddThemeFontSizeOverride("font_size", 15);
        _bannerPanel.AddChild(_bannerLabel);

        // =====================================================================
        // BOTTOM-CENTER: Minimal Controls Hint
        // =====================================================================
        var hintAnchor = new CenterContainer
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetTop = -34f,
            OffsetBottom = -8f,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _root.AddChild(hintAnchor);

        var hintLabel = new Label
        {
            Text = "WASD / 方向键 驾驶转向   ·   Space / Shift 氮气冲撞   ·   急转漂移甩尾绞杀   ·   ESC 暂停",
            Modulate = new Color(0.92f, 0.90f, 0.84f, 0.72f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        hintLabel.AddThemeFontSizeOverride("font_size", 12);
        hintAnchor.AddChild(hintLabel);
    }

    public void SetHudVisible(bool visible)
    {
        if (_root != null) _root.Visible = visible;
    }

    public void ShowBanner(string text, Color color, float duration = 2.4f)
    {
        _bannerLabel.Text = text;
        _bannerLabel.Modulate = color;
        _bannerPanel.Visible = true;
        _bannerTimer = duration;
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

        _scrapFleetLabel.Text = $"⚙ 废铁 {convoy.Scrap}   |   🚂 1主 + {convoy.CarriageCount}/{GameConfig.MaxCarriages}厢";

        var tractor = convoy.MainTractor;
        if (tractor != null)
        {
            _hpBar.MaxValue = tractor.MaxHp;
            _hpBar.Value = tractor.Hp;
            _hpText.Text = $"{Mathf.CeilToInt(tractor.Hp)}/{Mathf.CeilToInt(tractor.MaxHp)}";

            _shieldBar.MaxValue = Mathf.Max(1f, tractor.MaxShield);
            _shieldBar.Value = tractor.Shield;
        }
        _nitroBar.Value = convoy.NitroFuel;

        var wave = enemies.Spawner.CurrentWave;
        float rem = enemies.Spawner.RemainingTime;
        _waveTitleLabel.Text = $"第 {wave.WaveNumber} 波   ·   剩余 {rem:0.0}s";
        _waveTimeBar.MaxValue = Mathf.Max(0.1f, wave.WaveDuration);
        _waveTimeBar.Value = rem;
        _spawnerStatsLabel.Text = $"场上僵尸 {enemies.ActiveCount}/{wave.MaxPopulation}   |   生成速率 {wave.SpawnRate:0.0}/秒   |   击杀 {enemies.WaveKills}";
    }
}
