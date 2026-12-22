using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using MonacoLabs.Presto;
using NSubstitute;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Ballistic;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Energy;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons.Missile;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using PathSegment = Sanet.MakaMek.Map.Models.PathSegment;
using Shouldly;
using Path = Avalonia.Controls.Shapes.Path;

namespace MakaMek.Avalonia.Tests.Controls;

public class WeaponAttackIndicatorControlTests
{
    [Fact]
    public void HasDrawableLength_IsFalseForCoLocatedEndpoints()
    {
        var point = new Point(10, 10);

        WeaponAttackIndicatorControl.HasDrawableLength(point, point).ShouldBeFalse();
        WeaponAttackIndicatorControl.HasDrawableLength(point, new Point(20, 10)).ShouldBeTrue();
    }

    [Fact]
    public Task LocalGeometryMapsBackToAttackerAndTargetCentres() => Dispatch(() =>
    {
        using var engine = StartEngine();
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(2, 1);
        using var control = CreateControl(from: from, to: to);

        var geometry = DotsGeometryOf(control);
        var origin = PlacementOf(control);

        (origin + geometry.StartPoint).ShouldBe(HexCenter(from));
        (origin + geometry.EndPoint).ShouldBe(HexCenter(to));
    });

    [Fact]
    public Task StaticLineAndDotsShareIdenticalOffsetLocalGeometry() => Dispatch(() =>
    {
        using var engine = StartEngine();
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(2, 1);
        const int lineOffset = 12;
        using var control = CreateControl(from: from, to: to, lineOffset: lineOffset);

        var line = control.LinePath.ShouldNotBeNull();
        var geometry = DotsGeometryOf(control);
        var (expectedFrom, expectedTo) = OffsetEndpoints(HexCenter(from), HexCenter(to), lineOffset);
        var origin = PlacementOf(control);

        line.Data.ShouldBeSameAs(geometry);
        (origin + geometry.StartPoint).ShouldBe(expectedFrom);
        (origin + geometry.EndPoint).ShouldBe(expectedTo);
    });

    [Fact]
    public Task BoundsAndPlacementCoverTheLineAndArrowhead() => Dispatch(() =>
    {
        using var engine = StartEngine();
        var from = new HexCoordinates(3, 5);
        var to = new HexCoordinates(8, 2);
        const int lineOffset = 12;
        using var control = CreateControl(from: from, to: to, lineOffset: lineOffset);

        control.Width.ShouldBeGreaterThan(0);
        control.Height.ShouldBeGreaterThan(0);
        double.IsFinite(control.Width).ShouldBeTrue();
        double.IsFinite(control.Height).ShouldBeTrue();
        var origin = PlacementOf(control);
        double.IsFinite(origin.X).ShouldBeTrue();
        double.IsFinite(origin.Y).ShouldBeTrue();

        var localBounds = new Rect(0, 0, control.Width, control.Height);
        localBounds.Contains(control.LinePath.ShouldNotBeNull().Data!.Bounds).ShouldBeTrue(
            "the line geometry stays inside the bounded control");
        localBounds.Contains(control.ArrowPath.ShouldNotBeNull().Data!.Bounds).ShouldBeTrue(
            "the cached arrowhead stays inside the bounded control");

        var expectedHalf = control.LinePath!.Data.ShouldBeOfType<LineGeometry>();
        var boardStart = origin + expectedHalf.StartPoint;
        var boardEnd = origin + expectedHalf.EndPoint;
        var (expectedFrom, expectedTo) = OffsetEndpoints(HexCenter(from), HexCenter(to), lineOffset);
        boardStart.X.ShouldBe(expectedFrom.X, 3);
        boardStart.Y.ShouldBe(expectedFrom.Y, 3);
        boardEnd.X.ShouldBe(expectedTo.X, 3);
        boardEnd.Y.ShouldBe(expectedTo.Y, 3);
    });

    [Fact]
    public Task ArrowheadGeometryIsCachedAndRootAndChildrenAreInert() => Dispatch(() =>
    {
        using var engine = StartEngine();
        using var control = CreateControl();
        var arrowGeometry = control.ArrowGeometry.ShouldNotBeNull();
        var arrowPath = control.ArrowPath.ShouldNotBeNull();
        var linePath = control.LinePath.ShouldNotBeNull();
        var dots = control.Children.OfType<DirectionalDotsControl>().Single();

        control.Measure(new Size(control.Width, control.Height));
        control.Arrange(new Rect(0, 0, control.Width, control.Height));

        control.ArrowGeometry.ShouldBeSameAs(arrowGeometry);
        arrowPath.Data.ShouldBeSameAs(arrowGeometry);
        control.IsHitTestVisible.ShouldBeFalse();
        linePath.IsHitTestVisible.ShouldBeFalse();
        arrowPath.IsHitTestVisible.ShouldBeFalse();
        dots.IsHitTestVisible.ShouldBeFalse();
        dots.DotsPath.IsHitTestVisible.ShouldBeFalse();
    });

    [Fact]
    public Task ShowsComparesEveryRenderingField() => Dispatch(() =>
    {
        using var engine = StartEngine();
        var viewModel = CreateViewModel();
        using var control = new WeaponAttackIndicatorControl(viewModel);

        control.Shows(viewModel with { }).ShouldBeTrue();
        control.Shows(viewModel with { LineOffset = viewModel.LineOffset + 5 }).ShouldBeFalse();
        control.Shows(viewModel with { AttackerTint = "#00FF00" }).ShouldBeFalse();
        control.Shows(viewModel with { To = new HexCoordinates(4, 4) }).ShouldBeFalse();
        control.Shows(viewModel with { Weapon = CreateWeapon(WeaponType.Ballistic) }).ShouldBeFalse();
    });

    [Fact]
    public Task CoLocatedEndpointsDrawNeitherLineNorDotsAndDoNotThrow() => Dispatch(() =>
    {
        using var engine = StartEngine();
        using var control = CreateControl(from: new HexCoordinates(1, 1), to: new HexCoordinates(1, 1), lineOffset: 5);
        var context = Substitute.For<DrawingContext>();

        Should.NotThrow(() => control.Render(context));

        control.LinePath.ShouldBeNull();
        control.ArrowPath.ShouldBeNull();
        control.Children.OfType<DirectionalDotsControl>().ShouldBeEmpty();
    });

    [Theory]
    [InlineData(WeaponType.Energy)]
    [InlineData(WeaponType.Missile)]
    [InlineData(WeaponType.Ballistic)]
    public Task WeaponSpecificLineDashStylesRemainUnchanged(WeaponType weaponType) => Dispatch(() =>
    {
        using var engine = StartEngine();
        using var control = CreateControl(weapon: CreateWeapon(weaponType));

        var line = control.LinePath.ShouldNotBeNull();
        var expectedDashes = ExpectedDashStyle(weaponType)?.Dashes;
        if (expectedDashes is null)
        {
            line.StrokeDashArray.ShouldBeNull();
        }
        else
        {
            var dashArray = line.StrokeDashArray.ShouldNotBeNull();
            dashArray.ToList().ShouldBe(expectedDashes.ToList());
        }
    });

    [Fact]
    public Task DisposingTheIndicatorStopsItsDotsAnimation() => Dispatch(() =>
    {
        using var engine = StartEngine();
        var control = CreateControl();
        var dots = control.Children.OfType<DirectionalDotsControl>().Single();
        engine.Advance(30);

        control.Dispose();

        dots.DotsPath.StrokeDashOffset.ShouldBe(0);
        dots.DotsPath.Opacity.ShouldBe(1);
        engine.Advance(120);
        dots.DotsPath.StrokeDashOffset.ShouldBe(0);
        dots.DotsPath.Opacity.ShouldBe(1);
    });

    [Fact]
    public Task WeaponDotsStillAnimateIndependentlyOfStaticMovementSegments() => Dispatch(() =>
    {
        using var engine = StartEngine();
        using var weapon = CreateControl();
        using var movement = new PathSegmentControl(
            new PathSegmentViewModel(new PathSegment(
                new HexPosition(0, 0, HexDirection.Top),
                new HexPosition(1, 0, HexDirection.Top),
                [])),
            Colors.Yellow,
            isAnimated: false);
        var dots = weapon.Children.OfType<DirectionalDotsControl>().Single();
        var movementDots = movement.Children.OfType<DirectionalDotsControl>().Single();
        engine.Advance(70);

        dots.DotsPath.IsVisible.ShouldBeTrue();
        dots.DotsPath.StrokeDashOffset.ShouldBeLessThan(0);
        movementDots.DotsPath.IsVisible.ShouldBeFalse();
        engine.IsRunning.ShouldBeTrue();
    });

    [Fact]
    public Task ReducedMotionLeavesWeaponDotsVisibleAndStationary() => Dispatch(() =>
    {
        using var engine = StartEngine();
        var previous = Presto.Defaults.ReducedMotion;
        Presto.Defaults.ReducedMotion = true;
        try
        {
            using var control = CreateControl();
            var dots = control.Children.OfType<DirectionalDotsControl>().Single();
            engine.Advance(30);

            dots.DotsPath.StrokeDashOffset.ShouldBe(0);
            dots.DotsPath.Opacity.ShouldBe(1);

            engine.Advance(120);

            dots.DotsPath.StrokeDashOffset.ShouldBe(0);
            dots.DotsPath.Opacity.ShouldBe(1);
        }
        finally
        {
            Presto.Defaults.ReducedMotion = previous;
        }
    });

    private static WeaponAttackIndicatorControl CreateControl(
        Weapon? weapon = null,
        HexCoordinates? from = null,
        HexCoordinates? to = null,
        int lineOffset = 0) => new(CreateViewModel(weapon, from, to, lineOffset));

    private static WeaponAttackIndicatorViewModel CreateViewModel(
        Weapon? weapon = null,
        HexCoordinates? from = null,
        HexCoordinates? to = null,
        int lineOffset = 0) => new()
    {
        AttackerId = Guid.NewGuid(),
        From = from ?? new HexCoordinates(1, 1),
        To = to ?? new HexCoordinates(2, 1),
        Weapon = weapon ?? new MediumLaser(),
        AttackerTint = "#FF0000",
        LineOffset = lineOffset,
        TargetId = Guid.NewGuid()
    };

    private static Point PlacementOf(WeaponAttackIndicatorControl control) =>
        new(Canvas.GetLeft(control), Canvas.GetTop(control));

    private static LineGeometry DotsGeometryOf(WeaponAttackIndicatorControl control) =>
        control.Children.OfType<DirectionalDotsControl>().Single().DotsPath.Data.ShouldBeOfType<LineGeometry>();

    private static Point HexCenter(HexCoordinates coordinates) => new(
        coordinates.H + HexCoordinatesPixelExtensions.HexWidth * 0.5,
        coordinates.V + HexCoordinatesPixelExtensions.HexHeight * 0.5);

    private static (Point From, Point To) OffsetEndpoints(Point from, Point to, double lineOffset)
    {
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var length = Math.Sqrt(dx * dx + dy * dy);
        var offset = new Point(-dy / length * lineOffset, dx / length * lineOffset);
        return (from + offset, to + offset);
    }

    private static Weapon CreateWeapon(WeaponType weaponType) => weaponType switch
    {
        WeaponType.Energy => new MediumLaser(),
        WeaponType.Missile => new Srm2(),
        WeaponType.Ballistic => new MachineGun(),
        _ => throw new ArgumentOutOfRangeException(nameof(weaponType), weaponType, null)
    };

    private static IDashStyle? ExpectedDashStyle(WeaponType weaponType) => weaponType switch
    {
        WeaponType.Energy => null,
        WeaponType.Missile => DashStyle.Dash,
        WeaponType.Ballistic => DashStyle.DashDotDot,
        _ => throw new ArgumentOutOfRangeException(nameof(weaponType), weaponType, null)
    };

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
            typeof(WeaponAttackIndicatorControlTests).Assembly);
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

        public void Dispose() => restore();
    }
}
