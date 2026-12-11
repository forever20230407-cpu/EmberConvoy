using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Enemies;

/// <summary>
/// 控制单波次的时间进度、人口上限以及每帧应刷出的敌人数量。
/// </summary>
public sealed class WaveSpawner
{
    public WaveDefinition CurrentWave { get; private set; } = WaveConfig.GetWave(1);
    public float ElapsedTime { get; private set; }
    public float RemainingTime => Mathf.Max(0f, CurrentWave.WaveDuration - ElapsedTime);
    public bool IsWaveFinished { get; private set; }

    private float _spawnAccumulator;
    private int _nextEvent;
    private int _remainingObjectives;

    public bool CanClearWave => IsWaveFinished && _remainingObjectives == 0;

    public float GetSpawnRate(bool objectiveAlive) => IsWaveFinished ? 0f : CurrentWave.SpawnRate *
        (objectiveAlive ? CurrentWave.ObjectiveSpawnRateMultiplier : 1f);

    public bool TryTakeDueEvent(out TimedEnemySpawn timedSpawn)
    {
        if (CurrentWave.TimedSpawns is { } events && _nextEvent < events.Length &&
            events[_nextEvent].Time <= ElapsedTime + 0.0001f)
        {
            timedSpawn = events[_nextEvent++];
            return true;
        }

        timedSpawn = default;
        return false;
    }

    public void CompleteObjective() => _remainingObjectives--;

    public void StartWave(int waveNumber)
    {
        CurrentWave = WaveConfig.GetWave(waveNumber);
        ElapsedTime = 0f;
        IsWaveFinished = false;
        _spawnAccumulator = 1f;
        _nextEvent = 0;
        _remainingObjectives = 0;
        foreach (TimedEnemySpawn timedSpawn in CurrentWave.TimedSpawns ?? System.Array.Empty<TimedEnemySpawn>())
        {
            if (timedSpawn.Required) _remainingObjectives += timedSpawn.Count;
        }
    }

    /// <summary>
    /// 推进波次计时并根据当前存活数量与刷怪速率计算本帧需要刷新的数量。
    /// </summary>
    public int StepAndComputeSpawnCount(int activeEnemyCount, float deltaTime, bool objectiveAlive)
    {
        if (IsWaveFinished)
        {
            return 0;
        }

        ElapsedTime += deltaTime;
        if (ElapsedTime >= CurrentWave.WaveDuration)
        {
            ElapsedTime = CurrentWave.WaveDuration;
            IsWaveFinished = true;
            return 0;
        }

        _spawnAccumulator += GetSpawnRate(objectiveAlive) * deltaTime;

        int availableRoom = CurrentWave.MaxPopulation - activeEnemyCount;
        if (availableRoom <= 0)
        {
            _spawnAccumulator = Mathf.Min(_spawnAccumulator, 1f);
            return 0;
        }

        int desiredCount = Mathf.FloorToInt(_spawnAccumulator);
        if (desiredCount <= 0)
        {
            return 0;
        }

        int spawnCount = Mathf.Min(desiredCount, availableRoom);
        _spawnAccumulator -= spawnCount;

        if (spawnCount == availableRoom)
        {
            _spawnAccumulator = Mathf.Min(_spawnAccumulator, 1f);
        }

        return spawnCount;
    }
}
