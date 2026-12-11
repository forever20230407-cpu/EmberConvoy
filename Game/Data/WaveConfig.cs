using Godot;

namespace ConvoyArena.Data;

/// <summary>
/// 单个波次的刷怪参数定义。
/// </summary>
public readonly record struct TimedEnemySpawn(float Time, EnemyKind Kind, int Count, bool Required);

public readonly record struct WaveDefinition(
    int WaveNumber,
    float SpawnRate,
    int MaxPopulation,
    float WaveDuration,
    TimedEnemySpawn[]? TimedSpawns = null,
    float ObjectiveSpawnRateMultiplier = 1f);

/// <summary>
/// 波次曲线、通关奖励与敌群构成配置。
/// </summary>
public static class WaveConfig
{
    private static readonly WaveDefinition[] Waves =
    {
        new(WaveNumber: 1,  SpawnRate: 10f,  MaxPopulation: 100,  WaveDuration: 30f),
        new(WaveNumber: 2,  SpawnRate: 10f,  MaxPopulation: 100,  WaveDuration: 30f),
        new(WaveNumber: 3,  SpawnRate: 10f,  MaxPopulation: 100,  WaveDuration: 60f,
            TimedSpawns: new[] { new TimedEnemySpawn(20f, EnemyKind.SiegeBeast, 1, Required: true) },
            ObjectiveSpawnRateMultiplier: 0.5f),
        new(WaveNumber: 4,  SpawnRate: 10f,  MaxPopulation: 100,  WaveDuration: 40f),
        new(WaveNumber: 5,  SpawnRate: 10f,  MaxPopulation: 100,  WaveDuration: 44f),
        new(WaveNumber: 6,  SpawnRate: 10f,  MaxPopulation: 100, WaveDuration: 48f),
        new(WaveNumber: 7,  SpawnRate: 10f,  MaxPopulation: 120, WaveDuration: 52f),
        new(WaveNumber: 8,  SpawnRate: 10f,  MaxPopulation: 145, WaveDuration: 55f),
        new(WaveNumber: 9,  SpawnRate: 10f, MaxPopulation: 170, WaveDuration: 58f),
        new(WaveNumber: 10, SpawnRate: 12.0f, MaxPopulation: 200, WaveDuration: 60f)
    };

    /// <summary>
    /// 获取指定波次的配置；超过预设 10 波后按线性公式继续无尽递增。
    /// </summary>
    public static WaveDefinition GetWave(int waveNumber)
    {
        int clampedWave = Mathf.Max(1, waveNumber);
        if (clampedWave <= Waves.Length)
        {
            return Waves[clampedWave - 1];
        }

        int extraWaves = clampedWave - Waves.Length;
        WaveDefinition lastPreset = Waves[^1];
        float spawnRate = lastPreset.SpawnRate + extraWaves * 1.5f;
        int maxPopulation = Mathf.Min(500, lastPreset.MaxPopulation + extraWaves * 25);

        return new WaveDefinition(clampedWave, spawnRate, maxPopulation, 60f);
    }

    /// <summary>
    /// 计算通关指定波次获得的固定废铁奖励。
    /// </summary>
    public static int GetWaveClearBonus(int waveNumber)
    {
        return GameConfig.WaveClearBonusBase + Mathf.Max(1, waveNumber) * GameConfig.WaveClearBonusPerWave;
    }

    /// <summary>
    /// 根据当前波次与 [0, 1) 随机值抽取刷出的敌人类型。
    /// </summary>
    public static EnemyKind PickEnemyKind(int waveNumber, float roll)
    {
        if (waveNumber <= 1)
        {
            return roll < 0.78f ? EnemyKind.Walker : EnemyKind.Runner;
        }

        if (waveNumber == 2)
        {
            if (roll < 0.54f) return EnemyKind.Walker;
            if (roll < 0.90f) return EnemyKind.Runner;
            return EnemyKind.Charger;
        }

        if (waveNumber == 3)
        {
            if (roll < 0.45f) return EnemyKind.Walker;
            if (roll < 0.79f) return EnemyKind.Runner;
            if (roll < 0.89f) return EnemyKind.Charger;
            return EnemyKind.Brute;
        }

        if (waveNumber == 4)
        {
            if (roll < 0.38f) return EnemyKind.Walker;
            if (roll < 0.66f) return EnemyKind.Runner;
            if (roll < 0.76f) return EnemyKind.Charger;
            if (roll < 0.89f) return EnemyKind.Boomer;
            return EnemyKind.Brute;
        }

        if (roll < 0.32f) return EnemyKind.Walker;
        if (roll < 0.57f) return EnemyKind.Runner;
        if (roll < 0.62f) return EnemyKind.Charger;
        if (roll < 0.79f) return EnemyKind.Boomer;
        if (roll < 0.90f) return EnemyKind.Spitter;
        return EnemyKind.Brute;
    }
}
