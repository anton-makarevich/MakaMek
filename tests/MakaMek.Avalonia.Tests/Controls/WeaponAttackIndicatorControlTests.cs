using Avalonia;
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
using Shouldly;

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
    public Task DotsGeometryRunsFromAttackerToTarget() => Dispatch(() =>
    {
        using var engine = StartEngine();
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(2, 1);
        using var control = CreateControl(from: from, to: to);

        var geometry = DotsGeometryOf(control);

        geometry.StartPoint.ShouldBe(HexCenter(from));
        geometry.EndPoint.ShouldBe(HexCenter(to));
    });

    [Fact]
    public Task StaticLineAndDotsUseIdenticalOffsetEndpoints() => Dispatch(() =>
    {
        using var engine = StartEngine();
        var from = new HexCoordinates(1, 1);
        var to = new HexCoordinates(2, 1);
        const int lineOffset = 12;
        using var control = CreateControl(from: from, to: to, lineOffset: lineOffset);

        var line = control.LineControl.ShouldNotBeNull();
        var geometry = DotsGeometryOf(control);
        var (expectedFrom, expectedTo) = OffsetEndpoints(HexCenter(from), HexCenter(to), lineOffset);

        line.From.ShouldBe(expectedFrom);
        line.To.ShouldBe(expectedTo);
        geometry.StartPoint.ShouldBe(line.From);
        geometry.EndPoint.ShouldBe(line.To);
    });

    [Fact]
    public Task CoLocatedEndpointsDrawNeitherLineNorDotsAndDoNotThrow() => Dispatch(() =>
    {
        using var engine = StartEngine();
        using var control = CreateControl(from: new HexCoordinates(1, 1), to: new HexCoordinates(1, 1), lineOffset: 5);
        var context = Substitute.For<DrawingContext>();

        Should.NotThrow(() => control.Render(context));

        control.LineControl.ShouldBeNull();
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

        var line = control.LineControl.ShouldNotBeNull();

        ReferenceEquals(line.LineDashStyle, ExpectedDashStyle(weaponType)).ShouldBeTrue();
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

    private static WeaponAttackIndicatorControl CreateControl(
        Weapon? weapon = null,
        HexCoordinates? from = null,
        HexCoordinates? to = null,
        int lineOffset = 0) => new(new WeaponAttackIndicatorViewModel
        {
            AttackerId = Guid.NewGuid(),
            From = from ?? new HexCoordinates(1, 1),
            To = to ?? new HexCoordinates(2, 1),
            Weapon = weapon ?? new MediumLaser(),
            AttackerTint = "#FF0000",
            LineOffset = lineOffset,
            TargetId = Guid.NewGuid()
        });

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
