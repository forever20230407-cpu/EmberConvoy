using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Arena;
using ConvoyArena.Data;
using ConvoyArena.Rendering;

namespace ConvoyArena.Convoy;

/// <summary>
/// 车队总控：驱动主车头驾驶、氮气与漂移甩尾物理、相邻光环计算以及商店编组操作。
/// </summary>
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
    private float _forwardSpeed;
    private float _driftDelta;
    private float _trackEmitTimer;
    private readonly Dictionary<int, (Vector2 Left, Vector2 Right)> _prevWheels = new();

    public event Action<Vector2, int>? OnEngineerScrapGenerated;
    public event Action<Vector2, UnitSpec>? OnUnitDisabled;

    /// <summary>
    /// 重置整局车队状态，仅保留初始主车头。
    /// </summary>
    public void ResetNewRun()
    {
        Units.Clear();
        _prevWheels.Clear();
        _nextUnitId = 1;
        Scrap = GameConfig.StartingScrap;

        var leadTractor = new ConvoyUnit(
            _nextUnitId++,
            CarriageCatalog.MainTractor,
            Vector2.Zero,
            -Mathf.Pi * 0.5f);
        Units.Add(leadTractor);

        PrepareForWaveStart();
    }

    /// <summary>
    /// 将全车队恢复满状态并在竞技场中央面朝北方整齐列队。
    /// </summary>
    public void PrepareForWaveStart()
    {
        _prevWheels.Clear();
        NitroFuel = 100f;
        IsNitroActive = false;
        _drifting = false;
        _driftDelta = 0f;
        _forwardSpeed = GameConfig.BaseCruiseSpeed;

        float northAngle = -Mathf.Pi * 0.5f;
        Vector2 forwardDir = Vector2.FromAngle(northAngle);
        LeadVelocity = forwardDir * _forwardSpeed;

        Trail.Reset(Vector2.Zero, northAngle, 520f);
        RecalculateSpacingTargets(snapImmediately: true);

        foreach (ConvoyUnit unit in Units)
        {
            unit.RestoreForNextWave();
            unit.Angle = northAngle;
            unit.TurretAngle = northAngle;
            unit.Position = -forwardDir * unit.CurrentTrailDist;
            unit.Velocity = LeadVelocity;
            unit.ActualSpeed = _forwardSpeed;
        }

        RecalculateSupportAuras();
    }

    /// <summary>
    /// 每帧更新车队行驶、碰撞滑墙、车厢循迹甩尾、光环、被动回血产铁及轮胎印。
    /// </summary>
    public void Update(Vector2 moveInput, bool nitroHeld, ArenaBounds arena, GroundDecalLayer decals, float deltaTime)
    {
        if (!IsMainTractorAlive)
        {
            _forwardSpeed = 0f;
            LeadVelocity = Vector2.Zero;
            IsNitroActive = false;
            _drifting = false;
            return;
        }

        ConvoyUnit lead = Units[0];
        UpdateNitroAndSteering(lead, moveInput, nitroHeld, deltaTime);
        MoveAndSlideLeadUnit(lead, moveInput, arena, deltaTime);
        RecordLeadTrailState(lead);

        RecalculateSpacingTargets(snapImmediately: false);
        FollowLeadTrail(lead, arena, deltaTime);
        RecalculateSupportAuras();
        UpdateUnitTimersAndPassives(deltaTime);
        EmitTireTracks(decals, deltaTime);
    }

    public void AddNitro(float amount)
    {
        NitroFuel = Mathf.Clamp(NitroFuel + amount, 0f, 100f);
    }

    public ConvoyUnit? FindNearestAlive(Vector2 position, out float bestDistanceSq)
    {
        ConvoyUnit? bestUnit = null;
        bestDistanceSq = float.MaxValue;

        for (int i = 0; i < Units.Count; i++)
        {
            ConvoyUnit unit = Units[i];
            if (!unit.IsAlive)
            {
                continue;
            }

            float distSq = position.DistanceSquaredTo(unit.Position);
            if (distSq < bestDistanceSq)
            {
                bestDistanceSq = distSq;
                bestUnit = unit;
            }
        }

        return bestUnit;
    }

    public static ConvoyUnit? FindAdjacentAlive(IReadOnlyList<ConvoyUnit> units, int startIndex, int stepDirection)
    {
        for (int i = startIndex + stepDirection; i >= 0 && i < units.Count; i += stepDirection)
        {
            if (units[i].IsAlive)
            {
                return units[i];
            }
        }

        return null;
    }

    public Vector2 GetConvoyCentroid()
    {
        Vector2 sum = Vector2.Zero;
        int aliveCount = 0;

        for (int i = 0; i < Units.Count; i++)
        {
            if (Units[i].IsAlive)
            {
                sum += Units[i].Position;
                aliveCount++;
            }
        }

        return aliveCount > 0 ? sum / aliveCount : Vector2.Zero;
    }

    public int GetHighestTier()
    {
        int highest = 1;
        for (int i = 0; i < Units.Count; i++)
        {
            if (Units[i].Tier > highest)
            {
                highest = Units[i].Tier;
            }
        }

        return highest;
    }

    public float GetTotalMagnetRadius()
    {
        float radius = GameConfig.BaseMagnetRadius;
        for (int i = 0; i < Units.Count; i++)
        {
            if (Units[i].IsAlive)
            {
                radius += Units[i].Spec.MagnetBonus;
            }
        }

        return Mathf.Min(radius, 520f);
    }

    /// <summary>
    /// 对比帧初存活快照，对本帧新损毁的单位派发损毁通知。
    /// </summary>
    public void NotifyPotentialUnitDeaths(bool[] wasAlive)
    {
        for (int i = 0; i < Units.Count && i < wasAlive.Length; i++)
        {
            if (wasAlive[i] && !Units[i].IsAlive)
            {
                OnUnitDisabled?.Invoke(Units[i].Position, Units[i].Spec);
            }
        }
    }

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

    /// <summary>
    /// 判断是否能购买指定 1 阶车厢；若车队已满但场上有 2 节同类 1 阶车厢，则允许满编直合购买。
    /// </summary>
    public bool CanBuyCarriage(CarriageType type, int price, out bool triggersAutoMerge)
    {
        triggersAutoMerge = false;
        if (Scrap < price)
        {
            return false;
        }

        if (CarriageCount < GameConfig.MaxCarriages)
        {
            return true;
        }

        triggersAutoMerge = CountCarriages(type, 1) >= 2;
        return triggersAutoMerge;
    }

    /// <summary>
    /// 购买并挂接新车厢，如触发满编直合则自动执行三合一聚变。
    /// </summary>
    public bool TryBuyCarriage(CarriageType type, int price, out bool autoMerged, out UnitSpec? resultSpec)
    {
        autoMerged = false;
        resultSpec = null;

        if (!CanBuyCarriage(type, price, out bool shouldAutoMerge))
        {
            return false;
        }

        Scrap -= price;

        UnitSpec spec = CarriageCatalog.GetCarriage(type, 1);
        ConvoyUnit tailUnit = Units[^1];
        Vector2 spawnPos = tailUnit.Position - Vector2.FromAngle(tailUnit.Angle) * 32f;
        Units.Add(new ConvoyUnit(_nextUnitId++, spec, spawnPos, tailUnit.Angle));

        resultSpec = spec;

        if (shouldAutoMerge && TryMergeCarriages(type, 1, out UnitSpec? upgradedSpec))
        {
            autoMerged = true;
            resultSpec = upgradedSpec;
        }

        RefreshFormation();
        return true;
    }

    public bool TrySellCarriage(int unitIndex, out int refund, out string soldName)
    {
        refund = 0;
        soldName = "";

        if (unitIndex <= 0 || unitIndex >= Units.Count)
        {
            return false;
        }

        ConvoyUnit target = Units[unitIndex];
        refund = target.Spec.SellPrice;
        soldName = $"{target.Spec.DisplayName} {CarriageCatalog.GetTierStars(target.Tier)}";

        Units.RemoveAt(unitIndex);
        _prevWheels.Remove(target.Id);
        Scrap += refund;

        RefreshFormation();
        return true;
    }

    public bool TryMoveCarriage(int fromIndex, int delta)
    {
        int toIndex = fromIndex + delta;
        if (fromIndex <= 0 || fromIndex >= Units.Count)
        {
            return false;
        }
        if (toIndex <= 0 || toIndex >= Units.Count || fromIndex == toIndex)
        {
            return false;
        }

        ConvoyUnit movedUnit = Units[fromIndex];
        Units.RemoveAt(fromIndex);
        Units.Insert(toIndex, movedUnit);

        RefreshFormation();
        return true;
    }

    public List<MergeCandidate> GetAvailableMerges()
    {
        var candidates = new List<MergeCandidate>(4);
        for (int tier = 1; tier <= 2; tier++)
        {
            foreach (CarriageType type in CarriageCatalog.AllCarriageTypes)
            {
                if (CountCarriages(type, tier) >= 3)
                {
                    candidates.Add(new MergeCandidate(type, tier));
                }
            }
        }

        return candidates;
    }

    /// <summary>
    /// 将 3 节同类型同阶车厢合成为 1 节更高阶车厢并保留在靠前的一节位置。
    /// </summary>
    public bool TryMergeCarriages(CarriageType type, int fromTier, out UnitSpec? upgradedSpec)
    {
        upgradedSpec = null;
        if (fromTier is < 1 or >= 3)
        {
            return false;
        }

        var matchedIndices = new List<int>(4);
        for (int i = 1; i < Units.Count; i++)
        {
            if (Units[i].CarriageType == type && Units[i].Tier == fromTier)
            {
                matchedIndices.Add(i);
            }
        }

        if (matchedIndices.Count < 3)
        {
            return false;
        }

        ConvoyUnit anchorUnit = Units[matchedIndices[0]];
        for (int k = 2; k >= 1; k--)
        {
            int removeIdx = matchedIndices[k];
            _prevWheels.Remove(Units[removeIdx].Id);
            Units.RemoveAt(removeIdx);
        }

        upgradedSpec = CarriageCatalog.GetCarriage(type, fromTier + 1);
        anchorUnit.UpgradeToSpec(upgradedSpec);

        RefreshFormation();
        return true;
    }

    public void RecalculateSupportAuras()
    {
        for (int i = 0; i < Units.Count; i++)
        {
            ConvoyUnit unit = Units[i];
            unit.BuffFireRateMul = 1f;
            unit.BuffHealPerSec = 0f;
            unit.BuffShieldRegenBonus = 0f;
            unit.BuffElementLevel = 0;
        }

        for (int i = 0; i < Units.Count; i++)
        {
            ConvoyUnit supportUnit = Units[i];
            if (!supportUnit.IsAlive || supportUnit.Spec.AuraFireRateBonus <= 0f)
            {
                continue;
            }

            // 辅助车厢自身享受 45% 的光环治疗效果，前后相邻各一节存活单位获得全额加成。
            supportUnit.BuffHealPerSec += supportUnit.Spec.AuraHealPerSec * 0.45f;

            ApplySupportAuraToNeighbor(supportUnit, FindAdjacentAlive(Units, i, -1));
            ApplySupportAuraToNeighbor(supportUnit, FindAdjacentAlive(Units, i, +1));
        }
    }

    private static void ApplySupportAuraToNeighbor(ConvoyUnit supportUnit, ConvoyUnit? neighbor)
    {
        if (neighbor == null)
        {
            return;
        }

        neighbor.BuffFireRateMul += supportUnit.Spec.AuraFireRateBonus;
        neighbor.BuffHealPerSec += supportUnit.Spec.AuraHealPerSec;
        neighbor.BuffShieldRegenBonus += supportUnit.Spec.AuraShieldRegenBonus;
        neighbor.BuffElementLevel = Mathf.Max(neighbor.BuffElementLevel, supportUnit.Spec.AuraElementLevel);
    }

    private void RefreshFormation()
    {
        RecalculateSpacingTargets(snapImmediately: true);
        RecalculateSupportAuras();
    }

    private void UpdateNitroAndSteering(ConvoyUnit lead, Vector2 moveInput, bool nitroHeld, float deltaTime)
    {
        IsNitroActive = nitroHeld && NitroFuel > 1f;
        float fuelRate = IsNitroActive ? -GameConfig.NitroBurnPerSec : GameConfig.NitroRegenPerSec;
        NitroFuel = Mathf.Clamp(NitroFuel + fuelRate * deltaTime, 0f, 100f);

        float turnRate = IsNitroActive ? GameConfig.NitroTurnRate : GameConfig.BaseTurnRate;
        _driftDelta = 0f;

        if (moveInput.LengthSquared() > 0.04f)
        {
            float angleDiff = Mathf.Wrap(moveInput.Angle() - lead.Angle, -Mathf.Pi, Mathf.Pi);
            float turnStep = Mathf.Clamp(angleDiff, -turnRate * deltaTime, turnRate * deltaTime);
            lead.Angle = Mathf.Wrap(lead.Angle + turnStep, -Mathf.Pi, Mathf.Pi);
            _driftDelta = angleDiff;
        }

        _drifting = Mathf.Abs(_driftDelta) > 0.58f;
        if (_drifting)
        {
            NitroFuel = Mathf.Min(100f, NitroFuel + GameConfig.DriftNitroGainPerSec * deltaTime);
        }

        _forwardSpeed = GameConfig.BaseCruiseSpeed * (IsNitroActive ? GameConfig.NitroSpeedMul : 1f);
        LeadVelocity = Vector2.FromAngle(lead.Angle) * _forwardSpeed;
    }

    private void MoveAndSlideLeadUnit(ConvoyUnit lead, Vector2 moveInput, ArenaBounds arena, float deltaTime)
    {
        lead.Position += LeadVelocity * deltaTime;

        float margin = lead.Spec.CollisionRadius + 4f;
        if (!arena.TryResolveWallHit(lead.Position, margin, out Vector2 clampedPos, out Vector2 inwardNormal))
        {
            return;
        }

        lead.Position = clampedPos;
        if (-LeadVelocity.Dot(inwardNormal) <= 0.01f)
        {
            return;
        }

        // 撞墙时沿着靠近当前输入或行驶方向的墙面切线自动顺滑转向，避免车头顶死。
        Vector2 tangentA = new(-inwardNormal.Y, inwardNormal.X);
        Vector2 referenceDir = moveInput.LengthSquared() > 0.04f
            ? moveInput.Normalized()
            : LeadVelocity.Normalized();

        Vector2 chosenTangent = referenceDir.Dot(tangentA) >= referenceDir.Dot(-tangentA)
            ? tangentA
            : -tangentA;

        lead.Angle = chosenTangent.Angle();
        LeadVelocity = chosenTangent * _forwardSpeed;
    }

    private void RecordLeadTrailState(ConvoyUnit lead)
    {
        Trail.Record(lead.Position, lead.Angle);
        lead.CurrentTrailDist = 0f;
        lead.TargetTrailDist = 0f;
        lead.LateralWhipSpeed = 0f;
        lead.WhipOffset = 0f;
        lead.Velocity = LeadVelocity;
        lead.ActualSpeed = _forwardSpeed;
        lead.IsWhipCrushing = false;
    }

    private void RecalculateSpacingTargets(bool snapImmediately)
    {
        float cumulativeDistance = 0f;
        ConvoyUnit? previousAlive = null;

        for (int i = 0; i < Units.Count; i++)
        {
            ConvoyUnit unit = Units[i];
            if (!unit.IsAlive)
            {
                continue;
            }

            if (previousAlive != null)
            {
                cumulativeDistance += previousAlive.Spec.RearHitchOffset
                    + unit.Spec.FrontHitchOffset
                    + GameConfig.HitchCouplerLength;
            }

            unit.TargetTrailDist = cumulativeDistance;
            if (snapImmediately || previousAlive == null)
            {
                unit.CurrentTrailDist = cumulativeDistance;
            }

            previousAlive = unit;
        }
    }

    private void FollowLeadTrail(ConvoyUnit lead, ArenaBounds arena, float deltaTime)
    {
        if (Units.Count <= 1 || deltaTime <= 0.00001f)
        {
            return;
        }

        int aliveFollowerCount = 0;
        for (int i = 1; i < Units.Count; i++)
        {
            if (Units[i].IsAlive)
            {
                aliveFollowerCount++;
            }
        }

        if (aliveFollowerCount == 0)
        {
            return;
        }

        float spacingBlend = 1f - Mathf.Exp(-7.5f * deltaTime);
        float whipBlend = 1f - Mathf.Exp(-6.5f * deltaTime);
        float targetWhipMax = _drifting ? -Mathf.Sign(_driftDelta) * 14f : 0f;
        float maxFollowerSpeed = Mathf.Max(GameConfig.BaseCruiseSpeed * 2.8f, 440f);

        int aliveRank = 0;
        for (int i = 1; i < Units.Count; i++)
        {
            ConvoyUnit unit = Units[i];
            if (!unit.IsAlive)
            {
                unit.IsWhipCrushing = false;
                unit.LateralWhipSpeed = 0f;
                continue;
            }

            aliveRank++;
            float tailFactor = (float)aliveRank / aliveFollowerCount;
            UpdateFollowerUnit(
                unit,
                lead,
                arena,
                tailFactor,
                spacingBlend,
                whipBlend,
                targetWhipMax,
                maxFollowerSpeed,
                deltaTime);
        }
    }

    private void UpdateFollowerUnit(
        ConvoyUnit unit,
        ConvoyUnit lead,
        ArenaBounds arena,
        float tailFactor,
        float spacingBlend,
        float whipBlend,
        float targetWhipMax,
        float maxFollowerSpeed,
        float deltaTime)
    {
        Vector2 previousPos = unit.Position;

        unit.CurrentTrailDist = Mathf.Lerp(unit.CurrentTrailDist, unit.TargetTrailDist, spacingBlend);
        Trail.SampleAtDistanceBack(unit.CurrentTrailDist, lead.Position, lead.Angle, out unit.Position, out unit.Angle);

        unit.WhipOffset = Mathf.Lerp(unit.WhipOffset, targetWhipMax * tailFactor, whipBlend);
        Vector2 rightVector = Vector2.FromAngle(unit.Angle + Mathf.Pi * 0.5f);
        Vector2 whippedPosition = unit.Position + rightVector * unit.WhipOffset;
        unit.Position = arena.ClampPoint(whippedPosition, unit.Spec.CollisionRadius + 2f);

        unit.Velocity = ((unit.Position - previousPos) / deltaTime).LimitLength(maxFollowerSpeed);
        unit.ActualSpeed = unit.Velocity.Length();
        unit.LateralWhipSpeed = Mathf.Abs(unit.Velocity.Dot(rightVector));

        bool highLateralSpeed = unit.LateralWhipSpeed >= GameConfig.WhipCrushMinSpeed;
        bool driftingTailUnit = _drifting && tailFactor >= 0.55f;
        unit.IsWhipCrushing = highLateralSpeed || driftingTailUnit;
    }

    private void UpdateUnitTimersAndPassives(float deltaTime)
    {
        for (int i = 0; i < Units.Count; i++)
        {
            ConvoyUnit unit = Units[i];
            if (!unit.IsAlive)
            {
                continue;
            }

            UpdateSingleUnitPassives(unit, deltaTime);
        }
    }

    private void UpdateSingleUnitPassives(ConvoyUnit unit, float deltaTime)
    {
        unit.InvulnTimer = Mathf.Max(0f, unit.InvulnTimer - deltaTime);
        unit.HitFlashTimer = Mathf.Max(0f, unit.HitFlashTimer - deltaTime);
        unit.MergeGlowTimer = Mathf.Max(0f, unit.MergeGlowTimer - deltaTime);
        unit.TurretRecoil = Mathf.Max(0f, unit.TurretRecoil - 16f * deltaTime);
        unit.ShieldRegenDelay = Mathf.Max(0f, unit.ShieldRegenDelay - deltaTime);

        if (unit.BounceZ > 0f || unit.BounceVelZ > 0f)
        {
            unit.BounceVelZ -= 360f * deltaTime;
            unit.BounceZ += unit.BounceVelZ * deltaTime;
            if (unit.BounceZ <= 0f)
            {
                unit.BounceZ = 0f;
                unit.BounceVelZ = 0f;
            }
        }

        if (unit.BuffHealPerSec > 0f)
        {
            unit.Heal(unit.BuffHealPerSec * deltaTime);
        }

        if (unit.MaxShield > 0f && unit.Shield < unit.MaxShield && unit.ShieldRegenDelay <= 0f)
        {
            float regenRate = unit.Spec.ShieldRegenPerSec + unit.BuffShieldRegenBonus;
            unit.Shield = Mathf.Min(unit.MaxShield, unit.Shield + regenRate * deltaTime);
        }

        if (unit.Spec.ScrapGenAmount > 0 && unit.Spec.ScrapGenInterval > 0f)
        {
            unit.ScrapGenTimer -= deltaTime;
            if (unit.ScrapGenTimer <= 0f)
            {
                unit.ScrapGenTimer = unit.Spec.ScrapGenInterval;
                Scrap += unit.Spec.ScrapGenAmount;
                OnEngineerScrapGenerated?.Invoke(unit.Position, unit.Spec.ScrapGenAmount);
            }
        }
    }

    private void EmitTireTracks(GroundDecalLayer decals, float deltaTime)
    {
        _trackEmitTimer -= deltaTime;
        if (_trackEmitTimer > 0f)
        {
            return;
        }

        _trackEmitTimer = 0.045f;

        for (int i = 0; i < Units.Count; i++)
        {
            ConvoyUnit unit = Units[i];
            if (!unit.IsAlive || unit.BounceZ > 4f || unit.ActualSpeed < 10f)
            {
                continue;
            }

            Vector2 rightVector = Vector2.FromAngle(unit.Angle + Mathf.Pi * 0.5f);
            Vector2 rearCenter = unit.Position - Vector2.FromAngle(unit.Angle) * (5f * unit.Spec.VisualScale);
            Vector2 wheelHalfWidth = rightVector * (5.5f * unit.Spec.VisualScale);

            Vector2 leftWheel = rearCenter - wheelHalfWidth;
            Vector2 rightWheel = rearCenter + wheelHalfWidth;

            if (_prevWheels.TryGetValue(unit.Id, out var previous) &&
                previous.Left.DistanceSquaredTo(leftWheel) < 900f)
            {
                bool isSkidding = unit.IsMainTractor ? _drifting : (unit.IsWhipCrushing || _drifting);
                bool isNitroFlame = unit.IsMainTractor && IsNitroActive;

                decals.AddTireTrack(previous.Left, leftWheel, isSkidding, isNitroFlame);
                decals.AddTireTrack(previous.Right, rightWheel, isSkidding, isNitroFlame);
            }

            _prevWheels[unit.Id] = (leftWheel, rightWheel);
        }
    }
}
