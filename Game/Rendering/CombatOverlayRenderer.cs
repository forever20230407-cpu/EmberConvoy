using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Combat;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Enemies;

namespace ConvoyArena.Rendering;

public partial class CombatOverlayRenderer : Node2D
{
    private static readonly Vector2[] TextOutline = { new(-24f, 1f), new(-24f, -1f), new(-25f, 0f), new(-23f, 0f) };
    private static readonly Color FrameCol = new(0.035f, 0.043f, 0.055f, 0.92f), CavityCol = new(0.08f, 0.10f, 0.13f, 0.90f), TickCol = new(0.035f, 0.043f, 0.055f, 0.85f);

    private Font _font = null!;
    private IReadOnlyList<ConvoyUnit> _units = Array.Empty<ConvoyUnit>();
    private EnemyEntity[] _enemies = Array.Empty<EnemyEntity>();
    private ProjectileEntity[] _projectiles = Array.Empty<ProjectileEntity>();
    private VisualEffectEntity[] _effects = Array.Empty<VisualEffectEntity>();
    private bool _showOverheadBars = true;

    public void Initialize(Font? font) { _font = font ?? ThemeDB.FallbackFont; ZIndex = 20; }

    public void RenderFrame(IReadOnlyList<ConvoyUnit> units, EnemyEntity[] enemies, ProjectileEntity[] projectiles, VisualEffectEntity[] effects, bool showBars = true)
    {
        _units = units; _enemies = enemies; _projectiles = projectiles; _effects = effects; _showOverheadBars = showBars;
        QueueRedraw();
    }

    public override void _Draw() { DrawProjectiles(); DrawEffects(); if (_showOverheadBars) DrawOverheadBars(); }

    private void DrawProjectiles()
    {
        for (int i = 0; i < _projectiles.Length; i++)
        {
            var p = _projectiles[i];
            if (!p.Active) continue;
            Vector2 dir = p.Velocity.LengthSquared() > 1f ? p.Velocity.Normalized() : Vector2.Right;
            float f = Mathf.Clamp(p.Life / Mathf.Max(0.01f, p.MaxLife), 0f, 1f);
            switch (p.Kind)
            {
                case ProjectileKind.AcidGlob:
                    Vector2 ap = p.Position + new Vector2(0f, -Mathf.Sin(f * Mathf.Pi) * 34f);
                    DrawCircle(p.TargetPos, 8f + f * 14f, new(0.50f, 1f, 0.24f, 0.14f + f * 0.20f));
                    DrawCircle(ap, p.Radius + 1.5f, new(0.32f, 0.72f, 0.14f, 0.85f));
                    DrawCircle(ap, p.Radius * 0.65f, p.Color); break;
                case ProjectileKind.MortarShell:
                    Vector2 mp = p.Position + new Vector2(0f, -Mathf.Sin(f * Mathf.Pi) * 46f);
                    DrawArc(p.TargetPos, p.SplashRadius * (0.25f + f * 0.75f), 0f, Mathf.Tau, 24, new(1f, 0.56f, 0.20f, 0.52f), 1.8f);
                    DrawCircle(mp, p.Radius, p.Color); DrawCircle(mp, p.Radius * 0.45f, Colors.White); break;
                case ProjectileKind.Missile:
                    DrawLine(p.Position - dir * 11f, p.Position, new(1f, 0.62f, 0.22f, 0.85f), 3.2f);
                    DrawCircle(p.Position, p.Radius * 0.75f, Colors.White); break;
                default:
                    DrawLine(p.Position - dir * 9f, p.Position, new(p.Color.R, p.Color.G, p.Color.B, 0.48f), p.Radius * 1.4f);
                    DrawLine(p.Position - dir * 4f, p.Position, p.Color, p.Radius * 0.95f);
                    DrawCircle(p.Position, p.Radius * 0.55f, Colors.White); break;
            }
        }
    }

    private void DrawEffects()
    {
        for (int i = 0; i < _effects.Length; i++)
        {
            var fx = _effects[i];
            if (!fx.Active) continue;
            float t = Mathf.Clamp(fx.Age / Mathf.Max(0.01f, fx.Duration), 0f, 1f), alpha = 1f - t;
            Color col = fx.Color;
            switch (fx.Kind)
            {
                case EffectKind.Ring:
                    col.A *= alpha; DrawArc(fx.StartPos, Mathf.Lerp(fx.StartRadius, fx.EndRadius, 1f - alpha * alpha), 0f, Mathf.Tau, 32, col, Mathf.Max(1f, fx.Width * (1f - t * 0.5f))); break;
                case EffectKind.Beam:
                    col.A *= alpha; DrawLine(fx.StartPos, fx.EndPos, col, fx.Width * (1f - t * 0.4f));
                    DrawLine(fx.StartPos, fx.EndPos, new(1f, 1f, 1f, alpha * 0.85f), Mathf.Max(1f, fx.Width * 0.42f)); break;
                case EffectKind.Explosion:
                    float r = Mathf.Lerp(fx.StartRadius, fx.EndRadius, t); col.A *= alpha * 0.55f;
                    DrawCircle(fx.StartPos, r, col); DrawCircle(fx.StartPos, r * 0.52f, new(1f, 0.96f, 0.78f, alpha * 0.72f)); break;
                case EffectKind.MuzzleFlash:
                    DrawCircle(fx.StartPos, fx.StartRadius * (1f - t * 0.5f), new(1f, 0.95f, 0.75f, alpha)); break;
                case EffectKind.FloatingText:
                    Vector2 pos = fx.StartPos.Lerp(fx.EndPos, t); col.A *= alpha;
                    Color outline = new(0.03f, 0.04f, 0.06f, alpha * 0.92f);
                    for (int k = 0; k < TextOutline.Length; k++) DrawString(_font, pos + TextOutline[k], fx.Text, HorizontalAlignment.Center, 72f, 11, outline);
                    DrawString(_font, pos + new Vector2(-24f, 0f), fx.Text, HorizontalAlignment.Center, 72f, 11, col); break;
            }
        }
    }

    private void DrawOverheadBars()
    {
        for (int i = 0; i < _units.Count; i++)
        {
            var u = _units[i];
            if (!u.IsAlive) continue;
            float w = u.IsMainTractor ? 36f : 26f + (u.Tier - 1) * 4f, hpR = Mathf.Clamp(u.Hp / Mathf.Max(1f, u.MaxHp), 0f, 1f);
            float shR = u.MaxShield > 0f ? Mathf.Clamp(u.Shield / u.MaxShield, 0f, 1f) : 0f;
            Vector2 o = u.Position + new Vector2(-w * 0.5f, -u.Spec.CollisionRadius - 15f - u.BounceZ);

            DrawBar(o, w, 3.5f, hpR, Color.FromHtml(hpR < 0.32f ? "#FF3E36" : u.IsMainTractor ? "#FF8A2B" : "#74E36B"),
                Color.FromHtml(hpR < 0.32f ? "#FF9A92" : u.IsMainTractor ? "#FFC15E" : "#B8FFAE"));
            int segs = u.IsMainTractor ? 6 : 4;
            for (int s = 1; s < segs; s++) DrawRect(new(o.X + s * (w / segs) - 0.5f, o.Y, 1f, 3.5f), TickCol);
            if (shR > 0.01f)
            {
                DrawRect(new(o + new Vector2(-1f, -3.2f), new(w + 2f, 2.8f)), FrameCol);
                DrawRect(new(o + new Vector2(0f, -2.5f), new(w * shR, 1.8f)), Color.FromHtml("#2EE6FF"));
            }
        }
        for (int i = 0; i < _enemies.Length; i++)
        {
            var e = _enemies[i];
            if (e.Active && e.Kind == EnemyKind.Brute && e.Hp < e.MaxHp * 0.99f)
                DrawBar(e.Position + new Vector2(-13f, -e.Radius - 12f - e.JumpZ), 26f, 2.5f, Mathf.Clamp(e.Hp / Mathf.Max(1f, e.MaxHp), 0f, 1f), Color.FromHtml("#FF3E36"));
        }
    }

    private void DrawBar(Vector2 o, float w, float h, float r, Color fill, Color? hi = null)
    {
        DrawRect(new(o - new Vector2(1.5f, 1.5f), new(w + 3f, h + 3f)), FrameCol);
        DrawRect(new(o, new(w, h)), CavityCol);
        if (w * r > 0.5f) { DrawRect(new(o, new(w * r, h)), fill); if (hi.HasValue) DrawRect(new(o, new(w * r, 1f)), hi.Value); }
    }
}
