using Godot;

namespace ConvoyArena.UI;

/// <summary>
/// Signature Element #2 (Energy Core) + #3 (Continuous Module Chain):
/// Recessed glass-tube armored housing filled with discrete segmented energy cells,
/// smooth damage trail decay, top specular pixel sheen, and low-threshold crimson pulse.
/// </summary>
public partial class SegmentedEnergyBar : Control
{
    public float MaxValue { get; set; } = 100f;
    public float Value { get; set; } = 100f;
    public int SegmentCount { get; set; } = 14;
    public Color FillColor { get; set; } = WastelandTheme.EmberCore;
    public Color BrightColor { get; set; } = WastelandTheme.EmberBright;
    public Color AlertColor { get; set; } = WastelandTheme.AlertCrimson;
    public float AlertThresholdRatio { get; set; } = 0.28f;
    public bool OverdriveGlow { get; set; }
    public bool EnableAlertPulse { get; set; } = true;

    private float _displayTrail = 1f;
    private float _time;

    public SegmentedEnergyBar()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;
        CustomMinimumSize = new Vector2(140f, 16f);
    }

    public void SetValues(float current, float max, bool snapTrail = false)
    {
        MaxValue = Mathf.Max(0.01f, max);
        Value = Mathf.Clamp(current, 0f, MaxValue);
        float ratio = Value / MaxValue;
        if (snapTrail || ratio > _displayTrail)
        {
            _displayTrail = ratio;
        }
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.05f);
        _time += dt;

        float ratio = MaxValue > 0.001f ? Mathf.Clamp(Value / MaxValue, 0f, 1f) : 0f;
        bool needRedraw = false;

        if (_displayTrail > ratio + 0.002f)
        {
            _displayTrail = Mathf.MoveToward(_displayTrail, ratio, dt * 0.55f);
            needRedraw = true;
        }
        else if (_displayTrail < ratio)
        {
            _displayTrail = ratio;
            needRedraw = true;
        }

        if ((EnableAlertPulse && ratio > 0f && ratio <= AlertThresholdRatio) || OverdriveGlow)
        {
            needRedraw = true;
        }

        if (needRedraw) QueueRedraw();
    }

    public override void _Draw()
    {
        float w = Mathf.Round(Size.X * 0.5f) * 2f;
        float h = Mathf.Round(Size.Y * 0.5f) * 2f;
        if (w < 12f || h < 8f) return;

        // 1. Armored recessed tube housing (2px crisp pixel border)
        DrawRect(new Rect2(0f, 0f, w, h), WastelandTheme.ArmorOutline);
        DrawRect(new Rect2(2f, 2f, w - 4f, h - 4f), WastelandTheme.ArmorVoid);
        // Subtle recessed inner bevel: dark top, cool metal bottom lip
        DrawRect(new Rect2(2f, 2f, w - 4f, 2f), new Color(0.03f, 0.04f, 0.06f, 0.95f));
        DrawRect(new Rect2(2f, h - 4f, w - 4f, 2f), new Color(WastelandTheme.ArmorTrim.R, WastelandTheme.ArmorTrim.G, WastelandTheme.ArmorTrim.B, 0.55f));

        // 2. Segmented Energy Cell Chain
        float padX = 4f;
        float padY = 4f;
        float innerW = w - padX * 2f;
        float innerH = Mathf.Max(4f, h - padY * 2f);
        int segs = Mathf.Clamp(SegmentCount, 4, 32);
        float gap = 2f;
        float cellW = Mathf.Floor(((innerW - gap * (segs - 1)) / segs) * 0.5f) * 2f;
        if (cellW < 2f)
        {
            cellW = Mathf.Max(2f, (innerW - gap * (segs - 1)) / segs);
        }
        float totalCellsW = segs * cellW + (segs - 1) * gap;
        float startX = Mathf.Round((w - totalCellsW) * 0.5f * 0.5f) * 2f;

        float ratio = MaxValue > 0.001f ? Mathf.Clamp(Value / MaxValue, 0f, 1f) : 0f;
        bool inAlert = EnableAlertPulse && ratio > 0f && ratio <= AlertThresholdRatio;
        float alertPulse = inAlert ? (0.5f + 0.5f * Mathf.Sin(_time * 14f)) : 0f;
        float overdrivePulse = OverdriveGlow ? (0.5f + 0.5f * Mathf.Sin(_time * 18f)) : 0f;

        Color activeFill = inAlert ? FillColor.Lerp(AlertColor, 0.65f + alertPulse * 0.35f) : FillColor;
        Color activeBright = inAlert ? WastelandTheme.AlertSoft : BrightColor;
        if (OverdriveGlow)
        {
            activeFill = activeFill.Lerp(activeBright, 0.25f + overdrivePulse * 0.35f);
        }

        Color emptyCell = new(0.11f, 0.14f, 0.19f, 0.95f);
        Color trailCol = new(1.0f, 0.94f, 0.78f, 0.85f);

        float filledFloat = ratio * segs;
        float trailFloat = _displayTrail * segs;

        for (int i = 0; i < segs; i++)
        {
            float cx = startX + i * (cellW + gap);
            Rect2 cellRect = new(cx, padY, cellW, innerH);
            DrawRect(cellRect, emptyCell);

            float cellFill = Mathf.Clamp(filledFloat - i, 0f, 1f);
            float cellTrail = Mathf.Clamp(trailFloat - i, 0f, 1f);

            // Damage ghost trail behind live energy level
            if (cellTrail > cellFill + 0.02f)
            {
                float tw = Mathf.Max(2f, cellW * cellTrail);
                DrawRect(new Rect2(cx, padY, tw, innerH), trailCol);
            }

            if (cellFill > 0.02f)
            {
                float fw = cellFill >= 0.96f ? cellW : Mathf.Max(2f, Mathf.Round(cellW * cellFill * 0.5f) * 2f);
                DrawRect(new Rect2(cx, padY, fw, innerH), activeFill);
                // Crisp 2px top glass specular glint inside the cell
                DrawRect(new Rect2(cx, padY, fw, 2f), activeBright);
                // Subtle bottom core shade for volumetric pixel depth
                if (innerH >= 6f)
                {
                    DrawRect(new Rect2(cx, padY + innerH - 2f, fw, 2f), activeFill.Darkened(0.32f));
                }
            }
        }
    }
}
