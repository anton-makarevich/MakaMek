namespace Sanet.MakaMek.Core.Data.Game;

/// <summary>
/// Small server-owned lobby/game configuration synchronized with every connected client.
/// </summary>
public sealed record GameServerConfig
{
    public const int MinBattleValueLimit = 100;
    public const int MaxBattleValueLimit = 10_000;
    public const int BattleValueLimitStep = 100;
    public const int DefaultBattleValueLimit = 5_000;

    public int? MaxBattleValuePerPlayer { get; init; }

    /// <summary>
    /// The default server configuration: no per-player Battle Value limit.
    /// </summary>
    public static GameServerConfig Unlimited { get; } = new();

    public static GameServerConfig Default => Unlimited;
}
