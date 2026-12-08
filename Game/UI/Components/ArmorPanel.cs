using Godot;

namespace ConvoyArena.UI;

/// <summary>
/// Wasteland Modularism hardware panel:
/// Combines a 9-Slice 45°-chamfered armored chassis, optional mechanical hitch lugs,
/// and an optional machined module header strip with status LED and pixel code tag.
/// </summary>
public partial class ArmorPanel : PanelContainer
{
    public VBoxContainer Body { get; private set; } = null!;
    private TextureRect? _ledRect;
    private Label? _tagLabel;
    private UiAtlas _atlas = null!;
    private bool _drawSideLugs;
    private Color _lugAccent = WastelandTheme.ArmorTrim;

    public static ArmorPanel Create(
        UiAtlas atlas,
        WastelandTheme theme,
        string panelKey = "panel_armor_sub",
        float sliceMargin = 20f,
        float padX = 12f,
        float padY = 10f,
        string? headerTag = null,
        LedState led = LedState.Ion,
        Color? accentColor = null,
        bool drawSideLugs = false)
    {
        var panel = new ArmorPanel
        {
            _atlas = atlas,
            _drawSideLugs = drawSideLugs,
            _lugAccent = accentColor ?? WastelandTheme.ArmorTrim,
            TextureFilter = TextureFilterEnum.Nearest
        };
        panel.AddThemeStyleboxOverride("panel", atlas.MakeNineSlice(panelKey, sliceMargin, padX, padY, padX, padY));

        var outer = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        outer.AddThemeConstantOverride("separation", 6);
        panel.AddChild(outer);

        if (!string.IsNullOrEmpty(headerTag))
        {
            var hdr = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            hdr.AddThemeConstantOverride("separation", 6);
            outer.AddChild(hdr);

            panel._ledRect = new TextureRect
            {
                Texture = atlas.GetLed(led),
                CustomMinimumSize = new Vector2(12f, 12f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                TextureFilter = TextureFilterEnum.Nearest,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Ignore
            };
            hdr.AddChild(panel._ledRect);

            panel._tagLabel = theme.CreatePixelLabel(headerTag, 12, accentColor ?? WastelandTheme.TextSecondary);
            panel._tagLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            hdr.AddChild(panel._tagLabel);

            // Restrained 2px machined energy accent bar on header right
            var strip = new ColorRect
            {
                Color = (accentColor ?? WastelandTheme.IonCore) * new Color(1f, 1f, 1f, 0.72f),
                CustomMinimumSize = new Vector2(28f, 4f),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Ignore
            };
            hdr.AddChild(strip);

            var divider = new ColorRect
            {
                Color = new Color(WastelandTheme.ArmorTrim.R, WastelandTheme.ArmorTrim.G, WastelandTheme.ArmorTrim.B, 0.65f),
                CustomMinimumSize = new Vector2(0f, 2f),
                MouseFilter = MouseFilterEnum.Ignore
            };
            outer.AddChild(divider);
        }

        panel.Body = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        panel.Body.AddThemeConstantOverride("separation", 6);
        outer.AddChild(panel.Body);

        return panel;
    }

    public void SetLed(LedState state)
    {
        if (_ledRect != null && _atlas != null)
        {
            _ledRect.Texture = _atlas.GetLed(state);
        }
    }

    public void SetHeaderTag(string text, Color? color = null)
    {
        if (_tagLabel == null) return;
        _tagLabel.Text = text;
        if (color.HasValue)
        {
            _tagLabel.AddThemeColorOverride("font_color", color.Value);
        }
    }

    public override void _Draw()
    {
        base._Draw();
        if (!_drawSideLugs) return;

        // Draw crisp 2px pixel-aligned mechanical mounting brackets flush on left and right edges
        float midY = Mathf.Round(Size.Y * 0.25f) * 2f;
        DrawLug(new Vector2(-6f, midY - 10f));
        DrawLug(new Vector2(Size.X - 2f, midY - 10f));
    }

    private void DrawLug(Vector2 pos)
    {
        DrawRect(new Rect2(pos, new Vector2(8f, 20f)), WastelandTheme.ArmorOutline);
        DrawRect(new Rect2(pos + new Vector2(2f, 2f), new Vector2(4f, 16f)), WastelandTheme.ArmorTrim);
        DrawRect(new Rect2(pos + new Vector2(2f, 2f), new Vector2(4f, 2f)), WastelandTheme.ArmorSpecular);
        DrawRect(new Rect2(pos + new Vector2(2f, 8f), new Vector2(4f, 4f)), _lugAccent);
    }
}
