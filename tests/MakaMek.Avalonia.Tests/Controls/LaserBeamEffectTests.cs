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
/// The laser effect is motion on the board, so what can be checked headlessly is its contract: the
/// stacked halo/glow/core beam between the two endpoints, the flash order, the flicker, the hit and
/// miss impact sizes, the reduced-motion fallback, and that the effect disposes itself. Presto runs
/// on a manual frame source, so the sequence is driven by hand instead of by the wall clock. The
/// timings below belong to the medium laser (720 ms full, 500 ms reduced).
/// </summary>
public class LaserBeamEffectTests
{
    private const double MapWidth = 900;
    private const double MapHeight = 700;
    private const double MediumLaserDuration = 720;
    private const double MediumLaserReducedDuration = 500;
    private const double ImpactFlashDelay = MediumLaserDuration * 0.15;

    [Fact]
    public Task ALaserShotDrawsThreeInertBeamLinesBetweenTheEndpoints() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(MakaMekComponent.MediumLaser, distance: 400));

        var lines = effect.BeamLines();
        lines.Count.ShouldBe(3, "a halo, a glow and a bright core");

        var origin = new Point(effect.Visual.Origin.X, effect.Visual.Origin.Y);
        var impact = new Point(effect.Visual.Impact.X, effect.Visual.Impact.Y);
        foreach (var line in lines)
        {
            line.StartPoint.ShouldBe(origin);
            line.EndPoint.ShouldBe(impact);
            line.IsHitTestVisible.ShouldBeFalse();
        }

        lines[0].StrokeThickness.ShouldBeGreaterThan(lines[1].StrokeThickness, "the halo is the widest");
        lines[1].StrokeThickness.ShouldBeGreaterThan(lines[2].StrokeThickness, "the core is the thinnest");
        lines[0].Opacity.ShouldBeLessThan(lines[1].Opacity);
        lines[1].Opacity.ShouldBeLessThan(lines[2].Opacity);

        effect.Control.IsHitTestVisible.ShouldBeFalse("a click has to reach the map under the effect");
        effect.Control.Children.ShouldAllBe(child => !child.IsHitTestVisible);
    });

    [Fact]
    public Task TheMuzzleFlashLeadsAndTheImpactFlashWaitsForTheBeam() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(MakaMekComponent.MediumLaser, distance: 400));

        effect.MuzzleFlash().Opacity.ShouldBeGreaterThan(0, "the muzzle flash is lit at launch");
        effect.ImpactFlash().Opacity.ShouldBe(0, "the impact waits for the beam");

        effect.Advance(64);
        effect.ImpactFlash().Opacity.ShouldBe(0,
            $"the beam takes {ImpactFlashDelay:0} ms to reach the target");

        effect.Advance(64);
        effect.ImpactFlash().Opacity.ShouldBeGreaterThan(0, "the impact flash starts on arrival");
    });

    [Fact]
    public Task TheBeamFlickersThenSettlesAtFullStrength() => Dispatch(() =>
    {
        var visual = CreateVisual(MakaMekComponent.MediumLaser, distance: 400);
        var resolved = visual.ResolveLaserProfile();
        resolved.ShouldNotBeNull();
        // A long flicker keeps the dip inside the sampled window even when the engine's first
        // frame lands a little ahead of the manual clock.
        var profile = resolved with { FlickerDuration = TimeSpan.FromMilliseconds(200) };
        using var effect = Show(visual, profile);

        var lowest = double.MaxValue;
        for (var frame = 0; frame < 10; frame++)
        {
            effect.Advance(16);
            lowest = Math.Min(lowest, effect.Beam().Opacity);
        }

        lowest.ShouldBeLessThan(0.8, "the flicker dims the beam");

        effect.Advance(200);
        effect.Beam().Opacity.ShouldBe(1, 0.01, "the beam settles at full strength");
    });

    [Fact]
    public Task AMissDrawsASmallerImpactFlash() => Dispatch(() =>
    {
        using var hit = Show(CreateVisual(MakaMekComponent.MediumLaser, distance: 400));
        using var miss = Show(CreateVisual(MakaMekComponent.MediumLaser, distance: 400, isHit: false));

        hit.ImpactFlash().Width.ShouldBeGreaterThan(miss.ImpactFlash().Width,
            "a miss lands at the hex edge with a smaller puff");
    });

    [Fact]
    public Task ReducedMotionShowsOneCoreLineAndHidesTheGlows() => Dispatch(() =>
    {
        using var effect = Show(
            CreateVisual(MakaMekComponent.MediumLaser, distance: 400, reducedMotion: true));

        var lines = effect.BeamLines();
        lines[0].IsVisible.ShouldBeFalse("the halo is dropped");
        lines[1].IsVisible.ShouldBeFalse("the glow is dropped");
        lines[2].IsVisible.ShouldBeTrue("the core line remains");
        effect.MuzzleFlash().IsVisible.ShouldBeFalse("there is no muzzle flash under reduced motion");
        effect.ImpactFlash().Opacity.ShouldBe(0.7, 0.01, "the impact is a static dot");

        effect.Advance(16);
        effect.Beam().Opacity.ShouldBeGreaterThan(0, "the reduced beam still fades in");
        effect.Beam().Opacity.ShouldBeLessThan(0.8, "the reduced beam peaks below full strength");

        effect.Advance(300); // inside the 436 ms hold
        effect.Beam().Opacity.ShouldBe(0.75, 0.01);
        effect.ImpactFlash().Opacity.ShouldBe(0.7, 0.01);
    });

    [Fact]
    public Task TheEffectReportsCompletionAndLeavesTheLayer() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(MakaMekComponent.MediumLaser, distance: 400));
        var completions = 0;
        effect.Control.Completed += (_, _) => completions++;

        effect.Advance(MediumLaserDuration + 80);

        completions.ShouldBe(1, "the effect completes exactly once");
        effect.IsDone.ShouldBeTrue();
        effect.Layer.Children.ShouldNotContain(effect.Control);
    });

    private static Effect Show(WeaponAttackVisual visual, LaserBeamProfile? profile = null)
    {
        var resolved = profile ?? visual.ResolveLaserProfile();
        resolved.ShouldNotBeNull();

        PrestoAvalonia.EnsureInitialized();
        var frames = new ManualFrameSource();
        var previous = Presto.Engine.FrameSource;
        Presto.Engine.FrameSource = frames;

        var layer = new Canvas { Width = MapWidth, Height = MapHeight };
        var window = new Window { Width = MapWidth, Height = MapHeight, Content = layer };
        window.Show();

        var control = new LaserBeamControl(
            visual, resolved, new AvaloniaResourcesLocator(), layer.Width, layer.Height);
        layer.Children.Add(control);
        Dispatcher.UIThread.RunJobs();

        return new Effect(visual, layer, control, frames, () => Presto.Engine.FrameSource = previous, window);
    }

    private static WeaponAttackVisual CreateVisual(
        MakaMekComponent component,
        double distance,
        bool isHit = true,
        bool reducedMotion = false)
    {
        var style = component.Resolve();
        style.ShouldNotBeNull();
        var playback = reducedMotion ? style.ReducedDuration : style.Duration;
        playback.ShouldBe(
            TimeSpan.FromMilliseconds(reducedMotion ? MediumLaserReducedDuration : MediumLaserDuration),
            "the timing assertions in this class belong to the medium laser");

        return new WeaponAttackVisual(
            Guid.NewGuid(),
            Guid.NewGuid(),
            component,
            WeaponAttackVisualKind.Laser,
            "AttackerTint",
            new WeaponAttackPoint(0, 0),
            new WeaponAttackPoint(distance, 0),
            isHit,
            1,
            style.ColorResourceKey,
            style.Thickness,
            playback,
            reducedMotion ? TimeSpan.Zero : playback,
            reducedMotion);
    }

    private static Task Dispatch(Action action)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(
            typeof(LaserBeamEffectTests).Assembly);
        return session.Dispatch(action, CancellationToken.None);
    }

    private sealed class Effect(
        WeaponAttackVisual visual,
        Canvas layer,
        LaserBeamControl control,
        ManualFrameSource frames,
        Action restoreFrameSource,
        Window window) : IDisposable
    {
        public WeaponAttackVisual Visual => visual;
        public Canvas Layer => layer;
        public LaserBeamControl Control => control;
        public bool IsDone => !layer.Children.Contains(control);

        public Canvas Beam() => control.Children.OfType<Canvas>().Single();

        public List<Line> BeamLines() => Beam().Children.OfType<Line>().ToList();

        public Ellipse MuzzleFlash() => control.Children.OfType<Ellipse>().First();

        public Ellipse ImpactFlash() => control.Children.OfType<Ellipse>().Last();

        public void Advance(double milliseconds) => frames.Advance(milliseconds);

        public void Dispose()
        {
            control.Dispose();
            window.Close();
            restoreFrameSource();
        }
    }
}
