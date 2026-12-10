using Godot;

namespace ConvoyArena.Data;

/// <summary>
/// 商店货架商品分类。
/// </summary>
public enum ShopOfferKind
{
    TractorPart = 0,
    CarriageHull = 1,
    MountModule = 2
}

/// <summary>
/// 商店货架上的单个商品条目（主车零件 / 车厢平台 / 装载模块），支持词条、阶级与锁定。
/// </summary>
public sealed class ShopOffer
{
    public required ShopOfferKind Kind { get; init; }
    public TractorPartDef? TractorPart { get; init; }
    public CarriageHullDef? CarriageHull { get; init; }
    public MountModuleDef? MountModule { get; init; }

    public int Tier { get; init; } = 1;
    public PartAffix Affix { get; init; } = PartAffix.None;
    public int Price { get; init; }
    public bool Sold { get; set; }
    public bool Locked { get; set; }

    public string DefId => Kind switch
    {
        ShopOfferKind.TractorPart => TractorPart!.Id,
        ShopOfferKind.CarriageHull => CarriageHull!.Id,
        _ => MountModule!.Id
    };

    public FusionTargetKind FusionKind => Kind switch
    {
        ShopOfferKind.TractorPart => FusionTargetKind.TractorPart,
        ShopOfferKind.CarriageHull => FusionTargetKind.CarriageHull,
        _ => FusionTargetKind.MountModule
    };

    public string DisplayName => Kind switch
    {
        ShopOfferKind.TractorPart => TractorPart!.DisplayName,
        ShopOfferKind.CarriageHull => CarriageHull!.DisplayName,
        _ => MountModule!.DisplayName
    };

    public string FullDisplayName
    {
        get
        {
            string tag = PartScaling.GetAffixTag(Affix);
            return tag.Length > 0 ? $"{tag}·{DisplayName}" : DisplayName;
        }
    }

    public string RoleBadge => Kind switch
    {
        ShopOfferKind.TractorPart => "主车·主炮",
        ShopOfferKind.CarriageHull => $"车厢·{CarriageHull!.Sockets.Length}位",
        _ => PartScaling.GetModuleCategoryLabel(MountModule!.Category)
    };

    public string Summary => Kind switch
    {
        ShopOfferKind.TractorPart => TractorPart!.Summary,
        ShopOfferKind.CarriageHull => CarriageHull!.Summary,
        _ => MountModule!.Summary
    };

    public Color AccentColor => Kind switch
    {
        ShopOfferKind.TractorPart => TractorPart!.AccentColor,
        ShopOfferKind.CarriageHull => CarriageHull!.AccentColor,
        _ => MountModule!.AccentColor
    };

    public string VisualAssetKey => Kind switch
    {
        ShopOfferKind.TractorPart => TractorPart!.VisualAssetKey,
        ShopOfferKind.CarriageHull => CarriageHull!.VisualAssetKey,
        _ => MountModule!.VisualTurretAssetKey
    };

    public bool IsTurretPreview => Kind == ShopOfferKind.MountModule || Kind == ShopOfferKind.TractorPart;

    public string BuildQuickStatsLine()
    {
        float tierMul = PartScaling.GetTierStatMul(Tier);
        switch (Kind)
        {
            case ShopOfferKind.TractorPart:
            {
                TractorPartDef p = TractorPart!;
                int draw = p.PowerDraw + (Affix == PartAffix.Overclocked && p.PowerDraw > 0 ? 1 : 0) - (Affix == PartAffix.Efficient ? 1 : 0);
                draw = Mathf.Max(0, draw);
                return $"自动 {p.AutoBaseDamage * tierMul:0} · 手炮 {p.ManualDamage * tierMul:0} · 耗{draw}⚡";
            }

            case ShopOfferKind.CarriageHull:
            {
                CarriageHullDef h = CarriageHull!;
                int w = Mathf.Max(1, h.Weight - (Affix == PartAffix.Lightweight ? 1 : 0));
                return $"{h.Sockets.Length}装载位 · 血 {h.MaxHp * tierMul:0} · 盾 {h.MaxShield * tierMul:0} · 重{w}";
            }

            default:
            {
                MountModuleDef m = MountModule!;
                int w = Mathf.Max(0, m.Weight - (Affix == PartAffix.Lightweight ? 1 : 0));
                if (m.PowerDelta > 0)
                {
                    int pwr = Mathf.RoundToInt(m.PowerDelta * PartScaling.GetTierPowerMul(Tier)) + (Affix == PartAffix.Efficient ? 1 : 0);
                    return $"发电 +{pwr}⚡ · 重{w} · 产铁 +{Mathf.RoundToInt(m.ScrapGenAmount * tierMul)}";
                }
                int draw = Mathf.Max(0, -m.PowerDelta + (Affix == PartAffix.Overclocked ? 1 : 0) - (Affix == PartAffix.Efficient ? 1 : 0));
                return $"伤害 {m.BaseDamage * tierMul:0} · 耗电 -{draw}⚡ · 重{w}";
            }
        }
    }
}

/// <summary>
/// 波次间隙商店的数据模型：5 格分区保底货架（主车零件 / 车厢 / 武器模块 / 发电机与辅助 / 全池随机）+ 单格锁定 + 递增刷新费。
/// </summary>
public sealed class ShopModel
{
    public ShopOffer[] Offers { get; } = new ShopOffer[GameConfig.ShopSlotCount];
    public int RerollCountThisVisit { get; private set; }
    public int CurrentWaveNumber { get; private set; } = 1;

    public int CurrentRerollCost => GameConfig.BaseRerollCost + RerollCountThisVisit * GameConfig.RerollCostStep;

    /// <summary>
    /// 进入新商店阶段时重置刷新次数并按当前波次刷新未锁定货架。
    /// </summary>
    public void OpenForWave(int waveNumber)
    {
        CurrentWaveNumber = Mathf.Max(1, waveNumber);
        RerollCountThisVisit = 0;
        RollOffers(respectLocks: true);
    }

    /// <summary>
    /// 新开一局时清空所有旧锁定货架。
    /// </summary>
    public void ResetForNewRun()
    {
        CurrentWaveNumber = 1;
        RerollCountThisVisit = 0;
        for (int i = 0; i < Offers.Length; i++)
        {
            Offers[i] = null!;
        }
    }

    public bool ToggleLock(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= Offers.Length || Offers[slotIndex] == null || Offers[slotIndex].Sold)
        {
            return false;
        }

        Offers[slotIndex].Locked = !Offers[slotIndex].Locked;
        return true;
    }

    /// <summary>
    /// 按分区保底策略抽取 5 个货架商品：
    /// 槽位 0：主车顶置主炮；
    /// 槽位 1：车厢平台；
    /// 槽位 2：武器模块（机枪/机炮/霰弹/迫击炮/激光）；
    /// 槽位 3：能源/辅助模块（优先发电机/反应堆）；
    /// 槽位 4：全池废土随机惊喜位。
    /// </summary>
    public void RollOffers(bool respectLocks = false)
    {
        for (int i = 0; i < Offers.Length; i++)
        {
            if (respectLocks && Offers[i] != null && Offers[i].Locked && !Offers[i].Sold)
            {
                continue;
            }

            Offers[i] = CreateOfferForSlot(i, CurrentWaveNumber);
        }
    }

    public bool TryReroll(ref int scrap)
    {
        int cost = CurrentRerollCost;
        if (scrap < cost)
        {
            return false;
        }

        scrap -= cost;
        RerollCountThisVisit++;
        RollOffers(respectLocks: true);
        return true;
    }

    private static ShopOffer CreateOfferForSlot(int slotIndex, int waveNumber)
    {
        int tier = PartCatalog.RollOfferTier(waveNumber);
        PartAffix affix = PartCatalog.RollRandomAffix(waveNumber);

        switch (slotIndex)
        {
            case 0:
                return BuildTractorPartOffer(PartCatalog.PickRandomTractorPart(), tier, affix);

            case 1:
                return BuildCarriageHullOffer(PartCatalog.PickRandomCarriageHull(), tier, affix);

            case 2:
                return BuildMountModuleOffer(PartCatalog.PickRandomMountModule(ModuleCategory.Weapon), tier, affix);

            case 3:
            {
                ModuleCategory cat = GD.Randf() < 0.68f ? ModuleCategory.Generator : ModuleCategory.Support;
                return BuildMountModuleOffer(PartCatalog.PickRandomMountModule(cat), tier, affix);
            }

            default:
            {
                // 第 5 格全池随机位：词条概率更高，惊喜感拉满
                if (affix == PartAffix.None && GD.Randf() < 0.45f)
                {
                    affix = PartCatalog.RollRandomAffix(waveNumber + 3);
                }

                float roll = GD.Randf();
                if (roll < 0.20f)
                {
                    return BuildTractorPartOffer(PartCatalog.PickRandomTractorPart(), tier, affix);
                }
                if (roll < 0.48f)
                {
                    return BuildCarriageHullOffer(PartCatalog.PickRandomCarriageHull(), tier, affix);
                }
                return BuildMountModuleOffer(PartCatalog.PickRandomMountModule(), tier, affix);
            }
        }
    }

    private static ShopOffer BuildTractorPartOffer(TractorPartDef def, int tier, PartAffix affix) => new()
    {
        Kind = ShopOfferKind.TractorPart,
        TractorPart = def,
        Tier = tier,
        Affix = affix,
        Price = PartScaling.GetTierBuyCost(def.BaseBuyCost, tier, affix)
    };

    private static ShopOffer BuildCarriageHullOffer(CarriageHullDef def, int tier, PartAffix affix) => new()
    {
        Kind = ShopOfferKind.CarriageHull,
        CarriageHull = def,
        Tier = tier,
        Affix = affix,
        Price = PartScaling.GetTierBuyCost(def.BaseBuyCost, tier, affix)
    };

    private static ShopOffer BuildMountModuleOffer(MountModuleDef def, int tier, PartAffix affix) => new()
    {
        Kind = ShopOfferKind.MountModule,
        MountModule = def,
        Tier = tier,
        Affix = affix,
        Price = PartScaling.GetTierBuyCost(def.BaseBuyCost, tier, affix)
    };
}
