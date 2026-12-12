#if DEBUG
using ConvoyArena.Data;
using Godot;

namespace ConvoyArena.Core;

public partial class GameRoot
{
    // --route-test。固定货源和预算以比较同套装备；实际扣款、融合、刷怪、受伤与结算。
    // 只断言配装成功，不要求脚本驾驶员通关。每次调整数值后可对比同一关的存活、收入和战果。
    private void ReviewRoutes()
    {
        _sfx.Muted = true;
        _camera.ShakeEnabled = false;
        for (int seed = 0; seed < 5; seed++)
        {
            ProbeRoute(seed, 1, "starter-auto", manual: false);
            ProbeRoute(seed, 1, "starter-manual");
            ProbeRoute(seed, 3, "short");
            ProbeRoute(seed, 8, "four-stock", rigs: false);
            ProbeRoute(seed, 8, "four-rigged");
        }
    }

    private void ProbeRoute(int seed, int wave, string label, bool manual = true, bool rigs = true)
    {
        StartNewRun();
        _convoy.SettleRunGoods();
        int budget = wave switch { 3 => 105, 8 => 400, _ => GameConfig.StartingScrap };
        _convoy.Scrap = budget;
        void Fit(RigId id) => ReviewAssert(_convoy.TryBuyOffer(ShopOffer.ForRig(RigCatalog.Get(id)),
            -1, out _, out _), $"route {label} buy {id}");
        if (wave == 3)
        {
            ReviewBuy(PartCatalog.DefaultTurretId);
            ReviewBuy(PartCatalog.DefaultStarterHullId);
            ReviewBuy("mod_laser");
            Fit(RigId.Sprint);
        }
        if (wave == 8)
        {
            ReviewBuy(PartCatalog.DefaultStarterModuleId);
            ReviewAssert(_convoy.TryFuse(FusionTargetKind.MountModule, PartCatalog.DefaultStarterModuleId, 1, out _),
                "route starter fusion");
            ReviewBuy("turret_rail_laser");
            ReviewBuy("hull_power_bus");
            ReviewBuy("mod_generator");
            ReviewBuy("hull_heavy_gunship");
            ReviewBuy("mod_coil", 2);
            ReviewBuy("hull_saw_whip", 2);
            ReviewBuy("mod_cinder", 2);
            if (rigs)
            {
                Fit(RigId.LongHaul);
                Fit(RigId.Distributor);
                Fit(RigId.Rearguard);
                Fit(RigId.Flashover);
            }
        }

        GD.Seed((ulong)(0xec07 + wave + 41 * seed));
        BeginWave(wave);
        int startingScrap = _convoy.Scrap;
        var lead = _convoy.Units[0];
        float lowHp = lead.Hp;
        int frames = 0;
        float bossHp = -1f;
        float bossEnd = -1f;
        Vector2[] directions = { Vector2.Up, Vector2.Right, Vector2.Down, Vector2.Left };
        Vector2[] corners = { new(0, -320), new(320, -320), new(320, 320), new(-320, 320), new(-320, -320) };
        int corner = 0;

        // 一波计时结束后仍给必杀目标留出时间。首领演出遵循原时间轴，不计入驾驶时长。
        while (_phase == GamePhase.Combat && lead.IsAlive && frames < 120 * 60)
        {
            if (BossIntroPlaying) { StepBossIntro(ReviewDt); continue; }
            if (BossDeathPlaying) { StepBossDeath(ReviewDt); continue; }
            if (HandleTimedSpawns()) continue;

            Vector2 move;
            var boss = _enemies.ActiveBoss;
            if (wave == 1)
            {
                move = directions[frames / 130 % 4];
            }
            else if (boss != null)
            {
                // 压近后绕侧面，留出瞄准时间。按八方向输入，不传送、不干预伤害。
                Vector2 delta = boss.Position - lead.Position;
                Vector2 radial = delta.Normalized();
                move = radial * Mathf.Clamp((delta.Length() - 175) / 80f, -1f, 1f) + radial.Orthogonal() * .65f;
            }
            else
            {
                if (lead.Position.DistanceTo(corners[corner]) < 75f)
                    corner = corner == corners.Length - 1 ? 1 : corner + 1;
                move = corners[corner] - lead.Position;
            }
            if (Mathf.Abs(lead.Position.X) > 575f || Mathf.Abs(lead.Position.Y) > 575f) move = -lead.Position;
            move = Vector2.FromAngle(Mathf.Round(move.Angle() / (Mathf.Pi / 4)) * (Mathf.Pi / 4));
            bool boost = wave == 8 && frames % 300 < 25 && _convoy.NitroFuel > 42;
            _convoy.Update(move, boost, _arena, _decals, ReviewDt);
            _enemies.Update(_convoy, _arena, _decals, ReviewDt);
            if (!BossDeathPlaying)
            {
                Vector2 aim = lead.Position;
                bool tap = false;
                float reserve = boss != null ? 0 : wave == 3 ? 56 : 18;
                if (manual && frames % (boss == null ? 43 : 28) == 0 && _convoy.NitroFuel >= reserve + lead.TractorManualEnergyCost)
                {
                    int nearest = _enemies.FindNearestEnemy(lead.Position, 260);
                    var target = _enemies.ActiveBoss ?? (nearest < 0 ? null : _enemies.Enemies[nearest]);
                    if (target != null && lead.Position.DistanceTo(target.Position) <= lead.TractorManualRange)
                    {
                        float leadTime = lead.TractorManualMode == ManualFireMode.MortarArtillery ? .34f : 0f;
                        aim = target.Position + target.Velocity * leadTime;
                        tap = true;
                    }
                }
                _combat.Update(_convoy, _enemies, _arena, _decals, aim, tap, tap, ReviewDt, _boss);
            }
            frames++;
            _decals.Step(ReviewDt);
            lowHp = Mathf.Min(lowHp, lead.Hp);
            if (_boss != null)
            {
                bossHp = Mathf.Max(0, _boss.Entity.Hp);
                if (bossHp <= 0 && bossEnd < 0) bossEnd = frames * ReviewDt;
            }
            if (lead.IsAlive && !BossDeathPlaying && _enemies.Spawner.CanClearWave) EnterShopAfterWave();
        }

        string outcome = !lead.IsAlive ? "dead" : _phase == GamePhase.Shop ? "clear" : "timeout";
        var run = _convoy.Run;
        GD.Print($"[RouteTest] w{wave} {label} {outcome} t={frames * ReviewDt:F1}s " +
            $"cost={budget - startingScrap} hp={lead.Hp:F0}/{lead.MaxHp:F0} low={lowHp:F0} shield={lead.Shield:F0} " +
            $"lost={_convoy.Units.FindAll(u => !u.IsAlive && !u.IsMainTractor).Count}/{_convoy.CarriageCount} " +
            $"shots={run.ManualShots} kills={_enemies.WaveKills} earned={_convoy.Scrap - startingScrap} " +
            $"drops={run.Salvaged}/{run.SalvageLimit} factory={run.Fabricated}" +
            (wave == 3 ? $" bossHp={bossHp:F0} downAt={bossEnd:F1}s" : ""));
    }
}
#endif
