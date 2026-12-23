using Avalonia;
using Avalonia.Headless;
using MakaMek.Avalonia.AppTests;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Desktop.DependencyInjection;
using Sanet.MVVM.DI.Avalonia.Extensions;

// PerAssembly matters here, and is not cosmetic. The default isolates the Avalonia runtime per
// test, but AvaloniaDispatcherService.Scheduler hands out the static AvaloniaScheduler.Instance,
// which binds to whichever dispatcher first used it. With per test isolation, a view model
// subscribing through that scheduler in the second test posts its work to the first test's dead
// dispatcher and receives nothing at all - silently, because an Rx subscription that never
// delivers looks exactly like a game that never published.
[assembly: AvaloniaTestApplication(typeof(AppHarness))]

namespace MakaMek.Avalonia.AppTests;

/// <summary>
/// Boots the real <see cref="App"/> headlessly, with the real desktop service graph.
///
/// This lives in its own test project on purpose. AvaloniaTestApplication is assembly-wide and
/// MakaMek.Avalonia.Tests already claims it for a stub TestApp, and only one headless platform can
/// exist per assembly - so the real application cannot be booted alongside those tests.
///
/// Why bother: every existing view test constructs a view directly (new BattleMapView()), which
/// never exercises navigation, DI, or App startup. A defect that only appears when the assembled
/// application runs - a banner queued in the wrong order, a binding that silently resolves to
/// nothing - is invisible to all of them.
/// </summary>
public static class AppHarness
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseDependencyInjection(services =>
            {
                services.RegisterDesktopServices();
                // The configured unit and terrain sources are remote. Point them at the
                // repository's own packs so units load and tiles get their images locally,
                // with no network.
                services.AddSingleton<IUnitCachingService>(sp =>
                    LocalGameFixture.CreateLocalUnitCachingService(
                        sp.GetRequiredService<ILoggerFactory>()));
                services.AddSingleton<ITerrainAssetService>(sp =>
                    LocalGameFixture.CreateLocalTerrainService(
                        sp.GetRequiredService<ILoggerFactory>()));
            })
            .WithInterFont()
            .UseSkia()
            // Real drawing, so CaptureRenderedFrame returns pixels rather than an empty surface.
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
