using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Combat;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Enemies;

namespace ConvoyArena.Rendering;

/// <summary>
/// Top-layer world renderer for projectiles, lasers, shockwaves, explosions,
/// floating combat text, and vehicle/brute overhead HP & Shield bars.
/// </summary>
public partial class CombatOverlayRenderer : Node2D
{
    private Font _font = null!;
    private IReadOnlyList<ConvoyUnit> _units = Array.Empty<ConvoyUnit>();
    private EnemyEntity[] _enemies = Array.Empty<EnemyEntity>();
    private ProjectileEntity[] _projectiles = Array.Empty<ProjectileEntity>();
    private VisualEffectEntity[] _effects = Array.Empty<VisualEffectEntity>();

    public void Initialize(Font? font)
    {
        _font = font ?? ThemeDB.FallbackFont;
        ZIndex = 20;
    }

    public void RenderFrame(
        IReadOnlyList<ConvoyUnit> units,
        EnemyEntity[] enemies,
        ProjectileEntity[] projectiles,
        VisualEffectEntity[] effects)
    {
        _units = units;
        _enemies = enemies;
        _projectiles = projectiles;
        _effects = effects;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawProjectiles();
        DrawEffects();
        DrawOverheadBars();
    }

    private void DrawProjectiles()
    {
        for (int i = 0; i < _projectiles.Length; i++)
        {
            var p = _projectiles[i];
            if (!p.Active) continue;

            Vector2 velDir = p.Velocity.LengthSquared() > 1f ? p.Velocity.Normalized() : Vector2.Right;

            switch (p.Kind)
            {
                case ProjectileKind.AcidGlob:
                {
                    float frac = Mathf.Clamp(p.Life / Mathf.Max(0.01f, p.MaxLife), 0f, 1f);
                    float arcLift = Mathf.Sin(frac * Mathf.Pi) * 34f;
                    Vector2 drawPos = p.Position + new Vector2(0f, -arcLift);
                    DrawCircle(p.TargetPos, 8f + frac * 14f, new Color(0.50f, 1.0f, 0.24f, 0.14f + frac * 0.20f));
                    DrawCircle(drawPos, p.Radius + 1.5f, new Color(0.32f, 0.72f, 0.14f, 0.85f));
                    DrawCircle(drawPos, p.Radius * 0.65f, p.Color);
                    break;
                }

                case ProjectileKind.MortarShell:
                {
                    float frac = Mathf.Clamp(p.Life / Mathf.Max(0.01f, p.MaxLife), 0f, 1f);
                    float arcLift = Mathf.Sin(frac * Mathf.Pi) * 46f;
                    Vector2 drawPos = p.Position + new Vector2(0f, -arcLift);
                    DrawArc(p.TargetPos, p.SplashRadius * (0.25f + frac * 0.75f), 0f, Mathf.Tau, 24,
                        new Color(1.0f, 0.56f, 0.20f, 0.52f), 1.8f);
                    DrawCircle(drawPos, p.Radius, p.Color);
                    DrawCircle(drawPos, p.Radius * 0.45f, Colors.White);
                    break;
                }

                case ProjectileKind.Missile:
                {
                    Vector2 tail = p.Position - velDir * 11f;
                    DrawLine(tail, p.Position, new Color(1.0f, 0.62f, 0.22f, 0.85f), 3.2f);
                    DrawCircle(p.Position, p.Radius * 0.75f, Colors.White);
                    break;
                }

                default:
                {
                    Vector2 tail = p.Position - velDir * 9f;
                    DrawLine(tail, p.Position, new Color(p.Color.R, p.Color.G, p.Color.B, 0.48f), p.Radius * 1.4f);
                    DrawLine(p.Position - velDir * 4f, p.Position, p.Color, p.Radius * 0.95f);
                    DrawCircle(p.Position, p.Radius * 0.55f, Colors.White);
                    break;
                }
            }
        }
    }

    private void DrawEffects()
    {
        for (int i = 0; i < _effects.Length; i++)
        {
            var fx = _effects[i];
            if (!fx.Active) continue;

            float t = Mathf.Clamp(fx.Age / Mathf.Max(0.01f, fx.Duration), 0f, 1f);
            float alpha = 1f - t;

            switch (fx.Kind)
            {
                case EffectKind.Ring:
                {
                    float r = Mathf.Lerp(fx.StartRadius, fx.EndRadius, 1f - (1f - t) * (1f - t));
                    Color col = fx.Color;
                    col.A *= alpha;
                    DrawArc(fx.StartPos, r, 0f, Mathf.Tau, 32, col, Mathf.Max(1f, fx.Width * (1f - t * 0.5f)));
                    break;
                }

                case EffectKind.Beam:
                {
                    Color outer = fx.Color;
                    outer.A *= alpha;
                    DrawLine(fx.StartPos, fx.EndPos, outer, fx.Width * (1f - t * 0.4f));
                    DrawLine(fx.StartPos, fx.EndPos, new Color(1f, 1f, 1f, alpha * 0.85f), Mathf.Max(1f, fx.Width * 0.42f));
                    break;
                }

                case EffectKind.Explosion:
                {
                    float r = Mathf.Lerp(fx.StartRadius, fx.EndRadius, t);
                    Color outer = fx.Color;
                    outer.A *= alpha * 0.55f;
                    DrawCircle(fx.StartPos, r, outer);
                    DrawCircle(fx.StartPos, r * 0.52f, new Color(1f, 0.96f, 0.78f, alpha * 0.72f));
                    break;
                }

                case EffectKind.MuzzleFlash:
                    DrawCircle(fx.StartPos, fx.StartRadius * (1f - t * 0.5f), new Color(1f, 0.95f, 0.75f, alpha));
                    break;

                case EffectKind.FloatingText:
                {
                    Vector2 pos = fx.StartPos.Lerp(fx.EndPos, t);
                    Color col = fx.Color;
                    col.A *= alpha;
                    DrawString(_font, pos + new Vector2(-18f, 1f), fx.Text, HorizontalAlignment.Center, 60f, 11, new Color(0f, 0f, 0f, alpha * 0.8f));
                    DrawString(_font, pos + new Vector2(-19f, 0f), fx.Text, HorizontalAlignment.Center, 60f, 11, col);
                    break;
                }
            }
        }
    }

    private void DrawOverheadBars()
    {
        // Convoy HP & Shield bars
        for (int i = 0; i < _units.Count; i++)
        {
            var u = _units[i];
            if (!u.IsAlive) continue;

            float barW = u.IsMainTractor ? 34f : 26f + (u.Tier - 1) * 4f;
            float hpRatio = Mathf.Clamp(u.Hp / Mathf.Max(1f, u.MaxHp), 0f, 1f);
            float shRatio = u.MaxShield > 0f ? Mathf.Clamp(u.Shield / u.MaxShield, 0f, 1f) : 0f;

            Vector2 origin = u.Position + new Vector2(-barW * 0.5f, -u.Spec.CollisionRadius - 15f - u.BounceZ);
            DrawRect(new Rect2(origin - new Vector2(1f, 1f), new Vector2(barW + 2f, 5.5f)), new Color(0.05f, 0.05f, 0.06f, 0.82f));

            Color hpCol = u.IsMainTractor
                ? new Color(1.0f, 0.62f, 0.22f)
                : new Color(0.38f, 0.92f, 0.46f);
            if (hpRatio < 0.35f) hpCol = new Color(1.0f, 0.26f, 0.22f);

            DrawRect(new Rect2(origin, new Vector2(barW * hpRatio, 3.5f)), hpCol);

            if (shRatio > 0.01f)
            {
                DrawRect(new Rect2(origin + new Vector2(0f, -2.5f), new Vector2(barW * shRatio, 2.0f)), new Color(0.36f, 0.86f, 1.0f, 0.95f));
            }
        }

        // Brute enemy HP bars
        for (int i = 0; i < _enemies.Length; i++)
        {
            var e = _enemies[i];
            if (!e.Active || e.Kind != EnemyKind.Brute || e.Hp >= e.MaxHp * 0.99f) continue;

            const float w = 24f;
            float ratio = Mathf.Clamp(e.Hp / Mathf.Max(1f, e.MaxHp), 0f, 1f);
            Vector2 pos = e.Position + new Vector2(-w * 0.5f, -e.Radius - 12f - e.JumpZ);
            DrawRect(new Rect2(pos - new Vector2(1f, 1f), new Vector2(w + 2f, 4.5f)), new Color(0.06f, 0.05f, 0.05f, 0.82f));
            DrawRect(new Rect2(pos, new Vector2(w * ratio, 2.5f)), new Color(0.95f, 0.28f, 0.24f));
        }
    }
}
