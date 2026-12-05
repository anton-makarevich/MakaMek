using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Players;

namespace Sanet.MakaMek.Presentation.Models.Presentation;

/// <summary>
/// Tracks the initiative rolls of a turn. A player who has already rolled opens a re-roll: the server
/// only asks a player to roll twice when they tied the previous round's highest roll, and that tie is
/// the one the re-roll decides. The tracker reports the winner once the round that decides it has
/// been rolled in full, and keeps that winner announced for the rest of the turn.
/// </summary>
public sealed class InitiativeTracker
{
    private readonly Dictionary<Guid, int> _rolls = [];
    private readonly InitiativeOrder _order = new();
    private IReadOnlyList<IPlayer> _roundRollers = [];
    private bool _winnerAnnounced;

    /// <summary>
    /// Records a roll and returns the winner when this roll completes the round that decides it.
    /// Returns null while the round is incomplete, the lead is tied, or the winner was already
    /// announced for this turn.
    /// </summary>
    public InitiativeWinner? Record(IPlayer player, int roll, IReadOnlyList<IPlayer> alivePlayers)
    {
        if (_order.HasPlayerRolledInCurrentRound(player))
        {
            _roundRollers = _order.GetTiedPlayers();
            _order.StartNewRoll();
        }
        else if (!_order.HasPlayer(player))
        {
            _roundRollers = alivePlayers;
        }

        _rolls[player.Id] = roll;
        _order.AddResult(player, roll);

        if (_winnerAnnounced) return null;
        if (!_roundRollers.All(_order.HasPlayerRolledInCurrentRound)) return null;

        var winner = GetWinner();
        if (winner is null) return null;

        _winnerAnnounced = true;
        return new InitiativeWinner(winner, _rolls[winner.Id]);
    }

    /// <summary>
    /// Clears what the initiative phase of a turn collected, which no later turn can contribute to.
    /// </summary>
    public void Reset()
    {
        _rolls.Clear();
        _order.Clear();
        _roundRollers = [];
        _winnerAnnounced = false;
    }

    /// <summary>
    /// The player the server orders first, or null while the lead is still tied. The order settles
    /// the winner of the first round and lets every re-roll break only the tie it was called for, so
    /// a tie left in the round being rolled means another one is still to come.
    /// </summary>
    private IPlayer? GetWinner()
    {
        if (_order.HasTies()) return null;

        var orderedPlayers = _order.GetOrderedPlayers();
        return orderedPlayers.Count > 0 ? orderedPlayers[0] : null;
    }
}
