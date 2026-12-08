using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Combat;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Enemies;

namespace ConvoyArena.Rendering;

/// <summary>
/// Pure 3D Pre-rendered Multi-Direction Pixel-Art World Renderer:
/// - Ground tactical overlays (Support aura tethers, Saw whip-crush blade rings, Acid pools, Boomer warning rings)
/// - Unified directional drop shadows
/// - Rigid articulated steel drawbar hitch couplers between tractor & trailer carriages
/// - Y-sorted single-pass draw queue for Scrap drops, Zombies (with 7-frame walk animation), and Convoy units (chassis + decoupled turret)
/// </summary>
public partial class ConvoyWorldRenderer : Node2D
{
    private struct DrawCmd
    {
        public float SortY;
        public PrerenderSpriteAsset Asset;
        public Vector2 DrawPos;
        public float BodyAngle;
        public float TurretAngle;
        public float TurretRecoil;
        public float ExtraScale;
        public int AnimFrame;
        public Color Tint;
    }

    private static readonly Vector2 SunShadowOffset = new(3.5f, 4.5f);
    private static readonly Color ShadowColor = new(0.06f, 0.04f, 0.03f, 0.36f);

    private SpriteAssetLibrary _lib = null!;

    private IReadOnlyList<ConvoyUnit> _units = Array.Empty<ConvoyUnit>();
    private EnemyEntity[] _enemies = Array.Empty<EnemyEntity>();
    private ScrapDropEntity[] _scraps = Array.Empty<ScrapDropEntity>();
    private AcidPoolEntity[] _acidPools = Array.Empty<AcidPoolEntity>();

    private readonly List<DrawCmd> _drawQueue = new(384);
    private Rect2 _cullRect;
    private float _time;
    private bool _nitroActive;

    public void Initialize(SpriteAssetLibrary lib)
    {
        _lib = lib;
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
        float time,
        bool nitroActive)
    {
        _units = units;
        _enemies = enemies;
        _scraps = scraps;
        _acidPools = acidPools;
        _time = time;
        _nitroActive = nitroActive;

        Vector2 vp = GetViewportRect().Size;
        float invZ = 1f / Mathf.Max(0.25f, zoomScalar);
        Vector2 half = vp * 0.5f * invZ + new Vector2(180f, 180f);
        _cullRect = new Rect2(cameraCenter - half, half * 2f);

        BuildSortedQueue();
        QueueRedraw();
    }

    private void BuildSortedQueue()
    {
        _drawQueue.Clear();

        // 1. Convoy units
        for (int i = 0; i < _units.Count; i++)
        {
            var u = _units[i];
            if (!u.IsAlive) continue;
            if (!_lib.Vehicles.TryGetValue(u.Spec.AssetKey, out var asset)) continue;

            _drawQueue.Add(new DrawCmd
            {
                SortY = u.Position.Y,
                Asset = asset,
                DrawPos = u.Position + new Vector2(0f, -u.BounceZ),
                BodyAngle = u.Angle,
                TurretAngle = u.TurretAngle,
                TurretRecoil = u.TurretRecoil,
                ExtraScale = u.IsMainTractor ? 1.12f : 1.0f,
                AnimFrame = 0,
                Tint = ComputeUnitTint(u)
            });
        }

        // 2. Zombies
        for (int i = 0; i < _enemies.Length; i++)
        {
            var e = _enemies[i];
            if (!e.Active || !_cullRect.HasPoint(e.Position)) continue;
            if (!_lib.Enemies.TryGetValue(e.Kind, out var asset)) continue;

            float extraScale = 1f + e.JumpZ * 0.012f;
            if (e.Kind == EnemyKind.Boomer && e.IsPrimed)
            {
                float fuseFrac = 1f - Mathf.Clamp(e.FuseTimer / 0.58f, 0f, 1f);
                extraScale += fuseFrac * 0.24f;
            }

            _drawQueue.Add(new DrawCmd
            {
                SortY = e.Position.Y + (e.JumpZ > 1f ? 0.5f : 0f),
                Asset = asset,
                DrawPos = e.Position + new Vector2(0f, -e.JumpZ),
                BodyAngle = e.Angle,
                TurretAngle = e.Angle,
                TurretRecoil = 0f,
                ExtraScale = extraScale,
                AnimFrame = GetEnemyAnimFrame(e, asset, i),
                Tint = ComputeEnemyTint(e)
            });
        }

        // 3. Scrap drops
        if (_lib.ScrapPile != null)
        {
            for (int i = 0; i < _scraps.Length; i++)
            {
                var s = _scraps[i];
                if (!s.Active || !_cullRect.HasPoint(s.Position)) continue;

                float bob = Mathf.Sin(_time * 7f + s.Position.X * 0.1f) * 1.4f;
                _drawQueue.Add(new DrawCmd
                {
                    SortY = s.Position.Y - 2f,
                    Asset = _lib.ScrapPile,
                    DrawPos = s.Position + new Vector2(0f, -1.5f + bob),
                    BodyAngle = s.Angle,
                    TurretAngle = s.Angle,
                    TurretRecoil = 0f,
                    ExtraScale = 1.0f,
                    AnimFrame = 0,
                    Tint = Colors.White
                });
            }
        }

        if (_drawQueue.Count > 1)
        {
            _drawQueue.Sort((a, b) => a.SortY.CompareTo(b.SortY));
        }
    }

    public override void _Draw()
    {
        if (_lib == null) return;

        DrawGroundOverlays();
        DrawShadows();
        DrawRigidHitchCouplers();

        for (int i = 0; i < _drawQueue.Count; i++)
        {
            DrawEntity(_drawQueue[i]);
        }
    }

    private void DrawGroundOverlays()
    {
        // Acid pools
        for (int i = 0; i < _acidPools.Length; i++)
        {
            var pool = _acidPools[i];
            if (!pool.Active || !_cullRect.HasPoint(pool.Position)) continue;

            float lifeLeft = pool.Duration - pool.Age;
            float alpha = Mathf.Clamp(lifeLeft / 1.0f, 0f, 1f) * Mathf.Clamp(pool.Age / 0.18f, 0f, 1f);
            float pulse = 1f + 0.04f * Mathf.Sin(_time * 4.5f + pool.Seed);
            float r = pool.Radius * pulse;

            DrawCircle(pool.Position, r, new Color(0.24f, 0.56f, 0.10f, 0.34f * alpha));
            DrawCircle(pool.Position, r * 0.72f, new Color(0.46f, 0.92f, 0.16f, 0.28f * alpha));
            DrawArc(pool.Position, r, 0f, Mathf.Tau, 28, new Color(0.62f, 1.0f, 0.26f, 0.56f * alpha), 2.0f);
        }

        // Primed Boomer blast warning ring
        for (int i = 0; i < _enemies.Length; i++)
        {
            var e = _enemies[i];
            if (!e.Active || e.Kind != EnemyKind.Boomer || !e.IsPrimed) continue;
            float fuseFrac = Mathf.Clamp(e.FuseTimer / 0.58f, 0f, 1f);
            float pulse = 0.5f + 0.5f * Mathf.Sin(_time * 36f);
            float blastR = e.Spec.SpecialRadius;
            DrawCircle(e.Position, blastR, new Color(1.0f, 0.24f, 0.12f, 0.09f + (1f - fuseFrac) * 0.14f));
            DrawArc(e.Position, blastR, 0f, Mathf.Tau, 36, new Color(1.0f, 0.36f, 0.14f, 0.55f + pulse * 0.35f), 2.5f);
            DrawArc(e.Position, Mathf.Max(8f, blastR * fuseFrac), 0f, Mathf.Tau, 28, new Color(1.0f, 0.86f, 0.32f, 0.85f), 2.0f);
        }

        // Support neighbor aura links + Saw whip-crush spinning sawblade rings
        for (int i = 0; i < _units.Count; i++)
        {
            var u = _units[i];
            if (!u.IsAlive) continue;

            // Support aura tethers to adjacent alive units
            if (u.Spec.AuraFireRateBonus > 0f)
            {
                Color tetherCol = new(0.36f, 1.0f, 0.78f, 0.45f);
                for (int f = i - 1; f >= 0; f--)
                {
                    if (!_units[f].IsAlive) continue;
                    DrawAuraTether(u.Position, _units[f].Position, tetherCol);
                    break;
                }
                for (int r = i + 1; r < _units.Count; r++)
                {
                    if (!_units[r].IsAlive) continue;
                    DrawAuraTether(u.Position, _units[r].Position, tetherCol);
                    break;
                }
            }

            // Spinning steel sawblade aura when a Saw carriage is tail-whip crushing!
            if (u.Spec.IsWhipSpecialist && u.IsWhipCrushing)
            {
                float sawR = u.Spec.CollisionRadius + 14f + (u.Tier - 1) * 4f;
                float spin = _time * 18f;
                DrawCircle(u.Position, sawR, new Color(1.0f, 0.48f, 0.16f, 0.12f));
                DrawArc(u.Position, sawR, 0f, Mathf.Tau, 28, new Color(1.0f, 0.68f, 0.24f, 0.72f), 2.2f);
                for (int t = 0; t < 8; t++)
                {
                    float a = spin + t * (Mathf.Tau / 8f);
                    Vector2 inner = u.Position + Vector2.FromAngle(a) * (sawR - 4f);
                    Vector2 tip = u.Position + Vector2.FromAngle(a + 0.14f) * (sawR + 4f);
                    DrawLine(inner, tip, new Color(1.0f, 0.86f, 0.48f, 0.88f), 2.0f);
                }
            }
        }
    }

    private void DrawAuraTether(Vector2 a, Vector2 b, Color col)
    {
        Color mintGlow = Color.FromHtml("#42F5B8");
        mintGlow.A = 0.52f;
        DrawLine(a, b, mintGlow, 3.2f);
        DrawLine(a, b, new Color(0.85f, 1.0f, 0.95f, 0.78f), 1.2f);
        float t = (_time * 1.9f) % 1f;
        Vector2 p = a.Lerp(b, t);
        DrawRect(new Rect2(p - new Vector2(2f, 2f), new Vector2(4f, 4f)), new Color(1f, 1f, 1f, 0.96f));
    }

    private void DrawShadows()
    {
        for (int i = 0; i < _enemies.Length; i++)
        {
            var e = _enemies[i];
            if (!e.Active || !_cullRect.HasPoint(e.Position)) continue;
            if (!_lib.Enemies.TryGetValue(e.Kind, out var asset)) continue;

            float shScale = Mathf.Max(0.45f, 1f - e.JumpZ * 0.015f);
            Vector2 off = SunShadowOffset * 0.72f + new Vector2(e.JumpZ * 0.18f, e.JumpZ * 0.12f);
            DrawShadow(asset, e.Position + off, e.Angle, e.Angle, shScale);
        }

        for (int i = 0; i < _units.Count; i++)
        {
            var u = _units[i];
            if (!u.IsAlive) continue;
            if (!_lib.Vehicles.TryGetValue(u.Spec.AssetKey, out var asset)) continue;

            float extraScale = u.IsMainTractor ? 1.12f : 1.0f;
            DrawShadow(asset, u.Position + SunShadowOffset * extraScale, u.Angle, u.TurretAngle, extraScale);
        }
    }

    private void DrawRigidHitchCouplers()
    {
        if (_units.Count < 2) return;

        Color darkIron = new(0.11f, 0.12f, 0.14f, 0.98f);
        Color gunmetal = new(0.28f, 0.31f, 0.37f, 0.98f);
        Color steelHi = new(0.66f, 0.72f, 0.80f, 0.94f);
        Color brass = new(0.92f, 0.76f, 0.34f, 0.98f);
        Vector2 shadowShift = SunShadowOffset * 0.55f + new Vector2(0f, 3.0f);

        ConvoyUnit? prev = null;
        for (int i = 0; i < _units.Count; i++)
        {
            var curr = _units[i];
            if (!curr.IsAlive) continue;
            if (prev == null)
            {
                prev = curr;
                continue;
            }

            Vector2 rearPin = prev.GetRearHitchWorldPos() + new Vector2(0f, -prev.BounceZ - 3.2f);
            Vector2 frontPin = curr.GetFrontHitchWorldPos() + new Vector2(0f, -curr.BounceZ - 3.2f);
            Vector2 span = frontPin - rearPin;
            float dist = span.Length();
            Vector2 dir = dist > 0.5f ? span / dist : -Vector2.FromAngle(prev.Angle);
            Vector2 perp = dir.Orthogonal();
            float gauge = 0.95f + (curr.Tier - 1) * 0.14f;
            float railSep = 2.1f * gauge;

            // Ground shadow
            DrawLine(rearPin + shadowShift, frontPin + shadowShift, ShadowColor, 5.4f * gauge);

            // Twin drawbar rails + central spine
            for (int s = -1; s <= 1; s += 2)
            {
                Vector2 rA = rearPin + perp * (s * railSep * 0.80f);
                Vector2 rB = frontPin + perp * (s * railSep * 1.05f);
                DrawLine(rA, rB, darkIron, 2.6f * gauge);
                DrawLine(rA, rB, gunmetal, 1.4f * gauge);
            }
            DrawLine(rearPin, frontPin, darkIron, 2.4f * gauge);
            DrawLine(rearPin + new Vector2(0f, -0.5f), frontPin + new Vector2(0f, -0.5f), steelHi, 1.2f * gauge);

            // Hitch ball & locking pin
            DrawCircle(rearPin, 3.6f * gauge, darkIron);
            DrawCircle(rearPin, 2.4f * gauge, steelHi);
            DrawCircle(frontPin, 3.2f * gauge, darkIron);
            DrawCircle(frontPin, 1.4f * gauge, brass);

            if (curr.IsWhipCrushing || _nitroActive)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(_time * 28f + i * 1.9f);
                DrawCircle(rearPin, 3.0f + pulse * 1.8f, new Color(1.0f, 0.72f, 0.24f, 0.26f + pulse * 0.24f));
            }

            prev = curr;
        }
    }

    private void DrawEntity(in DrawCmd cmd)
    {
        var asset = cmd.Asset;
        float scale = asset.WorldScale * cmd.ExtraScale;

        int bodyDir = asset.AngleToDirIndex(cmd.BodyAngle);
        float snappedBodyAngle = asset.DirIndexToAngle(bodyDir);
        Rect2 chSrc = asset.GetChassisSrcRect(bodyDir, cmd.AnimFrame);
        Vector2 chSize = new Vector2(asset.ChassisFrameW, asset.ChassisFrameH) * scale;
        Rect2 chDst = new(cmd.DrawPos - chSize * 0.5f, chSize);
        DrawTextureRectRegion(asset.ChassisTexture, chDst, chSrc, cmd.Tint);

        if (asset.HasTurret && asset.TurretTexture != null)
        {
            int turretDir = asset.AngleToDirIndex(cmd.TurretAngle);
            Rect2 tuSrc = asset.GetTurretSrcRect(turretDir);
            Vector2 tuOffset = asset.ComputeTurretOffset(snappedBodyAngle, cmd.TurretAngle, cmd.TurretRecoil, cmd.ExtraScale);
            Vector2 tuSize = asset.ComputeTurretDrawSize(cmd.ExtraScale);
            Rect2 tuDst = new(cmd.DrawPos + tuOffset - tuSize * 0.5f, tuSize);
            DrawTextureRectRegion(asset.TurretTexture, tuDst, tuSrc, cmd.Tint);
        }
    }

    private void DrawShadow(PrerenderSpriteAsset asset, Vector2 shadowPos, float bodyAngle, float turretAngle, float extraScale)
    {
        float scale = asset.WorldScale * extraScale;
        int bodyDir = asset.AngleToDirIndex(bodyAngle);
        Rect2 chSrc = asset.GetChassisSrcRect(bodyDir, 0);
        Vector2 chSize = new Vector2(asset.ChassisFrameW, asset.ChassisFrameH) * scale;
        DrawTextureRectRegion(asset.ChassisTexture, new Rect2(shadowPos - chSize * 0.5f, chSize), chSrc, ShadowColor);

        if (asset.HasTurret && asset.TurretTexture != null)
        {
            float snappedBodyAngle = asset.DirIndexToAngle(bodyDir);
            int turretDir = asset.AngleToDirIndex(turretAngle);
            Rect2 tuSrc = asset.GetTurretSrcRect(turretDir);
            Vector2 tuOffset = asset.ComputeTurretOffset(snappedBodyAngle, turretAngle, 0f, extraScale);
            Vector2 tuSize = asset.ComputeTurretDrawSize(extraScale);
            DrawTextureRectRegion(asset.TurretTexture, new Rect2(shadowPos + tuOffset - tuSize * 0.5f, tuSize), tuSrc, ShadowColor);
        }
    }

    private int GetEnemyAnimFrame(EnemyEntity e, PrerenderSpriteAsset asset, int slot)
    {
        if (asset.AnimFrames <= 1) return 0;
        if (asset.WalkCycleDistance <= 0f)
        {
            return Mathf.FloorToInt(_time * 8f + slot * 0.37f) % asset.AnimFrames;
        }
        if (!e.IsWalking || e.IsLaunched) return 0;

        double cycle = e.WalkDistance / asset.WalkCycleDistance + slot * 0.61803398875;
        return 1 + (int)((cycle % 1.0) * (asset.AnimFrames - 1));
    }

    private Color ComputeUnitTint(ConvoyUnit u)
    {
        if (u.HitFlashTimer > 0f) return new Color(2.1f, 1.5f, 1.5f, 1f);
        if (u.MergeGlowTimer > 0f)
        {
            float g = 1.4f + 0.5f * Mathf.Sin(_time * 28f);
            return new Color(g, g * 0.92f, 0.55f, 1f);
        }
        if (u.InvulnTimer > 0f && Mathf.Sin(_time * 30f) > 0f)
        {
            return new Color(1.30f, 1.30f, 1.10f, 1f);
        }
        return Colors.White;
    }

    private Color ComputeEnemyTint(EnemyEntity e)
    {
        if (e.HitFlashTimer > 0f) return new Color(2.2f, 2.2f, 2.2f, 1f);
        if (e.Kind == EnemyKind.Boomer && e.IsPrimed)
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(_time * 42f);
            return new Color(1.6f + pulse * 0.9f, 0.72f + pulse * 0.55f, 0.45f + pulse * 0.4f, 1f);
        }
        if (e.BurnTimer > 0f) return new Color(1.45f, 0.80f, 0.48f, 1f);
        if (e.SlowTimer > 0f) return new Color(0.65f, 0.95f, 1.25f, 1f);
        return Colors.White;
    }
}
