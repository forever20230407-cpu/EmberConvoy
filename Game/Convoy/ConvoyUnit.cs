using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Convoy;

/// <summary>
/// 车队中的单个作战单位（主车头或挂载车厢）的运行时状态。
/// </summary>
public sealed class ConvoyUnit
{
    public int Id { get; }
    public UnitSpec Spec { get; private set; }
    public bool IsMainTractor => Spec.IsMainTractor;
    public CarriageType CarriageType => Spec.CarriageType;
    public int Tier => Spec.Tier;
    public bool IsAlive => Hp > 0f;

    // 位置与运动学状态
    public Vector2 Position;
    public Vector2 Velocity;
    public float Angle;
    public float TurretAngle;
    public float TurretRecoil;
    public float BounceZ;
    public float BounceVelZ;

    // 编队循迹与甩尾状态
    public float CurrentTrailDist;
    public float TargetTrailDist;
    public float WhipOffset;
    public float ActualSpeed;
    public float LateralWhipSpeed;
    public bool IsWhipCrushing;

    // 生命、护盾与各类计时器
    public float Hp;
    public float MaxHp;
    public float Shield;
    public float MaxShield;
    public float ShieldRegenDelay;
    public float FireCooldown;
    public float ScrapGenTimer;
    public float InvulnTimer;
    public float HitFlashTimer;
    public float MergeGlowTimer;

    // 来自相邻辅助车厢的光环加成
    public float BuffFireRateMul = 1f;
    public float BuffHealPerSec;
    public float BuffShieldRegenBonus;
    public int BuffElementLevel;

    public ConvoyUnit(int id, UnitSpec spec, Vector2 position, float angle)
    {
        Id = id;
        Spec = spec;
        Position = position;
        Angle = angle;
        TurretAngle = angle;
        ApplySpec(spec);
    }

    /// <summary>
    /// 聚变升阶为更高阶规格，并触发短暂的弹跳与金光特效计时。
    /// </summary>
    public void UpgradeToSpec(UnitSpec newSpec)
    {
        ApplySpec(newSpec);
        BounceZ = 20f;
        BounceVelZ = 55f;
        MergeGlowTimer = 1.0f;
    }

    /// <summary>
    /// 在进入新一波战斗前恢复满血满盾并重置临时战斗状态。
    /// </summary>
    public void RestoreForNextWave()
    {
        Hp = MaxHp;
        Shield = MaxShield;
        InvulnTimer = 0.6f;
        IsWhipCrushing = false;

        ShieldRegenDelay = 0f;
        FireCooldown = 0f;
        HitFlashTimer = 0f;
        BounceZ = 0f;
        BounceVelZ = 0f;
        WhipOffset = 0f;
        LateralWhipSpeed = 0f;

        ScrapGenTimer = Spec.ScrapGenInterval > 0f ? Spec.ScrapGenInterval * 0.6f : 0f;
    }

    public Vector2 GetRearHitchWorldPos()
    {
        return Position - Vector2.FromAngle(Angle) * Spec.RearHitchOffset;
    }

    public Vector2 GetFrontHitchWorldPos()
    {
        return IsMainTractor
            ? Position
            : Position + Vector2.FromAngle(Angle) * Spec.FrontHitchOffset;
    }

    public Vector2 GetMuzzleWorldPos()
    {
        float muzzleForwardOffset = 10f + (Tier - 1) * 3f;
        return Position + Vector2.FromAngle(TurretAngle) * muzzleForwardOffset;
    }

    /// <summary>
    /// 承受伤害：优先由护盾吸收，溢出部分扣减车体装甲生命值。
    /// </summary>
    public void ApplyDamage(float damage)
    {
        if (!IsAlive || InvulnTimer > 0f || damage <= 0f)
        {
            return;
        }

        ShieldRegenDelay = GameConfig.ShieldRegenDelaySec;
        HitFlashTimer = 0.10f;

        if (Shield > 0f)
        {
            float absorbed = Mathf.Min(Shield, damage);
            Shield -= absorbed;
            damage -= absorbed;
        }

        if (damage > 0f)
        {
            Hp = Mathf.Max(0f, Hp - damage);
        }
    }

    public void Heal(float amount)
    {
        if (!IsAlive || amount <= 0f)
        {
            return;
        }

        Hp = Mathf.Min(MaxHp, Hp + amount);
    }

    private void ApplySpec(UnitSpec spec)
    {
        Spec = spec;
        MaxHp = spec.MaxHp;
        Hp = spec.MaxHp;
        MaxShield = spec.MaxShield;
        Shield = spec.MaxShield;
        ScrapGenTimer = spec.ScrapGenInterval > 0f ? spec.ScrapGenInterval * 0.6f : 0f;
    }
}
