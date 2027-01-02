using System.Globalization;
using Sanet.Localization;
using Sanet.MakaMek.Core.Models.Game;

namespace Sanet.MakaMek.Core.Data.Game.Commands.Server;

/// <summary>
/// Server result of a MASC activation attempt, published to every client for both success and failure.
/// </summary>
public record struct MascActivationResolvedCommand : IGameCommand
{
    public required Guid GameOriginId { get; set; }
    public DateTime Timestamp { get; set; }
    public required Guid UnitId { get; init; }
    public required int Roll { get; init; }
    public required int ConsecutiveUseTier { get; init; }
    public required int Threshold { get; init; }
    public required bool IsSuccessful { get; init; }
    public required bool WasAutomaticFailure { get; init; }

    public string Render(ILocalizationService localizationService, IGame game)
    {
        var command = this;
        var unit = game.Players
            .SelectMany(p => p.Units)
            .FirstOrDefault(u => u.Id == command.UnitId);
        if (unit == null) return string.Empty;

        if (WasAutomaticFailure)
        {
            var automaticTemplate =
                localizationService.GetString("Command_MascActivationResolved_AutomaticFailure");
            return string.Format(
                CultureInfo.InvariantCulture,
                automaticTemplate,
                unit.Model,
                ConsecutiveUseTier);
        }

        var key = IsSuccessful
            ? "Command_MascActivationResolved_Success"
            : "Command_MascActivationResolved_Failure";
        var template = localizationService.GetString(key);
        return string.Format(
            CultureInfo.InvariantCulture,
            template,
            unit.Model,
            Roll,
            Threshold,
            ConsecutiveUseTier);
    }
}
