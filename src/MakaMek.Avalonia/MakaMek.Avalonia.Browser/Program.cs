using System.Globalization;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;
using MonacoLabs.Presto;
using Sanet.MakaMek.Avalonia.Browser.DependencyInjection;
using Sanet.MVVM.DI.Avalonia.Extensions;

[assembly: SupportedOSPlatform("browser")]

namespace Sanet.MakaMek.Avalonia.Browser;

internal sealed partial class Program
{
    private static Task Main(string[] args)
    {
        App.BootViewportWidth = ReadViewportWidth(args);

        return BuildAvaloniaApp()
            .WithInterFont()
            .UseDependencyInjection(services=>services.RegisterBrowserServices())
            .StartBrowserAppAsync("out");
    }

    /// <summary>
    /// <c>main.js</c> passes the page URL as the first argument and the viewport width as the
    /// second. Returns 0 when the width is absent or malformed so the Wide views are kept.
    /// </summary>
    private static double ReadViewportWidth(string[] args)
    {
        return args.Length > 1
               && double.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var width)
            ? width
            : 0;
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePresto();
}
