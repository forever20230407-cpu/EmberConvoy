using Godot;
using ConvoyArena.Data;
using ConvoyArena.Enemies;
using ConvoyArena.Enemies.Boss;
using ConvoyArena.UI;

namespace ConvoyArena.Core;

public partial class GameRoot
{
    private const float IntroSirenAt = 0.2f;
    private const float IntroEdgeAt = 0.4f;
    private const float IntroSpawnAt = 1f;
    private const float IntroHealthAt = 3f;
    private const float IntroEndAt = 3.5f;

    private BossController? _boss;
    private BossHud _bossHud = null!;
    private TimedEnemySpawn? _pendingBoss;
    private bool _bossRequired;
    private float _introTime = -1f;
    private Vector2 _introCameraPosition;
    private float _introCameraZoom;
    private Vector2 _deathCameraStartPos;
    private float _deathCameraStartZoom;
    private bool BossIntroPlaying => _introTime >= 0f;
    private bool BossDeathPlaying => _boss is { IsDeathActive: true };

    private bool HandleTimedSpawns()
    {
        while (_enemies.Spawner.TryTakeDueEvent(out TimedEnemySpawn timedSpawn))
        {
            if (timedSpawn.Kind == EnemyKind.SiegeBeast)
            {
                if (_boss != null) continue;
                BeginBossIntro(timedSpawn);
                return true;
            }

            for (int i = 0; i < timedSpawn.Count; i++)
                _enemies.SpawnEnemy(timedSpawn.Kind, _arena.SamplePerimeterSpawn(_convoy.LeadPosition), timedSpawn.Required);
        }
        return false;
    }

    private void BeginBossIntro(TimedEnemySpawn? spawn)
    {
        _sfx.PlayBossMusic();
        _pendingBoss = spawn;
        _introTime = 0f;
        _introCameraPosition = _camera.GlobalPosition;
        _introCameraZoom = _camera.CurrentZoomScalar;
        _manualAttackQueued = false;
    }

    private void SpawnBoss(TimedEnemySpawn spawn)
    {
        if (_boss != null) return;
        _assets.Enemies.TryGetValue(spawn.Kind, out var sprite);
        _boss = new BossController(_enemies.SpawnBoss(spawn.Kind, _convoy, _arena), sprite);
        _bossRequired = spawn.Required;
        _sfx.PlayBossMusic();
    }

    private void StepBossIntro(float dt)
    {
        float previous = _introTime;
        _introTime += dt;
        if (previous < IntroSirenAt && _introTime >= IntroSirenAt)
            _sfx.Play(SoundCue.BossSiren);
        if (previous < IntroSpawnAt && _introTime >= IntroSpawnAt && _pendingBoss is { } spawn)
        {
            SpawnBoss(spawn);
            _pendingBoss = null;
        }

        if (_boss != null && _introTime >= IntroSpawnAt)
        {
            float toBoss = Mathf.SmoothStep(0f, 1f, (_introTime - IntroSpawnAt) / 0.62f);
            float toConvoy = Mathf.SmoothStep(0f, 1f, (_introTime - 2.08f) / 1.25f);
            float focus = toBoss * (1f - toConvoy);
            // 保持首领和车队之间的朝向线索，并在交还控制前回到起始机位。
            Vector2 focusPoint = _introCameraPosition.Lerp(_boss.Entity.Position, 0.9f);
            _camera.SnapTo(_introCameraPosition.Lerp(focusPoint, focus), Mathf.Lerp(_introCameraZoom, 1.55f, focus));
            if (_introTime >= 1.57f && _introTime <= 1.87f)
                _camera.AddShake(Mathf.Sin((_introTime - 1.57f) / 0.30f * Mathf.Pi) * 0.24f);
        }
        else if (previous < IntroEdgeAt && _introTime >= IntroEdgeAt)
        {
            _camera.AddShake(0.28f);
        }

        _camera.StepFreezeShake(dt);
        if (_introTime < IntroEndAt) return;
        _introTime = -1f;
        _manualAttackQueued = false;
    }

    private void BeginBossDeath()
    {
        if (_boss == null || _boss.State == SiegeState.Dead) return;

        _sfx.StopBossMusic();
        _boss.Die(_combat);
        _deathCameraStartPos = _camera.BasePosition;
        _deathCameraStartZoom = _camera.BaseZoom;
        _hitstopTimer = 0f;
        _manualAttackQueued = false;
        _convoy.SetCinematicProtection(true);
        _combat.PlayBossFatalHit(_boss.Entity);
    }

    private void StepBossDeath(float realDt)
    {
        if (_boss == null) return;

        float previous = _boss.DeathElapsed;
        _boss.TickDeath(_combat, _enemies, _decals, realDt);
        float t = _boss.DeathElapsed;

        if (previous < BossDefinition.Death.BannerStart && t >= BossDefinition.Death.BannerStart)
            _sfx.Play(SoundCue.BossDefeated);

        ComputeBossDeathTimeScales(t, out float simScale, out float vfxScale);
        float simDt = realDt * simScale;
        float vfxDt = realDt * vfxScale;

        if (simDt > 0f)
        {
            // 镜头聚焦 Boss 期间保持车队平滑慢动作滑行，3 秒镜头开始归位后恢复玩家转向手感。
            Vector2 moveInput = t >= BossDefinition.Death.BannerStart ? ReadMoveInput() : Vector2.Zero;
            bool isNitroHeld = t >= BossDefinition.Death.BannerStart
                && (Input.IsKeyPressed(Key.Space) || Input.IsKeyPressed(Key.Shift));
            _convoy.Update(moveInput, isNitroHeld, _arena, _decals, simDt);
            _enemies.Update(_convoy, _arena, _decals, simDt, suppressSpawning: true);
        }

        _combat.UpdateDuringBossDeath(_convoy, _enemies, _arena, _decals, simDt, vfxDt);
        if (vfxDt > 0f)
        {
            _decals.Step(vfxDt);
            _worldElapsed += vfxDt;
        }

        UpdateBossDeathCamera(t, realDt);
        _hud.UpdateHud(_convoy, _enemies, realDt);

        if (_boss.DeathFinished)
        {
            _convoy.SetCinematicProtection(false);
            _manualAttackQueued = false;
            if (_bossRequired)
            {
                _bossRequired = false;
                _enemies.Spawner.CompleteObjective();
            }

            if (_enemies.Spawner.CanClearWave)
            {
                EnterShopAfterWave();
            }
        }
    }

    private static void ComputeBossDeathTimeScales(float t, out float simScale, out float vfxScale)
    {
        // 0.00 ~ 0.15s：完全顿帧
        if (t < BossDefinition.Death.HitstopEnd)
        {
            simScale = 0f;
            vfxScale = 0f;
            return;
        }

        // 0.15 ~ 0.80s：明显时间减速，场内敌我与特效均以慢动作推进
        if (t < BossDefinition.Death.FocusEnd)
        {
            simScale = 0.20f;
            vfxScale = 0.26f;
            return;
        }

        // 0.80 ~ 2.20s：Boss 失控连爆，场外保持慢速防止车队失控，爆破与火花烟雾迅速拉回实速
        if (t < BossDefinition.Death.ChainEnd)
        {
            simScale = 0.22f;
            vfxScale = Mathf.Lerp(0.26f, 1.0f, Mathf.SmoothStep(BossDefinition.Death.FocusEnd, 1.05f, t));
            return;
        }

        // 2.20 ~ 2.50s：巨型爆炸动能释放
        if (t < BossDefinition.Death.GiantBlastEnd)
        {
            simScale = Mathf.Lerp(0.22f, 0.65f, Mathf.SmoothStep(BossDefinition.Death.ChainEnd, BossDefinition.Death.GiantBlastEnd, t));
            vfxScale = 1.0f;
            return;
        }

        // 2.50 ~ 3.00s：碎片四散与焦坑展现
        if (t < BossDefinition.Death.DebrisEnd)
        {
            simScale = Mathf.Lerp(0.65f, 0.88f, Mathf.SmoothStep(BossDefinition.Death.GiantBlastEnd, BossDefinition.Death.DebrisEnd, t));
            vfxScale = 1.0f;
            return;
        }

        // 3.00 ~ 4.00s：击杀横幅与镜头归位，时间恢复正常流速
        simScale = Mathf.Lerp(0.88f, 1.0f, Mathf.SmoothStep(BossDefinition.Death.DebrisEnd, 3.55f, t));
        vfxScale = 1.0f;
    }

    private void UpdateBossDeathCamera(float t, float realDt)
    {
        if (_boss == null) return;

        Vector2 bossPos = _boss.Entity.Position;
        float focusZoom = Mathf.Clamp(Mathf.Max(_deathCameraStartZoom + 0.18f, 1.98f), 1.88f, 2.18f);
        float buildupZoom = Mathf.Min(focusZoom + 0.10f, 2.26f);
        float blastWideZoom = Mathf.Clamp(_deathCameraStartZoom - 0.18f, 1.46f, 1.62f);

        Vector2 camPos;
        float camZoom;

        if (t < BossDefinition.Death.HitstopEnd)
        {
            camPos = _deathCameraStartPos;
            camZoom = _deathCameraStartZoom;
        }
        else if (t < BossDefinition.Death.FocusEnd)
        {
            float focusT = Mathf.SmoothStep(BossDefinition.Death.HitstopEnd, BossDefinition.Death.FocusEnd, t);
            camPos = _deathCameraStartPos.Lerp(bossPos, focusT);
            camZoom = Mathf.Lerp(_deathCameraStartZoom, focusZoom, focusT);
        }
        else if (t < BossDefinition.Death.ChainEnd)
        {
            float creepT = Mathf.SmoothStep(BossDefinition.Death.FocusEnd, BossDefinition.Death.ChainEnd - 0.02f, t);
            camPos = bossPos;
            camZoom = Mathf.Lerp(focusZoom, buildupZoom, creepT);
        }
        else if (t < BossDefinition.Death.GiantBlastEnd)
        {
            float punchOutT = Mathf.SmoothStep(BossDefinition.Death.ChainEnd, BossDefinition.Death.GiantBlastEnd - 0.02f, t);
            camPos = bossPos;
            camZoom = Mathf.Lerp(buildupZoom, blastWideZoom, punchOutT);
        }
        else if (t < BossDefinition.Death.DebrisEnd)
        {
            camPos = bossPos;
            camZoom = blastWideZoom;
        }
        else
        {
            (Vector2 returnPos, float returnZoom) = _camera.ComputeDesiredPose(
                _convoy.LeadPosition,
                _convoy.GetConvoyCentroid(),
                _convoy.LeadVelocity,
                _convoy.Units.Count,
                _convoy.GetHighestTier(),
                _convoy.IsNitroActive,
                _arena.HalfSize);
            float returnT = Mathf.SmoothStep(BossDefinition.Death.DebrisEnd, BossDefinition.Death.TotalDuration, t);
            camPos = bossPos.Lerp(returnPos, returnT);
            camZoom = Mathf.Lerp(blastWideZoom, returnZoom, returnT);
        }

        _camera.ApplyCinematicPose(camPos, camZoom, realDt);
    }

    private void UpdateBossPresentation(float dt)
    {
        bool showHealth = _phase == GamePhase.Combat && _boss != null &&
            (!BossIntroPlaying || _introTime >= IntroHealthAt);
        string? debugText = null;
#if DEBUG
        if (_showBossDebug && _currentWave == 3 && _phase == GamePhase.Combat)
        {
            debugText = _boss is { } boss
                ? (boss.State == SiegeState.Dead
                    ? $"Dead  {boss.DeathElapsed:0.00}s / {BossDefinition.DeathDuration:0.00}s"
                    : $"{boss.State}  {boss.Skill?.ToString() ?? "—"}  {boss.Remaining:0.00}s  P{boss.Phase}")
                : "等待首领";
            debugText += "\nF4 第3波   F5 生成   F6 重播   F7 死亡   F8 阶段   F9/F10 血量   1–5 技能";
        }
#endif
        _bossHud.Present(_introTime, showHealth ? _boss : null, debugText, _isPaused ? 0f : dt);
    }

    private void ResetBossEncounter()
    {
        _sfx.StopBossMusic();
        if (_boss is { } boss) boss.Entity.Active = false;
        _boss = null;
        _bossRequired = false;
        _introTime = -1f;
        _pendingBoss = null;
        _convoy.SetCinematicProtection(false);
        _combat.ClearBossHazards();
        _bossHud?.ResetDisplay();
    }

#if DEBUG
    private bool _showBossDebug;

    private bool HandleBossDebugKey(Key key)
    {
        if (key == Key.F4)
        {
            _showBossDebug = true;
            StartNewRun(3);
            return true;
        }

        if (_currentWave != 3 || _phase != GamePhase.Combat || _isPaused) return false;
        if (key == Key.F5 && _boss == null)
        {
            var spawn = _pendingBoss ?? _enemies.Spawner.CurrentWave.TimedSpawns![0];
            if (BossIntroPlaying) _camera.SnapTo(_introCameraPosition, _introCameraZoom);
            _pendingBoss = null;
            _introTime = -1f;
            SpawnBoss(spawn);
            _showBossDebug = true;
            return true;
        }

        if (BossIntroPlaying || _boss is not { State: not SiegeState.Dead } boss) return false;
        switch (key)
        {
            case Key.F6:
                BeginBossIntro(null);
                break;
            case Key.F7:
                _enemies.ApplyDamage(EnemySystem.BossIndex, boss.Entity.Hp);
                break;
            case Key.F8:
                SetHpPercent(boss, boss.Phase switch { 1 => 0.60f, 2 => 0.30f, _ => 1f });
                break;
            case Key.F9:
                SetHpPercent(boss, boss.HpRatio - 0.1f);
                break;
            case Key.F10:
                SetHpPercent(boss, boss.HpRatio + 0.1f);
                break;
            case >= Key.Key1 and <= Key.Key5:
                boss.ForceSkill((SiegeSkill)((int)key - (int)Key.Key1), _convoy, _arena, _combat);
                break;
            default:
                return false;
        }
        _showBossDebug = true;
        return true;
    }

    private static void SetHpPercent(BossController boss, float percent) =>
        boss.Entity.Hp = boss.Entity.MaxHp * Mathf.Clamp(percent, 0.01f, 1f);
#endif
}
