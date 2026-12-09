namespace ConvoyArena.Data;

public static class GameConfig
{
    public const float ArenaHalfSize = 680f;
    public const int MaxCarriages = 6, StartingScrap = 0, ShopSlotCount = 4, BaseRerollCost = 5, RerollCostStep = 2, WaveClearBonusBase = 12, WaveClearBonusPerWave = 4;
    public const float BaseCruiseSpeed = 148f, NitroSpeedMul = 1.50f, BaseTurnRate = 4.8f, NitroTurnRate = 4.0f, HitchCouplerLength = 7.0f, WhipCrushMinSpeed = 112f;
    public const float NitroBurnPerSec = 32f, NitroRegenPerSec = 16f, DriftNitroGainPerSec = 11f, ShieldRegenDelaySec = 3.2f, BaseMagnetRadius = 74f, SellRefundRatio = 0.60f;
}
