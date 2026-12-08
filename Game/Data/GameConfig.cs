namespace ConvoyArena.Data;

/// <summary>
/// Central tuning constants for the square arena, convoy driving, and wave shop.
/// Kept compact and flat for v1 iteration.
/// </summary>
public static class GameConfig
{
    // Square Arena (centered at origin: [-ArenaHalfSize, +ArenaHalfSize] on X and Y)
    public const float ArenaHalfSize = 680f;
    public const float ArenaSize = ArenaHalfSize * 2f;

    // Convoy Capacity & Kinematics
    public const int MaxCarriages = 6; // 1 Main Tractor + up to 6 Trailer Carriages
    public const float BaseCruiseSpeed = 148f;
    public const float NitroSpeedMul = 1.50f;
    public const float BaseTurnRate = 4.8f;
    public const float NitroTurnRate = 4.0f;
    public const float HitchCouplerLength = 7.0f;
    public const float WhipCrushMinSpeed = 112f;

    // Nitro & Survival
    public const float NitroBurnPerSec = 32f;
    public const float NitroRegenPerSec = 16f;
    public const float DriftNitroGainPerSec = 11f;
    public const float ShieldRegenDelaySec = 3.2f;
    public const float BaseMagnetRadius = 74f;

    // Wave Shop Economy
    public const int StartingScrap = 0;
    public const int ShopSlotCount = 4;
    public const int BaseRerollCost = 5;
    public const int RerollCostStep = 2;
    public const float SellRefundRatio = 0.60f;
    public const int WaveClearBonusBase = 12;
    public const int WaveClearBonusPerWave = 4;
}
