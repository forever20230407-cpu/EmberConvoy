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
/// 世界实体主渲染器：按 Y 轴深度排序绘制地面警示环、投影、刚性车钩及全部车辆/敌人/废铁精灵。
/// </summary>
public partial class ConvoyWorldRenderer : Node2D
{
    private readonly record struct SpriteDrawCommand(
        float SortY,
        PrerenderSpriteAsset Asset,
        Vector2 Position,
        float BodyAngle,
        float TurretAngle,
        float Recoil,
        float ExtraScale,
        int AnimFrame,
        Color Tint,
        float VisualSlipAngle = 0f,
        ConvoyUnit? UnitRef = null);

    private readonly record struct SocketDrawEntry(
        float DepthY,
        int SocketIndex,
        MountSocketDef Socket,
        MountModuleInstance? Module);

    private static readonly Vector2 SunShadowOffset = new(-5.2f, 4.1f);
    private static readonly Color ShadowColor = new(0.065f, 0.058f, 0.086f, 0.42f);

    private SpriteAssetLibrary _library = null!;
    private IReadOnlyList<ConvoyUnit> _units = Array.Empty<ConvoyUnit>();
    private EnemyEntity[] _enemies = Array.Empty<EnemyEntity>();
    private ScrapDropEntity[] _scraps = Array.Empty<ScrapDropEntity>();
    private readonly List<SpriteDrawCommand> _drawQueue = new(384);
    private readonly List<SocketDrawEntry> _socketSortBuffer = new(4);
    private readonly Vector2[] _corridorQuad = new Vector2[4];
    private readonly Color[] _lampColors = new Color[4];

    public float ShopLight { get; set; }

    private Rect2 _cullRect;
    private float _elapsedTime;
    private bool _nitroActive;
    private BossController? _boss;

    public void Initialize(SpriteAssetLibrary library)
    {
        _library = library;
        TextureFilter = TextureFilterEnum.Nearest;
        ZIndex = 0;
    }

    public void RenderFrame(
        IReadOnlyList<ConvoyUnit> units,
        EnemyEntity[] enemies,
        ScrapDropEntity[] scraps,
        Vector2 cameraCenter,
        float zoomScalar,
        float elapsedTime,
        bool nitroActive,
        BossController? boss = null)
    {
        _units = units;
        _enemies = enemies;
        _scraps = scraps;
        _elapsedTime = elapsedTime;
        _nitroActive = nitroActive;
        _boss = boss;

        Vector2 cullHalfSize = GetViewportRect().Size * 0.5f / Mathf.Max(0.25f, zoomScalar) + new Vector2(180f, 180f);
        _cullRect = new Rect2(cameraCenter - cullHalfSize, cullHalfSize * 2f);

        BuildSortedQueue();
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_library == null)
        {
            return;
        }

        DrawGroundOverlays();
        DrawShadows();
        DrawRigidHitchCouplers();

        for (int i = 0; i < _drawQueue.Count; i++)
        {
            SpriteDrawCommand cmd = _drawQueue[i];
            if (cmd.UnitRef != null)
            {
                DrawModularConvoyUnit(cmd.UnitRef, cmd.Asset, cmd.Position, cmd.Tint);
            }
            else
            {
                if (cmd.Asset == _library.ScrapPile)
                {
                    DrawLine(cmd.Position + new Vector2(-5, 2), cmd.Position + new Vector2(4, 2), ShadowColor, 4f);
                    float glint = Mathf.Max(0f, Mathf.Sin(_elapsedTime * 3.8f + cmd.Position.X)) ;
                    if (glint > .8f)
                    {
                        Vector2 at = cmd.Position + new Vector2(3, -5);
                        DrawLine(at - Vector2.Right * 1.5f, at + Vector2.Right * 1.5f, new Color("e3aa58"), 1f);
                        DrawLine(at - Vector2.Up * 1.8f, at + Vector2.Up * 1.8f, new Color("ffedb8"), .87f);
                    }
                }
                DrawSprite(
                    cmd.Asset,
                    cmd.Position,
                    cmd.BodyAngle,
                    cmd.TurretAngle,
                    cmd.Recoil,
                    cmd.ExtraScale,
                    cmd.AnimFrame,
                    cmd.Tint,
                    cmd.VisualSlipAngle);
            }
        }
        if (ShopLight > 0f) DrawDriftingDust();
    }

    private void BuildSortedQueue()
    {
        _drawQueue.Clear();
        EnqueueConvoyUnits();
        EnqueueVisibleEnemies();
        EnqueueBoss();
        EnqueueVisibleScraps();

        if (_drawQueue.Count > 1)
        {
            _drawQueue.Sort((left, right) => left.SortY.CompareTo(right.SortY));
        }
    }

    private void EnqueueConvoyUnits()
    {
        for (int i = 0; i < _units.Count; i++)
        {
            ConvoyUnit unit = _units[i];
            if (!unit.IsAlive || !_library.Vehicles.TryGetValue(unit.ChassisAssetKey, out PrerenderSpriteAsset? asset))
            {
                continue;
            }

            Vector2 drawPos = unit.Position + new Vector2(0f, -unit.BounceZ);
            _drawQueue.Add(new SpriteDrawCommand(
                unit.Position.Y,
                asset,
                drawPos,
                unit.Angle,
                unit.TurretAngle,
                unit.TurretRecoil,
                unit.VisualScale,
                AnimFrame: 0,
                GetUnitTint(unit),
                unit.VisualSlipAngle,
                UnitRef: unit));
        }
    }

    private void EnqueueVisibleEnemies()
    {
        for (int i = 0; i < _enemies.Length; i++)
        {
            EnemyEntity enemy = _enemies[i];
            if (enemy.Kind == EnemyKind.SiegeBeast) continue;
            if (!enemy.Active ||
                !_cullRect.HasPoint(enemy.Position) ||
                !_library.Enemies.TryGetValue(enemy.Kind, out PrerenderSpriteAsset? asset))
            {
                continue;
            }

            float boomerSwell = 0f;
            float spitterSwell = 0f;
            float chargerSwell = 0f;
            Vector2 jitterOffset = Vector2.Zero;

            if (enemy.Kind == EnemyKind.Boomer && enemy.IsPrimed)
            {
                float fuseDuration = enemy.Spec.SpecialCooldown > 0.05f ? enemy.Spec.SpecialCooldown : 0.58f;
                float fuseProgress = 1f - Mathf.Clamp(enemy.FuseTimer / fuseDuration, 0f, 1f);
                // 燃料罐超压膨胀：前段平稳鼓起、临爆前急剧绷胀并剧烈颤抖
                boomerSwell = fuseProgress * 0.12f + fuseProgress * fuseProgress * 0.22f;
                float tremorAmp = 0.35f + fuseProgress * fuseProgress * 2.15f;
                jitterOffset = new Vector2(
                    Mathf.Sin(_elapsedTime * 76f + i * 2.3f),
                    Mathf.Cos(_elapsedTime * 63f + i * 1.7f) * 0.65f) * tremorAmp;
            }
            else if (enemy.Kind == EnemyKind.Spitter && !enemy.IsLaunched && enemy.ActionTimer > 0f && enemy.ActionTimer < 0.42f)
            {
                // 吐酸前毒囊轻微蓄气鼓胀
                float spitCharge = 1f - Mathf.Clamp(enemy.ActionTimer / 0.42f, 0f, 1f);
                spitterSwell = spitCharge * 0.11f;
            }

            if (enemy.IsChargerWindingUp)
            {
                float windupProgress = enemy.ChargerWindupProgress;
                chargerSwell = windupProgress * 0.15f;
                Vector2 side = enemy.ChargeDir.Orthogonal();
                float amp = 0.4f + windupProgress * 1.45f;
                jitterOffset = side * (Mathf.Sin(_elapsedTime * 68f + i * 2.1f) * amp);
            }

            float extraScale = 1f + enemy.JumpZ * 0.012f + boomerSwell + spitterSwell + chargerSwell;
            float sortY = enemy.Position.Y + (enemy.JumpZ > 1f ? 0.5f : 0f);
            Vector2 drawPos = enemy.Position + jitterOffset + new Vector2(0f, -enemy.JumpZ);
            int animFrame = GetEnemyAnimationFrame(enemy, asset, i);

            if (enemy.IsChargingActive)
            {
                float traveled = enemy.Position.DistanceTo(enemy.ChargeStartPos);
                for (int ghost = 1; ghost <= 3; ghost++)
                {
                    float offsetDist = ghost * 9.5f;
                    if (offsetDist > traveled)
                    {
                        break;
                    }

                    float ghostAlpha = ghost switch
                    {
                        1 => 0.42f,
                        2 => 0.24f,
                        _ => 0.12f
                    };
                    var ghostTint = new Color(1.55f, 0.36f, 0.20f, ghostAlpha);
                    _drawQueue.Add(new SpriteDrawCommand(
                        sortY - ghost * 0.1f,
                        asset,
                        drawPos - enemy.ChargeDir * offsetDist,
                        enemy.Angle,
                        enemy.Angle,
                        Recoil: 0f,
                        extraScale * (1f - ghost * 0.03f),
                        animFrame,
                        ghostTint));
                }
            }

            _drawQueue.Add(new SpriteDrawCommand(
                sortY,
                asset,
                drawPos,
                enemy.Angle,
                enemy.Angle,
                Recoil: 0f,
                extraScale,
                animFrame,
                GetEnemyTint(enemy)));
        }
    }

    private void EnqueueBoss()
    {
        if (_boss is not { IsBodyVisible: true } boss || !_cullRect.Grow(boss.Entity.Radius * 1.4f).HasPoint(boss.Entity.Position) ||
            !_library.Enemies.TryGetValue(EnemyKind.SiegeBeast, out PrerenderSpriteAsset? asset))
            return;

        EnemyEntity enemy = boss.Entity;
        const float baseScale = BossDefinition.BodyScale;
        float bodyAlpha = boss.DeathBodyAlpha;
        if (bodyAlpha <= 0.01f) return;

        float stride = enemy.IsWalking ? Mathf.Sin(enemy.WalkDistance * 0.34f) * 0.7f : 0f;
        Vector2 tremor = boss.ComputeDeathTremorOffset();
        float scale = baseScale * boss.ComputeDeathScaleMultiplier();
        Color tint = enemy.HitFlashTimer > 0f ? new Color(1.60f, 1.32f, 1.19f) : GetEnemyTint(enemy);

        if (boss.State == SiegeState.Dead)
        {
            float overheat = Mathf.SmoothStep(BossDefinition.Death.FocusEnd, BossDefinition.Death.ChainEnd, boss.DeathElapsed);
            tint = new Color(
                tint.R * Mathf.Lerp(1.0f, 1.48f, overheat),
                tint.G * Mathf.Lerp(1.0f, 0.86f, overheat),
                tint.B * Mathf.Lerp(1.0f, 0.68f, overheat),
                bodyAlpha);
        }

        Vector2 center = enemy.Position + tremor + new Vector2(0f, stride * baseScale);
        _drawQueue.Add(new SpriteDrawCommand(enemy.Position.Y, asset, center, enemy.Angle, boss.Aim,
            Recoil: 0f, scale, GetEnemyAnimationFrame(enemy, asset, 0), tint));

        float flashAlpha = boss.ComputeDeathFlashOverlay(out Color flashColor);
        if (flashAlpha > 0.01f && _library.BossFlashMask is { } flashMask)
        {
            Color overlayTint = new(flashColor.R, flashColor.G, flashColor.B, flashAlpha * bodyAlpha);
            _drawQueue.Add(new SpriteDrawCommand(enemy.Position.Y + 0.01f, flashMask, center, enemy.Angle, boss.Aim,
                Recoil: 0f, scale, GetEnemyAnimationFrame(enemy, asset, 0), overlayTint));
        }
    }

    private void EnqueueVisibleScraps()
    {
        PrerenderSpriteAsset? scrapAsset = _library.ScrapPile;
        if (scrapAsset == null)
        {
            return;
        }

        for (int i = 0; i < _scraps.Length; i++)
        {
            ScrapDropEntity scrap = _scraps[i];
            if (!scrap.Active || !_cullRect.HasPoint(scrap.Position))
            {
                continue;
            }

            float bobOffsetY = -1.1f + Mathf.Sin(_elapsedTime * 4.5f + scrap.Position.X * .1f) * .68f;
            _drawQueue.Add(new SpriteDrawCommand(
                scrap.Position.Y - 2f,
                scrapAsset,
                scrap.Position + new Vector2(0f, bobOffsetY),
                scrap.Angle,
                scrap.Angle,
                Recoil: 0f,
                ExtraScale: 1f,
                AnimFrame: 0,
                Colors.White));
        }
    }

    private void DrawGroundOverlays()
    {
        if (ShopLight > 0f)
        {
            DrawParkingLights();
            return;
        }
        DrawChargerTelegraphs();
        DrawSupportAuraLinks();
        DrawWhipCrushArcs();
    }

    private void DrawParkingLights()
    {
        if (_units.Count == 0 || !_library.Vehicles.TryGetValue(_units[0].ChassisAssetKey, out var cab) ||
            !_library.Vehicles.TryGetValue(_units[^1].ChassisAssetKey, out var tail)) return;
        var first = _units[0];
        var last = _units[^1];
        float strength = ShopLight * (.97f + .03f * Mathf.Sin(_elapsedTime * 3.3f));
        for (int side = -1; side <= 1; side += 2)
        {
            // 与 Foundry/rolling_stock.py 的车灯、后挂钩保持同一投影。
            Vector2 lamp = first.Position + Vector2.Up * first.BounceZ +
                SpriteAssetLibrary.ProjectLocal(first, cab, 2.322f, side * 1.03f, 1.232f);
            DrawBeam(lamp, 62f, 14f, .10f * strength);
            DrawBeam(lamp, 42f, 8f, .15f * strength);
            DrawBeam(lamp, 18f, 4f, .20f * strength);
            Vector2 red = last.Position + Vector2.Up * last.BounceZ +
                SpriteAssetLibrary.ProjectLocal(last, tail, -tail.HitchX, side * .72f, .78f);
            for (int i = 1; i <= 16; i++)
            {
                float falloff = 1f - i / 17f;
                DrawCircle(red, .42f * i, new Color(.94f, .20f, .05f, .046f * strength * falloff));
                DrawCircle(lamp, .32f * i, new Color(.99f, .78f, .41f, .041f * strength * falloff));
            }
        }
    }

    private void DrawBeam(Vector2 lamp, float length, float width, float alpha)
    {
        _corridorQuad[0] = lamp + Vector2.Up * 1.25f;
        _corridorQuad[1] = lamp + new Vector2(length, -width + 3f);
        _corridorQuad[2] = lamp + new Vector2(length, width + 3f);
        _corridorQuad[3] = lamp + Vector2.Down * 1.25f;
        _lampColors[0] = _lampColors[3] = new Color(.99f, .81f, .53f, alpha);
        _lampColors[1] = _lampColors[2] = new Color(.95f, .67f, .34f, 0f);
        DrawPolygon(_corridorQuad, _lampColors);
    }

    private void DrawDriftingDust()
    {
        if (_units.Count == 0) return;
        Vector2 nose = _units[0].Position;
        float width = nose.X - _units[^1].Position.X + 164f;
        // 与场景风向一致，不消耗商店抽取所用的随机序列。
        for (int i = 0; i < 54; i++)
        {
            float phase = Mathf.PosMod(i * .618034f + _elapsedTime * (.11f + .014f * (i % 5)), 1f);
            float x = 82f - Mathf.PosMod(i * 107f + _elapsedTime * (3f + i % 8), width);
            float y = Mathf.PosMod(i * 49f + _elapsedTime * (1.7f + i % 3), 85f) - 48f;
            var offset = new Vector2(x, y + 1.4f * Mathf.Sin(phase * Mathf.Tau));
            bool inLight = x > 20f && Mathf.Abs(y + 4f) < 13f;
            float alpha = ShopLight * Mathf.Sin(phase * Mathf.Pi) * (inLight ? .54f : .24f);
            DrawRect(new Rect2(nose + offset, new Vector2(i % 5 == 0 ? .61f : .33f, .31f)),
                new Color(.98f, .77f, .50f, alpha));
        }
    }

    private void DrawChargerTelegraphs()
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
                DrawChargerWindupLane(enemy);
            }
            else if (enemy.ChargeState == ChargerState.Charging)
            {
                DrawChargerActiveWake(enemy);
            }
        }
    }

    private void DrawChargerWindupLane(EnemyEntity enemy)
    {
        Vector2 start = enemy.Position;
        Vector2 end = enemy.ChargeEndPos;
        Vector2 delta = end - start;
        float length = delta.Length();
        if (length < 6f)
        {
            return;
        }

        Rect2 laneBounds = new Rect2(start, Vector2.Zero).Expand(end).Grow(48f);
        if (!_cullRect.Intersects(laneBounds))
        {
            return;
        }

        float progress = enemy.ChargerWindupProgress;
        bool isLocked = progress >= GameConfig.ChargerTrackLockRatio;
        float flashFreq = isLocked ? 38f : 18f;
        float pulse = 0.5f + 0.5f * Mathf.Sin(_elapsedTime * flashFreq);

        Vector2 dir = delta / length;
        Vector2 side = dir.Orthogonal();
        float halfWidth = enemy.Radius + 4.5f;

        // 1. 地面直线冲锋警戒底带
        Color baseFill = isLocked
            ? new Color(1f, 0.16f, 0.12f, 0.15f + progress * 0.18f + pulse * 0.06f)
            : new Color(1f, 0.48f, 0.14f, 0.10f + progress * 0.12f);
        FillCorridorQuad(start, end, side * halfWidth, baseFill);

        // 2. 随蓄力进度由起点向终点推进的充能警戒条，抵达终点瞬间触发冲锋
        float fillLength = length * progress;
        if (fillLength > 2f)
        {
            Vector2 fillTip = start + dir * fillLength;
            Color fillColor = isLocked
                ? new Color(1f, 0.24f, 0.12f, 0.18f + progress * 0.24f)
                : new Color(1f, 0.62f, 0.18f, 0.14f + progress * 0.16f);
            FillCorridorQuad(start, fillTip, side * (halfWidth * 0.88f), fillColor);

            Color waveColor = progress > 0.78f
                ? new Color(1f, 0.96f, 0.78f, 0.95f)
                : new Color(1f, 0.78f, 0.34f, 0.86f);
            DrawLine(fillTip - side * halfWidth, fillTip + side * halfWidth, waveColor, 2.8f);
        }

        // 3. 两侧深色描边 + 高对比度警戒导轨与终点封口线
        var railShadow = new Color(0.08f, 0.03f, 0.03f, 0.58f);
        Color railColor = progress > 0.80f && pulse > 0.5f
            ? new Color(1f, 0.94f, 0.72f, 0.96f)
            : isLocked
                ? new Color(1f, 0.28f, 0.18f, 0.72f + pulse * 0.24f)
                : new Color(1f, 0.68f, 0.24f, 0.68f + pulse * 0.20f);

        Vector2 leftStart = start - side * halfWidth;
        Vector2 leftEnd = end - side * halfWidth;
        Vector2 rightStart = start + side * halfWidth;
        Vector2 rightEnd = end + side * halfWidth;

        DrawLine(leftStart, leftEnd, railShadow, 3.4f);
        DrawLine(rightStart, rightEnd, railShadow, 3.4f);
        DrawLine(leftStart, leftEnd, railColor, 1.8f);
        DrawLine(rightStart, rightEnd, railColor, 1.8f);

        DrawLine(leftEnd, rightEnd, railShadow, 3.4f);
        DrawLine(leftEnd, rightEnd, railColor, 2.0f);

        // 4. 沿冲锋方向滚动的前向箭头 (>>>) 强化直线运动意图
        const float chevronSpacing = 38f;
        float scrollOffset = (_elapsedTime * (isLocked ? 120f : 72f)) % chevronSpacing;
        Color chevronColor = isLocked
            ? new Color(1f, 0.88f, 0.56f, 0.62f + pulse * 0.30f)
            : new Color(1f, 0.76f, 0.36f, 0.55f);

        for (float dist = scrollOffset + 12f; dist < length - 8f; dist += chevronSpacing)
        {
            Vector2 center = start + dir * dist;
            Vector2 tip = center + dir * 6.5f;
            Vector2 wingL = center - dir * 3.5f - side * (halfWidth * 0.55f);
            Vector2 wingR = center - dir * 3.5f + side * (halfWidth * 0.55f);
            DrawLine(wingL, tip, chevronColor, 1.8f);
            DrawLine(wingR, tip, chevronColor, 1.8f);
        }

        // 5. 脚下蓄力收束环
        float outerRadius = enemy.Radius + 7.5f;
        float innerRadius = Mathf.Lerp(enemy.Radius + 16f, enemy.Radius * 0.45f, progress);
        DrawArc(start, outerRadius, 0f, Mathf.Tau, 24, railColor, 2.0f);
        DrawArc(start, innerRadius, 0f, Mathf.Tau, 24, new Color(1f, 0.90f, 0.48f, 0.82f), 1.7f);
    }

    private void DrawChargerActiveWake(EnemyEntity enemy)
    {
        Vector2 wakeStart = enemy.ChargeStartPos;
        Vector2 currPos = enemy.Position;
        Vector2 endPos = enemy.ChargeEndPos;

        Rect2 wakeBounds = new Rect2(wakeStart, Vector2.Zero).Expand(endPos).Grow(40f);
        if (!_cullRect.Intersects(wakeBounds))
        {
            return;
        }

        Vector2 dir = enemy.ChargeDir.LengthSquared() > 0.01f ? enemy.ChargeDir.Normalized() : Vector2.Right;
        Vector2 side = dir.Orthogonal();
        float halfWidth = enemy.Radius + 3.5f;

        // 冲锋经过后的炽热余迹
        if (wakeStart.DistanceSquaredTo(currPos) > 16f)
        {
            FillCorridorQuad(wakeStart, currPos, side * (halfWidth * 0.72f), new Color(1f, 0.30f, 0.14f, 0.16f));
            DrawLine(wakeStart, currPos, new Color(1f, 0.62f, 0.24f, 0.36f), 2.4f);
        }

        // 前方剩余冲锋路径的淡红引导线，让玩家持续掌握其终点
        if (currPos.DistanceSquaredTo(endPos) > 16f)
        {
            FillCorridorQuad(currPos, endPos, side * (halfWidth * 0.86f), new Color(1f, 0.20f, 0.14f, 0.11f));
            DrawLine(currPos - side * halfWidth, endPos - side * halfWidth, new Color(1f, 0.34f, 0.20f, 0.48f), 1.4f);
            DrawLine(currPos + side * halfWidth, endPos + side * halfWidth, new Color(1f, 0.34f, 0.20f, 0.48f), 1.4f);
        }
    }

    private void FillCorridorQuad(Vector2 start, Vector2 end, Vector2 halfSideVec, Color color)
    {
        _corridorQuad[0] = start - halfSideVec;
        _corridorQuad[1] = end - halfSideVec;
        _corridorQuad[2] = end + halfSideVec;
        _corridorQuad[3] = start + halfSideVec;
        DrawColoredPolygon(_corridorQuad, color);
    }

    private void DrawSupportAuraLinks()
    {
        Color mintGlow = Color.FromHtml("#42F5B8");
        mintGlow.A = 0.52f;
        Color powerGold = Color.FromHtml("#FFD447");
        powerGold.A = 0.56f;

        for (int i = 0; i < _units.Count; i++)
        {
            ConvoyUnit unit = _units[i];
            if (!unit.IsAlive)
            {
                continue;
            }

            bool hasSupportAura = unit.LocalAuraFireRateBonus > 0f || unit.LocalAuraHealPerSec > 0f;
            bool hasPowerConduit = unit.HasActiveGenerator && unit.IsPowerLinked;
            if (!hasSupportAura && !hasPowerConduit)
            {
                continue;
            }

            Color beamColor = hasSupportAura ? mintGlow : powerGold;
            Color coreColor = hasSupportAura
                ? new Color(0.85f, 1f, 0.95f, 0.78f)
                : new Color(1f, 0.96f, 0.74f, 0.85f);

            for (int stepDir = -1; stepDir <= 1; stepDir += 2)
            {
                ConvoyUnit? neighbor = ConvoyController.FindAdjacentAlive(_units, i, stepDir);
                if (neighbor == null)
                {
                    continue;
                }

                DrawLine(unit.Position, neighbor.Position, beamColor, 3.2f);
                DrawLine(unit.Position, neighbor.Position, coreColor, 1.2f);

                float pulseT = (_elapsedTime * (hasPowerConduit ? 2.6f : 1.9f)) % 1f;
                Vector2 pulsePos = unit.Position.Lerp(neighbor.Position, pulseT);
                DrawRect(new Rect2(pulsePos - new Vector2(2f, 2f), new Vector2(4f, 4f)), new Color(1f, 1f, 1f, 0.96f));
            }
        }
    }

    private void DrawWhipCrushArcs()
    {
        for (int i = 0; i < _units.Count; i++)
        {
            ConvoyUnit unit = _units[i];
            if (!unit.IsAlive || !unit.IsWhipSpecialist || !unit.IsWhipCrushing)
            {
                continue;
            }

            float radius = unit.CollisionRadius + 14f + (unit.DisplayTier - 1) * 4f;
            float spinAngle = _elapsedTime * 18f;

            DrawCircle(unit.Position, radius, new Color(1f, 0.48f, 0.16f, 0.12f));
            DrawArc(unit.Position, radius, 0f, Mathf.Tau, 28, new Color(1f, 0.68f, 0.24f, 0.72f), 2.2f);

            for (int tooth = 0; tooth < 8; tooth++)
            {
                float toothAngle = spinAngle + tooth * (Mathf.Tau / 8f);
                Vector2 inner = unit.Position + Vector2.FromAngle(toothAngle) * (radius - 4f);
                Vector2 outer = unit.Position + Vector2.FromAngle(toothAngle + 0.14f) * (radius + 4f);
                DrawLine(inner, outer, new Color(1f, 0.86f, 0.48f, 0.88f), 2.0f);
            }
        }
    }

    private void DrawShadows()
    {
        for (int i = 0; i < _enemies.Length; i++)
        {
            EnemyEntity enemy = _enemies[i];
            if (enemy.Kind == EnemyKind.SiegeBeast)
            {
                continue;
            }
            if (!enemy.Active ||
                !_cullRect.HasPoint(enemy.Position) ||
                !_library.Enemies.TryGetValue(enemy.Kind, out PrerenderSpriteAsset? asset))
            {
                continue;
            }

            Vector2 shadowPos = enemy.Position
                + SunShadowOffset * 0.72f
                + new Vector2(enemy.JumpZ * 0.18f, enemy.JumpZ * 0.12f);
            float shadowScale = Mathf.Max(0.45f, 1f - enemy.JumpZ * 0.015f);

            DrawSprite(asset, shadowPos, enemy.Angle, enemy.Angle, 0f, shadowScale, GetEnemyAnimationFrame(enemy, asset, i), ShadowColor);
        }

        if (_boss is { IsBodyVisible: true } boss &&
            _cullRect.Grow(boss.Entity.Radius * 1.4f).HasPoint(boss.Entity.Position) &&
            _library.Enemies.TryGetValue(EnemyKind.SiegeBeast, out PrerenderSpriteAsset? bossAsset))
        {
            float shadowAlpha = boss.DeathBodyAlpha;
            if (shadowAlpha > 0.01f)
            {
                float bossScale = BossDefinition.BodyScale * boss.ComputeDeathScaleMultiplier();
                Vector2 shadowPos = boss.Entity.Position
                    + boss.ComputeDeathTremorOffset() * 0.45f
                    + SunShadowOffset * (0.72f * bossScale);
                Color bossShadow = new(ShadowColor.R, ShadowColor.G, ShadowColor.B, ShadowColor.A * shadowAlpha);
                DrawSprite(bossAsset, shadowPos, boss.Entity.Angle, boss.Aim, 0f, bossScale, GetEnemyAnimationFrame(boss.Entity, bossAsset, 0), bossShadow);
            }
        }

        for (int i = 0; i < _units.Count; i++)
        {
            ConvoyUnit unit = _units[i];
            if (!unit.IsAlive || !_library.Vehicles.TryGetValue(unit.ChassisAssetKey, out PrerenderSpriteAsset? asset))
            {
                continue;
            }

            DrawModularConvoyUnit(unit, asset, unit.Position + SunShadowOffset * unit.VisualScale, ShadowColor, isShadowPass: true);
        }
    }

    private Vector2 HitchPin(ConvoyUnit unit, float side)
    {
        if (!_library.Vehicles.TryGetValue(unit.ChassisAssetKey, out var hull)) return unit.Position;
        return unit.Position + Vector2.Up * unit.BounceZ +
            SpriteAssetLibrary.ProjectLocal(unit, hull, side * hull.HitchX, 0f, hull.HitchZ);
    }

    private void DrawRigidHitchCouplers()
    {
        if (_units.Count < 2)
        {
            return;
        }

        var darkMetal = new Color(0.11f, 0.12f, 0.14f, 0.98f);
        var gunMetal = new Color(0.32f, 0.29f, 0.27f, 0.98f);
        var brightSteel = new Color(0.68f, 0.63f, 0.54f, 0.94f);
        var brassPin = new Color(0.92f, 0.76f, 0.34f, 0.98f);
        Vector2 shadowOffset = SunShadowOffset * 0.55f + new Vector2(0f, 3f);

        ConvoyUnit? prevAlive = null;
        for (int i = 0; i < _units.Count; i++)
        {
            ConvoyUnit currUnit = _units[i];
            if (!currUnit.IsAlive)
            {
                continue;
            }

            if (prevAlive == null)
            {
                prevAlive = currUnit;
                continue;
            }

            Vector2 rearPos = HitchPin(prevAlive, -1f);
            Vector2 frontPos = HitchPin(currUnit, 1f);
            Vector2 span = frontPos - rearPos;
            Vector2 dir = span.Length() > 0.5f ? span.Normalized() : -Vector2.FromAngle(prevAlive.Angle);
            Vector2 perp = dir.Orthogonal();

            // 战斗远景加粗的车钩在整备特写里会遮住套筒。保持两端销轴坐标不变。
            float detail = 1f - .46f * ShopLight;
            float gaugeScale = (0.95f + (currUnit.DisplayTier - 1) * 0.14f) * detail;
            float sideSeparation = 2.1f * gaugeScale;

            DrawLine(rearPos + shadowOffset, frontPos + shadowOffset, ShadowColor, 5.4f * gaugeScale);

            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 railStart = rearPos + perp * (side * sideSeparation * 0.80f);
                Vector2 railEnd = frontPos + perp * (side * sideSeparation * 1.05f);
                DrawLine(railStart, railEnd, darkMetal, 2.6f * gaugeScale);
                DrawLine(railStart, railEnd, gunMetal, 1.4f * gaugeScale);
            }

            DrawLine(rearPos, frontPos, darkMetal, 2.4f * gaugeScale);
            DrawLine(rearPos + new Vector2(0f, -0.5f), frontPos + new Vector2(0f, -0.5f), brightSteel, 1.2f * gaugeScale);

            Vector2 sleeve = (rearPos + frontPos) * .5f;
            DrawLine(sleeve - dir * (1.9f * detail), sleeve + dir * (1.9f * detail), darkMetal, 6.7f * gaugeScale);
            DrawLine(sleeve - dir * (1.6f * detail), sleeve + dir * (1.6f * detail), new Color("89513a"), 5.5f * gaugeScale);
            DrawLine(sleeve - perp * (2.6f * detail), sleeve + perp * (2.6f * detail), brightSteel, detail);
            DrawCircle(rearPos, 3.6f * gaugeScale, darkMetal);
            DrawCircle(rearPos, 2.4f * gaugeScale, brightSteel);
            DrawCircle(frontPos, 3.2f * gaugeScale, darkMetal);
            DrawCircle(frontPos, 1.4f * gaugeScale, brassPin);

            if (currUnit.IsWhipCrushing || _nitroActive)
            {
                float heatPulse = 0.5f + 0.5f * Mathf.Sin(_elapsedTime * 28f + i * 1.9f);
                DrawCircle(rearPos, 3.0f + heatPulse * 1.8f, new Color(1f, 0.72f, 0.24f, 0.26f + heatPulse * 0.24f));
            }

            prevAlive = currUnit;
        }
    }

    private void DrawModularConvoyUnit(
        ConvoyUnit unit, PrerenderSpriteAsset chassisAsset, Vector2 position, Color tint, bool isShadowPass = false)
    {
        int bodyDirIndex = chassisAsset.AngleToDirIndex(unit.Angle);
        float body = chassisAsset.DirIndexToAngle(bodyDirIndex);
        int tier = unit.Hull?.Tier ?? unit.DisplayTier;
        DrawChassisSprite(chassisAsset, position, bodyDirIndex, unit.VisualScale, 0, tint, unit.VisualSlipAngle, tier);

        if (unit.IsMainTractor)
        {
            DrawAttachment(unit, chassisAsset, -1, position, tint, isShadowPass);
            return;
        }
        if (unit.Hull == null) return;
        _socketSortBuffer.Clear();
        var sockets = unit.Hull.Def.Sockets;
        for (int i = 0; i < sockets.Length; i++)
        {
            var socket = sockets[i];
            float depth = chassisAsset.ComputeSocketDepthY(socket.LocalX, socket.LocalY, body + unit.VisualSlipAngle);
            _socketSortBuffer.Add(new SocketDrawEntry(depth, i, socket, unit.MountedModules[i]));
        }
        if (_socketSortBuffer.Count > 1)
            _socketSortBuffer.Sort((a, b) => a.DepthY.CompareTo(b.DepthY));
        foreach (var entry in _socketSortBuffer)
        {
            if (entry.Module != null)
            {
                DrawAttachment(unit, chassisAsset, entry.SocketIndex, position, tint, isShadowPass);
                continue;
            }
            if (isShadowPass) continue;
            var s = entry.Socket;
            var center = position + SpriteAssetLibrary.ProjectLocal(unit, chassisAsset, s.LocalX, s.LocalY, s.LocalZ);
            var ink = new Color("b69869");
            DrawLine(center - Vector2.Right * 1.8f, center + Vector2.Right * 1.8f, ink, .85f);
            DrawLine(center - Vector2.Up * 1.5f, center + Vector2.Up * 1.5f, ink, .85f);
        }
    }

    private void DrawAttachment(ConvoyUnit unit, PrerenderSpriteAsset hull, int index, Vector2 position, Color tint, bool shadow)
    {
        if (_library.ResolveMount(unit, hull, index) is not { } pose) return;
        var asset = pose.Asset;
        Vector2 size = asset.ComputeTurretDrawSize(pose.Scale);
        Vector2 center = position + pose.Offset;
        Rect2 source = asset.GetTurretSrcRect(pose.Direction, pose.Tier);
        if (shadow)
        {
            center += SunShadowOffset * pose.Scale;
        }
        else
        {
            // 局部遮光连接转座与甲板，不把炮口阴影染到远处路面。
            DrawTextureRectRegion(asset.TurretTexture!, new Rect2(center + new Vector2(-1.1f, 1.45f) - size * .5f, size),
                source, new Color(.08f, .06f, .10f, .32f));
        }
        DrawTextureRectRegion(asset.TurretTexture!, new Rect2(center - size * .5f, size), source, tint);
    }

    private void DrawChassisSprite(
        PrerenderSpriteAsset asset,
        Vector2 position,
        int bodyDirIndex,
        float extraScale,
        int animFrame,
        Color tint,
        float visualSlipAngle = 0f,
        int tier = 1)
    {
        Vector2 chassisDrawSize = new Vector2(asset.ChassisFrameW, asset.ChassisFrameH) * (asset.WorldScale * extraScale);
        var chassisDestRect = new Rect2(position - chassisDrawSize * 0.5f, chassisDrawSize);
        bool rotateChassis = Mathf.Abs(visualSlipAngle) > 0.0001f;
        if (rotateChassis)
        {
            DrawSetTransform(position, visualSlipAngle, Vector2.One);
            chassisDestRect.Position = -chassisDrawSize * 0.5f;
        }

        DrawTextureRectRegion(
            asset.ChassisTexture,
            chassisDestRect,
            asset.GetChassisSrcRect(bodyDirIndex, animFrame, tier),
            tint);

        if (rotateChassis)
        {
            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }
    }

    private void DrawSprite(
        PrerenderSpriteAsset asset,
        Vector2 position,
        float bodyAngle,
        float turretAngle,
        float recoilPx,
        float extraScale,
        int animFrame,
        Color tint,
        float visualSlipAngle = 0f)
    {
        int bodyDirIndex = asset.AngleToDirIndex(bodyAngle);
        DrawChassisSprite(asset, position, bodyDirIndex, extraScale, animFrame, tint, visualSlipAngle);

        if (!asset.HasTurret || asset.TurretTexture == null)
        {
            return;
        }

        float snappedBodyAngle = asset.DirIndexToAngle(bodyDirIndex) + visualSlipAngle;
        Vector2 turretOffset = asset.ComputeTurretOffset(snappedBodyAngle, turretAngle, recoilPx, extraScale);
        Vector2 turretDrawSize = asset.ComputeTurretDrawSize(extraScale);
        var turretDestRect = new Rect2(position + turretOffset - turretDrawSize * 0.5f, turretDrawSize);
        int turretDirIndex = asset.AngleToDirIndex(turretAngle);

        DrawTextureRectRegion(
            asset.TurretTexture,
            turretDestRect,
            asset.GetTurretSrcRect(turretDirIndex),
            tint);
    }

    private int GetEnemyAnimationFrame(EnemyEntity enemy, PrerenderSpriteAsset asset, int slotIndex)
    {
        if (asset.AnimFrames <= 1)
        {
            return 0;
        }

        if (asset.WalkCycleDistance <= 0f)
        {
            return Mathf.FloorToInt(_elapsedTime * 8f + slotIndex * 0.37f) % asset.AnimFrames;
        }

        if (!enemy.IsWalking || enemy.IsLaunched)
        {
            return 0;
        }

        // 用黄金比例偏移步态相位，避免同屏大群僵尸同步踏步。
        double cyclePhase = (enemy.WalkDistance / asset.WalkCycleDistance + slotIndex * 0.61803398875) % 1.0;
        return 1 + (int)(cyclePhase * (asset.AnimFrames - 1));
    }

    private Color GetUnitTint(ConvoyUnit unit)
    {
        if (ShopLight > 0f)
        {
            float glow = unit.MergeGlowTimer;
            return new Color(1.04f + glow * .44f, 1f + glow * .22f, .94f - glow * .12f);
        }
        if (unit.HitFlashTimer > 0f)
        {
            return new Color(2.1f, 1.5f, 1.5f, 1f);
        }

        if (unit.MergeGlowTimer > 0f)
        {
            float goldGlow = 1.4f + 0.5f * Mathf.Sin(_elapsedTime * 28f);
            return new Color(goldGlow, goldGlow * 0.92f, 0.55f, 1f);
        }

        if (unit.InvulnTimer > 0f && Mathf.Sin(_elapsedTime * 30f) > 0f)
        {
            return new Color(1.30f, 1.30f, 1.10f, 1f);
        }

        return Colors.White;
    }

    private Color GetEnemyTint(EnemyEntity enemy)
    {
        if (enemy.HitFlashTimer > 0f)
        {
            return new Color(2.2f, 2.2f, 2.2f, 1f);
        }

        if (enemy.Kind == EnemyKind.Boomer && enemy.IsPrimed)
        {
            float fuseDuration = enemy.Spec.SpecialCooldown > 0.05f ? enemy.Spec.SpecialCooldown : 0.58f;
            float fuseProgress = 1f - Mathf.Clamp(enemy.FuseTimer / fuseDuration, 0f, 1f);
            float pulse = 0.5f + 0.5f * Mathf.Sin(_elapsedTime * (28f + fuseProgress * 36f));
            // 随燃料罐临近爆裂逐级升温：暗橙赤热 -> 熔金 -> 白热闪爆
            if (fuseProgress > 0.74f)
            {
                float hot = (fuseProgress - 0.74f) / 0.26f;
                return new Color(
                    2.1f + hot * 0.85f + pulse * 0.35f,
                    1.35f + hot * 1.15f + pulse * 0.35f,
                    0.75f + hot * 1.30f + pulse * 0.30f,
                    1f);
            }

            return new Color(
                1.45f + fuseProgress * 0.65f + pulse * 0.45f,
                0.78f + fuseProgress * 0.35f + pulse * 0.32f,
                0.42f + pulse * 0.24f,
                1f);
        }

        if (enemy.Kind == EnemyKind.Spitter && !enemy.IsLaunched && enemy.ActionTimer > 0f && enemy.ActionTimer < 0.42f)
        {
            float spitCharge = 1f - Mathf.Clamp(enemy.ActionTimer / 0.42f, 0f, 1f);
            return new Color(
                1.0f + spitCharge * 0.24f,
                1.0f + spitCharge * 0.68f,
                1.0f - spitCharge * 0.22f,
                1f);
        }

        if (enemy.IsChargerWindingUp)
        {
            float progress = enemy.ChargerWindupProgress;
            float pulse = 0.5f + 0.5f * Mathf.Sin(_elapsedTime * 44f);
            float boost = 0.35f + progress * 0.75f + pulse * 0.45f;
            return new Color(1.25f + boost, 0.80f + progress * 0.35f, 0.58f + pulse * 0.25f, 1f);
        }

        if (enemy.IsChargingActive)
        {
            return new Color(1.48f, 0.96f, 0.78f, 1f);
        }

        if (enemy.Kind == EnemyKind.Charger && enemy.ChargeState == ChargerState.Recovering && enemy.ChargeHitWall)
        {
            return new Color(0.84f, 0.80f, 0.88f, 1f);
        }

        if (enemy.BurnTimer > 0f)
        {
            return new Color(1.45f, 0.80f, 0.48f, 1f);
        }

        if (enemy.SlowTimer > 0f)
        {
            return new Color(0.65f, 0.95f, 1.25f, 1f);
        }

        return Colors.White;
    }
}
