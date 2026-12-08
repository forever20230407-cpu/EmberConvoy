using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Enemies;

/// <summary>
/// Pre-allocated pooled zombie entity.
/// </summary>
public sealed class EnemyEntity
{
    public bool Active;
    public EnemyKind Kind;
    public EnemySpec Spec = null!;

    public Vector2 Position;
    public Vector2 Velocity;
    public float Angle;

    public float Hp;
    public float MaxHp;
    public float Radius;
    public float MoveSpeed;
    public float Mass;
    public float ContactDamage;

    // Airborne launch / tumble physics from vehicle ramming
    public bool IsLaunched;
    public float JumpZ;
    public float VelZ;
    public float SpinSpeed;

    // Status & animation state
    public float HitFlashTimer;
    public float BurnTimer;
    public float SlowTimer;
    public float DamageCooldown;
    public bool IsWalking;
    public float WalkDistance;

    // Boomer & Spitter timers
    public bool IsPrimed;
    public float FuseTimer;
    public float ActionTimer;
    public float StrafeSign = 1f;

    public void Reset(EnemySpec spec, Vector2 spawnPos)
    {
        Active = true;
        Kind = spec.Kind;
        Spec = spec;
        Position = spawnPos;
        Velocity = Vector2.Zero;
        Angle = (float)GD.RandRange(-Mathf.Pi, Mathf.Pi);

        MaxHp = spec.MaxHp;
        Hp = MaxHp;
        Radius = spec.Radius;
        MoveSpeed = spec.MoveSpeed + (float)GD.RandRange(-spec.SpeedJitter, spec.SpeedJitter);
        Mass = spec.Mass;
        ContactDamage = spec.ContactDamage;

        IsLaunched = false;
        JumpZ = 0f;
        VelZ = 0f;
        SpinSpeed = 0f;

        HitFlashTimer = 0f;
        BurnTimer = 0f;
        SlowTimer = 0f;
        DamageCooldown = 0f;
        IsWalking = false;
        WalkDistance = 0f;

        IsPrimed = false;
        FuseTimer = 0f;
        ActionTimer = spec.SpecialCooldown > 0f ? (float)GD.RandRange(0.9, 1.8) : 0f;
        StrafeSign = GD.Randf() < 0.5f ? -1f : 1f;
    }
}
