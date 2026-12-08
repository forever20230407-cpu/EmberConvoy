using Godot;

namespace ConvoyArena.UI;

/// <summary>
/// Shared UI facade bundling WastelandTheme, UiAtlas, and UiFxOverlay references
/// so all overlays share one cohesive Wasteland Modularism design system.
/// </summary>
public sealed class UiSystemContext
{
    public WastelandTheme Theme { get; }
    public UiAtlas Atlas { get; }
    public UiFxOverlay Fx { get; }

    public UiSystemContext(WastelandTheme theme, UiAtlas atlas, UiFxOverlay fx)
    {
        Theme = theme;
        Atlas = atlas;
        Fx = fx;
    }
}

/// <summary>
/// Legacy-compatible helper utilities for creating hardware badges, keycaps, and pixel separators.
/// </summary>
public static class UiFactory
{
    public static Control CreateKeycapHint(WastelandTheme theme, string keyText, string actionText)
    {
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 5);

        var cap = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        cap.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = WastelandTheme.ArmorPlate,
            BorderColor = WastelandTheme.ArmorSpecular,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 3,
            ContentMarginLeft = 6,
            ContentMarginRight = 6,
            ContentMarginTop = 2,
            ContentMarginBottom = 2
        });
        cap.AddChild(theme.CreatePixelLabel(keyText, 11, WastelandTheme.EmberBright, HorizontalAlignment.Center, useNumeric: true));
        row.AddChild(cap);

        var lbl = theme.CreateBodyLabel(actionText, 12, WastelandTheme.TextSecondary);
        lbl.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(lbl);

        return row;
    }

    public static ColorRect CreatePixelDivider(Color? color = null, float height = 2f)
    {
        return new ColorRect
        {
            Color = color ?? new Color(WastelandTheme.ArmorTrim.R, WastelandTheme.ArmorTrim.G, WastelandTheme.ArmorTrim.B, 0.72f),
            CustomMinimumSize = new Vector2(0f, height),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
    }

    public static TextureRect CreateHazardStrip(UiAtlas atlas, float height = 10f)
    {
        return new TextureRect
        {
            Texture = atlas.Get("hazard_strip_tile"),
            CustomMinimumSize = new Vector2(0f, height),
            StretchMode = TextureRect.StretchModeEnum.Tile,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            TextureRepeat = CanvasItem.TextureRepeatEnum.Enabled,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
    }
}
