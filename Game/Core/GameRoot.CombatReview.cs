#if DEBUG
using ConvoyArena.Combat;
using ConvoyArena.Data;
using ConvoyArena.Enemies;
using Godot;

namespace ConvoyArena.Core;

public partial class GameRoot
{
    // --rig-test。用真实购买、开波、空间网格与投射物池，仅固定驾驶和靶位。
    private void ReviewRigCombat()
    {
        var run = _convoy.Run;
        var units = _convoy.Units;
        var aim = Vector2.Up * 124;
        void Equip(params RigId[] ids)
        {
            StartNewRun();
            _convoy.SettleRunGoods();
            _convoy.Scrap = 500;
            ReviewAssert(_convoy.TrySellMountedModule(1, 0, out _, out _), "unmount starter gun");
            foreach (var id in ids)
                ReviewAssert(_convoy.TryBuyOffer(ShopOffer.ForRig(RigCatalog.Get(id)), -1, out _, out _), $"buy {id}");
        }
        void Depart()
        {
            BeginWave(2);
            units[0].FireCooldown = 100; // 隔离主车自动近防
        }
        EnemyEntity Target(int i, Vector2 position, float hp = 5f, EnemyKind kind = EnemyKind.Walker)
        {
            var target = _enemies.Enemies[i];
            target.Reset(EnemyCatalog.Get(kind), position);
            target.Hp = hp;
            _enemies.Update(_convoy, _arena, _decals, 0f, suppressSpawning: true);
            return target;
        }
        void Tick(bool fire = false, int frames = 1)
        {
            for (int i = 0; i < frames; i++)
                _combat.Update(_convoy, _enemies, _arena, _decals, aim, fire && i == 0, fire && i == 0, ReviewDt);
        }
        static void Near(float value, float expected, string what) =>
            ReviewAssert(Mathf.Abs(value - expected) < .01f, $"{what} expected {expected} got {value}");

        foreach (var turret in PartCatalog.AllTractorParts)
        {
            Equip(RigId.Siphon);
            if (turret.Id != PartCatalog.DefaultTurretId) ReviewBuy(turret.Id);
            Depart();
            for (int i = 0; i < 4; i++) Target(i, aim + Vector2.Up * (i * 3));
            Tick(true, 90);
            ReviewAssert(run.ManualShots == 1 && _enemies.WaveKills == 4, $"direct kills {turret.Id}");
            Near(_convoy.NitroFuel, 100f - turret.ManualEnergyCost * .2f, $"salvo cap {turret.Id}");
        }

        // 贯穿光束先打穿正面靶，追踪副弹稍后命中两侧；一份额度跨帧共享。
        Equip(RigId.Siphon);
        ReviewBuy("turret_rail_laser");
        Depart();
        Target(0, aim);
        Target(1, aim + Vector2.Right * 45);
        Target(2, aim + Vector2.Left * 45);
        Tick(true);
        Near(_convoy.NitroFuel, 92, "beam refund");
        Tick(frames: 90);
        Near(_convoy.NitroFuel, 97.6f, "beam and missiles share cap");

        Equip(RigId.Siphon);
        ReviewBuy("turret_tesla_nova");
        Depart();
        Target(0, aim);
        Target(1, aim + Vector2.Right * 122);
        Tick(true);
        ReviewAssert(_enemies.WaveKills == 2, "nova direct + chain");
        Near(_convoy.NitroFuel, 94, "exclude chain from siphon");

        Equip(RigId.Siphon, RigId.Echo);
        Depart();
        Tick(true, 60);
        Tick(true, 60);
        var echoed = Target(0, aim);
        Tick(true, 60);
        ReviewAssert(run.ManualShots == 3 && !echoed.Active, "third shot echo");
        Near(_convoy.NitroFuel, 70, "exclude echo from siphon");

        Equip(RigId.Piston, RigId.BloodCell);
        Depart();
        for (int i = 0; i < 42; i++) _convoy.Update(Vector2.Up, true, _arena, _decals, ReviewDt);
        float shield = units[0].Shield;
        _convoy.TryConsumeNitro(_convoy.NitroFuel);
        Tick(true);
        ReviewAssert(run.Charged && run.ManualShots == 0 && units[0].Shield == shield, "empty trigger holds charge");
        _convoy.AddNitro(20);
        Tick(true);
        ReviewAssert(!run.Charged && run.ManualShots == 1 && units[0].Shield == shield - 12, "consume charge and shield");
        Near(_combat.Projectiles[0].Damage, units[0].TractorManualDamage * 2.2f * 1.85f, "boosted shell");

        Equip(RigId.Afterburn, RigId.Flashover);
        Depart();
        _convoy.Update(Vector2.Right, true, _arena, _decals, ReviewDt);
        Tick();
        ReviewAssert(_combat.Cinders.Length == 2, "independent boost and drift trails");
        var cinder = _combat.Cinders[0];
        Near(cinder.Radius, 48f * 1.4f, "flashover radius");
        _convoy.Update(Vector2.Zero, false, _arena, _decals, ReviewDt);
        Tick(frames: 45);
        ReviewAssert(_combat.Cinders[0].Position == cinder.Position, "fixed ground trail");
        Tick(frames: 140);
        ReviewAssert(_combat.Cinders.IsEmpty, "three second lifetime");

        Equip(RigId.Flashover, RigId.Rearguard);
        ReviewBuy("mod_cinder");
        Depart();
        Tick();
        cinder = _combat.Cinders[0];
        Near(cinder.Damage, 64f * 1.6f * 1.65f, "tail drum");
        var pursued = Target(0, cinder.Position + Vector2.Right * 35, 500);
        Tick(frames: 2);
        ReviewAssert(_combat.Cinders.IsEmpty && pursued.SlowTimer > 0, "detonate once and slow");
        Near(pursued.Hp, 500 - cinder.Damage, "trail damage");

        Equip();
        ReviewBuy("mod_coil");
        ReviewBuy(PartCatalog.DefaultStarterHullId);
        Depart();
        var overlap = Target(0, units[1].Position + Vector2.Right * 45, 500);
        Tick();
        Near(overlap.Hp, 500 - 3 * 55, "three overlapping coils");
        ReviewAssert(overlap.SlowTimer > 0, "coil slow");

        Equip(RigId.Siphon, RigId.ColdShot);
        ReviewBuy(PartCatalog.DefaultStarterModuleId);
        Depart();
        _convoy.TryConsumeNitro(50f);
        var cold = Target(0, units[1].Position + Vector2.Right * 55, 500);
        for (int i = 0; i < 4; i++)
        {
            units[1].MountedModules[0]!.FireCooldown = 0;
            Tick();
            Near(cold.Hp, i < 3 ? 500 : 482, "cold pulse every fourth auto volley");
        }
        ReviewAssert(cold.SlowTimer > 0, "cold pulse slow");
        cold.Hp = 5f;
        Tick(frames: 15);
        ReviewAssert(!cold.Active && _convoy.NitroFuel == 50, "auto kill cannot refund");

        Equip(RigId.Scrapper);
        Depart();
        int scrap = _convoy.Scrap;
        var charger = Target(0, Vector2.Up * 14, 1, EnemyKind.Charger);
        charger.ChargeState = ChargerState.Charging;
        Tick();
        ReviewAssert(!charger.Active && run.RamBounty == 0, "counter damage cannot claim bounty");
        for (int i = 0; i < 18; ++i) Target(i, Vector2.Up * 14);
        Tick();
        ReviewAssert(run.RamBounty == 30 && _convoy.Scrap >= scrap + 30, "airborne ram kills and cap");
        StartNewRun();
        ReviewAssert(run.RamBounty == 0 && run.ManualShots == 0 && !run.Charged && _combat.Cinders.IsEmpty,
            "combat reset");
        GD.Print("[RigTest] combat PASS");
    }
}
#endif
