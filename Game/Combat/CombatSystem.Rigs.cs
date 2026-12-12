using System;
using System.Collections.Generic;
using ConvoyArena.Convoy;
using ConvoyArena.Data;
using ConvoyArena.Enemies;
using Godot;

namespace ConvoyArena.Combat;

public sealed partial class CombatSystem
{
    // 6 个装载位以最短间隔 0.06 秒持续铺设，再预留冲刺与漂移的熔渣。
    private readonly Cinder[] _cinders = new Cinder[GameConfig.MaxCarriages * 50 + 24];
    private int _cinderCount;
    internal ReadOnlySpan<Cinder> Cinders => _cinders.AsSpan(0, _cinderCount);
    private readonly Dictionary<int, int> _coldShotCounts = new(8);
    private float _boostDrop, _driftDrop;
    private float _rewardTextDelay, _pendingNitro;
    private int _pendingBounty;

    private void ClearRigEffects()
    {
        _coldShotCounts.Clear();
        _cinderCount = _pendingBounty = 0;
        _boostDrop = _driftDrop = _rewardTextDelay = _pendingNitro = 0;
    }

    private bool HasRoomForSalvo(ManualAttackSpec spec)
    {
        int count = (spec.Volley == null ? 0 : Mathf.Max(1, spec.Volley.Count)) + (spec.Mortar == null ? 0 : 1);
        if (count == 0) return true;
        foreach (var projectile in Projectiles)
            if (!projectile.Active && --count == 0) return true;
        return false;
    }

    private float ChargeManualAttack(ConvoyController convoy, ConvoyUnit tractor, Vector2 muzzle)
    {
        float damage = tractor.TractorManualDamage;
        if (convoy.Run.Charged && convoy.Run.Has(RigId.Piston))
        {
            convoy.Run.Charged = false;
            damage *= 2.2f;
            _vfx.SpawnRing(muzzle, 7f, 42f, new Color("ffbc68"), 2.8f, .18f);
            _vfx.SpawnFloatingText(muzzle + Vector2.Up * 14, "增压 ×2.2", new Color("ffcf7a"));
        }
        if (convoy.Run.Has(RigId.BloodCell) && tractor.Shield >= 12f)
        {
            tractor.Shield -= 12f;
            damage *= 1.85f;
            _vfx.SpawnRing(tractor.Position, 23f, 3f, new Color("78dce7"), 1.8f, .14f);
            _vfx.SpawnBeam(tractor.Position, muzzle, new Color("83efff"), 1.8f, .14f);
        }
        return damage;
    }

    // 敌人被击飞时，击杀事件可能迟到数十帧。这里只结算首次致死打击，
    // 保持落地、掉落与自爆怪的原流程；引燃引信本身不算击杀。
    private static bool DealDirectDamage(EnemySystem enemies, int index, float damage, bool ignite, bool slow, Vector2 hitDir)
    {
        EnemyEntity enemy = enemies.Enemies[index];
        bool alive = enemy.Hp > 0f;
        bool killed = enemies.ApplyDamage(index, damage, ignite, slow, hitDir);
        return alive && (killed || (enemy.IsLaunched && enemy.Hp <= 0f && enemy.Kind != EnemyKind.Boomer));
    }

    private void CreditManualKills(ManualSalvo? salvo, int kills)
    {
        if (salvo == null || salvo.Remaining <= 0f || kills <= 0) return;
        float refund = Mathf.Min(kills * 4f, salvo.Remaining);
        salvo.Remaining -= refund;
        float before = salvo.Convoy.NitroFuel;
        salvo.Convoy.AddNitro(refund);
        _pendingNitro += salvo.Convoy.NitroFuel - before;
    }

    // 收益实时到账，只合并高速连发和同时撞杀产生的飘字。
    private void ShowRigRewards(ConvoyController convoy, float dt)
    {
        _rewardTextDelay -= dt;
        if (_rewardTextDelay > 0 || (_pendingBounty == 0 && _pendingNitro < .05f)) return;
        Vector2 pos = convoy.LeadPosition + Vector2.Up * 25;
        if (_pendingBounty > 0)
            _vfx.SpawnFloatingText(pos + Vector2.Left * 22, $"撞收 +{_pendingBounty}", new Color("ffc67e"));
        if (_pendingNitro >= .05f)
            _vfx.SpawnFloatingText(pos + Vector2.Right * 22, $"氮 +{_pendingNitro:0.#}", new Color("83e6da"));
        _rewardTextDelay = .45f;
        _pendingBounty = 0;
        _pendingNitro = 0;
    }

    private void FireEcho(ConvoyUnit tail, Vector2 targetPos, float damage, float radius, EnemySystem enemies)
    {
        Color ember = new("ffd98d");
        Vector2 origin = tail.GetRearHitchWorldPos();
        radius = Mathf.Max(48f, radius);
        _vfx.SpawnMuzzleFlash(origin, origin, 8f, .12f, ember);
        _vfx.SpawnBeam(origin, targetPos, ember, 1.8f, .14f, arc: false);
        _vfx.SpawnRing(targetPos, 5f, radius, ember, 2f, .22f);
        DamageEnemiesInRadius(targetPos, radius, damage * .7f, false, false, 0f, enemies);
    }

    private void CountAutoShot(ConvoyController convoy, ConvoyUnit unit, int instanceId, EnemySystem enemies)
    {
        if (!convoy.Run.Has(RigId.ColdShot)) return;
        _coldShotCounts.TryGetValue(instanceId, out int count);
        _coldShotCounts[instanceId] = (count + 1) % 4;
        if (count != 3) return;
        _vfx.SpawnRing(unit.Position, 10f, 80f, new Color("8abfeda8"), 1.6f, .20f);
        DamageEnemiesInRadius(unit.Position, 80f, 18f, false, true, 0f, enemies);
    }

    private void FireInductionCoil(ConvoyController convoy, int index, int socket, float range, float damage, EnemySystem enemies)
    {
        ConvoyUnit unit = convoy.Units[index];
        Vector2 emitter = VisualOutlet?.Invoke(unit, socket) ?? unit.Position;
        Color arc = new("82f5e2");
        _vfx.SpawnMuzzleFlash(emitter, emitter, 6f, .13f, arc);
        OnAutoWeaponFired?.Invoke(emitter, WeaponPattern.InductionCoil);

        // 接力经过的每一节独立放电。拐弯、绕圈时的交叠区可以重复命中。
        for (int step = -1; step <= 1; step++)
        {
            var receiver = step == 0 ? unit : ConvoyController.FindAdjacentAlive(convoy.Units, index, step);
            if (receiver == null) continue;
            if (receiver != unit) _vfx.SpawnBeam(emitter, receiver.Position, arc, 2.4f, .18f);
            _vfx.SpawnRing(receiver.Position, 11f, range, new Color(arc, .7f), 2f, .27f);
            DamageEnemiesInRadius(receiver.Position, range, damage, unit.BuffElementLevel >= 1,
                slow: true, knockback: 0f, enemies, triggerChain: unit.BuffElementLevel >= 2);
        }
    }

    private void LayCinder(ConvoyController convoy, ConvoyUnit unit, float radius, float damage)
    {
        if (_cinderCount >= _cinders.Length) return;
        bool slow = convoy.Run.Has(RigId.Flashover);
        _cinders[_cinderCount++] = new Cinder
        {
            Position = unit.GetRearHitchWorldPos(),
            Angle = unit.Angle + unit.VisualSlipAngle,
            Remaining = Cinder.Lifetime,
            Radius = radius * (slow ? 1.4f : 1f),
            Damage = damage,
            Slow = slow,
            Ignite = unit.BuffElementLevel >= 1,
            Chain = unit.BuffElementLevel >= 2
        };
    }

    private void UpdateCinders(ConvoyController convoy, EnemySystem enemies, float dt)
    {
        _boostDrop -= dt;
        _driftDrop -= dt;
        if (convoy.Tail is { IsAlive: true } tail)
        {
            if (_boostDrop <= 0 && convoy.IsNitroActive && convoy.Run.Has(RigId.Afterburn))
            {
                LayCinder(convoy, tail, 48f, 42f);
                _boostDrop = .25f;
            }
            if (_driftDrop <= 0 && convoy.IsDrifting && convoy.Run.Has(RigId.Flashover))
            {
                LayCinder(convoy, tail, 48f, 42f);
                _driftDrop = .45f;
            }
        }

        for (int i = _cinderCount - 1; i >= 0; i--)
        {
            ref Cinder c = ref _cinders[i];
            c.Remaining -= dt;
            if (c.Remaining > 0)
            {
                if (!InTriggerRange(c, enemies)) continue;
                DamageEnemiesInRadius(c.Position, c.Radius, c.Damage, c.Ignite, c.Slow, 0f, enemies, triggerChain: c.Chain);
                _vfx.SpawnExplosionFlash(c.Position, 4f, 18f, new Color("ff883f"), .19f);
                _vfx.SpawnRing(c.Position, 7f, c.Radius, new Color(c.Slow ? "83dbd4" : "ffac64"), 1.8f, .20f);
            }
            c = _cinders[--_cinderCount];
        }
    }

    private bool InTriggerRange(in Cinder c, EnemySystem enemies)
    {
        enemies.QueryGrid(c.Position, c.TriggerRadius + CombatConfig.Explosion.QueryPadding, _queryBuffer);
        foreach (int index in _queryBuffer)
        {
            EnemyEntity enemy = enemies.Enemies[index];
            if (!enemy.CanBeHit || enemy.Hp <= 0f) continue;
            float reach = c.TriggerRadius + enemy.Radius;
            if (enemy.Position.DistanceSquaredTo(c.Position) <= reach * reach) return true;
        }
        return false;
    }
}
