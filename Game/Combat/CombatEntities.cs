using Godot;
using ConvoyArena.Convoy;

namespace ConvoyArena.Combat;

/// <summary>
/// 投射物类型。
/// </summary>
public enum ProjectileKind
{
    Bullet = 0,
    Pellet = 1,
    Missile = 2,
    MortarShell = 3,
    AcidGlob = 4,
    SiegeBio,
    SiegeHeavy,
    SiegeSpore,
    SiegeMine
}

/// <summary>
/// 瞬时战斗视觉特效类型。
/// </summary>
public enum EffectKind
{
    Ring = 0,
    Beam = 1,
    Explosion = 2,
    FloatingText = 3,
    MuzzleFlash = 4,
    BlastFlash = 5,
    Fireball = 6,
    SmokePuff = 7,
    Spark = 8,
    Debris = 9,
    ToxicGas = 10,
    AcidDrop = 11,
    ScorchArc = 12,
    BossFragment = 13
}

/// <summary>
/// 弹道对象池中的单个投射物实体。
/// </summary>
public sealed class ProjectileEntity
{
    public bool Active;
    public bool IsEnemy;
    public bool ApplyBurn;
    public bool ApplyChainLightning;
    public bool Homing;
    public bool IsManualArtillery;
    internal ManualSalvo? Salvo;

    public ProjectileKind Kind;
    public Vector2 StartPos;
    public Vector2 Position;
    public Vector2 Velocity;
    public Vector2 TargetPos;
    public Vector2 LaunchVisualOffset;

    public float Damage;
    public float Radius;
    public float SplashRadius;
    public float Knockback;
    public float LaunchVelZ;
    public float Life;
    public float MaxLife;
    public float TrailTimer;
    public float MineFuse;
    public bool IsBossRound => Kind is >= ProjectileKind.SiegeBio and <= ProjectileKind.SiegeMine;
    public Color Color;
}

// 一次扳机只创建一份回收额度。光束、并行弹和延迟命中的副弹共享；
// 自动武器、灼烧、殉爆、雷链和尾厢回声从不携带它。
internal sealed class ManualSalvo(ConvoyController convoy, float paid)
{
    public ConvoyController Convoy { get; } = convoy;
    public float Remaining = paid * .8f;
}

internal struct Cinder
{
    public const float Lifetime = 3f;
    public float Remaining, Radius, Damage;
    public Vector2 Position;
    public float Angle;
    public bool Slow, Ignite, Chain;
    public readonly float TriggerRadius => Radius * .6f;
}

/// <summary>
/// 战场掉落的废铁拾取物实体。
/// </summary>
public sealed class ScrapDropEntity
{
    public bool Active;
    public Vector2 Position;
    public Vector2 Velocity;
    public float Angle;
    public float Age;
    public int Value;
}

/// <summary>
/// 酸液喷吐怪落地后残留的持续腐蚀池实体。
/// </summary>
public sealed class AcidPoolEntity
{
    public bool Active;
    public Vector2 Position;
    public float Radius;
    public float DamagePerSec;
    public float Age;
    public float Duration;
    public float Seed;
}

/// <summary>
/// 光环波纹、激光束、多阶段爆炸、烟雾、火星、碎石与飘字特效实体。
/// </summary>
public sealed class VisualEffectEntity
{
    public bool Active;
    public EffectKind Kind;
    public bool IsArc;
    public Vector2 StartPos;
    public Vector2 EndPos;
    public Vector2 Velocity;
    public float StartRadius;
    public float EndRadius;
    public float Width;
    public float Drag;
    public float Gravity;
    public float Height;
    public float VelZ;
    public float Rotation;
    public float AngularVel;
    public float Seed;
    public float Age;
    public float Duration;
    public Color Color;
    public string Text = "";
}
