using Avalonia;
using Avalonia.Headless;
using MakaMek.Avalonia.Benchmarks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Assets.ResourceProviders;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Assets.Services.PackageReaders;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Desktop.DependencyInjection;
using Sanet.MVVM.DI.Avalonia.Extensions;

[assembly: AvaloniaTestApplication(typeof(BenchmarkAvaloniaApp))]

namespace MakaMek.Avalonia.Benchmarks;

/// <summary>
/// Boots the real application headlessly, exactly like <c>MakaMek.Avalonia.AppTests</c>. Benchmarks
/// that touch Avalonia controls run through this app so they measure the same service graph,
/// control templates and rendering setup as the application.
/// </summary>
public static class BenchmarkAvaloniaApp
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseDependencyInjection(services =>
            {
                services.RegisterDesktopServices();
                services.AddSingleton<IUnitCachingService>(sp =>
                    new UnitCachingService(
                        [new LocalFolderResourceStreamProvider(
                            FolderAbove(Path.Combine("data", "units", "mechs")), "mmux", "bundled-units")],
                        sp.GetRequiredService<ILoggerFactory>(),
                        new MmuxUnitPackageReader()));
                services.AddSingleton<ITerrainAssetService>(sp =>
                    new TerrainCachingService(
                        [new LocalFolderResourceStreamProvider(
                            FolderAbove(Path.Combine("data", "hexes", "biomes")), "mmtx", "bundled-hexes")],
                        sp.GetRequiredService<ILoggerFactory>(),
                        null,
                        new TerrainImageResolver(),
                        new TerrainPackageLoader(new MmtxTerrainPackageReader())));
            })
            .WithInterFont()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    private static string FolderAbove(string relative)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, relative);
            if (Directory.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException($"{relative} not found above {AppContext.BaseDirectory}");
    }
}
