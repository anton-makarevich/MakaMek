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
/// The PPC effect is motion on the board, so what can be checked headlessly is its contract: a
/// straight, laser-like trail with short crackle forks, made of stacked halo/glow/core pieces; a
/// bright head that reaches the target before the impact burst; the piece-by-piece reveal; the
/// static reduced-motion fallback; and that the effect disposes itself. Presto runs on a manual
/// frame source, so the sequence is driven by hand instead of by the wall clock.
/// </summary>
public class PpcBoltEffectTests
{
    private const double MapWidth = 900;
    private const double MapHeight = 700;

    [Fact]
    public Task APpcShotDrawsAStraightTrailWithForks() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(distance: 400));

        var segments = effect.Segments();
        segments.Count.ShouldBeGreaterThanOrEqualTo(6, "a trail is several revealed pieces");

        var forks = effect.Forks();
        forks.Count.ShouldBeGreaterThanOrEqualTo(4, "each fork is two pieces");

        foreach (var piece in segments.Concat(forks))
        {
            var lines = piece.Children.OfType<Line>().ToList();
            lines.Count.ShouldBe(3, "a halo, a glow and a bright core");
            lines[0].StrokeThickness.ShouldBeGreaterThan(lines[1].StrokeThickness,
                "the halo is the widest");
            lines[1].StrokeThickness.ShouldBeGreaterThan(lines[2].StrokeThickness,
                "the core is the thinnest");
            lines[0].Opacity.ShouldBeLessThan(lines[1].Opacity);
            lines[1].Opacity.ShouldBeLessThan(lines[2].Opacity);
            lines.ShouldAllBe(line => !line.IsHitTestVisible);
            (LineLength(lines[0])).ShouldBeGreaterThan(0.5, "a piece has to have real length");
        }

        segments
            .SelectMany(piece => piece.Children.OfType<Line>())
            .ShouldAllBe(line =>
                    Math.Abs(line.StartPoint.Y) < 0.001 && Math.Abs(line.EndPoint.Y) < 0.001,
                "the persistent trail must stay on the straight shot line, like a laser");

        effect.Control.IsHitTestVisible.ShouldBeFalse(
            "a click has to reach the map under the effect");
        effect.Control.Children.ShouldAllBe(child => !child.IsHitTestVisible);
    });

    [Fact]
    public Task TheBoltTravelsAndTheImpactBurstWaitsForTheHead() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(distance: 400));

        effect.Head().ShouldNotBeNull("full motion shows a travelling head");
        effect.Head()!.Opacity.ShouldBe(1, "the head is lit from launch");
        effect.Impact().ShouldBeNull("the burst waits for the bolt to arrive");

        var flight = effect.Profile.FlightDuration.TotalMilliseconds;
        effect.Advance(flight * 0.5);
        effect.Impact().ShouldBeNull("the bolt is still in flight");

        effect.Advance(flight * 0.5 + 40);
        effect.Impact().ShouldNotBeNull("the burst starts when the head lands");
    });

    [Fact]
    public Task TheRevealLightsTheBoltHeadFirst() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(distance: 400));
        var segments = effect.Segments();

        effect.Advance(40);

        segments[0].Opacity.ShouldBeGreaterThan(0.1,
            "the muzzle piece lights first");
        segments[^1].Opacity.ShouldBe(0,
            "the far piece waits until the head reaches it");
    });

    [Fact]
    public Task ReducedMotionShowsAStaticBoltWithoutAHeadOrBurst() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(distance: 400, reducedMotion: true));

        effect.Head().ShouldBeNull("nothing travels under reduced motion");
        effect.Impact().ShouldBeNull("there is no separate impact burst");

        var group = effect.ReducedGroup();
        group.ShouldNotBeNull("the static bolt still draws its shape");
        group.Children.OfType<Line>().Count().ShouldBe(
            (effect.Profile.Segments.Count + effect.Profile.Forks.Count) * 2,
            "every piece keeps a glow and a core line");
        group.Children.OfType<Ellipse>().Count().ShouldBe(1, "a hit leaves a static impact dot");

        group.Opacity.ShouldBe(0);
        effect.Advance(20);
        group.Opacity.ShouldBeGreaterThan(0, "the static bolt still fades in");
        effect.Advance(80);
        group.Opacity.ShouldBe(0.8, 0.01, "the static bolt holds at partial opacity");
    });

    [Fact]
    public Task TheEffectReportsCompletionAndLeavesTheLayer() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(distance: 400));
        var completions = 0;
        effect.Control.Completed += (_, _) => completions++;

        effect.Advance(effect.Profile.TotalDuration.TotalMilliseconds + 80);

        completions.ShouldBe(1, "the effect completes exactly once");
        effect.IsDone.ShouldBeTrue();
        effect.Layer.Children.ShouldNotContain(effect.Control);
    });

    private static double LineLength(Line line) =>
        Math.Sqrt(
            Math.Pow(line.EndPoint.X - line.StartPoint.X, 2)
            + Math.Pow(line.EndPoint.Y - line.StartPoint.Y, 2));

    private static Effect Show(WeaponAttackVisual visual)
    {
        var resolved = visual.ResolvePpcProfile();
        resolved.ShouldNotBeNull();

        PrestoAvalonia.EnsureInitialized();
        var frames = new ManualFrameSource();
        var previous = Presto.Engine.FrameSource;
        Presto.Engine.FrameSource = frames;

        var layer = new Canvas { Width = MapWidth, Height = MapHeight };
        var window = new Window { Width = MapWidth, Height = MapHeight, Content = layer };
        var attached = false;
        try
        {
            window.Show();

            var control = new PpcBoltControl(
                visual, resolved, new AvaloniaResourcesLocator(), layer.Width, layer.Height);
            layer.Children.Add(control);
            Dispatcher.UIThread.RunJobs();

            attached = true;
            return new Effect(
                layer, control, frames, () => Presto.Engine.FrameSource = previous, window);
        }
        finally
        {
            if (!attached)
            {
                try
                {
                    if (window.IsVisible) window.Close();
                }
                finally
                {
                    Presto.Engine.FrameSource = previous;
                }
            }
        }
    }

    private static WeaponAttackVisual CreateVisual(double distance, bool reducedMotion = false)
    {
        var style = MakaMekComponent.PPC.Resolve();
        style.ShouldNotBeNull();
        var playback = reducedMotion ? style.ReducedDuration : style.Duration;

        return new WeaponAttackVisual(
            Guid.NewGuid(),
            Guid.NewGuid(),
            MakaMekComponent.PPC,
            WeaponAttackVisualKind.Ppc,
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

    private static Task Dispatch(Action action)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(
            typeof(PpcBoltEffectTests).Assembly);
        return session.Dispatch(action, CancellationToken.None);
    }

    private sealed class Effect(
        Canvas layer,
        PpcBoltControl control,
        ManualFrameSource frames,
        Action restoreFrameSource,
        Window window) : IDisposable
    {
        public Canvas Layer => layer;
        public PpcBoltControl Control => control;
        public PpcBoltProfile Profile => control.Profile;
        public bool IsDone => !layer.Children.Contains(control);

        public List<Canvas> Segments() => Pieces(PpcBoltControl.SegmentTag);

        public List<Canvas> Forks() => Pieces(PpcBoltControl.ForkTag);

        public Canvas? Head() => Piece(PpcBoltControl.HeadTag);

        public Canvas? Impact() => Piece(PpcBoltControl.ImpactTag);

        public Canvas? ReducedGroup() => Piece(PpcBoltControl.ReducedTag);

        public void Advance(double milliseconds) => frames.Advance(milliseconds);

        public void Dispose()
        {
            control.Dispose();
            window.Close();
            restoreFrameSource();
        }

        private List<Canvas> Pieces(string tag) =>
            control.Children
                .OfType<Canvas>()
                .Where(child => Equals(child.Tag, tag))
                .ToList();

        private Canvas? Piece(string tag) =>
            control.Children.OfType<Canvas>().SingleOrDefault(child => Equals(child.Tag, tag));
    }
}
