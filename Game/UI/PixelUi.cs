using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.UI;

/// <summary>
/// 按钮视觉色调主题。
/// </summary>
public enum UiTone
{
    Neutral,
    Ember,
    Ion,
    Fusion,
    Danger
}

/// <summary>
/// 像素工业风 UI 构建器：集中管理字体、色板、九宫格面板与常用控件工厂方法。
/// </summary>
public sealed class PixelUi
{
    public static readonly Color ArmorOutline = Color.FromHtml("#090B0E");
    public static readonly Color ArmorBase = Color.FromHtml("#181E27");
    public static readonly Color ArmorPlate = Color.FromHtml("#232B37");
    public static readonly Color ArmorTrim = Color.FromHtml("#354050");

    public static readonly Color EmberCore = Color.FromHtml("#FF8A2B");
    public static readonly Color EmberBright = Color.FromHtml("#FFC15E");
    public static readonly Color IonCore = Color.FromHtml("#2EE6FF");
    public static readonly Color IonBright = Color.FromHtml("#A6F6FF");
    public static readonly Color FusionGold = Color.FromHtml("#FFD447");
    public static readonly Color AuraMint = Color.FromHtml("#42F5B8");
    public static readonly Color GunLime = Color.FromHtml("#74E36B");
    public static readonly Color AlertCrimson = Color.FromHtml("#FF3E36");
    public static readonly Color AlertSoft = Color.FromHtml("#FF8A80");

    public static readonly Color TextPrimary = Color.FromHtml("#EEF3F8");
    public static readonly Color TextSecondary = Color.FromHtml("#A6B4C4");
    public static readonly Color TextMuted = Color.FromHtml("#627080");

    public Font PixelFont { get; }
    public Font NumericFont { get; }
    public Font BodyFont { get; }
    public Theme BaseTheme { get; }

    private readonly Dictionary<string, Texture2D?> _textureCache = new(StringComparer.OrdinalIgnoreCase);

    public PixelUi()
    {
        BodyFont = new SystemFont
        {
            FontNames = new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Segoe UI" },
            Antialiasing = TextServer.FontAntialiasing.Gray
        };

        PixelFont = LoadPixelFont("res://Assets/Fonts/fusion-pixel-12px-proportional-zh_hans.ttf", BodyFont);
        NumericFont = LoadPixelFont("res://Assets/Fonts/Silkscreen-Regular.ttf", PixelFont);
        BaseTheme = new Theme
        {
            DefaultFont = BodyFont,
            DefaultFontSize = 13
        };
        BaseTheme.SetStylebox(
            "panel",
            "TooltipPanel",
            CreateFlatBox(new Color(0.06f, 0.08f, 0.12f, 0.97f), IonCore.Darkened(0.25f), 2, 10f, 7f));
        BaseTheme.SetFont("font", "TooltipLabel", BodyFont);
        BaseTheme.SetFontSize("font_size", "TooltipLabel", 12);
        BaseTheme.SetColor("font_color", "TooltipLabel", TextPrimary);
    }

    public static T AddChildNode<T>(Node parent, T child) where T : Node
    {
        parent.AddChild(child);
        return child;
    }

    public static Color GetTierColor(int tier)
    {
        return tier switch
        {
            1 => Color.FromHtml("#B8C8D8"),
            2 => IonCore,
            _ => FusionGold
        };
    }

    public static Color GetModuleCategoryColor(ModuleCategory category) => category switch
    {
        ModuleCategory.Weapon => GunLime,
        ModuleCategory.Generator => FusionGold,
        ModuleCategory.Support => AuraMint,
        _ => IonCore
    };

    public static string GetModuleCategoryIconKey(ModuleCategory category) => category switch
    {
        ModuleCategory.Weapon => "icon_role_gun",
        ModuleCategory.Generator => "icon_role_gen",
        ModuleCategory.Support => "icon_role_sup",
        _ => "icon_convoy"
    };

    public static string GetOfferIconKey(ShopOffer offer) => offer.Kind switch
    {
        ShopOfferKind.TractorPart => "icon_role_gun",
        ShopOfferKind.CarriageHull => "icon_convoy",
        _ => GetModuleCategoryIconKey(offer.MountModule!.Category)
    };

    public Control CreateRootControl(string name, bool visible = false, bool passInput = false)
    {
        return new Control
        {
            Name = name,
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Theme = BaseTheme,
            Visible = visible,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            MouseFilter = passInput ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop
        };
    }

    public Texture2D? LoadTexture(string key)
    {
        if (_textureCache.TryGetValue(key, out Texture2D? cached))
        {
            return cached;
        }

        string resPath = $"res://Assets/Sprites/UI/{key}.png";
        Texture2D? texture = ResourceLoader.Exists(resPath)
            ? ResourceLoader.Load<Texture2D>(resPath)
            : null;

        if (texture == null)
        {
            string absolutePath = ProjectSettings.GlobalizePath(resPath);
            if (File.Exists(absolutePath) && Image.LoadFromFile(absolutePath) is { } img)
            {
                texture = ImageTexture.CreateFromImage(img);
            }
        }

        _textureCache[key] = texture;
        return texture;
    }

    public StyleBox CreateNineSliceBox(
        string textureKey,
        float margin,
        float padX,
        float padY,
        float yShift = 0f)
    {
        Texture2D? texture = LoadTexture(textureKey);
        if (texture == null)
        {
            return CreateFlatBox(ArmorBase, ArmorTrim, 2, padX, padY);
        }

        return new StyleBoxTexture
        {
            Texture = texture,
            TextureMarginLeft = margin,
            TextureMarginTop = margin,
            TextureMarginRight = margin,
            TextureMarginBottom = margin,
            ContentMarginLeft = padX,
            ContentMarginRight = padX,
            ContentMarginTop = padY + yShift,
            ContentMarginBottom = Mathf.Max(2f, padY - yShift)
        };
    }

    public static StyleBoxFlat CreateFlatBox(
        Color backgroundColor,
        Color borderColor,
        int borderWidth = 2,
        float padX = 6f,
        float padY = 4f)
    {
        return new StyleBoxFlat
        {
            BgColor = backgroundColor,
            BorderColor = borderColor,
            BorderWidthLeft = borderWidth,
            BorderWidthTop = borderWidth,
            BorderWidthRight = borderWidth,
            BorderWidthBottom = borderWidth,
            ContentMarginLeft = padX,
            ContentMarginRight = padX,
            ContentMarginTop = padY,
            ContentMarginBottom = padY
        };
    }

    public static HBoxContainer CreateHBox(
        int separation = 6,
        BoxContainer.AlignmentMode alignment = BoxContainer.AlignmentMode.Begin,
        bool passInput = false)
    {
        var box = new HBoxContainer
        {
            Alignment = alignment,
            MouseFilter = passInput ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Pass
        };
        box.AddThemeConstantOverride("separation", separation);
        return box;
    }

    public static VBoxContainer CreateVBox(
        int separation = 6,
        bool expandHorizontal = false,
        bool passInput = false)
    {
        var box = new VBoxContainer
        {
            MouseFilter = passInput ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Pass
        };

        if (expandHorizontal)
        {
            box.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        }

        box.AddThemeConstantOverride("separation", separation);
        return box;
    }

    public PanelContainer CreatePanel(
        string textureKey,
        float cornerMargin,
        float padX,
        float padY,
        out VBoxContainer body,
        int separation = 6,
        bool passInput = false)
    {
        var panel = new PanelContainer
        {
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            MouseFilter = passInput ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop
        };
        panel.AddThemeStyleboxOverride("panel", CreateNineSliceBox(textureKey, cornerMargin, padX, padY));

        body = AddChildNode(panel, CreateVBox(separation, passInput: true));
        return panel;
    }

    public Label CreateLabel(
        string text,
        int fontSize,
        Color color,
        bool usePixelFont = true,
        bool useNumericFont = false,
        HorizontalAlignment align = HorizontalAlignment.Left,
        bool wrap = false)
    {
        var label = new Label
        {
            Text = text,
            HorizontalAlignment = align,
            AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };

        Font chosenFont = !usePixelFont
            ? BodyFont
            : useNumericFont ? NumericFont : PixelFont;

        label.AddThemeFontOverride("font", chosenFont);
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);

        if (usePixelFont)
        {
            label.AddThemeColorOverride("font_shadow_color", new Color(0.03f, 0.04f, 0.06f, 0.9f));
            label.AddThemeConstantOverride("shadow_offset_y", 2);
        }

        return label;
    }

    public TextureRect CreateIcon(string textureKey, float width, float height = -1f)
    {
        return new TextureRect
        {
            Texture = LoadTexture(textureKey),
            CustomMinimumSize = new Vector2(width, height > 0f ? height : width),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
    }

    public TextureRect CreateHazardStrip(float height = 8f)
    {
        return new TextureRect
        {
            Texture = LoadTexture("hazard_strip_tile"),
            CustomMinimumSize = new Vector2(0f, height),
            StretchMode = TextureRect.StretchModeEnum.Tile,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            TextureRepeat = CanvasItem.TextureRepeatEnum.Enabled,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
    }

    public Button CreateButton(
        string text,
        UiTone tone = UiTone.Neutral,
        string? iconKey = null,
        int fontSize = 14,
        float padX = 12f,
        float padY = 6f,
        Action? onClick = null)
    {
        var button = new Button
        {
            Text = text,
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest
        };

        if (iconKey != null)
        {
            button.Icon = LoadTexture(iconKey);
            bool iconOnly = string.IsNullOrEmpty(text);
            button.IconAlignment = iconOnly
                ? HorizontalAlignment.Center
                : HorizontalAlignment.Left;
            button.AddThemeConstantOverride("icon_max_width", Mathf.Clamp(fontSize + 4, 14, 20));
            button.AddThemeConstantOverride("h_separation", iconOnly ? 0 : 6);
        }

        button.AddThemeFontOverride("font", PixelFont);
        button.AddThemeFontSizeOverride("font_size", fontSize);
        button.AddThemeColorOverride("font_color", TextPrimary);
        button.AddThemeColorOverride("font_hover_color", Colors.White);
        button.AddThemeColorOverride("font_pressed_color", TextPrimary);
        button.AddThemeColorOverride("font_disabled_color", TextMuted);

        ApplyButtonTone(button, tone, padX, padY);

        if (onClick != null)
        {
            button.Pressed += onClick;
        }

        return button;
    }

    public void ApplyButtonTone(Button button, UiTone tone, float padX = 12f, float padY = 6f)
    {
        string prefix = tone switch
        {
            UiTone.Ember => "btn_ember",
            UiTone.Ion => "btn_ion",
            UiTone.Fusion => "btn_fusion",
            UiTone.Danger => "btn_danger",
            _ => "btn_mech"
        };

        float cornerMargin = tone == UiTone.Ember ? 20f : 16f;
        button.AddThemeStyleboxOverride("normal", CreateNineSliceBox($"{prefix}_normal", cornerMargin, padX, padY));
        button.AddThemeStyleboxOverride("hover", CreateNineSliceBox($"{prefix}_hover", cornerMargin, padX, padY));
        button.AddThemeStyleboxOverride("pressed", CreateNineSliceBox($"{prefix}_pressed", cornerMargin, padX, padY, yShift: 2f));
        button.AddThemeStyleboxOverride("disabled", CreateNineSliceBox("btn_mech_disabled", 16f, padX, padY));
    }

    public ProgressBar CreateProgressBar(Color fillColor, float height = 14f)
    {
        var bar = new ProgressBar
        {
            ShowPercentage = false,
            MaxValue = 100,
            Value = 100,
            CustomMinimumSize = new Vector2(120f, height),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };

        bar.AddThemeStyleboxOverride("background", CreateFlatBox(new Color(0.05f, 0.07f, 0.10f), ArmorOutline, 2, 0f, 0f));
        bar.AddThemeStyleboxOverride("fill", CreateFlatBox(fillColor, ArmorOutline, 2, 0f, 0f));
        return bar;
    }

    public Control CreateKeycapHint(string keyText, string actionDescription)
    {
        HBoxContainer row = CreateHBox(5, passInput: true);

        PanelContainer keyCap = AddChildNode(row, new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore });
        keyCap.AddThemeStyleboxOverride("panel", CreateFlatBox(ArmorPlate, ArmorTrim, 2, 6f, 2f));
        keyCap.AddChild(CreateLabel(keyText, 11, EmberBright, useNumericFont: true, align: HorizontalAlignment.Center));

        row.AddChild(CreateLabel(actionDescription, 12, TextSecondary, usePixelFont: false));
        return row;
    }

    public static void ClearChildren(Node parent)
    {
        for (int i = parent.GetChildCount() - 1; i >= 0; i--)
        {
            Node child = parent.GetChild(i);
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }

    private static Font LoadPixelFont(string resPath, Font fallback)
    {
        FontFile? fontFile = ResourceLoader.Exists(resPath)
            ? ResourceLoader.Load<FontFile>(resPath)
            : null;

        if (fontFile == null)
        {
            string absolutePath = ProjectSettings.GlobalizePath(resPath);
            if (File.Exists(absolutePath))
            {
                var loaded = new FontFile();
                if (loaded.LoadDynamicFont(absolutePath) == Error.Ok)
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
}
