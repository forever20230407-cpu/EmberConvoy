using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Convoy;

/// <summary>
/// Runtime entity for either the Main Tractor (#0) or a towed Trailer Carriage (#1..#N).
/// </summary>
public sealed class ConvoyUnit
{
    public int Id { get; }
    public UnitSpec Spec { get; private set; }
    public bool IsMainTractor => Spec.IsMainTractor;
    public CarriageType CarriageType => Spec.CarriageType;
    public int Tier => Spec.Tier;

    // World kinematics
    public Vector2 Position;
    public float Angle;
    public float TurretAngle;
    public float TurretRecoil;
    public float BounceZ;
    public float BounceVelZ;

    // Hitch & tail-whip state
    public float CurrentTrailDist;
    public float TargetTrailDist;
    public float WhipOffset;
    public Vector2 Velocity;
    public float ActualSpeed;
    public float LateralWhipSpeed;
    public float HitchAngle;
    public bool IsWhipCrushing;

    // Combat vitals & timers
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

    // Neighbor Support Aura buffs (recalculated from adjacent Sup carriages)
    public float BuffFireRateMul = 1f;
    public float BuffHealPerSec;
    public float BuffShieldRegenBonus;
    public int BuffElementLevel; // 0 = none, 1 = burn, 2 = chain lightning

    public bool IsAlive => Hp > 0f;

    public ConvoyUnit(int id, UnitSpec spec, Vector2 pos, float angle)
    {
        Id = id;
        Spec = spec;
        Position = pos;
        Angle = angle;
        TurretAngle = angle;
        ApplySpec(spec, resetHealth: true);
    }

    public void UpgradeToSpec(UnitSpec newSpec)
    {
        ApplySpec(newSpec, resetHealth: true);
        BounceZ = 20f;
        BounceVelZ = 55f;
        MergeGlowTimer = 1.0f;
    }

    public void RestoreForNextWave()
    {
        Hp = MaxHp;
        Shield = MaxShield;
        ShieldRegenDelay = 0f;
        FireCooldown = 0f;
        InvulnTimer = 0.6f;
        HitFlashTimer = 0f;
        BounceZ = 0f;
        BounceVelZ = 0f;
        WhipOffset = 0f;
        LateralWhipSpeed = 0f;
        HitchAngle = 0f;
        IsWhipCrushing = false;
        ScrapGenTimer = Spec.ScrapGenInterval > 0f ? Spec.ScrapGenInterval * 0.6f : 0f;
    }

    private void ApplySpec(UnitSpec spec, bool resetHealth)
    {
        Spec = spec;
        MaxHp = spec.MaxHp;
        MaxShield = spec.MaxShield;
        if (resetHealth)
        {
            Hp = MaxHp;
            Shield = MaxShield;
        }
        else
        {
            Hp = Mathf.Min(Hp, MaxHp);
            Shield = Mathf.Min(Shield, MaxShield);
        }
        ScrapGenTimer = spec.ScrapGenInterval > 0f ? spec.ScrapGenInterval * 0.6f : 0f;
    }

    public Vector2 GetRearHitchWorldPos()
    {
        Vector2 forward = Vector2.FromAngle(Angle);
        return Position - forward * Spec.RearHitchOffset;
    }

    public Vector2 GetFrontHitchWorldPos()
    {
        if (IsMainTractor) return Position;
        Vector2 forward = Vector2.FromAngle(Angle);
        return Position + forward * Spec.FrontHitchOffset;
    }

    public Vector2 GetMuzzleWorldPos()
    {
        float muzzleLen = 10f + (Tier - 1) * 3f;
        return Position + Vector2.FromAngle(TurretAngle) * muzzleLen;
    }

    public void ApplyDamage(float dmg)
    {
        if (!IsAlive || InvulnTimer > 0f || dmg <= 0f) return;

        ShieldRegenDelay = GameConfig.ShieldRegenDelaySec;
        HitFlashTimer = 0.10f;

        if (Shield > 0f)
        {
            float absorbed = Mathf.Min(Shield, dmg);
            Shield -= absorbed;
            dmg -= absorbed;
        }

        if (dmg > 0f)
        {
            Hp = Mathf.Max(0f, Hp - dmg);
        }
    }

    public void Heal(float amount)
    {
        if (!IsAlive || amount <= 0f) return;
        Hp = Mathf.Min(MaxHp, Hp + amount);
    }
}
