using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Presentation.Models.Presentation;

/// <summary>
/// Unit lookups shared by the presentation layer. A command names units by id, so the UI resolves
/// them against the game instead of repeating the players/units traversal at every call site.
/// </summary>
public static class GameUnitLookupExtensions
{
    extension(IClientGame game)
    {
        /// <summary>
        /// Every unit owned by a player, resolved once for callers that look up more than one unit.
        /// </summary>
        public IReadOnlyList<IUnit> GetAllUnits() =>
            game.Players.SelectMany(player => player.Units).ToList();

        /// <summary>
        /// The unit with the given id, or null when no player owns it.
        /// </summary>
        public IUnit? FindUnit(Guid id) =>
            game.Players.SelectMany(player => player.Units).FirstOrDefault(unit => unit.Id == id);
    }
}
