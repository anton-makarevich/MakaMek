using Sanet.Localization;
using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Presentation.Models;

/// <summary>
/// Maps each status flag returned by the domain to its localization key without deciding the status itself.
/// </summary>
public static class UnitStatusLocalizationExtensions
{
    extension(UnitStatus status)
    {
        public string ToLocalizedString(ILocalizationService localizationService)
        {
            ArgumentNullException.ThrowIfNull(localizationService);

            var labels = Enum.GetValues<UnitStatus>()
                .Where(flag => flag != UnitStatus.None && status.HasFlag(flag))
                .Select(flag => localizationService.GetString($"UnitStatus_{flag}"))
                .ToList();

            return labels.Count == 0
                ? localizationService.GetString("UnitStatus_None")
                : string.Join(", ", labels);
        }
    }
}
