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

public sealed class ShopModel
{
    public ShopOffer[] Offers { get; } = new ShopOffer[GameConfig.ShopSlotCount];
    public int RerollCountThisVisit { get; private set; }
    public int CurrentRerollCost => GameConfig.BaseRerollCost + RerollCountThisVisit * GameConfig.RerollCostStep;

    public void OpenForWave() { RerollCountThisVisit = 0; RollOffers(); }

    public void RollOffers()
    {
        var all = CarriageCatalog.AllCarriageTypes;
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
            else chosen = all[(int)(GD.Randi() % (uint)all.Length)];
            Offers[i] = new() { Type = chosen, Tier = 1, Price = CarriageCatalog.GetCarriage(chosen, 1).BuyCost };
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
