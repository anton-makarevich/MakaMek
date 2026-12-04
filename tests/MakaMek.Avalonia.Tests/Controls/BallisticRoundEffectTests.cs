using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Threading;
using MonacoLabs.Presto;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Avalonia.Services;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Presentation.Models.Combat;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Controls;

/// <summary>
/// The ballistic effect is motion on the board, so what can be checked headlessly is its contract:
/// the AC/MG split, the staggered launch, the dust each round leaves, the tracer geometry, the
/// reduced-motion fallback, and that the effect disposes itself. Presto runs on a manual frame
/// source, so the sequence is driven by hand instead of by the wall clock. Timing-sensitive tests
/// use a roomy synthetic profile so an off-by-a-frame engine tick cannot flip an assertion.
/// </summary>
public class BallisticRoundEffectTests
{
    private const double MapWidth = 900;
    private const double MapHeight = 700;

    [Fact]
    public Task AnAutocannonShotDrawsOneInertRoundAndAMuzzleFlash() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(MakaMekComponent.AC20, distance: 400));

        var round = effect.Rounds().ShouldHaveSingleItem();
        round.Opacity.ShouldBe(1, "a single round launches immediately");
        round.Children.OfType<Line>().Count().ShouldBe(2, "a faint trail and a bright core");
        round.Children.OfType<Ellipse>().Count().ShouldBe(1, "the round head");

        var flash = effect.Control.Children.OfType<Ellipse>().Single();
        flash.Opacity.ShouldBeGreaterThan(0, "the muzzle flash lights up at launch");

        effect.Control.IsHitTestVisible.ShouldBeFalse("a click has to reach the map under the effect");
        effect.Control.Children.ShouldAllBe(child => !child.IsHitTestVisible);
        round.Children.ShouldAllBe(child => !child.IsHitTestVisible);
    });

    [Fact]
    public Task AMachineGunBurstDrawsSeveralRoundsAndLaunchesThemOnTheStagger() => Dispatch(() =>
    {
        using var effect = Show(
            CreateVisual(MakaMekComponent.MachineGun, distance: 400, duration: TimeSpan.FromSeconds(1)),
            BurstProfile());

        var rounds = effect.Rounds();
        rounds.Count.ShouldBe(4, "a machine gun reads as a burst, not one round");
        rounds[0].Opacity.ShouldBe(1);
        rounds.Skip(1).ShouldAllBe(round => round.Opacity == 0, "later rounds wait for their interval");

        effect.Advance(60);
        rounds[1].Opacity.ShouldBe(0, "the second round waits for the 100 ms interval");

        effect.Advance(80);
        rounds[1].Opacity.ShouldBe(1, "the second round launches on its stagger");
        rounds[2].Opacity.ShouldBe(0);
        rounds[3].Opacity.ShouldBe(0);
    });

    [Fact]
    public Task EveryArrivedRoundIsHiddenAndLeavesDust() => Dispatch(() =>
    {
        using var effect = Show(
            CreateVisual(MakaMekComponent.MachineGun, distance: 400, duration: TimeSpan.FromSeconds(1)),
            BurstProfile());

        // Four 100 ms frames let every round launch, land and leave its dust.
        for (var step = 0; step < 4; step++)
        {
            effect.Advance(100);
        }

        var rounds = effect.Rounds();
        rounds.ShouldAllBe(round => round.Opacity == 0,
            "a landed tracer has to go away instead of staying painted on the target");
        effect.DustCount().ShouldBe(rounds.Count * 3, "each round leaves a puff of dust");
        effect.IsDone.ShouldBeFalse("the last dust is still fading");
    });

    [Fact]
    public Task ALateBurstOutlivesTheNominalLifetimeInsteadOfDroppingItsDust() => Dispatch(() =>
    {
        using var effect = Show(
            CreateVisual(MakaMekComponent.MachineGun, distance: 400, duration: TimeSpan.FromSeconds(1)),
            BurstProfile());

        // One long frame collapses the launch timers into the same frame. The rounds that launch
        // late need their own flight time, so the effect must not complete at the nominal 500 ms.
        effect.Advance(460);
        effect.Advance(40);

        effect.IsDone.ShouldBeFalse("a late burst is still in flight at the nominal lifetime");
        effect.Rounds().Skip(1).ShouldAllBe(round => Math.Abs(round.Opacity - 1) < 0.05,
            "the collapsed launches are still flying");
        effect.DustCount().ShouldBe(3, "only the on-time first round has landed");

        effect.Advance(80);
        effect.DustCount().ShouldBe(effect.Rounds().Count * 3,
            "each late round lands and leaves its own dust");
        effect.IsDone.ShouldBeFalse("the dust is still fading");

        effect.Advance(110);
        effect.IsDone.ShouldBeTrue("the effect ends after the last dust");
    });

    [Fact]
    public Task EveryTracerPointsAlongItsOwnRoundsPath() => Dispatch(() =>
    {
        // A point-blank burst with a wide spread makes the offset large relative to the shot
        // distance, so a tracer drawn along the line of fire instead of the round's own path is
        // clearly off.
        using var effect = Show(
            CreateVisual(MakaMekComponent.MachineGun, distance: 5, duration: TimeSpan.FromSeconds(1)),
            BurstProfile(spread: 20));

        effect.Advance(450);

        foreach (var round in effect.Rounds())
        {
            var trail = round.Children.OfType<Line>().First();
            var tracer = Unit(trail.EndPoint.X - trail.StartPoint.X, trail.EndPoint.Y - trail.StartPoint.Y);
            var (offsetX, offsetY) = TranslationOf(round);
            var travel = Unit(offsetX, offsetY);

            (tracer.X * travel.X + tracer.Y * travel.Y).ShouldBe(1, 0.001,
                "the tracer has to trail along the line the round actually travels");
        }
    });

    [Fact]
    public Task ReducedMotionReplacesTheBurstWithOneFadingLine() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(MakaMekComponent.MachineGun, distance: 400, reducedMotion: true));

        effect.Control.Children.OfType<Ellipse>().ShouldBeEmpty("reduced motion has no muzzle flash");

        var group = effect.Control.Children.OfType<Canvas>().ShouldHaveSingleItem();
        group.Children.OfType<Line>().Count().ShouldBe(1, "a single short line from origin to impact");
        group.Children.OfType<Ellipse>().Count().ShouldBe(1, "the impact dot");

        effect.Advance(16);
        group.Opacity.ShouldBeGreaterThan(0, "the reduced line still fades in");
        group.Opacity.ShouldBeLessThanOrEqualTo(0.65);
    });

    [Fact]
    public Task TheEffectReportsCompletionAndLeavesTheLayer() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(MakaMekComponent.AC20, distance: 400));
        var completions = 0;
        effect.Control.Completed += (_, _) => completions++;

        // Past every flight and its dust; the last tick lets the dust timer created by the final
        // impact run out.
        effect.Advance(400);
        effect.Advance(100);

        completions.ShouldBe(1, "the effect completes exactly once");
        effect.IsDone.ShouldBeTrue();
        effect.Layer.Children.ShouldNotContain(effect.Control);
    });

    /// <summary>
    /// A burst profile with generous steps: four rounds, 100 ms apart, each flying for 100 ms and
    /// leaving 100 ms of dust. Nothing in the sequence is measured against a frame boundary.
    /// </summary>
    private static BallisticRoundProfile BurstProfile(double spread = 0) => new(
        RoundCount: 4,
        RoundInterval: TimeSpan.FromMilliseconds(100),
        FlightDuration: TimeSpan.FromMilliseconds(100),
        ImpactDuration: TimeSpan.FromMilliseconds(100),
        TracerLength: 12,
        TracerWidth: 1.5,
        HeadRadius: 2,
        MuzzleRadius: 5,
        ImpactRadius: 5,
        SpreadRadius: spread);

    private static Effect Show(WeaponAttackVisual visual, BallisticRoundProfile? profile = null)
    {
        var resolved = profile ?? visual.ResolveBallisticProfile();
        resolved.ShouldNotBeNull();

        PrestoAvalonia.EnsureInitialized();
        var frames = new ManualFrameSource();
        var previous = Presto.Engine.FrameSource;
        Presto.Engine.FrameSource = frames;

        var layer = new Canvas { Width = MapWidth, Height = MapHeight };
        var window = new Window { Width = MapWidth, Height = MapHeight, Content = layer };
        window.Show();

        var control = new BallisticRoundControl(
            visual, resolved, new AvaloniaResourcesLocator(), layer.Width, layer.Height);
        layer.Children.Add(control);
        Dispatcher.UIThread.RunJobs();

        return new Effect(layer, control, frames, () => Presto.Engine.FrameSource = previous, window);
    }

    private static WeaponAttackVisual CreateVisual(
        MakaMekComponent component,
        double distance,
        bool reducedMotion = false,
        TimeSpan? duration = null)
    {
        var style = component.Resolve();
        style.ShouldNotBeNull();
        var playback = duration ?? (reducedMotion ? style.ReducedDuration : style.Duration);

        return new WeaponAttackVisual(
            Guid.NewGuid(),
            Guid.NewGuid(),
            component,
            WeaponAttackVisualKind.Ballistic,
            "AttackerTint",
            new WeaponAttackPoint(0, 0),
            new WeaponAttackPoint(distance, 0),
            true,
            1,
            style.ColorResourceKey,
            style.Thickness,
            playback,
            reducedMotion ? TimeSpan.Zero : playback,
            reducedMotion);
    }

    private static (double X, double Y) TranslationOf(Visual visual)
    {
        var matrix = visual.RenderTransform?.Value ?? Matrix.Identity;
        return (matrix.M31, matrix.M32);
    }

    private static (double X, double Y) Unit(double x, double y)
    {
        var length = Math.Sqrt(x * x + y * y);
        return length > 0 ? (x / length, y / length) : (0, 0);
    }

    private static Task Dispatch(Action action)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(
            typeof(BallisticRoundEffectTests).Assembly);
        return session.Dispatch(action, CancellationToken.None);
    }

    private sealed class Effect(
        Canvas layer,
        BallisticRoundControl control,
        ManualFrameSource frames,
        Action restoreFrameSource,
        Window window) : IDisposable
    {
        public Canvas Layer => layer;
        public BallisticRoundControl Control => control;
        public bool IsDone => !layer.Children.Contains(control);

        public List<Canvas> Rounds() => control.Children.OfType<Canvas>().ToList();

        public int DustCount() => control.Children.OfType<Ellipse>().Count() - 1;

        public void Advance(double milliseconds) => frames.Advance(milliseconds);

        public void Dispose()
        {
            control.Dispose();
            window.Close();
            restoreFrameSource();
        }
    }
}
