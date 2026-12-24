using Sanet.MakaMek.Core.Data.Game.Players;

namespace Sanet.MakaMek.Presentation.ViewModels.Setup;

/// <summary>
/// Lobby player-data defaults owned by the presentation layer.
/// </summary>
public static class PlayerDataExtensions
{
    extension(PlayerData playerData)
    {
        /// <summary>
        /// Returns a copy of the player data with a freshly generated lobby tint.
        /// </summary>
        public PlayerData WithRandomTint() =>
            playerData with { Tint = PlayerTint.Generate() };
    }
}
