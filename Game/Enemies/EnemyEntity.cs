using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Enemies;

/// <summary>
/// 冲锋者行为阶段。
/// </summary>
public enum ChargerState : byte
{
    Approaching = 0,
    Windup = 1,
    Charging = 2,
    Recovering = 3
}

/// <summary>
/// 敌人对象池中的单个敌人实体状态。
/// </summary>
public sealed class EnemyEntity
{
    // 存活与行为标志
    public bool Active;
    public bool IsLaunched;
    public bool IsWalking;
    public bool IsPrimed;
    public bool RequiredForWave;

    // 浮空击飞途中仅允许尚有余血的敌人继续受击，已被撞死的敌人等落地时结算死亡。
    public bool CanBeHit => Active && (!IsLaunched || Hp > 0f);
    public bool IsChargingActive => Active && Kind == EnemyKind.Charger && ChargeState == ChargerState.Charging;
    public bool IsChargerWindingUp => Active && Kind == EnemyKind.Charger && ChargeState == ChargerState.Windup;
    public float ChargerWindupProgress =>
        ChargeState == ChargerState.Windup && ChargeDuration > 0.001f
            ? Mathf.Clamp(1f - ChargeTimer / ChargeDuration, 0f, 1f)
            : 0f;

    public EnemyKind Kind;
    public EnemySpec Spec = null!;

    // 运动与基础战斗属性
    public Vector2 Position;
    public Vector2 Velocity;
    public float Angle;
    public float Hp;
    public float MaxHp;
    public float Radius;
    public float MoveSpeed;
    public float Mass;
    public float ContactDamage;

    // 击飞、动画与状态计时器
    public float JumpZ;
    public float VelZ;
    public float SpinSpeed;
    public float KnockbackStaggerTimer;
    public float HitFlashTimer;
    public float BurnTimer;
    public float SlowTimer;
    public float DamageCooldown;
    public float WalkDistance;
    public float FuseTimer;
    public float FuseVentTimer;
    public float ActionTimer;
    public float StrafeSign = 1f;

    // 冲锋者蓄力预警与直线冲锋状态
    public ChargerState ChargeState;
    public float ChargeTimer;
    public float ChargeDuration;
    public Vector2 ChargeDir = Vector2.Right;
    public Vector2 ChargeStartPos;
    public Vector2 ChargeEndPos;
    public float ChargeTrailTimer;
    public bool ChargeHitWall;

    /// <summary>
    /// 使用指定敌人规格重置实体状态并放置到出生位置。
    /// </summary>
    public void Reset(EnemySpec spec, Vector2 spawnPosition)
    {
        Active = true;
        Kind = spec.Kind;
        Spec = spec;
        Position = spawnPosition;
        Velocity = Vector2.Zero;
        Angle = (float)GD.RandRange(-Mathf.Pi, Mathf.Pi);

        MaxHp = spec.MaxHp;
        Hp = spec.MaxHp;
        Radius = spec.Radius;
        Mass = spec.Mass;
        ContactDamage = spec.ContactDamage;
        MoveSpeed = spec.MoveSpeed + (float)GD.RandRange(-spec.SpeedJitter, spec.SpeedJitter);

        IsLaunched = false;
        IsWalking = false;
        IsPrimed = false;
        RequiredForWave = false;

        JumpZ = 0f;
        VelZ = 0f;
        SpinSpeed = 0f;
        KnockbackStaggerTimer = 0f;
        HitFlashTimer = 0f;
        BurnTimer = 0f;
        SlowTimer = 0f;
        DamageCooldown = 0f;
        WalkDistance = 0f;
        FuseTimer = 0f;
        FuseVentTimer = 0f;

        ActionTimer = spec.SpecialCooldown > 0f ? (float)GD.RandRange(0.9, 1.8) : 0f;
        StrafeSign = GD.Randf() < 0.5f ? -1f : 1f;

        ChargeState = ChargerState.Approaching;
        ChargeTimer = 0f;
        ChargeDuration = 0f;
        ChargeDir = Vector2.FromAngle(Angle);
        ChargeStartPos = spawnPosition;
        ChargeEndPos = spawnPosition;
        ChargeTrailTimer = 0f;
        ChargeHitWall = false;
    }
}
