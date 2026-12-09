using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Combat;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Enemies;

namespace ConvoyArena.Rendering;

public partial class ConvoyWorldRenderer : Node2D
{
    private readonly record struct DrawCmd(float SortY, PrerenderSpriteAsset Asset, Vector2 Pos, float BodyAngle, float TurretAngle, float Recoil, float ExtraScale, int AnimFrame, Color Tint);
    private static readonly Vector2 SunShadowOffset = new(3.5f, 4.5f);
    private static readonly Color ShadowColor = new(0.06f, 0.04f, 0.03f, 0.36f);

    private SpriteAssetLibrary _lib = null!;
    private IReadOnlyList<ConvoyUnit> _units = Array.Empty<ConvoyUnit>();
    private EnemyEntity[] _enemies = Array.Empty<EnemyEntity>();
    private ScrapDropEntity[] _scraps = Array.Empty<ScrapDropEntity>();
    private AcidPoolEntity[] _acidPools = Array.Empty<AcidPoolEntity>();
    private readonly List<DrawCmd> _queue = new(384);
    private Rect2 _cullRect;
    private float _time;
    private bool _nitroActive;

    public void Initialize(SpriteAssetLibrary lib) { _lib = lib; TextureFilter = TextureFilterEnum.Nearest; ZIndex = 0; }

    public void RenderFrame(IReadOnlyList<ConvoyUnit> units, EnemyEntity[] enemies, ScrapDropEntity[] scraps, AcidPoolEntity[] acidPools, Vector2 camCenter, float zoom, float time, bool nitroActive)
    {
        _units = units; _enemies = enemies; _scraps = scraps; _acidPools = acidPools; _time = time; _nitroActive = nitroActive;
        Vector2 half = GetViewportRect().Size * 0.5f / Mathf.Max(0.25f, zoom) + new Vector2(180f, 180f);
        _cullRect = new(camCenter - half, half * 2f);
        BuildSortedQueue();
        QueueRedraw();
    }

    private void BuildSortedQueue()
    {
        _queue.Clear();
        for (int i = 0; i < _units.Count; i++)
        {
            var u = _units[i];
            if (u.IsAlive && _lib.Vehicles.TryGetValue(u.Spec.AssetKey, out var a))
                _queue.Add(new(u.Position.Y, a, u.Position + new Vector2(0f, -u.BounceZ), u.Angle, u.TurretAngle, u.TurretRecoil, u.IsMainTractor ? 1.12f : 1f, 0, UnitTint(u)));
        }
        for (int i = 0; i < _enemies.Length; i++)
        {
            var e = _enemies[i];
            if (!e.Active || !_cullRect.HasPoint(e.Position) || !_lib.Enemies.TryGetValue(e.Kind, out var a)) continue;
            float sc = 1f + e.JumpZ * 0.012f + (e.Kind == EnemyKind.Boomer && e.IsPrimed ? (1f - Mathf.Clamp(e.FuseTimer / 0.58f, 0f, 1f)) * 0.24f : 0f);
            _queue.Add(new(e.Position.Y + (e.JumpZ > 1f ? 0.5f : 0f), a, e.Position + new Vector2(0f, -e.JumpZ), e.Angle, e.Angle, 0f, sc, EnemyAnimFrame(e, a, i), EnemyTint(e)));
        }
        if (_lib.ScrapPile is { } sp)
            for (int i = 0; i < _scraps.Length; i++)
            {
                var s = _scraps[i];
                if (!s.Active || !_cullRect.HasPoint(s.Position)) continue;
                _queue.Add(new(s.Position.Y - 2f, sp, s.Position + new Vector2(0f, -1.5f + Mathf.Sin(_time * 7f + s.Position.X * 0.1f) * 1.4f), s.Angle, s.Angle, 0f, 1f, 0, Colors.White));
            }
        if (_queue.Count > 1) _queue.Sort((a, b) => a.SortY.CompareTo(b.SortY));
    }

    public override void _Draw()
    {
        if (_lib == null) return;
        DrawGroundOverlays();
        DrawShadows();
        DrawRigidHitchCouplers();
        for (int i = 0; i < _queue.Count; i++) { var c = _queue[i]; DrawSprite(c.Asset, c.Pos, c.BodyAngle, c.TurretAngle, c.Recoil, c.ExtraScale, c.AnimFrame, c.Tint); }
    }

    private void DrawGroundOverlays()
    {
        for (int i = 0; i < _acidPools.Length; i++)
        {
            var p = _acidPools[i];
            if (!p.Active || !_cullRect.HasPoint(p.Position)) continue;
            float a = Mathf.Clamp(p.Duration - p.Age, 0f, 1f) * Mathf.Clamp(p.Age / 0.18f, 0f, 1f), r = p.Radius * (1f + 0.04f * Mathf.Sin(_time * 4.5f + p.Seed));
            DrawCircle(p.Position, r, new(0.24f, 0.56f, 0.10f, 0.34f * a));
            DrawCircle(p.Position, r * 0.72f, new(0.46f, 0.92f, 0.16f, 0.28f * a));
            DrawArc(p.Position, r, 0f, Mathf.Tau, 28, new(0.62f, 1f, 0.26f, 0.56f * a), 2.0f);
        }
        for (int i = 0; i < _enemies.Length; i++)
        {
            var e = _enemies[i];
            if (!e.Active || e.Kind != EnemyKind.Boomer || !e.IsPrimed) continue;
            float fuse = Mathf.Clamp(e.FuseTimer / 0.58f, 0f, 1f), pulse = 0.5f + 0.5f * Mathf.Sin(_time * 36f), r = e.Spec.SpecialRadius;
            DrawCircle(e.Position, r, new(1f, 0.24f, 0.12f, 0.09f + (1f - fuse) * 0.14f));
            DrawArc(e.Position, r, 0f, Mathf.Tau, 36, new(1f, 0.36f, 0.14f, 0.55f + pulse * 0.35f), 2.5f);
            DrawArc(e.Position, Mathf.Max(8f, r * fuse), 0f, Mathf.Tau, 28, new(1f, 0.86f, 0.32f, 0.85f), 2.0f);
        }
        for (int i = 0; i < _units.Count; i++)
        {
            var u = _units[i];
            if (!u.IsAlive) continue;
            if (u.Spec.AuraFireRateBonus > 0f)
                for (int dir = -1; dir <= 1; dir += 2)
                    if (ConvoyController.FindAdjacentAlive(_units, i, dir) is { } nb)
                    {
                        Color mint = Color.FromHtml("#42F5B8"); mint.A = 0.52f;
                        DrawLine(u.Position, nb.Position, mint, 3.2f);
                        DrawLine(u.Position, nb.Position, new(0.85f, 1f, 0.95f, 0.78f), 1.2f);
                        DrawRect(new(u.Position.Lerp(nb.Position, (_time * 1.9f) % 1f) - new Vector2(2f, 2f), new(4f, 4f)), new(1f, 1f, 1f, 0.96f));
                    }
            if (u.Spec.IsWhipSpecialist && u.IsWhipCrushing)
            {
                float r = u.Spec.CollisionRadius + 14f + (u.Tier - 1) * 4f, spin = _time * 18f;
                DrawCircle(u.Position, r, new(1f, 0.48f, 0.16f, 0.12f));
                DrawArc(u.Position, r, 0f, Mathf.Tau, 28, new(1f, 0.68f, 0.24f, 0.72f), 2.2f);
                for (int t = 0; t < 8; t++)
                {
                    float a = spin + t * (Mathf.Tau / 8f);
                    DrawLine(u.Position + Vector2.FromAngle(a) * (r - 4f), u.Position + Vector2.FromAngle(a + 0.14f) * (r + 4f), new(1f, 0.86f, 0.48f, 0.88f), 2.0f);
                }
            }
        }
    }

    private void DrawShadows()
    {
        for (int i = 0; i < _enemies.Length; i++)
        {
            var e = _enemies[i];
            if (e.Active && _cullRect.HasPoint(e.Position) && _lib.Enemies.TryGetValue(e.Kind, out var a))
                DrawSprite(a, e.Position + SunShadowOffset * 0.72f + new Vector2(e.JumpZ * 0.18f, e.JumpZ * 0.12f), e.Angle, e.Angle, 0f, Mathf.Max(0.45f, 1f - e.JumpZ * 0.015f), 0, ShadowColor);
        }
        for (int i = 0; i < _units.Count; i++)
        {
            var u = _units[i];
            if (u.IsAlive && _lib.Vehicles.TryGetValue(u.Spec.AssetKey, out var a))
            {
                float sc = u.IsMainTractor ? 1.12f : 1f;
                DrawSprite(a, u.Position + SunShadowOffset * sc, u.Angle, u.TurretAngle, 0f, sc, 0, ShadowColor);
            }
        }
    }

    private void DrawRigidHitchCouplers()
    {
        if (_units.Count < 2) return;
        Color dark = new(0.11f, 0.12f, 0.14f, 0.98f), gun = new(0.28f, 0.31f, 0.37f, 0.98f), steel = new(0.66f, 0.72f, 0.80f, 0.94f), brass = new(0.92f, 0.76f, 0.34f, 0.98f);
        Vector2 sh = SunShadowOffset * 0.55f + new Vector2(0f, 3f);
        ConvoyUnit? prev = null;
        for (int i = 0; i < _units.Count; i++)
        {
            var curr = _units[i];
            if (!curr.IsAlive) continue;
            if (prev == null) { prev = curr; continue; }

            Vector2 rear = prev.GetRearHitchWorldPos() + new Vector2(0f, -prev.BounceZ - 3.2f);
            Vector2 front = curr.GetFrontHitchWorldPos() + new Vector2(0f, -curr.BounceZ - 3.2f);
            Vector2 span = front - rear, perp = (span.Length() > 0.5f ? span.Normalized() : -Vector2.FromAngle(prev.Angle)).Orthogonal();
            float g = 0.95f + (curr.Tier - 1) * 0.14f, sep = 2.1f * g;

            DrawLine(rear + sh, front + sh, ShadowColor, 5.4f * g);
            for (int s = -1; s <= 1; s += 2) { Vector2 rA = rear + perp * (s * sep * 0.80f), rB = front + perp * (s * sep * 1.05f); DrawLine(rA, rB, dark, 2.6f * g); DrawLine(rA, rB, gun, 1.4f * g); }
            DrawLine(rear, front, dark, 2.4f * g); DrawLine(rear + new Vector2(0f, -0.5f), front + new Vector2(0f, -0.5f), steel, 1.2f * g);
            DrawCircle(rear, 3.6f * g, dark); DrawCircle(rear, 2.4f * g, steel); DrawCircle(front, 3.2f * g, dark); DrawCircle(front, 1.4f * g, brass);
            if (curr.IsWhipCrushing || _nitroActive) { float p = 0.5f + 0.5f * Mathf.Sin(_time * 28f + i * 1.9f); DrawCircle(rear, 3.0f + p * 1.8f, new(1f, 0.72f, 0.24f, 0.26f + p * 0.24f)); }
            prev = curr;
        }
    }

    private void DrawSprite(PrerenderSpriteAsset a, Vector2 pos, float bodyAng, float turretAng, float recoil, float extraScale, int anim, Color tint)
    {
        int bDir = a.AngleToDirIndex(bodyAng);
        Vector2 chSz = new Vector2(a.ChassisFrameW, a.ChassisFrameH) * (a.WorldScale * extraScale);
        DrawTextureRectRegion(a.ChassisTexture, new(pos - chSz * 0.5f, chSz), a.GetChassisSrcRect(bDir, anim), tint);
        if (!a.HasTurret || a.TurretTexture == null) return;
        Vector2 tuOff = a.ComputeTurretOffset(a.DirIndexToAngle(bDir), turretAng, recoil, extraScale), tuSz = a.ComputeTurretDrawSize(extraScale);
        DrawTextureRectRegion(a.TurretTexture, new(pos + tuOff - tuSz * 0.5f, tuSz), a.GetTurretSrcRect(a.AngleToDirIndex(turretAng)), tint);
    }

    private int EnemyAnimFrame(EnemyEntity e, PrerenderSpriteAsset a, int slot) =>
        a.AnimFrames <= 1 ? 0 : a.WalkCycleDistance <= 0f ? Mathf.FloorToInt(_time * 8f + slot * 0.37f) % a.AnimFrames
        : (!e.IsWalking || e.IsLaunched) ? 0 : 1 + (int)(((e.WalkDistance / a.WalkCycleDistance + slot * 0.61803398875) % 1.0) * (a.AnimFrames - 1));

    private Color UnitTint(ConvoyUnit u) =>
        u.HitFlashTimer > 0f ? new(2.1f, 1.5f, 1.5f, 1f) :
        u.MergeGlowTimer > 0f ? new(1.4f + 0.5f * Mathf.Sin(_time * 28f), (1.4f + 0.5f * Mathf.Sin(_time * 28f)) * 0.92f, 0.55f, 1f) :
        u.InvulnTimer > 0f && Mathf.Sin(_time * 30f) > 0f ? new(1.30f, 1.30f, 1.10f, 1f) : Colors.White;

    private Color EnemyTint(EnemyEntity e) =>
        e.HitFlashTimer > 0f ? new(2.2f, 2.2f, 2.2f, 1f) :
        e.Kind == EnemyKind.Boomer && e.IsPrimed ? new(1.6f + (0.5f + 0.5f * Mathf.Sin(_time * 42f)) * 0.9f, 0.72f + (0.5f + 0.5f * Mathf.Sin(_time * 42f)) * 0.55f, 0.45f + (0.5f + 0.5f * Mathf.Sin(_time * 42f)) * 0.4f, 1f) :
        e.BurnTimer > 0f ? new(1.45f, 0.80f, 0.48f, 1f) : e.SlowTimer > 0f ? new(0.65f, 0.95f, 1.25f, 1f) : Colors.White;
}
