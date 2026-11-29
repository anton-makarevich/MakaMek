using Avalonia;
using Avalonia.Media;
using Sanet.MakaMek.Avalonia.Controls;
using Sanet.MakaMek.Services.Models.UnitPreviews;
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

        var rect = UnitPreviewLayout.ImageRect(metadata, 110, 110);

        rect.X.ShouldBe(0, 0.001);
        rect.Y.ShouldBe(0, 0.001);
        rect.Width.ShouldBe(110, 0.001);
        rect.Height.ShouldBe(110, 0.001);
    }

    [Fact]
    public void ImageRect_LetterboxesAPortraitCanvas()
    {
        var metadata = new UnitPreviewMetadata(96, 128, 0, 0, 96, 128, 48, 128);

        var rect = UnitPreviewLayout.ImageRect(metadata, 110, 110);

        rect.Height.ShouldBe(110, 0.001);
        rect.Width.ShouldBe(82.5, 0.001);
        rect.X.ShouldBe(13.75, 0.001);
        rect.Y.ShouldBe(0, 0.001);
    }

    [Fact]
    public void ImageRect_FillsTheSlot_ForADegenerateCanvas()
    {
        // Defensive: a package whose canvas never measured positive must still letterbox nothing
        // rather than divide by zero.
        var metadata = new UnitPreviewMetadata(0, 0, 0, 0, 0, 0, 0, 0);

        var rect = UnitPreviewLayout.ImageRect(metadata, 110, 90);

        rect.ShouldBe(new Rect(0, 0, 110, 90));
    }

    [Fact]
    public void CreateTintMask_CropsTheUnitRectThroughTheImageScale()
    {
        var metadata = new UnitPreviewMetadata(128, 128, 22, 9, 84, 112, 64, 121);

        var mask = UnitPreviewLayout.CreateTintMask(null, metadata, 110, 110)
            .ShouldBeOfType<ImageBrush>();

        mask.Stretch.ShouldBe(Stretch.Fill);
        mask.SourceRect.Unit.ShouldBe(RelativeUnit.Relative);
        mask.SourceRect.Rect.X.ShouldBe(22.0 / 128, 0.001);
        mask.SourceRect.Rect.Y.ShouldBe(9.0 / 128, 0.001);
        mask.SourceRect.Rect.Width.ShouldBe(84.0 / 128, 0.001);
        mask.SourceRect.Rect.Height.ShouldBe(112.0 / 128, 0.001);
        // The square slot is filled by the canvas, so the unit rect lands in the same relative place.
        mask.DestinationRect.Rect.X.ShouldBe(22.0 / 128, 0.001);
        mask.DestinationRect.Rect.Width.ShouldBe(84.0 / 128, 0.001);
    }

    [Fact]
    public void CreateTintMask_OffsetsTheDestination_ForALetterboxedSlot()
    {
        var metadata = new UnitPreviewMetadata(128, 128, 22, 9, 84, 112, 64, 121);

        // The card is 110 wide but 140 tall: the canvas is centred vertically with 15 px bars.
        var mask = UnitPreviewLayout.CreateTintMask(null, metadata, 110, 140)
            .ShouldBeOfType<ImageBrush>();

        mask.DestinationRect.Rect.Y.ShouldBe((15 + 9 * (110.0 / 128)) / 140, 0.001);
        mask.DestinationRect.Rect.Height.ShouldBe(112 * (110.0 / 128) / 140, 0.001);
    }

    [Fact]
    public void CreateTintMask_FallsBackToAUniformMask_ForBoardSprites()
    {
        var mask = UnitPreviewLayout.CreateTintMask(null, null, 110, 110)
            .ShouldBeOfType<ImageBrush>();

        mask.Stretch.ShouldBe(Stretch.Uniform);
        mask.SourceRect.ShouldBe(RelativeRect.Fill);
        mask.DestinationRect.ShouldBe(RelativeRect.Fill);
    }

    [Fact]
    public void CreateTintMask_FallsBackToAUniformMask_ForDegenerateMetadata()
    {
        var metadata = new UnitPreviewMetadata(0, 0, 0, 0, 0, 0, 0, 0);

        var mask = UnitPreviewLayout.CreateTintMask(null, metadata, 110, 110)
            .ShouldBeOfType<ImageBrush>();

        mask.Stretch.ShouldBe(Stretch.Uniform);
    }
}
