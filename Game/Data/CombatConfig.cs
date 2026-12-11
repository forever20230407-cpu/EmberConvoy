using Godot;

namespace ConvoyArena.Data;

/// <summary>
/// 战斗系统通用数值配置中心：集中管理对象池容量、炮塔操控、弹道追踪、爆炸击退、
/// 连锁闪电、车体冲撞、酸液腐蚀、敌人特殊技能反制以及废铁磁吸等平衡参数。
/// 单武器/手动技能的弹速、弹数、散射与溅射规格见 <see cref="WeaponConfig"/>。
/// </summary>
public static class CombatConfig
{
    /// <summary>
    /// 战斗对象池容量上限。
    /// </summary>
    public static class Pool
    {
        public const int MaxProjectiles = 320;
        public const int MaxScraps = 300;
        public const int MaxAcidPools = 40;
        public const int MaxEffects = 960;
    }

    /// <summary>
    /// 炮塔转向速率、射速/冷却下限、开火后坐力与挂点几何参数。
    /// </summary>
    public static class Turret
    {
        public const float AutoIdleReturnLerp = 5.0f;
        public const float TractorAutoAimLerp = 15.0f;
        public const float CarriageAutoAimLerp = 16.0f;
        public const float ManualHoldAimLerp = 22.0f;
        public const float ManualActiveAimLerp = 28.0f;

        public const float AutoMinFireRateMul = 0.45f;
        public const float AutoMinFireIntervalSec = 0.06f;
        public const float ManualMinFireRateMul = 0.50f;
        public const float ManualMinCooldownSec = 0.10f;
        public const float ManualTargetArenaMargin = 12f;

        public const float TractorAutoRecoil = 2.6f;
        public const float CarriageRotatingRecoil = 2.4f;
        public const float CarriageFixedRecoil = 1.0f;

        public const float CarriageSocketWorldScale = 8.5f;
        public const float CarriageMuzzleBaseOffset = 7.5f;
        public const float CarriageMuzzleOffsetPerTier = 1.8f;
    }

    /// <summary>
    /// 投射物通用飞行、追踪导弹转向、越界销毁与抛物线弹道视觉高度参数。
    /// </summary>
    public static class Projectile
    {
        public const float HomingSeekRange = 260f;
        public const float HomingTurnRate = 7.5f;
        public const float ArenaDespawnMargin = -24f;
        public const float HitQueryPadding = 16f;

        public const float ManualArtilleryArcHeight = 52f;
        public const float AutoMortarArcHeight = 46f;
        public const float AcidGlobArcHeight = 36f;

        public const float ManualArtilleryTrailIntervalSec = 0.022f;
        public const float AutoMortarTrailIntervalSec = 0.036f;
        public const float AcidGlobTrailIntervalSec = 0.055f;
    }

    /// <summary>
    /// 范围爆炸溅射、击退衰减、弹坑尺寸与重炮反馈（顿帧/震屏/镜头冲击）参数。
    /// </summary>
    public static class Explosion
    {
        public const float DefaultKnockback = 180f;
        public const float QueryPadding = 16f;

        public const float RadialFalloffMaxDistanceRatio = 0.72f;
        public const float RadialFalloffWeight = 0.45f;
        public const float MinEnemyMass = 0.65f;

        public const float LaunchVelZScaleMin = 0.85f;
        public const float LaunchVelZScaleMax = 1.20f;
        public const float LaunchSpinMin = -14f;
        public const float LaunchSpinMax = 14f;

        public const float KnockbackStaggerBaseSec = 0.20f;
        public const float KnockbackStaggerRadialBonusSec = 0.12f;
        public const float KnockbackStaggerMinSec = 0.18f;
        public const float KnockbackStaggerMaxSec = 0.34f;

        public const float HeavyCraterRadiusRatio = 0.62f;
        public const float NormalCraterRadiusRatio = 0.48f;
        public const float HeavyCraterMaxAgeSec = 20f;
        public const float NormalCraterMaxAgeSec = 14f;

        public const float AutoMortarShake = 0.32f;

        public const int ArtilleryMultiKillThreshold = 2;
        public const float ArtilleryHitstopMultiKillSec = 0.056f;
        public const float ArtilleryHitstopHitSec = 0.042f;
        public const float ArtilleryHitstopMissSec = 0.024f;
        public const float ArtilleryShakeMultiKill = 0.78f;
        public const float ArtilleryShakeHit = 0.68f;
        public const float ArtilleryShakeMiss = 0.54f;
        public const float ArtilleryPunchPushHit = 6.4f;
        public const float ArtilleryPunchPushMiss = 4.2f;
        public const float ArtilleryZoomPunchHit = 0.042f;
        public const float ArtilleryZoomPunchMiss = 0.024f;
    }

    /// <summary>
    /// 元素连锁闪电的索敌半径、默认跳数与伤害衰减参数。
    /// </summary>
    public static class ChainLightning
    {
        public const float SearchRange = 125f;
        public const int DefaultJumps = 2;
        public const float DefaultDamageMul = 0.45f;
        public const float JumpDamageDecay = 0.80f;
        public const float BeamWidth = 2.5f;
        public const float BeamDurationSec = 0.14f;
        public static readonly Color BeamColor = new(0.54f, 0.94f, 1f, 0.95f);
    }

    /// <summary>
    /// 车体冲撞判定、甩尾绞杀半径、撞击伤害/击飞倍率与非冲撞接触伤害参数。
    /// </summary>
    public static class Ram
    {
        public const float NormalExtraRadius = 3.0f;
        public const float WhipExtraRadiusBase = 14.0f;
        public const float WhipExtraRadiusPerTier = 4.0f;
        public const float QueryPadding = 16.0f;

        public const float MainTractorMinClosingSpeed = 52f;
        public const float WhipSpecialistMinClosingSpeed = 68f;
        public const float NitroMinClosingSpeed = 58f;

        public const float EnemyContactDamageCooldownSec = 0.65f;
        public const float EnemyContactPushbackDist = 6.0f;

        public const float SpeedScaleRefSpeed = 120f;
        public const float SpeedScaleMin = 0.75f;
        public const float SpeedScaleMax = 1.85f;
        public const float WhipDamageMul = 1.45f;
        public const float NitroBaseDamageMul = 1.30f;
        public const float NitroKnockbackMul = 1.25f;

        public const float MinEnemyMass = 0.60f;
        public const float LaunchVelocityInheritWeight = 0.55f;
        public const float LaunchVelZMin = 125f;
        public const float LaunchVelZMax = 195f;
        public const float LaunchSpinMin = -16f;
        public const float LaunchSpinMax = 16f;
        public const float UnitBounceVelZ = 26f;

        public const float ShakeBrute = 0.24f;
        public const float ShakeCharger = 0.18f;
        public const float ShakeWhip = 0.14f;
        public const float ShakeNormal = 0.09f;
    }

    /// <summary>
    /// 酸液喷吐弹道与地面持续腐蚀池参数。
    /// </summary>
    public static class Acid
    {
        public const float GlobSpeed = 230f;
        public const float GlobMinFlightSec = 0.35f;
        public const float GlobMaxFlightSec = 1.00f;
        public const float GlobRadius = 4.5f;
        public const float PoolRadius = 40f;
        public const float PoolDurationSec = 4.5f;
        public const float DamageTickIntervalSec = 0.45f;
        public const float UnitRadiusFactor = 0.60f;

        public const float AmbientVfxMinRemainingSec = 0.55f;
        public const int AmbientVfxDensePoolThreshold = 4;
        public const float AmbientVfxDenseIntervalSec = 0.085f;
        public const float AmbientVfxNormalIntervalSec = 0.14f;

        public static readonly Color GlobColor = new(0.54f, 1f, 0.24f);
    }

    /// <summary>
    /// 自爆怪殉爆与冲锋者高速撞击的交互与反馈参数。
    /// </summary>
    public static class EnemySpecial
    {
        public const float BoomerUnitRadiusFactor = 0.50f;
        public const float BoomerArmoredDamageRatio = 0.55f;
        public const float BoomerDetonateShake = 0.32f;
        public const float BoomerTextCooldownSec = 0.35f;
        public static readonly Color BoomerExplosionColor = new(1f, 0.42f, 0.14f, 0.95f);

        public const float ChargerDashHitExtraRadius = 2.0f;
        public const float ChargerFallbackDamage = 36f;
        public const float ChargerImpactBounceVelZ = 40f;
        public const float ChargerImpactHitFlashSec = 0.16f;
        public const float ChargerImpactReboundSpeed = 115f;
        public const float ChargerImpactShake = 0.36f;
        public const float ChargerImpactPunchForce = 5.5f;
        public const float ChargerImpactPunchZoom = 0.024f;
        public const float ChargerImpactHitstopSec = 0.032f;
        public const float ChargerWallCrashShake = 0.18f;
    }

    /// <summary>
    /// 战场废铁掉落散布、地面阻力、拾取判定与磁吸拉扯速度参数。
    /// </summary>
    public static class Scrap
    {
        public const float ArenaMargin = 10f;
        public const float GroundDrag = 6.5f;
        public const float PickupRadius = 26f;
        public const float MagnetMinSpeed = 170f;
        public const float MagnetMaxSpeed = 440f;
        public const float DropScatterSpeedMin = 25f;
        public const float DropScatterSpeedMax = 70f;
        public const float DropPushMaxSpeed = 60f;
    }
}
