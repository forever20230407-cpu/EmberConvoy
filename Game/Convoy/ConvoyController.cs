using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Arena;
using ConvoyArena.Data;
using ConvoyArena.Rendering;

namespace ConvoyArena.Convoy;

public sealed class ConvoyController
{
    public List<ConvoyUnit> Units { get; } = new(8);
    public BreadcrumbTrail Trail { get; } = new(2048, 3.5f);

    public int Scrap { get; set; }
    public float NitroFuel { get; private set; } = 100f;
    public bool IsNitroActive { get; private set; }
    public Vector2 LeadVelocity { get; private set; }

    public ConvoyUnit? MainTractor => Units.Count > 0 ? Units[0] : null;
    public bool IsMainTractorAlive => Units.Count > 0 && Units[0].IsAlive;
    public int CarriageCount => Mathf.Max(0, Units.Count - 1);
    public Vector2 LeadPosition => Units.Count > 0 ? Units[0].Position : Vector2.Zero;

    private int _nextUnitId = 1;
    private bool _drifting;
    private float _forwardSpeed, _driftDelta, _trackTimer;
    private readonly Dictionary<int, (Vector2 Left, Vector2 Right)> _prevWheels = new();

    public event Action<Vector2, int>? OnEngineerScrapGenerated;
    public event Action<Vector2, UnitSpec>? OnUnitDisabled;

    public void ResetNewRun()
    {
        Units.Clear(); _prevWheels.Clear(); _nextUnitId = 1; Scrap = GameConfig.StartingScrap;
        Units.Add(new(_nextUnitId++, CarriageCatalog.MainTractor, Vector2.Zero, -Mathf.Pi * 0.5f));
        PrepareForWaveStart();
    }

    public void PrepareForWaveStart()
    {
        _prevWheels.Clear(); NitroFuel = 100f; IsNitroActive = _drifting = false; _driftDelta = 0f;
        _forwardSpeed = GameConfig.BaseCruiseSpeed;
        float north = -Mathf.Pi * 0.5f;
        Vector2 dir = Vector2.FromAngle(north);
        LeadVelocity = dir * _forwardSpeed;
        Trail.Reset(Vector2.Zero, north, 520f);
        RecalculateSpacingTargets(true);
        foreach (var u in Units)
        {
            u.RestoreForNextWave(); u.Angle = u.TurretAngle = north;
            u.Position = -dir * u.CurrentTrailDist; u.Velocity = LeadVelocity; u.ActualSpeed = _forwardSpeed;
        }
        RecalculateSupportAuras();
    }

    public void Update(Vector2 moveInput, bool nitroHeld, ArenaBounds arena, GroundDecalLayer decals, float dt)
    {
        if (!IsMainTractorAlive) { _forwardSpeed = 0f; LeadVelocity = Vector2.Zero; IsNitroActive = _drifting = false; return; }

        IsNitroActive = nitroHeld && NitroFuel > 1f;
        NitroFuel = Mathf.Clamp(NitroFuel + (IsNitroActive ? -GameConfig.NitroBurnPerSec : GameConfig.NitroRegenPerSec) * dt, 0f, 100f);

        var lead = Units[0];
        float turn = IsNitroActive ? GameConfig.NitroTurnRate : GameConfig.BaseTurnRate;
        _driftDelta = 0f;
        if (moveInput.LengthSquared() > 0.04f)
        {
            float diff = Mathf.Wrap(moveInput.Angle() - lead.Angle, -Mathf.Pi, Mathf.Pi);
            lead.Angle = Mathf.Wrap(lead.Angle + Mathf.Clamp(diff, -turn * dt, turn * dt), -Mathf.Pi, Mathf.Pi);
            _driftDelta = diff;
        }

        _drifting = Mathf.Abs(_driftDelta) > 0.58f;
        if (_drifting) NitroFuel = Mathf.Min(100f, NitroFuel + GameConfig.DriftNitroGainPerSec * dt);

        _forwardSpeed = GameConfig.BaseCruiseSpeed * (IsNitroActive ? GameConfig.NitroSpeedMul : 1f);
        LeadVelocity = Vector2.FromAngle(lead.Angle) * _forwardSpeed;
        lead.Position += LeadVelocity * dt;

        if (arena.TryResolveWallHit(lead.Position, lead.Spec.CollisionRadius + 4f, out var clamped, out var n))
        {
            lead.Position = clamped;
            if (-LeadVelocity.Dot(n) > 0.01f)
            {
                Vector2 tA = new(-n.Y, n.X), refDir = moveInput.LengthSquared() > 0.04f ? moveInput.Normalized() : LeadVelocity.Normalized();
                Vector2 chosen = refDir.Dot(tA) >= refDir.Dot(-tA) ? tA : -tA;
                lead.Angle = chosen.Angle(); LeadVelocity = chosen * _forwardSpeed;
            }
        }

        Trail.Record(lead.Position, lead.Angle);
        lead.CurrentTrailDist = lead.TargetTrailDist = lead.LateralWhipSpeed = lead.WhipOffset = 0f;
        lead.Velocity = LeadVelocity; lead.ActualSpeed = _forwardSpeed; lead.IsWhipCrushing = false;

        RecalculateSpacingTargets(false);
        FollowLeadTrail(lead, arena, dt);
        RecalculateSupportAuras();
        UpdateUnitTimersAndPassives(dt);
        EmitTireTracks(decals, dt);
    }

    public void AddNitro(float amount) => NitroFuel = Mathf.Clamp(NitroFuel + amount, 0f, 100f);

    public ConvoyUnit? FindNearestAlive(Vector2 pos, out float bestD2)
    {
        ConvoyUnit? best = null; bestD2 = float.MaxValue;
        for (int i = 0; i < Units.Count; i++)
        {
            if (!Units[i].IsAlive) continue;
            float d2 = pos.DistanceSquaredTo(Units[i].Position);
            if (d2 < bestD2) { bestD2 = d2; best = Units[i]; }
        }
        return best;
    }

    public static ConvoyUnit? FindAdjacentAlive(IReadOnlyList<ConvoyUnit> units, int index, int dir)
    {
        for (int i = index + dir; i >= 0 && i < units.Count; i += dir) if (units[i].IsAlive) return units[i];
        return null;
    }

    public Vector2 GetConvoyCentroid()
    {
        Vector2 sum = Vector2.Zero; int alive = 0;
        for (int i = 0; i < Units.Count; i++) if (Units[i].IsAlive) { sum += Units[i].Position; alive++; }
        return alive > 0 ? sum / alive : Vector2.Zero;
    }

    public int GetHighestTier()
    {
        int max = 1;
        for (int i = 0; i < Units.Count; i++) if (Units[i].Tier > max) max = Units[i].Tier;
        return max;
    }

    public float GetTotalMagnetRadius()
    {
        float r = GameConfig.BaseMagnetRadius;
        for (int i = 0; i < Units.Count; i++) if (Units[i].IsAlive) r += Units[i].Spec.MagnetBonus;
        return Mathf.Min(r, 520f);
    }

    public void NotifyPotentialUnitDeaths(bool[] wasAlive)
    {
        for (int i = 0; i < Units.Count && i < wasAlive.Length; i++)
            if (wasAlive[i] && !Units[i].IsAlive) OnUnitDisabled?.Invoke(Units[i].Position, Units[i].Spec);
    }

    public int CountCarriages(CarriageType type, int tier)
    {
        int c = 0;
        for (int i = 1; i < Units.Count; i++) if (Units[i].CarriageType == type && Units[i].Tier == tier) c++;
        return c;
    }

    public bool CanBuyCarriage(CarriageType type, int price, out bool autoMerge)
    {
        autoMerge = false;
        if (Scrap < price) return false;
        if (CarriageCount < GameConfig.MaxCarriages) return true;
        return autoMerge = CountCarriages(type, 1) >= 2;
    }

    public bool TryBuyCarriage(CarriageType type, int price, out bool autoMerged, out UnitSpec? resultSpec)
    {
        autoMerged = false; resultSpec = null;
        if (!CanBuyCarriage(type, price, out bool fullMerge)) return false;
        Scrap -= price;
        var spec = CarriageCatalog.GetCarriage(type, 1); var tail = Units[^1];
        Units.Add(new(_nextUnitId++, spec, tail.Position - Vector2.FromAngle(tail.Angle) * 32f, tail.Angle));
        resultSpec = spec;
        if (fullMerge && TryMergeCarriages(type, 1, out var up)) { autoMerged = true; resultSpec = up; }
        RefreshFormation();
        return true;
    }

    public bool TrySellCarriage(int idx, out int refund, out string soldName)
    {
        refund = 0; soldName = "";
        if (idx <= 0 || idx >= Units.Count) return false;
        var u = Units[idx]; refund = u.Spec.SellPrice;
        soldName = $"{u.Spec.DisplayName} {CarriageCatalog.GetTierStars(u.Tier)}";
        Units.RemoveAt(idx); _prevWheels.Remove(u.Id); Scrap += refund;
        RefreshFormation();
        return true;
    }

    public bool TryMoveCarriage(int from, int delta)
    {
        int to = from + delta;
        if (from <= 0 || from >= Units.Count || to <= 0 || to >= Units.Count || from == to) return false;
        var m = Units[from]; Units.RemoveAt(from); Units.Insert(to, m);
        RefreshFormation();
        return true;
    }

    public List<MergeCandidate> GetAvailableMerges()
    {
        var list = new List<MergeCandidate>(4);
        for (int tier = 1; tier <= 2; tier++)
            foreach (var t in CarriageCatalog.AllCarriageTypes)
                if (CountCarriages(t, tier) >= 3) list.Add(new(t, tier));
        return list;
    }

    public bool TryMergeCarriages(CarriageType type, int fromTier, out UnitSpec? upgradedSpec)
    {
        upgradedSpec = null;
        if (fromTier is < 1 or >= 3) return false;
        var match = new List<int>(4);
        for (int i = 1; i < Units.Count; i++) if (Units[i].CarriageType == type && Units[i].Tier == fromTier) match.Add(i);
        if (match.Count < 3) return false;

        var anchor = Units[match[0]];
        for (int k = 2; k >= 1; k--) { _prevWheels.Remove(Units[match[k]].Id); Units.RemoveAt(match[k]); }
        anchor.UpgradeToSpec(upgradedSpec = CarriageCatalog.GetCarriage(type, fromTier + 1));
        RefreshFormation();
        return true;
    }

    private void RefreshFormation() { RecalculateSpacingTargets(true); RecalculateSupportAuras(); }

    private void RecalculateSpacingTargets(bool snap)
    {
        float dist = 0f; ConvoyUnit? prev = null;
        for (int i = 0; i < Units.Count; i++)
        {
            var u = Units[i];
            if (!u.IsAlive) continue;
            if (prev != null) dist += prev.Spec.RearHitchOffset + u.Spec.FrontHitchOffset + GameConfig.HitchCouplerLength;
            u.TargetTrailDist = dist;
            if (snap || prev == null) u.CurrentTrailDist = dist;
            prev = u;
        }
    }

    private void FollowLeadTrail(ConvoyUnit lead, ArenaBounds arena, float dt)
    {
        if (Units.Count <= 1 || dt <= 0.00001f) return;
        int aliveCount = 0;
        for (int i = 1; i < Units.Count; i++) if (Units[i].IsAlive) aliveCount++;
        if (aliveCount == 0) return;

        float sBlend = 1f - Mathf.Exp(-7.5f * dt), wBlend = 1f - Mathf.Exp(-6.5f * dt);
        float targetWhip = _drifting ? -Mathf.Sign(_driftDelta) * 14f : 0f, maxSpeed = Mathf.Max(GameConfig.BaseCruiseSpeed * 2.8f, 440f);
        for (int i = 1, rank = 0; i < Units.Count; i++)
        {
            var u = Units[i];
            if (!u.IsAlive) { u.IsWhipCrushing = false; u.LateralWhipSpeed = 0f; continue; }
            float tailFactor = (float)++rank / aliveCount;
            Vector2 prevPos = u.Position;
            u.CurrentTrailDist = Mathf.Lerp(u.CurrentTrailDist, u.TargetTrailDist, sBlend);
            Trail.SampleAtDistanceBack(u.CurrentTrailDist, lead.Position, lead.Angle, out u.Position, out u.Angle);
            u.WhipOffset = Mathf.Lerp(u.WhipOffset, targetWhip * tailFactor, wBlend);
            Vector2 right = Vector2.FromAngle(u.Angle + Mathf.Pi * 0.5f);
            u.Position = arena.ClampPoint(u.Position + right * u.WhipOffset, u.Spec.CollisionRadius + 2f);
            u.Velocity = ((u.Position - prevPos) / dt).LimitLength(maxSpeed);
            u.ActualSpeed = u.Velocity.Length();
            u.LateralWhipSpeed = Mathf.Abs(u.Velocity.Dot(right));
            u.IsWhipCrushing = u.LateralWhipSpeed >= GameConfig.WhipCrushMinSpeed || (_drifting && tailFactor >= 0.55f);
        }
    }

    public void RecalculateSupportAuras()
    {
        for (int i = 0; i < Units.Count; i++) { var u = Units[i]; u.BuffFireRateMul = 1f; u.BuffHealPerSec = u.BuffShieldRegenBonus = 0f; u.BuffElementLevel = 0; }
        for (int i = 0; i < Units.Count; i++)
        {
            var sup = Units[i];
            if (!sup.IsAlive || sup.Spec.AuraFireRateBonus <= 0f) continue;
            sup.BuffHealPerSec += sup.Spec.AuraHealPerSec * 0.45f;
            for (int dir = -1; dir <= 1; dir += 2)
                if (FindAdjacentAlive(Units, i, dir) is { } t)
                {
                    t.BuffFireRateMul += sup.Spec.AuraFireRateBonus; t.BuffHealPerSec += sup.Spec.AuraHealPerSec;
                    t.BuffShieldRegenBonus += sup.Spec.AuraShieldRegenBonus; t.BuffElementLevel = Mathf.Max(t.BuffElementLevel, sup.Spec.AuraElementLevel);
                }
        }
    }

    private void UpdateUnitTimersAndPassives(float dt)
    {
        for (int i = 0; i < Units.Count; i++)
        {
            var u = Units[i];
            if (!u.IsAlive) continue;
            u.InvulnTimer = Mathf.Max(0f, u.InvulnTimer - dt); u.HitFlashTimer = Mathf.Max(0f, u.HitFlashTimer - dt);
            u.MergeGlowTimer = Mathf.Max(0f, u.MergeGlowTimer - dt); u.TurretRecoil = Mathf.Max(0f, u.TurretRecoil - 16f * dt);
            u.ShieldRegenDelay = Mathf.Max(0f, u.ShieldRegenDelay - dt);
            if (u.BounceZ > 0f || u.BounceVelZ > 0f)
            {
                u.BounceVelZ -= 360f * dt; u.BounceZ += u.BounceVelZ * dt;
                if (u.BounceZ <= 0f) u.BounceZ = u.BounceVelZ = 0f;
            }
            if (u.BuffHealPerSec > 0f) u.Heal(u.BuffHealPerSec * dt);
            if (u.MaxShield > 0f && u.Shield < u.MaxShield && u.ShieldRegenDelay <= 0f)
                u.Shield = Mathf.Min(u.MaxShield, u.Shield + (u.Spec.ShieldRegenPerSec + u.BuffShieldRegenBonus) * dt);
            if (u.Spec.ScrapGenAmount > 0 && u.Spec.ScrapGenInterval > 0f && (u.ScrapGenTimer -= dt) <= 0f)
            {
                u.ScrapGenTimer = u.Spec.ScrapGenInterval; Scrap += u.Spec.ScrapGenAmount;
                OnEngineerScrapGenerated?.Invoke(u.Position, u.Spec.ScrapGenAmount);
            }
        }
    }

    private void EmitTireTracks(GroundDecalLayer decals, float dt)
    {
        if ((_trackTimer -= dt) > 0f) return;
        _trackTimer = 0.045f;
        for (int i = 0; i < Units.Count; i++)
        {
            var u = Units[i];
            if (!u.IsAlive || u.BounceZ > 4f || u.ActualSpeed < 10f) continue;
            Vector2 right = Vector2.FromAngle(u.Angle + Mathf.Pi * 0.5f), rear = u.Position - Vector2.FromAngle(u.Angle) * (5f * u.Spec.VisualScale);
            Vector2 off = right * (5.5f * u.Spec.VisualScale), lw = rear - off, rw = rear + off;
            if (_prevWheels.TryGetValue(u.Id, out var prev) && prev.Left.DistanceSquaredTo(lw) < 900f)
            {
                bool skid = u.IsMainTractor ? _drifting : (u.IsWhipCrushing || _drifting), nitro = u.IsMainTractor && IsNitroActive;
                decals.AddTireTrack(prev.Left, lw, skid, nitro); decals.AddTireTrack(prev.Right, rw, skid, nitro);
            }
            _prevWheels[u.Id] = (lw, rw);
        }
    }
}
