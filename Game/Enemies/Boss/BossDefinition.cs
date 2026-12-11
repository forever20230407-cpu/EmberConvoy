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
    public const float PhaseTwoHp = 0.70f;
    public const float PhaseThreeHp = 0.35f;
    public const float SpawnClearance = 190f;
    public const float EngagementRange = 455f;
    public const float ApproachDistance = 155f;
    public const float MuzzleDistance = 25f;
    public const float VisualMuzzleDistance = 18f;
    public const float MuzzleHeight = 12f;
    public const float DeathDuration = 1.2f;
    public static readonly float[] DeathBeats = { 0.02f, 0.27f, 0.54f, 0.86f };
    public static readonly Color WarningColor = new("#da8b5b");
    public static readonly Color BioColor = new("#aeb471");
    public static readonly Color HeavyColor = new("#c3805a");

    // 基础主车双发 40/0.68 ≈ 59 DPS，初始双联机枪 26/0.28 ≈ 93 DPS。
    // 走位、射程和尸潮分流令命中时间按约 42%～63% 估算，即有效 64～96 DPS。
    public static readonly EnemySpec Enemy = new()
    {
        Kind = EnemyKind.SiegeBeast, AssetKey = AssetKey, DisplayName = DisplayName,
        MaxHp = 1920f, Radius = 23f, MoveSpeed = 43f, SpeedJitter = 0f, Mass = 14f,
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
