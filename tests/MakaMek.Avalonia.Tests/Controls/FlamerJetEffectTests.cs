using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Threading;
using MonacoLabs.Presto;
using MonacoLabs.Presto.Compositor;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Avalonia.Services;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Presentation.Models.Combat;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Controls;

/// <summary>
/// The flamer effect is motion on the board, so what can be checked headlessly is its contract: the
/// full-motion shot uses the map's shared particle scene, the reduced-motion shot draws a static
/// cone and emits nothing, both complete and leave the ambient layer, and the recipe maps the
/// profile onto Presto emitters with the right direction, cone and palette. The scene itself runs on
/// the compositor, which the headless platform does not provide.
/// </summary>
public class FlamerJetEffectTests
{
    private const double MapWidth = 900;
    private const double MapHeight = 700;
    private const double FlamerDuration = 800;

    [Fact]
    public Task AFullMotionFlamerUsesTheMapParticleLayer() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual());

        effect.Control.IsHitTestVisible.ShouldBeFalse("a click has to reach the map under the effect");
        effect.Control.UsesParticleLayer.ShouldBeTrue("a full-motion flamer emits into the shared scene");
        effect.Control.ParticleCanvas.ShouldBeSameAs(effect.ParticleLayer,
            "the flamer shares the map's map-anchored particle scene");
        effect.Control.ParticleCanvas.Scene.ShouldBeOfType<ParticleScene>();
    });

    [Fact]
    public Task TheFullMotionEffectCompletesAndLeavesTheLayer() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual());
        var completions = 0;
        effect.Control.Completed += (_, _) => completions++;

        effect.Advance(effect.Control.Profile.TotalDuration.TotalMilliseconds + 100);

        completions.ShouldBe(1, "the effect completes exactly once");
        effect.IsDone.ShouldBeTrue();
        effect.Layer.Children.ShouldNotContain(effect.Control);
    });

    [Fact]
    public Task ReducedMotionDrawsAStaticConeAndEmitsNoParticles() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(reducedMotion: true));

        effect.Control.Profile.IsReducedMotion.ShouldBeTrue();
        effect.Control.UsesParticleLayer.ShouldBeFalse(
            "reduced motion has no emitters, so it must not keep the particle scene ticking");
        effect.Control.Profile.Fire.MaxParticles.ShouldBe(0);
        effect.Control.Profile.Core.MaxParticles.ShouldBe(0);
        var group = effect.Control.Children.OfType<Canvas>().Single();
        group.Children.OfType<Polygon>().Count().ShouldBe(2,
            "an outer fire cone with a brighter core inside it");
        group.Children.OfType<Ellipse>().Count().ShouldBe(1,
            "a hit leaves a static impact dot");

        effect.Advance(16);
        group.Opacity.ShouldBeGreaterThan(0, "the reduced cone still fades in");
        group.Opacity.ShouldBeLessThan(0.75);

        effect.Advance(80);
        group.Opacity.ShouldBe(0.75, 0.01, "the reduced cone holds at partial opacity");
    });

    [Fact]
    public Task AMissReducedConeHasNoImpactDot() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(reducedMotion: true, isHit: false));

        var group = effect.Control.Children.OfType<Canvas>().Single();
        group.Children.OfType<Ellipse>().ShouldBeEmpty();
    });

    [Fact]
    public void TheFireRecipeFollowsTheProfile()
    {
        var profile = Profile(distance: 300);
        var palette = ParticlePalettes.Flamer(new AvaloniaResourcesLocator());
        var fire = profile.CreateFire(palette);
        var core = profile.CreateCore(palette);

        fire.Angle.ShouldBe(profile.Angle, 0.001);
        fire.Spread.ShouldBe(profile.Fire.Spread, 0.001);
        fire.Rate.ShouldBe(profile.Fire.Rate);
        fire.Duration.ShouldBe(profile.Fire.EmissionMilliseconds);
        fire.Lifetime.Item1.ShouldBe(profile.Fire.LifetimeMin);
        fire.Lifetime.Item2.ShouldBe(profile.Fire.LifetimeMax);
        fire.Speed.Item1.ShouldBe(profile.Fire.SpeedMin);
        fire.Speed.Item2.ShouldBe(profile.Fire.SpeedMax);
        fire.MaxParticles.ShouldBe(profile.Fire.MaxParticles);
        fire.Shape.ShouldBe(ParticleShape.Streak, "streaks read as flame tongues, not round bubbles");
        fire.Colors!.Count.ShouldBeGreaterThanOrEqualTo(2, "a hot core and a cooler base");
        fire.Colors[0].R.ShouldBeGreaterThan(1,
            "PrestoColor RGB channels are 0-255, not normalized to 0-1");
        fire.Colors[0].A.ShouldBeInRange(0, 1);
        fire.EndColor.ShouldNotBeNull("the jet cools to bright ember red");

        core.Rate.ShouldBe(profile.Core.Rate);
        core.Duration.ShouldBe(profile.Core.EmissionMilliseconds);
        core.Duration.ShouldBeLessThan(fire.Duration, "the core is a short muzzle burst");
        core.Spread.ShouldBeLessThan(fire.Spread, "the core is a narrower column inside the flame");
        core.MaxParticles.ShouldBe(profile.Core.MaxParticles);
        core.Shape.ShouldBe(ParticleShape.Circle);
        core.Size!.To.ShouldBeLessThan(fire.Size!.To, "the core burns smaller than the outer flame");
    }

    [Fact]
    public void TheImpactRecipeBurstsWithTheFlamerPalette()
    {
        var profile = Profile(distance: 300);
        var palette = ParticlePalettes.Flamer(new AvaloniaResourcesLocator());
        var impact = profile.CreateImpact(palette);

        impact.Burst.ShouldBeGreaterThan(0);
        impact.Rate.ShouldBe(0);
        impact.Spread.ShouldBe(180, "the puff spreads all around the impact point");
        impact.Colors!.Count.ShouldBeGreaterThanOrEqualTo(2);
        impact.MaxParticles.ShouldBe(impact.Burst);
    }

    private static FlamerJetProfile Profile(double distance)
    {
        var visual = CreateVisual(distance: distance);
        var profile = visual.ResolveFlamerProfile();
        profile.ShouldNotBeNull();
        return profile;
    }

    private static Effect Show(WeaponAttackVisual visual)
    {
        var resolved = visual.ResolveFlamerProfile();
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

            var particleLayer = new CompositorCanvas
            {
                Width = MapWidth,
                Height = MapHeight,
                IsHitTestVisible = false,
                Scene = new ParticleScene()
            };
            layer.Children.Add(particleLayer);

            var control = new FlamerJetControl(
                visual, resolved, particleLayer, new AvaloniaResourcesLocator(),
                layer.Width, layer.Height);
            layer.Children.Add(control);
            Dispatcher.UIThread.RunJobs();

            attached = true;
            return new Effect(
                layer, particleLayer, control, frames, () => Presto.Engine.FrameSource = previous, window);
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

    private static WeaponAttackVisual CreateVisual(
        double distance = 300,
        bool isHit = true,
        bool reducedMotion = false)
    {
        var style = MakaMekComponent.Flamer.Resolve();
        style.ShouldNotBeNull();
        var playback = reducedMotion ? style.ReducedDuration : style.Duration;
        playback.TotalMilliseconds.ShouldBe(reducedMotion ? 300 : FlamerDuration,
            "the timing assertions in this class belong to the flamer style");

        return new WeaponAttackVisual(
            Guid.NewGuid(),
            Guid.NewGuid(),
            MakaMekComponent.Flamer,
            WeaponAttackVisualKind.Flamer,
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
            typeof(FlamerJetEffectTests).Assembly);
        return session.Dispatch(action, CancellationToken.None);
    }

    private sealed class Effect(
        Canvas layer,
        CompositorCanvas particleLayer,
        FlamerJetControl control,
        ManualFrameSource frames,
        Action restoreFrameSource,
        Window window) : IDisposable
    {
        public Canvas Layer => layer;
        public CompositorCanvas ParticleLayer => particleLayer;
        public FlamerJetControl Control => control;
        public bool IsDone => !layer.Children.Contains(control);

        public void Advance(double milliseconds) => frames.Advance(milliseconds);

        public void Dispose()
        {
            control.Dispose();
            window.Close();
            restoreFrameSource();
        }
    }
}
