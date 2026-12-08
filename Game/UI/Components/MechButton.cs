using Godot;

namespace ConvoyArena.UI;

/// <summary>
/// Tactile Wasteland Modularism mechanical push-switch:
/// - 9-Slice chamfered armor button frames (Ember / Ion / Fusion / Danger / Neutral)
/// - Crisp pixel font label + optional pixel icon + optional status LED + hotkey chip
/// - Silent hover highlight (LED energizes), 100-140ms tactile press feel
/// </summary>
public partial class MechButton : Button
{
    private UiAtlas _atlas = null!;
    private MechButtonTone _tone;
    private MarginContainer? _contentMargin;
    private HBoxContainer? _contentRow;
    private TextureRect? _iconRect;
    private TextureRect? _ledRect;
    private Label _captionLabel = null!;
    private Label? _hotkeyLabel;
    private LedState _idleLed;
    private LedState _hoverLed;
    private float _padX;
    private float _padY;
    private float _minHeightHint;

    public override void _Ready()
    {
        base._Ready();
        CallDeferred(nameof(SyncMinSize));
    }

    private void SyncMinSize()
    {
        if (!IsInstanceValid(this) || _contentRow == null) return;
        Vector2 rowMin = _contentRow.GetCombinedMinimumSize();
        float w = Mathf.Ceil(rowMin.X + _padX * 2f + 8f);
        float h = Mathf.Max(_minHeightHint, Mathf.Ceil(rowMin.Y + _padY * 2f + 4f));
        // Respect any larger explicit CustomMinimumSize set by caller
        CustomMinimumSize = new Vector2(Mathf.Max(CustomMinimumSize.X, w), Mathf.Max(CustomMinimumSize.Y, h));
    }

    public static MechButton Create(
        UiAtlas atlas,
        WastelandTheme theme,
        string text,
        MechButtonTone tone = MechButtonTone.Neutral,
        string? iconKey = null,
        string? hotkeyTag = null,
        int fontSize = 14,
        float padX = 12f,
        float padY = 8f,
        bool showLed = false)
    {
        var btn = new MechButton
        {
            _atlas = atlas,
            _tone = tone,
            Text = "",
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            TextureFilter = TextureFilterEnum.Nearest,
            ClipContents = false
        };

        btn.ApplyToneStyles(tone, padX, padY);

        var row = new HBoxContainer
        {
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        row.AddThemeConstantOverride("separation", 6);

        var margin = new MarginContainer
        {
            AnchorRight = 1f,
            AnchorBottom = 1f,
            MouseFilter = MouseFilterEnum.Ignore
        };
        margin.AddThemeConstantOverride("margin_left", (int)padX);
        margin.AddThemeConstantOverride("margin_right", (int)padX);
        margin.AddThemeConstantOverride("margin_top", (int)padY);
        margin.AddThemeConstantOverride("margin_bottom", (int)padY);
        btn._contentMargin = margin;
        btn._contentRow = row;
        btn._padX = padX;
        btn._padY = padY;
        btn.AddChild(margin);
        margin.AddChild(row);
        row.MinimumSizeChanged += btn.SyncMinSize;

        btn._idleLed = tone switch
        {
            MechButtonTone.Ember => LedState.Ember,
            MechButtonTone.Ion => LedState.Ion,
            MechButtonTone.Fusion => LedState.Gold,
            MechButtonTone.Danger => LedState.Crimson,
            _ => LedState.Off
        };
        btn._hoverLed = tone switch
        {
            MechButtonTone.Ember => LedState.Gold,
            MechButtonTone.Danger => LedState.Crimson,
            MechButtonTone.Fusion => LedState.Gold,
            _ => LedState.Ion
        };

        if (showLed)
        {
            btn._ledRect = new TextureRect
            {
                Texture = atlas.GetLed(btn._idleLed),
                CustomMinimumSize = new Vector2(10f, 10f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                TextureFilter = TextureFilterEnum.Nearest,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Ignore
            };
            row.AddChild(btn._ledRect);
        }

        if (!string.IsNullOrEmpty(iconKey))
        {
            btn._iconRect = atlas.CreateIcon(iconKey, Mathf.Max(14f, fontSize + 2f));
            btn._iconRect.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            row.AddChild(btn._iconRect);
        }

        Color textCol = tone switch
        {
            MechButtonTone.Ember => Colors.White,
            MechButtonTone.Fusion => new Color(1.0f, 0.99f, 0.92f),
            MechButtonTone.Ion => WastelandTheme.IonBright,
            MechButtonTone.Danger => WastelandTheme.AlertSoft,
            _ => WastelandTheme.TextPrimary
        };

        btn._captionLabel = theme.CreatePixelLabel(text, fontSize, textCol, HorizontalAlignment.Center);
        btn._captionLabel.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(btn._captionLabel);

        if (!string.IsNullOrEmpty(hotkeyTag))
        {
            var chip = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
            chip.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.05f, 0.07f, 0.10f, 0.78f),
                BorderColor = new Color(WastelandTheme.ArmorSpecular.R, WastelandTheme.ArmorSpecular.G, WastelandTheme.ArmorSpecular.B, 0.55f),
                BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
                ContentMarginLeft = 4, ContentMarginRight = 4, ContentMarginTop = 1, ContentMarginBottom = 1
            });
            btn._hotkeyLabel = theme.CreatePixelLabel(hotkeyTag, 10, WastelandTheme.TextSecondary, HorizontalAlignment.Center, useNumeric: true);
            chip.AddChild(btn._hotkeyLabel);
            row.AddChild(chip);
        }

        // Compute clean minimum size immediately & refresh after font shaping in tree
        btn._minHeightHint = Mathf.Max(30f, fontSize + padY * 2f + 6f);
        btn.SyncMinSize();

        btn.MouseEntered += btn.OnHoverStart;
        btn.MouseExited += btn.OnHoverEnd;
        btn.ButtonDown += btn.OnPressDown;
        return btn;
    }

    public void SetCaption(string text)
    {
        if (_captionLabel != null)
        {
            _captionLabel.Text = text;
            // Reset X floor so shorter captions can shrink cleanly before re-measuring
            CustomMinimumSize = new Vector2(0f, CustomMinimumSize.Y);
            SyncMinSize();
            CallDeferred(nameof(SyncMinSize));
        }
    }

    public void SetIcon(string? iconKey)
    {
        if (_iconRect == null || _atlas == null) return;
        _iconRect.Texture = string.IsNullOrEmpty(iconKey) ? null : _atlas.Get(iconKey);
        _iconRect.Visible = _iconRect.Texture != null;
    }

    public void SetDisabledState(bool disabled)
    {
        Disabled = disabled;
        MouseDefaultCursorShape = disabled ? CursorShape.Arrow : CursorShape.PointingHand;
        if (_captionLabel != null)
        {
            _captionLabel.Modulate = disabled ? new Color(0.45f, 0.50f, 0.58f, 0.85f) : Colors.White;
        }
        if (_iconRect != null)
        {
            _iconRect.Modulate = disabled ? new Color(0.42f, 0.46f, 0.52f, 0.72f) : Colors.White;
        }
        if (_ledRect != null && _atlas != null)
        {
            _ledRect.Texture = _atlas.GetLed(disabled ? LedState.Off : _idleLed);
        }
    }

    public void SetTone(MechButtonTone tone, float padX = 12f, float padY = 8f)
    {
        _tone = tone;
        ApplyToneStyles(tone, padX, padY);
    }

    private void ApplyToneStyles(MechButtonTone tone, float padX, float padY)
    {
        AddThemeStyleboxOverride("normal", _atlas.MakeButtonBox(tone, "normal", padX, padY));
        AddThemeStyleboxOverride("hover", _atlas.MakeButtonBox(tone, "hover", padX, padY));
        AddThemeStyleboxOverride("pressed", _atlas.MakeButtonBox(tone, "pressed", padX, padY));
        AddThemeStyleboxOverride("disabled", _atlas.MakeButtonBox(tone, "disabled", padX, padY));
        AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
    }

    private void OnHoverStart()
    {
        if (Disabled) return;
        if (_ledRect != null && _atlas != null) _ledRect.Texture = _atlas.GetLed(_hoverLed);
    }

    private void OnHoverEnd()
    {
        if (Disabled) return;
        if (_ledRect != null && _atlas != null) _ledRect.Texture = _atlas.GetLed(_idleLed);
    }

    private void OnPressDown()
    {
        if (Disabled) return;
        // Snappy 110ms mechanical detent visual bounce (no blocking)
        var tw = CreateTween();
        tw.SetPauseMode(Tween.TweenPauseMode.Process);
        Modulate = new Color(1.16f, 1.14f, 1.08f, 1f);
        tw.TweenProperty(this, "modulate", Colors.White, UiAnim.PressDuration);
    }
}
