using System;
using System.Collections.Generic;
using Godot;

namespace ConvoyArena.Data;

public sealed class ShopOffer
{
    public CarriageType Type { get; init; }
    public int Tier { get; init; } = 1;
    public int Price { get; init; }
    public bool Sold { get; set; }

    public UnitSpec Spec => CarriageCatalog.GetCarriage(Type, Tier);
}

public readonly record struct MergeCandidate(CarriageType Type, int FromTier)
{
    public int ToTier => FromTier + 1;
}

/// <summary>
/// Pure wave-shop state and rules.
/// V1 strictly supports ONLY carriages and ONLY 5 actions:
/// 1) Buy, 2) Sell, 3) Reroll, 4) Reorder carriages, 5) 3-in-1 Merge upgrade.
/// </summary>
public sealed class ShopModel
{
    public ShopOffer[] Offers { get; } = new ShopOffer[GameConfig.ShopSlotCount];
    public int RerollCountThisVisit { get; private set; }
    public int CurrentRerollCost => GameConfig.BaseRerollCost + RerollCountThisVisit * GameConfig.RerollCostStep;

    public void OpenForWave()
    {
        RerollCountThisVisit = 0;
        RollOffers();
    }

    public void RollOffers()
    {
        var all = CarriageCatalog.AllCarriageTypes;

        // Guarantee at least 3 distinct types across the 4 slots so the shop feels rich and readable
        var pool = new List<CarriageType>(all);
        for (int i = 0; i < Offers.Length; i++)
        {
            CarriageType chosen;
            if (i < 3 && pool.Count > 0)
            {
                int pick = (int)(GD.Randi() % (uint)pool.Count);
                chosen = pool[pick];
                pool.RemoveAt(pick);
            }
            else
            {
                chosen = all[(int)(GD.Randi() % (uint)all.Length)];
            }

            var spec = CarriageCatalog.GetCarriage(chosen, 1);
            Offers[i] = new ShopOffer
            {
                Type = chosen,
                Tier = 1,
                Price = spec.BuyCost,
                Sold = false
            };
        }
    }

    public bool TryReroll(ref int scrap)
    {
        int cost = CurrentRerollCost;
        if (scrap < cost) return false;
        scrap -= cost;
        RerollCountThisVisit++;
        RollOffers();
        return true;
    }
}
