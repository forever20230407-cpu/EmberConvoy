using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using ConvoyArena.Core;

namespace ConvoyArena.Menu;

/// <summary>
/// 独立主菜单场景主控：
/// 组合动态废土公路世界、宽广黄昏暗角、极简复古工业像素 UI、独立循环背景音乐与平滑场景切换。
/// 不加载任何战斗、敌人、伤害或经济系统。
/// </summary>
public partial class MainMenuScene : Control
{
    private const string GameplayScenePath = "res://Scenes/Main.tscn";
    private const string BgmResPath = "res://Sound/The_Heavy_March.mp3";
    private const string UiClickSfxPath = "res://Assets/Audio/Sfx/ui_interact.wav";
    private const float BgmTargetDb = -8.5f;
    private const float BgmSilentDb = -48f;

    // 低饱和、克制的工业废土 UI 色板（无霓虹、无过曝）
    private static readonly Color ColBoneBright = Color.FromHtml("#EAE3D6");
    private static readonly Color ColAshText = Color.FromHtml("#A8A196");
    private static readonly Color ColMutedIron = Color.FromHtml("#68635D");
    private static readonly Color ColDimHint = Color.FromHtml("#66615B");
    private static readonly Color ColHairline = Color.FromHtml("#383534");
    private static readonly Color ColEmberMuted = Color.FromHtml("#C8743A");
    private static readonly Color ColEmberSoft = Color.FromHtml("#A65B2B");
    private static readonly Color ColShadowInk = new(0.03f, 0.032f, 0.045f, 0.92f);

    private enum TransitionMode
    {
        None,
        FadeIn,
        ToGame,
        ToQuit
    }

    private sealed class MenuItemWidget
    {
        public Control Row = null!;
        public ColorRect Indicator = null!;
        public ColorRect Underline = null!;
        public Label IndexLabel = null!;
        public Label TextLabel = null!;
        public Action OnActivate = null!;
        public float HoverBlend;
    }

    private MainMenuWorld _world = null!;
    private ColorRect _vignetteOverlay = null!;
    private ShaderMaterial? _vignetteMat;

    private Control _uiCanvas = null!;
    private TextureRect _crestIcon = null!;
    private VBoxContainer _mainMenuBox = null!;
    private VBoxContainer _settingsBox = null!;
    private Label _footerHint = null!;

    private Label _volumeBarLabel = null!;
    private Label _volumePctLabel = null!;
    private Button _muteToggleBtn = null!;
    private Button _shakeToggleBtn = null!;

    private Font _zhPixelFont = null!;
    private Font _titleBoldFont = null!;
    private Font _monoPixelFont = null!;

    private AudioStreamPlayer _bgmPlayer = null!;
    private AudioStreamPlayer _uiClickPlayer = null!;

    private readonly List<MenuItemWidget> _menuItems = new(3);
    private int _selectedIndex;
    private bool _inSettings;
    private float _elapsed;

    private TransitionMode _transition = TransitionMode.FadeIn;
    private float _transitionTimer;
    private float _transitionDuration = 1.05f;
    private float _bgmFadeFactor;
    private bool _captureScreenshotRequested;
    private string? _captureOutputPath;
    private float _captureDelay = 1.8f;

    public override void _Ready()
    {
        AnchorRight = 1f;
        AnchorBottom = 1f;
        TextureFilter = TextureFilterEnum.Nearest;
        GameSettings.ApplyAudioBuses();

        ParseOptionalCaptureArgs();
        LoadFonts();
        BuildSceneLayers();
        BuildAudioPlayers();
        SelectMenuItem(0, playSound: false);

        // 初始从暗色平滑淡入
        _transition = TransitionMode.FadeIn;
        _transitionTimer = 0f;
        _transitionDuration = 1.05f;
        SetFadeBlack(1f);
        _uiCanvas.Modulate = new Color(1f, 1f, 1f, 0f);
    }

    public override void _Process(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.05f);
        _elapsed += dt;

        _vignetteMat?.SetShaderParameter("u_time", _elapsed);

        // 余烬徽标极克制的呼吸微光
        if (_crestIcon != null)
        {
            float breath = 0.90f + 0.10f * Mathf.Sin(_elapsed * 1.85f);
            _crestIcon.Modulate = new Color(breath, 0.88f + 0.08f * breath, 0.84f + 0.08f * breath, 1f);
        }

        UpdateMenuItemAnimations(dt);
        UpdateTransitionAndMusic(dt);
        UpdateOptionalVisualCapture(dt);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_transition is TransitionMode.ToGame or TransitionMode.ToQuit)
        {
            return;
        }

        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
        {
            return;
        }

        if (_inSettings)
        {
            if (key.Keycode == Key.Escape)
            {
                CloseSettings();
                GetViewport().SetInputAsHandled();
            }
            return;
        }

        switch (key.Keycode)
        {
            case Key.Up or Key.W:
                SelectMenuItem(Mathf.PosMod(_selectedIndex - 1, _menuItems.Count), playSound: true);
                GetViewport().SetInputAsHandled();
                break;
            case Key.Down or Key.S:
                SelectMenuItem(Mathf.PosMod(_selectedIndex + 1, _menuItems.Count), playSound: true);
                GetViewport().SetInputAsHandled();
                break;
            case Key.Enter or Key.KpEnter or Key.Space:
                if (_selectedIndex >= 0 && _selectedIndex < _menuItems.Count)
                {
                    PlayUiTick();
                    _menuItems[_selectedIndex].OnActivate.Invoke();
                    GetViewport().SetInputAsHandled();
                }
                break;
        }
    }

    private void LoadFonts()
    {
        Font fallback = new SystemFont
        {
            FontNames = new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Segoe UI" }
        };
        _zhPixelFont = LoadPixelFont("res://Assets/Fonts/fusion-pixel-12px-proportional-zh_hans.ttf", fallback);
        _titleBoldFont = LoadPixelFont("res://Assets/Fonts/Silkscreen-Bold.ttf", _zhPixelFont);
        _monoPixelFont = LoadPixelFont("res://Assets/Fonts/Silkscreen-Regular.ttf", _zhPixelFont);
    }

    private void BuildSceneLayers()
    {
        // 1. 动态废土公路与 Sprite Stacking 车队世界层
        _world = new MainMenuWorld { Name = "MainMenuWorld" };
        AddChild(_world);

        // 2. 宽广柔和黄昏暗角 + 左侧暗色负空间 + 转场渐暗层
        _vignetteOverlay = new ColorRect
        {
            Name = "DuskVignetteOverlay",
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Color = Colors.White,
            MouseFilter = MouseFilterEnum.Ignore
        };
        Shader? vignetteShader = ResourceLoader.Load<Shader>("res://Assets/Shaders/menu_dusk_vignette.gdshader");
        if (vignetteShader != null)
        {
            _vignetteMat = new ShaderMaterial { Shader = vignetteShader };
            _vignetteMat.SetShaderParameter("fade_black", 1.0f);
            _vignetteOverlay.Material = _vignetteMat;
        }
        else
        {
            _vignetteOverlay.Color = new Color(0.03f, 0.035f, 0.05f, 0.45f);
        }
        AddChild(_vignetteOverlay);

        // 3. 极简复古工业像素 UI 层（位于左侧暗色负空间）
        _uiCanvas = new Control
        {
            Name = "MenuUiCanvas",
            AnchorRight = 1f,
            AnchorBottom = 1f,
            TextureFilter = TextureFilterEnum.Nearest,
            MouseFilter = MouseFilterEnum.Pass
        };
        AddChild(_uiCanvas);

        BuildLeftColumnUi();
    }

    private void BuildLeftColumnUi()
    {
        var anchor = new VBoxContainer
        {
            Name = "LeftColumn",
            AnchorTop = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = 78f,
            OffsetRight = 468f,
            OffsetTop = -206f,
            OffsetBottom = 206f,
            MouseFilter = MouseFilterEnum.Pass
        };
        anchor.AddThemeConstantOverride("separation", 0);
        _uiCanvas.AddChild(anchor);

        // ---- 顶部微小工业编组编号 ----
        anchor.AddChild(CreatePixelLabel("SECTOR 07 // LAST CONVOY", 10, ColMutedIron, _monoPixelFont));
        anchor.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 12f) });

        // ---- EmberConvoy Logo 组合 ----
        var brandRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        brandRow.AddThemeConstantOverride("separation", 14);
        anchor.AddChild(brandRow);

        _crestIcon = new TextureRect
        {
            Texture = SpriteStackAsset.LoadTexture("res://Assets/Sprites/Menu/menu_ember_crest.png"),
            CustomMinimumSize = new Vector2(44f, 44f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = TextureFilterEnum.Nearest,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore
        };
        brandRow.AddChild(_crestIcon);

        var titleStack = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        titleStack.AddThemeConstantOverride("separation", 2);
        brandRow.AddChild(titleStack);

        titleStack.AddChild(CreatePixelLabel("EMBER CONVOY", 28, ColBoneBright, _titleBoldFont, shadowOffsetY: 3));
        titleStack.AddChild(CreatePixelLabel("余 烬 车 队", 20, ColEmberMuted, _zhPixelFont, shadowOffsetY: 2));

        anchor.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 16f) });

        // ---- 极简 2px 工业铁丝分隔线（无繁复边框） ----
        var ruleRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        ruleRow.AddThemeConstantOverride("separation", 0);
        anchor.AddChild(ruleRow);
        ruleRow.AddChild(new ColorRect { CustomMinimumSize = new Vector2(22f, 2f), Color = ColEmberMuted, MouseFilter = MouseFilterEnum.Ignore });
        ruleRow.AddChild(new ColorRect { CustomMinimumSize = new Vector2(204f, 2f), Color = ColHairline, MouseFilter = MouseFilterEnum.Ignore });

        anchor.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 10f) });
        anchor.AddChild(CreatePixelLabel("余烬未熄 · 荒野独行", 12, ColMutedIron, _zhPixelFont));
        anchor.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 44f) });

        // ---- 主菜单纵向按钮列表 ----
        _mainMenuBox = new VBoxContainer { Name = "MainButtons", MouseFilter = MouseFilterEnum.Pass };
        _mainMenuBox.AddThemeConstantOverride("separation", 10);
        anchor.AddChild(_mainMenuBox);

        AddMenuAction("01", "开始游戏", BeginTransitionToGame);
        AddMenuAction("02", "设置", OpenSettings);
        AddMenuAction("03", "退出游戏", BeginTransitionToQuit);

        // ---- 极简内联设置视图（点击“设置”后平滑切换，无大面积遮挡面板） ----
        _settingsBox = new VBoxContainer
        {
            Name = "SettingsPanel",
            Visible = false,
            MouseFilter = MouseFilterEnum.Pass
        };
        _settingsBox.AddThemeConstantOverride("separation", 14);
        anchor.AddChild(_settingsBox);
        BuildSettingsContent(_settingsBox);

        // ---- 左下角克制的操作提示 ----
        _footerHint = CreatePixelLabel("W / S 选择   ·   ENTER 确认", 11, ColDimHint, _zhPixelFont, shadowOffsetY: 1);
        _footerHint.AnchorTop = 1f;
        _footerHint.AnchorBottom = 1f;
        _footerHint.OffsetLeft = 78f;
        _footerHint.OffsetTop = -40f;
        _footerHint.OffsetRight = 360f;
        _footerHint.OffsetBottom = -18f;
        _uiCanvas.AddChild(_footerHint);
    }

    private void AddMenuAction(string indexTag, string labelText, Action onActivate)
    {
        int itemIndex = _menuItems.Count;

        var row = new Control
        {
            CustomMinimumSize = new Vector2(256f, 38f),
            MouseDefaultCursorShape = CursorShape.PointingHand,
            MouseFilter = MouseFilterEnum.Stop
        };
        _mainMenuBox.AddChild(row);

        var indicator = new ColorRect
        {
            Position = new Vector2(0f, 10f),
            Size = new Vector2(3f, 18f),
            Color = new Color(ColEmberMuted.R, ColEmberMuted.G, ColEmberMuted.B, 0f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        row.AddChild(indicator);

        var indexLbl = CreatePixelLabel(indexTag, 10, ColMutedIron, _monoPixelFont, shadowOffsetY: 1);
        indexLbl.Position = new Vector2(12f, 13f);
        row.AddChild(indexLbl);

        var textLbl = CreatePixelLabel(labelText, 19, ColAshText, _zhPixelFont, shadowOffsetY: 2);
        textLbl.Position = new Vector2(40f, 7f);
        row.AddChild(textLbl);

        var underline = new ColorRect
        {
            Position = new Vector2(12f, 35f),
            Size = new Vector2(0f, 1f),
            Color = new Color(ColEmberSoft.R, ColEmberSoft.G, ColEmberSoft.B, 0.72f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        row.AddChild(underline);

        var widget = new MenuItemWidget
        {
            Row = row,
            Indicator = indicator,
            Underline = underline,
            IndexLabel = indexLbl,
            TextLabel = textLbl,
            OnActivate = onActivate
        };
        _menuItems.Add(widget);

        row.MouseEntered += () =>
        {
            if (_transition is TransitionMode.ToGame or TransitionMode.ToQuit)
            {
                return;
            }
            SelectMenuItem(itemIndex, playSound: itemIndex != _selectedIndex);
        };

        row.GuiInput += ev =>
        {
            if (_transition is TransitionMode.ToGame or TransitionMode.ToQuit)
            {
                return;
            }
            if (ev is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
            {
                SelectMenuItem(itemIndex, playSound: false);
                PlayUiTick();
                onActivate.Invoke();
            }
        };
    }

    private void BuildSettingsContent(VBoxContainer parent)
    {
        parent.AddChild(CreatePixelLabel("SETTINGS // 系统设置", 12, ColEmberMuted, _monoPixelFont));

        // 1. 音乐音量步进调节
        var volRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Pass };
        volRow.AddThemeConstantOverride("separation", 10);
        parent.AddChild(volRow);

        Label volCaption = CreatePixelLabel("音乐音量", 15, ColAshText, _zhPixelFont);
        volCaption.CustomMinimumSize = new Vector2(88f, 0f);
        volRow.AddChild(volCaption);

        Button minusBtn = CreateMinimalTextButton("[-]", () => AdjustMusicVolume(-0.1f));
        volRow.AddChild(minusBtn);

        _volumeBarLabel = CreatePixelLabel("■■■■■■■□□□", 12, ColEmberMuted, _zhPixelFont);
        _volumeBarLabel.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        volRow.AddChild(_volumeBarLabel);

        Button plusBtn = CreateMinimalTextButton("[+]", () => AdjustMusicVolume(0.1f));
        volRow.AddChild(plusBtn);

        _volumePctLabel = CreatePixelLabel("75%", 11, ColBoneBright, _monoPixelFont);
        _volumePctLabel.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        volRow.AddChild(_volumePctLabel);

        // 2. 全局声音开关
        var muteRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Pass };
        muteRow.AddThemeConstantOverride("separation", 10);
        parent.AddChild(muteRow);

        Label muteCaption = CreatePixelLabel("全局音频", 15, ColAshText, _zhPixelFont);
        muteCaption.CustomMinimumSize = new Vector2(88f, 0f);
        muteRow.AddChild(muteCaption);

        _muteToggleBtn = CreateMinimalTextButton("开启", () =>
        {
            GameSettings.Muted = !GameSettings.Muted;
            RefreshSettingsLabels();
            if (!GameSettings.Muted)
            {
                PlayUiTick();
            }
        });
        muteRow.AddChild(_muteToggleBtn);

        // 3. 战斗震屏开关
        var shakeRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Pass };
        shakeRow.AddThemeConstantOverride("separation", 10);
        parent.AddChild(shakeRow);

        Label shakeCaption = CreatePixelLabel("战斗震屏", 15, ColAshText, _zhPixelFont);
        shakeCaption.CustomMinimumSize = new Vector2(88f, 0f);
        shakeRow.AddChild(shakeCaption);

        _shakeToggleBtn = CreateMinimalTextButton("开启", () =>
        {
            GameSettings.ShakeEnabled = !GameSettings.ShakeEnabled;
            PlayUiTick();
            RefreshSettingsLabels();
        });
        shakeRow.AddChild(_shakeToggleBtn);

        parent.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 6f) });

        // 4. 返回主菜单
        Button backBtn = CreateMinimalTextButton("← 返回主菜单 [ESC]", CloseSettings, accent: true);
        parent.AddChild(backBtn);

        RefreshSettingsLabels();
    }

    private Button CreateMinimalTextButton(string text, Action onClick, bool accent = false)
    {
        var btn = new Button
        {
            Text = text,
            Flat = true,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            Alignment = HorizontalAlignment.Left
        };
        btn.AddThemeFontOverride("font", _zhPixelFont);
        btn.AddThemeFontSizeOverride("font_size", 15);
        btn.AddThemeColorOverride("font_color", accent ? ColEmberMuted : ColBoneBright);
        btn.AddThemeColorOverride("font_hover_color", Colors.White);
        btn.AddThemeColorOverride("font_pressed_color", ColEmberMuted);
        btn.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        btn.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
        btn.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());
        btn.Pressed += onClick;
        return btn;
    }

    private void AdjustMusicVolume(float delta)
    {
        float next = Mathf.Round((GameSettings.MusicVolume + delta) * 10f) * 0.1f;
        GameSettings.MusicVolume = Mathf.Clamp(next, 0f, 1f);
        if (GameSettings.Muted && GameSettings.MusicVolume > 0f)
        {
            GameSettings.Muted = false;
        }
        PlayUiTick();
        RefreshSettingsLabels();
    }

    private void RefreshSettingsLabels()
    {
        int filled = Mathf.Clamp(Mathf.RoundToInt(GameSettings.MusicVolume * 10f), 0, 10);
        _volumeBarLabel.Text = new string('■', filled) + new string('□', 10 - filled);
        _volumePctLabel.Text = $"{filled * 10}%";

        _muteToggleBtn.Text = GameSettings.Muted ? "[ 已静音 ]" : "[ 开启 ]";
        _muteToggleBtn.AddThemeColorOverride("font_color", GameSettings.Muted ? ColMutedIron : ColBoneBright);

        _shakeToggleBtn.Text = GameSettings.ShakeEnabled ? "[ 开启 ]" : "[ 关闭 ]";
        _shakeToggleBtn.AddThemeColorOverride("font_color", GameSettings.ShakeEnabled ? ColBoneBright : ColMutedIron);
    }

    private void OpenSettings()
    {
        _inSettings = true;
        _mainMenuBox.Visible = false;
        _settingsBox.Visible = true;
        _footerHint.Text = "ESC 返回主菜单";
        RefreshSettingsLabels();
    }

    private void CloseSettings()
    {
        PlayUiTick();
        _inSettings = false;
        _settingsBox.Visible = false;
        _mainMenuBox.Visible = true;
        _footerHint.Text = "W / S 选择   ·   ENTER 确认";
    }

    private void SelectMenuItem(int index, bool playSound)
    {
        _selectedIndex = Mathf.Clamp(index, 0, Mathf.Max(0, _menuItems.Count - 1));
        if (playSound)
        {
            PlayUiTick();
        }
    }

    private void UpdateMenuItemAnimations(float dt)
    {
        float blendSpeed = 1f - Mathf.Exp(-12f * dt);
        for (int i = 0; i < _menuItems.Count; i++)
        {
            MenuItemWidget item = _menuItems[i];
            float target = (!_inSettings && i == _selectedIndex) ? 1f : 0f;
            item.HoverBlend = Mathf.Lerp(item.HoverBlend, target, blendSpeed);

            float b = item.HoverBlend;
            float shiftX = b * 7f;
            item.Indicator.Color = new Color(ColEmberMuted.R, ColEmberMuted.G, ColEmberMuted.B, b * 0.95f);
            item.IndexLabel.Position = new Vector2(12f + shiftX, 13f);
            item.TextLabel.Position = new Vector2(40f + shiftX, 7f);

            item.IndexLabel.AddThemeColorOverride("font_color", ColMutedIron.Lerp(ColEmberMuted, b));
            item.TextLabel.AddThemeColorOverride("font_color", ColAshText.Lerp(ColBoneBright, b));

            item.Underline.Position = new Vector2(12f + shiftX, 35f);
            item.Underline.Size = new Vector2(158f * b, 1f);
        }
    }

    private void BuildAudioPlayers()
    {
        _bgmPlayer = new AudioStreamPlayer
        {
            Name = "MenuBgmPlayer",
            Bus = "Music",
            VolumeDb = BgmSilentDb
        };
        AddChild(_bgmPlayer);

        AudioStreamMP3? bgm = LoadMp3Stream(BgmResPath);
        if (bgm != null)
        {
            bgm.Loop = true;
            _bgmPlayer.Stream = bgm;
            _bgmPlayer.Play();
        }
        else
        {
            GD.PrintErr($"[MainMenuScene] Could not load menu BGM: {BgmResPath}");
        }

        _uiClickPlayer = new AudioStreamPlayer
        {
            Name = "MenuUiSfxPlayer",
            Bus = "UI",
            VolumeDb = -14f
        };
        if (ResourceLoader.Exists(UiClickSfxPath))
        {
            _uiClickPlayer.Stream = ResourceLoader.Load<AudioStream>(UiClickSfxPath);
        }
        AddChild(_uiClickPlayer);
    }

    private void PlayUiTick()
    {
        if (GameSettings.Muted || _uiClickPlayer.Stream == null)
        {
            return;
        }
        _uiClickPlayer.Play();
    }

    private void BeginTransitionToGame()
    {
        if (_transition is TransitionMode.ToGame or TransitionMode.ToQuit)
        {
            return;
        }
        _transition = TransitionMode.ToGame;
        _transitionTimer = 0f;
        _transitionDuration = 1.15f;
    }

    private void BeginTransitionToQuit()
    {
        if (_transition is TransitionMode.ToGame or TransitionMode.ToQuit)
        {
            return;
        }
        _transition = TransitionMode.ToQuit;
        _transitionTimer = 0f;
        _transitionDuration = 0.50f;
    }

    private void UpdateTransitionAndMusic(float dt)
    {
        switch (_transition)
        {
            case TransitionMode.FadeIn:
            {
                _transitionTimer += dt;
                float t = Mathf.Clamp(_transitionTimer / _transitionDuration, 0f, 1f);
                float smooth = t * t * (3f - 2f * t);
                SetFadeBlack(1f - smooth);

                // UI 略晚于画面柔和淡入
                float uiT = Mathf.Clamp((_transitionTimer - 0.22f) / 0.78f, 0f, 1f);
                _uiCanvas.Modulate = new Color(1f, 1f, 1f, uiT * uiT * (3f - 2f * uiT));

                // 背景音乐平滑淡入（约 2.2s 到达目标响度）
                _bgmFadeFactor = Mathf.Min(1f, _bgmFadeFactor + dt / 2.2f);
                ApplyBgmFade();

                if (t >= 1f)
                {
                    SetFadeBlack(0f);
                    _uiCanvas.Modulate = Colors.White;
                    _transition = TransitionMode.None;
                }
                break;
            }
            case TransitionMode.None:
            {
                if (_bgmFadeFactor < 1f)
                {
                    _bgmFadeFactor = Mathf.Min(1f, _bgmFadeFactor + dt / 2.2f);
                    ApplyBgmFade();
                }
                break;
            }
            case TransitionMode.ToGame:
            {
                _transitionTimer += dt;
                float t = Mathf.Clamp(_transitionTimer / _transitionDuration, 0f, 1f);

                // 菜单元素先行逐渐淡出并微弱左移
                float uiOut = Mathf.Clamp(_transitionTimer / 0.55f, 0f, 1f);
                float uiAlpha = 1f - uiOut * uiOut;
                _uiCanvas.Modulate = new Color(1f, 1f, 1f, uiAlpha);
                _uiCanvas.Position = new Vector2(-12f * uiOut, 0f);

                // 画面与音乐同步平滑渐暗 / 淡出
                float fadeSmooth = t * t * (3f - 2f * t);
                SetFadeBlack(fadeSmooth);
                _bgmFadeFactor = Mathf.Max(0f, 1f - fadeSmooth);
                ApplyBgmFade();

                if (t >= 1f)
                {
                    _bgmPlayer.Stop();
                    GetTree().ChangeSceneToFile(GameplayScenePath);
                }
                break;
            }
            case TransitionMode.ToQuit:
            {
                _transitionTimer += dt;
                float t = Mathf.Clamp(_transitionTimer / _transitionDuration, 0f, 1f);
                _uiCanvas.Modulate = new Color(1f, 1f, 1f, 1f - t);
                SetFadeBlack(t);
                _bgmFadeFactor = Mathf.Max(0f, 1f - t);
                ApplyBgmFade();

                if (t >= 1f)
                {
                    _bgmPlayer.Stop();
                    GetTree().Quit();
                }
                break;
            }
        }
    }

    private void ApplyBgmFade()
    {
        if (!_bgmPlayer.Playing)
        {
            return;
        }
        float curved = _bgmFadeFactor * _bgmFadeFactor;
        _bgmPlayer.VolumeDb = Mathf.Lerp(BgmSilentDb, BgmTargetDb, curved);
    }

    private void SetFadeBlack(float value)
    {
        _vignetteMat?.SetShaderParameter("fade_black", Mathf.Clamp(value, 0f, 1f));
    }

    private void ParseOptionalCaptureArgs()
    {
        string[] args = OS.GetCmdlineUserArgs();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--menu-capture" && i + 1 < args.Length)
            {
                _captureScreenshotRequested = true;
                _captureOutputPath = args[i + 1];
            }
            else if (args[i] == "--menu-capture-settings")
            {
                CallDeferred(MethodName.OpenSettings);
            }
        }
    }

    private void UpdateOptionalVisualCapture(float dt)
    {
        if (!_captureScreenshotRequested || string.IsNullOrEmpty(_captureOutputPath))
        {
            return;
        }

        _captureDelay -= dt;
        if (_captureDelay > 0f)
        {
            return;
        }

        _captureScreenshotRequested = false;
        Image? img = GetViewport().GetTexture().GetImage();
        if (img != null)
        {
            string? dir = Path.GetDirectoryName(_captureOutputPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            img.SavePng(_captureOutputPath);
        }
        GetTree().Quit();
    }

    private static Label CreatePixelLabel(
        string text,
        int fontSize,
        Color color,
        Font font,
        int shadowOffsetY = 2)
    {
        var label = new Label
        {
            Text = text,
            MouseFilter = MouseFilterEnum.Ignore
        };
        label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_shadow_color", ColShadowInk);
        label.AddThemeConstantOverride("shadow_offset_x", 0);
        label.AddThemeConstantOverride("shadow_offset_y", shadowOffsetY);
        return label;
    }

    private static Font LoadPixelFont(string resPath, Font fallback)
    {
        FontFile? fontFile = ResourceLoader.Exists(resPath)
            ? ResourceLoader.Load<FontFile>(resPath)
            : null;

        if (fontFile == null)
        {
            string abs = ProjectSettings.GlobalizePath(resPath);
            if (File.Exists(abs))
            {
                var loaded = new FontFile();
                if (loaded.LoadDynamicFont(abs) == Error.Ok)
                {
                    fontFile = loaded;
                }
            }
        }

        if (fontFile == null)
        {
            return fallback;
        }

        fontFile.Antialiasing = TextServer.FontAntialiasing.None;
        fontFile.Hinting = TextServer.Hinting.None;
        fontFile.SubpixelPositioning = TextServer.SubpixelPositioning.Disabled;

        return new FontVariation
        {
            BaseFont = fontFile,
            Fallbacks = new Godot.Collections.Array<Font> { fallback }
        };
    }

    private static AudioStreamMP3? LoadMp3Stream(string resPath)
    {
        if (ResourceLoader.Exists(resPath))
        {
            if (ResourceLoader.Load<AudioStreamMP3>(resPath) is { } resStream)
            {
                return resStream;
            }
        }

        string abs = ProjectSettings.GlobalizePath(resPath);
        if (File.Exists(abs))
        {
            byte[] bytes = File.ReadAllBytes(abs);
            return new AudioStreamMP3 { Data = bytes, Loop = true };
        }

        return null;
    }
}
