using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Enemies;

public sealed class EnemyEntity
{
    public bool Active, IsLaunched, IsWalking, IsPrimed;
    public EnemyKind Kind;
    public EnemySpec Spec = null!;
    public Vector2 Position, Velocity;
    public float Angle, Hp, MaxHp, Radius, MoveSpeed, Mass, ContactDamage;
    public float JumpZ, VelZ, SpinSpeed, HitFlashTimer, BurnTimer, SlowTimer, DamageCooldown, WalkDistance;
    public float FuseTimer, ActionTimer, StrafeSign = 1f;

    public void Reset(EnemySpec spec, Vector2 spawnPos)
    {
        Active = true; Kind = spec.Kind; Spec = spec; Position = spawnPos; Velocity = Vector2.Zero;
        Angle = (float)GD.RandRange(-Mathf.Pi, Mathf.Pi);
        MaxHp = Hp = spec.MaxHp; Radius = spec.Radius; Mass = spec.Mass; ContactDamage = spec.ContactDamage;
        MoveSpeed = spec.MoveSpeed + (float)GD.RandRange(-spec.SpeedJitter, spec.SpeedJitter);
        IsLaunched = IsWalking = IsPrimed = false;
        JumpZ = VelZ = SpinSpeed = HitFlashTimer = BurnTimer = SlowTimer = DamageCooldown = WalkDistance = FuseTimer = 0f;
        ActionTimer = spec.SpecialCooldown > 0f ? (float)GD.RandRange(0.9, 1.8) : 0f;
        StrafeSign = GD.Randf() < 0.5f ? -1f : 1f;
    }
}
