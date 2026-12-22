using Avalonia;
using Avalonia.Controls;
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
    public Task TheSegmentStaysBoundedAndInertInItsLocalBox() => Dispatch(() =>
    {
        using var engine = StartEngine();
        using var segment = CreateSegment(false);

        segment.Width.ShouldBe(HexCoordinatesPixelExtensions.HexWidth * 2);
        segment.Height.ShouldBe(HexCoordinatesPixelExtensions.HexHeight * 2);
        Canvas.GetLeft(segment).ShouldBe(0 - HexCoordinatesPixelExtensions.HexWidth * 0.5);
        Canvas.GetTop(segment).ShouldBe(0 - HexCoordinatesPixelExtensions.HexHeight * 0.5);
        segment.IsHitTestVisible.ShouldBeFalse();
        segment.Children.OfType<Control>().ShouldAllBe(child => !child.IsHitTestVisible);
    });

    [Fact]
    public Task ReducedMotionLeavesMovementDotsVisibleAndStationary() => Dispatch(() =>
    {
        using var engine = StartEngine();
        var previous = Presto.Defaults.ReducedMotion;
        Presto.Defaults.ReducedMotion = true;
        try
        {
            using var segment = CreateSegment(false);
            var dots = segment.Children.OfType<DirectionalDotsControl>().Single();
            engine.Advance(30);

            dots.DotsPath.StrokeDashOffset.ShouldBe(0);
            dots.DotsPath.Opacity.ShouldBe(0.8);

            engine.Advance(120);

            dots.DotsPath.StrokeDashOffset.ShouldBe(0);
            dots.DotsPath.Opacity.ShouldBe(0.8);
        }
        finally
        {
            Presto.Defaults.ReducedMotion = previous;
        }
    });

    [Fact]
    public Task StaticSegmentHidesDotsKeepsTheLineAndLeavesThePumpIdle() => Dispatch(() =>
    {
        using var engine = StartEngine();
        using var segment = CreateSegment(false, isAnimated: false);
        var dots = segment.Children.OfType<DirectionalDotsControl>().Single();
        var movementLine = segment.Children.OfType<Path>().First();

        dots.DotsPath.IsVisible.ShouldBeFalse();
        movementLine.IsVisible.ShouldBeTrue();
        engine.IsRunning.ShouldBeFalse();

        engine.Advance(30);

        dots.DotsPath.IsVisible.ShouldBeFalse();
        dots.DotsPath.StrokeDashOffset.ShouldBe(0);
        dots.DotsPath.Opacity.ShouldBe(0.8);
        engine.IsRunning.ShouldBeFalse();
    });

    [Fact]
    public Task TogglingSegmentAnimationDoesNotReplaceItsDots() => Dispatch(() =>
    {
        using var engine = StartEngine();
        using var segment = CreateSegment(false, isAnimated: false);
        var dots = segment.Children.OfType<DirectionalDotsControl>().Single();
        engine.Advance(30);

        segment.SetAnimated(true);

        segment.Children.OfType<DirectionalDotsControl>().Single().ShouldBeSameAs(dots);
        dots.DotsPath.IsVisible.ShouldBeTrue();
        engine.IsRunning.ShouldBeTrue();
        engine.Advance(70);
        dots.DotsPath.StrokeDashOffset.ShouldBeLessThan(0);

        segment.SetAnimated(false);
        dots.DotsPath.IsVisible.ShouldBeFalse();
        dots.DotsPath.StrokeDashOffset.ShouldBe(0);
        engine.AdvanceUntilIdle();
        engine.IsRunning.ShouldBeFalse();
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

    private static PathSegmentControl CreateSegment(bool isTurn, bool isPending = false, bool isAnimated = true)
    {
        var from = new HexPosition(0, 0, HexDirection.Top);
        var to = isTurn
            ? new HexPosition(0, 0, HexDirection.TopRight)
            : new HexPosition(1, 0, HexDirection.Top);
        return new PathSegmentControl(
            new PathSegmentViewModel(new PathSegment(from, to, []), isPending),
            Colors.Red,
            isAnimated);
    }

    private static TestEngine StartEngine()
    {
        PrestoAvalonia.EnsureInitialized();
        if (Presto.Engine.IsRunning)
        {
            var drain = new ManualFrameSource();
            Presto.Engine.FrameSource = drain;
            for (var i = 0; i < 10 && drain.IsRunning; i++)
                drain.Advance(16);
        }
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
        public bool IsRunning => frames.IsRunning;

        public void Advance(int steps)
        {
            for (var i = 0; i < steps; i++)
            {
                frames.Advance(16);
            }
        }

        public void AdvanceUntilIdle()
        {
            for (var i = 0; i < 10 && frames.IsRunning; i++)
            {
                frames.Advance(16);
            }
        }

        public void Dispose()
        {
            AdvanceUntilIdle();
            restore();
        }
    }
}
