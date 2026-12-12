using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Combat;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Enemies;
using ConvoyArena.Enemies.Boss;

namespace ConvoyArena.Rendering;

/// <summary>与 Tools/bake_battle_fx.py 的 112 px 图集同步。火焰、浓烟各有三套变体，毒雾有两套。</summary>
internal static class BattleFxAtlas
{
    public const string Path = "res://Assets/Sprites/FX/combustion.png";
    public const int Frames = 12;
    public const int Fire = 0, Smoke = 3, Gas = 6, Blast = 8, Discharge = 9,
        Jet = 10, IonJet = 11, Crater = 12, Ember = 13, Spill = 14, Shield = 15;

    public static Rect2 Region(int row, int frame)
    {
        const int size = 112;
        return new Rect2(frame * size, row * size, size, size);
    }
}

/// <summary>战斗前景叠加层。视觉发射点仅参与绘制，碰撞保持在原地面坐标。</summary>
public partial class CombatOverlayRenderer : Node2D
{
    private static readonly Vector2[] TextOutlineOffsets =
    {
        new(-24f, 1f),
        new(-24f, -1f),
        new(-25f, 0f),
        new(-23f, 0f)
    };

    private static readonly Vector2[] ReticleDirs =
    {
        Vector2.Right,
        Vector2.Left,
        Vector2.Down,
        Vector2.Up
    };

    private static readonly Color BarFrameColor = new(0.035f, 0.043f, 0.055f, 0.92f);
    private static readonly Color BarCavityColor = new(0.08f, 0.10f, 0.13f, 0.90f);
    private static readonly Color BarTickColor = new(0.035f, 0.043f, 0.055f, 0.85f);

    private Texture2D _atlas = null!;
    private Rect2 _view;
    private readonly List<Rect2> _placedBars = new(8);
    private readonly Vector2[] _shortArc = new Vector2[9];
    private readonly Vector2[] _longArc = new Vector2[21];
    private readonly Vector2[] _quadPoints = new Vector2[4];
    private readonly Vector2[] _trianglePoints = new Vector2[3];

    private Font _font = null!;
    private IReadOnlyList<ConvoyUnit> _units = Array.Empty<ConvoyUnit>();
    private EnemyEntity[] _enemies = Array.Empty<EnemyEntity>();
    private ProjectileEntity[] _projectiles = Array.Empty<ProjectileEntity>();
    private VisualEffectEntity[] _effects = Array.Empty<VisualEffectEntity>();
    private bool _showOverheadBars = true;
    private bool _showAimReticle;
    private Vector2 _aimWorldPos;
    private bool _isManualFiring;
    private bool _hasManualEnergy = true;
    private float _manualCooldownRatio;
    private float _manualSplashRadius = GameConfig.ManualAttackSplashRadius;
    private float _elapsedTime;

    public void Initialize(Font? font, SpriteAssetLibrary assets)
    {
        _font = font ?? ThemeDB.FallbackFont;
        _bossAssets = assets;
        _atlas = GD.Load<Texture2D>(BattleFxAtlas.Path);
        TextureFilter = TextureFilterEnum.Nearest;
        ZIndex = 20;
    }

    public void RenderFrame(
        IReadOnlyList<ConvoyUnit> units,
        EnemyEntity[] enemies,
        ProjectileEntity[] projectiles,
        VisualEffectEntity[] effects,
        bool showBars = true,
        bool showAimReticle = false,
        Vector2 aimWorldPos = default,
        bool isManualFiring = false,
        bool hasManualEnergy = true,
        float manualCooldownRatio = 0f,
        float manualSplashRadius = GameConfig.ManualAttackSplashRadius,
        float elapsedTime = 0f,
        BossController? boss = null)
    {
        _units = units;
        _enemies = enemies;
        _projectiles = projectiles;
        _effects = effects;
        _showOverheadBars = showBars;
        _showAimReticle = showAimReticle;
        _aimWorldPos = aimWorldPos;
        _isManualFiring = isManualFiring;
        _hasManualEnergy = hasManualEnergy;
        _manualCooldownRatio = manualCooldownRatio;
        _manualSplashRadius = manualSplashRadius;
        _elapsedTime = elapsedTime;
        _boss = boss;
        QueueRedraw();
    }

    public override void _Draw()
    {
        _view = GetGlobalTransformWithCanvas().AffineInverse() * GetViewportRect();
        DrawShieldImpacts();
        DrawBossDeathOverlay();
        DrawEffects();

        if (_showOverheadBars)
        {
            DrawOverheadBars();
            DrawChargerOverheadIndicators();
        }

        if (_showAimReticle)
        {
            DrawAimReticle();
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

        if (projectile.IsBossRound)
        {
            DrawBossProjectile(projectile, direction, progress);
            return;
        }

        switch (projectile.Kind)
        {
            case ProjectileKind.AcidGlob:
                DrawAcidGlob(projectile, progress);
                return;
            case ProjectileKind.MortarShell:
                DrawMortarShell(projectile, progress);
                return;
        }

        float lift = 1f - Mathf.SmoothStep(0f, 0.10f, projectile.Life);
        Vector2 center = projectile.Position + projectile.LaunchVisualOffset * lift;
        if (!_view.Grow(28f).HasPoint(center)) return;

        Vector2 side = direction.Orthogonal();
        if (projectile.Kind == ProjectileKind.Missile)
        {
            Vector2 tail = center - direction * 4f;
            DrawJet(tail, -direction, 15f, 5f, false, Mathf.PosMod(_elapsedTime * 7f, 0.5f));
            DrawLine(tail, center + direction * 4f, BarFrameColor, 4.6f);
            DrawLine(tail + side, center + direction * 3f + side, new Color(.78f, .72f, .64f), 1.35f);
            DrawLine(center + direction * 2f, center + direction * 4f, new Color(1f, .80f, .49f), 3f);
            return;
        }

        bool pellet = projectile.Kind == ProjectileKind.Pellet;
        float length = pellet ? 6f : 12f;
        float r = projectile.Radius * (pellet ? .62f : .41f);
        _trianglePoints[0] = center - direction * length;
        _trianglePoints[1] = center - side * r;
        _trianglePoints[2] = center + side * r;
        DrawColoredPolygon(_trianglePoints, new Color(.98f, pellet ? .56f : .73f, .26f, .83f));
        DrawLine(center - direction * (length * .36f), center + direction, new Color(1f, .965f, .808f), r * 1.2f);
    }

    private void DrawAcidGlob(ProjectileEntity projectile, float progress)
    {
        const float peakHeight = CombatConfig.Projectile.AcidGlobArcHeight;
        float arcHeight = Mathf.Sin(progress * Mathf.Pi) * peakHeight;
        Vector2 arcPos = projectile.Position + projectile.LaunchVisualOffset * (1f - progress) - Vector2.Down * arcHeight;

        // 1. 跟随抛射体实际地面投影的物理阴影（离地越近越实，提供直观的 2.5D 高度感）
        float groundFactor = 1f - Mathf.Clamp(arcHeight / peakHeight, 0f, 1f);
        DrawCircle(
            projectile.Position,
            Mathf.Lerp(2.6f, 5.2f, groundFactor),
            new Color(0.05f, 0.08f, 0.03f, 0.22f + 0.34f * groundFactor));

        // 2. 沿 2.5D 抛物线切线拉伸的有机毒液弹团（带深色像素描边 + 荧光核心 + 伴飞小液滴）
        float verticalVel = (Mathf.Pi / Mathf.Max(0.05f, projectile.MaxLife)) * Mathf.Cos(progress * Mathf.Pi) * peakHeight;
        Vector2 visualVel = projectile.Velocity - Vector2.Down * verticalVel
            - projectile.LaunchVisualOffset / Mathf.Max(.05f, projectile.MaxLife);
        Vector2 dir = visualVel.LengthSquared() > 1f ? visualVel.Normalized() : Vector2.Right;
        Vector2 side = dir.Orthogonal();

        float r = projectile.Radius;
        float wobble = Mathf.Sin(_elapsedTime * 26f + projectile.StartPos.X * 0.1f) * 0.65f;
        Vector2 tailPos = arcPos - dir * (r * 1.95f) + side * (wobble * 0.5f);
        Vector2 midTailPos = arcPos - dir * (r * 0.95f);

        // 深墨绿像素轮廓底
        Color darkOutline = new(0.05f, 0.13f, 0.03f, 0.94f);
        DrawLine(tailPos, arcPos, darkOutline, r * 1.55f);
        DrawCircle(arcPos, r + 1.4f, darkOutline);
        DrawCircle(tailPos - dir * 1.8f, r * 0.52f + 0.9f, darkOutline);

        // 中层浓稠毒液主体
        Color acidMid = new(0.47f, 0.60f, 0.22f, 0.96f);
        DrawLine(tailPos, arcPos, acidMid, r * 0.95f);
        DrawCircle(arcPos, r + 0.2f, acidMid);
        DrawCircle(midTailPos, r * 0.74f, new Color(0.69f, 0.76f, 0.29f, 0.95f));
        DrawCircle(tailPos - dir * 1.8f, r * 0.48f, new Color(0.77f, 0.84f, 0.36f, 0.92f));

        // 受光高亮核（与菜单的右上方暮光一致）
        DrawCircle(arcPos + new Vector2(r * 0.24f, -r * 0.26f), r * 0.55f, new Color(0.84f, 1.0f, 0.44f, 0.96f));
    }

    private void DrawMortarShell(ProjectileEntity projectile, float progress)
    {
        float peakHeight = projectile.IsManualArtillery
            ? CombatConfig.Projectile.ManualArtilleryArcHeight
            : CombatConfig.Projectile.AutoMortarArcHeight;
        float arcHeight = Mathf.Sin(progress * Mathf.Pi) * peakHeight;
        Vector2 arcPos = projectile.Position + projectile.LaunchVisualOffset * (1f - progress) - Vector2.Down * arcHeight;

        // 炮弹地面投影（离地越近越实、越暗）
        float groundFactor = 1f - Mathf.Clamp(arcHeight / peakHeight, 0f, 1f);
        DrawCircle(
            projectile.Position,
            Mathf.Lerp(3.2f, 6.2f, groundFactor),
            new Color(0.04f, 0.03f, 0.02f, 0.22f + 0.34f * groundFactor));

        // 沿抛物线切线俯仰的高能炮弹弹体与尾焰
        float verticalVel = (Mathf.Pi / Mathf.Max(0.05f, projectile.MaxLife)) * Mathf.Cos(progress * Mathf.Pi) * peakHeight;
        Vector2 visualVel = projectile.Velocity - Vector2.Down * verticalVel
            - projectile.LaunchVisualOffset / Mathf.Max(.05f, projectile.MaxLife);
        Vector2 dir = visualVel.LengthSquared() > 1f ? visualVel.Normalized() : Vector2.Right;
        Vector2 side = dir.Orthogonal();

        DrawJet(arcPos - dir * 2f, -dir, projectile.IsManualArtillery ? 19f : 13f, 4.7f, false,
            Mathf.PosMod(projectile.Life * 8f, 0.45f));

        // 炮弹弹壳（暗铁弹身 + 白热弹头）
        float halfLen = projectile.IsManualArtillery ? 5.2f : 4.2f;
        float halfWid = projectile.IsManualArtillery ? 2.6f : 2.1f;
        _quadPoints[0] = arcPos + dir * halfLen;
        _quadPoints[1] = arcPos - dir * (halfLen * 0.2f) + side * halfWid;
        _quadPoints[2] = arcPos - dir * halfLen;
        _quadPoints[3] = arcPos - dir * (halfLen * 0.2f) - side * halfWid;
        DrawColoredPolygon(_quadPoints, new Color(0.18f, 0.16f, 0.15f, 0.98f));

        DrawLine(arcPos - dir * 1.5f, arcPos + dir * (halfLen * 0.95f), projectile.Color, 2.8f);
        DrawCircle(arcPos + dir * (halfLen * 0.55f), halfWid * 0.72f, new Color(1f, 0.95f, 0.78f));
    }

    private void DrawEffects()
    {
        // Pass 1: 烟雾、毒气瘴雾、破碎冲击波、碎石与扩散环在下层，避免遮挡明亮火光
        for (int i = 0; i < _effects.Length; i++)
        {
            VisualEffectEntity effect = _effects[i];
            if (effect.Active && effect.Kind is EffectKind.SmokePuff or EffectKind.ToxicGas
                or EffectKind.Debris or EffectKind.BossFragment or EffectKind.Ring or EffectKind.ScorchArc)
            {
                DrawSingleEffect(effect);
            }
        }

        // Pass 2: 火焰、星芒闪光、火星、酸液飞溅液滴、炮口焰与激光束在中上层
        for (int i = 0; i < _effects.Length; i++)
        {
            VisualEffectEntity effect = _effects[i];
            if (effect.Active && effect.Kind is EffectKind.Explosion or EffectKind.Fireball or EffectKind.Beam
                or EffectKind.Spark or EffectKind.AcidDrop or EffectKind.MuzzleFlash or EffectKind.BlastFlash)
            {
                DrawSingleEffect(effect);
            }
        }

        // 危险指示与飞行物压在烟尘之上，保证密集战斗时能辨认落点。
        DrawBossWarnings();
        DrawProjectiles();

        // Pass 3: 飘字置顶，确保始终清晰可读
        for (int i = 0; i < _effects.Length; i++)
        {
            VisualEffectEntity effect = _effects[i];
            if (effect.Active && effect.Kind == EffectKind.FloatingText)
            {
                DrawSingleEffect(effect);
            }
        }
    }

    private void DrawSingleEffect(VisualEffectEntity effect)
    {
        if (effect.Kind != EffectKind.Beam &&
            !_view.Grow(48f + Mathf.Max(effect.StartRadius, effect.EndRadius) * 1.4f + effect.Height).HasPoint(effect.StartPos))
            return;

        float progress = Mathf.Clamp(effect.Age / Mathf.Max(0.01f, effect.Duration), 0f, 1f);
        float alpha = 1f - progress;
        Color color = effect.Color;

        switch (effect.Kind)
        {
            case EffectKind.Ring:
                DrawPressureFront(effect, alpha);
                break;

            case EffectKind.Beam:
                DrawDischarge(effect, progress, alpha);
                break;

            case EffectKind.Explosion:
            {
                float radius = Mathf.Lerp(effect.StartRadius, effect.EndRadius, 1f - alpha * alpha);
                bool ion = color.B > color.R;
                DrawPuff(ion ? BattleFxAtlas.Discharge : BattleFxAtlas.Fire, effect.StartPos, radius,
                    progress, ion ? new Color(.71f, .96f, 1f, alpha) : new Color(1f, 1f, 1f, alpha));
                break;
            }

            case EffectKind.BlastFlash:
            {
                DrawBlastFlash(effect, progress, alpha);
                break;
            }

            case EffectKind.Fireball:
            {
                DrawFireballPuff(effect, progress, alpha);
                break;
            }

            case EffectKind.SmokePuff:
            {
                DrawSmokePuff(effect, progress, alpha);
                break;
            }

            case EffectKind.Spark:
            {
                DrawSparkStreak(effect, progress, alpha);
                break;
            }

            case EffectKind.Debris:
            {
                DrawDebrisChunk(effect, progress, alpha);
                break;
            }

            case EffectKind.BossFragment:
            {
                DrawBossFragment(effect, progress, alpha);
                break;
            }

            case EffectKind.ToxicGas:
            {
                DrawToxicGasPuff(effect, progress, alpha);
                break;
            }

            case EffectKind.AcidDrop:
            {
                DrawAcidDrop(effect, progress, alpha);
                break;
            }

            case EffectKind.ScorchArc:
            {
                DrawScorchArc(effect, progress, alpha);
                break;
            }

            case EffectKind.MuzzleFlash:
            {
                DrawMuzzleFlash(effect, progress, alpha);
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

    private void DrawPuff(int row, Vector2 center, float radius, float progress, Color color)
    {
        int frame = Mathf.Clamp((int)(progress * BattleFxAtlas.Frames), 0, BattleFxAtlas.Frames - 1);
        Vector2 half = Vector2.One * radius;
        DrawTextureRectRegion(_atlas, new Rect2(center - half, half * 2f), BattleFxAtlas.Region(row, frame), color);
    }

    private void DrawShieldImpacts()
    {
        for (int i = 0; i < _units.Count; i++)
        {
            ConvoyUnit unit = _units[i];
            if (!unit.IsAlive || unit.HitFlashTimer <= 0f || unit.Shield <= 0f) continue;
            float fade = Mathf.Min(1f, unit.HitFlashTimer * 10f);
            float radius = unit.CollisionRadius * (1.8f - .32f * fade);
            Vector2 center = unit.Position - Vector2.Down * (unit.BounceZ + 4f);
            DrawPuff(BattleFxAtlas.Shield, center, radius, 1f - fade, new Color(1f, 1f, 1f, fade));
        }
    }

    private void DrawPressureFront(VisualEffectEntity effect, float alpha)
    {
        float radius = Mathf.Lerp(effect.StartRadius, effect.EndRadius, 1f - alpha * alpha);
        float width = Mathf.Max(.8f, effect.Width * (.45f + .40f * alpha));
        bool ion = effect.Color.B > effect.Color.R;
        Color tint = ion ? new Color(.60f, .89f, .86f) : effect.Color.Lerp(new Color("#dfaf82"), .25f);
        tint.A = effect.Color.A * alpha * (ion ? .95f : alpha * .88f);
        if (tint.A < .035f) return;
        // 断开的波峰留下可辨识的地面，脉冲保留规则节段，气浪采用不等弧长。
        float pressure = ion ? .43f : .72f;
        int count = effect.EndRadius > 72f ? 9 : 5;
        float step = Mathf.Tau / count;
        float phase = effect.EndRadius * .21f;
        for (int i = 0; i < count; i++)
        {
            float start = step * i + phase;
            float ratio = ion ? .72f : .53f + .23f * Mathf.Sin(i * 2.2f + phase);
            DrawArc(effect.StartPos, radius, start, start + step * ratio, 7, tint, Mathf.Max(.72f, width * pressure));
            if (ion && alpha > .48f)
            {
                Vector2 normal = Vector2.FromAngle(start);
                DrawLine(effect.StartPos + normal * radius, effect.StartPos + normal * (radius + width),
                    new Color(.83f, .95f, .88f, tint.A), 1f);
            }
        }
    }

    private void DrawDischarge(VisualEffectEntity effect, float progress, float alpha)
    {
        Vector2 start = effect.StartPos, end = effect.EndPos;
        Vector2 delta = end - start;
        if (delta.LengthSquared() < 1f) return;
        float length = delta.Length();
        Vector2 axis = delta / length;
        Vector2 side = axis.Orthogonal();
        float width = effect.Width * (.42f + .58f * alpha);
        Color fringe = effect.Color.Lerp(new Color(.89f, .87f, .76f), .25f);
        Color core = new(.99f, .98f, .88f, Mathf.Min(1f, alpha * 1.6f));
        if (effect.IsArc)
        {
            // 锁定两端，按低帧率更新偏折。同一段上的分支与主电弧使用相同时间步。
            Vector2[] path = length > 86f ? _longArc : _shortArc;
            float phase = Mathf.Floor(effect.Age * 30f) * 2.7f + start.X + end.Y;
            float amplitude = Mathf.Min(6.5f, length * .085f) * (.5f + .5f * alpha);
            path[0] = start;
            for (int i = 1; i < path.Length - 1; i++)
            {
                float t = i / (float)(path.Length - 1);
                float deflection = Mathf.Sin(i * 2.49f + phase) + .45f * Mathf.Cos(i * 7.1f - phase);
                path[i] = start + delta * t + side * (amplitude * deflection);
                if (i % 7 != 4 || length < 40f) continue;
                Vector2 fork = path[i] + axis * 5f + side * (amplitude * 1.24f * deflection);
                DrawLine(path[i], fork, new Color(fringe, .77f * alpha), 1.05f);
                DrawLine(fork, fork + axis * 6f, new Color(fringe, .53f * alpha), .7f);
            }
            DrawPolyline(path, new Color(fringe, .13f * alpha), width * 1.66f);
            DrawPolyline(path, new Color(fringe, .62f * alpha), width * .80f);
            DrawPolyline(path, core, Mathf.Max(.62f, width * .29f));
            DrawPuff(BattleFxAtlas.Discharge, end, 5f * width, progress, new Color(fringe, alpha));
            return;
        }

        DrawLine(start, end, new Color(fringe, alpha * .067f), width * 2.3f);
        DrawLine(start, end, new Color(fringe, alpha * .16f), width * 1.26f);
        DrawLine(start, end, new Color(fringe, alpha * .54f), width * .68f);
        DrawLine(start, end, core, Mathf.Max(.73f, width * .28f));
        Vector2 crest = start + delta * progress;
        DrawLine(crest, crest - axis * Mathf.Min(width * 4f, length * progress), new Color(core, alpha * .86f), width * .52f);
    }

    private void DrawBlastFlash(VisualEffectEntity effect, float progress, float alpha)
    {
        float radius = Mathf.Lerp(effect.StartRadius, effect.EndRadius, 1f - alpha * alpha);
        DrawSetTransform(effect.StartPos, effect.Seed, Vector2.One);
        DrawPuff(BattleFxAtlas.Blast, Vector2.Zero, radius, progress, new Color(1f, 1f, 1f, alpha * .90f));
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    private void DrawFireballPuff(VisualEffectEntity effect, float progress, float alpha)
    {
        float radius = Mathf.Lerp(effect.StartRadius, effect.EndRadius, 1f - alpha * alpha * alpha);
        int row = BattleFxAtlas.Fire + (int)(effect.Seed * 5f) % 3;
        DrawPuff(row, effect.StartPos - Vector2.Down * (radius * progress * .36f), radius * 1.12f,
            progress, new Color(1f, 1f, 1f, Mathf.Min(.94f, alpha * 3.3f)));
    }

    private void DrawSmokePuff(VisualEffectEntity effect, float progress, float alpha)
    {
        float fade = effect.Color.A * Mathf.Min(1f, progress * 9f) * alpha;
        if (fade < .025f) return;
        float radius = Mathf.Lerp(effect.StartRadius, effect.EndRadius, 1f - alpha * alpha);
        int row = BattleFxAtlas.Smoke + (int)(effect.Rotation * 4f) % 3;
        float light = .76f + effect.Color.R * 1.8f;
        DrawPuff(row, effect.StartPos, radius * 1.15f, progress, new Color(light, light, light, fade));
    }

    private void DrawSparkStreak(VisualEffectEntity effect, float progress, float alpha)
    {
        Vector2 tailOffset = effect.Velocity * .032f;
        if (tailOffset.LengthSquared() < 4f)
        {
            Vector2 dir = effect.Velocity.LengthSquared() > 0.1f ? effect.Velocity.Normalized() : Vector2.Right;
            tailOffset = dir * 2.5f;
        }

        Vector2 tailPos = effect.StartPos - tailOffset;
        Color tint = effect.Color.Lerp(new Color(.89f, .65f, .39f), .18f);
        tint.A = alpha * .9f;
        float width = Mathf.Max(.8f, effect.Width * (1f - progress * .58f));
        Vector2 half = tailOffset.Orthogonal().Normalized() * (width * .65f);
        _trianglePoints[0] = tailPos;
        _trianglePoints[1] = effect.StartPos + half;
        _trianglePoints[2] = effect.StartPos - half;
        DrawColoredPolygon(_trianglePoints, tint);
        DrawLine(effect.StartPos - tailOffset * .31f, effect.StartPos, new Color(1f, .98f, .86f, alpha), width * .78f);
    }

    private void DrawDebrisChunk(VisualEffectEntity effect, float progress, float alpha)
    {
        float fade = progress < 0.70f ? 1f : (1f - progress) / 0.30f;
        if (fade <= 0.02f)
        {
            return;
        }

        // 地面投影
        float shadowScale = 1f - Mathf.Clamp(effect.Height / 45f, 0f, 0.55f);
        DrawCircle(effect.StartPos, effect.StartRadius * shadowScale, new Color(0.04f, 0.03f, 0.02f, 0.35f * fade));

        // 旋转焦土/破片多边形
        Vector2 visualPos = effect.StartPos + new Vector2(0f, -effect.Height);
        Vector2 forward = Vector2.FromAngle(effect.Rotation);
        Vector2 right = forward.Orthogonal();
        float halfX = effect.StartRadius;
        float halfY = effect.StartRadius * 0.68f;

        _quadPoints[0] = visualPos + forward * halfX + right * halfY;
        _quadPoints[1] = visualPos - forward * halfX + right * halfY;
        _quadPoints[2] = visualPos - forward * halfX - right * halfY;
        _quadPoints[3] = visualPos + forward * halfX - right * halfY;

        Color bodyColor = effect.Color;
        bodyColor.A *= fade;
        DrawColoredPolygon(_quadPoints, bodyColor);
        DrawLine(_quadPoints[0], _quadPoints[3], new Color(0.68f, 0.52f, 0.38f, 0.65f * fade), 1.0f);
    }

    private void DrawToxicGasPuff(VisualEffectEntity effect, float progress, float alpha)
    {
        float opacity = effect.Color.A * Mathf.Min(1f, progress * 6f) * alpha;
        if (opacity < .02f) return;
        float radius = Mathf.Lerp(effect.StartRadius, effect.EndRadius, 1f - alpha * alpha);
        int row = BattleFxAtlas.Gas + (int)(effect.Seed * 5f) % 2;
        DrawPuff(row, effect.StartPos, radius * 1.2f, progress, new Color(1f, 1f, 1f, opacity));
    }

    private void DrawAcidDrop(VisualEffectEntity effect, float progress, float alpha)
    {
        float fade = progress < 0.72f ? 1f : (1f - progress) / 0.28f;
        if (fade <= 0.02f)
        {
            return;
        }

        float shadowScale = 1f - Mathf.Clamp(effect.Height / 40f, 0f, 0.55f);
        DrawCircle(effect.StartPos, effect.StartRadius * shadowScale, new Color(0.05f, 0.10f, 0.03f, 0.32f * fade));

        Vector2 visualPos = effect.StartPos + new Vector2(0f, -effect.Height);
        float r = Mathf.Max(1.0f, effect.StartRadius * (1f - progress * 0.30f));

        DrawCircle(visualPos, r + 0.9f, new Color(0.06f, 0.15f, 0.03f, 0.90f * fade));
        DrawCircle(visualPos, r, new Color(.69f, .78f, .32f, .96f * fade));
        DrawCircle(visualPos + new Vector2(r * 0.25f, -r * 0.25f), r * 0.45f, new Color(0.86f, 1.0f, 0.48f, 0.92f * fade));
    }

    private void DrawScorchArc(VisualEffectEntity effect, float progress, float alpha)
    {
        // 断续不规则的爆裂冲击碎弧，替代生硬完整的 360° 光滑圆圈
        float eased = 1f - alpha * alpha;
        float radius = Mathf.Lerp(effect.StartRadius, effect.EndRadius, eased);
        float width = Mathf.Max(1.0f, effect.Width * (1f - progress * 0.62f));
        float fade = alpha * alpha;
        if (fade <= 0.02f)
        {
            return;
        }

        Color emberColor = effect.Color;
        emberColor.A *= fade;
        var sootColor = new Color(0.10f, 0.05f, 0.03f, fade * 0.55f);

        const int segmentCount = 6;
        float step = Mathf.Tau / segmentCount;
        for (int s = 0; s < segmentCount; s++)
        {
            float jitter = Mathf.Sin(effect.Seed * 3.7f + s * 2.1f);
            float baseAngle = effect.Seed + s * step + jitter * 0.22f;
            float span = (0.36f + 0.24f * Mathf.Abs(Mathf.Cos(effect.Seed + s * 1.9f))) * step;
            float segRadius = radius * (0.94f + 0.12f * jitter);

            DrawArc(effect.StartPos, segRadius, baseAngle, baseAngle + span, 6, sootColor, width + 1.4f);
            DrawArc(effect.StartPos, segRadius, baseAngle, baseAngle + span, 6, emberColor, width);
        }
    }

    private void DrawJet(Vector2 origin, Vector2 direction, float length, float radius, bool ion, float progress)
    {
        int frame = Mathf.Clamp((int)(progress * BattleFxAtlas.Frames), 0, BattleFxAtlas.Frames - 1);
        DrawSetTransform(origin, direction.Angle(), Vector2.One);
        // 喷流根部位于贴图横向 11%，锚定在独立旋转的发射点。
        var dst = new Rect2(-.11f * length, -radius, length, 2f * radius);
        DrawTextureRectRegion(_atlas, dst, BattleFxAtlas.Region(ion ? BattleFxAtlas.IonJet : BattleFxAtlas.Jet, frame));
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    private void DrawMuzzleFlash(VisualEffectEntity effect, float progress, float alpha)
    {
        Vector2 delta = effect.EndPos - effect.StartPos;
        bool ion = effect.Color.B > effect.Color.R;
        if (delta.LengthSquared() <= 1f)
        {
            DrawPuff(BattleFxAtlas.Discharge, effect.StartPos, effect.StartRadius * 1.45f, progress,
                new Color(effect.Color.Lerp(Colors.White, .54f), alpha));
            return;
        }
        DrawJet(effect.StartPos, delta, delta.Length() * 1.56f, effect.StartRadius * 1.32f, ion, progress);
        DrawPuff(ion ? BattleFxAtlas.Discharge : BattleFxAtlas.Blast, effect.StartPos, effect.StartRadius,
            progress, new Color(1f, 1f, 1f, alpha));
    }

    private void DrawOverheadBars()
    {
        _placedBars.Clear();
        for (int i = 0; i < _units.Count; i++)
        {
            ConvoyUnit unit = _units[i];
            if (unit.IsAlive && (unit.Hp < unit.MaxHp || unit.Shield < unit.MaxShield))
            {
                DrawUnitOverheadBar(unit);
            }
        }

        for (int i = 0; i < _enemies.Length; i++)
        {
            EnemyEntity enemy = _enemies[i];
            if (enemy.Active && enemy.Kind is EnemyKind.Brute or EnemyKind.Charger && enemy.Hp < enemy.MaxHp * 0.99f)
            {
                DrawEliteOverheadBar(enemy);
            }
        }
    }

    private void DrawChargerOverheadIndicators()
    {
        for (int i = 0; i < _enemies.Length; i++)
        {
            EnemyEntity enemy = _enemies[i];
            if (!enemy.Active || enemy.Kind != EnemyKind.Charger)
            {
                continue;
            }

            if (enemy.ChargeState == ChargerState.Windup)
            {
                DrawChargerWindupBadge(enemy);
            }
            else if (enemy.ChargeState == ChargerState.Recovering && enemy.ChargeHitWall)
            {
                DrawChargerWallStunStars(enemy);
            }
        }
    }

    private void DrawChargerWindupBadge(EnemyEntity charger)
    {
        float progress = charger.ChargerWindupProgress;
        bool isLocked = progress >= GameConfig.ChargerTrackLockRatio;
        float pulse = 0.5f + 0.5f * Mathf.Sin(_elapsedTime * 18f);
        float bob = Mathf.Abs(Mathf.Sin(_elapsedTime * 18f)) * 2.4f;

        float hpBarLift = _showOverheadBars && charger.Hp < charger.MaxHp * 0.99f ? 6.5f : 0f;
        Vector2 center = charger.Position + new Vector2(0f, -charger.Radius - 21f - hpBarLift - charger.JumpZ - bob);
        float size = 6.2f + progress * 1.4f;

        // 外框暗色三角底座
        _trianglePoints[0] = center + new Vector2(0f, -size - 1.6f);
        _trianglePoints[1] = center + new Vector2(size + 1.8f, size * 0.78f + 1.4f);
        _trianglePoints[2] = center + new Vector2(-size - 1.8f, size * 0.78f + 1.4f);
        DrawColoredPolygon(_trianglePoints, BarFrameColor);

        // 内层高饱和红橙预警三角
        Color fillColor = progress > 0.80f && pulse > 0.5f
            ? new Color(1f, 0.94f, 0.55f, 0.98f)
            : isLocked
                ? new Color(1f, 0.24f, 0.16f, 0.96f)
                : new Color(1f, 0.56f, 0.18f, 0.94f);
        _trianglePoints[0] = center + new Vector2(0f, -size);
        _trianglePoints[1] = center + new Vector2(size + 0.2f, size * 0.76f);
        _trianglePoints[2] = center + new Vector2(-size - 0.2f, size * 0.76f);
        DrawColoredPolygon(_trianglePoints, fillColor);

        // 醒目感叹号 "!"
        Color bangColor = progress > 0.80f && pulse > 0.5f
            ? new Color(0.14f, 0.04f, 0.04f, 0.98f)
            : Colors.White;
        DrawRect(new Rect2(center + new Vector2(-0.9f, -size * 0.52f), new Vector2(1.8f, size * 0.72f)), bangColor);
        DrawRect(new Rect2(center + new Vector2(-0.9f, size * 0.34f), new Vector2(1.8f, 1.7f)), bangColor);

        // 三角下方紧凑蓄力进度条
        const float barWidth = 20f;
        Vector2 barOrigin = center + new Vector2(-barWidth * 0.5f, size * 0.78f + 3.2f);
        Color barFill = isLocked ? Color.FromHtml("#FF3B2F") : Color.FromHtml("#FF9E2C");
        DrawFramedBar(barOrigin, barWidth, 2.2f, progress, barFill, Color.FromHtml("#FFE08A"));
    }

    private void DrawChargerWallStunStars(EnemyEntity charger)
    {
        Vector2 center = charger.Position + new Vector2(0f, -charger.Radius - 14f - charger.JumpZ);
        for (int s = 0; s < 3; s++)
        {
            float angle = _elapsedTime * 7.5f + s * (Mathf.Tau / 3f);
            Vector2 starPos = center + new Vector2(Mathf.Cos(angle) * 8.5f, Mathf.Sin(angle) * 3.0f);
            DrawCircle(starPos, 1.9f, BarFrameColor);
            DrawCircle(starPos, 1.2f, new Color(1f, 0.86f, 0.32f, 0.95f));
        }
    }

    private Vector2 PlaceBar(ConvoyUnit unit, float width)
    {
        // 候选位置顺序固定，尽量保持血条在上方，纵向车列则贴在侧面。
        Vector2 center = unit.Position - Vector2.Down * (unit.BounceZ + 4f);
        float y = unit.CollisionRadius + 10f;
        float x = unit.CollisionRadius + 7f + width * .5f;
        Span<Vector2> anchors = stackalloc Vector2[]
        {
            new(0f, -y), new(x, 0f), new(-x, 0f), new(0f, y),
            new(x, -y), new(-x, -y), new(x, y), new(-x, y)
        };
        Vector2 size = new(width + 4f, 9f);
        Rect2 best = default;
        float bestCost = float.PositiveInfinity;
        for (int i = 0; i < anchors.Length; i++)
        {
            Rect2 rect = new(center + anchors[i] - size * .5f, size);
            float cost = i;
            for (int j = 0; j < _units.Count; j++)
            {
                ConvoyUnit other = _units[j];
                if (other == unit || !other.IsAlive) continue;
                Vector2 pos = other.Position - Vector2.Down * (4f + other.BounceZ);
                float distance = (pos - pos.Clamp(rect.Position, rect.End)).Length();
                cost += Mathf.Max(0f, other.CollisionRadius + 5f - distance) * 10f;
            }
            foreach (Rect2 occupied in _placedBars)
                if (occupied.Intersects(rect)) cost += 200f;

            if (cost >= bestCost) continue;
            best = rect;
            bestCost = cost;
            if (cost == i) break;
        }
        _placedBars.Add(best);
        return best.Position + new Vector2(2f, 4f);
    }

    private void DrawUnitOverheadBar(ConvoyUnit unit)
    {
        float width = unit.IsMainTractor ? 30f : 22f;
        float hp = Mathf.Clamp(unit.Hp / Mathf.Max(1f, unit.MaxHp), 0f, 1f);
        Vector2 origin = PlaceBar(unit, width);
        Color baseColor = hp < .32f ? new Color("#df5b42") :
            unit.IsMainTractor ? new Color("#e49142") : new Color("#9ebc83");
        DrawFramedBar(origin, width, 2.5f, hp, baseColor, baseColor.Lerp(new Color("#ffeac7"), .42f));

        int segments = unit.IsMainTractor ? 5 : 4;
        for (int seg = 1; seg < segments; seg++)
            DrawRect(new Rect2(origin.X + seg * width / segments, origin.Y, .7f, 2.5f), BarTickColor);

        if (unit.Shield > 0f && unit.MaxShield > 0f)
        {
            DrawRect(new Rect2(origin.X - 1f, origin.Y - 3f, width + 2f, 2f), BarFrameColor);
            DrawRect(new Rect2(origin.X, origin.Y - 2.4f, width * unit.Shield / unit.MaxShield, 1.2f), new Color("#88cecf"));
        }
    }

    private void DrawEliteOverheadBar(EnemyEntity enemy)
    {
        float hpRatio = Mathf.Clamp(enemy.Hp / Mathf.Max(1f, enemy.MaxHp), 0f, 1f);
        Vector2 origin = enemy.Position + new Vector2(-13f, -enemy.Radius - 12f - enemy.JumpZ);
        DrawFramedBar(origin, 26f, 2.5f, hpRatio, new Color("#da5741"), new Color("#ffb36c"));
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

    private void DrawAimReticle()
    {
        float expand = (_isManualFiring ? 1.5f : 0f) + _manualCooldownRatio * 3.5f;
        float radius = 9.5f + expand;
        float innerGap = 4.5f + expand * 0.6f;
        float tickEnd = radius + 5.0f;

        Color ringColor = !_hasManualEnergy
            ? new Color(0.95f, 0.34f, 0.28f, 0.65f)
            : _isManualFiring
                ? new Color(1f, 0.78f, 0.28f, 0.94f)
                : new Color(1f, 0.60f, 0.20f, 0.78f);
        Color shadowColor = new Color(0.03f, 0.04f, 0.06f, 0.75f);

        // 淡淡的炮击落点范围提示圈
        Color blastPreviewColor = _hasManualEnergy
            ? new Color(1f, 0.56f, 0.18f, _isManualFiring ? 0.28f : 0.14f)
            : new Color(0.95f, 0.30f, 0.25f, 0.10f);
        if (_manualSplashRadius > tickEnd)
        {
            blastPreviewColor.A *= 2f;
            for (int i = 0; i < 12; i++)
            {
                float angle = i * Mathf.Tau / 12f;
                float span = i % 3 == 0 ? .14f : .06f;
                DrawArc(_aimWorldPos, _manualSplashRadius, angle - span, angle + span, 5, blastPreviewColor, 1.2f);
            }
        }

        float sweepStart = -Mathf.Pi * .5f;
        float sweepEnd = sweepStart + Mathf.Tau * (1f - _manualCooldownRatio);
        DrawArc(_aimWorldPos, radius, 0f, Mathf.Tau, 32, shadowColor, 2f);
        if (sweepEnd > sweepStart)
            DrawArc(_aimWorldPos, radius, sweepStart, sweepEnd, 32, ringColor, 1f);

        for (int i = 0; i < ReticleDirs.Length; i++)
        {
            Vector2 d = ReticleDirs[i];
            DrawLine(_aimWorldPos + d * innerGap, _aimWorldPos + d * tickEnd, shadowColor, 3.0f);
            DrawLine(_aimWorldPos + d * innerGap, _aimWorldPos + d * tickEnd, ringColor, 1.4f);
        }

        DrawCircle(_aimWorldPos, 2.2f, shadowColor);
        DrawCircle(_aimWorldPos, 1.4f, _hasManualEnergy ? Colors.White : new Color(1f, 0.55f, 0.50f));
    }
}
