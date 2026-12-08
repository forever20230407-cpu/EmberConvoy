using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Enemies;

/// <summary>
/// Redesigned v1 Wave Spawner strictly governed by 3 parameters:
/// - SpawnRate: enemies spawned per second
/// - MaxPopulation: maximum simultaneous active enemies allowed
/// - WaveDuration: total wave combat duration in seconds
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
        // Start with 1.0 so the very first zombie appears immediately when the wave opens
        _spawnAccumulator = 1f;
    }

    /// <summary>
    /// Advances the wave clock and computes how many enemies should spawn this tick
    /// according to SpawnRate, MaxPopulation, and WaveDuration.
    /// </summary>
    public int StepAndComputeSpawnCount(int activeEnemyCount, float dt)
    {
        if (IsWaveFinished) return 0;

        ElapsedTime += dt;
        if (ElapsedTime >= CurrentWave.WaveDuration)
        {
            ElapsedTime = CurrentWave.WaveDuration;
            IsWaveFinished = true;
            return 0;
        }

        _spawnAccumulator += CurrentWave.SpawnRate * dt;

        int room = CurrentWave.MaxPopulation - activeEnemyCount;
        if (room <= 0)
        {
            // Cap accumulator at 1.0 when at MaxPopulation so no burst backlog forms
            _spawnAccumulator = Mathf.Min(_spawnAccumulator, 1f);
            return 0;
        }

        int desired = Mathf.FloorToInt(_spawnAccumulator);
        if (desired <= 0) return 0;

        int toSpawn = Mathf.Min(desired, room);
        _spawnAccumulator -= toSpawn;
        if (toSpawn == room)
        {
            _spawnAccumulator = Mathf.Min(_spawnAccumulator, 1f);
        }
        return toSpawn;
    }
}
