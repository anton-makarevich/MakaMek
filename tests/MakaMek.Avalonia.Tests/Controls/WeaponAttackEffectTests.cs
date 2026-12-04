using Avalonia.Controls;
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
/// The baseline effect draws straight in <c>Render</c> instead of composing child shapes, so what can
/// be checked headlessly is its contract: it fills the board, starts hidden, fades in, holds, fades
/// out, peaks lower under reduced motion, and removes itself when its bounded time is over. Presto
/// runs on a manual frame source, so the envelope is driven by hand. The timings below belong to the
/// missile style (650 ms full, 220 ms reduced), the family this control currently renders.
/// </summary>
public class WeaponAttackEffectTests
{
    private const double MapWidth = 900;
    private const double MapHeight = 700;
    private const double MissileDuration = 650;
    private const double MissileReducedDuration = 220;
    private const double ReducedPeakOpacity = 0.75;

    [Fact]
    public Task TheFallbackEffectFillsTheBoardAndStartsHidden() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(MakaMekComponent.LRM10, distance: 400));

        effect.Control.Width.ShouldBe(MapWidth);
        effect.Control.Height.ShouldBe(MapHeight);
        effect.Control.Opacity.ShouldBe(0, "the fade-in owns the opacity from the first frame");
        effect.Control.IsHitTestVisible.ShouldBeFalse("a click has to reach the map under the effect");
        Canvas.GetLeft(effect.Control).ShouldBe(0);
        Canvas.GetTop(effect.Control).ShouldBe(0);
        effect.Layer.Children.ShouldContain(effect.Control);
    });

    [Fact]
    public Task TheEffectFadesInHoldsThenFadesOut() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(MakaMekComponent.LRM10, distance: 400));

        effect.AdvanceFrames(1);
        effect.Control.Opacity.ShouldBeGreaterThan(0);
        effect.Control.Opacity.ShouldBeLessThan(1, "the fade-in takes 40 ms");

        effect.AdvanceFrames(2); // 48 ms: the fade-in is over
        effect.Control.Opacity.ShouldBe(1, 0.01);

        effect.AdvanceFrames(6); // 144 ms: still inside the hold
        effect.Control.Opacity.ShouldBe(1, 0.01);

        effect.AdvanceFrames(21); // 480 ms: the fade-out is running
        effect.Control.Opacity.ShouldBeInRange(0.1, 0.9, "the effect fades out before it is removed");
        effect.IsDone.ShouldBeFalse("the lifetime cap has not fired yet");
    });

    [Fact]
    public Task ReducedMotionPeaksBelowFullStrength() => Dispatch(() =>
    {
        using var effect = Show(
            CreateVisual(MakaMekComponent.LRM10, distance: 400, reducedMotion: true));

        effect.AdvanceFrames(4); // 64 ms: past the 40 ms fade-in
        effect.Control.Opacity.ShouldBe(ReducedPeakOpacity, 0.01, "reduced motion stays translucent");

        effect.AdvanceFrames(2); // 96 ms: inside the reduced hold
        effect.Control.Opacity.ShouldBe(ReducedPeakOpacity, 0.01);
        effect.IsDone.ShouldBeFalse();
    });

    [Fact]
    public Task TheEffectReportsCompletionAndLeavesTheLayer() => Dispatch(() =>
    {
        using var effect = Show(CreateVisual(MakaMekComponent.LRM10, distance: 400));
        var completions = 0;
        effect.Control.Completed += (_, _) => completions++;

        effect.Advance(MissileDuration + 150);

        completions.ShouldBe(1, "the effect completes exactly once");
        effect.IsDone.ShouldBeTrue();
        effect.Layer.Children.ShouldNotContain(effect.Control);
    });

    private static Effect Show(WeaponAttackVisual visual)
    {
        PrestoAvalonia.EnsureInitialized();
        var frames = new ManualFrameSource();
        var previous = Presto.Engine.FrameSource;
        Presto.Engine.FrameSource = frames;

        var layer = new Canvas { Width = MapWidth, Height = MapHeight };
        var window = new Window { Width = MapWidth, Height = MapHeight, Content = layer };
        window.Show();

        var control = new WeaponAttackEffectControl(
            visual, new AvaloniaResourcesLocator(), layer.Width, layer.Height);
        layer.Children.Add(control);
        Dispatcher.UIThread.RunJobs();

        return new Effect(layer, control, frames, () => Presto.Engine.FrameSource = previous, window);
    }

    private static WeaponAttackVisual CreateVisual(
        MakaMekComponent component,
        double distance,
        bool reducedMotion = false)
    {
        var style = component.Resolve();
        style.ShouldNotBeNull();
        var playback = reducedMotion ? style.ReducedDuration : style.Duration;
        playback.ShouldBe(
            TimeSpan.FromMilliseconds(reducedMotion ? MissileReducedDuration : MissileDuration),
            "the timing assertions in this class belong to the missile style");

        return new WeaponAttackVisual(
            Guid.NewGuid(),
            Guid.NewGuid(),
            component,
            style.Kind,
            "AttackerTint",
            new WeaponAttackPoint(0, 0),
            new WeaponAttackPoint(distance, 0),
            true,
            4,
            style.ColorResourceKey,
            style.Thickness,
            playback,
            reducedMotion ? TimeSpan.Zero : playback,
            reducedMotion);
    }

    private static Task Dispatch(Action action)
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(
            typeof(WeaponAttackEffectTests).Assembly);
        return session.Dispatch(action, CancellationToken.None);
    }

    private sealed class Effect(
        Canvas layer,
        WeaponAttackEffectControl control,
        ManualFrameSource frames,
        Action restoreFrameSource,
        Window window) : IDisposable
    {
        public Canvas Layer => layer;
        public WeaponAttackEffectControl Control => control;
        public bool IsDone => !layer.Children.Contains(control);

        public void Advance(double milliseconds) => frames.Advance(milliseconds);

        public void AdvanceFrames(int count, double step = 16)
        {
            for (var frame = 0; frame < count; frame++)
            {
                frames.Advance(step);
            }
        }

        public void Dispose()
        {
            control.Dispose();
            window.Close();
            restoreFrameSource();
        }
    }
}
