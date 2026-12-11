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
    public Vector2 WallCenter { get; private set; }
    public bool DeathFinished => State == SiegeState.Dead && Remaining <= 0f;
    public bool IsDeathActive => State == SiegeState.Dead && Remaining > 0f;
    public float DeathElapsed => State == SiegeState.Dead ? Mathf.Clamp(DeathDuration - Remaining, 0f, DeathDuration) : 0f;
    public float DeathProgress => State == SiegeState.Dead ? Mathf.Clamp(DeathElapsed / DeathDuration, 0f, 1f) : 0f;
    public float DeathFlashPulse { get; private set; }
    public bool IsBodyVisible => State != SiegeState.Dead || DeathElapsed < Death.BodyVanishEnd;
    public float DeathBodyAlpha => State != SiegeState.Dead
        ? 1f
        : 1f - Mathf.SmoothStep(Death.BodyVanishStart, Death.BodyVanishEnd, DeathElapsed);
    public Vector2 Muzzle => Entity.Position + Vector2.FromAngle(Aim) * MuzzleDistance;
    public Vector2 VisualMuzzle
    {
        get
        {
            if (_sprite is not { HasTurret: true } sprite)
                return Entity.Position + Vector2.FromAngle(Aim) * VisualMuzzleDistance - Vector2.Down * MuzzleHeight;

            float bodyAngle = sprite.DirIndexToAngle(sprite.AngleToDirIndex(Entity.Angle));
            float turretAngle = sprite.DirIndexToAngle(sprite.AngleToDirIndex(Aim));
            // 炮管口位于独立图集的局部 X = 2.83（见 bake_siege_beast.py）。
            return Entity.Position + sprite.ComputeTurretOffset(bodyAngle, turretAngle, 0f, BodyScale)
                + sprite.ComputeSocketOffset(2.83f, 0f, 0f, turretAngle, turretAngle, 0f, BodyScale);
        }
    }

    private readonly PrerenderSpriteAsset? _sprite;
    private readonly List<Vector2> _minePoints = new(Mine.Limit);
    private SiegeSkill? _lastSkill;
    private int _usedSkills;
    private int _emitted;
    private int _deathBeat;
    private int _debrisImpactIndex;
    private int _sweepSign = 1;
    private float _elapsed;
    private float _lockedAngle;
    private float _deathVentTimer;
    private float _craterEmberTimer;
    private bool _giantBlastTriggered;
    private bool _aftershockTriggered;
    private bool _debrisBurstTriggered;

    public BossController(EnemyEntity entity, PrerenderSpriteAsset? sprite)
    {
        Entity = entity;
        _sprite = sprite;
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
        float edge = Mathf.Max(0f, arena.HalfSize - Mathf.Max(110f, ArenaMargin));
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
            Vector2 forward = Vector2.FromAngle(Aim);
            Vector2 across = forward.Orthogonal();
            // 保留炮口到弹幕墙的间距，靠墙时缩短弹幕墙的前移距离。
            float wallDistance = MuzzleDistance + (Wall.ForwardOffset - BaseMuzzleDistance);
            WallCenter = arena.RaycastSegmentToBounds(Entity.Position, forward, wallDistance, Wall.Radius);
            Vector2 gapCenter = WallCenter + forward * 150f;
            WallGap = arena.IsOutside(gapCenter + across * Wall.GapOffset, Wall.GapHalfWidth)
                ? -Wall.GapOffset : Wall.GapOffset;
        }

        State = SiegeState.Telegraph;
        Remaining = Windup(skill);
        Entity.Velocity = Vector2.Zero;
        Entity.IsWalking = false;
    }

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
        if (State == SiegeState.Dead)
        {
            return;
        }
        Remaining = Mathf.Max(0f, Remaining - dt);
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
        Vector2 next = arena.ClampPoint(Entity.Position + Entity.Velocity * dt, Mathf.Max(Entity.Radius, ArenaMargin));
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
                combat.PlayBossCannon(Muzzle, VisualMuzzle, direction);
                break;
            case SiegeSkill.PredictiveBombardment:
                combat.FireBossLob(Muzzle, VisualMuzzle, LockedPoint, Bomb.Flight, Bomb.Radius, Bomb.Damage);
                combat.PlayBossCannon(Muzzle, VisualMuzzle, Vector2.FromAngle(Aim));
                break;
            case SiegeSkill.TailHunter:
                while (_emitted < Tail.Shots && _elapsed >= _emitted * Tail.Interval)
                {
                    float spread = _emitted == 0 ? 0f : _emitted == 1 ? -Tail.Spread : Tail.Spread;
                    Vector2 forward = Vector2.FromAngle(_lockedAngle + spread);
                    combat.FireBossRound(ProjectileKind.SiegeHeavy, Muzzle, forward * Tail.Speed,
                        Tail.Damage, Tail.Radius, Tail.Life, HeavyColor, VisualMuzzle - Muzzle);
                    combat.PlayBossCannon(Muzzle, VisualMuzzle, forward);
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
                    combat.FireBossLob(Muzzle, VisualMuzzle, point, Mine.Flight, Mine.Radius, Mine.Damage, fuse);
                    if (_emitted == 0) combat.PlayBossCannon(Muzzle, VisualMuzzle, Vector2.FromAngle(Aim));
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
        Vector2 muzzle = Muzzle;
        Vector2 visualMuzzle = VisualMuzzle;
        Vector2 visualOffset = visualMuzzle - muzzle;
        combat.FireBossRound(ProjectileKind.SiegeBio, muzzle, forward * Sweep.Speed,
            Sweep.Damage, Sweep.Radius, Sweep.Life, BioColor, visualOffset);
        combat.FireBossRound(ProjectileKind.SiegeBio, muzzle, forward.Rotated(Sweep.SecondRoundSpread) * (Sweep.Speed * Sweep.SecondRoundSpeedScale),
            Sweep.Damage, Sweep.Radius, Sweep.Life, BioColor, visualOffset);
        if (_emitted % 4 == 0) combat.PlayBossCannon(muzzle, visualMuzzle, forward);
    }

    /// <summary>
    /// 按真实未缩放时间推进第 3 关首领 4 秒分段死亡演出。
    /// </summary>
    public void TickDeath(CombatSystem combat, EnemySystem enemies, GroundDecalLayer decals, float realDt)
    {
        if (State != SiegeState.Dead || Remaining <= 0f) return;

        Remaining = Mathf.Max(0f, Remaining - realDt);
        float t = DeathElapsed;
        DeathFlashPulse = Mathf.Max(0f, DeathFlashPulse - realDt * 4.5f);

        // 0.45 ~ 0.80s：慢动作聚焦尾声，机体开始出现早期漏气冒烟与零星电火花
        if (t >= 0.45f && t < Death.FocusEnd)
        {
            _deathVentTimer -= realDt;
            if (_deathVentTimer <= 0f)
            {
                _deathVentTimer = 0.13f;
                combat.EmitBossDeathMalfunctionVent(Entity, heat: 0.18f);
            }
        }

        // 0.80 ~ 2.20s：机体连续爆炸、浓烟滚滚、失控喷射火花
        if (t >= Death.FocusEnd && t < Death.ChainEnd)
        {
            float heat = Mathf.Clamp((t - Death.FocusEnd) / (Death.ChainEnd - Death.FocusEnd), 0f, 1f);
            _deathVentTimer -= realDt;
            if (_deathVentTimer <= 0f)
            {
                _deathVentTimer = Mathf.Lerp(0.072f, 0.036f, heat);
                combat.EmitBossDeathMalfunctionVent(Entity, heat);
            }

            while (_deathBeat < Death.ChainBeats.Length && t >= Death.ChainBeats[_deathBeat])
            {
                int beat = _deathBeat++;
                float intensity = (float)beat / Mathf.Max(1, Death.ChainBeats.Length - 1);
                DeathFlashPulse = Mathf.Lerp(0.55f, 0.88f, intensity);
                Aim += (beat % 2 == 0 ? 1f : -1f) * (0.22f + intensity * 0.28f);
                combat.PlayBossDeathChainBeat(Entity, beat, Death.ChainBeats.Length, decals);
            }
        }

        // 2.20s：巨型爆炸、冲击波、强烈震屏
        if (!_giantBlastTriggered && t >= Death.ChainEnd)
        {
            _giantBlastTriggered = true;
            DeathFlashPulse = 1f;
            combat.PlayBossDeathGiantExplosion(Entity, enemies, decals);
        }

        // 2.34s：二次余波冲击环与余震，撑满 2.20 ~ 2.50s 释放感
        if (!_aftershockTriggered && t >= Death.AftershockAt)
        {
            _aftershockTriggered = true;
            combat.PlayBossDeathAftershock(Entity);
        }

        // 2.50s：大量碎片二次喷散、废铁迸射
        if (!_debrisBurstTriggered && t >= Death.GiantBlastEnd)
        {
            _debrisBurstTriggered = true;
            combat.PlayBossDeathDebrisScatter(Entity, decals);
        }

        // 2.52 ~ 2.92s：重型残骸陆续砸落地面，留下外围焦痕与烟尘
        while (_debrisImpactIndex < Death.DebrisImpactBeats.Length && t >= Death.DebrisImpactBeats[_debrisImpactIndex])
        {
            combat.PlayBossDeathDebrisGroundImpact(Entity, _debrisImpactIndex++, decals);
        }

        // 2.50 ~ 3.85s：巨型焦坑持续升腾余烟与漂浮火星
        if (t >= Death.GiantBlastEnd && t < 3.85f)
        {
            _craterEmberTimer -= realDt;
            if (_craterEmberTimer <= 0f)
            {
                _craterEmberTimer = Death.EmberIntervalSec;
                combat.EmitBossCraterAftermath(Entity.Position);
            }
        }
    }

    /// <summary>
    /// 计算首领死亡各阶段的全身闪白遮罩强度与色调。
    /// </summary>
    public float ComputeDeathFlashOverlay(out Color flashColor)
    {
        if (State != SiegeState.Dead)
        {
            flashColor = Colors.White;
            return 0f;
        }

        float t = DeathElapsed;
        if (t < Death.HitstopEnd)
        {
            flashColor = Colors.White;
            return 1f;
        }

        if (t < 0.36f)
        {
            flashColor = Colors.White;
            return 1f - Mathf.SmoothStep(Death.HitstopEnd, 0.36f, t);
        }

        if (t >= Death.ChainEnd)
        {
            flashColor = Colors.White;
            return DeathBodyAlpha;
        }

        float meltdownHeat = Mathf.SmoothStep(1.62f, Death.ChainEnd, t);
        float pulse = DeathFlashPulse;
        float alpha = Mathf.Clamp(Mathf.Max(pulse * 0.78f, meltdownHeat * 0.94f), 0f, 1f);
        flashColor = new Color(1f, 0.84f, 0.56f).Lerp(Colors.White, Mathf.Max(meltdownHeat, pulse * 0.65f));
        return alpha;
    }

    /// <summary>
    /// 计算首领临爆失控期间逐渐加剧的机体高频颤抖偏移。
    /// </summary>
    public Vector2 ComputeDeathTremorOffset()
    {
        if (State != SiegeState.Dead || !IsBodyVisible) return Vector2.Zero;

        float t = DeathElapsed;
        if (t < Death.HitstopEnd)
        {
            // 顿帧瞬间轻微受击震颤
            return new Vector2(Mathf.Sin(t * 210f) * 1.6f, Mathf.Cos(t * 175f) * 1.1f);
        }

        float amp;
        float freq;
        if (t < Death.FocusEnd)
        {
            float u = (t - Death.HitstopEnd) / (Death.FocusEnd - Death.HitstopEnd);
            amp = Mathf.Lerp(0.7f, 2.2f, u);
            freq = 44f;
        }
        else if (t < Death.ChainEnd)
        {
            float u = (t - Death.FocusEnd) / (Death.ChainEnd - Death.FocusEnd);
            amp = Mathf.Lerp(2.2f, 8.2f, u * u) + DeathFlashPulse * 3.0f;
            freq = Mathf.Lerp(56f, 118f, u);
        }
        else
        {
            amp = 10f;
            freq = 128f;
        }

        return new Vector2(
            Mathf.Sin(t * freq) * amp,
            Mathf.Cos(t * freq * 0.83f + 1.1f) * amp * 0.72f);
    }

    /// <summary>
    /// 计算首领死亡演出中的机体瞬时缩放系数（致命一击微弹 -> 临界膨胀 -> 爆裂崩解）。
    /// </summary>
    public float ComputeDeathScaleMultiplier()
    {
        if (State != SiegeState.Dead) return 1f;

        float t = DeathElapsed;
        if (t < Death.HitstopEnd)
            return 1.045f;
        if (t < 0.35f)
            return Mathf.Lerp(1.045f, 1.0f, Mathf.SmoothStep(Death.HitstopEnd, 0.35f, t));
        if (t < Death.ChainEnd)
        {
            float heat = Mathf.Clamp((t - Death.FocusEnd) / (Death.ChainEnd - Death.FocusEnd), 0f, 1f);
            return 1f + heat * heat * 0.11f + DeathFlashPulse * 0.035f;
        }

        float burst = Mathf.SmoothStep(Death.ChainEnd, Death.BodyVanishEnd, t);
        return Mathf.Lerp(1.12f, 1.32f, burst);
    }

    public void Die(CombatSystem combat)
    {
        Skill = null;
        State = SiegeState.Dead;
        Remaining = DeathDuration;
        DeathFlashPulse = 1f;
        _deathBeat = 0;
        _debrisImpactIndex = 0;
        _deathVentTimer = 0f;
        _craterEmberTimer = 0f;
        _giantBlastTriggered = false;
        _aftershockTriggered = false;
        _debrisBurstTriggered = false;
        Entity.Hp = 0f;
        Entity.Velocity = Vector2.Zero;
        Entity.IsWalking = false;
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
