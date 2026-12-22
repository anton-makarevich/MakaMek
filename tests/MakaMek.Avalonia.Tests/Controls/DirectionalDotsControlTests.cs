using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using MonacoLabs.Presto;
using Sanet.MakaMek.Avalonia.Controls;
using Shouldly;
using Path = Avalonia.Controls.Shapes.Path;

namespace MakaMek.Avalonia.Tests.Controls;

public class DirectionalDotsControlTests
{
    [Fact]
    public Task TheDotsReuseTheGeometryAndBrushAndAreInert() => Dispatch(() =>
    {
        using var engine = StartEngine();
        var geometry = new LineGeometry { StartPoint = new(0, 0), EndPoint = new(100, 0) };
        var brush = Brushes.Red;
        using var dots = new DirectionalDotsControl(geometry, brush, isAnimated: true);

        dots.DotsPath.Data.ShouldBeSameAs(geometry);
        dots.DotsPath.Stroke.ShouldBeSameAs(brush);
        var dashArray = dots.DotsPath.StrokeDashArray!;
        dashArray.Count.ShouldBe(2);
        dashArray[0].ShouldBe(DirectionalDotsMotion.DotLength);
        dashArray[1].ShouldBe(DirectionalDotsMotion.DotGap);
        dots.DotsPath.StrokeLineCap.ShouldBe(PenLineCap.Round);
        dots.DotsPath.StrokeThickness.ShouldBe(DirectionalDotsMotion.DotRadius * 2);
        dots.IsHitTestVisible.ShouldBeFalse();
        dots.DotsPath.IsHitTestVisible.ShouldBeFalse();
        dots.DotsPath.RenderTransform.ShouldBeNull();
        dots.DotsPath.IsVisible.ShouldBeTrue();
    });

    [Fact]
    public Task StaticConstructionHidesDotsAndLeavesThePumpIdle() => Dispatch(() =>
    {
        using var engine = StartEngine();
        using var dots = new DirectionalDotsControl(
            new LineGeometry { StartPoint = new(0, 0), EndPoint = new(100, 0) },
            Brushes.Red,
            isAnimated: false,
            opacityMultiplier: 0.45);

        dots.DotsPath.IsVisible.ShouldBeFalse();
        dots.DotsPath.StrokeDashOffset.ShouldBe(0);
        dots.DotsPath.Opacity.ShouldBe(0.45);
        engine.IsRunning.ShouldBeFalse();

        engine.Advance(30);

        dots.DotsPath.IsVisible.ShouldBeFalse();
        dots.DotsPath.StrokeDashOffset.ShouldBe(0);
        dots.DotsPath.Opacity.ShouldBe(0.45);
        engine.IsRunning.ShouldBeFalse();
    });

    [Fact]
    public Task TravelAndPulseChangeIndependently() => Dispatch(() =>
    {
        using var engine = StartEngine();
        using var dots = new DirectionalDotsControl(
            new LineGeometry { StartPoint = new(0, 0), EndPoint = new(100, 0) },
            Brushes.Red,
            isAnimated: true,
            opacityMultiplier: 0.8);

        engine.IsRunning.ShouldBeTrue();
        engine.Advance(70);
        var firstOffset = dots.DotsPath.StrokeDashOffset;
        var firstOpacity = dots.DotsPath.Opacity;
        engine.Advance(10);
        var secondOffset = dots.DotsPath.StrokeDashOffset;
        var secondOpacity = dots.DotsPath.Opacity;

        firstOffset.ShouldBeLessThan(0, "negative dash travel advances dots toward the geometry end");
        var dashPeriod = DirectionalDotsMotion.DotLength + DirectionalDotsMotion.DotGap;
        var forwardTravel = (firstOffset - secondOffset + dashPeriod) % dashPeriod;
        forwardTravel.ShouldBeGreaterThan(0);
        forwardTravel.ShouldBeLessThan(dashPeriod / 2, "dots should advance toward the geometry end, not wrap backward");
        secondOpacity.ShouldNotBe(firstOpacity);
        secondOpacity.ShouldBeInRange(0.8 * 0.35, 0.8);
    });

    [Fact]
    public Task TravelDelayShiftsTheStartWithoutChangingTheDashPattern() => Dispatch(() =>
    {
        using var engine = StartEngine();
        var path = new Path
        {
            Data = new LineGeometry { StartPoint = new(0, 0), EndPoint = new(100, 0) },
            Stroke = Brushes.Red,
            StrokeThickness = DirectionalDotsMotion.DotRadius * 2,
            StrokeDashArray = [DirectionalDotsMotion.DotLength, DirectionalDotsMotion.DotGap],
            StrokeLineCap = PenLineCap.Round
        };
        var scope = PrestoAvalonia.CreateScope(path);
        scope.Execute(_ => path.Animate(DirectionalDotsMotion.CreateTravel(400)));

        engine.Advance(10);
        path.StrokeDashOffset.ShouldBe(0);
        engine.Advance(20);

        path.StrokeDashOffset.ShouldBeLessThan(0);
        path.StrokeDashArray![0].ShouldBe(DirectionalDotsMotion.DotLength);
        path.StrokeDashArray[1].ShouldBe(DirectionalDotsMotion.DotGap);
        scope.Revert();
    });

    [Fact]
    public Task ReducedMotionLeavesStaticVisibleDots() => Dispatch(() =>
    {
        using var engine = StartEngine();
        var previous = Presto.Defaults.ReducedMotion;
        Presto.Defaults.ReducedMotion = true;
        try
        {
            using var dots = new DirectionalDotsControl(
                new LineGeometry { StartPoint = new(0, 0), EndPoint = new(100, 0) },
                Brushes.Red,
                isAnimated: true,
                opacityMultiplier: 0.45);
            engine.Advance(30);

            dots.DotsPath.IsVisible.ShouldBeTrue();
            dots.DotsPath.StrokeDashOffset.ShouldBe(0);
            dots.DotsPath.Opacity.ShouldBe(0.45);
            engine.IsRunning.ShouldBeFalse();

            engine.Advance(120);

            dots.DotsPath.StrokeDashOffset.ShouldBe(0);
            dots.DotsPath.Opacity.ShouldBe(0.45);
        }
        finally
        {
            Presto.Defaults.ReducedMotion = previous;
        }
    });

    [Fact]
    public Task DisposeRevertsAndStopsBothAnimations() => Dispatch(() =>
    {
        using var engine = StartEngine();
        var dots = new DirectionalDotsControl(
            new LineGeometry { StartPoint = new(0, 0), EndPoint = new(100, 0) },
            Brushes.Red,
            isAnimated: true,
            opacityMultiplier: 0.8);
        engine.Advance(30);

        dots.Dispose();

        dots.DotsPath.IsVisible.ShouldBeFalse();
        dots.DotsPath.StrokeDashOffset.ShouldBe(0);
        dots.DotsPath.Opacity.ShouldBe(0.8);
        engine.AdvanceUntilIdle();
        engine.IsRunning.ShouldBeFalse();
        engine.Advance(120);
        dots.DotsPath.StrokeDashOffset.ShouldBe(0);
        dots.DotsPath.Opacity.ShouldBe(0.8);
    });

    [Fact]
    public Task DisposeIsIdempotent() => Dispatch(() =>
    {
        using var engine = StartEngine();
        var dots = new DirectionalDotsControl(
            new LineGeometry { StartPoint = new(0, 0), EndPoint = new(100, 0) },
            Brushes.Red,
            isAnimated: true);
        engine.Advance(1);

        dots.Dispose();
        dots.SetAnimated(true);

        Should.NotThrow(dots.Dispose);
        dots.DotsPath.IsVisible.ShouldBeFalse();
        engine.Advance(30);
        dots.DotsPath.StrokeDashOffset.ShouldBe(0);
        engine.IsRunning.ShouldBeFalse();
    });

    [Fact]
    public Task DisablingDotsHidesThemRestoresBaseValuesAndStopsThePump() => Dispatch(() =>
    {
        using var engine = StartEngine();
        using var dots = new DirectionalDotsControl(
            new LineGeometry { StartPoint = new(0, 0), EndPoint = new(100, 0) },
            Brushes.Red,
            isAnimated: true,
            opacityMultiplier: 0.8);
        engine.Advance(70);
        dots.DotsPath.StrokeDashOffset.ShouldNotBe(0);

        dots.SetAnimated(false);

        dots.DotsPath.IsVisible.ShouldBeFalse();
        dots.DotsPath.StrokeDashOffset.ShouldBe(0);
        dots.DotsPath.Opacity.ShouldBe(0.8);
        engine.AdvanceUntilIdle();
        engine.IsRunning.ShouldBeFalse();

        engine.Advance(30);
        dots.DotsPath.StrokeDashOffset.ShouldBe(0);
        dots.DotsPath.Opacity.ShouldBe(0.8);
        engine.IsRunning.ShouldBeFalse();
    });

    [Fact]
    public Task RepeatedEnablePreservesProgress() => Dispatch(() =>
    {
        using var engine = StartEngine();
        using var dots = new DirectionalDotsControl(
            new LineGeometry { StartPoint = new(0, 0), EndPoint = new(100, 0) },
            Brushes.Red,
            isAnimated: true,
            opacityMultiplier: 0.8);
        engine.Advance(70);
        var offset = dots.DotsPath.StrokeDashOffset;

        dots.SetAnimated(true);

        dots.DotsPath.StrokeDashOffset.ShouldBe(offset);
        engine.IsRunning.ShouldBeTrue();
        engine.Advance(1);
        var nextOffset = dots.DotsPath.StrokeDashOffset;
        var dashPeriod = DirectionalDotsMotion.DotLength + DirectionalDotsMotion.DotGap;
        var forwardTravel = (offset - nextOffset + dashPeriod) % dashPeriod;
        forwardTravel.ShouldBeGreaterThan(0);
        forwardTravel.ShouldBeLessThan(dashPeriod / 2);
    });

    [Fact]
    public Task ReenablingAfterDisableStartsTheAnimationAgain() => Dispatch(() =>
    {
        using var engine = StartEngine();
        using var dots = new DirectionalDotsControl(
            new LineGeometry { StartPoint = new(0, 0), EndPoint = new(100, 0) },
            Brushes.Red,
            isAnimated: true,
            opacityMultiplier: 0.8);
        engine.Advance(30);
        dots.SetAnimated(false);
        engine.AdvanceUntilIdle();
        engine.IsRunning.ShouldBeFalse();

        dots.SetAnimated(true);

        dots.DotsPath.IsVisible.ShouldBeTrue();
        engine.IsRunning.ShouldBeTrue();
        engine.Advance(70);
        dots.DotsPath.StrokeDashOffset.ShouldBeLessThan(0);
    });

    [Fact]
    public Task ReenabledDotsStillRevertWhenDetached() => Dispatch(() =>
    {
        using var engine = StartEngine();
        var dots = new DirectionalDotsControl(
            new LineGeometry { StartPoint = new(0, 0), EndPoint = new(100, 0) },
            Brushes.Red,
            isAnimated: true,
            opacityMultiplier: 0.8);
        var window = new Window { Content = dots };
        try
        {
            window.Show();
            engine.Advance(10);
            dots.SetAnimated(false);
            dots.SetAnimated(true);
            engine.Advance(10);
            engine.IsRunning.ShouldBeTrue();

            window.Content = null;
            engine.AdvanceUntilIdle();

            engine.IsRunning.ShouldBeFalse();
            dots.DotsPath.StrokeDashOffset.ShouldBe(0);
            dots.DotsPath.Opacity.ShouldBe(0.8);
        }
        finally
        {
            window.Close();
            dots.Dispose();
        }
    });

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
            typeof(DirectionalDotsControlTests).Assembly);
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
