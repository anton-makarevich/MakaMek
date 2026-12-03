using System;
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
    private const string ViewportWidthArgumentPrefix = "--viewport-width=";

    private static Task Main(string[] args)
    {
        App.BootViewportWidth = ReadViewportWidth(args);

        return BuildAvaloniaApp()
            .WithInterFont()
            .UseDependencyInjection(services=>services.RegisterBrowserServices())
            .StartBrowserAppAsync("out");
    }

    /// <summary>
    /// <c>main.js</c> passes the page URL as the first argument and a
    /// <c>--viewport-width=&lt;css-pixels&gt;</c> argument alongside it. Returns 0 when the width
    /// is absent or malformed so the Wide views are kept.
    /// </summary>
    private static double ReadViewportWidth(string[] args)
    {
        foreach (var argument in args)
        {
            if (argument.StartsWith(ViewportWidthArgumentPrefix, StringComparison.Ordinal)
                && double.TryParse(
                    argument.AsSpan(ViewportWidthArgumentPrefix.Length),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out var width))
            {
                return width;
            }
        }

        return 0;
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePresto();
}
