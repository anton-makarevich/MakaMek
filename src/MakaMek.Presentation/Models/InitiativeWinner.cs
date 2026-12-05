using Sanet.MakaMek.Core.Models.Game.Players;

namespace Sanet.MakaMek.Presentation.Models;

/// <summary>
/// The player who won initiative and the roll that decided the round.
/// </summary>
public sealed record InitiativeWinner(IPlayer Player, int Roll);
