namespace ConvoyArena.Data;

/// <summary>
/// 全局游戏平衡与基础常量配置。
/// </summary>
public static class GameConfig
{
    public const float ArenaHalfSize = 680f;

    public const int MaxCarriages = 6;
    public const int StartingScrap = 0;
    public const int ShopSlotCount = 4;
    public const int BaseRerollCost = 5;
    public const int RerollCostStep = 2;
    public const int WaveClearBonusBase = 12;
    public const int WaveClearBonusPerWave = 4;

    public const float BaseCruiseSpeed = 148f;
    public const float NitroSpeedMul = 1.50f;
    public const float BaseTurnRate = 4.8f;
    public const float NitroTurnRate = 4.0f;
    public const float HitchCouplerLength = 7.0f;
    public const float WhipCrushMinSpeed = 112f;

    public const float NitroBurnPerSec = 32f;
    public const float NitroRegenPerSec = 16f;
    public const float DriftNitroGainPerSec = 11f;
    public const float ShieldRegenDelaySec = 3.2f;
    public const float BaseMagnetRadius = 74f;
    public const float SellRefundRatio = 0.60f;
}
