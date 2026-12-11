using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Combat;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Enemies;
using ConvoyArena.Enemies.Boss;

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

    private readonly Vector2[] _starburstOuterPoints = new Vector2[16];
    private readonly Vector2[] _starburstInnerPoints = new Vector2[16];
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
        DrawBossWarnings();
        DrawProjectiles();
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
            {
                DrawAcidGlob(projectile, progress);
                break;
            }

            case ProjectileKind.MortarShell:
            {
                DrawMortarShell(projectile, progress);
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

    private void DrawAcidGlob(ProjectileEntity projectile, float progress)
    {
        const float peakHeight = CombatConfig.Projectile.AcidGlobArcHeight;
        float arcHeight = Mathf.Sin(progress * Mathf.Pi) * peakHeight;
        Vector2 arcPos = projectile.Position + new Vector2(0f, -arcHeight);

        // 1. 跟随抛射体实际地面投影的物理阴影（离地越近越实，提供直观的 2.5D 高度感）
        float groundFactor = 1f - Mathf.Clamp(arcHeight / peakHeight, 0f, 1f);
        DrawCircle(
            projectile.Position,
            Mathf.Lerp(2.6f, 5.2f, groundFactor),
            new Color(0.05f, 0.08f, 0.03f, 0.22f + 0.34f * groundFactor));

        // 2. 沿 2.5D 抛物线切线拉伸的有机毒液弹团（带深色像素描边 + 荧光核心 + 伴飞小液滴）
        float verticalVel = (Mathf.Pi / Mathf.Max(0.05f, projectile.MaxLife)) * Mathf.Cos(progress * Mathf.Pi) * peakHeight;
        Vector2 visualVel = new(projectile.Velocity.X, projectile.Velocity.Y - verticalVel);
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
        Color acidMid = new(0.32f, 0.74f, 0.12f, 0.96f);
        DrawLine(tailPos, arcPos, acidMid, r * 0.95f);
        DrawCircle(arcPos, r + 0.2f, acidMid);
        DrawCircle(midTailPos, r * 0.74f, new Color(0.46f, 0.90f, 0.18f, 0.95f));
        DrawCircle(tailPos - dir * 1.8f, r * 0.48f, new Color(0.56f, 0.96f, 0.24f, 0.92f));

        // 受光高亮核（与游戏左上光源方向一致）
        DrawCircle(arcPos + new Vector2(-r * 0.24f, -r * 0.26f), r * 0.55f, new Color(0.84f, 1.0f, 0.44f, 0.96f));
    }

    private void DrawMortarShell(ProjectileEntity projectile, float progress)
    {
        float peakHeight = projectile.IsManualArtillery
            ? CombatConfig.Projectile.ManualArtilleryArcHeight
            : CombatConfig.Projectile.AutoMortarArcHeight;
        float arcHeight = Mathf.Sin(progress * Mathf.Pi) * peakHeight;
        Vector2 arcPos = projectile.Position + new Vector2(0f, -arcHeight);

        // 炮弹地面投影（离地越近越实、越暗）
        float groundFactor = 1f - Mathf.Clamp(arcHeight / peakHeight, 0f, 1f);
        DrawCircle(
            projectile.Position,
            Mathf.Lerp(3.2f, 6.2f, groundFactor),
            new Color(0.04f, 0.03f, 0.02f, 0.22f + 0.34f * groundFactor));

        // 沿抛物线切线俯仰的高能炮弹弹体与尾焰
        float verticalVel = (Mathf.Pi / Mathf.Max(0.05f, projectile.MaxLife)) * Mathf.Cos(progress * Mathf.Pi) * peakHeight;
        Vector2 visualVel = new(projectile.Velocity.X, projectile.Velocity.Y - verticalVel);
        Vector2 dir = visualVel.LengthSquared() > 1f ? visualVel.Normalized() : Vector2.Right;
        Vector2 side = dir.Orthogonal();

        // 炽热尾迹火焰
        DrawLine(arcPos - dir * 15f, arcPos - dir * 3f, new Color(1f, 0.46f, 0.12f, 0.58f), 4.2f);
        DrawLine(arcPos - dir * 10f, arcPos - dir * 2f, new Color(1f, 0.88f, 0.48f, 0.88f), 2.1f);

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
        float progress = Mathf.Clamp(effect.Age / Mathf.Max(0.01f, effect.Duration), 0f, 1f);
        float alpha = 1f - progress;
        Color color = effect.Color;

        switch (effect.Kind)
        {
            case EffectKind.Ring:
            {
                float eased = 1f - alpha * alpha;
                color.A *= alpha * alpha;
                float radius = Mathf.Lerp(effect.StartRadius, effect.EndRadius, eased);
                float lineWidth = Mathf.Max(1f, effect.Width * (1f - progress * 0.65f));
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
                float eased = 1f - alpha * alpha * alpha;
                float radius = Mathf.Lerp(effect.StartRadius, effect.EndRadius, eased);
                color.A *= alpha * 0.55f;
                DrawCircle(effect.StartPos, radius, color);
                DrawCircle(effect.StartPos, radius * 0.52f, new Color(1f, 0.96f, 0.78f, alpha * 0.72f));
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

    private void DrawBlastFlash(VisualEffectEntity effect, float progress, float alpha)
    {
        float popScale = progress < 0.22f
            ? Mathf.Lerp(0.95f, 1.12f, progress / 0.22f)
            : Mathf.Lerp(1.12f, 0.22f, (progress - 0.22f) / 0.78f);
        float outerRadius = Mathf.Lerp(effect.StartRadius, effect.EndRadius, 1f - alpha * alpha) * popScale;
        float innerRadius = outerRadius * 0.66f;

        for (int i = 0; i < 16; i++)
        {
            float angle = effect.Seed + i * (Mathf.Tau / 16f);
            bool isSpike = (i & 1) == 0;
            float jitter = 0.80f + 0.36f * Mathf.Abs(Mathf.Sin(effect.Seed * 2.7f + i * 1.9f));
            float rOuter = isSpike ? outerRadius * jitter : outerRadius * 0.36f;
            float rInner = isSpike ? innerRadius * jitter : innerRadius * 0.42f;
            Vector2 dir = Vector2.FromAngle(angle);

            _starburstOuterPoints[i] = effect.StartPos + dir * rOuter;
            _starburstInnerPoints[i] = effect.StartPos + dir * rInner;
        }

        DrawColoredPolygon(_starburstOuterPoints, new Color(1f, 0.62f, 0.16f, alpha * 0.92f));
        DrawColoredPolygon(_starburstInnerPoints, new Color(1f, 0.98f, 0.88f, Mathf.Min(1f, alpha * 1.25f)));
        DrawCircle(effect.StartPos, outerRadius * 0.30f, new Color(1f, 1f, 1f, Mathf.Min(1f, alpha * 1.3f)));
    }

    private void DrawFireballPuff(VisualEffectEntity effect, float progress, float alpha)
    {
        float eased = 1f - alpha * alpha * alpha;
        float radius = Mathf.Lerp(effect.StartRadius, effect.EndRadius, eased);
        if (progress > 0.68f)
        {
            radius *= Mathf.Lerp(1f, 0.62f, (progress - 0.68f) / 0.32f);
        }

        // 真实黑体火焰色温渐变：白金 -> 熔金橙 -> 深赤红 -> 焦黑余烟
        Color bodyColor;
        Color hotCoreColor;
        if (progress < 0.24f)
        {
            float t = progress / 0.24f;
            bodyColor = new Color(1f, 0.92f, 0.60f).Lerp(new Color(1f, 0.56f, 0.14f), t);
            hotCoreColor = new Color(1f, 0.99f, 0.90f, 0.95f * alpha);
        }
        else if (progress < 0.62f)
        {
            float t = (progress - 0.24f) / 0.38f;
            bodyColor = new Color(1f, 0.56f, 0.14f).Lerp(new Color(0.78f, 0.18f, 0.08f), t);
            hotCoreColor = new Color(1f, 0.78f, 0.32f, 0.75f * (1f - t));
        }
        else
        {
            float t = (progress - 0.62f) / 0.38f;
            bodyColor = new Color(0.78f, 0.18f, 0.08f).Lerp(new Color(0.16f, 0.12f, 0.11f), t);
            hotCoreColor = new Color(0f, 0f, 0f, 0f);
        }

        float fadeAlpha = progress < 0.72f ? 0.92f : Mathf.Lerp(0.92f, 0f, (progress - 0.72f) / 0.28f);
        bodyColor.A = fadeAlpha;

        // 暗边轮廓 + 主火球 + 受光高温核，建立立体体积感
        DrawCircle(effect.StartPos + new Vector2(1.2f, 1.5f), radius * 1.06f, new Color(0.10f, 0.05f, 0.04f, fadeAlpha * 0.42f));
        DrawCircle(effect.StartPos, radius, bodyColor);

        if (hotCoreColor.A > 0.03f)
        {
            Vector2 coreOffset = new(-radius * 0.18f, -radius * 0.18f);
            DrawCircle(effect.StartPos + coreOffset, radius * 0.52f, hotCoreColor);
        }
    }

    private void DrawSmokePuff(VisualEffectEntity effect, float progress, float alpha)
    {
        float fadeIn = Mathf.Clamp(progress / 0.14f, 0f, 1f);
        float fadeOut = Mathf.Pow(alpha, 1.25f);
        float smokeAlpha = effect.Color.A * fadeIn * fadeOut;
        if (smokeAlpha <= 0.02f)
        {
            return;
        }

        float radius = Mathf.Lerp(effect.StartRadius, effect.EndRadius, 1f - alpha * alpha);
        Color baseColor = new(effect.Color.R, effect.Color.G, effect.Color.B, smokeAlpha);

        // 早期受火光映照呈暖橙受光面，随后转为荒原灰褐高光
        float emberGlow = Mathf.Clamp(1f - progress / 0.35f, 0f, 1f);
        Color rimColor = new Color(0.38f, 0.34f, 0.31f, smokeAlpha * 0.75f)
            .Lerp(new Color(0.78f, 0.42f, 0.18f, smokeAlpha * 0.85f), emberGlow * 0.65f);

        DrawCircle(effect.StartPos + new Vector2(1.5f, 2.0f), radius * 0.96f, new Color(0.06f, 0.05f, 0.05f, smokeAlpha * 0.55f));
        DrawCircle(effect.StartPos, radius, baseColor);
        DrawCircle(effect.StartPos + new Vector2(-radius * 0.22f, -radius * 0.24f), radius * 0.62f, rimColor);
    }

    private void DrawSparkStreak(VisualEffectEntity effect, float progress, float alpha)
    {
        Vector2 tailOffset = effect.Velocity * 0.036f;
        if (tailOffset.LengthSquared() < 4f)
        {
            Vector2 dir = effect.Velocity.LengthSquared() > 0.1f ? effect.Velocity.Normalized() : Vector2.Right;
            tailOffset = dir * 2.5f;
        }

        Vector2 tailPos = effect.StartPos - tailOffset;
        Color outerColor = effect.Color;
        outerColor.A = alpha * 0.88f;

        float width = Mathf.Max(0.8f, effect.Width * (1f - progress * 0.55f));
        DrawLine(tailPos, effect.StartPos, outerColor, width * 1.45f);
        DrawLine(effect.StartPos - tailOffset * 0.45f, effect.StartPos, new Color(1f, 0.98f, 0.86f, alpha), width * 0.75f);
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
        float fadeIn = Mathf.Clamp(progress / 0.18f, 0f, 1f);
        float fadeOut = Mathf.Pow(alpha, 1.35f);
        float gasAlpha = effect.Color.A * fadeIn * fadeOut;
        if (gasAlpha <= 0.015f)
        {
            return;
        }

        float eased = 1f - alpha * alpha;
        float baseR = Mathf.Lerp(effect.StartRadius, effect.EndRadius, eased);
        Vector2 pos = effect.StartPos;

        // 3 个不规则错落气团组合出蓬松低空毒雾，杜绝单一实心圆圈感
        float spin = effect.Seed + progress * 0.9f;
        Vector2 lobeA = Vector2.FromAngle(spin) * (baseR * 0.34f);
        Vector2 lobeB = Vector2.FromAngle(spin + 2.2f) * (baseR * 0.30f);

        var outerMist = new Color(0.18f, 0.38f, 0.09f, gasAlpha * 0.45f);
        var midMist = new Color(effect.Color.R, effect.Color.G, effect.Color.B, gasAlpha * 0.58f);
        var brightMist = new Color(0.76f, 0.98f, 0.42f, gasAlpha * 0.42f);

        DrawCircle(pos + lobeA, baseR * 0.78f, outerMist);
        DrawCircle(pos + lobeB, baseR * 0.72f, outerMist);
        DrawCircle(pos, baseR * 0.84f, midMist);
        DrawCircle(pos + new Vector2(-baseR * 0.18f, -baseR * 0.22f) + lobeA * 0.35f, baseR * 0.48f, brightMist);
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
        DrawCircle(visualPos, r, new Color(effect.Color.R, effect.Color.G, effect.Color.B, 0.96f * fade));
        DrawCircle(visualPos + new Vector2(-r * 0.25f, -r * 0.25f), r * 0.45f, new Color(0.86f, 1.0f, 0.48f, 0.92f * fade));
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

    private void DrawMuzzleFlash(VisualEffectEntity effect, float progress, float alpha)
    {
        Vector2 delta = effect.EndPos - effect.StartPos;
        float radius = effect.StartRadius * (1f - progress * 0.45f);
        if (delta.LengthSquared() > 4f)
        {
            Vector2 dir = delta.Normalized();
            Vector2 side = dir.Orthogonal();
            float length = delta.Length() * (1f - progress * 0.35f);

            _quadPoints[0] = effect.StartPos + dir * length;
            _quadPoints[1] = effect.StartPos + dir * (length * 0.25f) + side * (radius * 0.55f);
            _quadPoints[2] = effect.StartPos - dir * (radius * 0.2f);
            _quadPoints[3] = effect.StartPos + dir * (length * 0.25f) - side * (radius * 0.55f);

            DrawColoredPolygon(_quadPoints, new Color(1f, 0.68f, 0.22f, alpha * 0.88f));
            DrawCircle(effect.StartPos + dir * (radius * 0.35f), radius * 0.52f, new Color(1f, 0.98f, 0.85f, alpha));
        }
        else
        {
            DrawCircle(effect.StartPos, radius, new Color(1f, 0.95f, 0.75f, alpha));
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
        float pulse = 0.5f + 0.5f * Mathf.Sin(_elapsedTime * 34f);
        float bob = Mathf.Abs(Mathf.Sin(_elapsedTime * 18f)) * 2.4f;

        float hpBarLift = charger.Hp < charger.MaxHp * 0.99f ? 6.5f : 0f;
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

    private void DrawUnitOverheadBar(ConvoyUnit unit)
    {
        float barWidth = unit.IsMainTractor ? 38f : 26f + (unit.DisplayTier - 1) * 4f;
        float hpRatio = Mathf.Clamp(unit.Hp / Mathf.Max(1f, unit.MaxHp), 0f, 1f);
        float shieldRatio = unit.MaxShield > 0f ? Mathf.Clamp(unit.Shield / unit.MaxShield, 0f, 1f) : 0f;

        Vector2 origin = unit.Position + new Vector2(-barWidth * 0.5f, -unit.CollisionRadius - 16f - unit.BounceZ);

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

    private void DrawEliteOverheadBar(EnemyEntity enemy)
    {
        float hpRatio = Mathf.Clamp(enemy.Hp / Mathf.Max(1f, enemy.MaxHp), 0f, 1f);
        Vector2 origin = enemy.Position + new Vector2(-13f, -enemy.Radius - 12f - enemy.JumpZ);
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
        DrawArc(_aimWorldPos, _manualSplashRadius, 0f, Mathf.Tau, 32, blastPreviewColor, 1.2f);

        DrawArc(_aimWorldPos, radius, 0f, Mathf.Tau, 24, shadowColor, 3.0f);
        DrawArc(_aimWorldPos, radius, 0f, Mathf.Tau, 24, ringColor, 1.4f);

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
