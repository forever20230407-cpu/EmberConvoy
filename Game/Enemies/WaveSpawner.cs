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

    public void StartWave(int waveNumber)
    {
        CurrentWave = WaveConfig.GetWave(waveNumber);
        ElapsedTime = 0f;
        IsWaveFinished = false;
        _spawnAccumulator = 1f;
    }

    /// <summary>
    /// 推进波次计时并根据当前存活数量与刷怪速率计算本帧需要刷新的数量。
    /// </summary>
    public int StepAndComputeSpawnCount(int activeEnemyCount, float deltaTime)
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

        _spawnAccumulator += CurrentWave.SpawnRate * deltaTime;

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
