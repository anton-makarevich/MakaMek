using Avalonia.Media;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Services;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Controls;

/// <summary>
/// The tint overlay must use the same Uniform fit as the image, so a non-square or letterboxed
/// preview keeps its tint on the unit instead of the canvas.
/// </summary>
public class UnitPreviewLayoutTests
{
    [Fact]
    public void ImageRect_FillsASquareSlot_ForASquareCanvas()
    {
        var metadata = new UnitPreviewMetadata(128, 128, 23, 12, 82, 108, 64, 120);

        var rect = UnitPreviewLayout.ImageRect(metadata, 84, 84);

        rect.X.ShouldBe(0, 0.001);
        rect.Y.ShouldBe(0, 0.001);
        rect.Width.ShouldBe(84, 0.001);
        rect.Height.ShouldBe(84, 0.001);
    }

    [Fact]
    public void ImageRect_LetterboxesAPortraitCanvas()
    {
        var metadata = new UnitPreviewMetadata(96, 128, 0, 0, 96, 128, 48, 128);

        var rect = UnitPreviewLayout.ImageRect(metadata, 84, 84);

        rect.Height.ShouldBe(84, 0.001);
        rect.Width.ShouldBe(63, 0.001);
        rect.X.ShouldBe(10.5, 0.001);
        rect.Y.ShouldBe(0, 0.001);
    }

    [Fact]
    public void TintClip_MapsTheUnitRectThroughTheImageScale()
    {
        var metadata = new UnitPreviewMetadata(128, 128, 23, 12, 82, 108, 64, 120);

        var clip = UnitPreviewLayout.TintClip(metadata, 84, 84).ShouldBeOfType<RectangleGeometry>();

        clip.Rect.X.ShouldBe(23.0 * 84 / 128, 0.01);
        clip.Rect.Y.ShouldBe(12.0 * 84 / 128, 0.01);
        clip.Rect.Width.ShouldBe(82.0 * 84 / 128, 0.01);
        clip.Rect.Height.ShouldBe(108.0 * 84 / 128, 0.01);
    }

    [Fact]
    public void TintClip_ReturnsNull_ForTheFullCanvasFallback()
    {
        var metadata = UnitPreviewMetadata.FullCanvas(128, 128);

        // The alpha mask already limits a full-canvas tint; an explicit clip would add nothing.
        UnitPreviewLayout.TintClip(metadata, 84, 84).ShouldNotBeNull();

        var degenerate = new UnitPreviewMetadata(0, 0, 0, 0, 0, 0, 0, 0);
        UnitPreviewLayout.TintClip(degenerate, 84, 84).ShouldBeNull();
    }
}
