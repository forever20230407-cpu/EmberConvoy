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
        Vector2 muzzle = boss.VisualMuzzle;
        DrawPuff(BattleFxAtlas.Discharge, muzzle, (4f + progress * 7f) * BodyScale, 1f - progress,
            new Color(HeavyColor.Lerp(new Color("#fff4be"), progress), .56f + .4f * progress));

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
        float range = MuzzleDistance + Sweep.Speed * Sweep.Life;
        Vector2[] polygon = _siegeSector;
        int arcPoints = polygon.Length / 2;
        for (int i = 0; i < arcPoints; i++)
        {
            Vector2 direction = Vector2.FromAngle(Mathf.Lerp(start, end, i / (arcPoints - 1f)));
            polygon[i] = center + direction * range;
            polygon[^(i + 1)] = center + direction * MuzzleDistance;
        }
        DrawColoredPolygon(polygon, new Color(warning, .055f + .066f * progress));
        // 按实际扫射方向逐个点亮近端扇形刻度，让玩家能提前读出起始侧。
        bool reverse = Mathf.AngleDifference(aim, boss.Aim) > 0f;
        for (int i = 0; i < Sweep.Salvos; i++)
        {
            float t = i / (Sweep.Salvos - 1f);
            Vector2 ray = Vector2.FromAngle(Mathf.Lerp(start, end, reverse ? 1f - t : t));
            float near = MuzzleDistance + 12f;
            bool lit = t <= progress;
            DrawLine(center + ray * near, center + ray * (near + (lit ? 13f : 6f)),
                lit ? new Color(1f, .73f, .38f, .81f) : warning, lit ? 2f : 1f);
        }
        DrawLine(polygon[^1], polygon[0], warning, 1.7f);
        DrawLine(polygon[arcPoints], polygon[arcPoints - 1], warning, 1.7f);
        DrawArc(center, range, start, end, 34, warning, 1.4f);
        Vector2 axis = Vector2.FromAngle(aim);
        DrawDashedLine(center + axis * MuzzleDistance, center + axis * range,
            new Color(warning, 0.35f + progress * 0.25f), 1f, 11f);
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
        progress = Mathf.Clamp(progress, 0f, 1f);
        Color color = (mine ? BioColor : WarningColor).Lerp(new Color("#ff704c"), progress);
        Color hot = color.Lerp(new Color("#ffe6a6"), .65f * progress);
        // 外缘严格对应落点半径，内缘从十二点开始计时，四向楔形标记保持稀疏。
        DrawCircle(point, radius, new Color(color, .10f + progress * .10f));
        DrawArc(point, radius, 0f, Mathf.Tau, 48, new Color(.13f, .07f, .07f, .72f), 2.6f);
        DrawArc(point, radius, 0f, Mathf.Tau, 48, new Color(color, .86f), 1.1f);
        if (progress > .001f)
            DrawArc(point, radius - 3f, -Mathf.Pi * .5f, -Mathf.Pi * .5f + Mathf.Tau * progress,
                48, hot, 1.9f);
        for (int i = 0; i < 4; i++)
        {
            Vector2 dir = Vector2.FromAngle((i + (mine ? .5f : 0f)) * Mathf.Pi * .5f);
            Vector2 side = dir.Orthogonal() * 3f;
            Vector2 edge = point + dir * (radius + 4f);
            _trianglePoints[0] = point + dir * (radius - 1.4f);
            _trianglePoints[1] = edge - side;
            _trianglePoints[2] = edge + side;
            DrawColoredPolygon(_trianglePoints, hot);
        }
    }

    private void DrawBossProjectile(ProjectileEntity shot, Vector2 direction, float progress)
    {
        Vector2 center = shot.Position;
        if (shot.Kind == ProjectileKind.SiegeSpore)
        {
            float height = Mathf.Sin(progress * Mathf.Pi) * 44f;
            DrawCircle(center, 4f, new Color(0.1f, 0.08f, 0.05f, 0.42f));
            center += shot.LaunchVisualOffset * (1f - progress) - Vector2.Down * height;
        }
        if (shot.Kind is ProjectileKind.SiegeBio or ProjectileKind.SiegeHeavy)
        {
            center += shot.LaunchVisualOffset * (1f - Mathf.Clamp(shot.Life / 0.18f, 0f, 1f));
            Vector2 side = direction.Orthogonal() * (shot.Radius * .62f);
            _trianglePoints[0] = center - direction * (shot.Radius + 16f);
            _trianglePoints[1] = center - side;
            _trianglePoints[2] = center + side;
            DrawColoredPolygon(_trianglePoints, new Color(shot.Color, .58f));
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

    private void DrawBossDeathOverlay()
    {
        if (_boss is not { State: SiegeState.Dead, DeathFinished: false } boss)
            return;

        float t = boss.DeathElapsed;
        Vector2 pos = boss.Entity.Position;

        // 0.00 ~ 0.15s：致命一击高光环与冲击星芒，强调终结瞬间
        if (t < Death.HitstopEnd)
        {
            float pulse = 1f - t / Death.HitstopEnd;
            float ringR = CollisionRadius * Mathf.Lerp(1.05f, 1.36f, 1f - pulse);
            DrawCircle(pos, CollisionRadius * 1.18f, new Color(1f, 0.98f, 0.90f, 0.24f * pulse + 0.10f));
            DrawArc(pos, ringR, 0f, Mathf.Tau, 36, new Color(1f, 1f, 0.92f, 0.85f), 3.4f);

            // 四向锐利冲击闪线
            float rayLen = CollisionRadius * (1.75f + 0.45f * pulse);
            for (int k = 0; k < 4; k++)
            {
                Vector2 dir = Vector2.FromAngle(k * Mathf.Pi * 0.5f + 0.35f);
                DrawLine(pos - dir * rayLen, pos + dir * rayLen, new Color(1f, 0.98f, 0.88f, 0.65f * pulse + 0.20f), 2.4f);
            }
        }
        // 1.65 ~ 2.20s：引爆前临界过载炽光晕
        else if (t >= 1.65f && t < Death.ChainEnd)
        {
            float charge = Mathf.SmoothStep(1.65f, Death.ChainEnd, t);
            float coreR = CollisionRadius * Mathf.Lerp(0.65f, 1.42f, charge);
            DrawPuff(BattleFxAtlas.Fire + 1, pos, coreR, .60f * (1f-charge), new Color(1f, 1f, 1f, .54f * charge));
            DrawPuff(BattleFxAtlas.Blast, pos, coreR * 1.56f, 1f-charge, new Color(1f, 1f, 1f, .85f * charge));
        }
    }

    private void DrawBossFragment(VisualEffectEntity effect, float progress, float alpha)
    {
        float fade = progress < 0.74f ? 1f : (1f - progress) / 0.26f;
        if (fade <= 0.02f) return;

        float scale = Mathf.Max(1.0f, effect.StartRadius);
        float shadowRadius = 3.2f * scale * (1f - Mathf.Clamp(effect.Height / 70f, 0f, 0.55f));
        DrawCircle(effect.StartPos, shadowRadius, new Color(0.04f, 0.03f, 0.02f, 0.38f * fade));

        Vector2 visualPos = effect.StartPos + new Vector2(0f, -effect.Height);
        if (_bossAssets.BossFragment is not { } fragment)
        {
            DrawCircle(visualPos, 3f * scale, new Color(0.55f, 0.36f, 0.24f, fade));
            return;
        }

        // 刚炸飞时带炽热橙白余温，落地弹跳后冷却为焦黑金属装甲残片
        float heat = Mathf.Clamp(1f - progress / 0.32f, 0f, 1f);
        Color tint = new Color(
            Mathf.Lerp(0.92f, 1.65f, heat),
            Mathf.Lerp(0.86f, 1.24f, heat),
            Mathf.Lerp(0.80f, 0.92f, heat),
            fade);

        DrawSetTransform(visualPos, effect.Rotation, Vector2.One * scale);
        DrawTextureRect(fragment, new Rect2(-4f, -4f, 8f, 8f), false, tint);
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }
}
