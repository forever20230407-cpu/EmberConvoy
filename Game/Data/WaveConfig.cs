using Godot;

namespace ConvoyArena.Data;

/// <summary>
/// V1 simple wave configuration strictly driven by 3 parameters:
/// - SpawnRate: enemies spawned per second
/// - MaxPopulation: maximum simultaneous active enemies in the arena
/// - WaveDuration: total wave combat time in seconds
/// </summary>
public readonly record struct WaveDefinition(
    int WaveNumber,
    float SpawnRate,
    int MaxPopulation,
    float WaveDuration
);

public static class WaveConfig
{
    private static readonly WaveDefinition[] Waves =
    {
        new(1,  SpawnRate: 1.6f,  MaxPopulation: 24,  WaveDuration: 28f),
        new(2,  SpawnRate: 2.4f,  MaxPopulation: 36,  WaveDuration: 32f),
        new(3,  SpawnRate: 3.3f,  MaxPopulation: 50,  WaveDuration: 36f),
        new(4,  SpawnRate: 4.3f,  MaxPopulation: 66,  WaveDuration: 40f),
        new(5,  SpawnRate: 5.4f,  MaxPopulation: 82,  WaveDuration: 44f),
        new(6,  SpawnRate: 6.6f,  MaxPopulation: 100, WaveDuration: 48f),
        new(7,  SpawnRate: 7.8f,  MaxPopulation: 120, WaveDuration: 52f),
        new(8,  SpawnRate: 9.2f,  MaxPopulation: 145, WaveDuration: 55f),
        new(9,  SpawnRate: 10.6f, MaxPopulation: 170, WaveDuration: 58f),
        new(10, SpawnRate: 12.0f, MaxPopulation: 200, WaveDuration: 60f)
    };

    public static WaveDefinition GetWave(int waveNumber)
    {
        int w = Mathf.Max(1, waveNumber);
        if (w <= Waves.Length)
        {
            return Waves[w - 1];
        }

        int extra = w - Waves.Length;
        var last = Waves[^1];
        return new WaveDefinition(
            WaveNumber: w,
            SpawnRate: last.SpawnRate + extra * 1.5f,
            MaxPopulation: Mathf.Min(500, last.MaxPopulation + extra * 25),
            WaveDuration: 60f
        );
    }

    public static int GetWaveClearBonus(int waveNumber)
        => GameConfig.WaveClearBonusBase + Mathf.Max(1, waveNumber) * GameConfig.WaveClearBonusPerWave;

    /// <summary>
    /// Simple wave-gated zombie variety roll (no complex dynamic difficulty director).
    /// </summary>
    public static EnemyKind PickEnemyKind(int waveNumber, float roll01)
    {
        if (waveNumber <= 1)
        {
            return roll01 < 0.78f ? EnemyKind.Walker : EnemyKind.Runner;
        }
        if (waveNumber == 2)
        {
            return roll01 < 0.62f ? EnemyKind.Walker : EnemyKind.Runner;
        }
        if (waveNumber == 3)
        {
            if (roll01 < 0.50f) return EnemyKind.Walker;
            if (roll01 < 0.88f) return EnemyKind.Runner;
            return EnemyKind.Brute;
        }
        if (waveNumber == 4)
        {
            if (roll01 < 0.42f) return EnemyKind.Walker;
            if (roll01 < 0.74f) return EnemyKind.Runner;
            if (roll01 < 0.88f) return EnemyKind.Boomer;
            return EnemyKind.Brute;
        }

        // Wave 5+: full 5-zombie mix
        if (roll01 < 0.36f) return EnemyKind.Walker;
        if (roll01 < 0.64f) return EnemyKind.Runner;
        if (roll01 < 0.77f) return EnemyKind.Boomer;
        if (roll01 < 0.89f) return EnemyKind.Spitter;
        return EnemyKind.Brute;
    }
}
