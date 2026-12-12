using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Media;
using MonacoLabs.Presto;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Shouldly;
using Path = Avalonia.Controls.Shapes.Path;
using PathSegment = Sanet.MakaMek.Map.Models.PathSegment;

namespace MakaMek.Avalonia.Tests.Controls;

public class PathSegmentControlTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task EverySegmentHasOneDotsOverlaySharingItsGeometry(bool isTurn) => Dispatch(() =>
    {
        using var engine = StartEngine();
        using var segment = CreateSegment(isTurn);

        var dots = segment.Children.OfType<DirectionalDotsControl>().Single();
        var movementLine = segment.Children.OfType<Path>().First();

        dots.DotsPath.Data.ShouldBeSameAs(movementLine.Data);
        dots.DotsPath.Stroke.ShouldBeSameAs(movementLine.Stroke);
    });

    [Theory]
    [InlineData(false, 0.8)]
    [InlineData(true, 0.45)]
    public Task TheDotsRetainTheSegmentsOpacityTreatment(bool isPending, double expectedOpacity) => Dispatch(() =>
    {
        using var engine = StartEngine();
        var previous = Presto.Defaults.ReducedMotion;
        Presto.Defaults.ReducedMotion = true;
        try
        {
            using var segment = CreateSegment(false, isPending);
            var dots = segment.Children.OfType<DirectionalDotsControl>().Single();
            var movementLine = segment.Children.OfType<Path>().First();
            engine.Advance(30);

            dots.DotsPath.Opacity.ShouldBe(expectedOpacity);
            movementLine.Opacity.ShouldBe(expectedOpacity);
        }
        finally
        {
            Presto.Defaults.ReducedMotion = previous;
        }
    });

    [Fact]
    public Task DisposingTheSegmentStopsItsDotsAnimation() => Dispatch(() =>
    {
        using var engine = StartEngine();
        var segment = CreateSegment(false);
        var dots = segment.Children.OfType<DirectionalDotsControl>().Single();
        engine.Advance(30);

        segment.Dispose();

        dots.DotsPath.StrokeDashOffset.ShouldBe(0);
        dots.DotsPath.Opacity.ShouldBe(0.8);
        engine.Advance(120);
        dots.DotsPath.StrokeDashOffset.ShouldBe(0);
        dots.DotsPath.Opacity.ShouldBe(0.8);
    });

    private static PathSegmentControl CreateSegment(bool isTurn, bool isPending = false)
    {
        var from = new HexPosition(0, 0, HexDirection.Top);
        var to = isTurn
            ? new HexPosition(0, 0, HexDirection.TopRight)
            : new HexPosition(1, 0, HexDirection.Top);
        return new PathSegmentControl(
            new PathSegmentViewModel(new PathSegment(from, to, []), isPending),
            Colors.Red);
    }

    private static TestEngine StartEngine()
    {
        PrestoAvalonia.EnsureInitialized();
        var frames = new ManualFrameSource();
        var previous = Presto.Engine.FrameSource;
        Presto.Engine.FrameSource = frames;
        return new TestEngine(frames, () => Presto.Engine.FrameSource = previous);
    }

    private static Task Dispatch(Action action)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(
            typeof(PathSegmentControlTests).Assembly);
        return session.Dispatch(action, CancellationToken.None);
    }

    private sealed class TestEngine(ManualFrameSource frames, Action restore) : IDisposable
    {
        public void Advance(int steps)
        {
            for (var i = 0; i < steps; i++)
            {
                frames.Advance(16);
            }
        }

        public void Dispose() => restore();
    }
}
