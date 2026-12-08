using System.IO;
using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.UI;

/// <summary>
/// Central Wasteland Modularism ("废土模块主义") palette tokens and dual-font system:
/// - PixelFont (Fusion Pixel 12px): titles, module tags, telemetry badges, short switch labels
/// - NumericFont (Silkscreen + Fusion Pixel fallback): crisp pixel counters, HP/Scrap/Timer readouts
/// - BodyFont (clean sans-serif): carriage descriptions, rules, diagnostics prose (zero eye strain)
/// </summary>
public sealed class WastelandTheme
{
    // =========================================================================
    // EMBER DUAL-CORE PALETTE ("余烬双核")
    // =========================================================================
    public static readonly Color ArmorOutline  = Color.FromHtml("#090B0E");
    public static readonly Color ArmorVoid     = Color.FromHtml("#0C0F15");
    public static readonly Color ArmorDeep     = Color.FromHtml("#10141B");
    public static readonly Color ArmorBase     = Color.FromHtml("#181E27");
    public static readonly Color ArmorPlate    = Color.FromHtml("#232B37");
    public static readonly Color ArmorTrim     = Color.FromHtml("#354050");
    public static readonly Color ArmorSpecular = Color.FromHtml("#64748B");

    public static readonly Color EmberCore     = Color.FromHtml("#FF8A2B");
    public static readonly Color EmberBright   = Color.FromHtml("#FFC15E");
    public static readonly Color EmberDim      = Color.FromHtml("#6E3210");

    public static readonly Color IonCore       = Color.FromHtml("#2EE6FF");
    public static readonly Color IonBright     = Color.FromHtml("#A6F6FF");
    public static readonly Color IonDim        = Color.FromHtml("#156E85");

    public static readonly Color FusionGold    = Color.FromHtml("#FFD447");
    public static readonly Color FusionBright  = Color.FromHtml("#FFF0A6");
    public static readonly Color AuraMint      = Color.FromHtml("#42F5B8");
    public static readonly Color GunLime       = Color.FromHtml("#74E36B");
    public static readonly Color AlertCrimson  = Color.FromHtml("#FF3E36");
    public static readonly Color AlertSoft     = Color.FromHtml("#FF8A80");

    public static readonly Color TextPrimary   = Color.FromHtml("#EEF3F8");
    public static readonly Color TextSecondary = Color.FromHtml("#A6B4C4");
    public static readonly Color TextMuted     = Color.FromHtml("#627080");

    // =========================================================================
    // DUAL FONT ASSETS
    // =========================================================================
    public Font PixelFont { get; }
    public Font NumericFont { get; }
    public Font BodyFont { get; }
    public Theme BaseTheme { get; }

    public WastelandTheme()
    {
        BodyFont = CreateReadableBodyFont();
        PixelFont = LoadCrispPixelFont(
            "res://Assets/Fonts/fusion-pixel-12px-proportional-zh_hans.ttf",
            fallback: BodyFont);
        NumericFont = LoadCrispPixelFont(
            "res://Assets/Fonts/Silkscreen-Regular.ttf",
            fallback: PixelFont);

        BaseTheme = new Theme
        {
            DefaultFont = BodyFont,
            DefaultFontSize = 13
        };
    }

    public static Color GetRoleColor(CarriageType type, bool isMainTractor = false)
    {
        if (isMainTractor) return EmberCore;
        return type switch
        {
            CarriageType.Gun => GunLime,
            CarriageType.Saw => EmberCore,
            CarriageType.Gen => FusionGold,
            CarriageType.Sup => AuraMint,
            _ => IonCore
        };
    }

    public static Color GetTierEnergyColor(int tier) => Mathf.Clamp(tier, 1, 3) switch
    {
        1 => Color.FromHtml("#B8C8D8"),
        2 => IonCore,
        _ => FusionGold
    };

    public static string GetRoleCode(CarriageType type, bool isMainTractor = false)
    {
        if (isMainTractor) return "CMD-01";
        return type switch
        {
            CarriageType.Gun => "GUN",
            CarriageType.Saw => "SAW",
            CarriageType.Gen => "GEN",
            CarriageType.Sup => "SUP",
            _ => "MOD"
        };
    }

    public Label CreatePixelLabel(
        string text,
        int size,
        Color color,
        HorizontalAlignment align = HorizontalAlignment.Left,
        bool useNumeric = false)
    {
        var lbl = new Label
        {
            Text = text,
            HorizontalAlignment = align,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        lbl.AddThemeFontOverride("font", useNumeric ? NumericFont : PixelFont);
        lbl.AddThemeFontSizeOverride("font_size", size);
        lbl.AddThemeColorOverride("font_color", color);
        lbl.AddThemeColorOverride("font_shadow_color", new Color(0.03f, 0.04f, 0.06f, 0.90f));
        lbl.AddThemeConstantOverride("shadow_offset_x", 0);
        lbl.AddThemeConstantOverride("shadow_offset_y", 2);
        return lbl;
    }

    public Label CreateBodyLabel(
        string text,
        int size,
        Color color,
        HorizontalAlignment align = HorizontalAlignment.Left,
        bool wrap = false)
    {
        var lbl = new Label
        {
            Text = text,
            HorizontalAlignment = align,
            AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        lbl.AddThemeFontOverride("font", BodyFont);
        lbl.AddThemeFontSizeOverride("font_size", size);
        lbl.AddThemeColorOverride("font_color", color);
        return lbl;
    }

    private static Font CreateReadableBodyFont()
    {
        return new SystemFont
        {
            FontNames = new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Segoe UI" },
            Antialiasing = TextServer.FontAntialiasing.Gray,
            SubpixelPositioning = TextServer.SubpixelPositioning.Auto
        };
    }

    private static Font LoadCrispPixelFont(string resPath, Font fallback)
    {
        FontFile? fontFile = null;

        if (ResourceLoader.Exists(resPath))
        {
            var loaded = ResourceLoader.Load<FontFile>(resPath);
            if (loaded != null) fontFile = loaded;
        }

        if (fontFile == null)
        {
            string abs = ProjectSettings.GlobalizePath(resPath);
            if (File.Exists(abs))
            {
                var ff = new FontFile();
                if (ff.LoadDynamicFont(abs) == Error.Ok)
                {
                    fontFile = ff;
                }
            }
        }

        if (fontFile == null)
        {
            GD.PrintErr($"[WastelandTheme] Could not load pixel font: {resPath}, using fallback.");
            return fallback;
        }

        fontFile.Antialiasing = TextServer.FontAntialiasing.None;
        fontFile.Hinting = TextServer.Hinting.None;
        fontFile.SubpixelPositioning = TextServer.SubpixelPositioning.Disabled;
        fontFile.MultichannelSignedDistanceField = false;

        var variation = new FontVariation
        {
            BaseFont = fontFile,
            Fallbacks = new Godot.Collections.Array<Font> { fallback }
        };
        return variation;
    }
}
