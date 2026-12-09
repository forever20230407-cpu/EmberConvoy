using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Combat;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Enemies;

namespace ConvoyArena.Rendering;

/// <summary>
/// 战斗前景叠加层渲染器：绘制飞行弹道、光束/爆炸/飘字特效以及车体与巨尸头顶血条。
/// </summary>
public partial class CombatOverlayRenderer : Node2D
{
    private static readonly Vector2[] TextOutlineOffsets =
    {
        new(-24f, 1f),
        new(-24f, -1f),
        new(-25f, 0f),
        new(-23f, 0f)
    };

    private static readonly Color BarFrameColor = new(0.035f, 0.043f, 0.055f, 0.92f);
    private static readonly Color BarCavityColor = new(0.08f, 0.10f, 0.13f, 0.90f);
    private static readonly Color BarTickColor = new(0.035f, 0.043f, 0.055f, 0.85f);

    private Font _font = null!;
    private IReadOnlyList<ConvoyUnit> _units = Array.Empty<ConvoyUnit>();
    private EnemyEntity[] _enemies = Array.Empty<EnemyEntity>();
    private ProjectileEntity[] _projectiles = Array.Empty<ProjectileEntity>();
    private VisualEffectEntity[] _effects = Array.Empty<VisualEffectEntity>();
    private bool _showOverheadBars = true;

    public void Initialize(Font? font)
    {
        _font = font ?? ThemeDB.FallbackFont;
        ZIndex = 20;
    }

    public void RenderFrame(
        IReadOnlyList<ConvoyUnit> units,
        EnemyEntity[] enemies,
        ProjectileEntity[] projectiles,
        VisualEffectEntity[] effects,
        bool showBars = true)
    {
        _units = units;
        _enemies = enemies;
        _projectiles = projectiles;
        _effects = effects;
        _showOverheadBars = showBars;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawProjectiles();
        DrawEffects();

        if (_showOverheadBars)
        {
            DrawOverheadBars();
        }
    }

    private void DrawProjectiles()
    {
        for (int i = 0; i < _projectiles.Length; i++)
        {
            ProjectileEntity projectile = _projectiles[i];
            if (!projectile.Active)
            {
                continue;
            }

            DrawSingleProjectile(projectile);
        }
    }

    private void DrawSingleProjectile(ProjectileEntity projectile)
    {
        Vector2 direction = projectile.Velocity.LengthSquared() > 1f
            ? projectile.Velocity.Normalized()
            : Vector2.Right;
        float progress = Mathf.Clamp(projectile.Life / Mathf.Max(0.01f, projectile.MaxLife), 0f, 1f);

        switch (projectile.Kind)
        {
            case ProjectileKind.AcidGlob:
            {
                Vector2 arcPos = projectile.Position + new Vector2(0f, -Mathf.Sin(progress * Mathf.Pi) * 34f);
                DrawCircle(projectile.TargetPos, 8f + progress * 14f, new Color(0.50f, 1f, 0.24f, 0.14f + progress * 0.20f));
                DrawCircle(arcPos, projectile.Radius + 1.5f, new Color(0.32f, 0.72f, 0.14f, 0.85f));
                DrawCircle(arcPos, projectile.Radius * 0.65f, projectile.Color);
                break;
            }

            case ProjectileKind.MortarShell:
            {
                Vector2 arcPos = projectile.Position + new Vector2(0f, -Mathf.Sin(progress * Mathf.Pi) * 46f);
                DrawArc(
                    projectile.TargetPos,
                    projectile.SplashRadius * (0.25f + progress * 0.75f),
                    0f,
                    Mathf.Tau,
                    24,
                    new Color(1f, 0.56f, 0.20f, 0.52f),
                    1.8f);
                DrawCircle(arcPos, projectile.Radius, projectile.Color);
                DrawCircle(arcPos, projectile.Radius * 0.45f, Colors.White);
                break;
            }

            case ProjectileKind.Missile:
            {
                DrawLine(projectile.Position - direction * 11f, projectile.Position, new Color(1f, 0.62f, 0.22f, 0.85f), 3.2f);
                DrawCircle(projectile.Position, projectile.Radius * 0.75f, Colors.White);
                break;
            }

            default:
            {
                var trailColor = new Color(projectile.Color.R, projectile.Color.G, projectile.Color.B, 0.48f);
                DrawLine(projectile.Position - direction * 9f, projectile.Position, trailColor, projectile.Radius * 1.4f);
                DrawLine(projectile.Position - direction * 4f, projectile.Position, projectile.Color, projectile.Radius * 0.95f);
                DrawCircle(projectile.Position, projectile.Radius * 0.55f, Colors.White);
                break;
            }
        }
    }

    private void DrawEffects()
    {
        for (int i = 0; i < _effects.Length; i++)
        {
            VisualEffectEntity effect = _effects[i];
            if (!effect.Active)
            {
                continue;
            }

            DrawSingleEffect(effect);
        }
    }

    private void DrawSingleEffect(VisualEffectEntity effect)
    {
        float progress = Mathf.Clamp(effect.Age / Mathf.Max(0.01f, effect.Duration), 0f, 1f);
        float alpha = 1f - progress;
        Color color = effect.Color;

        switch (effect.Kind)
        {
            case EffectKind.Ring:
            {
                color.A *= alpha;
                float radius = Mathf.Lerp(effect.StartRadius, effect.EndRadius, 1f - alpha * alpha);
                float lineWidth = Mathf.Max(1f, effect.Width * (1f - progress * 0.5f));
                DrawArc(effect.StartPos, radius, 0f, Mathf.Tau, 32, color, lineWidth);
                break;
            }

            case EffectKind.Beam:
            {
                color.A *= alpha;
                float outerWidth = effect.Width * (1f - progress * 0.4f);
                float coreWidth = Mathf.Max(1f, effect.Width * 0.42f);
                DrawLine(effect.StartPos, effect.EndPos, color, outerWidth);
                DrawLine(effect.StartPos, effect.EndPos, new Color(1f, 1f, 1f, alpha * 0.85f), coreWidth);
                break;
            }

            case EffectKind.Explosion:
            {
                float radius = Mathf.Lerp(effect.StartRadius, effect.EndRadius, progress);
                color.A *= alpha * 0.55f;
                DrawCircle(effect.StartPos, radius, color);
                DrawCircle(effect.StartPos, radius * 0.52f, new Color(1f, 0.96f, 0.78f, alpha * 0.72f));
                break;
            }

            case EffectKind.MuzzleFlash:
            {
                float radius = effect.StartRadius * (1f - progress * 0.5f);
                DrawCircle(effect.StartPos, radius, new Color(1f, 0.95f, 0.75f, alpha));
                break;
            }

            case EffectKind.FloatingText:
            {
                Vector2 textPos = effect.StartPos.Lerp(effect.EndPos, progress);
                color.A *= alpha;
                var outlineColor = new Color(0.03f, 0.04f, 0.06f, alpha * 0.92f);

                for (int k = 0; k < TextOutlineOffsets.Length; k++)
                {
                    DrawString(_font, textPos + TextOutlineOffsets[k], effect.Text, HorizontalAlignment.Center, 72f, 11, outlineColor);
                }

                DrawString(_font, textPos + new Vector2(-24f, 0f), effect.Text, HorizontalAlignment.Center, 72f, 11, color);
                break;
            }
        }
    }

    private void DrawOverheadBars()
    {
        for (int i = 0; i < _units.Count; i++)
        {
            ConvoyUnit unit = _units[i];
            if (unit.IsAlive)
            {
                DrawUnitOverheadBar(unit);
            }
        }

        for (int i = 0; i < _enemies.Length; i++)
        {
            EnemyEntity enemy = _enemies[i];
            if (enemy.Active && enemy.Kind == EnemyKind.Brute && enemy.Hp < enemy.MaxHp * 0.99f)
            {
                DrawBruteOverheadBar(enemy);
            }
        }
    }

    private void DrawUnitOverheadBar(ConvoyUnit unit)
    {
        float barWidth = unit.IsMainTractor ? 36f : 26f + (unit.Tier - 1) * 4f;
        float hpRatio = Mathf.Clamp(unit.Hp / Mathf.Max(1f, unit.MaxHp), 0f, 1f);
        float shieldRatio = unit.MaxShield > 0f ? Mathf.Clamp(unit.Shield / unit.MaxShield, 0f, 1f) : 0f;

        Vector2 origin = unit.Position + new Vector2(-barWidth * 0.5f, -unit.Spec.CollisionRadius - 15f - unit.BounceZ);

        string fillHex = hpRatio < 0.32f ? "#FF3E36" : unit.IsMainTractor ? "#FF8A2B" : "#74E36B";
        string highlightHex = hpRatio < 0.32f ? "#FF9A92" : unit.IsMainTractor ? "#FFC15E" : "#B8FFAE";
        DrawFramedBar(origin, barWidth, 3.5f, hpRatio, Color.FromHtml(fillHex), Color.FromHtml(highlightHex));

        int segments = unit.IsMainTractor ? 6 : 4;
        for (int seg = 1; seg < segments; seg++)
        {
            float tickX = origin.X + seg * (barWidth / segments) - 0.5f;
            DrawRect(new Rect2(tickX, origin.Y, 1f, 3.5f), BarTickColor);
        }

        if (shieldRatio > 0.01f)
        {
            DrawRect(new Rect2(origin + new Vector2(-1f, -3.2f), new Vector2(barWidth + 2f, 2.8f)), BarFrameColor);
            DrawRect(new Rect2(origin + new Vector2(0f, -2.5f), new Vector2(barWidth * shieldRatio, 1.8f)), Color.FromHtml("#2EE6FF"));
        }
    }

    private void DrawBruteOverheadBar(EnemyEntity brute)
    {
        float hpRatio = Mathf.Clamp(brute.Hp / Mathf.Max(1f, brute.MaxHp), 0f, 1f);
        Vector2 origin = brute.Position + new Vector2(-13f, -brute.Radius - 12f - brute.JumpZ);
        DrawFramedBar(origin, 26f, 2.5f, hpRatio, Color.FromHtml("#FF3E36"));
    }

    private void DrawFramedBar(
        Vector2 origin,
        float width,
        float height,
        float ratio,
        Color fillColor,
        Color? topHighlight = null)
    {
        DrawRect(new Rect2(origin - new Vector2(1.5f, 1.5f), new Vector2(width + 3f, height + 3f)), BarFrameColor);
        DrawRect(new Rect2(origin, new Vector2(width, height)), BarCavityColor);

        float fillWidth = width * ratio;
        if (fillWidth > 0.5f)
        {
            DrawRect(new Rect2(origin, new Vector2(fillWidth, height)), fillColor);
            if (topHighlight.HasValue)
            {
                DrawRect(new Rect2(origin, new Vector2(fillWidth, 1f)), topHighlight.Value);
            }
        }
    }
}
