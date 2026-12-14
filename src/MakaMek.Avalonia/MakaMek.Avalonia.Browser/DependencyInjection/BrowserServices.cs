using System.Net.Http;
using System.Reactive.Concurrency;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Core.Services.Logging.Factories;
using Sanet.MVVM.ExternalNavigation.Browser.Extensions;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Services;
using Sanet.MakaMek.Services.Avalonia.Browser.Services;

namespace Sanet.MakaMek.Avalonia.Browser.DependencyInjection;

public static class BrowserServices
{
    public static void RegisterBrowserServices(this IServiceCollection services)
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
        // Register the dummy network host service for Browser (WASM)
        services.AddSingleton<INetworkHostService, DummyNetworkHostService>();

        // Register console-based command logger for WASM platform
        services.AddSingleton<ICommandLoggerFactory, ConsoleCommandLoggerFactory>();

        // Register browser caching service for WASM platform
        services.AddSingleton<IFileCachingService, BrowserCachingService>();

        // Remote asset providers inherit their request headers from this client. The browser owns
        // the User-Agent header, and a script-set value is not CORS-safelisted (Firefox/Safari
        // send it, Chromium drops it), so it would turn every asset GET into an OPTIONS preflight
        // that the data bucket rejects with 403 — see issue #1956.
        services.AddSingleton(_ => new HttpClient());

        // Register external navigation service for browser platform
        services.AddBrowserExternalNavigation();

        // Register CurrentThreadScheduler for WASM (single-threaded)
        services.AddSingleton<IScheduler>(CurrentThreadScheduler.Instance);
    }
}
