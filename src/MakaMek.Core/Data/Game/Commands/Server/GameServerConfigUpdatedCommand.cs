using Sanet.Localization;
using Sanet.MakaMek.Core.Models.Game;

namespace Sanet.MakaMek.Core.Data.Game.Commands.Server;

/// <summary>
/// Command sent from server to clients with the current server configuration.
/// </summary>
public record struct GameServerConfigUpdatedCommand : IGameCommand
{
    public required GameServerConfig Config { get; init; }
    public required Guid GameOriginId { get; set; }
    public DateTime Timestamp { get; set; }

    public string Render(ILocalizationService localizationService, IGame game) =>
        localizationService.GetString("Command_GameServerConfigUpdated");
}
