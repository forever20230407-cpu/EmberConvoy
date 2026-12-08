using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Convoy;
using ConvoyArena.Data;

namespace ConvoyArena.UI;

/// <summary>
/// Live Bottom-Left Combat HUD Signature Component ("连续模块链"):
/// Displays Main Tractor (#1) + all attached trailer carriages linked by steel hitch couplers,
/// showing real-time HP/Shield slivers, Tier diamond pips, Support neighbor mint energy conduits,
/// and pulsing crimson fault LEDs when a carriage is temporarily disabled.
/// </summary>
public partial class ConvoyChainHudStrip : Control
{
    private UiAtlas _atlas = null!;
    private WastelandTheme _theme = null!;
    private IReadOnlyList<ConvoyUnit> _units = Array.Empty<ConvoyUnit>();
    private float _time;

    private const float NodeW = 46f;
    private const float NodeH = 44f;
    private const float CouplerW = 14f;
    private const float PadX = 8f;
    private const float PadY = 8f;

    public void Initialize(UiAtlas atlas, WastelandTheme theme)
    {
        _atlas = atlas;
        _theme = theme;
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;
        CustomMinimumSize = new Vector2(PadX * 2f + NodeW * 7f + CouplerW * 6f, NodeH + PadY * 2f + 16f);
    }

    public void UpdateChain(ConvoyController convoy, float dt)
    {
        _units = convoy.Units;
        _time += dt;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_atlas == null || _theme == null) return;

        int totalSlots = 1 + GameConfig.MaxCarriages; // 1 Tractor + 6 Carriages
        int count = Mathf.Clamp(_units.Count, 1, totalSlots);

        // Compute compact hull width wrapping active convoy + up to 1 ghost open coupler hint
        int displaySlots = Mathf.Min(totalSlots, Mathf.Max(count, 2));
        float contentW = displaySlots * NodeW + (displaySlots - 1) * CouplerW;
        float bgW = contentW + PadX * 2f;
        float bgH = NodeH + PadY * 2f + 16f;

        // 1. Armored module backing strip (45° top-right chamfered dark steel)
        DrawRect(new Rect2(0f, 0f, bgW, bgH), new Color(WastelandTheme.ArmorOutline.R, WastelandTheme.ArmorOutline.G, WastelandTheme.ArmorOutline.B, 0.92f));
        DrawRect(new Rect2(2f, 2f, bgW - 4f, bgH - 4f), new Color(WastelandTheme.ArmorDeep.R, WastelandTheme.ArmorDeep.G, WastelandTheme.ArmorDeep.B, 0.90f));
        DrawRect(new Rect2(2f, 2f, bgW - 4f, 2f), WastelandTheme.ArmorSpecular * new Color(1f, 1f, 1f, 0.7f));
        DrawRect(new Rect2(2f, bgH - 4f, bgW - 4f, 2f), WastelandTheme.ArmorOutline);

        // Header telemetry line
        var ledTex = _atlas.GetLed(LedState.Ion);
        if (ledTex != null)
        {
            DrawTextureRect(ledTex, new Rect2(PadX, 5f, 10f, 10f), false);
        }
        DrawString(
            _theme.PixelFont,
            new Vector2(PadX + 14f, 14f),
            $"车队链路  1+{Mathf.Max(0, _units.Count - 1)}/{GameConfig.MaxCarriages}",
            HorizontalAlignment.Left,
            bgW - 20f,
            11,
            WastelandTheme.TextSecondary);

        float rowY = 18f + 4f;

        // 2. Draw couplers first between adjacent nodes
        for (int i = 0; i < displaySlots - 1; i++)
        {
            float cx = PadX + (i + 1) * NodeW + i * CouplerW;
            float cy = rowY + (NodeH - 16f) * 0.5f;

            bool bothPresent = (i + 1) < _units.Count;
            bool auraLink = false;
            if (bothPresent)
            {
                var leftU = _units[i];
                var rightU = _units[i + 1];
                auraLink = leftU.IsAlive && rightU.IsAlive &&
                           (leftU.Spec.AuraFireRateBonus > 0f || rightU.Spec.AuraFireRateBonus > 0f);
            }

            string couplerKey = !bothPresent
                ? "coupler_hitch_empty"
                : auraLink ? "coupler_hitch_aura" : "coupler_hitch_active";
            var cTex = _atlas.Get(couplerKey);
            if (cTex != null)
            {
                DrawTextureRect(cTex, new Rect2(cx - 2f, cy, CouplerW + 4f, 16f), false);
            }

            // Flowing mint pulse dot across aura-linked mechanical coupler
            if (auraLink)
            {
                float t = (_time * 2.2f + i * 0.35f) % 1f;
                float px = Mathf.Round((cx + t * CouplerW) * 0.5f) * 2f;
                DrawRect(new Rect2(px, cy + 6f, 4f, 4f), WastelandTheme.AuraMint);
            }
        }

        // 3. Draw each armored convoy node
        for (int i = 0; i < displaySlots; i++)
        {
            float nx = PadX + i * (NodeW + CouplerW);
            Rect2 box = new(nx, rowY, NodeW, NodeH);

            if (i >= _units.Count)
            {
                // Open uncoupled socket silhouette
                DrawRect(box, WastelandTheme.ArmorOutline);
                DrawRect(new Rect2(nx + 2f, rowY + 2f, NodeW - 4f, NodeH - 4f), new Color(0.06f, 0.08f, 0.11f, 0.85f));
                DrawRect(new Rect2(nx + 4f, rowY + 4f, 6f, 2f), WastelandTheme.ArmorTrim);
                DrawRect(new Rect2(nx + NodeW - 10f, rowY + 4f, 6f, 2f), WastelandTheme.ArmorTrim);
                DrawRect(new Rect2(nx + 4f, rowY + NodeH - 6f, 6f, 2f), WastelandTheme.ArmorTrim);
                DrawRect(new Rect2(nx + NodeW - 10f, rowY + NodeH - 6f, 6f, 2f), WastelandTheme.ArmorTrim);
                DrawString(_theme.NumericFont, new Vector2(nx, rowY + 26f), $"#{i + 1}", HorizontalAlignment.Center, NodeW, 10, WastelandTheme.TextMuted);
                continue;
            }

            var u = _units[i];
            Color roleCol = WastelandTheme.GetRoleColor(u.CarriageType, u.IsMainTractor);
            float hpRatio = u.IsAlive ? Mathf.Clamp(u.Hp / Mathf.Max(1f, u.MaxHp), 0f, 1f) : 0f;
            float shRatio = (u.IsAlive && u.MaxShield > 0f) ? Mathf.Clamp(u.Shield / u.MaxShield, 0f, 1f) : 0f;
            bool lowHp = u.IsAlive && hpRatio <= 0.32f;

            // Node armor chassis
            DrawRect(box, WastelandTheme.ArmorOutline);
            Color fill = !u.IsAlive
                ? new Color(0.12f, 0.08f, 0.09f, 0.92f)
                : u.IsMainTractor
                    ? new Color(0.16f, 0.13f, 0.11f, 0.96f)
                    : new Color(0.11f, 0.14f, 0.19f, 0.96f);
            DrawRect(new Rect2(nx + 2f, rowY + 2f, NodeW - 4f, NodeH - 4f), fill);

            // Top energy accent strip (Role color or blinking Crimson if disabled/critical)
            Color topRim = !u.IsAlive
                ? (Mathf.Sin(_time * 10f) > 0f ? WastelandTheme.AlertCrimson : WastelandTheme.ArmorTrim)
                : lowHp && Mathf.Sin(_time * 14f) > 0f
                    ? WastelandTheme.AlertCrimson
                    : roleCol;
            DrawRect(new Rect2(nx + 2f, rowY + 2f, NodeW - 4f, 2f), topRim);

            // Role Pixel Icon centered
            var icon = _atlas.GetRoleIcon(u.CarriageType, u.IsMainTractor);
            if (icon != null)
            {
                Color iconTint = u.IsAlive ? Colors.White : new Color(0.45f, 0.35f, 0.35f, 0.65f);
                DrawTextureRect(icon, new Rect2(nx + (NodeW - 18f) * 0.5f, rowY + 6f, 18f, 18f), false, iconTint);
            }

            // Tier energy pips (1..3) for trailer carriages, or Lock pip for Main Tractor
            if (u.IsMainTractor)
            {
                var lockTex = _atlas.Get("icon_lock");
                if (lockTex != null)
                {
                    DrawTextureRect(lockTex, new Rect2(nx + NodeW - 13f, rowY + 5f, 10f, 10f), false);
                }
            }
            else
            {
                float pipSpan = u.Tier * 6f;
                float px0 = nx + (NodeW - pipSpan) * 0.5f;
                Color pipCol = WastelandTheme.GetTierEnergyColor(u.Tier);
                for (int p = 0; p < u.Tier; p++)
                {
                    DrawRect(new Rect2(px0 + p * 6f, rowY + 26f, 4f, 4f), u.IsAlive ? pipCol : WastelandTheme.ArmorTrim);
                }
            }

            // Bottom mini Shield + HP energy bar inside node
            float barX = nx + 4f;
            float barW = NodeW - 8f;
            DrawRect(new Rect2(barX, rowY + NodeH - 10f, barW, 6f), WastelandTheme.ArmorVoid);
            if (hpRatio > 0f)
            {
                Color hpCol = lowHp ? WastelandTheme.AlertCrimson : (u.IsMainTractor ? WastelandTheme.EmberCore : WastelandTheme.GunLime);
                float fw = Mathf.Max(2f, Mathf.Round(barW * hpRatio * 0.5f) * 2f);
                DrawRect(new Rect2(barX, rowY + NodeH - 8f, fw, 4f), hpCol);
            }
            if (shRatio > 0.01f)
            {
                float sw = Mathf.Max(2f, Mathf.Round(barW * shRatio * 0.5f) * 2f);
                DrawRect(new Rect2(barX, rowY + NodeH - 10f, sw, 2f), WastelandTheme.IonCore);
            }

            // Support-buffed subtle mint corner LED dot
            if (u.IsAlive && u.BuffFireRateMul > 1.01f)
            {
                DrawRect(new Rect2(nx + 4f, rowY + 6f, 4f, 4f), WastelandTheme.AuraMint);
            }
        }
    }
}
