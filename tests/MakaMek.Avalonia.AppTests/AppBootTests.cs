using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Sanet.MakaMek.Avalonia;
using Sanet.MakaMek.Avalonia.Views;
using Sanet.MakaMek.Services;
using Shouldly;

namespace MakaMek.Avalonia.AppTests;

/// <summary>First question: does the assembled application start at all headlessly?</summary>
public class AppBootTests
{
    [Fact]
    public Task App_Boots_AndBuildsItsServiceProvider() => HarnessSession.Run(() =>
    {
        var app = Application.Current as App;
        app.ShouldNotBeNull("the headless platform should have started the real App");
        app.ServiceProvider.ShouldNotBeNull("OnFrameworkInitializationCompleted builds the graph");
    });

    [Fact]
    public Task App_RegistersABitmapCompatibleImageService() => HarnessSession.Run(() =>
    {
        var app = Application.Current as App;
        app.ShouldNotBeNull("the headless platform should have started the real App");
        var services = app.ServiceProvider;
        services.ShouldNotBeNull("OnFrameworkInitializationCompleted builds the graph");

        // The unit card controls hold only the IImageService<Bitmap> cast, so the registration
        // must be bitmap-compatible or the first card would fail instead of the boot.
        services.GetRequiredService<IImageService>().ShouldBeAssignableTo<IImageService<Bitmap>>();
    });

    [Fact]
    public Task MainWindow_Shows_AndRenders() => HarnessSession.Run(() =>
    {
        var window = new MainWindow();
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();

        using var frame = window.CaptureRenderedFrame();
        frame.ShouldNotBeNull("a real window with real drawing should produce a frame");

        // "Not null" is not evidence of rendering: the headless no-op backend also returns a
        // surface, just an empty one. Assert the pixels actually vary, which is what distinguishes
        // a drawn frame from a blank one.
        DistinctPixelCount(frame).ShouldBeGreaterThan(1,
            "a blank frame means UseHeadlessDrawing was left on and nothing was really drawn");
    });


    /// <summary>How many distinct pixel values a captured frame contains.</summary>
    private static int DistinctPixelCount(WriteableBitmap frame)
    {
        using var buffer = frame.Lock();
        var pixels = new byte[buffer.RowBytes * buffer.Size.Height];
        Marshal.Copy(buffer.Address, pixels, 0, pixels.Length);
        var seen = new HashSet<uint>();
        for (var i = 0; i + 3 < pixels.Length; i += 4)
            seen.Add(BitConverter.ToUInt32(pixels, i));
        return seen.Count;
    }


}
