using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Sanet.Localization;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Presentation.Models;

namespace Sanet.MakaMek.Avalonia.Converters;

/// <summary>
/// Converts a unit status flags value to localized readable text.
/// </summary>
public class UnitStatusTextConverter : IValueConverter
{
    private readonly ILocalizationService _localizationService;

    public UnitStatusTextConverter(ILocalizationService localizationService)
    {
        _localizationService = localizationService;
    }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is UnitStatus status)
            return status.ToLocalizedString(_localizationService);

        return _localizationService.GetString("UnitStatus_None");
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
