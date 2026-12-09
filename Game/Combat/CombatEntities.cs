using Godot;

namespace ConvoyArena.Combat;

public enum ProjectileKind { Bullet = 0, Pellet = 1, Missile = 2, MortarShell = 3, AcidGlob = 4 }
public enum EffectKind { Ring = 0, Beam = 1, Explosion = 2, FloatingText = 3, MuzzleFlash = 4 }

public sealed class ProjectileEntity
{
    public bool Active, IsEnemy, ApplyBurn, ApplyChainLightning, Homing;
    public ProjectileKind Kind;
    public Vector2 Position, Velocity, TargetPos;
    public float Damage, Radius, SplashRadius, Life, MaxLife;
    public Color Color;
}

public sealed class ScrapDropEntity
{
    public bool Active;
    public Vector2 Position, Velocity;
    public float Angle, Age;
    public int Value;
}

public sealed class AcidPoolEntity
{
    public bool Active;
    public Vector2 Position;
    public float Radius, DamagePerSec, Age, Duration, Seed;
}

public sealed class VisualEffectEntity
{
    public bool Active;
    public EffectKind Kind;
    public Vector2 StartPos, EndPos;
    public float StartRadius, EndRadius, Width, Age, Duration;
    public Color Color;
    public string Text = "";
}
