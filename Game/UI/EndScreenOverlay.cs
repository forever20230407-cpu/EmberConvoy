using System;
using Godot;

namespace ConvoyArena.UI;

/// <summary>
/// Handles clean Title Start Screen, Pause Modal, and Game Over summary.
/// </summary>
public partial class EndScreenOverlay : CanvasLayer
{
    public event Action? OnStartRunClicked;
    public event Action? OnRestartRunClicked;
    public event Action? OnResumeClicked;
    public event Action? OnToggleMuteClicked;
    public event Action? OnToggleShakeClicked;

    private Control _root = null!;
    private ColorRect _backdrop = null!;

    private PanelContainer _titlePanel = null!;
    private PanelContainer _pausePanel = null!;
    private Button _muteBtn = null!;
    private Button _shakeBtn = null!;

    private PanelContainer _gameOverPanel = null!;
    private Label _gameOverStats = null!;

    public void Initialize(Font font)
    {
        Layer = 30;
        ProcessMode = ProcessModeEnum.Always;

        _root = new Control
        {
            Name = "ModalRoot",
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Theme = UiFactory.CreateTheme(font, 14),
            Visible = false
        };
        AddChild(_root);

        _backdrop = new ColorRect
        {
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Color = new Color(0.03f, 0.03f, 0.04f, 0.72f),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _root.AddChild(_backdrop);

        var center = new CenterContainer
        {
            AnchorRight = 1f,
            AnchorBottom = 1f
        };
        _root.AddChild(center);

        BuildTitlePanel(center);
        BuildPausePanel(center);
        BuildGameOverPanel(center);
    }

    private void BuildTitlePanel(Control parent)
    {
        _titlePanel = UiFactory.CreatePanel(
            new Color(0.10f, 0.10f, 0.12f, 0.95f),
            new Color(0.95f, 0.64f, 0.22f, 0.92f),
            10, 2, 28, 22);
        _titlePanel.CustomMinimumSize = new Vector2(460f, 0f);
        parent.AddChild(_titlePanel);

        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", 12);
        _titlePanel.AddChild(v);

        var title = new Label
        {
            Text = "废土车队竞技场",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = new Color(1.0f, 0.86f, 0.44f)
        };
        title.AddThemeFontSizeOverride("font_size", 28);
        v.AddChild(title);

        var sub = new Label
        {
            Text = "CONVOY ARENA · 核心玩法原型",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = new Color(0.74f, 0.80f, 0.86f)
        };
        sub.AddThemeFontSizeOverride("font_size", 13);
        v.AddChild(sub);

        var rules = new Label
        {
            Text = "• 开局 1 辆主车头，在无障碍正方形场地内驾驶作战\n" +
                   "• WASD / 方向键转向驾驶，Space 氮气冲撞，急转漂移甩尾\n" +
                   "• 每波倒计时结束后进入车厢商店：购买 / 出售 / 刷新 / 调序 / 三合一升级",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(0.88f, 0.90f, 0.92f)
        };
        rules.AddThemeFontSizeOverride("font_size", 13);
        v.AddChild(rules);

        var startBtn = UiFactory.CreateStyledButton(
            "▶ 开始作战",
            new Color(0.22f, 0.46f, 0.24f),
            new Color(0.46f, 0.94f, 0.56f),
            Colors.White,
            17, 20, 10);
        startBtn.Pressed += () => OnStartRunClicked?.Invoke();
        v.AddChild(startBtn);
    }

    private void BuildPausePanel(Control parent)
    {
        _pausePanel = UiFactory.CreatePanel(
            new Color(0.10f, 0.10f, 0.12f, 0.96f),
            new Color(0.65f, 0.72f, 0.82f, 0.88f),
            10, 2, 24, 18);
        _pausePanel.CustomMinimumSize = new Vector2(340f, 0f);
        _pausePanel.Visible = false;
        parent.AddChild(_pausePanel);

        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", 10);
        _pausePanel.AddChild(v);

        var title = new Label
        {
            Text = "已暂停",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = Colors.White
        };
        title.AddThemeFontSizeOverride("font_size", 22);
        v.AddChild(title);

        var resumeBtn = UiFactory.CreateStyledButton("继续战斗 (ESC)",
            new Color(0.20f, 0.42f, 0.24f), new Color(0.46f, 0.92f, 0.54f), Colors.White, 14, 12, 8);
        resumeBtn.Pressed += () => OnResumeClicked?.Invoke();
        v.AddChild(resumeBtn);

        _muteBtn = UiFactory.CreateStyledButton("音效：开启",
            new Color(0.18f, 0.20f, 0.24f), new Color(0.48f, 0.54f, 0.62f), Colors.White, 13, 12, 6);
        _muteBtn.Pressed += () => OnToggleMuteClicked?.Invoke();
        v.AddChild(_muteBtn);

        _shakeBtn = UiFactory.CreateStyledButton("屏幕震动：开启",
            new Color(0.18f, 0.20f, 0.24f), new Color(0.48f, 0.54f, 0.62f), Colors.White, 13, 12, 6);
        _shakeBtn.Pressed += () => OnToggleShakeClicked?.Invoke();
        v.AddChild(_shakeBtn);

        var restartBtn = UiFactory.CreateStyledButton("重新开始本局",
            new Color(0.38f, 0.18f, 0.16f), new Color(0.92f, 0.44f, 0.36f), Colors.White, 13, 12, 8);
        restartBtn.Pressed += () => OnRestartRunClicked?.Invoke();
        v.AddChild(restartBtn);
    }

    private void BuildGameOverPanel(Control parent)
    {
        _gameOverPanel = UiFactory.CreatePanel(
            new Color(0.12f, 0.09f, 0.09f, 0.96f),
            new Color(0.96f, 0.34f, 0.26f, 0.92f),
            10, 2, 26, 20);
        _gameOverPanel.CustomMinimumSize = new Vector2(400f, 0f);
        _gameOverPanel.Visible = false;
        parent.AddChild(_gameOverPanel);

        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", 12);
        _gameOverPanel.AddChild(v);

        var title = new Label
        {
            Text = "主车头被摧毁 · 战斗结束",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = new Color(1.0f, 0.48f, 0.38f)
        };
        title.AddThemeFontSizeOverride("font_size", 24);
        v.AddChild(title);

        _gameOverStats = new Label
        {
            Text = "",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = new Color(0.92f, 0.90f, 0.86f)
        };
        _gameOverStats.AddThemeFontSizeOverride("font_size", 15);
        v.AddChild(_gameOverStats);

        var retryBtn = UiFactory.CreateStyledButton(
            "🔄 再来一局",
            new Color(0.24f, 0.46f, 0.24f),
            new Color(0.48f, 0.94f, 0.56f),
            Colors.White,
            16, 16, 10);
        retryBtn.Pressed += () => OnRestartRunClicked?.Invoke();
        v.AddChild(retryBtn);
    }

    public void ShowTitle()
    {
        _root.Visible = true;
        _titlePanel.Visible = true;
        _pausePanel.Visible = false;
        _gameOverPanel.Visible = false;
    }

    public void ShowPause(bool muted, bool shakeEnabled)
    {
        _root.Visible = true;
        _titlePanel.Visible = false;
        _pausePanel.Visible = true;
        _gameOverPanel.Visible = false;
        UpdatePauseButtons(muted, shakeEnabled);
    }

    public void UpdatePauseButtons(bool muted, bool shakeEnabled)
    {
        _muteBtn.Text = muted ? "音效：已静音" : "音效：开启";
        _shakeBtn.Text = shakeEnabled ? "屏幕震动：开启" : "屏幕震动：关闭";
    }

    public void ShowGameOver(int waveReached, int totalKills, int carriageCount)
    {
        _root.Visible = true;
        _titlePanel.Visible = false;
        _pausePanel.Visible = false;
        _gameOverPanel.Visible = true;
        _gameOverStats.Text = $"抵达波次：第 {waveReached} 波\n累计击杀僵尸：{totalKills}\n最终编队：1 主车 + {carriageCount} 节车厢";
    }

    public void HideAll()
    {
        _root.Visible = false;
    }
}
