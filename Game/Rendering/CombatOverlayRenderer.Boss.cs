using Godot;
using ConvoyArena.Combat;
using ConvoyArena.Enemies.Boss;
using static ConvoyArena.Enemies.Boss.BossDefinition;

namespace ConvoyArena.Rendering;

public partial class CombatOverlayRenderer
{
    private SpriteAssetLibrary _bossAssets = null!;
    private BossController? _boss;
    private readonly Vector2[] _siegeSector = new Vector2[26];

    private void DrawBossWarnings()
    {
        foreach (ProjectileEntity shot in _projectiles)
        {
            if (!shot.Active || shot.Kind is not (ProjectileKind.SiegeSpore or ProjectileKind.SiegeMine)) continue;
            bool isMine = shot.Kind == ProjectileKind.SiegeMine || shot.MineFuse > 0f;
            float hazardProgress = shot.Kind == ProjectileKind.SiegeSpore && isMine ? 0.35f :
                Mathf.Lerp(0.35f, 1f, shot.Life / shot.MaxLife);
            DrawSiegeTarget(shot.TargetPos, shot.SplashRadius, hazardProgress, isMine);
        }

        if (_boss is not { State: SiegeState.Telegraph, Skill: { } skill } boss) return;
        float progress = Mathf.Clamp(boss.Charge, 0f, 1f);
        Color warning = new(WarningColor, 0.48f + progress * 0.38f);
        Vector2 forward = Vector2.FromAngle(boss.Aim);
        Vector2 muzzle = boss.Entity.Position + forward * VisualMuzzleDistance - Vector2.Down * MuzzleHeight;
        DrawCircle(muzzle, 5f + progress * 3f, new Color(WarningColor, 0.14f + progress * 0.17f));
        DrawArc(muzzle, 6f + progress * 3f, 0f, Mathf.Tau, 16, warning, 1.15f);
        DrawCircle(muzzle, 2f + progress * 2f, new Color(HeavyColor.Lerp(BioColor, progress), 0.95f));

        switch (skill)
        {
            case SiegeSkill.SweepBarrage:
                DrawSweepWarning(boss, warning, progress);
                break;
            case SiegeSkill.BulletWall:
                DrawWallWarning(boss, forward, warning);
                break;
            case SiegeSkill.PredictiveBombardment:
                DrawSiegeTarget(boss.LockedPoint, Bomb.Radius, progress * 0.35f, false);
                break;
            case SiegeSkill.TailHunter:
                DrawDashedLine(boss.Muzzle, boss.LockedPoint, warning, 1.8f, 9f);
                DrawSiegeTarget(boss.LockedPoint, Tail.TargetRadius, progress, false);
                DrawLine(boss.LockedPoint - Vector2.Right * 6f, boss.LockedPoint + Vector2.Right * 6f, warning, 1f);
                DrawLine(boss.LockedPoint - Vector2.Down * 6f, boss.LockedPoint + Vector2.Down * 6f, warning, 1f);
                break;
            case SiegeSkill.DelayedMinefield:
                foreach (Vector2 point in boss.MinePoints)
                    DrawSiegeTarget(point, Mine.Radius, progress * 0.35f, true);
                break;
        }
    }

    private void DrawSweepWarning(BossController boss, Color warning, float progress)
    {
        Vector2 center = boss.Entity.Position;
        float aim = (boss.LockedPoint - center).Angle();
        float start = aim - Sweep.HalfAngle;
        float end = aim + Sweep.HalfAngle;
        float range = Sweep.Speed * Sweep.Life;
        Vector2[] polygon = _siegeSector;
        polygon[0] = center;
        for (int i = 1; i < polygon.Length; i++)
            polygon[i] = center + Vector2.FromAngle(Mathf.Lerp(start, end, (i - 1f) / (polygon.Length - 2f))) * range;
        DrawColoredPolygon(polygon, new Color(warning, 0.085f));
        DrawLine(center, polygon[1], warning, 1.7f);
        DrawLine(center, polygon[^1], warning, 1.7f);
        DrawArc(center, range, start, end, 34, warning, 1.4f);
        Vector2 axis = Vector2.FromAngle(aim);
        DrawDashedLine(center, center + axis * range, new Color(warning, 0.35f + progress * 0.25f), 1f, 11f);
    }

    private void DrawWallWarning(BossController boss, Vector2 forward, Color warning)
    {
        Vector2 tangent = forward.Orthogonal();
        Vector2 center = boss.WallCenter;
        for (int slot = -Wall.HalfSlots; slot <= Wall.HalfSlots; slot++)
        {
            if (!boss.WallHasProjectile(slot)) continue;
            Vector2 origin = center + tangent * BossController.WallOffset(slot);
            DrawLine(origin - tangent * 11f, origin + tangent * 11f, warning, 2f);
            Vector2 tip = origin + forward * 28f;
            DrawLine(origin, tip, new Color(warning, 0.47f), 1.3f);
            DrawLine(tip, tip - forward * 7f - tangent * 4f, warning, 1.3f);
            DrawLine(tip, tip - forward * 7f + tangent * 4f, warning, 1.3f);
        }
        Color safe = new(0.60f, 0.68f, 0.48f, 0.76f);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 gap = center + tangent * (boss.WallGap + side * Wall.GapHalfWidth);
            DrawDashedLine(gap, gap + forward * (Wall.Speed * Wall.Life), new Color(safe, 0.49f), 1.4f, 11f);
        }
    }

    private void DrawSiegeTarget(Vector2 point, float radius, float progress, bool mine)
    {
        Color color = mine ? BioColor.Lerp(WarningColor, progress) : WarningColor;
        DrawCircle(point, radius, new Color(color, 0.11f + progress * 0.09f));
        DrawArc(point, radius, 0f, Mathf.Tau, 40, new Color(color, 0.66f), 1.65f);
        DrawArc(point, radius - 3.5f, -Mathf.Pi * 0.5f, -Mathf.Pi * 0.5f + Mathf.Tau * progress, 32,
            new Color(color, 0.96f), 2f);
        for (int i = 0; i < 4; i++)
        {
            Vector2 dir = Vector2.FromAngle(i * Mathf.Pi * 0.5f);
            DrawLine(point + dir * (radius - 6f), point + dir * (radius + 3f), color, 1.4f);
        }
    }

    private void DrawBossProjectile(ProjectileEntity shot, Vector2 direction, float progress)
    {
        Vector2 center = shot.Position;
        if (shot.Kind == ProjectileKind.SiegeSpore)
        {
            float height = Mathf.Sin(progress * Mathf.Pi) * 44f + MuzzleHeight * (1f - progress);
            DrawCircle(center, 4f, new Color(0.1f, 0.08f, 0.05f, 0.42f));
            center -= Vector2.Down * height;
        }
        if (shot.Kind is ProjectileKind.SiegeBio or ProjectileKind.SiegeHeavy)
        {
            DrawLine(center - direction * (shot.Radius + 12f), center, new Color(shot.Color, 0.36f), shot.Radius);
            DrawCircle(center, shot.Radius * 0.9f, new Color(shot.Color, 0.42f));
        }

        if (!_bossAssets.BossProjectiles.TryGetValue(shot.Kind, out Texture2D? texture))
        {
            DrawCircle(center, shot.Radius, shot.Color);
            return;
        }

        bool directional = shot.Kind is ProjectileKind.SiegeBio or ProjectileKind.SiegeHeavy;
        float frameWidth = texture.GetWidth() / (directional ? 8f : 1f);
        int frame = directional ? Mathf.RoundToInt(Mathf.PosMod(direction.Angle(), Mathf.Tau) * 8f / Mathf.Tau) % 8 : 0;
        Vector2 srcSize = new(frameWidth, texture.GetHeight());
        float scale = shot.Kind switch
        {
            ProjectileKind.SiegeHeavy => 1.0f,
            ProjectileKind.SiegeSpore => 0.82f,
            ProjectileKind.SiegeMine => 0.76f,
            _ => 0.83f
        };
        Vector2 size = srcSize * scale;
        Color tint = shot.Kind == ProjectileKind.SiegeMine ? new Color(1f + progress * 0.32f, 1f, 0.92f) : Colors.White;
        DrawTextureRectRegion(texture, new Rect2(center - size * 0.5f, size),
            new Rect2(new Vector2(frameWidth * frame, 0f), srcSize), tint);
    }

    private void DrawBossFragments()
    {
        if (_boss is not { State: SiegeState.Dead, DeathFinished: false } boss || _bossAssets.BossFragment is not { } fragment)
            return;

        for (int i = 0; i < 12; i++)
        {
            float localTime = (DeathDuration * boss.DeathProgress - i % 4 * 0.23f) / 0.48f;
            if (localTime <= 0f || localTime >= 1f) continue;
            Vector2 dir = Vector2.FromAngle(i * 2.39996f);
            Vector2 pos = boss.Entity.Position + dir * (12f + localTime * (16f + 4f * (i % 5)))
                - Vector2.Down * Mathf.Sin(localTime * Mathf.Pi) * 16f;
            DrawSetTransform(pos, localTime * (i % 3 - 1) * 5f, Vector2.One);
            DrawTextureRect(fragment, new Rect2(-4f, -4f, 8f, 8f), false, new Color(1f, 1f, 1f, 1f - localTime));
        }
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }
}
