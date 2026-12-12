using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Arena;
using ConvoyArena.Data;
using ConvoyArena.Rendering;

namespace ConvoyArena.Convoy;

/// <summary>
/// 车队总控：驱动主车驾驶物理（受底盘与总载重影响）、电力超频网络、邻厢支援光环、
/// 备件仓库管理、零件自由组装、随机重组与二合一升阶。
/// </summary>
public sealed partial class ConvoyController
{
    internal const float ParkedModuleAngle = -.29f;

    public List<ConvoyUnit> Units { get; } = new(8);
    public List<SpareItem> SpareParts { get; } = new(GameConfig.MaxSpareItems);
    public BreadcrumbTrail Trail { get; } = new(2048, 3.5f);

    public int Scrap { get; set; }
    public float NitroFuel { get; private set; } = 100f;
    public bool IsNitroActive { get; private set; }
    public Vector2 LeadVelocity { get; private set; }

    // 实时电网与牵引载重遥测
    public int TotalPowerOutput { get; private set; }
    public int TotalPowerDemand { get; private set; }
    public int PowerSurplus => TotalPowerOutput - TotalPowerDemand;
    public bool IsPowerDeficit => TotalPowerOutput < TotalPowerDemand;
    public float GlobalPowerFireRateMul { get; private set; } = 1f;
    public float GlobalPowerNitroRegenBonus { get; private set; }

    public int TotalConvoyWeight { get; private set; }
    public int TowCapacity => (MainTractor?.TowCapacity ?? 12) + (Run.Has(RigId.LongHaul) ? 6 : 0);
    public int MaxCarriages => MainTractor?.MaxCarriages ?? GameConfig.MaxCarriages;
    public bool IsOverweight => TotalConvoyWeight > TowCapacity;
    public float WeightSpeedFactor { get; private set; } = 1f;

    public ConvoyUnit? MainTractor => Units.Count > 0 ? Units[0] : null;
    public bool IsMainTractorAlive => Units.Count > 0 && Units[0].IsAlive;
    public int CarriageCount => Mathf.Max(0, Units.Count - 1);
    public Vector2 LeadPosition => Units.Count > 0 ? Units[0].Position : Vector2.Zero;
    public float LeadActualSpeed => Units.Count > 0 && Units[0].IsAlive ? Units[0].ActualSpeed : 0f;

    private int _nextUnitId = 1;
    private int _nextPartInstanceId = 1;
    private bool _drifting;
    private float _forwardSpeed;
    private float _driftDelta;
    private float _trackEmitTimer;
    private float _wallHitCooldown;
    private readonly Dictionary<int, (Vector2 Left, Vector2 Right)> _prevWheels = new();

    public event Action<Vector2, int>? OnEngineerScrapGenerated;
    public event Action<Vector2, ConvoyUnit>? OnUnitDisabled;
    public event Action<Vector2, float>? OnWallHit;

    private int AllocatePartId() => _nextPartInstanceId++;

    /// <summary>
    /// 重置整局车队状态：装配初始顶置主炮牵引车与 1 节装有自动机枪塔的平板车厢。
    /// </summary>
    public void ResetNewRun()
    {
        Run.Reset();
        Units.Clear();
        SpareParts.Clear();
        _prevWheels.Clear();
        _nextUnitId = 1;
        _nextPartInstanceId = 1;
        Scrap = GameConfig.StartingScrap;

        var starterTurret = new TractorPartInstance(AllocatePartId(), PartCatalog.GetTractorPart(PartCatalog.DefaultTurretId));

        float northAngle = -Mathf.Pi * 0.5f;
        var leadUnit = new ConvoyUnit(_nextUnitId++, starterTurret, Vector2.Zero, northAngle);
        Units.Add(leadUnit);

        var starterHull = new CarriageHullInstance(AllocatePartId(), PartCatalog.GetCarriageHull(PartCatalog.DefaultStarterHullId));
        var starterCarriage = new ConvoyUnit(_nextUnitId++, starterHull, new Vector2(0f, 38f), northAngle);
        starterCarriage.MountedModules[0] = new MountModuleInstance(
            AllocatePartId(),
            PartCatalog.GetMountModule(PartCatalog.DefaultStarterModuleId));
        starterCarriage.RebuildDerivedStats(resetVitals: true);
        Units.Add(starterCarriage);

        PositionForService();
    }

    /// <summary>
    /// 恢复全车队，并从同一个起点、方向铺设车身及循迹路径。新局默认在场地中央朝北。
    /// </summary>
    public void PositionForService(Vector2 origin = default, float heading = -Mathf.Pi * 0.5f)
    {
        _prevWheels.Clear();
        NitroFuel = 100f;
        IsNitroActive = false;
        _drifting = false;
        _driftDelta = 0f;
        _wallHitCooldown = 0f;

        foreach (var unit in Units) unit.RestoreForNextWave();
        RecalculateSpacingTargets(snapImmediately: true);
        RecalculatePowerAndSupportNetwork();

        float cruise = (MainTractor?.CruiseSpeed ?? GameConfig.BaseCruiseSpeed) * WeightSpeedFactor;
        _forwardSpeed = cruise;

        Vector2 forwardDir = Vector2.FromAngle(heading);
        LeadVelocity = forwardDir * _forwardSpeed;

        Trail.Reset(origin, heading, 520f);

        foreach (ConvoyUnit unit in Units)
        {
            unit.Angle = heading;
            unit.VisualSlipAngle = 0f;
            unit.TurretAngle = heading;
            unit.TurretRecoil = 0f;
            unit.MergeGlowTimer = 0f;
            unit.Position = origin - forwardDir * unit.CurrentTrailDist;
            unit.Velocity = LeadVelocity;
            unit.ActualSpeed = _forwardSpeed;
            foreach (var mod in unit.MountedModules)
                if (mod != null) mod.TurretAngle = heading;
        }
    }

    /// <summary>
    /// 改装操作会重算每节车的循迹距离。停车时直接按该距离排开，避免推进驾驶、产铁或冷却。
    /// </summary>
    public void StepParkedFormation(Vector2 origin, float dt, float aimBlend)
    {
        LeadVelocity = Vector2.Zero;
        foreach (ConvoyUnit unit in Units)
        {
            unit.Position = origin - Vector2.Right * unit.CurrentTrailDist;
            unit.Velocity = Vector2.Zero;
            unit.ActualSpeed = 0f;
            unit.TurretAngle = -.16f * aimBlend;
            foreach (var module in unit.MountedModules)
                if (module != null) module.TurretAngle = ParkedModuleAngle * aimBlend;

            // 放大的整备镜头下，升阶只让悬挂轻压回弹一次。
            unit.MergeGlowTimer = Mathf.Max(0f, unit.MergeGlowTimer - 2.4f * dt);
            unit.BounceZ = 1.25f * Mathf.Sin(unit.MergeGlowTimer * Mathf.Pi);
            unit.BounceVelZ = 0f;
        }
    }

    /// <summary>
    /// 每帧更新车队行驶、碰撞滑墙、车厢循迹甩尾、电网光环、被动回血产铁及轮胎印。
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
        _wallHitCooldown = Mathf.Max(0f, _wallHitCooldown - deltaTime);
        IsNitroActive = nitroHeld && NitroFuel > 1f;
        RecalculatePowerAndSupportNetwork();
        UpdateNitroAndSteering(lead, moveInput, deltaTime);
        MoveAndSlideLeadUnit(lead, moveInput, arena, deltaTime);
        RecordLeadTrailState(lead);

        RecalculateSpacingTargets(snapImmediately: false);
        FollowLeadTrail(lead, arena, deltaTime);
        UpdateUnitTimersAndPassives(deltaTime);
        StepRigs(deltaTime);
        EmitTireTracks(decals, deltaTime);
    }

    public void SetCinematicProtection(bool protectedState)
    {
        for (int i = 0; i < Units.Count; i++)
        {
            Units[i].CinematicProtected = protectedState;
        }
    }

    public void AddNitro(float amount)
    {
        NitroFuel = Mathf.Clamp(NitroFuel + amount, 0f, 100f);
    }

    public bool TryConsumeNitro(float amount)
    {
        if (NitroFuel < amount)
        {
            return false;
        }

        NitroFuel = Mathf.Max(0f, NitroFuel - amount);
        return true;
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
            if (Units[i].DisplayTier > highest)
            {
                highest = Units[i].DisplayTier;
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
                radius += Units[i].MagnetBonus;
            }
        }

        return Mathf.Min(radius, 540f);
    }

    public void NotifyPotentialUnitDeaths(bool[] wasAlive)
    {
        for (int i = 0; i < Units.Count && i < wasAlive.Length; i++)
        {
            if (wasAlive[i] && !Units[i].IsAlive)
            {
                OnUnitDisabled?.Invoke(Units[i].Position, Units[i]);
            }
        }
    }

    public int GetTotalFreeModuleSockets()
    {
        int free = 0;
        for (int i = 1; i < Units.Count; i++)
        {
            for (int s = 0; s < Units[i].MountedModules.Length; s++)
            {
                if (Units[i].MountedModules[s] == null)
                {
                    free++;
                }
            }
        }
        return free;
    }

    public int CountOwnedItems(FusionTargetKind kind, string defId, int tier)
    {
        int count = 0;
        switch (kind)
        {
            case FusionTargetKind.TractorPart:
                if (MainTractor?.TractorTurret is { } turret && turret.Def.Id == defId && turret.Tier == tier)
                {
                    count++;
                }
                for (int i = 0; i < SpareParts.Count; i++)
                {
                    if (SpareParts[i].Kind == SpareItemKind.TractorPart &&
                        SpareParts[i].TractorPart!.Def.Id == defId &&
                        SpareParts[i].TractorPart!.Tier == tier)
                    {
                        count++;
                    }
                }
                break;

            case FusionTargetKind.CarriageHull:
                for (int i = 1; i < Units.Count; i++)
                {
                    if (Units[i].Hull is { } h && h.Def.Id == defId && h.Tier == tier)
                    {
                        count++;
                    }
                }
                break;

            case FusionTargetKind.MountModule:
                for (int i = 1; i < Units.Count; i++)
                {
                    for (int s = 0; s < Units[i].MountedModules.Length; s++)
                    {
                        if (Units[i].MountedModules[s] is { } m && m.Def.Id == defId && m.Tier == tier)
                        {
                            count++;
                        }
                    }
                }
                for (int i = 0; i < SpareParts.Count; i++)
                {
                    if (SpareParts[i].Kind == SpareItemKind.MountModule &&
                        SpareParts[i].MountModule!.Def.Id == defId &&
                        SpareParts[i].MountModule!.Tier == tier)
                    {
                        count++;
                    }
                }
                break;
        }
        return count;
    }

    // ==================== 商店购买与装配操作 ====================

    public bool CanBuyOffer(ShopOffer offer, out string reason)
    {
        reason = "";
        if (offer.Sold)
        {
            reason = "已售出";
            return false;
        }

        if (Scrap < offer.Price)
        {
            reason = "废铁不足";
            return false;
        }

        switch (offer.Kind)
        {
            case ShopOfferKind.Rig:
                if (offer.Rig is not { } rig || Run.Has(rig.Id))
                {
                    reason = "已装配同款";
                    return false;
                }
                if (rig.Id == RigId.Escort && CarriageCount < 3)
                {
                    reason = "押运需要至少三节车厢";
                    return false;
                }
                return true;

            case ShopOfferKind.TractorPart:
                return true; // 始终可装入主车（旧件入备件库或自动折现回收）

            case ShopOfferKind.CarriageHull:
                if (CarriageCount < MaxCarriages)
                {
                    return true;
                }
                if (offer.Tier < 3 && CountOwnedItems(FusionTargetKind.CarriageHull, offer.CarriageHull!.Id, offer.Tier) >= 1)
                {
                    return true; // 满编直合升阶
                }
                reason = $"车厢已满 ({CarriageCount}/{MaxCarriages})";
                return false;

            case ShopOfferKind.MountModule:
                if (GetTotalFreeModuleSockets() > 0 || SpareParts.Count < GameConfig.MaxSpareItems)
                {
                    return true;
                }
                if (offer.Tier < 3 && CountOwnedItems(FusionTargetKind.MountModule, offer.MountModule!.Id, offer.Tier) >= 1)
                {
                    return true; // 满仓直合升阶
                }
                reason = "车厢装载位与备件库均已满";
                return false;

            default:
                return false;
        }
    }

    /// <summary>
    /// 购买商店货架上的任意商品（主车零件 / 车厢平台 / 装载模块），支持智能装配与满仓二合一升阶。
    /// </summary>
    public bool TryBuyOffer(ShopOffer offer, int preferredCarriageIndex, out string message, out bool fused)
    {
        message = "";
        fused = false;

        if (!CanBuyOffer(offer, out string reason))
        {
            message = reason;
            return false;
        }

        Scrap -= offer.Price;

        bool succeeded = offer.Kind switch
        {
            ShopOfferKind.Rig => InstallRig(offer.Rig!, out message),
            ShopOfferKind.TractorPart => CompleteBuyTractorPart(offer.TractorPart!, offer.Tier, offer.Affix, out message, out fused),
            ShopOfferKind.CarriageHull => CompleteBuyCarriageHull(offer.CarriageHull!, offer.Tier, offer.Affix, out message, out fused),
            ShopOfferKind.MountModule => CompleteBuyMountModule(offer.MountModule!, offer.Tier, offer.Affix, preferredCarriageIndex, out message, out fused),
            _ => false
        };

        if (!succeeded)
        {
            Scrap += offer.Price;
        }

        return succeeded;
    }

    private bool CompleteBuyTractorPart(TractorPartDef def, int tier, PartAffix affix, out string message, out bool fused)
    {
        fused = false;
        ConvoyUnit tractorUnit = Units[0];
        TractorPartInstance current = tractorUnit.TractorTurret!;

        // 若与主车当前所装主炮同款同阶，直接二合一升阶！
        if (current.Def.Id == def.Id && current.Tier == tier && tier < 3)
        {
            current.Tier = tier + 1;
            current.Affix = PartScaling.PickBetterAffix(current.Affix, affix);
            tractorUnit.RebuildDerivedStats(resetVitals: true);
            tractorUnit.TriggerUpgradeFeedback();
            RefreshFormation(resetVitals: false);
            fused = true;
            message = $"二合一升阶：{current.FullDisplayName} (T{current.Tier})！";
            return true;
        }

        var newPart = new TractorPartInstance(AllocatePartId(), def, tier, affix);
        TractorPartInstance oldPart = current;
        tractorUnit.TractorTurret = newPart;
        tractorUnit.RebuildDerivedStats(resetVitals: true);

        if (SpareParts.Count < GameConfig.MaxSpareItems)
        {
            SpareParts.Add(new SpareItem(oldPart));
            message = $"主车已换装 {newPart.FullDisplayName} (T{newPart.Tier})，旧炮台 {oldPart.Def.DisplayName} 已入备件库";
        }
        else
        {
            int refund = oldPart.SellPrice;
            Scrap += refund;
            message = $"主车已换装 {newPart.FullDisplayName} (T{newPart.Tier})，备件库已满，旧炮台自动拆解 +{refund} 废铁";
        }

        RefreshFormation(resetVitals: false);
        return true;
    }

    private bool CompleteBuyCarriageHull(CarriageHullDef def, int tier, PartAffix affix, out string message, out bool fused)
    {
        fused = false;

        // 满编时自动与场上同款同阶车厢二合一升阶
        if (CarriageCount >= MaxCarriages && tier < 3)
        {
            for (int i = 1; i < Units.Count; i++)
            {
                if (Units[i].Hull is { } h && h.Def.Id == def.Id && h.Tier == tier)
                {
                    h.Tier = tier + 1;
                    h.Affix = PartScaling.PickBetterAffix(h.Affix, affix);
                    Units[i].RebuildDerivedStats(resetVitals: true);
                    Units[i].TriggerUpgradeFeedback();
                    RefreshFormation(resetVitals: false);
                    fused = true;
                    message = $"满编直合升阶：{h.FullDisplayName} (T{h.Tier})！";
                    return true;
                }
            }
        }

        var hull = new CarriageHullInstance(AllocatePartId(), def, tier, affix);
        ConvoyUnit tailUnit = Units[^1];
        Vector2 spawnPos = tailUnit.Position - Vector2.FromAngle(tailUnit.Angle) * 36f;
        Units.Add(new ConvoyUnit(_nextUnitId++, hull, spawnPos, tailUnit.Angle));

        RefreshFormation(resetVitals: false);
        message = $"已加挂 {hull.FullDisplayName} (T{hull.Tier} · {def.Sockets.Length} 装载位)";
        return true;
    }

    private bool CompleteBuyMountModule(
        MountModuleDef def,
        int tier,
        PartAffix affix,
        int preferredCarriageIndex,
        out string message,
        out bool fused)
    {
        fused = false;
        var newModule = new MountModuleInstance(AllocatePartId(), def, tier, affix);

        // 1. 优先尝试装入用户选中的车厢空装载位
        if (preferredCarriageIndex >= 1 && preferredCarriageIndex < Units.Count)
        {
            int emptySocket = Units[preferredCarriageIndex].FindFirstEmptySocket();
            if (emptySocket >= 0)
            {
                Units[preferredCarriageIndex].MountedModules[emptySocket] = newModule;
                Units[preferredCarriageIndex].RebuildDerivedStats(resetVitals: true);
                RefreshFormation(resetVitals: false);
                message = $"已将 {newModule.FullDisplayName} 装入 #{preferredCarriageIndex + 1} 号车厢装载位 {emptySocket + 1}";
                return true;
            }
        }

        // 2. 自动寻找车队中第一个空装载位装入
        for (int i = 1; i < Units.Count; i++)
        {
            int emptySocket = Units[i].FindFirstEmptySocket();
            if (emptySocket >= 0)
            {
                Units[i].MountedModules[emptySocket] = newModule;
                Units[i].RebuildDerivedStats(resetVitals: true);
                RefreshFormation(resetVitals: false);
                message = $"已自动装入 #{i + 1} 号车厢：{newModule.FullDisplayName} (T{newModule.Tier})";
                return true;
            }
        }

        // 3. 无空装载位时放入备件库
        if (SpareParts.Count < GameConfig.MaxSpareItems)
        {
            SpareParts.Add(new SpareItem(newModule));
            message = $"车厢装载位已满，{newModule.FullDisplayName} 已放入备件库";
            return true;
        }

        // 4. 满位且满备件库时尝试直接与已装模块或备件库同款模块二合一升阶
        if (tier < 3)
        {
            for (int i = 1; i < Units.Count; i++)
            {
                for (int s = 0; s < Units[i].MountedModules.Length; s++)
                {
                    if (Units[i].MountedModules[s] is { } existing && existing.Def.Id == def.Id && existing.Tier == tier)
                    {
                        existing.Tier = tier + 1;
                        existing.Affix = PartScaling.PickBetterAffix(existing.Affix, affix);
                        Units[i].RebuildDerivedStats(resetVitals: true);
                        Units[i].TriggerUpgradeFeedback();
                        RefreshFormation(resetVitals: false);
                        fused = true;
                        message = $"满仓直合升阶：{existing.FullDisplayName} (T{existing.Tier})！";
                        return true;
                    }
                }
            }

            for (int i = 0; i < SpareParts.Count; i++)
            {
                if (SpareParts[i].Kind == SpareItemKind.MountModule &&
                    SpareParts[i].MountModule is { } spareExisting &&
                    spareExisting.Def.Id == def.Id &&
                    spareExisting.Tier == tier)
                {
                    spareExisting.Tier = tier + 1;
                    spareExisting.Affix = PartScaling.PickBetterAffix(spareExisting.Affix, affix);
                    fused = true;
                    message = $"备件直合升阶：{spareExisting.FullDisplayName} (T{spareExisting.Tier})！";
                    return true;
                }
            }
        }

        message = "车厢装载位与备件库均已满";
        return false;
    }

    /// <summary>
    /// 从备件库换装主车顶置主炮（旧炮台回落至原备件槽）。
    /// </summary>
    public bool TryEquipSpareTractorPart(int spareIndex, out string message, out bool fused)
    {
        message = "";
        fused = false;
        if (spareIndex < 0 || spareIndex >= SpareParts.Count || SpareParts[spareIndex].Kind != SpareItemKind.TractorPart)
        {
            return false;
        }

        TractorPartInstance sparePart = SpareParts[spareIndex].TractorPart!;
        ConvoyUnit tractorUnit = Units[0];
        TractorPartInstance current = tractorUnit.TractorTurret!;

        if (current.Def.Id == sparePart.Def.Id && current.Tier == sparePart.Tier && current.Tier < 3)
        {
            current.Tier++;
            current.Affix = PartScaling.PickBetterAffix(current.Affix, sparePart.Affix);
            SpareParts.RemoveAt(spareIndex);
            tractorUnit.RebuildDerivedStats(resetVitals: true);
            tractorUnit.TriggerUpgradeFeedback();
            RefreshFormation(resetVitals: false);
            fused = true;
            message = $"二合一升阶：{current.FullDisplayName} (T{current.Tier})！";
            return true;
        }

        TractorPartInstance oldPart = current;
        tractorUnit.TractorTurret = sparePart;
        SpareParts[spareIndex] = new SpareItem(oldPart);
        tractorUnit.RebuildDerivedStats(resetVitals: true);
        RefreshFormation(resetVitals: false);
        message = $"主车已换装 {sparePart.FullDisplayName}，旧炮台已放回备件库";
        return true;
    }

    /// <summary>
    /// 将备件库中的模块装入指定车厢装载位；若同款同阶则直接二合一升阶，否则交换位置。
    /// </summary>
    public bool TryMountSpareModule(int spareIndex, int unitIndex, int socketIndex, out string message, out bool fused)
    {
        message = "";
        fused = false;
        if (spareIndex < 0 || spareIndex >= SpareParts.Count || SpareParts[spareIndex].Kind != SpareItemKind.MountModule)
        {
            return false;
        }
        if (unitIndex <= 0 || unitIndex >= Units.Count)
        {
            return false;
        }

        ConvoyUnit carriage = Units[unitIndex];
        if (socketIndex < 0 || socketIndex >= carriage.MountedModules.Length)
        {
            return false;
        }

        MountModuleInstance spareMod = SpareParts[spareIndex].MountModule!;
        MountModuleInstance? existing = carriage.MountedModules[socketIndex];

        if (existing == null)
        {
            carriage.MountedModules[socketIndex] = spareMod;
            SpareParts.RemoveAt(spareIndex);
            carriage.RebuildDerivedStats(resetVitals: true);
            RefreshFormation(resetVitals: false);
            message = $"已安装 {spareMod.FullDisplayName} 至 #{unitIndex + 1} 号车厢";
            return true;
        }

        if (existing.Def.Id == spareMod.Def.Id && existing.Tier == spareMod.Tier && existing.Tier < 3)
        {
            existing.Tier++;
            existing.Affix = PartScaling.PickBetterAffix(existing.Affix, spareMod.Affix);
            SpareParts.RemoveAt(spareIndex);
            carriage.RebuildDerivedStats(resetVitals: true);
            carriage.TriggerUpgradeFeedback();
            RefreshFormation(resetVitals: false);
            fused = true;
            message = $"二合一升阶：{existing.FullDisplayName} (T{existing.Tier})！";
            return true;
        }

        carriage.MountedModules[socketIndex] = spareMod;
        SpareParts[spareIndex] = new SpareItem(existing);
        carriage.RebuildDerivedStats(resetVitals: true);
        RefreshFormation(resetVitals: false);
        message = $"已交换 {spareMod.FullDisplayName} ↔ {existing.FullDisplayName}";
        return true;
    }

    /// <summary>
    /// 在两节车厢的装载位之间移动、交换或二合一升阶模块。
    /// </summary>
    public bool TryMoveOrSwapMountedModule(
        int fromUnit,
        int fromSocket,
        int toUnit,
        int toSocket,
        out string message,
        out bool fused)
    {
        message = "";
        fused = false;

        if (fromUnit <= 0 || fromUnit >= Units.Count || toUnit <= 0 || toUnit >= Units.Count)
        {
            return false;
        }
        if (fromUnit == toUnit && fromSocket == toSocket)
        {
            return false;
        }

        ConvoyUnit srcUnit = Units[fromUnit];
        ConvoyUnit dstUnit = Units[toUnit];
        if (fromSocket < 0 || fromSocket >= srcUnit.MountedModules.Length ||
            toSocket < 0 || toSocket >= dstUnit.MountedModules.Length)
        {
            return false;
        }

        MountModuleInstance? srcMod = srcUnit.MountedModules[fromSocket];
        if (srcMod == null)
        {
            return false;
        }

        MountModuleInstance? dstMod = dstUnit.MountedModules[toSocket];

        if (dstMod != null && dstMod.Def.Id == srcMod.Def.Id && dstMod.Tier == srcMod.Tier && dstMod.Tier < 3)
        {
            dstMod.Tier++;
            dstMod.Affix = PartScaling.PickBetterAffix(dstMod.Affix, srcMod.Affix);
            srcUnit.MountedModules[fromSocket] = null;
            srcUnit.RebuildDerivedStats(resetVitals: true);
            dstUnit.RebuildDerivedStats(resetVitals: true);
            dstUnit.TriggerUpgradeFeedback();
            RefreshFormation(resetVitals: false);
            fused = true;
            message = $"二合一升阶：{dstMod.FullDisplayName} (T{dstMod.Tier})！";
            return true;
        }

        dstUnit.MountedModules[toSocket] = srcMod;
        srcUnit.MountedModules[fromSocket] = dstMod;
        srcUnit.RebuildDerivedStats(resetVitals: true);
        dstUnit.RebuildDerivedStats(resetVitals: true);
        RefreshFormation(resetVitals: false);
        message = dstMod == null
            ? $"已将 {srcMod.FullDisplayName} 移至 #{toUnit + 1} 号车厢"
            : $"已互换 {srcMod.FullDisplayName} ↔ {dstMod.FullDisplayName}";
        return true;
    }

    /// <summary>
    /// 将车厢装载位上的模块拆回备件库。
    /// </summary>
    public bool TryUnmountModuleToSpare(int unitIndex, int socketIndex, out string message)
    {
        message = "";
        if (unitIndex <= 0 || unitIndex >= Units.Count)
        {
            return false;
        }

        ConvoyUnit carriage = Units[unitIndex];
        if (socketIndex < 0 || socketIndex >= carriage.MountedModules.Length || carriage.MountedModules[socketIndex] == null)
        {
            return false;
        }

        if (SpareParts.Count >= GameConfig.MaxSpareItems)
        {
            message = $"备件库已满 ({GameConfig.MaxSpareItems}/{GameConfig.MaxSpareItems})，请先拆卖或安装部分备件";
            return false;
        }

        MountModuleInstance mod = carriage.MountedModules[socketIndex]!;
        carriage.MountedModules[socketIndex] = null;
        SpareParts.Add(new SpareItem(mod));
        carriage.RebuildDerivedStats(resetVitals: true);
        RefreshFormation(resetVitals: false);
        message = $"已拆下 {mod.FullDisplayName} 至备件库";
        return true;
    }

    public bool TrySellSpareItem(int spareIndex, out int refund, out string soldName)
    {
        refund = 0;
        soldName = "";
        if (spareIndex < 0 || spareIndex >= SpareParts.Count)
        {
            return false;
        }

        SpareItem item = SpareParts[spareIndex];
        refund = item.SellPrice;
        soldName = $"{item.DisplayName} (T{item.Tier})";
        SpareParts.RemoveAt(spareIndex);
        Scrap += refund;
        return true;
    }

    public bool TrySellMountedModule(int unitIndex, int socketIndex, out int refund, out string soldName)
    {
        refund = 0;
        soldName = "";
        if (unitIndex <= 0 || unitIndex >= Units.Count)
        {
            return false;
        }

        ConvoyUnit carriage = Units[unitIndex];
        if (socketIndex < 0 || socketIndex >= carriage.MountedModules.Length || carriage.MountedModules[socketIndex] == null)
        {
            return false;
        }

        MountModuleInstance mod = carriage.MountedModules[socketIndex]!;
        refund = mod.SellPrice;
        soldName = $"{mod.FullDisplayName} (T{mod.Tier})";
        carriage.MountedModules[socketIndex] = null;
        Scrap += refund;
        carriage.RebuildDerivedStats(resetVitals: true);
        RefreshFormation(resetVitals: false);
        return true;
    }

    /// <summary>
    /// 拆解整节车厢：车厢上的模块优先退回备件库，超出容量部分自动折现为废铁。
    /// </summary>
    public bool TrySellCarriage(int unitIndex, out int refund, out string soldName, out int rescuedCount)
    {
        refund = 0;
        soldName = "";
        rescuedCount = 0;

        if (unitIndex <= 0 || unitIndex >= Units.Count)
        {
            return false;
        }

        ConvoyUnit target = Units[unitIndex];
        refund = target.Hull!.SellPrice;
        soldName = $"{target.Hull.FullDisplayName} (T{target.Hull.Tier})";

        for (int s = 0; s < target.MountedModules.Length; s++)
        {
            if (target.MountedModules[s] is not { } mod)
            {
                continue;
            }

            if (SpareParts.Count < GameConfig.MaxSpareItems)
            {
                SpareParts.Add(new SpareItem(mod));
                rescuedCount++;
            }
            else
            {
                refund += mod.SellPrice;
            }
            target.MountedModules[s] = null;
        }

        Units.RemoveAt(unitIndex);
        _prevWheels.Remove(target.Id);
        Scrap += refund;

        RefreshFormation(resetVitals: false);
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

        RefreshFormation(resetVitals: false);
        return true;
    }

    /// <summary>
    /// 一键随机组装：将当前主车炮台与车厢装载模块（含备件库）随机重新组合装配。
    /// </summary>
    public bool TryRandomAssemble(out string message)
    {
        message = "";
        if (MainTractor?.TractorTurret is not { } currentTurret)
        {
            return false;
        }

        bool changed = false;

        // 1. 随机重选主车顶置主炮
        var spareIndices = new List<int>(4);
        for (int i = 0; i < SpareParts.Count; i++)
        {
            if (SpareParts[i].Kind == SpareItemKind.TractorPart)
            {
                spareIndices.Add(i);
            }
        }

        if (spareIndices.Count > 0)
        {
            int pick = (int)(GD.Randi() % (uint)(spareIndices.Count + 1));
            if (pick < spareIndices.Count)
            {
                int idx = spareIndices[pick];
                TractorPartInstance picked = SpareParts[idx].TractorPart!;
                MainTractor.TractorTurret = picked;
                SpareParts[idx] = new SpareItem(currentTurret);
                changed = true;
            }
        }

        // 2. 收集全部车载模块（已装 + 备件）随机洗牌重装到车厢装载位
        var allModules = new List<MountModuleInstance>(16);
        for (int i = 1; i < Units.Count; i++)
        {
            for (int s = 0; s < Units[i].MountedModules.Length; s++)
            {
                if (Units[i].MountedModules[s] is { } mod)
                {
                    allModules.Add(mod);
                    Units[i].MountedModules[s] = null;
                }
            }
        }
        for (int i = SpareParts.Count - 1; i >= 0; i--)
        {
            if (SpareParts[i].Kind == SpareItemKind.MountModule)
            {
                allModules.Add(SpareParts[i].MountModule!);
                SpareParts.RemoveAt(i);
            }
        }

        if (allModules.Count > 0)
        {
            // Fisher-Yates 洗牌
            for (int i = allModules.Count - 1; i > 0; i--)
            {
                int j = (int)(GD.Randi() % (uint)(i + 1));
                (allModules[i], allModules[j]) = (allModules[j], allModules[i]);
            }

            var allSockets = new List<(int UnitIdx, int SocketIdx)>(16);
            for (int i = 1; i < Units.Count; i++)
            {
                for (int s = 0; s < Units[i].MountedModules.Length; s++)
                {
                    allSockets.Add((i, s));
                }
            }

            for (int i = allSockets.Count - 1; i > 0; i--)
            {
                int j = (int)(GD.Randi() % (uint)(i + 1));
                (allSockets[i], allSockets[j]) = (allSockets[j], allSockets[i]);
            }

            int modCursor = 0;
            for (int k = 0; k < allSockets.Count && modCursor < allModules.Count; k++)
            {
                (int u, int s) = allSockets[k];
                Units[u].MountedModules[s] = allModules[modCursor++];
            }
            while (modCursor < allModules.Count && SpareParts.Count < GameConfig.MaxSpareItems)
            {
                SpareParts.Add(new SpareItem(allModules[modCursor++]));
            }

            changed = true;
        }

        // 3. 若有多节车厢也顺便随机打乱编组次序
        if (Units.Count >= 3)
        {
            for (int i = Units.Count - 1; i > 1; i--)
            {
                int j = 1 + (int)(GD.Randi() % (uint)i);
                (Units[i], Units[j]) = (Units[j], Units[i]);
            }
            changed = true;
        }

        if (!changed)
        {
            message = "当前没有足够可重组的备件或模块，先去商店买些零件吧！";
            return false;
        }

        RefreshFormation(resetVitals: true);
        message = "随机拼装完成！全车队零件、车厢顺序与装载位已重新组合";
        return true;
    }

    // ==================== 二合一升阶系统 ====================

    /// <summary>
    /// 扫描全车队与备件库，返回全部可执行二合一升阶的候选项。
    /// </summary>
    public List<FusionCandidate> GetAvailableFusions()
    {
        var counts = new Dictionary<(FusionTargetKind Kind, string DefId, int Tier), (int Count, string Name)>();

        void Track(FusionTargetKind kind, string defId, string name, int tier)
        {
            if (tier >= 3) return;
            var key = (kind, defId, tier);
            counts[key] = counts.TryGetValue(key, out var cur) ? (cur.Count + 1, cur.Name) : (1, name);
        }

        if (MainTractor?.TractorTurret is { } turret)
        {
            Track(FusionTargetKind.TractorPart, turret.Def.Id, turret.Def.DisplayName, turret.Tier);
        }

        for (int i = 1; i < Units.Count; i++)
        {
            if (Units[i].Hull is { } hull)
            {
                Track(FusionTargetKind.CarriageHull, hull.Def.Id, hull.Def.DisplayName, hull.Tier);
            }

            for (int s = 0; s < Units[i].MountedModules.Length; s++)
            {
                if (Units[i].MountedModules[s] is { } mod)
                {
                    Track(FusionTargetKind.MountModule, mod.Def.Id, mod.Def.DisplayName, mod.Tier);
                }
            }
        }

        for (int i = 0; i < SpareParts.Count; i++)
        {
            SpareItem item = SpareParts[i];
            if (item.Kind == SpareItemKind.TractorPart)
            {
                Track(FusionTargetKind.TractorPart, item.TractorPart!.Def.Id, item.TractorPart.Def.DisplayName, item.Tier);
            }
            else
            {
                Track(FusionTargetKind.MountModule, item.MountModule!.Def.Id, item.MountModule.Def.DisplayName, item.Tier);
            }
        }

        var result = new List<FusionCandidate>(4);
        foreach (var kvp in counts)
        {
            if (kvp.Value.Count >= 2)
            {
                result.Add(new FusionCandidate(kvp.Key.Kind, kvp.Key.DefId, kvp.Value.Name, kvp.Key.Tier));
            }
        }
        return result;
    }

    public bool TryFuse(FusionTargetKind kind, string defId, int fromTier, out string upgradedName)
    {
        upgradedName = "";
        if (fromTier is < 1 or >= 3)
        {
            return false;
        }

        return kind switch
        {
            FusionTargetKind.TractorPart => TryFuseTractorPart(defId, fromTier, out upgradedName),
            FusionTargetKind.CarriageHull => TryFuseCarriageHull(defId, fromTier, out upgradedName),
            FusionTargetKind.MountModule => TryFuseMountModule(defId, fromTier, out upgradedName),
            _ => false
        };
    }

    private bool TryFuseTractorPart(string defId, int fromTier, out string upgradedName)
    {
        upgradedName = "";
        ConvoyUnit tractorUnit = Units[0];
        TractorPartInstance equipped = tractorUnit.TractorTurret!;

        TractorPartInstance? anchor = null;
        bool anchorIsEquipped = false;
        int anchorSpareIdx = -1;

        if (equipped.Def.Id == defId && equipped.Tier == fromTier)
        {
            anchor = equipped;
            anchorIsEquipped = true;
        }

        int consumedSpareIdx = -1;
        for (int i = 0; i < SpareParts.Count; i++)
        {
            if (SpareParts[i].Kind == SpareItemKind.TractorPart &&
                SpareParts[i].TractorPart!.Def.Id == defId &&
                SpareParts[i].TractorPart!.Tier == fromTier)
            {
                if (anchor == null)
                {
                    anchor = SpareParts[i].TractorPart!;
                    anchorSpareIdx = i;
                }
                else
                {
                    consumedSpareIdx = i;
                    break;
                }
            }
        }

        if (anchor == null || consumedSpareIdx < 0)
        {
            return false;
        }

        TractorPartInstance consumed = SpareParts[consumedSpareIdx].TractorPart!;
        anchor.Tier = fromTier + 1;
        anchor.Affix = PartScaling.PickBetterAffix(anchor.Affix, consumed.Affix);
        SpareParts.RemoveAt(consumedSpareIdx);

        if (anchorIsEquipped)
        {
            tractorUnit.RebuildDerivedStats(resetVitals: true);
            tractorUnit.TriggerUpgradeFeedback();
        }
        else if (anchorSpareIdx >= 0)
        {
            // 备件两合后直接停留在备件库等待换装
        }

        RefreshFormation(resetVitals: false);
        upgradedName = $"{anchor.FullDisplayName} (T{anchor.Tier})";
        return true;
    }

    private bool TryFuseCarriageHull(string defId, int fromTier, out string upgradedName)
    {
        upgradedName = "";
        int firstIdx = -1;
        int secondIdx = -1;

        for (int i = 1; i < Units.Count; i++)
        {
            if (Units[i].Hull is { } h && h.Def.Id == defId && h.Tier == fromTier)
            {
                if (firstIdx < 0) firstIdx = i;
                else { secondIdx = i; break; }
            }
        }

        if (firstIdx < 0 || secondIdx < 0)
        {
            return false;
        }

        ConvoyUnit anchorUnit = Units[firstIdx];
        ConvoyUnit consumedUnit = Units[secondIdx];

        // 抢救被合并车厢上的模块：优先放入保留车厢的空位，其余进备件库，满了折现
        for (int s = 0; s < consumedUnit.MountedModules.Length; s++)
        {
            if (consumedUnit.MountedModules[s] is not { } mod)
            {
                continue;
            }

            int freeSocket = anchorUnit.FindFirstEmptySocket();
            if (freeSocket >= 0)
            {
                anchorUnit.MountedModules[freeSocket] = mod;
            }
            else if (SpareParts.Count < GameConfig.MaxSpareItems)
            {
                SpareParts.Add(new SpareItem(mod));
            }
            else
            {
                Scrap += mod.SellPrice;
            }
            consumedUnit.MountedModules[s] = null;
        }

        anchorUnit.Hull!.Tier = fromTier + 1;
        anchorUnit.Hull.Affix = PartScaling.PickBetterAffix(anchorUnit.Hull.Affix, consumedUnit.Hull!.Affix);
        _prevWheels.Remove(consumedUnit.Id);
        Units.RemoveAt(secondIdx);

        anchorUnit.RebuildDerivedStats(resetVitals: true);
        anchorUnit.TriggerUpgradeFeedback();
        RefreshFormation(resetVitals: false);
        upgradedName = $"{anchorUnit.Hull.FullDisplayName} (T{anchorUnit.Hull.Tier})";
        return true;
    }

    private bool TryFuseMountModule(string defId, int fromTier, out string upgradedName)
    {
        upgradedName = "";

        MountModuleInstance? anchor = null;
        ConvoyUnit? anchorUnit = null;
        int anchorUnitIdx = -1;
        int anchorSocketIdx = -1;
        int anchorSpareIdx = -1;

        // 优先保留已装在车厢靠前位置的模块
        for (int i = 1; i < Units.Count; i++)
        {
            for (int s = 0; s < Units[i].MountedModules.Length; s++)
            {
                if (Units[i].MountedModules[s] is { } mod && mod.Def.Id == defId && mod.Tier == fromTier)
                {
                    if (anchor == null)
                    {
                        anchor = mod;
                        anchorUnit = Units[i];
                        anchorUnitIdx = i;
                        anchorSocketIdx = s;
                    }
                    else
                    {
                        // 两个均在车厢上：优先把后面这一个合掉，除非备件库里有可先消耗的
                        break;
                    }
                }
            }
        }

        // 先尝试从备件库里找消耗品（避免拆空已装配位）
        int consumedSpareIdx = -1;
        for (int i = 0; i < SpareParts.Count; i++)
        {
            if (SpareParts[i].Kind == SpareItemKind.MountModule &&
                SpareParts[i].MountModule!.Def.Id == defId &&
                SpareParts[i].MountModule!.Tier == fromTier)
            {
                if (anchor == null)
                {
                    anchor = SpareParts[i].MountModule!;
                    anchorSpareIdx = i;
                }
                else if (i != anchorSpareIdx)
                {
                    consumedSpareIdx = i;
                    break;
                }
            }
        }

        if (anchor != null && consumedSpareIdx >= 0)
        {
            MountModuleInstance consumed = SpareParts[consumedSpareIdx].MountModule!;
            anchor.Tier = fromTier + 1;
            anchor.Affix = PartScaling.PickBetterAffix(anchor.Affix, consumed.Affix);
            SpareParts.RemoveAt(consumedSpareIdx);
            anchorUnit?.RebuildDerivedStats(resetVitals: true);
            anchorUnit?.TriggerUpgradeFeedback();
            RefreshFormation(resetVitals: false);
            upgradedName = $"{anchor.FullDisplayName} (T{anchor.Tier})";
            return true;
        }

        // 否则在车厢上找第二个同款模块进行融合
        if (anchor != null && anchorUnitIdx >= 1)
        {
            for (int i = Units.Count - 1; i >= 1; i--)
            {
                for (int s = Units[i].MountedModules.Length - 1; s >= 0; s--)
                {
                    if (i == anchorUnitIdx && s == anchorSocketIdx) continue;
                    if (Units[i].MountedModules[s] is { } second && second.Def.Id == defId && second.Tier == fromTier)
                    {
                        anchor.Tier = fromTier + 1;
                        anchor.Affix = PartScaling.PickBetterAffix(anchor.Affix, second.Affix);
                        Units[i].MountedModules[s] = null;
                        Units[i].RebuildDerivedStats(resetVitals: true);
                        anchorUnit!.RebuildDerivedStats(resetVitals: true);
                        anchorUnit.TriggerUpgradeFeedback();
                        RefreshFormation(resetVitals: false);
                        upgradedName = $"{anchor.FullDisplayName} (T{anchor.Tier})";
                        return true;
                    }
                }
            }
        }

        return false;
    }

    // ==================== 电网、载重与支援光环结算 ====================

    public void RecalculatePowerAndSupportNetwork()
    {
        int powerOut = (Run.Has(RigId.Battery) ? 6 : 0) - (Run.Has(RigId.Blackout) ? 4 : 0);
        int powerDemand = 0;
        int totalWeight = Run.Has(RigId.Freight) ? 9 : 0;
        int intact = 0;

        for (int i = 0; i < Units.Count; i++)
        {
            ConvoyUnit unit = Units[i];
            totalWeight += unit.TotalWeight;
            if (!unit.IsAlive)
            {
                continue;
            }

            powerOut += unit.PowerOutput;
            powerDemand += unit.PowerDraw;
            if (!unit.IsMainTractor) intact++;
        }

        TotalPowerOutput = powerOut = Math.Max(0, powerOut);
        TotalPowerDemand = powerDemand;
        TotalConvoyWeight = totalWeight;

        // 1. 牵引载重对速度与转向的影响
        int cap = Mathf.Max(1, TowCapacity);
        if (totalWeight <= cap)
        {
            float lightRatio = 1f - (float)totalWeight / cap;
            WeightSpeedFactor = 1f + Mathf.Clamp(lightRatio * 0.08f, 0f, 0.08f);
        }
        else
        {
            int excess = totalWeight - cap;
            WeightSpeedFactor = Mathf.Max(
                GameConfig.OverweightMinSpeedFactor,
                1f - excess * GameConfig.OverweightSpeedPenaltyPerUnit);
        }

        // 2. 全车队供电系数与富余超频红利
        if (powerDemand <= 0 || powerOut >= powerDemand)
        {
            int surplus = Mathf.Max(0, powerOut - powerDemand);
            float surplusBonus = Mathf.Min(
                GameConfig.PowerSurplusMaxFireRateBonus,
                surplus * GameConfig.PowerSurplusFireRatePerUnit);
            GlobalPowerFireRateMul = Run.Has(RigId.Rectifier) ? 1f : 1f + surplusBonus;
            GlobalPowerNitroRegenBonus = surplus * GameConfig.PowerSurplusNitroRegenPerUnit;
        }
        else
        {
            float ratio = powerOut / (float)Mathf.Max(1, powerDemand);
            GlobalPowerFireRateMul = Mathf.Clamp(
                GameConfig.PowerDeficitMinEfficiency + (1f - GameConfig.PowerDeficitMinEfficiency) * ratio,
                GameConfig.PowerDeficitMinEfficiency,
                1f);
            GlobalPowerNitroRegenBonus = 0f;
        }

        // 3. 重置各车实时 Buff
        for (int i = 0; i < Units.Count; i++)
        {
            ConvoyUnit unit = Units[i];
            unit.BuffFireRateMul = GlobalPowerFireRateMul;
            unit.BuffHealPerSec = 0f;
            unit.BuffShieldRegenBonus = 0f;
            unit.BuffElementLevel = unit.LocalAuraElementLevel;
            unit.IsPowerLinked = false;
        }

        // 4. 发电机直连超频 + 支援光环（自身 + 前后相邻存活车厢）
        for (int i = 0; i < Units.Count; i++)
        {
            ConvoyUnit unit = Units[i];
            if (!unit.IsAlive)
            {
                continue;
            }

            if (unit.HasActiveGenerator && !IsPowerDeficit)
            {
                ApplyDirectPowerLink(unit);

                ConvoyUnit? prev = FindAdjacentAlive(Units, i, -1);
                ConvoyUnit? next = FindAdjacentAlive(Units, i, +1);
                ApplyDirectPowerLink(prev);
                ApplyDirectPowerLink(next);
            }

            if (unit.LocalAuraFireRateBonus > 0f || unit.LocalAuraHealPerSec > 0f || unit.LocalAuraShieldRegenBonus > 0f)
            {
                unit.BuffFireRateMul += unit.LocalAuraFireRateBonus * PartScaling.SelfAuraMul;
                unit.BuffHealPerSec += unit.LocalAuraHealPerSec * PartScaling.SelfAuraMul;
                unit.BuffShieldRegenBonus += unit.LocalAuraShieldRegenBonus * PartScaling.SelfAuraMul;

                ApplySupportAuraToNeighbor(unit, FindAdjacentAlive(Units, i, -1));
                ApplySupportAuraToNeighbor(unit, FindAdjacentAlive(Units, i, +1));
            }
        }
        ApplyRigs(intact);
    }

    private static void ApplyDirectPowerLink(ConvoyUnit? neighbor)
    {
        if (neighbor == null || neighbor.IsPowerLinked)
        {
            return;
        }

        neighbor.IsPowerLinked = true;
        neighbor.BuffFireRateMul += GameConfig.PowerDirectLinkBonus;
    }

    private static void ApplySupportAuraToNeighbor(ConvoyUnit source, ConvoyUnit? neighbor)
    {
        if (neighbor == null)
        {
            return;
        }

        neighbor.BuffFireRateMul += source.LocalAuraFireRateBonus;
        neighbor.BuffHealPerSec += source.LocalAuraHealPerSec;
        neighbor.BuffShieldRegenBonus += source.LocalAuraShieldRegenBonus;
        neighbor.BuffElementLevel = Mathf.Max(neighbor.BuffElementLevel, source.LocalAuraElementLevel);
    }

    private void RefreshFormation(bool resetVitals)
    {
        for (int i = 0; i < Units.Count; i++)
        {
            Units[i].RebuildDerivedStats(resetVitals);
        }
        RecalculateSpacingTargets(snapImmediately: true);
        RecalculatePowerAndSupportNetwork();
    }

    // ==================== 驾驶、循迹与被动更新 ====================

    private void UpdateNitroAndSteering(ConvoyUnit lead, Vector2 moveInput, float deltaTime)
    {
        float burnRate = GameConfig.NitroBurnPerSec * lead.NitroBurnMul + (Run.Has(RigId.Surge) ? 8f : 0f);
        float regenRate = GameConfig.NitroRegenPerSec + GlobalPowerNitroRegenBonus;
        float fuelRate = IsNitroActive ? -burnRate : regenRate;
        NitroFuel = Mathf.Clamp(NitroFuel + fuelRate * deltaTime, 0f, 100f);

        float baseTurn = lead.TurnRate * WeightSpeedFactor * (Run.Has(RigId.Flywheel) ? 1.2f : 1f);
        float turnRate = IsNitroActive ? baseTurn * 0.84f : baseTurn;
        _driftDelta = 0f;

        if (moveInput.LengthSquared() > 0.04f)
        {
            float angleDiff = Mathf.Wrap(moveInput.Angle() - lead.Angle, -Mathf.Pi, Mathf.Pi);
            float turnStep = Mathf.Clamp(angleDiff, -turnRate * deltaTime, turnRate * deltaTime);
            lead.Angle = Mathf.Wrap(lead.Angle + turnStep, -Mathf.Pi, Mathf.Pi);
            _driftDelta = angleDiff;
        }

        _drifting = Mathf.Abs(_driftDelta) > 0.56f;
        float turnAmount = Mathf.Clamp(_driftDelta / (Mathf.Pi * 0.5f), -1f, 1f);
        float slipDeg = IsNitroActive ? 6f : 4f;
        float targetSlip = turnAmount * Mathf.DegToRad(slipDeg);
        lead.VisualSlipAngle = Mathf.Lerp(lead.VisualSlipAngle, targetSlip, 1f - Mathf.Exp(-16f * deltaTime));
        if (_drifting)
        {
            float gain = GameConfig.DriftNitroGainPerSec * lead.DriftNitroMul * (Run.Has(RigId.Flywheel) ? 2f : 1f);
            AddNitro(gain * deltaTime);
        }

        float cruise = lead.CruiseSpeed * WeightSpeedFactor;
        _forwardSpeed = cruise * (IsNitroActive ? lead.NitroSpeedMul : 1f);
        LeadVelocity = Vector2.FromAngle(lead.Angle) * _forwardSpeed;
    }

    private void MoveAndSlideLeadUnit(ConvoyUnit lead, Vector2 moveInput, ArenaBounds arena, float deltaTime)
    {
        Vector2 nextPosition = lead.Position + LeadVelocity * deltaTime;
        float margin = lead.CollisionRadius + 4f;
        bool hitWall = arena.TryResolveWallHit(nextPosition, margin, out Vector2 clampedPos, out Vector2 inwardNormals);
        lead.Position = clampedPos;
        if (!hitWall)
        {
            return;
        }

        lead.VisualSlipAngle = 0f;
        if (inwardNormals.X != 0f && inwardNormals.Y != 0f)
        {
            if (-LeadVelocity.Dot(inwardNormals.Normalized()) > 0.01f)
            {
                ApplyWallHitDamage(lead);
            }

            LeadVelocity = new Vector2(
                inwardNormals.X * Mathf.Max(0f, LeadVelocity.X * inwardNormals.X),
                inwardNormals.Y * Mathf.Max(0f, LeadVelocity.Y * inwardNormals.Y));
            return;
        }

        float speedIntoWall = -LeadVelocity.Dot(inwardNormals);
        if (speedIntoWall <= 0.01f)
        {
            LeadVelocity += inwardNormals * Mathf.Max(0f, speedIntoWall);
            return;
        }

        ApplyWallHitDamage(lead);

        Vector2 tangentA = new(-inwardNormals.Y, inwardNormals.X);
        Vector2 referenceDir = moveInput.LengthSquared() > 0.04f
            ? moveInput.Normalized()
            : LeadVelocity.Normalized();

        Vector2 chosenTangent = referenceDir.Dot(tangentA) >= referenceDir.Dot(-tangentA)
            ? tangentA
            : -tangentA;

        lead.Angle = chosenTangent.Angle();
        LeadVelocity = chosenTangent * _forwardSpeed;
    }

    private void ApplyWallHitDamage(ConvoyUnit lead)
    {
        if (_wallHitCooldown > 0f)
        {
            return;
        }

        float damage = lead.MaxHp * GameConfig.WallHitDamageMaxHpRatio * lead.WallDamageMul;
        float actualDamage = lead.ApplyDamage(damage);
        if (actualDamage <= 0f)
        {
            return;
        }

        _wallHitCooldown = GameConfig.WallHitDamageCooldownSec;
        OnWallHit?.Invoke(lead.Position, actualDamage);
        if (!lead.IsAlive)
        {
            OnUnitDisabled?.Invoke(lead.Position, lead);
        }
    }

    private void RecordLeadTrailState(ConvoyUnit lead)
    {
        Trail.Record(lead.Position, lead.Angle);
        lead.CurrentTrailDist = 0f;
        lead.TargetTrailDist = 0f;
        lead.LateralWhipSpeed = 0f;
        lead.WhipOffset = 0f;
        lead.Velocity = LeadVelocity;
        lead.ActualSpeed = LeadVelocity.Length();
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
                cumulativeDistance += previousAlive.RearHitchOffset
                    + unit.FrontHitchOffset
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
        float whipAmp = Run.Has(RigId.Pendulum) ? 28f : 14f;
        float targetWhipMax = _drifting ? -Mathf.Sign(_driftDelta) * whipAmp : 0f;
        float maxFollowerSpeed = Mathf.Max(lead.CruiseSpeed * 2.8f, 460f);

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
        unit.Position = arena.ClampPoint(whippedPosition, unit.CollisionRadius + 2f);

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
        unit.RamRecoilHeat = Mathf.Max(0f, unit.RamRecoilHeat - GameConfig.RamRecoilDecayRate * deltaTime);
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
            float regenRate = unit.ShieldRegenPerSec + unit.BuffShieldRegenBonus;
            unit.Shield = Mathf.Min(unit.MaxShield, unit.Shield + regenRate * deltaTime);
        }

        // 主车反应堆车身定时产废铁
        if (unit.TractorScrapGenAmount > 0 && unit.TractorScrapGenInterval > 0f)
        {
            unit.ScrapGenTimer -= deltaTime;
            if (unit.ScrapGenTimer <= 0f)
            {
                unit.ScrapGenTimer = unit.TractorScrapGenInterval;
                GenerateScrap(unit.Position, unit.TractorScrapGenAmount);
            }
        }

        // 车厢每个装载模块独立冷却与产铁更新
        for (int s = 0; s < unit.MountedModules.Length; s++)
        {
            MountModuleInstance? mod = unit.MountedModules[s];
            if (mod == null)
            {
                continue;
            }

            mod.TurretRecoil = Mathf.Max(0f, mod.TurretRecoil - 16f * deltaTime);
            int scrapAmt = mod.EffectiveScrapGenAmount;
            if (scrapAmt > 0 && mod.Def.ScrapGenInterval > 0f)
            {
                mod.ScrapGenTimer -= deltaTime;
                if (mod.ScrapGenTimer <= 0f)
                {
                    mod.ScrapGenTimer = mod.Def.ScrapGenInterval;
                    GenerateScrap(unit.Position, scrapAmt);
                }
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

            float bodyAngle = unit.Angle + unit.VisualSlipAngle;
            Vector2 rightVector = Vector2.FromAngle(bodyAngle + Mathf.Pi * 0.5f);
            Vector2 rearCenter = unit.Position - Vector2.FromAngle(bodyAngle) * (5f * unit.VisualScale);
            Vector2 wheelHalfWidth = rightVector * (5.5f * unit.VisualScale);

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
