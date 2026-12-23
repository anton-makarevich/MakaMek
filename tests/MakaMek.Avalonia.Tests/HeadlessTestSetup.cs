using Avalonia;
using Avalonia.Headless;
using MakaMek.Avalonia.Tests;

[assembly: AvaloniaTestApplication(typeof(HeadlessTestSetup))]

namespace MakaMek.Avalonia.Tests;

public static class HeadlessTestSetup
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<TestApp>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
