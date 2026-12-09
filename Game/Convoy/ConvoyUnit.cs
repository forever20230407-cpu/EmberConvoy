using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Convoy;

public sealed class ConvoyUnit
{
    public int Id { get; }
    public UnitSpec Spec { get; private set; }
    public bool IsMainTractor => Spec.IsMainTractor;
    public CarriageType CarriageType => Spec.CarriageType;
    public int Tier => Spec.Tier;
    public bool IsAlive => Hp > 0f;

    public Vector2 Position, Velocity;
    public float Angle, TurretAngle, TurretRecoil, BounceZ, BounceVelZ;
    public float CurrentTrailDist, TargetTrailDist, WhipOffset, ActualSpeed, LateralWhipSpeed;
    public bool IsWhipCrushing;
    public float Hp, MaxHp, Shield, MaxShield, ShieldRegenDelay, FireCooldown, ScrapGenTimer, InvulnTimer, HitFlashTimer, MergeGlowTimer;
    public float BuffFireRateMul = 1f, BuffHealPerSec, BuffShieldRegenBonus;
    public int BuffElementLevel;

    public ConvoyUnit(int id, UnitSpec spec, Vector2 pos, float angle)
    {
        Id = id; Spec = spec; Position = pos; Angle = TurretAngle = angle;
        ApplySpec(spec);
    }

    public void UpgradeToSpec(UnitSpec newSpec) { ApplySpec(newSpec); BounceZ = 20f; BounceVelZ = 55f; MergeGlowTimer = 1.0f; }

    public void RestoreForNextWave()
    {
        Hp = MaxHp; Shield = MaxShield; InvulnTimer = 0.6f; IsWhipCrushing = false;
        ShieldRegenDelay = FireCooldown = HitFlashTimer = BounceZ = BounceVelZ = WhipOffset = LateralWhipSpeed = 0f;
        ScrapGenTimer = Spec.ScrapGenInterval > 0f ? Spec.ScrapGenInterval * 0.6f : 0f;
    }

    private void ApplySpec(UnitSpec spec)
    {
        Spec = spec; MaxHp = Hp = spec.MaxHp; MaxShield = Shield = spec.MaxShield;
        ScrapGenTimer = spec.ScrapGenInterval > 0f ? spec.ScrapGenInterval * 0.6f : 0f;
    }

    public Vector2 GetRearHitchWorldPos() => Position - Vector2.FromAngle(Angle) * Spec.RearHitchOffset;
    public Vector2 GetFrontHitchWorldPos() => IsMainTractor ? Position : Position + Vector2.FromAngle(Angle) * Spec.FrontHitchOffset;
    public Vector2 GetMuzzleWorldPos() => Position + Vector2.FromAngle(TurretAngle) * (10f + (Tier - 1) * 3f);

    public void ApplyDamage(float dmg)
    {
        if (!IsAlive || InvulnTimer > 0f || dmg <= 0f) return;
        ShieldRegenDelay = GameConfig.ShieldRegenDelaySec; HitFlashTimer = 0.10f;
        if (Shield > 0f) { float abs = Mathf.Min(Shield, dmg); Shield -= abs; dmg -= abs; }
        if (dmg > 0f) Hp = Mathf.Max(0f, Hp - dmg);
    }

    public void Heal(float amount) { if (IsAlive && amount > 0f) Hp = Mathf.Min(MaxHp, Hp + amount); }
}
