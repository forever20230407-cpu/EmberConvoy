using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Combat;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Enemies;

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
        Color Tint);

    private static readonly Vector2 SunShadowOffset = new(3.5f, 4.5f);
    private static readonly Color ShadowColor = new(0.06f, 0.04f, 0.03f, 0.36f);

    private SpriteAssetLibrary _library = null!;
    private IReadOnlyList<ConvoyUnit> _units = Array.Empty<ConvoyUnit>();
    private EnemyEntity[] _enemies = Array.Empty<EnemyEntity>();
    private ScrapDropEntity[] _scraps = Array.Empty<ScrapDropEntity>();
    private AcidPoolEntity[] _acidPools = Array.Empty<AcidPoolEntity>();
    private readonly List<SpriteDrawCommand> _drawQueue = new(384);

    private Rect2 _cullRect;
    private float _elapsedTime;
    private bool _nitroActive;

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
        AcidPoolEntity[] acidPools,
        Vector2 cameraCenter,
        float zoomScalar,
        float elapsedTime,
        bool nitroActive)
    {
        _units = units;
        _enemies = enemies;
        _scraps = scraps;
        _acidPools = acidPools;
        _elapsedTime = elapsedTime;
        _nitroActive = nitroActive;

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
            DrawSprite(
                cmd.Asset,
                cmd.Position,
                cmd.BodyAngle,
                cmd.TurretAngle,
                cmd.Recoil,
                cmd.ExtraScale,
                cmd.AnimFrame,
                cmd.Tint);
        }
    }

    private void BuildSortedQueue()
    {
        _drawQueue.Clear();
        EnqueueConvoyUnits();
        EnqueueVisibleEnemies();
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
            if (!unit.IsAlive || !_library.Vehicles.TryGetValue(unit.Spec.AssetKey, out PrerenderSpriteAsset? asset))
            {
                continue;
            }

            float extraScale = unit.IsMainTractor ? 1.12f : 1f;
            Vector2 drawPos = unit.Position + new Vector2(0f, -unit.BounceZ);
            _drawQueue.Add(new SpriteDrawCommand(
                unit.Position.Y,
                asset,
                drawPos,
                unit.Angle,
                unit.TurretAngle,
                unit.TurretRecoil,
                extraScale,
                AnimFrame: 0,
                GetUnitTint(unit)));
        }
    }

    private void EnqueueVisibleEnemies()
    {
        for (int i = 0; i < _enemies.Length; i++)
        {
            EnemyEntity enemy = _enemies[i];
            if (!enemy.Active ||
                !_cullRect.HasPoint(enemy.Position) ||
                !_library.Enemies.TryGetValue(enemy.Kind, out PrerenderSpriteAsset? asset))
            {
                continue;
            }

            float boomerSwell = 0f;
            if (enemy.Kind == EnemyKind.Boomer && enemy.IsPrimed)
            {
                float fuseProgress = 1f - Mathf.Clamp(enemy.FuseTimer / 0.58f, 0f, 1f);
                boomerSwell = fuseProgress * 0.24f;
            }

            float extraScale = 1f + enemy.JumpZ * 0.012f + boomerSwell;
            float sortY = enemy.Position.Y + (enemy.JumpZ > 1f ? 0.5f : 0f);
            Vector2 drawPos = enemy.Position + new Vector2(0f, -enemy.JumpZ);
            int animFrame = GetEnemyAnimationFrame(enemy, asset, i);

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

            float bobOffsetY = -1.5f + Mathf.Sin(_elapsedTime * 7f + scrap.Position.X * 0.1f) * 1.4f;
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
        DrawAcidPools();
        DrawPrimedBoomerWarnings();
        DrawSupportAuraLinks();
        DrawWhipCrushArcs();
    }

    private void DrawAcidPools()
    {
        for (int i = 0; i < _acidPools.Length; i++)
        {
            AcidPoolEntity pool = _acidPools[i];
            if (!pool.Active || !_cullRect.HasPoint(pool.Position))
            {
                continue;
            }

            float fadeOut = Mathf.Clamp(pool.Duration - pool.Age, 0f, 1f);
            float fadeIn = Mathf.Clamp(pool.Age / 0.18f, 0f, 1f);
            float alpha = fadeOut * fadeIn;
            float pulsingRadius = pool.Radius * (1f + 0.04f * Mathf.Sin(_elapsedTime * 4.5f + pool.Seed));

            DrawCircle(pool.Position, pulsingRadius, new Color(0.24f, 0.56f, 0.10f, 0.34f * alpha));
            DrawCircle(pool.Position, pulsingRadius * 0.72f, new Color(0.46f, 0.92f, 0.16f, 0.28f * alpha));
            DrawArc(pool.Position, pulsingRadius, 0f, Mathf.Tau, 28, new Color(0.62f, 1f, 0.26f, 0.56f * alpha), 2.0f);
        }
    }

    private void DrawPrimedBoomerWarnings()
    {
        for (int i = 0; i < _enemies.Length; i++)
        {
            EnemyEntity enemy = _enemies[i];
            if (!enemy.Active || enemy.Kind != EnemyKind.Boomer || !enemy.IsPrimed)
            {
                continue;
            }

            float fuseRatio = Mathf.Clamp(enemy.FuseTimer / 0.58f, 0f, 1f);
            float pulse = 0.5f + 0.5f * Mathf.Sin(_elapsedTime * 36f);
            float radius = enemy.Spec.SpecialRadius;

            DrawCircle(enemy.Position, radius, new Color(1f, 0.24f, 0.12f, 0.09f + (1f - fuseRatio) * 0.14f));
            DrawArc(enemy.Position, radius, 0f, Mathf.Tau, 36, new Color(1f, 0.36f, 0.14f, 0.55f + pulse * 0.35f), 2.5f);
            DrawArc(enemy.Position, Mathf.Max(8f, radius * fuseRatio), 0f, Mathf.Tau, 28, new Color(1f, 0.86f, 0.32f, 0.85f), 2.0f);
        }
    }

    private void DrawSupportAuraLinks()
    {
        Color mintGlow = Color.FromHtml("#42F5B8");
        mintGlow.A = 0.52f;

        for (int i = 0; i < _units.Count; i++)
        {
            ConvoyUnit unit = _units[i];
            if (!unit.IsAlive || unit.Spec.AuraFireRateBonus <= 0f)
            {
                continue;
            }

            for (int stepDir = -1; stepDir <= 1; stepDir += 2)
            {
                ConvoyUnit? neighbor = ConvoyController.FindAdjacentAlive(_units, i, stepDir);
                if (neighbor == null)
                {
                    continue;
                }

                DrawLine(unit.Position, neighbor.Position, mintGlow, 3.2f);
                DrawLine(unit.Position, neighbor.Position, new Color(0.85f, 1f, 0.95f, 0.78f), 1.2f);

                float pulseT = (_elapsedTime * 1.9f) % 1f;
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
            if (!unit.IsAlive || !unit.Spec.IsWhipSpecialist || !unit.IsWhipCrushing)
            {
                continue;
            }

            float radius = unit.Spec.CollisionRadius + 14f + (unit.Tier - 1) * 4f;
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

            DrawSprite(asset, shadowPos, enemy.Angle, enemy.Angle, 0f, shadowScale, 0, ShadowColor);
        }

        for (int i = 0; i < _units.Count; i++)
        {
            ConvoyUnit unit = _units[i];
            if (!unit.IsAlive || !_library.Vehicles.TryGetValue(unit.Spec.AssetKey, out PrerenderSpriteAsset? asset))
            {
                continue;
            }

            float scale = unit.IsMainTractor ? 1.12f : 1f;
            DrawSprite(asset, unit.Position + SunShadowOffset * scale, unit.Angle, unit.TurretAngle, 0f, scale, 0, ShadowColor);
        }
    }

    private void DrawRigidHitchCouplers()
    {
        if (_units.Count < 2)
        {
            return;
        }

        var darkMetal = new Color(0.11f, 0.12f, 0.14f, 0.98f);
        var gunMetal = new Color(0.28f, 0.31f, 0.37f, 0.98f);
        var brightSteel = new Color(0.66f, 0.72f, 0.80f, 0.94f);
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

            Vector2 rearPos = prevAlive.GetRearHitchWorldPos() + new Vector2(0f, -prevAlive.BounceZ - 3.2f);
            Vector2 frontPos = currUnit.GetFrontHitchWorldPos() + new Vector2(0f, -currUnit.BounceZ - 3.2f);
            Vector2 span = frontPos - rearPos;
            Vector2 dir = span.Length() > 0.5f ? span.Normalized() : -Vector2.FromAngle(prevAlive.Angle);
            Vector2 perp = dir.Orthogonal();

            float gaugeScale = 0.95f + (currUnit.Tier - 1) * 0.14f;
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

    private void DrawSprite(
        PrerenderSpriteAsset asset,
        Vector2 position,
        float bodyAngle,
        float turretAngle,
        float recoilPx,
        float extraScale,
        int animFrame,
        Color tint)
    {
        int bodyDirIndex = asset.AngleToDirIndex(bodyAngle);
        Vector2 chassisDrawSize = new Vector2(asset.ChassisFrameW, asset.ChassisFrameH) * (asset.WorldScale * extraScale);
        var chassisDestRect = new Rect2(position - chassisDrawSize * 0.5f, chassisDrawSize);

        DrawTextureRectRegion(
            asset.ChassisTexture,
            chassisDestRect,
            asset.GetChassisSrcRect(bodyDirIndex, animFrame),
            tint);

        if (!asset.HasTurret || asset.TurretTexture == null)
        {
            return;
        }

        float snappedBodyAngle = asset.DirIndexToAngle(bodyDirIndex);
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
            float pulse = 0.5f + 0.5f * Mathf.Sin(_elapsedTime * 42f);
            return new Color(1.6f + pulse * 0.9f, 0.72f + pulse * 0.55f, 0.45f + pulse * 0.4f, 1f);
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
