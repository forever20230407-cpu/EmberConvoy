using Godot;
using ConvoyArena.Data;

namespace ConvoyArena.Enemies;

public sealed class WaveSpawner
{
    public WaveDefinition CurrentWave { get; private set; } = WaveConfig.GetWave(1);
    public float ElapsedTime { get; private set; }
    public float RemainingTime => Mathf.Max(0f, CurrentWave.WaveDuration - ElapsedTime);
    public bool IsWaveFinished { get; private set; }
    private float _acc;

    public void StartWave(int waveNumber)
    {
        CurrentWave = WaveConfig.GetWave(waveNumber);
        ElapsedTime = 0f; IsWaveFinished = false; _acc = 1f;
    }

    public int StepAndComputeSpawnCount(int activeEnemyCount, float dt)
    {
        if (IsWaveFinished) return 0;
        if ((ElapsedTime += dt) >= CurrentWave.WaveDuration)
        {
            ElapsedTime = CurrentWave.WaveDuration; IsWaveFinished = true; return 0;
        }
        _acc += CurrentWave.SpawnRate * dt;
        int room = CurrentWave.MaxPopulation - activeEnemyCount;
        if (room <= 0) { _acc = Mathf.Min(_acc, 1f); return 0; }
        int desired = Mathf.FloorToInt(_acc);
        if (desired <= 0) return 0;
        int toSpawn = Mathf.Min(desired, room);
        _acc -= toSpawn;
        if (toSpawn == room) _acc = Mathf.Min(_acc, 1f);
        return toSpawn;
    }
}
