using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Arena;
using ConvoyArena.Data;
using ConvoyArena.Rendering;

namespace ConvoyArena.Convoy;

/// <summary>
/// Manages the articulated convoy:
/// - 1 Locked Main Tractor (#0) + up to 6 Trailer Carriages (#1..#6)
/// - Snake-style WASD steering + Space Nitro + Drift Tail-Whip
/// - Smooth square-arena wall deflection
/// - Support neighbor auras & Engineer passive scrap/magnet
/// - Shop operations: Buy, Sell, Reorder, and 3-in-1 Merge
/// </summary>
public sealed class ConvoyController
{
    public List<ConvoyUnit> Units { get; } = new(8);
    public BreadcrumbTrail Trail { get; } = new(2048, 3.5f);

    public int Scrap { get; set; }
    public float NitroFuel { get; private set; } = 100f;
    public bool IsNitroActive { get; private set; }
    public bool IsDrifting { get; private set; }
    public float CurrentForwardSpeed { get; private set; }
    public Vector2 LeadVelocity { get; private set; }

    public ConvoyUnit? MainTractor => Units.Count > 0 ? Units[0] : null;
    public bool IsMainTractorAlive => Units.Count > 0 && Units[0].IsAlive;
    public int CarriageCount => Mathf.Max(0, Units.Count - 1);
    public Vector2 LeadPosition => Units.Count > 0 ? Units[0].Position : Vector2.Zero;
    public float LeadAngle => Units.Count > 0 ? Units[0].Angle : -Mathf.Pi * 0.5f;

    private int _nextUnitId = 1;
    private float _driftAngleDelta;
    private float _trackEmitTimer;
    private readonly Dictionary<int, (Vector2 Left, Vector2 Right)> _prevWheels = new();

    public event Action<Vector2, int>? OnEngineerScrapGenerated;
    public event Action<Vector2, UnitSpec>? OnUnitDisabled;
    public event Action<Vector2, UnitSpec>? OnCarriageMerged;

    public void ResetNewRun()
    {
        Units.Clear();
        _prevWheels.Clear();
        _nextUnitId = 1;
        Scrap = GameConfig.StartingScrap;
        NitroFuel = 100f;
        IsNitroActive = false;
        IsDrifting = false;
        _driftAngleDelta = 0f;

        float north = -Mathf.Pi * 0.5f;
        var tractor = new ConvoyUnit(_nextUnitId++, CarriageCatalog.MainTractor, Vector2.Zero, north);
        Units.Add(tractor);

        PrepareForWaveStart();
    }

    /// <summary>
    /// Restores full HP/Shield on the Main Tractor and all owned Carriages,
    /// and lines up the entire convoy cleanly at arena center facing north.
    /// </summary>
    public void PrepareForWaveStart()
    {
        _prevWheels.Clear();
        NitroFuel = 100f;
        IsNitroActive = false;
        IsDrifting = false;
        _driftAngleDelta = 0f;
        CurrentForwardSpeed = GameConfig.BaseCruiseSpeed;

        float north = -Mathf.Pi * 0.5f;
        Vector2 startPos = Vector2.Zero;
        Vector2 northDir = Vector2.FromAngle(north);
        LeadVelocity = northDir * CurrentForwardSpeed;

        Trail.Reset(startPos, north, 520f);
        RecalculateSpacingTargets(snapDistances: true);

        for (int i = 0; i < Units.Count; i++)
        {
            var u = Units[i];
            u.RestoreForNextWave();
            u.Angle = north;
            u.TurretAngle = north;
            u.Position = startPos - northDir * u.CurrentTrailDist;
            u.Velocity = LeadVelocity;
            u.ActualSpeed = CurrentForwardSpeed;
        }

        RecalculateSupportAuras();
    }

    public void Update(Vector2 moveInput, bool nitroHeld, ArenaBounds arena, GroundDecalLayer decals, float dt)
    {
        if (!IsMainTractorAlive)
        {
            CurrentForwardSpeed = 0f;
            LeadVelocity = Vector2.Zero;
            IsNitroActive = false;
            IsDrifting = false;
            return;
        }

        // 1. Nitro fuel & boost
        if (nitroHeld && NitroFuel > 1f)
        {
            IsNitroActive = true;
            NitroFuel = Mathf.Max(0f, NitroFuel - GameConfig.NitroBurnPerSec * dt);
        }
        else
        {
            IsNitroActive = false;
            NitroFuel = Mathf.Min(100f, NitroFuel + GameConfig.NitroRegenPerSec * dt);
        }

        // 2. Lead tractor steering & movement
        var lead = Units[0];
        float turnRate = IsNitroActive ? GameConfig.NitroTurnRate : GameConfig.BaseTurnRate;
        _driftAngleDelta = 0f;

        if (moveInput.LengthSquared() > 0.04f)
        {
            float diff = Mathf.Wrap(moveInput.Angle() - lead.Angle, -Mathf.Pi, Mathf.Pi);
            float step = Mathf.Clamp(diff, -turnRate * dt, turnRate * dt);
            lead.Angle = Mathf.Wrap(lead.Angle + step, -Mathf.Pi, Mathf.Pi);
            _driftAngleDelta = diff;
        }

        IsDrifting = Mathf.Abs(_driftAngleDelta) > 0.58f;
        if (IsDrifting)
        {
            NitroFuel = Mathf.Min(100f, NitroFuel + GameConfig.DriftNitroGainPerSec * dt);
        }

        CurrentForwardSpeed = GameConfig.BaseCruiseSpeed * (IsNitroActive ? GameConfig.NitroSpeedMul : 1f);
        LeadVelocity = Vector2.FromAngle(lead.Angle) * CurrentForwardSpeed;
        lead.Position += LeadVelocity * dt;

        // 3. Smooth sliding deflection along the 4 square arena walls
        float leadMargin = lead.Spec.CollisionRadius + 4f;
        if (arena.TryResolveWallHit(lead.Position, leadMargin, out var clampedPos, out var wallNormal, out _))
        {
            lead.Position = clampedPos;
            float inward = -LeadVelocity.Dot(wallNormal);
            if (inward > 0.01f)
            {
                Vector2 tangentA = new(-wallNormal.Y, wallNormal.X);
                Vector2 tangentB = -tangentA;

                // Prefer tangent aligned with player steer input, or else current velocity
                Vector2 refDir = moveInput.LengthSquared() > 0.04f ? moveInput.Normalized() : LeadVelocity.Normalized();
                Vector2 chosen = refDir.Dot(tangentA) >= refDir.Dot(tangentB) ? tangentA : tangentB;

                lead.Angle = chosen.Angle();
                LeadVelocity = chosen * CurrentForwardSpeed;
            }
        }

        Trail.Record(lead.Position, lead.Angle);
        lead.CurrentTrailDist = 0f;
        lead.TargetTrailDist = 0f;
        lead.Velocity = LeadVelocity;
        lead.ActualSpeed = CurrentForwardSpeed;
        lead.LateralWhipSpeed = 0f;
        lead.HitchAngle = 0f;
        lead.IsWhipCrushing = false;
        lead.WhipOffset = 0f;

        // 4. Articulated trail following + tail-whip swing for alive carriages
        RecalculateSpacingTargets(snapDistances: false);
        FollowLeadTrail(lead, arena, dt);

        // 5. Support neighbor auras & per-unit timers/passives
        RecalculateSupportAuras();
        UpdateUnitTimersAndPassives(dt);

        // 6. Emit twin tire tracks & drift skidmarks
        EmitTireTracks(decals, dt);
    }

    public void AddNitro(float amount)
    {
        NitroFuel = Mathf.Clamp(NitroFuel + amount, 0f, 100f);
    }

    public Vector2 GetConvoyCentroid()
    {
        Vector2 sum = Vector2.Zero;
        int alive = 0;
        for (int i = 0; i < Units.Count; i++)
        {
            if (!Units[i].IsAlive) continue;
            sum += Units[i].Position;
            alive++;
        }
        return alive > 0 ? sum / alive : Vector2.Zero;
    }

    public int GetHighestTier()
    {
        int maxTier = 1;
        for (int i = 0; i < Units.Count; i++)
        {
            if (Units[i].Tier > maxTier) maxTier = Units[i].Tier;
        }
        return maxTier;
    }

    public float GetTotalMagnetRadius()
    {
        float r = GameConfig.BaseMagnetRadius;
        for (int i = 0; i < Units.Count; i++)
        {
            if (Units[i].IsAlive)
            {
                r += Units[i].Spec.MagnetBonus;
            }
        }
        return Mathf.Min(r, 520f);
    }

    public void NotifyPotentialUnitDeaths(bool[] wasAliveSnapshot)
    {
        for (int i = 0; i < Units.Count && i < wasAliveSnapshot.Length; i++)
        {
            if (wasAliveSnapshot[i] && !Units[i].IsAlive)
            {
                OnUnitDisabled?.Invoke(Units[i].Position, Units[i].Spec);
            }
        }
    }

    // =========================================================================
    // SHOP OPERATIONS: BUY / SELL / REORDER / 3-IN-1 MERGE
    // =========================================================================

    public int CountCarriages(CarriageType type, int tier)
    {
        int count = 0;
        for (int i = 1; i < Units.Count; i++)
        {
            if (Units[i].CarriageType == type && Units[i].Tier == tier)
            {
                count++;
            }
        }
        return count;
    }

    public bool CanBuyCarriage(CarriageType type, int price, out bool willAutoMergeOnFull)
    {
        willAutoMergeOnFull = false;
        if (Scrap < price) return false;
        if (CarriageCount < GameConfig.MaxCarriages) return true;

        // Quality-of-life: if fleet is full (6/6) but player owns 2 copies of T1, allow buying 3rd to merge immediately!
        if (CountCarriages(type, 1) >= 2)
        {
            willAutoMergeOnFull = true;
            return true;
        }
        return false;
    }

    public bool TryBuyCarriage(CarriageType type, int price, out bool autoMerged, out UnitSpec? resultSpec)
    {
        autoMerged = false;
        resultSpec = null;
        if (!CanBuyCarriage(type, price, out bool fullMerge)) return false;

        Scrap -= price;

        var spec = CarriageCatalog.GetCarriage(type, 1);
        var tail = Units[^1];
        Vector2 spawnPos = tail.Position - Vector2.FromAngle(tail.Angle) * 32f;
        var unit = new ConvoyUnit(_nextUnitId++, spec, spawnPos, tail.Angle);
        Units.Add(unit);
        resultSpec = spec;

        if (fullMerge)
        {
            if (TryMergeCarriages(type, 1, out var upgraded))
            {
                autoMerged = true;
                resultSpec = upgraded;
            }
        }

        RecalculateSpacingTargets(snapDistances: true);
        RecalculateSupportAuras();
        return true;
    }

    public bool TrySellCarriage(int unitIndex, out int refund, out string soldName)
    {
        refund = 0;
        soldName = "";
        if (unitIndex <= 0 || unitIndex >= Units.Count) return false;

        var unit = Units[unitIndex];
        refund = unit.Spec.SellPrice;
        soldName = $"{unit.Spec.DisplayName} {CarriageCatalog.GetTierStars(unit.Tier)}";

        Units.RemoveAt(unitIndex);
        _prevWheels.Remove(unit.Id);
        Scrap += refund;

        RecalculateSpacingTargets(snapDistances: true);
        RecalculateSupportAuras();
        return true;
    }

    public bool TryMoveCarriage(int unitIndex, int delta)
    {
        int targetIndex = unitIndex + delta;
        return TryMoveCarriageTo(unitIndex, targetIndex);
    }

    public bool TryMoveCarriageTo(int fromIndex, int toIndex)
    {
        if (fromIndex <= 0 || fromIndex >= Units.Count) return false;
        if (toIndex <= 0 || toIndex >= Units.Count) return false;
        if (fromIndex == toIndex) return false;

        var moving = Units[fromIndex];
        Units.RemoveAt(fromIndex);
        Units.Insert(toIndex, moving);
        RecalculateSpacingTargets(snapDistances: true);
        RecalculateSupportAuras();
        return true;
    }

    public List<MergeCandidate> GetAvailableMerges()
    {
        var result = new List<MergeCandidate>(4);
        for (int tier = 1; tier <= 2; tier++)
        {
            foreach (var type in CarriageCatalog.AllCarriageTypes)
            {
                if (CountCarriages(type, tier) >= 3)
                {
                    result.Add(new MergeCandidate(type, tier));
                }
            }
        }
        return result;
    }

    public bool TryMergeCarriages(CarriageType type, int fromTier, out UnitSpec? upgradedSpec)
    {
        upgradedSpec = null;
        if (fromTier < 1 || fromTier >= 3) return false;

        var matchingIndices = new List<int>(4);
        for (int i = 1; i < Units.Count; i++)
        {
            if (Units[i].CarriageType == type && Units[i].Tier == fromTier)
            {
                matchingIndices.Add(i);
            }
        }

        if (matchingIndices.Count < 3) return false;

        // Keep frontmost copy as survivor and upgrade it; remove the other two
        var anchor = Units[matchingIndices[0]];
        var absorbB = Units[matchingIndices[2]];
        var absorbA = Units[matchingIndices[1]];

        Units.RemoveAt(matchingIndices[2]);
        Units.RemoveAt(matchingIndices[1]);
        _prevWheels.Remove(absorbB.Id);
        _prevWheels.Remove(absorbA.Id);

        var nextSpec = CarriageCatalog.GetCarriage(type, fromTier + 1);
        anchor.UpgradeToSpec(nextSpec);
        upgradedSpec = nextSpec;

        RecalculateSpacingTargets(snapDistances: true);
        RecalculateSupportAuras();
        OnCarriageMerged?.Invoke(anchor.Position, nextSpec);
        return true;
    }

    // =========================================================================
    // INTERNAL KINEMATICS, AURAS & TIRE TRACKS
    // =========================================================================

    private void RecalculateSpacingTargets(bool snapDistances)
    {
        float dist = 0f;
        ConvoyUnit? prev = null;

        for (int i = 0; i < Units.Count; i++)
        {
            var u = Units[i];
            if (!u.IsAlive) continue;

            if (prev != null)
            {
                float spacing = prev.Spec.RearHitchOffset + u.Spec.FrontHitchOffset + GameConfig.HitchCouplerLength;
                dist += spacing;
            }

            u.TargetTrailDist = dist;
            if (snapDistances || prev == null)
            {
                u.CurrentTrailDist = dist;
            }

            prev = u;
        }
    }

    private void FollowLeadTrail(ConvoyUnit lead, ArenaBounds arena, float dt)
    {
        if (Units.Count <= 1 || dt <= 0.00001f) return;

        float spacingBlend = 1f - Mathf.Exp(-7.5f * dt);
        float whipBlend = 1f - Mathf.Exp(-6.5f * dt);
        float targetWhip = IsDrifting ? -Mathf.Sign(_driftAngleDelta) * 14f : 0f;
        float maxSpeed = Mathf.Max(GameConfig.BaseCruiseSpeed * 2.8f, 440f);

        int aliveCarriages = 0;
        for (int i = 1; i < Units.Count; i++)
        {
            if (Units[i].IsAlive) aliveCarriages++;
        }
        if (aliveCarriages == 0) return;

        ConvoyUnit prev = lead;
        int aliveRank = 0;
        for (int i = 1; i < Units.Count; i++)
        {
            var u = Units[i];
            if (!u.IsAlive)
            {
                u.IsWhipCrushing = false;
                u.LateralWhipSpeed = 0f;
                continue;
            }

            aliveRank++;
            Vector2 prevPos = u.Position;
            u.CurrentTrailDist = Mathf.Lerp(u.CurrentTrailDist, u.TargetTrailDist, spacingBlend);
            Trail.SampleAtDistanceBack(u.CurrentTrailDist, lead.Position, lead.Angle, out u.Position, out u.Angle);

            // Centrifugal tail-whip scales stronger toward the back of the train
            float tailFactor = (float)aliveRank / aliveCarriages;
            u.WhipOffset = Mathf.Lerp(u.WhipOffset, targetWhip * tailFactor, whipBlend);
            Vector2 right = Vector2.FromAngle(u.Angle + Mathf.Pi * 0.5f);
            u.Position += right * u.WhipOffset;

            u.Position = arena.ClampPoint(u.Position, u.Spec.CollisionRadius + 2f);

            u.Velocity = ((u.Position - prevPos) / dt).LimitLength(maxSpeed);
            u.ActualSpeed = u.Velocity.Length();
            u.HitchAngle = Mathf.Wrap(u.Angle - prev.Angle, -Mathf.Pi, Mathf.Pi);
            u.LateralWhipSpeed = Mathf.Abs(u.Velocity.Dot(right));
            u.IsWhipCrushing = u.LateralWhipSpeed >= GameConfig.WhipCrushMinSpeed || (IsDrifting && tailFactor >= 0.55f);

            prev = u;
        }
    }

    public void RecalculateSupportAuras()
    {
        for (int i = 0; i < Units.Count; i++)
        {
            var u = Units[i];
            u.BuffFireRateMul = 1f;
            u.BuffHealPerSec = 0f;
            u.BuffShieldRegenBonus = 0f;
            u.BuffElementLevel = 0;
        }

        // Only alive units form adjacent neighbor links during combat (and all units during shop preview)
        for (int i = 0; i < Units.Count; i++)
        {
            var sup = Units[i];
            if (!sup.IsAlive || sup.Spec.AuraFireRateBonus <= 0f) continue;

            // Self-retention repair
            sup.BuffHealPerSec += sup.Spec.AuraHealPerSec * 0.45f;

            // Adjacent front neighbor
            for (int f = i - 1; f >= 0; f--)
            {
                if (!Units[f].IsAlive) continue;
                ApplyAura(Units[f], sup.Spec);
                break;
            }

            // Adjacent rear neighbor
            for (int r = i + 1; r < Units.Count; r++)
            {
                if (!Units[r].IsAlive) continue;
                ApplyAura(Units[r], sup.Spec);
                break;
            }
        }
    }

    private static void ApplyAura(ConvoyUnit target, UnitSpec supSpec)
    {
        target.BuffFireRateMul += supSpec.AuraFireRateBonus;
        target.BuffHealPerSec += supSpec.AuraHealPerSec;
        target.BuffShieldRegenBonus += supSpec.AuraShieldRegenBonus;
        target.BuffElementLevel = Mathf.Max(target.BuffElementLevel, supSpec.AuraElementLevel);
    }

    private void UpdateUnitTimersAndPassives(float dt)
    {
        for (int i = 0; i < Units.Count; i++)
        {
            var u = Units[i];
            if (!u.IsAlive) continue;

            u.InvulnTimer = Mathf.Max(0f, u.InvulnTimer - dt);
            u.HitFlashTimer = Mathf.Max(0f, u.HitFlashTimer - dt);
            u.MergeGlowTimer = Mathf.Max(0f, u.MergeGlowTimer - dt);
            u.TurretRecoil = Mathf.Max(0f, u.TurretRecoil - 16f * dt);
            u.ShieldRegenDelay = Mathf.Max(0f, u.ShieldRegenDelay - dt);

            if (u.BounceZ > 0f || u.BounceVelZ > 0f)
            {
                u.BounceVelZ -= 360f * dt;
                u.BounceZ += u.BounceVelZ * dt;
                if (u.BounceZ <= 0f)
                {
                    u.BounceZ = 0f;
                    u.BounceVelZ = 0f;
                }
            }

            if (u.BuffHealPerSec > 0f)
            {
                u.Heal(u.BuffHealPerSec * dt);
            }

            if (u.MaxShield > 0f && u.Shield < u.MaxShield && u.ShieldRegenDelay <= 0f)
            {
                float rate = u.Spec.ShieldRegenPerSec + u.BuffShieldRegenBonus;
                u.Shield = Mathf.Min(u.MaxShield, u.Shield + rate * dt);
            }

            // Engineer carriage periodic Scrap generation
            if (u.Spec.ScrapGenAmount > 0 && u.Spec.ScrapGenInterval > 0f)
            {
                u.ScrapGenTimer -= dt;
                if (u.ScrapGenTimer <= 0f)
                {
                    u.ScrapGenTimer = u.Spec.ScrapGenInterval;
                    Scrap += u.Spec.ScrapGenAmount;
                    OnEngineerScrapGenerated?.Invoke(u.Position, u.Spec.ScrapGenAmount);
                }
            }
        }
    }

    private void EmitTireTracks(GroundDecalLayer decals, float dt)
    {
        _trackEmitTimer -= dt;
        if (_trackEmitTimer > 0f) return;
        _trackEmitTimer = 0.045f;

        for (int i = 0; i < Units.Count; i++)
        {
            var u = Units[i];
            if (!u.IsAlive || u.BounceZ > 4f || u.ActualSpeed < 10f) continue;

            Vector2 right = Vector2.FromAngle(u.Angle + Mathf.Pi * 0.5f);
            Vector2 back = -Vector2.FromAngle(u.Angle);
            float halfW = 5.5f * u.Spec.VisualScale;
            Vector2 rearCenter = u.Position + back * (5f * u.Spec.VisualScale);
            Vector2 lw = rearCenter - right * halfW;
            Vector2 rw = rearCenter + right * halfW;

            if (_prevWheels.TryGetValue(u.Id, out var prev) && prev.Left.DistanceSquaredTo(lw) < 900f)
            {
                bool skid = u.IsMainTractor ? IsDrifting : (u.IsWhipCrushing || IsDrifting);
                bool nitroTrack = u.IsMainTractor && IsNitroActive;
                decals.AddTireTrack(prev.Left, lw, skid, nitroTrack);
                decals.AddTireTrack(prev.Right, rw, skid, nitroTrack);
            }

            _prevWheels[u.Id] = (lw, rw);
        }
    }
}
