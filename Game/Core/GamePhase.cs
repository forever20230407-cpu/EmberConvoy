namespace ConvoyArena.Core;

/// <summary>
/// 游戏主状态机阶段。
/// </summary>
public enum GamePhase
{
    Title = 0,
    Combat = 1,
    Shop = 2,
    GameOver = 3
}
