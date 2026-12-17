using Sanet.MakaMek.Core.Data.Game;

namespace Sanet.MakaMek.Core.Models.Game;

public static class ServerGameExtensions
{
    extension(ServerGame game)
    {
        /// <summary>
        /// Updates the host-owned server configuration while the lobby is still empty.
        /// </summary>
        public bool TryUpdateServerConfig(GameServerConfig config)
        {
            lock (game.PlayerRosterLock)
            {
                if (game.Players.Count > 0) return false;

                game.SetServerConfig(config);
                game.CommandPublisher.PublishCommand(game.CreateGameServerConfigUpdatedCommand(config));
                return true;
            }
        }
    }
}
