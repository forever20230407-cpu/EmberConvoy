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
                or EffectKind.Spark or EffectKind.Debris or EffectKind.AcidDrop)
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

    public void SpawnBeam(Vector2 startPos, Vector2 endPos, Color color, float width, float duration)
    {
        AllocateEffect(EffectKind.Beam, startPos, endPos, 0f, 0f, width, duration, color);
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

    public void SpawnMuzzleBlast(Vector2 muzzle, Vector2 aimDir)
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
                color: new Color(1f, 0.86f, 0.42f),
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
                color: new Color(0.26f, 0.24f, 0.22f, 0.62f),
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
        Vector2 visualPos = projectile.Position + new Vector2(0f, -arcHeight);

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

    private void AllocateEffect(
        EffectKind kind,
        Vector2 startPos,
        Vector2 endPos,
        float startRadius,
        float endRadius,
        float width,
        float duration,
        Color color,
        string text = "")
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
    }
}
