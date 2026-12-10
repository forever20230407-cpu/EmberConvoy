namespace ConvoyArena.Data;

/// <summary>
/// 全局游戏平衡与基础常量配置。
/// 武器弹道/弹速/散射规格见 <see cref="WeaponConfig"/>，战斗结算参数（追踪、冲撞、酸液、链闪、废铁磁吸等）见 <see cref="CombatConfig"/>。
/// </summary>
public static class GameConfig
{
    public const float ArenaHalfSize = 680f;

    public const int MaxCarriages = 6;
    public const int MaxSpareItems = 8;
    public const int StartingScrap = 12;
    public const int ShopSlotCount = 5;
    public const int BaseRerollCost = 5;
    public const int RerollCostStep = 2;
    public const int WaveClearBonusBase = 16;
    public const int WaveClearBonusPerWave = 5;

    // 电力与牵引载重平衡常数
    public const float PowerSurplusFireRatePerUnit = 0.035f;
    public const float PowerSurplusMaxFireRateBonus = 0.60f;
    public const float PowerSurplusNitroRegenPerUnit = 0.35f;
    public const float PowerDirectLinkBonus = 0.15f;
    public const float PowerDeficitMinEfficiency = 0.55f;
    public const float OverweightSpeedPenaltyPerUnit = 0.04f;
    public const float OverweightMinSpeedFactor = 0.62f;

    public const float BaseCruiseSpeed = 152f;
    public const float NitroSpeedMul = 1.52f;
    public const float BaseTurnRate = 4.9f;
    public const float NitroTurnRate = 4.0f;
    public const float HitchCouplerLength = 7.0f;
    public const float WhipCrushMinSpeed = 112f;

    public const float NitroBurnPerSec = 32f;
    public const float NitroRegenPerSec = 2.4f;
    public const float DriftNitroGainPerSec = 11f;
    public const float ShieldRegenDelaySec = 3.2f;
    public const float BaseMagnetRadius = 78f;
    public const float SellRefundRatio = 0.60f;

    public const float RamSelfDamageRatioArmored = 0.50f;
    public const float RamSelfDamageRatioNormal = 0.80f;
    public const float RamSelfDamageBruteMul = 1.40f;
    public const float RamSelfDamageMaxRatio = 1.00f;
    public const float RamEnemyDamageCooldownSec = 0.55f;
    public const float RamRecoilDecayRate = 5.0f;
    public const float RamRecoilDecayPerHit = 0.70f;
    public const float RamRecoilMinMultiplier = 0.30f;
    public const float RamRecoilBruteMinMultiplier = 0.55f;
    public const float RamRecoilMaxHeat = 5.0f;

    public const float WallHitDamageMaxHpRatio = 0.18f;
    public const float WallHitDamageCooldownSec = 0.60f;

    public const float ManualAttackCooldownSec = 0.42f;
    public const float ManualAttackEnergyCost = 10f;
    public const float ManualAttackDamage = 78f;
    public const float ManualAttackSplashRadius = 74f;
    public const float ManualAttackShellSpeed = 360f;
    public const float ManualAttackMinFlightSec = 0.22f;
    public const float ManualAttackMaxFlightSec = 0.70f;
    public const float ManualAttackMaxRange = 420f;
    public const float ManualAttackKnockback = 275f;
    public const float ManualAttackLaunchVelZ = 0f;
    public const float ManualAimHoldSec = 0.45f;

    public const float ChargerTriggerRange = 230f;
    public const float ChargerWindupSec = 0.85f;
    public const float ChargerTrackLockRatio = 0.35f;
    public const float ChargerDashSpeed = 420f;
    public const float ChargerDashDistance = 300f;
    public const float ChargerRecoverySec = 0.85f;
    public const float ChargerImpactRecoverySec = 1.05f;
    public const float ChargerWallStunSec = 1.30f;
    public const float ChargerArmoredDamageRatio = 0.80f;
    public const int ChargerMaxSimultaneousActive = 2;
}
