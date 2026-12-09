using System.Collections.Generic;
using Godot;

namespace ConvoyArena.Data;

/// <summary>
/// 商店货架上的单个车厢商品条目。
/// </summary>
public sealed class ShopOffer
{
    public CarriageType Type { get; init; }
    public int Tier { get; init; } = 1;
    public int Price { get; init; }
    public bool Sold { get; set; }

    public UnitSpec Spec => CarriageCatalog.GetCarriage(Type, Tier);
}

/// <summary>
/// 可执行三合一聚变升级的候选车厢分组。
/// </summary>
public readonly record struct MergeCandidate(CarriageType Type, int FromTier)
{
    public int ToTier => FromTier + 1;
}

/// <summary>
/// 波次间隙商店的数据模型，管理商品抽取与刷新费用。
/// </summary>
public sealed class ShopModel
{
    public ShopOffer[] Offers { get; } = new ShopOffer[GameConfig.ShopSlotCount];

    public int RerollCountThisVisit { get; private set; }

    public int CurrentRerollCost => GameConfig.BaseRerollCost + RerollCountThisVisit * GameConfig.RerollCostStep;

    /// <summary>
    /// 进入新商店阶段时重置刷新次数并生成货架商品。
    /// </summary>
    public void OpenForWave()
    {
        RerollCountThisVisit = 0;
        RollOffers();
    }

    /// <summary>
    /// 随机抽取 4 个商品，前 3 格优先从不重复的车厢类型池中抽取以保证种类多样性。
    /// </summary>
    public void RollOffers()
    {
        CarriageType[] allTypes = CarriageCatalog.AllCarriageTypes;
        var uniquePool = new List<CarriageType>(allTypes);

        for (int i = 0; i < Offers.Length; i++)
        {
            CarriageType chosenType;
            if (i < 3 && uniquePool.Count > 0)
            {
                int pickedIndex = (int)(GD.Randi() % (uint)uniquePool.Count);
                chosenType = uniquePool[pickedIndex];
                uniquePool.RemoveAt(pickedIndex);
            }
            else
            {
                int randomIndex = (int)(GD.Randi() % (uint)allTypes.Length);
                chosenType = allTypes[randomIndex];
            }

            UnitSpec tierOneSpec = CarriageCatalog.GetCarriage(chosenType, 1);
            Offers[i] = new ShopOffer
            {
                Type = chosenType,
                Tier = 1,
                Price = tierOneSpec.BuyCost
            };
        }
    }

    /// <summary>
    /// 尝试花费废铁刷新商店货架。
    /// </summary>
    public bool TryReroll(ref int scrap)
    {
        int cost = CurrentRerollCost;
        if (scrap < cost)
        {
            return false;
        }

        scrap -= cost;
        RerollCountThisVisit++;
        RollOffers();
        return true;
    }
}
