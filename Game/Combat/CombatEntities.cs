using Godot;

namespace ConvoyArena.Combat;

public enum ProjectileKind
{
    Bullet = 0,
    Pellet = 1,
    Missile = 2,
    MortarShell = 3,
    AcidGlob = 4
}

public enum EffectKind
{
    Ring = 0,
    Beam = 1,
    Explosion = 2,
    FloatingText = 3,
    MuzzleFlash = 4
}

public sealed class ProjectileEntity
{
    public bool Active;
    public bool IsEnemy;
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
    public bool ApplyBurn;
    public bool ApplyChainLightning;
    public bool Homing;
}

public sealed class ScrapDropEntity
{
    public bool Active;
    public Vector2 Position;
    public Vector2 Velocity;
    public float Angle;
    public int Value;
    public float Age;
}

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
