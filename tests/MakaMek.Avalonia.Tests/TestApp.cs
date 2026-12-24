using Avalonia;
using Avalonia.Markup.Xaml;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Avalonia.Controls.Extensions;
using Sanet.MakaMek.Avalonia.Controls.Services;
using Sanet.MakaMek.Avalonia.Converters;

namespace MakaMek.Avalonia.Tests;

public class TestApp : Application
{
    private static readonly IAvaloniaResourcesLocator ResourcesLocator = Substitute.For<IAvaloniaResourcesLocator>();
    private static readonly ILocalizationService LocalizationService = Substitute.For<ILocalizationService>();

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        Resources[LocalizeExtension.LocalizationServiceResourceKey] = LocalizationService;
        // Views bind their controls' resources locator from the application resources.
        Resources[nameof(IAvaloniaResourcesLocator)] = ResourcesLocator;
        RegisterConverterResources();
    }

    // XAML views used in headless tests resolve DI-injected converters via StaticResource;
    // register them like the real app does (constructor injection, static lookup order by key).
    private void RegisterConverterResources()
    {
        Resources["HubStatusBackgroundConverter"] = new HubStatusBackgroundConverter(ResourcesLocator);
        Resources["HubStatusTextConverter"] = new HubStatusTextConverter(LocalizationService);
        Resources["ConnectionStatusBackgroundConverter"] = new ConnectionStatusBackgroundConverter(ResourcesLocator);
        Resources["ConnectionStatusTextConverter"] = new ConnectionStatusTextConverter(LocalizationService);
        Resources["UnitStatusTextConverter"] = new UnitStatusTextConverter(LocalizationService);
        Resources["ComponentStatusBackgroundConverter"] = new ComponentStatusBackgroundConverter(ResourcesLocator);
        Resources["SelectedItemToBrushConverter"] = new SelectedItemToBrushConverter(ResourcesLocator);
        Resources["EventTypeToBackgroundConverter"] = new EventTypeToBackgroundConverter(ResourcesLocator);
        Resources["ConsciousnessColorConverter"] = new ConsciousnessColorConverter(ResourcesLocator);
        Resources["ConsciousnessStatusConverter"] = new ConsciousnessStatusConverter(LocalizationService);
        Resources["ModifierToTextConverter"] = new ModifierToTextConverter(LocalizationService);
        Resources["SegmentEventToTextConverter"] = new SegmentEventToTextConverter(LocalizationService);
        Resources["MovementBreakdownConverter"] = new MovementBreakdownConverter(LocalizationService);
        Resources["FirstNonEmptyStringConverter"] = new FirstNonEmptyStringConverter();
        Resources["SquadTileAccessibleNameConverter"] = new SquadTileAccessibleNameConverter();
        Resources["BoolToGridRowSpanConverter"] = new BoolToGridRowSpanConverter();
        Resources["SquadTileActiveConverter"] = new SquadTileActiveConverter();
    }
}
