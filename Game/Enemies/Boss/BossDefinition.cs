using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Enemies.Boss;

public enum SiegeSkill { SweepBarrage, BulletWall, PredictiveBombardment, TailHunter, DelayedMinefield }
public enum SiegeState { Idle, Telegraph, Attack, Recovery, Dead }

public static class BossDefinition
{
    public const string AssetKey = "corrupted_siege_beast";
    public const string DisplayName = "腐化重炮兽";
    public const string EnglishName = "CORRUPTED SIEGE BEAST";
    public const float BodyScale = 3f;
    public const float BaseCollisionRadius = 23f;
    public const float CollisionRadius = BaseCollisionRadius * BodyScale;
    public const float PhaseTwoHp = 0.70f;
    public const float PhaseThreeHp = 0.35f;
    public const float SpawnClearance = 190f;
    public const float EngagementRange = 455f;
    public const float ApproachDistance = 155f + (CollisionRadius - BaseCollisionRadius);
    public const float BaseMuzzleDistance = 25f;
    public const float MuzzleDistance = BaseMuzzleDistance * BodyScale;
    public const float VisualMuzzleDistance = 18f * BodyScale;
    public const float MuzzleHeight = 12f * BodyScale;
    public const float ArenaMargin = MuzzleDistance + Tail.Radius;
    public const float DeathDuration = Death.TotalDuration;
    public static readonly Color WarningColor = new("#da8b5b");
    public static readonly Color BioColor = new("#aeb471");
    public static readonly Color HeavyColor = new("#c3805a");

    /// <summary>
    /// 第 3 关首领 4 秒分段死亡演出时间轴与节拍配置（基于真实时间，不受慢动作缩放影响）。
    /// </summary>
    public static class Death
    {
        public const float HitstopEnd = 0.15f;        // 0.00 ~ 0.15s: 短暂顿帧、Boss 全身闪白
        public const float FocusEnd = 0.80f;          // 0.15 ~ 0.80s: 时间减速、镜头聚焦 Boss
        public const float ChainEnd = 2.20f;          // 0.80 ~ 2.20s: 身体连续爆炸、冒烟、喷射火花
        public const float GiantBlastEnd = 2.50f;     // 2.20 ~ 2.50s: 巨型爆炸、冲击波、强烈震屏
        public const float DebrisEnd = 3.00f;         // 2.50 ~ 3.00s: 大量碎片飞散、地面留下焦痕
        public const float TotalDuration = 4.00f;     // 3.00 ~ 4.00s: 击杀横幅、镜头归位

        public const float BodyVanishStart = 2.22f;
        public const float BodyVanishEnd = 2.36f;
        public const float BannerStart = 3.00f;
        public const float AftershockAt = 2.34f;
        public const float VentIntervalSec = 0.055f;
        public const float EmberIntervalSec = 0.11f;

        // 0.80 ~ 2.20s 期间逐渐加速的机体连续爆破节拍
        public static readonly float[] ChainBeats =
        {
            0.80f, 1.04f, 1.26f, 1.45f, 1.62f, 1.77f, 1.90f, 2.01f, 2.11f
        };

        // 2.50 ~ 3.00s 期间重型残骸砸落地面留下外围焦痕的节拍
        public static readonly float[] DebrisImpactBeats =
        {
            2.52f, 2.62f, 2.72f, 2.82f, 2.92f
        };
    }

    // 基础主车双发 40/0.68 ≈ 59 DPS，初始双联机枪 26/0.28 ≈ 93 DPS。
    // 走位、射程和尸潮分流令命中时间按约 42%～63% 估算，即有效 64～96 DPS。
    public static readonly EnemySpec Enemy = new()
    {
        Kind = EnemyKind.SiegeBeast, AssetKey = AssetKey, DisplayName = DisplayName,
        MaxHp = 1920f, Radius = CollisionRadius, MoveSpeed = 43f, SpeedJitter = 0f, Mass = 14f,
        ContactDamage = 16f, ScrapDrop = 36, ScrapDropChance = 1f, NitroOnKill = 0f
    };

    public static float Recovery(int phase) => phase switch { 1 => 3f, 2 => 2f, _ => 1.5f };

    public static class Sweep
    {
        public const float Windup = 1f, HalfAngle = Mathf.Pi / 3f, Duration = 1.24f;
        public const float Speed = 260f, Life = 2.55f, Damage = 8f, Radius = 4f;
        public const float SecondRoundSpread = 0.095f, SecondRoundSpeedScale = 0.81f;
        public const int Salvos = 14;
    }

    public static class Wall
    {
        public const float Windup = 1.15f, Speed = 115f, Life = 4.6f;
        public const float Step = 25f, GapOffset = 50f, GapHalfWidth = 55f, Damage = 12f, Radius = 7f;
        public const float ForwardOffset = 44f;
        public const int HalfSlots = 10;
    }

    public static class Bomb
    {
        public const float Windup = 0.62f, Flight = 0.85f, Lead = 1.35f;
        public const float Radius = 48f, Damage = 28f;
    }

    public static class Tail
    {
        public const float Windup = 1f, Speed = 174f, Life = 3.25f, Damage = 11f, Radius = 6f;
        public const float Spread = 0.12f, Interval = 0.15f, TargetRadius = 20f;
        public const int Shots = 3;
    }

    public static class Mine
    {
        public const float RecordTime = 1.05f, Spacing = 65f, Flight = 0.64f, Stagger = 0.14f;
        public const float Fuse = 1.6f, MinFuse = 1.05f, TailTimeScale = 0.75f;
        public const float Radius = 35f, Damage = 20f;
        public const int Limit = 3;
    }
}
