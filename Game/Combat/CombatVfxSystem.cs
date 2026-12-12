using Godot;
using ConvoyArena.Data;
using ConvoyArena.Enemies;
using ConvoyArena.Rendering;

namespace ConvoyArena.Combat;

/// <summary>
/// 战斗特效对象池与粒子发射器：从 CombatSystem 中剥离全部纯表现层特效（爆炸、火星、烟雾、酸液飞沫、光束、飘字等），
/// 使 CombatSystem 专注于数值与战斗逻辑结算。
/// </summary>
public sealed class CombatVfxSystem
{
    public VisualEffectEntity[] Effects { get; }

    private int _effectCursor;

    public CombatVfxSystem(int capacity = CombatConfig.Pool.MaxEffects)
    {
        Effects = new VisualEffectEntity[capacity];
        for (int i = 0; i < capacity; i++)
        {
            Effects[i] = new VisualEffectEntity();
        }
    }

    public void Clear()
    {
        for (int i = 0; i < Effects.Length; i++)
        {
            Effects[i].Active = false;
        }
    }

    public void Update(float deltaTime)
    {
        for (int i = 0; i < Effects.Length; i++)
        {
            VisualEffectEntity effect = Effects[i];
            if (!effect.Active)
            {
                continue;
            }

            effect.Age += deltaTime;
            if (effect.Age >= effect.Duration)
            {
                effect.Active = false;
                continue;
            }

            if (effect.Kind is EffectKind.Fireball or EffectKind.SmokePuff or EffectKind.ToxicGas
                or EffectKind.Spark or EffectKind.Debris or EffectKind.AcidDrop or EffectKind.BossFragment)
            {
                effect.StartPos += effect.Velocity * deltaTime;
                if (effect.Drag > 0f)
                {
                    effect.Velocity *= Mathf.Exp(-effect.Drag * deltaTime);
                }

                effect.Rotation += effect.AngularVel * deltaTime;

                if (effect.Gravity > 0f)
                {
                    effect.VelZ -= effect.Gravity * deltaTime;
                    effect.Height += effect.VelZ * deltaTime;
                    if (effect.Height < 0f)
                    {
                        effect.Height = 0f;
                        effect.VelZ = -effect.VelZ * 0.38f;
                        effect.Velocity *= 0.58f;
                        if (Mathf.Abs(effect.VelZ) < 18f)
                        {
                            effect.VelZ = 0f;
                        }
                    }
                }
            }
        }
    }

    public void SpawnRing(Vector2 position, float startRadius, float endRadius, Color color, float width, float duration)
    {
        AllocateEffect(EffectKind.Ring, position, position, startRadius, endRadius, width, duration, color);
    }

    public void SpawnBeam(Vector2 startPos, Vector2 endPos, Color color, float width, float duration, bool arc = true)
    {
        AllocateEffect(EffectKind.Beam, startPos, endPos, 0f, 0f, width, duration, color, arc: arc);
    }

    public void SpawnExplosionFlash(Vector2 position, float startRadius, float endRadius, Color color, float duration)
    {
        AllocateEffect(EffectKind.Explosion, position, position, startRadius, endRadius, 0f, duration, color);
    }

    public void SpawnMuzzleFlash(Vector2 startPos, Vector2 endPos, float radius, float duration, Color color)
    {
        AllocateEffect(EffectKind.MuzzleFlash, startPos, endPos, radius, 0f, 0f, duration, color);
    }

    public void SpawnFloatingText(Vector2 position, string text, Color color)
    {
        AllocateEffect(
            EffectKind.FloatingText,
            position,
            position + new Vector2(0f, -26f),
            0f,
            0f,
            0f,
            0.72f,
            color,
            text);
    }

    public void SpawnEnemyDeathSplat(EnemyEntity enemy, GroundDecalLayer decals)
    {
        Color splatColor = enemy.Kind switch
        {
            EnemyKind.Boomer => new Color(0.14f, 0.11f, 0.09f, 0.48f),
            EnemyKind.Charger => new Color(0.42f, 0.14f, 0.16f, 0.46f),
            _ => new Color(0.24f, 0.36f, 0.14f, 0.42f)
        };
        decals.AddSplat(enemy.Position, enemy.Radius * 0.95f, splatColor, 14f);
    }

    public void SpawnBoomerPrimed(Vector2 position, GroundDecalLayer decals)
    {
        // 燃料罐破裂漏油渍 + 加压点火火星喷射
        decals.AddSplat(position, 9.5f, new Color(0.09f, 0.07f, 0.05f, 0.44f), 9f);

        for (int i = 0; i < 6; i++)
        {
            float angle = -Mathf.Pi * 0.5f + (float)GD.RandRange(-1.15, 1.15);
            float speed = (float)GD.RandRange(75, 165);
            SpawnParticleEffect(
                EffectKind.Spark,
                position + new Vector2(0f, -6f),
                Vector2.FromAngle(angle) * speed,
                startRadius: (float)GD.RandRange(1.6, 2.6),
                endRadius: 0.4f,
                width: 1.7f,
                duration: (float)GD.RandRange(0.14, 0.28),
                color: i < 2 ? new Color(1f, 0.94f, 0.56f) : new Color(1f, 0.48f, 0.14f),
                drag: 6.2f);
        }

        for (int i = 0; i < 2; i++)
        {
            Vector2 drift = new((float)GD.RandRange(-20, 20), (float)GD.RandRange(-36, -16));
            SpawnParticleEffect(
                EffectKind.SmokePuff,
                position + new Vector2(0f, -7f),
                drift,
                startRadius: 3.0f,
                endRadius: 8.5f,
                width: 0f,
                duration: (float)GD.RandRange(0.24, 0.38),
                color: new Color(0.18f, 0.14f, 0.12f, 0.62f),
                drag: 3.8f);
        }
    }

    public void SpawnBoomerFuseVent(Vector2 position, float fuseProgress)
    {
        int sparkCount = fuseProgress > 0.65f ? 3 : 2;
        for (int i = 0; i < sparkCount; i++)
        {
            float angle = -Mathf.Pi * 0.5f + (float)GD.RandRange(-1.05, 1.05);
            float speed = (float)GD.RandRange(85, 185) * (0.85f + fuseProgress * 0.45f);
            Color sparkColor = fuseProgress > 0.72f
                ? new Color(1f, 0.96f, 0.72f)
                : new Color(1f, 0.62f, 0.18f);

            SpawnParticleEffect(
                EffectKind.Spark,
                position + new Vector2((float)GD.RandRange(-3, 3), -7f),
                Vector2.FromAngle(angle) * speed,
                startRadius: 1.8f,
                endRadius: 0.4f,
                width: 1.6f,
                duration: (float)GD.RandRange(0.10, 0.20),
                color: sparkColor,
                drag: 7.0f);
        }

        if (GD.Randf() < 0.45f + fuseProgress * 0.35f)
        {
            SpawnParticleEffect(
                EffectKind.SmokePuff,
                position + new Vector2(0f, -7f),
                new Vector2((float)GD.RandRange(-16, 16), (float)GD.RandRange(-38, -18)),
                startRadius: 2.6f,
                endRadius: 7.5f,
                width: 0f,
                duration: 0.26f,
                color: new Color(0.16f, 0.13f, 0.11f, 0.52f),
                drag: 3.5f);
        }
    }

    public void SpawnSpitterMuzzleSpray(Vector2 origin, Vector2 targetPos)
    {
        // 喷吐瞬间的口部酸液飞沫与毒雾反冲
        float aimAngle = (targetPos - origin).LengthSquared() > 1f ? (targetPos - origin).Angle() : 0f;
        for (int i = 0; i < 3; i++)
        {
            float angle = aimAngle + (float)GD.RandRange(-0.55, 0.55);
            float speed = (float)GD.RandRange(45, 95);
            SpawnParticleEffect(
                EffectKind.AcidDrop,
                origin + Vector2.FromAngle(aimAngle) * 5f,
                Vector2.FromAngle(angle) * speed,
                startRadius: (float)GD.RandRange(1.4, 2.2),
                endRadius: 0.6f,
                width: 0f,
                duration: (float)GD.RandRange(0.22, 0.36),
                color: new Color(0.50f, 0.94f, 0.20f),
                drag: 2.6f,
                gravity: 340f,
                height: 7f,
                velZ: (float)GD.RandRange(45f, 95f));
        }

        for (int i = 0; i < 2; i++)
        {
            float angle = aimAngle + (float)GD.RandRange(-0.65, 0.65);
            SpawnParticleEffect(
                EffectKind.ToxicGas,
                origin + Vector2.FromAngle(aimAngle) * 4f,
                Vector2.FromAngle(angle) * (float)GD.RandRange(16, 38) + new Vector2(0f, -10f),
                startRadius: 3.5f,
                endRadius: 10.5f,
                width: 0f,
                duration: (float)GD.RandRange(0.32, 0.52),
                color: new Color(0.46f, 0.86f, 0.18f, 0.34f),
                drag: 3.2f,
                seed: GD.Randf() * Mathf.Tau);
        }
    }

    public void SpawnChargerWindup(Vector2 position, Vector2 chargeDir)
    {
        SpawnRing(position, 26f, 6f, new Color(1f, 0.32f, 0.18f, 0.78f), 2.4f, 0.36f);

        float backAngle = (-chargeDir).Angle();
        for (int i = 0; i < 4; i++)
        {
            float angle = backAngle + (float)GD.RandRange(-0.65, 0.65);
            float speed = (float)GD.RandRange(28, 70);
            SpawnParticleEffect(
                EffectKind.SmokePuff,
                position - chargeDir * 5f,
                Vector2.FromAngle(angle) * speed + new Vector2(0f, -8f),
                startRadius: (float)GD.RandRange(3.2, 5.0),
                endRadius: (float)GD.RandRange(8.5, 13.0),
                width: 0f,
                duration: (float)GD.RandRange(0.24, 0.40),
                color: new Color(0.36f, 0.28f, 0.22f, 0.56f),
                drag: 5.0f);
        }
    }

    public void SpawnChargerDash(Vector2 position, Vector2 chargeDir)
    {
        SpawnRing(position, 8f, 34f, new Color(1f, 0.46f, 0.18f, 0.85f), 3.0f, 0.22f);

        float backAngle = (-chargeDir).Angle();
        for (int i = 0; i < 6; i++)
        {
            float angle = backAngle + (float)GD.RandRange(-0.55, 0.55);
            float speed = (float)GD.RandRange(95, 220);
            SpawnParticleEffect(
                EffectKind.Spark,
                position - chargeDir * 4f,
                Vector2.FromAngle(angle) * speed,
                startRadius: (float)GD.RandRange(1.8, 2.8),
                endRadius: 0.4f,
                width: 1.9f,
                duration: (float)GD.RandRange(0.14, 0.26),
                color: i < 3 ? new Color(1f, 0.88f, 0.44f) : new Color(1f, 0.38f, 0.16f),
                drag: 6.8f);
        }

        for (int i = 0; i < 4; i++)
        {
            float angle = backAngle + (float)GD.RandRange(-0.50, 0.50);
            float speed = (float)GD.RandRange(35, 85);
            SpawnParticleEffect(
                EffectKind.SmokePuff,
                position - chargeDir * 6f,
                Vector2.FromAngle(angle) * speed + new Vector2(0f, -10f),
                startRadius: (float)GD.RandRange(4.0, 6.5),
                endRadius: (float)GD.RandRange(11.0, 16.5),
                width: 0f,
                duration: (float)GD.RandRange(0.28, 0.46),
                color: new Color(0.32f, 0.25f, 0.20f, 0.62f),
                drag: 4.5f);
        }
    }

    public void SpawnChargerDashTrail(Vector2 position, Vector2 chargeDir)
    {
        float backAngle = (-chargeDir).Angle();
        Vector2 dustVel = Vector2.FromAngle(backAngle + (float)GD.RandRange(-0.45, 0.45)) * (float)GD.RandRange(25, 65)
            + new Vector2(0f, -8f);
        SpawnParticleEffect(
            EffectKind.SmokePuff,
            position,
            dustVel,
            startRadius: 3.4f,
            endRadius: 9.5f,
            width: 0f,
            duration: (float)GD.RandRange(0.20, 0.34),
            color: new Color(0.34f, 0.26f, 0.20f, 0.48f),
            drag: 4.8f);

        Vector2 sparkVel = Vector2.FromAngle(backAngle + (float)GD.RandRange(-0.35, 0.35)) * (float)GD.RandRange(75, 160);
        SpawnParticleEffect(
            EffectKind.Spark,
            position,
            sparkVel,
            startRadius: 1.6f,
            endRadius: 0.4f,
            width: 1.6f,
            duration: (float)GD.RandRange(0.11, 0.20),
            color: new Color(1f, 0.54f, 0.20f),
            drag: 6.5f);
    }

    public void SpawnChargerWallCrash(Vector2 position, Vector2 wallNormal)
    {
        SpawnRing(position, 6f, 38f, new Color(0.95f, 0.68f, 0.34f, 0.80f), 2.8f, 0.26f);
        SpawnFloatingText(position + new Vector2(0f, -14f), "撞墙硬直!", new Color(1f, 0.80f, 0.36f));

        float bounceAngle = wallNormal.Angle();
        for (int i = 0; i < 6; i++)
        {
            float angle = bounceAngle + (float)GD.RandRange(-0.85, 0.85);
            float speed = (float)GD.RandRange(65, 165);
            SpawnParticleEffect(
                EffectKind.Debris,
                position + wallNormal * 4f,
                Vector2.FromAngle(angle) * speed,
                startRadius: (float)GD.RandRange(2.0, 3.6),
                endRadius: 0f,
                width: 0f,
                duration: (float)GD.RandRange(0.35, 0.58),
                color: new Color(0.42f, 0.32f, 0.24f, 0.92f),
                drag: 2.8f,
                gravity: 460f,
                height: 4f,
                velZ: (float)GD.RandRange(70f, 150f),
                angularVel: (float)GD.RandRange(-12f, 12f));
        }

        for (int i = 0; i < 5; i++)
        {
            float angle = bounceAngle + (float)GD.RandRange(-0.90, 0.90);
            float speed = (float)GD.RandRange(40, 95);
            SpawnParticleEffect(
                EffectKind.SmokePuff,
                position + wallNormal * 4f,
                Vector2.FromAngle(angle) * speed + new Vector2(0f, -10f),
                startRadius: 5.5f,
                endRadius: 15.0f,
                width: 0f,
                duration: (float)GD.RandRange(0.34, 0.55),
                color: new Color(0.34f, 0.28f, 0.23f, 0.68f),
                drag: 4.0f);
        }
    }

    public void SpawnMuzzleBlast(Vector2 muzzle, Vector2 aimDir, bool electric = false)
    {
        float baseAngle = aimDir.Angle();
        for (int i = 0; i < 5; i++)
        {
            float angle = baseAngle + (float)GD.RandRange(-0.42, 0.42);
            float speed = (float)GD.RandRange(120, 240);
            SpawnParticleEffect(
                EffectKind.Spark,
                muzzle + aimDir * 2f,
                Vector2.FromAngle(angle) * speed,
                startRadius: (float)GD.RandRange(1.6, 2.6),
                endRadius: 0.4f,
                width: (float)GD.RandRange(1.4, 2.2),
                duration: (float)GD.RandRange(0.11, 0.20),
                color: electric ? new Color(.70f, .94f, .95f) : new Color(1f, 0.86f, 0.42f),
                drag: 7.5f);
        }

        for (int i = 0; i < 3; i++)
        {
            float angle = baseAngle + (float)GD.RandRange(-0.55, 0.55);
            float speed = (float)GD.RandRange(38, 78);
            SpawnParticleEffect(
                EffectKind.SmokePuff,
                muzzle + aimDir * 3f,
                Vector2.FromAngle(angle) * speed + new Vector2(0f, -10f),
                startRadius: (float)GD.RandRange(3.5, 5.5),
                endRadius: (float)GD.RandRange(9.5, 14f),
                width: 0f,
                duration: (float)GD.RandRange(0.28, 0.44),
                color: new Color(0.26f, 0.24f, 0.22f, electric ? .17f : .62f),
                drag: 5.5f);
        }
    }

    public void EmitMortarShellTrail(ProjectileEntity projectile, float deltaTime)
    {
        projectile.TrailTimer -= deltaTime;
        if (projectile.TrailTimer > 0f)
        {
            return;
        }

        projectile.TrailTimer = projectile.IsManualArtillery
            ? CombatConfig.Projectile.ManualArtilleryTrailIntervalSec
            : CombatConfig.Projectile.AutoMortarTrailIntervalSec;
        float progress = Mathf.Clamp(projectile.Life / Mathf.Max(0.01f, projectile.MaxLife), 0f, 1f);
        float peakHeight = projectile.IsManualArtillery
            ? CombatConfig.Projectile.ManualArtilleryArcHeight
            : CombatConfig.Projectile.AutoMortarArcHeight;
        float arcHeight = Mathf.Sin(progress * Mathf.Pi) * peakHeight;
        Vector2 visualPos = projectile.Position + projectile.LaunchVisualOffset * (1f - progress) - Vector2.Down * arcHeight;

        Vector2 drift = new((float)GD.RandRange(-14, 14), (float)GD.RandRange(-22, -6));
        SpawnParticleEffect(
            EffectKind.SmokePuff,
            visualPos,
            drift,
            startRadius: projectile.IsManualArtillery ? 3.2f : 2.5f,
            endRadius: projectile.IsManualArtillery ? 9.5f : 7.5f,
            width: 0f,
            duration: (float)GD.RandRange(0.24, 0.38),
            color: new Color(0.24f, 0.22f, 0.20f, 0.58f),
            drag: 3.5f);

        if (projectile.IsManualArtillery && GD.Randf() < 0.7f)
        {
            Vector2 sparkVel = -projectile.Velocity.Normalized() * (float)GD.RandRange(25, 65)
                + Vector2.FromAngle(GD.Randf() * Mathf.Tau) * 24f;
            SpawnParticleEffect(
                EffectKind.Spark,
                visualPos,
                sparkVel,
                startRadius: 1.5f,
                endRadius: 0.4f,
                width: 1.5f,
                duration: (float)GD.RandRange(0.10, 0.18),
                color: new Color(1f, 0.72f, 0.26f),
                drag: 6.5f);
        }
    }

    public void EmitAcidGlobTrail(ProjectileEntity projectile, float deltaTime)
    {
        projectile.TrailTimer -= deltaTime;
        if (projectile.TrailTimer > 0f)
        {
            return;
        }

        projectile.TrailTimer = CombatConfig.Projectile.AcidGlobTrailIntervalSec;
        float progress = Mathf.Clamp(projectile.Life / Mathf.Max(0.01f, projectile.MaxLife), 0f, 1f);
        float arcHeight = Mathf.Sin(progress * Mathf.Pi) * CombatConfig.Projectile.AcidGlobArcHeight;

        Vector2 dropVel = -projectile.Velocity * 0.12f
            + Vector2.FromAngle(GD.Randf() * Mathf.Tau) * (float)GD.RandRange(8, 24);
        SpawnParticleEffect(
            EffectKind.AcidDrop,
            projectile.Position,
            dropVel,
            startRadius: (float)GD.RandRange(1.2, 2.0),
            endRadius: 0.5f,
            width: 0f,
            duration: (float)GD.RandRange(0.24, 0.40),
            color: new Color(0.46f, 0.90f, 0.18f),
            drag: 2.2f,
            gravity: 340f,
            height: Mathf.Max(2f, arcHeight),
            velZ: (float)GD.RandRange(-10f, 25f));

        if (GD.Randf() < 0.55f)
        {
            SpawnParticleEffect(
                EffectKind.ToxicGas,
                projectile.Position + new Vector2(0f, -arcHeight),
                new Vector2((float)GD.RandRange(-14, 14), (float)GD.RandRange(-18, -6)),
                startRadius: 2.8f,
                endRadius: 8.5f,
                width: 0f,
                duration: (float)GD.RandRange(0.26, 0.42),
                color: new Color(0.42f, 0.82f, 0.16f, 0.28f),
                drag: 3.0f,
                seed: GD.Randf() * Mathf.Tau);
        }
    }

    public void SpawnAcidImpact(Vector2 position, float radius, GroundDecalLayer decals)
    {
        // 落地腐蚀暗斑，让毒液滩与地面水泥缝自然衔接
        decals.AddSplat(position, radius * 0.55f, new Color(0.09f, 0.15f, 0.06f, 0.30f), 7.5f);

        // 2.5D 抛物线四溅的浓稠酸液滴
        for (int i = 0; i < 7; i++)
        {
            float angle = i * (Mathf.Tau / 7f) + (float)GD.RandRange(-0.32, 0.32);
            float speed = (float)GD.RandRange(48, 128);
            SpawnParticleEffect(
                EffectKind.AcidDrop,
                position + Vector2.FromAngle(angle) * (float)GD.RandRange(2f, 8f),
                Vector2.FromAngle(angle) * speed,
                startRadius: (float)GD.RandRange(1.8, 3.0),
                endRadius: 0.6f,
                width: 0f,
                duration: (float)GD.RandRange(0.30, 0.52),
                color: i % 2 == 0 ? new Color(0.56f, 0.96f, 0.22f) : new Color(0.36f, 0.78f, 0.14f),
                drag: 2.4f,
                gravity: 390f,
                height: (float)GD.RandRange(2f, 6f),
                velZ: (float)GD.RandRange(65f, 135f));
        }

        // 落地炸开的低空翻涌毒气团
        for (int i = 0; i < 4; i++)
        {
            float angle = i * (Mathf.Tau / 4f) + (float)GD.RandRange(-0.45, 0.45);
            float offsetDist = radius * (float)GD.RandRange(0.12, 0.38);
            Vector2 drift = Vector2.FromAngle(angle) * (float)GD.RandRange(18, 44) + new Vector2(0f, -14f);
            SpawnParticleEffect(
                EffectKind.ToxicGas,
                position + Vector2.FromAngle(angle) * offsetDist,
                drift,
                startRadius: (float)GD.RandRange(6.5f, 9.5f),
                endRadius: (float)GD.RandRange(16f, 23f),
                width: 0f,
                duration: (float)GD.RandRange(0.65, 1.05),
                color: new Color(0.46f, 0.88f, 0.18f, 0.36f),
                drag: 2.8f,
                seed: GD.Randf() * Mathf.Tau);
        }
    }

    public void EmitAmbientAcidGas(AcidPoolEntity pool)
    {
        float angle = GD.Randf() * Mathf.Tau;
        float dist = Mathf.Sqrt(GD.Randf()) * pool.Radius * 0.78f;
        Vector2 spawnPos = pool.Position + Vector2.FromAngle(angle) * dist;

        SpawnParticleEffect(
            EffectKind.ToxicGas,
            spawnPos,
            new Vector2((float)GD.RandRange(-10, 14), (float)GD.RandRange(-24, -12)),
            startRadius: (float)GD.RandRange(4.5f, 7.0f),
            endRadius: (float)GD.RandRange(12f, 18f),
            width: 0f,
            duration: (float)GD.RandRange(0.70, 1.15),
            color: new Color(0.48f, 0.90f, 0.20f, 0.30f),
            drag: 1.6f,
            seed: GD.Randf() * Mathf.Tau);

        if (GD.Randf() < 0.35f)
        {
            SpawnParticleEffect(
                EffectKind.AcidDrop,
                spawnPos,
                Vector2.FromAngle(GD.Randf() * Mathf.Tau) * (float)GD.RandRange(10, 26),
                startRadius: (float)GD.RandRange(1.2, 1.8),
                endRadius: 0.5f,
                width: 0f,
                duration: (float)GD.RandRange(0.24, 0.38),
                color: new Color(0.68f, 1.0f, 0.30f),
                drag: 2.0f,
                gravity: 340f,
                height: 2f,
                velZ: (float)GD.RandRange(42f, 78f));
        }
    }

    public void SpawnRichExplosion(
        Vector2 position,
        float radius,
        Color accentColor,
        bool isHeavy,
        bool useBrokenShockwave = false)
    {
        float scale = Mathf.Clamp(radius / 72f, 0.55f, 1.35f);

        // 1. 首帧白热星芒冲击闪光
        SpawnParticleEffect(
            EffectKind.BlastFlash,
            position,
            Vector2.Zero,
            startRadius: radius * (isHeavy ? 0.72f : 0.56f),
            endRadius: radius * (isHeavy ? 1.24f : 1.00f),
            width: isHeavy ? 1.0f : 0.8f,
            duration: isHeavy ? 0.085f : 0.068f,
            color: accentColor,
            seed: GD.Randf() * Mathf.Tau);

        // 2. 冲击波：自爆怪使用断续焦灼碎弧，重炮保留双层冲击环
        if (useBrokenShockwave)
        {
            SpawnParticleEffect(
                EffectKind.ScorchArc,
                position,
                Vector2.Zero,
                startRadius: radius * 0.20f,
                endRadius: radius * 1.10f,
                width: 3.0f,
                duration: 0.20f,
                color: new Color(1f, 0.76f, 0.32f, 0.88f),
                seed: GD.Randf() * Mathf.Tau);

            SpawnParticleEffect(
                EffectKind.ScorchArc,
                position,
                Vector2.Zero,
                startRadius: radius * 0.30f,
                endRadius: radius * 1.24f,
                width: 2.2f,
                duration: 0.32f,
                color: new Color(0.84f, 0.44f, 0.20f, 0.58f),
                seed: GD.Randf() * Mathf.Tau);
        }
        else
        {
            SpawnRing(position, radius * 0.14f, radius * 1.16f, new Color(1f, 0.90f, 0.62f, 0.92f), isHeavy ? 4.6f : 3.2f, 0.18f);
            SpawnRing(position, radius * 0.22f, radius * 1.34f, new Color(0.84f, 0.62f, 0.38f, 0.58f), isHeavy ? 3.2f : 2.2f, 0.34f);
        }

        // 3. 多团不规则翻涌火球
        int fireballCount = isHeavy ? 7 : 5;
        for (int i = 0; i < fireballCount; i++)
        {
            float angle = i * (Mathf.Tau / fireballCount) + (float)GD.RandRange(-0.35, 0.35);
            float offsetDist = i == 0 ? 0f : radius * (float)GD.RandRange(0.14, 0.38);
            Vector2 spawnPos = position + Vector2.FromAngle(angle) * offsetDist;
            Vector2 outwardVel = i == 0
                ? new Vector2(0f, -8f)
                : Vector2.FromAngle(angle) * (radius * (float)GD.RandRange(0.75, 1.45)) + new Vector2(0f, -12f);

            float startR = (i == 0 ? 12f : (float)GD.RandRange(6f, 10f)) * scale;
            float endR = (i == 0 ? 32f : (float)GD.RandRange(17f, 26f)) * scale;

            SpawnParticleEffect(
                EffectKind.Fireball,
                spawnPos,
                outwardVel,
                startRadius: startR,
                endRadius: endR,
                width: 0f,
                duration: (float)GD.RandRange(0.22, 0.34),
                color: accentColor,
                drag: 5.8f,
                seed: GD.Randf() * Mathf.Tau);
        }

        // 4. 升腾焦黑浓烟团
        int smokeCount = isHeavy ? 10 : 6;
        for (int i = 0; i < smokeCount; i++)
        {
            float angle = i * (Mathf.Tau / smokeCount) + (float)GD.RandRange(-0.4, 0.4);
            float dist = radius * (float)GD.RandRange(0.12, 0.52);
            Vector2 vel = Vector2.FromAngle(angle) * (float)GD.RandRange(38, 105) * scale
                + new Vector2(0f, (float)GD.RandRange(-28, -10));

            SpawnParticleEffect(
                EffectKind.SmokePuff,
                position + Vector2.FromAngle(angle) * dist,
                vel,
                startRadius: (float)GD.RandRange(7f, 12f) * scale,
                endRadius: (float)GD.RandRange(20f, 32f) * scale,
                width: 0f,
                duration: (float)GD.RandRange(0.50, 0.88),
                color: new Color(0.16f, 0.14f, 0.13f, 0.82f),
                drag: 3.4f,
                seed: GD.Randf() * Mathf.Tau);
        }

        // 5. 高速炽热火星拖尾
        int sparkCount = isHeavy ? 18 : 10;
        for (int i = 0; i < sparkCount; i++)
        {
            float angle = GD.Randf() * Mathf.Tau;
            float speed = (float)GD.RandRange(180, 420) * scale;
            SpawnParticleEffect(
                EffectKind.Spark,
                position + Vector2.FromAngle(angle) * (float)GD.RandRange(2f, 10f),
                Vector2.FromAngle(angle) * speed,
                startRadius: (float)GD.RandRange(2.0f, 3.4f),
                endRadius: 0.4f,
                width: (float)GD.RandRange(1.5f, 2.5f),
                duration: (float)GD.RandRange(0.22, 0.46),
                color: GD.Randf() < 0.45f ? new Color(1f, 0.94f, 0.56f) : new Color(1f, 0.56f, 0.18f),
                drag: (float)GD.RandRange(5.2f, 8.2f));
        }

        // 6. 弹跳焦土块与破片
        int debrisCount = isHeavy ? 10 : 5;
        for (int i = 0; i < debrisCount; i++)
        {
            float angle = GD.Randf() * Mathf.Tau;
            float speed = (float)GD.RandRange(65, 195) * scale;
            Color chunkColor = GD.Randf() < 0.35f
                ? new Color(0.46f, 0.34f, 0.24f, 0.95f)
                : new Color(0.14f, 0.11f, 0.09f, 0.95f);

            SpawnParticleEffect(
                EffectKind.Debris,
                position + Vector2.FromAngle(angle) * (float)GD.RandRange(3f, 14f),
                Vector2.FromAngle(angle) * speed,
                startRadius: (float)GD.RandRange(2.2f, 4.2f),
                endRadius: 0f,
                width: 0f,
                duration: (float)GD.RandRange(0.45, 0.72),
                color: chunkColor,
                drag: 2.2f,
                gravity: 480f,
                height: (float)GD.RandRange(2f, 8f),
                velZ: (float)GD.RandRange(95f, 195f),
                angularVel: (float)GD.RandRange(-14f, 14f));
        }
    }

    public void SpawnEnemyHitSparks(Vector2 enemyPos, Vector2 hitDir, bool isFatal)
    {
        int count = isFatal ? 4 : 2;
        float baseAngle = hitDir.Angle();
        for (int i = 0; i < count; i++)
        {
            float angle = baseAngle + (float)GD.RandRange(-0.55, 0.55);
            float speed = (float)GD.RandRange(130, 260);
            Color sparkColor = isFatal && i >= 2
                ? new Color(0.56f, 0.92f, 0.30f)
                : new Color(1f, 0.86f, 0.44f);

            SpawnParticleEffect(
                EffectKind.Spark,
                enemyPos,
                Vector2.FromAngle(angle) * speed,
                startRadius: 2.0f,
                endRadius: 0.4f,
                width: 1.8f,
                duration: (float)GD.RandRange(0.14, 0.26),
                color: sparkColor,
                drag: 7.5f);
        }
    }

    // ==================== 首领 4 秒分段死亡专属特效 ====================

    /// <summary>
    /// 0.00 ~ 0.15s 致命一击瞬间爆裂闪光环与高压火花。
    /// </summary>
    public void SpawnBossFatalHitBurst(Vector2 position, float bodyRadius)
    {
        SpawnParticleEffect(
            EffectKind.BlastFlash,
            position,
            Vector2.Zero,
            startRadius: bodyRadius * 0.72f,
            endRadius: bodyRadius * 1.48f,
            width: 1.2f,
            duration: 0.16f,
            color: Colors.White,
            seed: GD.Randf() * Mathf.Tau);

        SpawnRing(position, bodyRadius * 0.35f, bodyRadius * 2.15f, new Color(1f, 0.96f, 0.82f, 0.96f), 5.6f, 0.26f);

        for (int i = 0; i < 16; i++)
        {
            float angle = i * (Mathf.Tau / 16f) + (float)GD.RandRange(-0.18, 0.18);
            float speed = (float)GD.RandRange(190, 410);
            SpawnParticleEffect(
                EffectKind.Spark,
                position + Vector2.FromAngle(angle) * (bodyRadius * 0.25f),
                Vector2.FromAngle(angle) * speed,
                startRadius: 2.8f,
                endRadius: 0.5f,
                width: 2.4f,
                duration: (float)GD.RandRange(0.24, 0.46),
                color: i % 2 == 0 ? new Color(1f, 0.98f, 0.82f) : new Color(1f, 0.72f, 0.26f),
                drag: 5.2f);
        }
    }

    /// <summary>
    /// 0.45 ~ 2.20s 首领失控阶段持续喷吐的浓烟团与高压火花射流。
    /// </summary>
    public void SpawnBossMalfunctionVent(Vector2 center, float bodyRadius, float heat)
    {
        // 从机体随机裂口喷出浓烟
        int smokeCount = heat > 0.6f ? 3 : heat > 0.25f ? 2 : 1;
        for (int i = 0; i < smokeCount; i++)
        {
            float angle = GD.Randf() * Mathf.Tau;
            float dist = bodyRadius * (float)GD.RandRange(0.18, 0.82);
            Vector2 origin = center + Vector2.FromAngle(angle) * dist + new Vector2(0f, -12f);
            Vector2 vel = Vector2.FromAngle(angle) * (float)GD.RandRange(24, 78)
                + new Vector2((float)GD.RandRange(-22, 22), (float)GD.RandRange(-72, -32));
            float dark = Mathf.Lerp(0.20f, 0.10f, heat);

            SpawnParticleEffect(
                EffectKind.SmokePuff,
                origin,
                vel,
                startRadius: (float)GD.RandRange(7f, 13f) * (0.85f + heat * 0.45f),
                endRadius: (float)GD.RandRange(22f, 38f) * (0.90f + heat * 0.50f),
                width: 0f,
                duration: (float)GD.RandRange(0.52, 0.92),
                color: new Color(dark, dark * 0.9f, dark * 0.85f, 0.78f + heat * 0.14f),
                drag: 2.8f,
                seed: GD.Randf() * Mathf.Tau);
        }

        // 高压电火与熔融火星向四面八方狂喷
        int sparkCount = Mathf.RoundToInt(Mathf.Lerp(3f, 9f, heat));
        float jetBaseAngle = GD.Randf() * Mathf.Tau;
        Vector2 jetOrigin = center + Vector2.FromAngle(jetBaseAngle) * (bodyRadius * (float)GD.RandRange(0.25, 0.85));
        for (int i = 0; i < sparkCount; i++)
        {
            float angle = jetBaseAngle + (float)GD.RandRange(-0.75, 0.75);
            float speed = (float)GD.RandRange(175, 420) * (0.85f + heat * 0.40f);
            Color sparkColor = (i % 3 == 0 || heat > 0.75f && GD.Randf() < 0.45f)
                ? new Color(1f, 0.98f, 0.72f)
                : new Color(1f, 0.52f + heat * 0.16f, 0.14f);

            SpawnParticleEffect(
                EffectKind.Spark,
                jetOrigin,
                Vector2.FromAngle(angle) * speed,
                startRadius: (float)GD.RandRange(1.8, 3.2),
                endRadius: 0.4f,
                width: (float)GD.RandRange(1.7, 2.8),
                duration: (float)GD.RandRange(0.18, 0.40),
                color: sparkColor,
                drag: (float)GD.RandRange(4.8f, 7.6f));
        }
    }

    /// <summary>
    /// 0.80 ~ 2.20s 机体局部连续殉爆：紧凑火球、焦灼裂弧、浓烟与溅射破片。
    /// </summary>
    public void SpawnBossChainExplosion(Vector2 position, float radius, float intensity)
    {
        SpawnRichExplosion(position, radius, new Color(1f, 0.54f + intensity * 0.14f, 0.18f), isHeavy: intensity >= 0.55f, useBrokenShockwave: true);

        int fragCount = intensity >= 0.5f ? 3 : 2;
        for (int i = 0; i < fragCount; i++)
        {
            float angle = GD.Randf() * Mathf.Tau;
            float speed = (float)GD.RandRange(85, 195);
            SpawnParticleEffect(
                EffectKind.BossFragment,
                position,
                Vector2.FromAngle(angle) * speed,
                startRadius: (float)GD.RandRange(1.5f, 2.3f),
                endRadius: 0f,
                width: 0f,
                duration: (float)GD.RandRange(0.55, 0.88),
                color: Colors.White,
                drag: 1.9f,
                gravity: 480f,
                height: (float)GD.RandRange(10f, 24f),
                velZ: (float)GD.RandRange(95f, 185f),
                angularVel: (float)GD.RandRange(-13f, 13f),
                seed: GD.Randf());
        }
    }

    /// <summary>
    /// 2.20 ~ 2.50s 巨型终结爆炸：双层星芒闪光、多重冲击波、巨型火球群、环形浓烟与首波飞散残骸。
    /// </summary>
    public void SpawnBossGiantExplosion(Vector2 position, float bodyRadius)
    {
        float blastRadius = bodyRadius * 2.55f;

        // 1. 双层白热星芒巨闪
        float baseSeed = GD.Randf() * Mathf.Tau;
        SpawnParticleEffect(
            EffectKind.BlastFlash,
            position,
            Vector2.Zero,
            startRadius: blastRadius * 0.72f,
            endRadius: blastRadius * 1.42f,
            width: 1.5f,
            duration: 0.19f,
            color: new Color(1f, 0.86f, 0.42f),
            seed: baseSeed);
        SpawnParticleEffect(
            EffectKind.BlastFlash,
            position,
            Vector2.Zero,
            startRadius: blastRadius * 0.50f,
            endRadius: blastRadius * 1.15f,
            width: 1.2f,
            duration: 0.14f,
            color: Colors.White,
            seed: baseSeed + 0.39f);

        // 2. 多重高速冲击波环 + 焦灼爆裂弧
        SpawnRing(position, 18f, blastRadius * 1.65f, new Color(1f, 0.96f, 0.80f, 0.98f), 10.5f, 0.34f);
        SpawnRing(position, 28f, blastRadius * 2.02f, new Color(1f, 0.62f, 0.20f, 0.82f), 7.2f, 0.48f);
        SpawnRing(position, 12f, blastRadius * 1.22f, new Color(1f, 0.84f, 0.48f, 0.90f), 6.0f, 0.24f);

        SpawnParticleEffect(
            EffectKind.ScorchArc,
            position,
            Vector2.Zero,
            startRadius: blastRadius * 0.20f,
            endRadius: blastRadius * 1.52f,
            width: 6.2f,
            duration: 0.36f,
            color: new Color(1f, 0.78f, 0.30f, 0.94f),
            seed: GD.Randf() * Mathf.Tau);
        SpawnParticleEffect(
            EffectKind.ScorchArc,
            position,
            Vector2.Zero,
            startRadius: blastRadius * 0.32f,
            endRadius: blastRadius * 1.82f,
            width: 4.4f,
            duration: 0.50f,
            color: new Color(0.92f, 0.42f, 0.14f, 0.72f),
            seed: GD.Randf() * Mathf.Tau);

        // 3. 18 团翻涌巨型火球（核心 + 内外两圈爆燃）
        for (int i = 0; i < 18; i++)
        {
            bool isCore = i < 3;
            bool isInner = i < 10;
            float angle = isCore
                ? i * (Mathf.Tau / 3f) + (float)GD.RandRange(-0.3, 0.3)
                : i * (Mathf.Tau / (isInner ? 7f : 8f)) + (float)GD.RandRange(-0.28, 0.28);
            float offsetDist = isCore ? (float)GD.RandRange(0, 14) : bodyRadius * (isInner ? (float)GD.RandRange(0.28, 0.78) : (float)GD.RandRange(0.75, 1.35));
            Vector2 outwardVel = isCore
                ? new Vector2((float)GD.RandRange(-24, 24), (float)GD.RandRange(-28, -8))
                : Vector2.FromAngle(angle) * (float)GD.RandRange(isInner ? 95 : 155, isInner ? 190 : 285) + new Vector2(0f, -18f);

            float startR = isCore ? (float)GD.RandRange(24, 34) : isInner ? (float)GD.RandRange(16, 26) : (float)GD.RandRange(12, 20);
            float endR = isCore ? (float)GD.RandRange(62, 78) : isInner ? (float)GD.RandRange(42, 58) : (float)GD.RandRange(30, 46);

            SpawnParticleEffect(
                EffectKind.Fireball,
                position + Vector2.FromAngle(angle) * offsetDist,
                outwardVel,
                startRadius: startR,
                endRadius: endR,
                width: 0f,
                duration: (float)GD.RandRange(0.38, 0.62),
                color: new Color(1f, 0.54f, 0.14f),
                drag: 4.2f,
                seed: GD.Randf() * Mathf.Tau);
        }

        // 4. 24 团外扩滚滚黑烟环
        for (int i = 0; i < 24; i++)
        {
            float angle = i * (Mathf.Tau / 24f) + (float)GD.RandRange(-0.18, 0.18);
            float dist = bodyRadius * (float)GD.RandRange(0.25, 1.15);
            Vector2 vel = Vector2.FromAngle(angle) * (float)GD.RandRange(85, 220) + new Vector2(0f, (float)GD.RandRange(-46, -12));
            SpawnParticleEffect(
                EffectKind.SmokePuff,
                position + Vector2.FromAngle(angle) * dist,
                vel,
                startRadius: (float)GD.RandRange(14, 24),
                endRadius: (float)GD.RandRange(38, 62),
                width: 0f,
                duration: (float)GD.RandRange(0.75, 1.35),
                color: new Color(0.14f, 0.12f, 0.11f, 0.88f),
                drag: 2.7f,
                seed: GD.Randf() * Mathf.Tau);
        }

        // 5. 52 条四散高能火花射线
        for (int i = 0; i < 52; i++)
        {
            float angle = GD.Randf() * Mathf.Tau;
            float speed = (float)GD.RandRange(240, 620);
            SpawnParticleEffect(
                EffectKind.Spark,
                position + Vector2.FromAngle(angle) * (float)GD.RandRange(4, 28),
                Vector2.FromAngle(angle) * speed,
                startRadius: (float)GD.RandRange(2.4, 4.2),
                endRadius: 0.4f,
                width: (float)GD.RandRange(2.0, 3.6),
                duration: (float)GD.RandRange(0.32, 0.72),
                color: GD.Randf() < 0.48f ? new Color(1f, 0.96f, 0.68f) : new Color(1f, 0.56f, 0.16f),
                drag: (float)GD.RandRange(3.6f, 6.2f));
        }

        // 6. 首波高抛首领装甲碎片与爆裂破片
        SpawnBossFragmentWave(position, bodyRadius, fragmentCount: 16, debrisCount: 22, speedMul: 1.15f, durationMul: 1.05f);
    }

    /// <summary>
    /// 2.34s 二次余波冲击环。
    /// </summary>
    public void SpawnBossAftershock(Vector2 position, float bodyRadius)
    {
        SpawnRing(position, bodyRadius * 0.30f, bodyRadius * 3.45f, new Color(1f, 0.80f, 0.42f, 0.76f), 5.6f, 0.32f);
        SpawnParticleEffect(
            EffectKind.ScorchArc,
            position,
            Vector2.Zero,
            startRadius: bodyRadius * 0.45f,
            endRadius: bodyRadius * 3.10f,
            width: 3.8f,
            duration: 0.34f,
            color: new Color(1f, 0.58f, 0.18f, 0.72f),
            seed: GD.Randf() * Mathf.Tau);
    }

    /// <summary>
    /// 2.50 ~ 3.00s 大量碎片二次喷散，在弹坑四周高抛弹跳并铺散战场。
    /// </summary>
    public void SpawnBossDebrisScatter(Vector2 position, float bodyRadius)
    {
        SpawnBossFragmentWave(position, bodyRadius, fragmentCount: 24, debrisCount: 36, speedMul: 1.0f, durationMul: 1.18f);

        for (int i = 0; i < 18; i++)
        {
            float angle = GD.Randf() * Mathf.Tau;
            float speed = (float)GD.RandRange(110, 290);
            SpawnParticleEffect(
                EffectKind.Spark,
                position + Vector2.FromAngle(angle) * (float)GD.RandRange(8, 36),
                Vector2.FromAngle(angle) * speed,
                startRadius: (float)GD.RandRange(2.0, 3.4),
                endRadius: 0.4f,
                width: (float)GD.RandRange(1.6, 2.6),
                duration: (float)GD.RandRange(0.35, 0.72),
                color: i % 2 == 0 ? new Color(1f, 0.88f, 0.48f) : new Color(1f, 0.44f, 0.14f),
                drag: 3.4f);
        }
    }

    /// <summary>
    /// 重型碎片砸落地面时的溅尘与火星。
    /// </summary>
    public void SpawnBossDebrisGroundImpact(Vector2 position)
    {
        for (int i = 0; i < 3; i++)
        {
            float angle = GD.Randf() * Mathf.Tau;
            SpawnParticleEffect(
                EffectKind.SmokePuff,
                position,
                Vector2.FromAngle(angle) * (float)GD.RandRange(18, 52) + new Vector2(0f, -14f),
                startRadius: (float)GD.RandRange(5f, 8f),
                endRadius: (float)GD.RandRange(14f, 22f),
                width: 0f,
                duration: (float)GD.RandRange(0.42, 0.68),
                color: new Color(0.24f, 0.19f, 0.16f, 0.68f),
                drag: 3.8f,
                seed: GD.Randf() * Mathf.Tau);
        }

        for (int i = 0; i < 4; i++)
        {
            float angle = GD.Randf() * Mathf.Tau;
            SpawnParticleEffect(
                EffectKind.Spark,
                position,
                Vector2.FromAngle(angle) * (float)GD.RandRange(70, 160),
                startRadius: 2.0f,
                endRadius: 0.4f,
                width: 1.8f,
                duration: (float)GD.RandRange(0.18, 0.34),
                color: new Color(1f, 0.68f, 0.24f),
                drag: 5.5f);
        }
    }

    /// <summary>
    /// 2.50 ~ 3.85s 巨型焦坑持续飘散的黑烟与余烬火星。
    /// </summary>
    public void SpawnBossCraterAftermath(Vector2 center, float radius)
    {
        float angle = GD.Randf() * Mathf.Tau;
        float dist = Mathf.Sqrt(GD.Randf()) * radius * 0.65f;
        Vector2 pos = center + Vector2.FromAngle(angle) * dist;

        SpawnParticleEffect(
            EffectKind.SmokePuff,
            pos,
            new Vector2((float)GD.RandRange(-18, 18), (float)GD.RandRange(-48, -22)),
            startRadius: (float)GD.RandRange(9f, 15f),
            endRadius: (float)GD.RandRange(26f, 44f),
            width: 0f,
            duration: (float)GD.RandRange(0.80, 1.30),
            color: new Color(0.15f, 0.13f, 0.12f, 0.60f),
            drag: 1.8f,
            seed: GD.Randf() * Mathf.Tau);

        if (GD.Randf() < 0.72f)
        {
            SpawnParticleEffect(
                EffectKind.Spark,
                pos,
                new Vector2((float)GD.RandRange(-35, 35), (float)GD.RandRange(-95, -45)),
                startRadius: 2.0f,
                endRadius: 0.4f,
                width: 1.8f,
                duration: (float)GD.RandRange(0.35, 0.65),
                color: GD.Randf() < 0.5f ? new Color(1f, 0.78f, 0.28f) : new Color(1f, 0.42f, 0.12f),
                drag: 2.2f);
        }
    }

    private void SpawnBossFragmentWave(
        Vector2 position,
        float bodyRadius,
        int fragmentCount,
        int debrisCount,
        float speedMul,
        float durationMul)
    {
        // 像素风首领装甲碎片（带 2.5D 重力弹跳与余热冷却）
        for (int i = 0; i < fragmentCount; i++)
        {
            float angle = i * (Mathf.Tau / fragmentCount) + (float)GD.RandRange(-0.24, 0.24);
            float speed = (float)GD.RandRange(95, 295) * speedMul;
            float spawnDist = (float)GD.RandRange(4, bodyRadius * 0.65f);
            SpawnParticleEffect(
                EffectKind.BossFragment,
                position + Vector2.FromAngle(angle) * spawnDist,
                Vector2.FromAngle(angle) * speed,
                startRadius: (float)GD.RandRange(1.8f, 3.9f),
                endRadius: 0f,
                width: 0f,
                duration: (float)GD.RandRange(1.05, 1.65) * durationMul,
                color: Colors.White,
                drag: (float)GD.RandRange(1.35f, 2.35f),
                gravity: (float)GD.RandRange(420f, 540f),
                height: (float)GD.RandRange(8f, 32f),
                velZ: (float)GD.RandRange(145f, 320f),
                angularVel: (float)GD.RandRange(-14f, 14f),
                seed: GD.Randf());
        }

        // 焦黑铁片、生物甲壳与焦土破片
        for (int i = 0; i < debrisCount; i++)
        {
            float angle = GD.Randf() * Mathf.Tau;
            float speed = (float)GD.RandRange(85, 340) * speedMul;
            float roll = GD.Randf();
            Color chunkColor = roll < 0.34f
                ? new Color(0.56f, 0.36f, 0.24f, 0.96f)
                : roll < 0.68f
                    ? new Color(0.18f, 0.14f, 0.12f, 0.96f)
                    : new Color(0.42f, 0.44f, 0.28f, 0.95f);

            SpawnParticleEffect(
                EffectKind.Debris,
                position + Vector2.FromAngle(angle) * (float)GD.RandRange(4, bodyRadius * 0.72f),
                Vector2.FromAngle(angle) * speed,
                startRadius: (float)GD.RandRange(2.6, 6.2),
                endRadius: 0f,
                width: 0f,
                duration: (float)GD.RandRange(0.88, 1.50) * durationMul,
                color: chunkColor,
                drag: (float)GD.RandRange(1.45f, 2.45f),
                gravity: (float)GD.RandRange(430f, 560f),
                height: (float)GD.RandRange(4f, 24f),
                velZ: (float)GD.RandRange(125f, 310f),
                angularVel: (float)GD.RandRange(-16f, 16f));
        }
    }

    private void AllocateEffect(
        EffectKind kind,
        Vector2 startPos,
        Vector2 endPos,
        float startRadius,
        float endRadius,
        float width,
        float duration,
        Color color,
        string text = "",
        bool arc = false)
    {
        VisualEffectEntity effect = Effects[_effectCursor];
        _effectCursor = (_effectCursor + 1) % Effects.Length;

        effect.Active = true;
        effect.Kind = kind;
        effect.StartPos = startPos;
        effect.EndPos = endPos;
        effect.Velocity = Vector2.Zero;
        effect.StartRadius = startRadius;
        effect.EndRadius = endRadius;
        effect.Width = width;
        effect.Drag = 0f;
        effect.Gravity = 0f;
        effect.Height = 0f;
        effect.VelZ = 0f;
        effect.Rotation = 0f;
        effect.AngularVel = 0f;
        effect.Seed = 0f;
        effect.Age = 0f;
        effect.Duration = duration;
        effect.Color = color;
        effect.Text = text;
        effect.IsArc = arc;
    }

    private void SpawnParticleEffect(
        EffectKind kind,
        Vector2 position,
        Vector2 velocity,
        float startRadius,
        float endRadius,
        float width,
        float duration,
        Color color,
        float drag = 0f,
        float gravity = 0f,
        float height = 0f,
        float velZ = 0f,
        float angularVel = 0f,
        float seed = 0f)
    {
        VisualEffectEntity effect = Effects[_effectCursor];
        _effectCursor = (_effectCursor + 1) % Effects.Length;

        effect.Active = true;
        effect.Kind = kind;
        effect.StartPos = position;
        effect.EndPos = position;
        effect.Velocity = velocity;
        effect.StartRadius = startRadius;
        effect.EndRadius = endRadius;
        effect.Width = width;
        effect.Drag = drag;
        effect.Gravity = gravity;
        effect.Height = height;
        effect.VelZ = velZ;
        effect.Rotation = GD.Randf() * Mathf.Tau;
        effect.AngularVel = angularVel;
        effect.Seed = seed;
        effect.Age = 0f;
        effect.Duration = duration;
        effect.Color = color;
        effect.Text = "";
        effect.IsArc = false;
    }
}
