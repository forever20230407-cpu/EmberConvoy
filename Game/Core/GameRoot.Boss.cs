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
    private bool BossIntroPlaying => _introTime >= 0f;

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
        _pendingBoss = spawn;
        _introTime = 0f;
        _introCameraPosition = _camera.GlobalPosition;
        _introCameraZoom = _camera.CurrentZoomScalar;
        _manualAttackQueued = false;
    }

    private void SpawnBoss(TimedEnemySpawn spawn)
    {
        if (_boss != null) return;
        _boss = new BossController(_enemies.SpawnBoss(spawn.Kind, _convoy, _arena));
        _bossRequired = spawn.Required;
    }

    private void StepBossIntro(float dt)
    {
        float previous = _introTime;
        _introTime += dt;
        if (previous < IntroSirenAt && _introTime >= IntroSirenAt)
            _sfx.PlayBossSiren();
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
            Vector2 focusPoint = _introCameraPosition.Lerp(_boss.Entity.Position, 0.76f);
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

    private void UpdateBossPresentation(float dt)
    {
        bool showHealth = _phase == GamePhase.Combat && _boss != null &&
            (!BossIntroPlaying || _introTime >= IntroHealthAt);
        string? debugText = null;
#if DEBUG
        if (_showBossDebug && _currentWave == 3 && _phase == GamePhase.Combat)
        {
            debugText = _boss is { } boss
                ? $"{boss.State}  {boss.Skill?.ToString() ?? "—"}  {boss.Remaining:0.00}s  P{boss.Phase}"
                : "等待首领";
            debugText += "\nF4 第3波   F5 生成   F6 重播   F7 死亡   F8 阶段   F9/F10 血量   1–5 技能";
        }
#endif
        _bossHud.Present(_introTime, showHealth ? _boss : null, debugText, _isPaused ? 0f : dt);
    }

    private void ResetBossEncounter()
    {
        if (_boss is { } boss) boss.Entity.Active = false;
        _boss = null;
        _bossRequired = false;
        _introTime = -1f;
        _pendingBoss = null;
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
