using System.Collections.Generic;
using Godot;
using ConvoyArena.Combat;

namespace ConvoyArena.Data;

/// <summary>
/// 直射/扇形/追踪投射物齐射规格（用于机枪、转管机炮、霰弹与追踪导弹）。
/// 修改此处的 <see cref="Speed"/>、<see cref="Count"/>、<see cref="SpreadRad"/>、<see cref="LifeSec"/> 等参数即可直接调整手感。
/// </summary>
public sealed record ProjectileVolleySpec
{
    public required ProjectileKind Kind { get; init; }
    /// <summary>单次开火发射的弹丸数量（支持 1 及以上任意数量）。</summary>
    public int Count { get; init; } = 1;
    /// <summary>弹丸飞行速度（像素/秒）。</summary>
    public float Speed { get; init; } = 500f;
    /// <summary>弹丸碰撞与绘制半径（像素）。</summary>
    public float Radius { get; init; } = 3.0f;
    /// <summary>最长存活时间（秒）；最大射程约为 Speed * LifeSec。</summary>
    public float LifeSec { get; init; } = 0.65f;
    /// <summary>命中时的固定溅射半径（<= 1 视为单体命中）。</summary>
    public float SplashRadius { get; init; } = 0f;
    /// <summary>是否改用单位实例的手动溅射半径（受主炮升阶加成）；设为 false 时强制采用 <see cref="SplashRadius"/>。</summary>
    public bool UseUnitSplashRadius { get; init; } = false;
    /// <summary>扇形半张角（弧度），多发弹丸将在 [-SpreadRad, +SpreadRad] 内均匀分布。</summary>
    public float SpreadRad { get; init; } = 0f;
    /// <summary>每发弹丸叠加的随机散布抖动（弧度）。</summary>
    public float JitterRad { get; init; } = 0f;
    /// <summary>平行多管侧向半宽偏移（像素）；> 0 时炮弹从左右平行炮口射出。</summary>
    public float BarrelSideOffset { get; init; } = 0f;
    /// <summary>相对武器基础伤害的倍率（例如联装副导弹按主光束伤害比例结算）。</summary>
    public float DamageMul { get; init; } = 1f;
    /// <summary>溅射爆炸击退力度（仅在发生范围溅射时生效）。</summary>
    public float Knockback { get; init; } = CombatConfig.Explosion.DefaultKnockback;
    /// <summary>是否自动追踪附近敌人（追踪半径与转向速率见 <see cref="CombatConfig.Projectile"/>）。</summary>
    public bool Homing { get; init; } = false;
    public Color Color { get; init; } = Colors.White;
}

/// <summary>
/// 曲射抛物线迫击炮弹道规格。
/// </summary>
public sealed record MortarArcSpec
{
    /// <summary>水平参考飞行速度（像素/秒），用于根据距离计算飞行时长。</summary>
    public required float Speed { get; init; }
    /// <summary>最短飞行时间（秒）。</summary>
    public required float MinFlightSec { get; init; }
    /// <summary>最长飞行时间（秒）。</summary>
    public required float MaxFlightSec { get; init; }
    /// <summary>弹体尺寸半径（像素）。</summary>
    public float Radius { get; init; } = 5.5f;
    /// <summary>落地爆炸溅射半径（像素）。</summary>
    public float SplashRadius { get; init; } = 72f;
    /// <summary>是否改用主炮实例的手动溅射半径（受升阶加成）。</summary>
    public bool UseUnitSplashRadius { get; init; } = false;
    /// <summary>落地爆炸击退力度。</summary>
    public float Knockback { get; init; } = CombatConfig.Explosion.DefaultKnockback;
    /// <summary>落地爆炸垂直击飞速度（> 0 时将敌人抛向空中）。</summary>
    public float LaunchVelZ { get; init; } = 0f;
    /// <summary>是否允许元素增益触发落地连锁闪电。</summary>
    public bool AllowChainLightning { get; init; } = false;
    /// <summary>是否按主车重炮规格播放强力爆炸特效、顿帧与镜头冲击。</summary>
    public bool IsHeavyArtillery { get; init; } = false;
    public Color Color { get; init; } = new(1f, 0.56f, 0.18f);
}

/// <summary>
/// 激光/电弧光束攻击规格（支持直线穿透光束与单体锁定光束）。
/// </summary>
public sealed record BeamAttackSpec
{
    /// <summary>光束绘制宽度（像素）。</summary>
    public float VisualWidth { get; init; } = 3.0f;
    /// <summary>光束视觉持续时间（秒）。</summary>
    public float DurationSec { get; init; } = 0.16f;
    /// <summary>直线穿透判定半宽（像素）；> 0 时沿射程全线穿透，= 0 时仅命中锁定目标。</summary>
    public float PiercingHalfWidth { get; init; } = 0f;
    /// <summary>是否强制点燃敌人（无视 BuffElementLevel）。</summary>
    public bool ForceIgnite { get; init; } = false;
    /// <summary>是否附加减速效果。</summary>
    public bool ApplySlow { get; init; } = false;
    /// <summary>武器自带的连锁闪电跳跃次数。</summary>
    public int BaseChainJumps { get; init; } = 0;
    /// <summary>拥有雷链增益（BuffElementLevel >= 2）时的连锁闪电跳跃次数。</summary>
    public int BuffedChainJumps { get; init; } = 0;
    /// <summary>连锁闪电首跳继承伤害倍率。</summary>
    public float ChainDamageMul { get; init; } = CombatConfig.ChainLightning.DefaultDamageMul;
    public Color Color { get; init; } = Colors.White;
}

/// <summary>
/// 以自身为中心的径向脉冲冲击波规格（如聚变反应堆 EMP 脉冲）。
/// </summary>
public sealed record RadialPulseSpec
{
    public float StartRadius { get; init; } = 16f;
    /// <summary>实际冲击波半径 = 武器射程 * RangeRatio。</summary>
    public float RangeRatio { get; init; } = 0.72f;
    public float RingWidth { get; init; } = 4.2f;
    public float DurationSec { get; init; } = 0.34f;
    public float Knockback { get; init; } = 90f;
    public bool ForceIgnite { get; init; } = false;
    public bool ApplySlow { get; init; } = true;
    public Color RingColor { get; init; } = Colors.White;

    /// <summary>> 0 时在释放瞬间叠加一层中心爆闪。</summary>
    public float FlashStartRadius { get; init; } = 0f;
    public float FlashRangeRatio { get; init; } = 0f;
    public float FlashDurationSec { get; init; } = 0f;
    public Color FlashColor { get; init; } = Colors.Transparent;
}

/// <summary>
/// 指向落点的定点电磁震爆规格（主车手动技能 EmpNovaBurst）。
/// </summary>
public sealed record TargetedNovaSpec
{
    public float BeamWidth { get; init; } = 3.6f;
    public float BeamDurationSec { get; init; } = 0.16f;
    public Color BeamColor { get; init; } = new(1f, 0.88f, 0.36f, 0.92f);

    public float FlashStartRadius { get; init; } = 14f;
    public float FlashRadiusRatio { get; init; } = 0.52f;
    public float FlashDurationSec { get; init; } = 0.24f;
    public Color FlashColor { get; init; } = new(0.42f, 0.95f, 1f, 0.45f);

    public float OuterRingStartRadius { get; init; } = 12f;
    public float OuterRingWidth { get; init; } = 4.8f;
    public float OuterRingDurationSec { get; init; } = 0.32f;
    public Color OuterRingColor { get; init; } = new(0.45f, 0.96f, 1f, 0.95f);

    public float InnerRingStartRadius { get; init; } = 8f;
    public float InnerRingRadiusRatio { get; init; } = 0.72f;
    public float InnerRingWidth { get; init; } = 3.0f;
    public float InnerRingDurationSec { get; init; } = 0.26f;
    public Color InnerRingColor { get; init; } = new(1f, 0.86f, 0.36f, 0.85f);

    public float Knockback { get; init; } = 220f;
    public float LaunchVelZ { get; init; } = 0f;
    public bool ApplySlow { get; init; } = true;
    public bool TriggerChain { get; init; } = true;

    public float CraterRadiusRatio { get; init; } = 0.32f;
    public float CraterMaxAgeSec { get; init; } = 10f;
    public float HitShake { get; init; } = 0.36f;
    public int HitstopKillThreshold { get; init; } = 2;
    public float HitstopSec { get; init; } = 0.032f;
}

/// <summary>
/// 自动武器攻击模式的完整弹道/效果组合规格。
/// 可自由组合 Volley、Mortar、Beam、Pulse（例如 LaserMissile 同时配置 Beam + Volley）。
/// </summary>
public sealed record WeaponFireSpec
{
    public ProjectileVolleySpec? Volley { get; init; }
    public MortarArcSpec? Mortar { get; init; }
    public BeamAttackSpec? Beam { get; init; }
    public RadialPulseSpec? Pulse { get; init; }
    public bool PlayWeaponFireAudio { get; init; } = true;
}

/// <summary>
/// 主车手动技能开火音效通道。
/// </summary>
public enum ManualAudioKind
{
    ManualCannon = 0,
    WeaponFire = 1,
    ShockwaveAtTarget = 2
}

/// <summary>
/// 主车左键手动开火模式的完整弹道与手感反馈规格。
/// </summary>
public sealed record ManualAttackSpec
{
    public ProjectileVolleySpec? Volley { get; init; }
    public MortarArcSpec? Mortar { get; init; }
    public BeamAttackSpec? Beam { get; init; }
    public TargetedNovaSpec? TargetedNova { get; init; }

    public float TurretRecoil { get; init; } = 4.2f;
    public float FireShake { get; init; } = 0.20f;
    public float CameraPunchForce { get; init; } = 0f;
    public float CameraPunchZoom { get; init; } = 0f;

    public ManualAudioKind AudioKind { get; init; } = ManualAudioKind.ManualCannon;
    public WeaponPattern WeaponAudioPattern { get; init; } = WeaponPattern.MainFlak;
}

/// <summary>
/// 全量武器弹道与手动主炮技能数值表。
/// 以后调整任意武器的子弹速度、弹丸数量、散射角度、弹道存活时间、导弹速度或溅射范围，均在此处修改。
/// （注：各零件的基础伤害、射速冷却、射程与耗电仍在 <see cref="PartCatalog"/> 中配置。）
/// </summary>
public static class WeaponConfig
{
    private static readonly Dictionary<WeaponPattern, WeaponFireSpec> AutoWeapons = new()
    {
        // ==================== 霰弹 / 近防武器 ====================
        [WeaponPattern.MainFlak] = new WeaponFireSpec
        {
            Volley = new ProjectileVolleySpec
            {
                Kind = ProjectileKind.Pellet,
                Count = 2,
                Speed = 220f,
                Radius = 3.2f,
                LifeSec = 0.45f,
                SpreadRad = 0.11f,
                Color = new Color(1f, 0.78f, 0.34f)
            }
        },
        [WeaponPattern.SawFlak] = new WeaponFireSpec
        {
            Volley = new ProjectileVolleySpec
            {
                Kind = ProjectileKind.Pellet,
                Count = 2,
                Speed = 220f,
                Radius = 3.2f,
                LifeSec = 0.45f,
                SpreadRad = 0.11f,
                Color = new Color(1f, 0.78f, 0.34f)
            }
        },
        [WeaponPattern.SawShock] = new WeaponFireSpec
        {
            Volley = new ProjectileVolleySpec
            {
                Kind = ProjectileKind.Pellet,
                Count = 3,
                Speed = 230f,
                Radius = 3.8f,
                SplashRadius = 28f,
                LifeSec = 0.50f,
                SpreadRad = 0.14f,
                Color = new Color(1f, 0.58f, 0.22f)
            }
        },

        // ==================== 曲射迫击炮 ====================
        [WeaponPattern.SawMortar] = new WeaponFireSpec
        {
            Mortar = new MortarArcSpec
            {
                Speed = 150f,
                MinFlightSec = 0.30f,
                MaxFlightSec = 0.85f,
                Radius = 5.5f,
                SplashRadius = 72f,
                Knockback = CombatConfig.Explosion.DefaultKnockback,
                Color = new Color(1f, 0.48f, 0.18f)
            }
        },

        // ==================== 机枪 / 转管机炮 ====================
        [WeaponPattern.TwinMachineGun] = new WeaponFireSpec
        {
            Volley = new ProjectileVolleySpec
            {
                Kind = ProjectileKind.Bullet,
                Count = 2,
                BarrelSideOffset = 3.5f,
                Speed = 280f,
                Radius = 2.8f,
                LifeSec = 0.65f,
                Color = new Color(1f, 0.94f, 0.55f)
            }
        },
        [WeaponPattern.GatlingFan] = new WeaponFireSpec
        {
            Volley = new ProjectileVolleySpec
            {
                Kind = ProjectileKind.Bullet,
                Count = 3,
                Speed = 300f,
                Radius = 3.0f,
                LifeSec = 0.68f,
                SpreadRad = 0.085f,
                JitterRad = 0.025f,
                Color = new Color(0.86f, 1f, 0.48f)
            }
        },

        // ==================== 激光 + 追踪导弹联装 ====================
        [WeaponPattern.LaserMissile] = new WeaponFireSpec
        {
            Beam = new BeamAttackSpec
            {
                PiercingHalfWidth = 14f,
                VisualWidth = 4.5f,
                DurationSec = 0.16f,
                BuffedChainJumps = 2,
                ChainDamageMul = 0.45f,
                Color = new Color(0.38f, 0.96f, 1f, 0.95f)
            },
            Volley = new ProjectileVolleySpec
            {
                Kind = ProjectileKind.Missile,
                Count = 2,
                Speed = 320f,
                DamageMul = 0.85f,
                Radius = 4.2f,
                SplashRadius = 46f,
                LifeSec = 1.35f,
                SpreadRad = 0.42f,
                Homing = true,
                Color = new Color(1f, 0.52f, 0.24f)
            }
        },

        // ==================== 电弧 / 脉冲 / 光束 ====================
        [WeaponPattern.ArcZap] = new WeaponFireSpec
        {
            Beam = new BeamAttackSpec
            {
                VisualWidth = 2.6f,
                DurationSec = 0.13f,
                ApplySlow = true,
                BuffedChainJumps = 2,
                ChainDamageMul = 0.55f,
                Color = new Color(1f, 0.88f, 0.32f, 0.95f)
            }
        },
        [WeaponPattern.EmpPulse] = new WeaponFireSpec
        {
            Pulse = new RadialPulseSpec
            {
                StartRadius = 16f,
                RangeRatio = 0.72f,
                RingWidth = 4.2f,
                DurationSec = 0.34f,
                Knockback = 90f,
                ApplySlow = true,
                RingColor = new Color(0.44f, 0.94f, 1f, 0.88f)
            },
            PlayWeaponFireAudio = false
        },
        [WeaponPattern.PlasmaOverload] = new WeaponFireSpec
        {
            Pulse = new RadialPulseSpec
            {
                StartRadius = 20f,
                RangeRatio = 0.78f,
                RingWidth = 5.5f,
                DurationSec = 0.38f,
                Knockback = 185f,
                ForceIgnite = true,
                ApplySlow = true,
                RingColor = new Color(0.35f, 1f, 0.86f, 0.94f),
                FlashStartRadius = 16f,
                FlashRangeRatio = 0.40f,
                FlashDurationSec = 0.24f,
                FlashColor = new Color(0.32f, 0.96f, 0.86f, 0.38f)
            },
            PlayWeaponFireAudio = false
        },
        [WeaponPattern.MedicBeam] = new WeaponFireSpec
        {
            Beam = new BeamAttackSpec
            {
                VisualWidth = 2.4f,
                DurationSec = 0.13f,
                Color = new Color(0.36f, 1f, 0.74f, 0.92f)
            }
        },
        [WeaponPattern.BurnBeam] = new WeaponFireSpec
        {
            Beam = new BeamAttackSpec
            {
                VisualWidth = 3.4f,
                DurationSec = 0.16f,
                ForceIgnite = true,
                BaseChainJumps = 1,
                ChainDamageMul = 0.40f,
                Color = new Color(0.45f, 1f, 0.82f, 0.95f)
            }
        },
        [WeaponPattern.PrismChain] = new WeaponFireSpec
        {
            Beam = new BeamAttackSpec
            {
                VisualWidth = 4.0f,
                DurationSec = 0.18f,
                ForceIgnite = true,
                BaseChainJumps = 3,
                ChainDamageMul = 0.70f,
                Color = new Color(0.62f, 1f, 0.90f, 0.96f)
            }
        }
    };

    private static readonly Dictionary<ManualFireMode, ManualAttackSpec> ManualAttacks = new()
    {
        [ManualFireMode.MortarArtillery] = new ManualAttackSpec
        {
            Mortar = new MortarArcSpec
            {
                Speed = GameConfig.ManualAttackShellSpeed,       // 默认 360，可直接在 GameConfig 或此处调整
                MinFlightSec = GameConfig.ManualAttackMinFlightSec,
                MaxFlightSec = GameConfig.ManualAttackMaxFlightSec,
                Radius = 5.5f,
                SplashRadius = GameConfig.ManualAttackSplashRadius,
                UseUnitSplashRadius = true,
                Knockback = GameConfig.ManualAttackKnockback,
                LaunchVelZ = GameConfig.ManualAttackLaunchVelZ,
                AllowChainLightning = true,
                IsHeavyArtillery = true,
                Color = new Color(1f, 0.56f, 0.18f)
            },
            TurretRecoil = 4.2f,
            FireShake = 0.20f,
            CameraPunchForce = 2.4f,
            CameraPunchZoom = 0.012f,
            AudioKind = ManualAudioKind.ManualCannon
        },
        [ManualFireMode.GatlingBarrage] = new ManualAttackSpec
        {
            Volley = new ProjectileVolleySpec
            {
                Kind = ProjectileKind.Bullet,
                Count = 3,
                Speed = 660f,
                Radius = 3.4f,
                LifeSec = 0.65f,
                UseUnitSplashRadius = true,
                SpreadRad = 0.06f,
                JitterRad = 0.02f,
                Color = new Color(0.86f, 1f, 0.48f)
            },
            TurretRecoil = 2.4f,
            FireShake = 0.10f,
            AudioKind = ManualAudioKind.WeaponFire,
            WeaponAudioPattern = WeaponPattern.GatlingFan
        },
        [ManualFireMode.IonRailBeam] = new ManualAttackSpec
        {
            Beam = new BeamAttackSpec
            {
                PiercingHalfWidth = 20f,
                VisualWidth = 6.5f,
                DurationSec = 0.20f,
                Color = new Color(0.28f, 0.96f, 1f, 0.98f)
            },
            Volley = new ProjectileVolleySpec
            {
                Kind = ProjectileKind.Missile,
                Count = 2,
                Speed = 350f,
                DamageMul = 0.55f,
                Radius = 4.5f,
                LifeSec = 1.30f,
                UseUnitSplashRadius = true,
                SpreadRad = 0.36f,
                Homing = true,
                Color = new Color(0.32f, 0.94f, 1f)
            },
            TurretRecoil = 4.2f,
            FireShake = 0.24f,
            CameraPunchForce = 2.8f,
            CameraPunchZoom = 0.015f,
            AudioKind = ManualAudioKind.WeaponFire,
            WeaponAudioPattern = WeaponPattern.LaserMissile
        },
        [ManualFireMode.EmpNovaBurst] = new ManualAttackSpec
        {
            TargetedNova = new TargetedNovaSpec
            {
                BeamWidth = 3.6f,
                BeamDurationSec = 0.16f,
                BeamColor = new Color(1f, 0.88f, 0.36f, 0.92f),
                FlashStartRadius = 14f,
                FlashRadiusRatio = 0.52f,
                FlashDurationSec = 0.24f,
                FlashColor = new Color(0.42f, 0.95f, 1f, 0.45f),
                OuterRingStartRadius = 12f,
                OuterRingWidth = 4.8f,
                OuterRingDurationSec = 0.32f,
                OuterRingColor = new Color(0.45f, 0.96f, 1f, 0.95f),
                InnerRingStartRadius = 8f,
                InnerRingRadiusRatio = 0.72f,
                InnerRingWidth = 3.0f,
                InnerRingDurationSec = 0.26f,
                InnerRingColor = new Color(1f, 0.86f, 0.36f, 0.85f),
                Knockback = 220f,
                LaunchVelZ = 0f,
                ApplySlow = true,
                TriggerChain = true,
                CraterRadiusRatio = 0.32f,
                CraterMaxAgeSec = 10f,
                HitShake = 0.36f,
                HitstopKillThreshold = 2,
                HitstopSec = 0.032f
            },
            TurretRecoil = 4.2f,
            FireShake = 0.22f,
            AudioKind = ManualAudioKind.ShockwaveAtTarget
        }
    };

    public static WeaponFireSpec GetAutoWeapon(WeaponPattern pattern)
    {
        return AutoWeapons.TryGetValue(pattern, out WeaponFireSpec? spec)
            ? spec
            : AutoWeapons[WeaponPattern.MainFlak];
    }

    public static ManualAttackSpec GetManualAttack(ManualFireMode mode)
    {
        return ManualAttacks.TryGetValue(mode, out ManualAttackSpec? spec)
            ? spec
            : ManualAttacks[ManualFireMode.MortarArtillery];
    }
}
