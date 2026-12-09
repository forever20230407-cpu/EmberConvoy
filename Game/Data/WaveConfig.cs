using Godot;

namespace ConvoyArena.Data;

public readonly record struct WaveDefinition(int WaveNumber, float SpawnRate, int MaxPopulation, float WaveDuration);

public static class WaveConfig
{
    private static readonly WaveDefinition[] Waves =
    {
        new(1, 1.6f, 24, 28f), new(2, 2.4f, 36, 32f), new(3, 3.3f, 50, 36f), new(4, 4.3f, 66, 40f), new(5, 5.4f, 82, 44f),
        new(6, 6.6f, 100, 48f), new(7, 7.8f, 120, 52f), new(8, 9.2f, 145, 55f), new(9, 10.6f, 170, 58f), new(10, 12.0f, 200, 60f)
    };

    public static WaveDefinition GetWave(int waveNumber)
    {
        int w = Mathf.Max(1, waveNumber);
        if (w <= Waves.Length) return Waves[w - 1];
        int extra = w - Waves.Length;
        var last = Waves[^1];
        return new(w, last.SpawnRate + extra * 1.5f, Mathf.Min(500, last.MaxPopulation + extra * 25), 60f);
    }

    public static int GetWaveClearBonus(int waveNumber)
        => GameConfig.WaveClearBonusBase + Mathf.Max(1, waveNumber) * GameConfig.WaveClearBonusPerWave;

    public static EnemyKind PickEnemyKind(int waveNumber, float r) => waveNumber switch
    {
        <= 1 => r < 0.78f ? EnemyKind.Walker : EnemyKind.Runner,
        2 => r < 0.62f ? EnemyKind.Walker : EnemyKind.Runner,
        3 => r < 0.50f ? EnemyKind.Walker : r < 0.88f ? EnemyKind.Runner : EnemyKind.Brute,
        4 => r < 0.42f ? EnemyKind.Walker : r < 0.74f ? EnemyKind.Runner : r < 0.88f ? EnemyKind.Boomer : EnemyKind.Brute,
        _ => r < 0.36f ? EnemyKind.Walker : r < 0.64f ? EnemyKind.Runner : r < 0.77f ? EnemyKind.Boomer : r < 0.89f ? EnemyKind.Spitter : EnemyKind.Brute
    };
}
