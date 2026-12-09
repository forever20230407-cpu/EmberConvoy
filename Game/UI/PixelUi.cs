using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.UI;

public enum UiTone { Neutral, Ember, Ion, Fusion, Danger }

public sealed class PixelUi
{
    public static readonly Color ArmorOutline = Color.FromHtml("#090B0E"), ArmorBase = Color.FromHtml("#181E27"),
        ArmorPlate = Color.FromHtml("#232B37"), ArmorTrim = Color.FromHtml("#354050"),
        EmberCore = Color.FromHtml("#FF8A2B"), EmberBright = Color.FromHtml("#FFC15E"),
        IonCore = Color.FromHtml("#2EE6FF"), IonBright = Color.FromHtml("#A6F6FF"),
        FusionGold = Color.FromHtml("#FFD447"), AuraMint = Color.FromHtml("#42F5B8"), GunLime = Color.FromHtml("#74E36B"),
        AlertCrimson = Color.FromHtml("#FF3E36"), AlertSoft = Color.FromHtml("#FF8A80"),
        TextPrimary = Color.FromHtml("#EEF3F8"), TextSecondary = Color.FromHtml("#A6B4C4"), TextMuted = Color.FromHtml("#627080");

    public Font PixelFont { get; }
    public Font NumericFont { get; }
    public Font BodyFont { get; }
    public Theme BaseTheme { get; }
    private readonly Dictionary<string, Texture2D?> _texCache = new(StringComparer.OrdinalIgnoreCase);

    public PixelUi()
    {
        BodyFont = new SystemFont { FontNames = new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Segoe UI" }, Antialiasing = TextServer.FontAntialiasing.Gray };
        PixelFont = LoadPixelFont("res://Assets/Fonts/fusion-pixel-12px-proportional-zh_hans.ttf", BodyFont);
        NumericFont = LoadPixelFont("res://Assets/Fonts/Silkscreen-Regular.ttf", PixelFont);
        BaseTheme = new Theme { DefaultFont = BodyFont, DefaultFontSize = 13 };
    }

    public static T Add<T>(Node parent, T child) where T : Node { parent.AddChild(child); return child; }
    public static Color TierColor(int tier) => tier == 1 ? Color.FromHtml("#B8C8D8") : tier == 2 ? IonCore : FusionGold;
    public static Color RoleColor(CarriageType t, bool tractor = false) => tractor ? EmberCore : t switch
    {
        CarriageType.Gun => GunLime, CarriageType.Saw => EmberCore, CarriageType.Gen => FusionGold, CarriageType.Sup => AuraMint, _ => IonCore
    };
    public static string RoleIconKey(CarriageType t, bool tractor = false) => tractor ? "icon_convoy" : t switch
    {
        CarriageType.Gun => "icon_role_gun", CarriageType.Saw => "icon_role_saw", CarriageType.Gen => "icon_role_gen", CarriageType.Sup => "icon_role_sup", _ => "icon_convoy"
    };

    public Control Root(string name, bool visible = false, bool passInput = false) => new()
    {
        Name = name, AnchorRight = 1f, AnchorBottom = 1f, Theme = BaseTheme, Visible = visible,
        TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        MouseFilter = passInput ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop
    };

    public Texture2D? Tex(string key)
    {
        if (_texCache.TryGetValue(key, out var cached)) return cached;
        string p = $"res://Assets/Sprites/UI/{key}.png";
        Texture2D? tex = ResourceLoader.Exists(p) ? ResourceLoader.Load<Texture2D>(p) : null;
        if (tex == null && ProjectSettings.GlobalizePath(p) is var abs && File.Exists(abs) && Image.LoadFromFile(abs) is { } img)
            tex = ImageTexture.CreateFromImage(img);
        return _texCache[key] = tex;
    }

    public StyleBox NineSlice(string key, float m, float padX, float padY, float yShift = 0f) => Tex(key) is { } tex
        ? new StyleBoxTexture
        {
            Texture = tex, TextureMarginLeft = m, TextureMarginTop = m, TextureMarginRight = m, TextureMarginBottom = m,
            ContentMarginLeft = padX, ContentMarginRight = padX, ContentMarginTop = padY + yShift, ContentMarginBottom = Mathf.Max(2f, padY - yShift)
        }
        : FlatBox(ArmorBase, ArmorTrim, 2, padX, padY);

    public static StyleBoxFlat FlatBox(Color bg, Color border, int bw = 2, float padX = 6f, float padY = 4f) => new()
    {
        BgColor = bg, BorderColor = border, BorderWidthLeft = bw, BorderWidthTop = bw, BorderWidthRight = bw, BorderWidthBottom = bw,
        ContentMarginLeft = padX, ContentMarginRight = padX, ContentMarginTop = padY, ContentMarginBottom = padY
    };

    public static HBoxContainer HBox(int sep = 6, BoxContainer.AlignmentMode align = BoxContainer.AlignmentMode.Begin, bool passInput = false)
    {
        var b = new HBoxContainer { Alignment = align, MouseFilter = passInput ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Pass };
        b.AddThemeConstantOverride("separation", sep); return b;
    }

    public static VBoxContainer VBox(int sep = 6, bool expandX = false, bool passInput = false)
    {
        var b = new VBoxContainer { MouseFilter = passInput ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Pass };
        if (expandX) b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        b.AddThemeConstantOverride("separation", sep); return b;
    }

    public PanelContainer Panel(string key, float m, float padX, float padY, out VBoxContainer body, int sep = 6, bool passInput = false)
    {
        var p = new PanelContainer { TextureFilter = CanvasItem.TextureFilterEnum.Nearest, MouseFilter = passInput ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop };
        p.AddThemeStyleboxOverride("panel", NineSlice(key, m, padX, padY));
        body = Add(p, VBox(sep, passInput: true));
        return p;
    }

    public Label Lbl(string text, int size, Color col, bool pixel = true, bool numeric = false, HorizontalAlignment align = HorizontalAlignment.Left, bool wrap = false)
    {
        var l = new Label { Text = text, HorizontalAlignment = align, AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off, MouseFilter = Control.MouseFilterEnum.Ignore };
        l.AddThemeFontOverride("font", !pixel ? BodyFont : numeric ? NumericFont : PixelFont);
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", col);
        if (pixel) { l.AddThemeColorOverride("font_shadow_color", new(0.03f, 0.04f, 0.06f, 0.9f)); l.AddThemeConstantOverride("shadow_offset_y", 2); }
        return l;
    }

    public TextureRect Icon(string key, float w, float h = -1f) => new()
    {
        Texture = Tex(key), CustomMinimumSize = new(w, h > 0f ? h : w),
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        TextureFilter = CanvasItem.TextureFilterEnum.Nearest, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore
    };

    public TextureRect Hazard(float height = 8f) => new()
    {
        Texture = Tex("hazard_strip_tile"), CustomMinimumSize = new(0f, height), StretchMode = TextureRect.StretchModeEnum.Tile,
        TextureFilter = CanvasItem.TextureFilterEnum.Nearest, TextureRepeat = CanvasItem.TextureRepeatEnum.Enabled, MouseFilter = Control.MouseFilterEnum.Ignore
    };

    public Button Btn(string text, UiTone tone = UiTone.Neutral, string? iconKey = null, int fontSize = 14, float padX = 12f, float padY = 6f, Action? onClick = null)
    {
        var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None, MouseDefaultCursorShape = Control.CursorShape.PointingHand, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        if (iconKey != null)
        {
            b.Icon = Tex(iconKey); b.IconAlignment = string.IsNullOrEmpty(text) ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            b.AddThemeConstantOverride("icon_max_width", Mathf.Clamp(fontSize + 4, 14, 20)); b.AddThemeConstantOverride("h_separation", 6);
        }
        b.AddThemeFontOverride("font", PixelFont); b.AddThemeFontSizeOverride("font_size", fontSize);
        b.AddThemeColorOverride("font_color", TextPrimary); b.AddThemeColorOverride("font_hover_color", Colors.White);
        b.AddThemeColorOverride("font_pressed_color", TextPrimary); b.AddThemeColorOverride("font_disabled_color", TextMuted);
        ApplyBtnTone(b, tone, padX, padY);
        if (onClick != null) b.Pressed += onClick;
        return b;
    }

    public void ApplyBtnTone(Button b, UiTone tone, float padX = 12f, float padY = 6f)
    {
        string pre = tone switch { UiTone.Ember => "btn_ember", UiTone.Ion => "btn_ion", UiTone.Fusion => "btn_fusion", UiTone.Danger => "btn_danger", _ => "btn_mech" };
        float m = tone == UiTone.Ember ? 20f : 16f;
        b.AddThemeStyleboxOverride("normal", NineSlice($"{pre}_normal", m, padX, padY));
        b.AddThemeStyleboxOverride("hover", NineSlice($"{pre}_hover", m, padX, padY));
        b.AddThemeStyleboxOverride("pressed", NineSlice($"{pre}_pressed", m, padX, padY, 2f));
        b.AddThemeStyleboxOverride("disabled", NineSlice("btn_mech_disabled", 16f, padX, padY));
    }

    public ProgressBar Bar(Color fill, float height = 14f)
    {
        var pb = new ProgressBar { ShowPercentage = false, MaxValue = 100, Value = 100, CustomMinimumSize = new(120f, height),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
        pb.AddThemeStyleboxOverride("background", FlatBox(new(0.05f, 0.07f, 0.10f), ArmorOutline, 2, 0f, 0f));
        pb.AddThemeStyleboxOverride("fill", FlatBox(fill, ArmorOutline, 2, 0f, 0f));
        return pb;
    }

    public Control Keycap(string key, string action)
    {
        var row = HBox(5, passInput: true);
        var cap = Add(row, new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore });
        cap.AddThemeStyleboxOverride("panel", FlatBox(ArmorPlate, ArmorTrim, 2, 6f, 2f));
        cap.AddChild(Lbl(key, 11, EmberBright, numeric: true, align: HorizontalAlignment.Center));
        row.AddChild(Lbl(action, 12, TextSecondary, pixel: false));
        return row;
    }

    public static void ClearChildren(Node parent)
    {
        for (int i = parent.GetChildCount() - 1; i >= 0; i--) { var c = parent.GetChild(i); parent.RemoveChild(c); c.QueueFree(); }
    }

    private static Font LoadPixelFont(string resPath, Font fallback)
    {
        FontFile? ff = ResourceLoader.Exists(resPath) ? ResourceLoader.Load<FontFile>(resPath) : null;
        if (ff == null && ProjectSettings.GlobalizePath(resPath) is var abs && File.Exists(abs))
        {
            var loaded = new FontFile();
            if (loaded.LoadDynamicFont(abs) == Error.Ok) ff = loaded;
        }
        if (ff == null) return fallback;
        ff.Antialiasing = TextServer.FontAntialiasing.None; ff.Hinting = TextServer.Hinting.None; ff.SubpixelPositioning = TextServer.SubpixelPositioning.Disabled;
        return new FontVariation { BaseFont = ff, Fallbacks = new Godot.Collections.Array<Font> { fallback } };
    }
}
