using Godot;

namespace ConvoyArena.Data;

/// <summary>
/// 单个波次的刷怪参数定义。
/// </summary>
public readonly record struct WaveDefinition(
    int WaveNumber,
    float SpawnRate,
    int MaxPopulation,
    float WaveDuration);

/// <summary>
/// 波次曲线、通关奖励与敌群构成配置。
/// </summary>
public static class WaveConfig
{
    private static readonly WaveDefinition[] Waves =
    {
        new(WaveNumber: 1,  SpawnRate: 1.6f,  MaxPopulation: 24,  WaveDuration: 28f),
        new(WaveNumber: 2,  SpawnRate: 2.4f,  MaxPopulation: 36,  WaveDuration: 32f),
        new(WaveNumber: 3,  SpawnRate: 3.3f,  MaxPopulation: 50,  WaveDuration: 36f),
        new(WaveNumber: 4,  SpawnRate: 4.3f,  MaxPopulation: 66,  WaveDuration: 40f),
        new(WaveNumber: 5,  SpawnRate: 5.4f,  MaxPopulation: 82,  WaveDuration: 44f),
        new(WaveNumber: 6,  SpawnRate: 6.6f,  MaxPopulation: 100, WaveDuration: 48f),
        new(WaveNumber: 7,  SpawnRate: 7.8f,  MaxPopulation: 120, WaveDuration: 52f),
        new(WaveNumber: 8,  SpawnRate: 9.2f,  MaxPopulation: 145, WaveDuration: 55f),
        new(WaveNumber: 9,  SpawnRate: 10.6f, MaxPopulation: 170, WaveDuration: 58f),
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
            return roll < 0.62f ? EnemyKind.Walker : EnemyKind.Runner;
        }

        if (waveNumber == 3)
        {
            if (roll < 0.50f) return EnemyKind.Walker;
            if (roll < 0.88f) return EnemyKind.Runner;
            return EnemyKind.Brute;
        }

        if (waveNumber == 4)
        {
            if (roll < 0.42f) return EnemyKind.Walker;
            if (roll < 0.74f) return EnemyKind.Runner;
            if (roll < 0.88f) return EnemyKind.Boomer;
            return EnemyKind.Brute;
        }

        if (roll < 0.36f) return EnemyKind.Walker;
        if (roll < 0.64f) return EnemyKind.Runner;
        if (roll < 0.77f) return EnemyKind.Boomer;
        if (roll < 0.89f) return EnemyKind.Spitter;
        return EnemyKind.Brute;
    }
}
