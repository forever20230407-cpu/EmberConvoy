using System.Collections.Generic;
using Godot;

namespace ConvoyArena.UI;

/// <summary>
/// Non-blocking High-bit Pixel Art UI VFX overlay (Layer 45):
/// Renders crisp 2px-grid-snapped metallic welding sparks, lock-bracket flashes,
/// and 550ms 3-in-1 fusion conduit arcs without ever stalling player input.
/// </summary>
public partial class UiFxOverlay : CanvasLayer
{
    private struct Spark
    {
        public Vector2 Pos;
        public Vector2 Vel;
        public Color Color;
        public float Size;
        public float Age;
        public float Life;
        public float Gravity;
    }

    private struct PulseBracket
    {
        public Rect2 Rect;
        public Color Color;
        public float Age;
        public float Duration;
        public float ExpandPx;
    }

    private struct ArcBolt
    {
        public Vector2 From;
        public Vector2 To;
        public Color Color;
        public float Age;
        public float Duration;
        public float Seed;
    }

    private sealed partial class DrawSurface : Control
    {
        public UiFxOverlay OwnerFx = null!;

        public override void _Draw()
        {
            OwnerFx.DrawAll(this);
        }
    }

    private DrawSurface _surface = null!;
    private readonly List<Spark> _sparks = new(160);
    private readonly List<PulseBracket> _brackets = new(16);
    private readonly List<ArcBolt> _arcs = new(16);

    public void Initialize()
    {
        Layer = 45;
        ProcessMode = ProcessModeEnum.Always;

        _surface = new DrawSurface
        {
            Name = "UiFxSurface",
            OwnerFx = this,
            AnchorRight = 1f,
            AnchorBottom = 1f,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest
        };
        AddChild(_surface);
    }

    public override void _Process(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.05f);
        bool dirty = _sparks.Count > 0 || _brackets.Count > 0 || _arcs.Count > 0;
        if (!dirty) return;

        for (int i = _sparks.Count - 1; i >= 0; i--)
        {
            var s = _sparks[i];
            s.Age += dt;
            if (s.Age >= s.Life)
            {
                _sparks.RemoveAt(i);
                continue;
            }
            s.Vel.Y += s.Gravity * dt;
            s.Vel *= Mathf.Exp(-3.4f * dt);
            s.Pos += s.Vel * dt;
            _sparks[i] = s;
        }

        for (int i = _brackets.Count - 1; i >= 0; i--)
        {
            var b = _brackets[i];
            b.Age += dt;
            if (b.Age >= b.Duration)
            {
                _brackets.RemoveAt(i);
                continue;
            }
            _brackets[i] = b;
        }

        for (int i = _arcs.Count - 1; i >= 0; i--)
        {
            var a = _arcs[i];
            a.Age += dt;
            if (a.Age >= a.Duration)
            {
                _arcs.RemoveAt(i);
                continue;
            }
            _arcs[i] = a;
        }

        _surface.QueueRedraw();
    }

    public void EmitSparks(Vector2 screenPos, Color primary, int count = 10, float speed = 170f, float life = 0.28f)
    {
        for (int i = 0; i < count; i++)
        {
            float ang = (float)GD.RandRange(0.0, Mathf.Tau);
            float spd = speed * (float)GD.RandRange(0.35, 1.15);
            Color col = (i % 3 == 0) ? WastelandTheme.FusionBright : primary;
            _sparks.Add(new Spark
            {
                Pos = screenPos + new Vector2((float)GD.RandRange(-6.0, 6.0), (float)GD.RandRange(-4.0, 4.0)),
                Vel = Vector2.FromAngle(ang) * spd + new Vector2(0f, -45f),
                Color = col,
                Size = (i % 4 == 0) ? 4f : 2f,
                Age = 0f,
                Life = life * (float)GD.RandRange(0.65, 1.25),
                Gravity = 460f
            });
        }
        _surface.QueueRedraw();
    }

    public void EmitDockLatch(Rect2 targetRect, Color accent)
    {
        _brackets.Add(new PulseBracket
        {
            Rect = targetRect,
            Color = accent,
            Age = 0f,
            Duration = UiAnim.LatchDuration,
            ExpandPx = 8f
        });
        // Emit crisp metallic sparks at left and right hitch coupler points
        Vector2 leftPin = new(targetRect.Position.X + 4f, targetRect.GetCenter().Y);
        Vector2 rightPin = new(targetRect.End.X - 4f, targetRect.GetCenter().Y);
        EmitSparks(leftPin, accent, 6, 150f, 0.24f);
        EmitSparks(rightPin, accent, 6, 150f, 0.24f);
    }

    public void EmitFusionWeld(IReadOnlyList<Vector2> sourceCenters, Rect2 upgradedTargetRect)
    {
        Vector2 targetCenter = upgradedTargetRect.GetCenter();
        for (int i = 0; i < sourceCenters.Count; i++)
        {
            _arcs.Add(new ArcBolt
            {
                From = sourceCenters[i],
                To = targetCenter,
                Color = WastelandTheme.FusionGold,
                Age = 0f,
                Duration = UiAnim.FusionDuration * 0.72f,
                Seed = i * 3.17f + (float)GD.RandRange(0.0, 10.0)
            });
            EmitSparks(sourceCenters[i], WastelandTheme.FusionGold, 8, 180f, 0.36f);
        }

        _brackets.Add(new PulseBracket
        {
            Rect = upgradedTargetRect,
            Color = WastelandTheme.FusionGold,
            Age = 0f,
            Duration = UiAnim.FusionDuration,
            ExpandPx = 14f
        });
        EmitSparks(targetCenter, WastelandTheme.EmberBright, 26, 280f, 0.48f);
    }

    public void EmitDismantleBurst(Vector2 center)
    {
        EmitSparks(center, WastelandTheme.AlertCrimson, 12, 165f, 0.26f);
        EmitSparks(center, WastelandTheme.EmberBright, 6, 120f, 0.30f);
    }

    public void Clear()
    {
        _sparks.Clear();
        _brackets.Clear();
        _arcs.Clear();
        _surface?.QueueRedraw();
    }

    private void DrawAll(CanvasItem canvas)
    {
        // 1. Converging fusion energy arcs
        for (int i = 0; i < _arcs.Count; i++)
        {
            var a = _arcs[i];
            float t = Mathf.Clamp(a.Age / Mathf.Max(0.01f, a.Duration), 0f, 1f);
            float alpha = 1f - t * t;
            Color outer = new(a.Color.R, a.Color.G, a.Color.B, alpha * 0.85f);
            Color core = new(1f, 0.98f, 0.84f, alpha);

            const int segs = 7;
            Vector2 prev = Snap2(a.From);
            Vector2 perp = (a.To - a.From).Normalized().Orthogonal();
            for (int s = 1; s <= segs; s++)
            {
                float f = (float)s / segs;
                Vector2 pt = a.From.Lerp(a.To, f);
                if (s < segs)
                {
                    float jitter = Mathf.Sin(a.Seed + f * 17f + a.Age * 48f) * (12f * (1f - t));
                    pt += perp * jitter;
                }
                pt = Snap2(pt);
                canvas.DrawLine(prev, pt, outer, 4f);
                canvas.DrawLine(prev, pt, core, 2f);
                prev = pt;
            }
        }

        // 2. Crisp corner lock brackets (2px pixel-snapped)
        for (int i = 0; i < _brackets.Count; i++)
        {
            var b = _brackets[i];
            float t = Mathf.Clamp(b.Age / Mathf.Max(0.01f, b.Duration), 0f, 1f);
            float ease = 1f - (1f - t) * (1f - t);
            float pad = Mathf.Lerp(b.ExpandPx, 0f, ease);
            float alpha = 1f - t;

            Rect2 r = new(
                Snap2(b.Rect.Position - new Vector2(pad, pad)),
                Snap2(b.Rect.Size + new Vector2(pad * 2f, pad * 2f)));
            Color col = new(b.Color.R, b.Color.G, b.Color.B, alpha * 0.95f);

            float arm = 12f;
            // TL
            canvas.DrawRect(new Rect2(r.Position, new Vector2(arm, 2f)), col);
            canvas.DrawRect(new Rect2(r.Position, new Vector2(2f, arm)), col);
            // TR
            canvas.DrawRect(new Rect2(new Vector2(r.End.X - arm, r.Position.Y), new Vector2(arm, 2f)), col);
            canvas.DrawRect(new Rect2(new Vector2(r.End.X - 2f, r.Position.Y), new Vector2(2f, arm)), col);
            // BL
            canvas.DrawRect(new Rect2(new Vector2(r.Position.X, r.End.Y - 2f), new Vector2(arm, 2f)), col);
            canvas.DrawRect(new Rect2(new Vector2(r.Position.X, r.End.Y - arm), new Vector2(2f, arm)), col);
            // BR
            canvas.DrawRect(new Rect2(new Vector2(r.End.X - arm, r.End.Y - 2f), new Vector2(arm, 2f)), col);
            canvas.DrawRect(new Rect2(new Vector2(r.End.X - 2f, r.End.Y - arm), new Vector2(2f, arm)), col);
        }

        // 3. Pixel-snapped sparks with short directional streak
        for (int i = 0; i < _sparks.Count; i++)
        {
            var s = _sparks[i];
            float t = Mathf.Clamp(s.Age / Mathf.Max(0.01f, s.Life), 0f, 1f);
            float alpha = 1f - t * t;
            Color col = new(s.Color.R, s.Color.G, s.Color.B, alpha);
            Vector2 p = Snap2(s.Pos);
            canvas.DrawRect(new Rect2(p, new Vector2(s.Size, s.Size)), col);
            if (s.Vel.LengthSquared() > 2500f)
            {
                Vector2 tail = Snap2(s.Pos - s.Vel.Normalized() * 4f);
                canvas.DrawRect(new Rect2(tail, new Vector2(2f, 2f)), new Color(col.R, col.G, col.B, alpha * 0.55f));
            }
        }
    }

    private static Vector2 Snap2(Vector2 v) => new(Mathf.Round(v.X * 0.5f) * 2f, Mathf.Round(v.Y * 0.5f) * 2f);
}
