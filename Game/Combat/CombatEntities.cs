using Godot;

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
    AcidGlob = 4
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
    MuzzleFlash = 4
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

    public ProjectileKind Kind;
    public Vector2 Position;
    public Vector2 Velocity;
    public Vector2 TargetPos;

    public float Damage;
    public float Radius;
    public float SplashRadius;
    public float Life;
    public float MaxLife;
    public Color Color;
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
/// 光环波纹、激光束、爆炸闪光与飘字特效实体。
/// </summary>
public sealed class VisualEffectEntity
{
    public bool Active;
    public EffectKind Kind;
    public Vector2 StartPos;
    public Vector2 EndPos;
    public float StartRadius;
    public float EndRadius;
    public float Width;
    public float Age;
    public float Duration;
    public Color Color;
    public string Text = "";
}
