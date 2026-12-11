using System;
using System.Collections.Generic;
using Godot;
using ConvoyArena.Arena;
using ConvoyArena.Combat;
using ConvoyArena.Convoy;
using ConvoyArena.Rendering;
using static ConvoyArena.Enemies.Boss.BossDefinition;

namespace ConvoyArena.Enemies.Boss;

/// <summary>驱动唯一的第 3 波首领。战斗实体仍由敌人池和投射物池拥有。</summary>
public sealed class BossController
{
    public EnemyEntity Entity { get; }
    public SiegeState State { get; private set; }
    public SiegeSkill? Skill { get; private set; }
    public float HpRatio => Mathf.Clamp(Entity.Hp / Entity.MaxHp, 0f, 1f);
    public int Phase => HpRatio > PhaseTwoHp ? 1 : HpRatio > PhaseThreeHp ? 2 : 3;
    public float Remaining { get; private set; } = 0.55f;
    public float Charge => State == SiegeState.Telegraph ? 1f - Remaining / Windup(Skill!.Value) : 0f;
    public float Aim { get; private set; }
    public Vector2 LockedPoint { get; private set; }
    public IReadOnlyList<Vector2> MinePoints => _minePoints;
    public float WallGap { get; private set; }
    public bool DeathFinished => State == SiegeState.Dead && Remaining <= 0f;
    public float DeathProgress => State == SiegeState.Dead ? 1f - Remaining / DeathDuration : 0f;
    public Vector2 Muzzle => Entity.Position + Vector2.FromAngle(Aim) * MuzzleDistance;

    private readonly List<Vector2> _minePoints = new(Mine.Limit);
    private SiegeSkill? _lastSkill;
    private int _usedSkills;
    private int _emitted;
    private int _deathBeat;
    private int _sweepSign = 1;
    private float _elapsed;
    private float _lockedAngle;

    public BossController(EnemyEntity entity)
    {
        Entity = entity;
        Aim = entity.Angle;
    }

    private static float Windup(SiegeSkill skill) => skill switch
    {
        SiegeSkill.SweepBarrage => Sweep.Windup,
        SiegeSkill.BulletWall => Wall.Windup,
        SiegeSkill.PredictiveBombardment => Bomb.Windup,
        SiegeSkill.TailHunter => Tail.Windup,
        _ => Mine.RecordTime
    };

    public static Vector2 FindSpawn(ConvoyController convoy, ArenaBounds arena)
    {
        float edge = arena.HalfSize - 110f;
        Vector2 best = Vector2.Zero;
        float bestScore = float.NegativeInfinity;
        for (int i = 0; i < 13; i++)
        {
            float along = Mathf.Lerp(-edge, edge, i / 12f);
            for (int side = 0; side < 4; side++)
            {
                Vector2 point = side switch
                {
                    0 => new(along, -edge), 1 => new(edge, along),
                    2 => new(along, edge), _ => new(-edge, along)
                };
                float nearest = float.PositiveInfinity;
                foreach (ConvoyUnit unit in convoy.Units)
                {
                    if (unit.IsAlive)
                        nearest = Mathf.Min(nearest, point.DistanceTo(unit.Position) - unit.CollisionRadius - Enemy.Radius);
                }

                // 优先满足全车队安全距离，再选离车头较近的一侧。
                float score = (nearest >= SpawnClearance ? 2000f : nearest) - point.DistanceTo(convoy.LeadPosition) * 0.25f;
                if (score <= bestScore) continue;
                best = point;
                bestScore = score;
            }
        }
        return best;
    }

    private static ConvoyUnit? FindTail(ConvoyController convoy)
    {
        for (int i = convoy.Units.Count - 1; i >= 0; i--)
            if (convoy.Units[i].IsAlive) return convoy.Units[i];
        return null;
    }

    private void BeginSkill(SiegeSkill skill, ConvoyController convoy, ArenaBounds arena)
    {
        Skill = skill;
        _lastSkill = skill;
        _usedSkills |= 1 << (int)skill;
        _emitted = 0;
        _elapsed = 0f;
        _minePoints.Clear();
        LockedPoint = convoy.LeadPosition;
        if (skill == SiegeSkill.TailHunter && FindTail(convoy) is { } tail)
            LockedPoint = tail.Position;
        if (skill == SiegeSkill.PredictiveBombardment)
            LockedPoint = arena.ClampPoint(convoy.LeadPosition + convoy.LeadVelocity * Bomb.Lead, Bomb.Radius);
        if (skill == SiegeSkill.DelayedMinefield)
            RecordMinePoint(arena.ClampPoint(convoy.LeadPosition, Mine.Radius));

        _lockedAngle = (LockedPoint - Entity.Position).Angle();
        Aim = _lockedAngle;
        if (skill == SiegeSkill.SweepBarrage)
        {
            _sweepSign = -_sweepSign;
            Aim -= _sweepSign * Sweep.HalfAngle;
        }
        if (skill == SiegeSkill.BulletWall)
        {
            Vector2 across = Vector2.FromAngle(Aim).Orthogonal();
            Vector2 gapCenter = WallCenter + Vector2.FromAngle(Aim) * 150f;
            WallGap = arena.IsOutside(gapCenter + across * Wall.GapOffset, Wall.GapHalfWidth)
                ? -Wall.GapOffset : Wall.GapOffset;
        }

        State = SiegeState.Telegraph;
        Remaining = Windup(skill);
        Entity.Velocity = Vector2.Zero;
    }

    public Vector2 WallCenter => Entity.Position + Vector2.FromAngle(Aim) * Wall.ForwardOffset;
    public static float WallOffset(int slot) => slot * Wall.Step;
    public bool WallHasProjectile(int slot) => Mathf.Abs(WallOffset(slot) - WallGap) >= Wall.GapHalfWidth;

    private void RecordMinePoint(Vector2 point)
    {
        if (_minePoints.Count >= Mine.Limit) return;
        foreach (Vector2 existing in _minePoints)
            if (existing.DistanceSquaredTo(point) < Mine.Spacing * Mine.Spacing) return;
        _minePoints.Add(point);
    }

    public void Tick(ConvoyController convoy, ArenaBounds arena, CombatSystem combat, GroundDecalLayer decals, float dt)
    {
        Remaining = Mathf.Max(0f, Remaining - dt);
        if (State == SiegeState.Dead)
        {
            while (_deathBeat < DeathBeats.Length && DeathDuration - Remaining >= DeathBeats[_deathBeat])
            {
                combat.PlayBossDeathBeat(Entity, _deathBeat++, decals);
            }
            return;
        }
        if (!convoy.IsMainTractorAlive) return;

        switch (State)
        {
            case SiegeState.Idle:
                Approach(convoy, arena, dt);
                if (Remaining <= 0f && Entity.Position.DistanceSquaredTo(convoy.LeadPosition) <= EngagementRange * EngagementRange)
                {
                    SelectSkill(convoy, arena);
                }
                break;
            case SiegeState.Telegraph:
                if (Skill == SiegeSkill.DelayedMinefield)
                {
                    RecordMinePoint(arena.ClampPoint(convoy.LeadPosition, Mine.Radius));
                    Aim = (_minePoints[^1] - Entity.Position).Angle();
                }
                if (Remaining <= 0f)
                {
                    State = SiegeState.Attack;
                    Execute(convoy, combat, 0f);
                }
                break;
            case SiegeState.Attack:
                Execute(convoy, combat, dt);
                break;
            case SiegeState.Recovery:
                Approach(convoy, arena, dt);
                if (Remaining <= 0f && !combat.HasBossAreaHazards)
                {
                    State = SiegeState.Idle;
                    Skill = null;
                }
                break;
        }
    }

    private void SelectSkill(ConvoyController convoy, ArenaBounds arena)
    {
        int available = Phase switch { 1 => 2, 2 => 4, _ => 5 };
        Span<SiegeSkill> candidates = stackalloc SiegeSkill[5];
        int count = 0;
        int first = Phase switch { 1 => 0, 2 => (int)SiegeSkill.PredictiveBombardment, _ => (int)SiegeSkill.DelayedMinefield };

        // 优先展示当前阶段新开放且尚未释放过的技能。
        for (int i = first; i < available; i++)
            if ((_usedSkills & (1 << i)) == 0) candidates[count++] = (SiegeSkill)i;
        if (count == 0)
        {
            for (int i = 0; i < available; i++)
                if (_lastSkill != (SiegeSkill)i) candidates[count++] = (SiegeSkill)i;
        }
        BeginSkill(candidates[(int)(GD.Randi() % (uint)count)], convoy, arena);
    }

    private void Approach(ConvoyController convoy, ArenaBounds arena, float dt)
    {
        Vector2 toLead = convoy.LeadPosition - Entity.Position;
        Entity.Angle = Mathf.LerpAngle(Entity.Angle, toLead.Angle(), 2.5f * dt);
        Aim = Mathf.LerpAngle(Aim, toLead.Angle(), 4f * dt);
        Entity.Velocity = toLead.LengthSquared() > ApproachDistance * ApproachDistance
            ? toLead.Normalized() * Entity.MoveSpeed * (Entity.SlowTimer > 0f ? 0.72f : 1f)
            : Vector2.Zero;
        Vector2 next = arena.ClampPoint(Entity.Position + Entity.Velocity * dt, Entity.Radius);
        float distance = next.DistanceTo(Entity.Position);
        Entity.IsWalking = distance > 0.01f;
        Entity.WalkDistance += distance;
        Entity.Position = next;
    }

    private void Execute(ConvoyController convoy, CombatSystem combat, float dt)
    {
        _elapsed += dt;
        int shotsRemaining = 0;
        switch (Skill)
        {
            case SiegeSkill.SweepBarrage:
                while (_emitted < Sweep.Salvos && _elapsed >= _emitted * Sweep.Duration / (Sweep.Salvos - 1))
                {
                    Aim = _lockedAngle + _sweepSign * Sweep.HalfAngle * (2f * _emitted / (Sweep.Salvos - 1) - 1f);
                    FireSweep(combat);
                    _emitted++;
                }
                Aim = _lockedAngle + _sweepSign * Sweep.HalfAngle * (2f * Mathf.Min(1f, _elapsed / Sweep.Duration) - 1f);
                shotsRemaining = Sweep.Salvos - _emitted;
                break;
            case SiegeSkill.BulletWall:
                Vector2 direction = Vector2.FromAngle(Aim);
                for (int slot = -Wall.HalfSlots; slot <= Wall.HalfSlots; slot++)
                {
                    if (!WallHasProjectile(slot)) continue;
                    Vector2 origin = WallCenter + direction.Orthogonal() * WallOffset(slot);
                    combat.FireBossRound(ProjectileKind.SiegeBio, origin, direction * Wall.Speed,
                        Wall.Damage, Wall.Radius, Wall.Life, BioColor);
                }
                combat.PlayBossCannon(Muzzle, direction);
                break;
            case SiegeSkill.PredictiveBombardment:
                combat.FireBossLob(Muzzle, LockedPoint, Bomb.Flight, Bomb.Radius, Bomb.Damage);
                combat.PlayBossCannon(Muzzle, Vector2.FromAngle(Aim));
                break;
            case SiegeSkill.TailHunter:
                while (_emitted < Tail.Shots && _elapsed >= _emitted * Tail.Interval)
                {
                    float spread = _emitted == 0 ? 0f : _emitted == 1 ? -Tail.Spread : Tail.Spread;
                    Vector2 forward = Vector2.FromAngle(_lockedAngle + spread);
                    combat.FireBossRound(ProjectileKind.SiegeHeavy, Muzzle, forward * Tail.Speed,
                        Tail.Damage, Tail.Radius, Tail.Life, HeavyColor);
                    combat.PlayBossCannon(Muzzle, forward);
                    _emitted++;
                }
                shotsRemaining = Tail.Shots - _emitted;
                break;
            case SiegeSkill.DelayedMinefield:
                while (_emitted < _minePoints.Count && _elapsed >= _emitted * Mine.Stagger)
                {
                    Vector2 point = _minePoints[_emitted];
                    Aim = (point - Entity.Position).Angle();
                    float tailLag = convoy.LeadPosition.DistanceTo(FindTail(convoy)?.Position ?? convoy.LeadPosition) /
                        Mathf.Max(75f, convoy.LeadActualSpeed);
                    float fuse = Mathf.Clamp(tailLag * Mine.TailTimeScale, Mine.MinFuse, Mine.Fuse);
                    combat.FireBossLob(Muzzle, point, Mine.Flight, Mine.Radius, Mine.Damage, fuse);
                    if (_emitted == 0) combat.PlayBossCannon(Muzzle, Vector2.FromAngle(Aim));
                    _emitted++;
                }
                shotsRemaining = _minePoints.Count - _emitted;
                break;
        }
        if (shotsRemaining > 0) return;
        State = SiegeState.Recovery;
        Remaining = Recovery(Phase);
    }

    private void FireSweep(CombatSystem combat)
    {
        Vector2 forward = Vector2.FromAngle(Aim);
        combat.FireBossRound(ProjectileKind.SiegeBio, Muzzle, forward * Sweep.Speed,
            Sweep.Damage, Sweep.Radius, Sweep.Life, BioColor);
        combat.FireBossRound(ProjectileKind.SiegeBio, Muzzle, forward.Rotated(Sweep.SecondRoundSpread) * (Sweep.Speed * Sweep.SecondRoundSpeedScale),
            Sweep.Damage, Sweep.Radius, Sweep.Life, BioColor);
        if (_emitted % 4 == 0) combat.PlayBossCannon(Muzzle, forward);
    }

    public void Die(CombatSystem combat)
    {
        Skill = null;
        State = SiegeState.Dead;
        Remaining = DeathDuration;
        Entity.Hp = 0f;
        Entity.Velocity = Vector2.Zero;
        combat.ClearBossHazards();
    }

#if DEBUG
    public void ForceSkill(SiegeSkill skill, ConvoyController convoy, ArenaBounds arena, CombatSystem combat)
    {
        if (State == SiegeState.Dead) return;
        combat.ClearBossHazards();
        BeginSkill(skill, convoy, arena);
    }
#endif
}
