using Avalonia;
using Avalonia.Headless;
using Sanet.MakaMek.Avalonia.Controls;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Controls;

public class SegmentedProgressBarTests
{
    [Fact]
    public Task Measure_WithUnboundedWidth_UsesNaturalSize() => Dispatch(() =>
    {
        var bar = new SegmentedProgressBar();

        bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        bar.DesiredSize.Width.ShouldBe(100);
        bar.DesiredSize.Height.ShouldBe(4);
    });

    [Fact]
    public Task Measure_WithNarrowAvailableWidth_ClampsToAvailableWidth() => Dispatch(() =>
    {
        var bar = new SegmentedProgressBar();

        bar.Measure(new Size(40, double.PositiveInfinity));

        bar.DesiredSize.Width.ShouldBe(40);
        bar.DesiredSize.Height.ShouldBe(4);
    });

    private static Task Dispatch(Action action) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SegmentedProgressBarTests).Assembly)
            .Dispatch(action, CancellationToken.None);
}
