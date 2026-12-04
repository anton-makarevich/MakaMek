using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Threading;
using MonacoLabs.Presto;
using MonacoLabs.Presto.Compositor;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Avalonia.Services;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Presentation.Models.Combat;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Controls;

/// <summary>
/// The missile effect is motion on the board, so what can be checked headlessly is its contract: one
/// dot per cluster (four for an LRM-20), the staggered launch, the arc that is much flatter for
/// SRMs, the smoke each dot leaves, the impact dust, the reduced-motion fallback and that the effect
/// disposes itself. Presto runs on a manual frame source, so the sequence is driven by hand; the
/// timings below are a roomy synthetic profile so an off-by-a-frame tick cannot flip an assertion.
/// </summary>
public class MissileSalvoEffectTests
{
    private const double MapWidth = 900;
    private const double MapHeight = 700;
    private const double RoomyLaunchInterval = 100;
    private const double RoomyFlight = 400;
    private const double RoomySmoke = 100;

    [Fact]
    public Task AnLrmSalvoDrawsOneDotPerCluster() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(MakaMekComponent.LRM20, distance: 400, salvoCount: 20));

        var groups = effect.Groups();
        groups.Count.ShouldBe(4, "an LRM-20 with all twenty missiles hit is four clusters of five");
        foreach (var group in groups)
        {
            group.Children.OfType<Canvas>().ShouldHaveSingleItem();
        }

        effect.Control.UsesParticleLayer.ShouldBeTrue("a full-motion salvo emits smoke");
        effect.Control.ParticleCanvas.Scene.ShouldBeOfType<ParticleScene>(
            "missile smoke belongs on the shared particle layer");
        effect.Control.IsHitTestVisible.ShouldBeFalse("a click has to reach the map under the effect");
        effect.Control.Children.ShouldAllBe(child => !child.IsHitTestVisible);
    });

    [Fact]
    public Task AnSrmSalvoShowsEveryMissile() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(MakaMekComponent.SRM6, distance: 400, salvoCount: 6));

        effect.Groups().Count.ShouldBe(6, "an SRM-6 shows individual missiles");
        effect.Heads().Count.ShouldBe(6);
    });

    [Fact]
    public Task EachMissileLaunchesOnItsOwnStagger() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(MakaMekComponent.SRM6, distance: 400, salvoCount: 6));

        var heads = effect.Heads();
        heads[0].Opacity.ShouldBe(1, "the first missile launches immediately");
        heads.Skip(1).ShouldAllBe(head => head.Opacity == 0, "later missiles wait for their interval");

        effect.Advance(60);
        heads[1].Opacity.ShouldBe(0, $"the second missile waits for the {RoomyLaunchInterval:0} ms interval");

        effect.Advance(60);
        heads[1].Opacity.ShouldBe(1, "the second missile launches on its stagger");
        heads[2].Opacity.ShouldBe(0);
    });

    [Fact]
    public Task LrmMissilesFollowAVisibleArc() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(MakaMekComponent.LRM20, distance: 400, salvoCount: 20));
        var arcHeight = effect.Profile.Tracks[0].ArcHeight;
        arcHeight.ShouldBeGreaterThan(0);

        effect.Advance(RoomyFlight / 2);

        var translation = TranslationOf(effect.Heads()[0]);
        translation.Y.ShouldBeLessThan(-arcHeight * 0.25,
            "the missile is clearly above the straight line mid-flight");
    });

    [Fact]
    public Task SrmMissilesFlyFlatterThanLrmMissiles() => Dispatch(() =>
    {
        double MidFlightHeight(MakaMekComponent component, int salvoCount)
        {
            using var effect = Show(CreateVisual(component, distance: 400, salvoCount: salvoCount));
            effect.Advance(RoomyFlight / 2);
            return Math.Abs(TranslationOf(effect.Heads()[0]).Y);
        }

        var lrm = MidFlightHeight(MakaMekComponent.LRM20, 20);
        var srm = MidFlightHeight(MakaMekComponent.SRM6, 6);

        lrm.ShouldBeGreaterThan(srm * 1.5, "an LRM lobs, an SRM flies almost straight");
    });

    [Fact]
    public void TheMissileSmokeRecipeIsAParticleBurst()
    {
        var profile = ResolveProfile(MakaMekComponent.SRM6, distance: 400, salvoCount: 6);
        var palette = ParticlePalettes.MissileSmoke(new AvaloniaResourcesLocator());
        var smoke = profile.CreateTrail(palette);
        var impact = profile.CreateImpact(palette);

        smoke.Burst.ShouldBeGreaterThan(0);
        smoke.Lifetime.Min.ShouldBeGreaterThan(0);
        smoke.Lifetime.Max.ShouldBeGreaterThanOrEqualTo(smoke.Lifetime.Min);
        smoke.Colors.Count.ShouldBeGreaterThanOrEqualTo(2);
        smoke.Colors[0].R.ShouldBeGreaterThan(1,
            "PrestoColor RGB channels are 0-255, not normalized to 0-1");
        smoke.Colors[0].A.ShouldBeInRange(0, 1);
        smoke.EndColor.ShouldNotBeNull();
        impact.Burst.ShouldBeGreaterThan(smoke.Burst, "the impact puff is denser than a trail puff");
    }

    [Fact]
    public Task EveryLandedMissileLeavesTheMap() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(MakaMekComponent.SRM6, distance: 400, salvoCount: 6));

        effect.Advance(600);
        effect.Advance(400);

        effect.Heads().ShouldAllBe(head => head.Opacity == 0,
            "a landed missile has to go away instead of staying painted on the target");
        effect.IsDone.ShouldBeFalse("the last smoke is still fading");
    });

    [Fact]
    public Task HitsConvergeOnTheImpactPoint() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(MakaMekComponent.SRM6, distance: 400, salvoCount: 6));

        effect.Advance(600);
        effect.Advance(450);

        var impact = new Point(400, 0);
        foreach (var head in effect.Heads())
        {
            var translation = TranslationOf(head);
            var distance = Math.Sqrt(
                Math.Pow(translation.X - impact.X, 2)
                + Math.Pow(translation.Y - impact.Y, 2));
            distance.ShouldBeLessThanOrEqualTo(8,
                "a hit salvo converges on the target instead of scattering across the hex");
        }
    });

    [Fact]
    public Task ReducedMotionShowsOneLineAndNoMissiles() => Dispatch(() =>
    {
        using var effect = Show(
            CreateVisual(MakaMekComponent.LRM20, distance: 400, salvoCount: 20, reducedMotion: true));

        effect.Heads().ShouldBeEmpty("reduced motion has no flying dots");
        effect.Control.UsesParticleLayer.ShouldBeFalse(
            "reduced motion has no smoke, so it must not keep the particle scene ticking");

        var group = effect.Groups().ShouldHaveSingleItem();
        group.Children.OfType<Line>().Count().ShouldBe(1, "a single line from origin to impact");
        group.Children.OfType<Ellipse>().Count().ShouldBe(1, "the impact dot");

        effect.Advance(16);
        group.Opacity.ShouldBeGreaterThan(0, "the reduced line still fades in");
        group.Opacity.ShouldBeLessThanOrEqualTo(0.65);
    });

    [Fact]
    public Task TheEffectReportsCompletionAndLeavesTheLayer() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(MakaMekComponent.SRM6, distance: 400, salvoCount: 6));
        var completions = 0;
        effect.Control.Completed += (_, _) => completions++;

        effect.Advance(600);
        effect.Advance(450);
        effect.Advance(150);

        completions.ShouldBe(1, "the effect completes exactly once");
        effect.IsDone.ShouldBeTrue();
        effect.Layer.Children.ShouldNotContain(effect.Control);
    });

    private static Effect Show(WeaponAttackVisual visual, MissileSalvoProfile? profile = null)
    {
        var resolved = profile ?? visual.ResolveMissileProfile();
        resolved.ShouldNotBeNull();
        var playable = visual.IsReducedMotion
            ? resolved
            : resolved with
            {
                LaunchInterval = TimeSpan.FromMilliseconds(RoomyLaunchInterval),
                FlightDuration = TimeSpan.FromMilliseconds(RoomyFlight),
                SmokeDuration = TimeSpan.FromMilliseconds(RoomySmoke)
            };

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

            var particleLayer = new CompositorCanvas
            {
                Width = MapWidth,
                Height = MapHeight,
                IsHitTestVisible = false,
                Scene = new ParticleScene()
            };
            layer.Children.Add(particleLayer);

            var control = new MissileSalvoControl(
                visual, playable, particleLayer, new AvaloniaResourcesLocator(),
                layer.Width, layer.Height);
            layer.Children.Add(control);
            Dispatcher.UIThread.RunJobs();

            attached = true;
            return new Effect(
                playable, layer, control, frames,
                () => Presto.Engine.FrameSource = previous, window);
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

    private static MissileSalvoProfile ResolveProfile(
        MakaMekComponent component,
        double distance,
        int salvoCount)
    {
        var visual = CreateVisual(component, distance, salvoCount);
        var profile = visual.ResolveMissileProfile();
        profile.ShouldNotBeNull();
        return profile;
    }

    private static WeaponAttackVisual CreateVisual(
        MakaMekComponent component,
        double distance,
        int salvoCount,
        bool reducedMotion = false)
    {
        var style = component.Resolve();
        style.ShouldNotBeNull();
        var definition = new ClassicBattletechComponentProvider().GetDefinition(component)
            as WeaponDefinition;
        var playback = reducedMotion ? style.ReducedDuration : style.Duration;

        return new WeaponAttackVisual(
            Guid.NewGuid(),
            Guid.NewGuid(),
            component,
            WeaponAttackVisualKind.Missile,
            "AttackerTint",
            new WeaponAttackPoint(0, 0),
            new WeaponAttackPoint(distance, 0),
            true,
            salvoCount,
            style.ColorResourceKey,
            style.Thickness,
            playback,
            reducedMotion ? TimeSpan.Zero : playback,
            reducedMotion,
            definition?.ClusterSize ?? 1,
            definition?.Clusters ?? 1);
    }

    private static (double X, double Y) TranslationOf(Visual visual)
    {
        var matrix = visual.RenderTransform?.Value ?? Matrix.Identity;
        return (matrix.M31, matrix.M32);
    }

    private static Task Dispatch(Action action)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(
            typeof(MissileSalvoEffectTests).Assembly);
        return session.Dispatch(action, CancellationToken.None);
    }

    private sealed class Effect(
        MissileSalvoProfile profile,
        Canvas layer,
        MissileSalvoControl control,
        ManualFrameSource frames,
        Action restoreFrameSource,
        Window window) : IDisposable
    {
        public Canvas Layer => layer;
        public MissileSalvoControl Control => control;
        public MissileSalvoProfile Profile => profile;
        public bool IsDone => !layer.Children.Contains(control);

        public List<Canvas> Groups() => control.Children.OfType<Canvas>().ToList();

        public List<Canvas> Heads() => Groups()
            .Select(group => group.Children.OfType<Canvas>().FirstOrDefault())
            .Where(head => head is not null)
            .Select(head => head!)
            .ToList();

        public void Advance(double milliseconds) => frames.Advance(milliseconds);

        public void Dispose()
        {
            control.Dispose();
            window.Close();
            restoreFrameSource();
        }
    }
}
