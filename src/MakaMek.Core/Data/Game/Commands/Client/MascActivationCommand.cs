using System.Globalization;
using Sanet.Localization;
using Sanet.MakaMek.Core.Models.Game;

namespace Sanet.MakaMek.Core.Data.Game.Commands.Client;

/// <summary>
/// Client request to activate a unit's MASC before choosing its movement for the turn.
/// </summary>
public record struct MascActivationCommand : IClientUnitCommand
{
    public required Guid GameOriginId { get; set; }
    public DateTime Timestamp { get; set; }
    public Guid? IdempotencyKey { get; init; }
    public required Guid UnitId { get; init; }
    public required Guid PlayerId { get; init; }

    public string Render(ILocalizationService localizationService, IGame game)
    {
        var command = this;
        var player = game.Players.FirstOrDefault(p => p.Id == command.PlayerId);
        var unit = player?.Units.FirstOrDefault(u => u.Id == command.UnitId);
        if (player == null || unit == null) return string.Empty;

        var template = localizationService.GetString("Command_MascActivation");
        return string.Format(CultureInfo.InvariantCulture, template, player.Name, unit.Model);
    }
}
