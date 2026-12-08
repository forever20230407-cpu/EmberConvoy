using Godot;

namespace ConvoyArena.UI;

/// <summary>
/// Shared UI styling and Chinese-ready SystemFont factory.
/// </summary>
public static class UiFactory
{
    public static Font CreateChineseFont()
    {
        return new SystemFont
        {
            FontNames = new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Segoe UI" },
            Antialiasing = TextServer.FontAntialiasing.Gray,
            SubpixelPositioning = TextServer.SubpixelPositioning.Auto
        };
    }

    public static Theme CreateTheme(Font font, int defaultSize = 14)
    {
        return new Theme
        {
            DefaultFont = font,
            DefaultFontSize = defaultSize
        };
    }

    public static StyleBoxFlat MakeBox(
        Color bg,
        Color border,
        int radius = 6,
        int borderWidth = 1,
        int padX = 10,
        int padY = 8)
    {
        return new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = borderWidth,
            BorderWidthRight = borderWidth,
            BorderWidthTop = borderWidth,
            BorderWidthBottom = borderWidth,
            CornerRadiusTopLeft = radius,
            CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius,
            CornerRadiusBottomRight = radius,
            ContentMarginLeft = padX,
            ContentMarginRight = padX,
            ContentMarginTop = padY,
            ContentMarginBottom = padY
        };
    }

    public static PanelContainer CreatePanel(
        Color bg,
        Color border,
        int radius = 6,
        int borderWidth = 1,
        int padX = 10,
        int padY = 8)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", MakeBox(bg, border, radius, borderWidth, padX, padY));
        return panel;
    }

    public static Button CreateStyledButton(
        string text,
        Color bg,
        Color border,
        Color textColor,
        int fontSize = 13,
        int padX = 10,
        int padY = 6)
    {
        var btn = new Button
        {
            Text = text,
            FocusMode = Control.FocusModeEnum.None
        };
        btn.AddThemeFontSizeOverride("font_size", fontSize);
        btn.AddThemeColorOverride("font_color", textColor);
        btn.AddThemeColorOverride("font_hover_color", Colors.White);
        btn.AddThemeColorOverride("font_pressed_color", textColor);
        btn.AddThemeColorOverride("font_disabled_color", new Color(0.45f, 0.46f, 0.48f, 0.85f));

        btn.AddThemeStyleboxOverride("normal", MakeBox(bg, border, 5, 1, padX, padY));
        btn.AddThemeStyleboxOverride("hover", MakeBox(bg.Lightened(0.14f), border.Lightened(0.18f), 5, 1, padX, padY));
        btn.AddThemeStyleboxOverride("pressed", MakeBox(bg.Darkened(0.14f), border, 5, 1, padX, padY));
        btn.AddThemeStyleboxOverride("disabled", MakeBox(new Color(0.13f, 0.13f, 0.14f, 0.72f), new Color(0.28f, 0.28f, 0.30f, 0.55f), 5, 1, padX, padY));
        return btn;
    }
}
