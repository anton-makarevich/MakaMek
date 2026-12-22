using System.Reactive.Concurrency;
using Android.App;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Services;
using Sanet.MakaMek.Core.Services.Logging.Factories;
using Sanet.MVVM.ExternalNavigation.Android.Extensions;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Services;

namespace Sanet.MakaMek.Avalonia.Android.DependencyInjection;

public static class AndroidServices
{
    public static void RegisterAndroidServices(this IServiceCollection services)
    {
        services.AddLogging(builder =>
        {
            builder.SetMinimumLevel(
#if DEBUG
                LogLevel.Debug
#else
                LogLevel.Information
#endif
                );
        });
        // Register the dummy network host service for Android
        services.AddSingleton<INetworkHostService, DummyNetworkHostService>();

        // Keep an active online hosting session alive while the app is backgrounded
        services.AddSingleton<IHostingSessionLifetime>(sp =>
            new AndroidHostingSessionLifetime(
                Application.Context,
                sp.GetRequiredService<ILogger<AndroidHostingSessionLifetime>>(),
                () => sp.GetRequiredService<IGameManager>().StopHosting(),
                () => MainActivity.Current));

        // Register console-based command logger for Android platform
        services.AddSingleton<ICommandLoggerFactory, ConsoleCommandLoggerFactory>();

        // Register file system caching service for an Android platform
        services.AddSingleton<IFileCachingService, FileSystemCachingService>();

        // Register external navigation service for an Android platform
        services.AddAndroidExternalNavigation();

        // Register TaskPoolScheduler for Android (multi-threaded)
        services.AddSingleton<IScheduler>(TaskPoolScheduler.Default);
    }
}
