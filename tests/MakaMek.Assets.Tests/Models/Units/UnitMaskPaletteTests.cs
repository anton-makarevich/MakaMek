using Sanet.MakaMek.Assets.Models.Units;
using Shouldly;

namespace Sanet.MakaMek.Assets.Tests.Models.Units;

public class UnitMaskPaletteTests
{
    private const string ValidPalette = """
        {
          "palette": {
            "LeftArm": 102,
            "RightArm": 119,
            "LeftLeg": 153,
            "RightLeg": 170,
            "LeftTorso": 17
          }
        }
        """;

    [Fact]
    public void TryParse_ReturnsAReadOnlyMapping_ForAValidPalette()
    {
        var ok = UnitMaskPalette.TryParse(ValidPalette, out var palette, out var error);

        ok.ShouldBeTrue();
        error.ShouldBeNull();
        palette.ShouldNotBeNull();
        palette.Parts["LeftArm"].ShouldBe(102);
        palette.Parts["LeftTorso"].ShouldBe(17);
    }

    [Theory]
    [InlineData("""{ "palette": { "LeftArm": 1, "RightArm": 2, "LeftLeg": 3 } }""")]
    [InlineData("""{ "palette": { "LeftArm": 1, "RightArm": 2, "LeftLeg": 3, "RightLeg": 3 } }""")]
    [InlineData("""{ "palette": { "LeftArm": 0, "RightArm": 2, "LeftLeg": 3, "RightLeg": 4 } }""")]
    [InlineData("""{ "palette": { "LeftArm": 256, "RightArm": 2, "LeftLeg": 3, "RightLeg": 4 } }""")]
    [InlineData("""{ "palette": { "LeftArm": 1, "leftarm": 2, "RightArm": 3, "LeftLeg": 4, "RightLeg": 5 } }""")]
    [InlineData("""{ "palette": { "LeftArm": 1, "RightArm": 2, "LeftLeg": 3, "RightLeg": 4, "LeftArm": 5 } }""")]
    [InlineData("""{ "palette": { "LeftArm": "102", "RightArm": 2, "LeftLeg": 3, "RightLeg": 4 } }""")]
    [InlineData("""{ "palette": { "LeftArm": 1.5, "RightArm": 2, "LeftLeg": 3, "RightLeg": 4 } }""")]
    [InlineData("""{ "palette": { "LeftArm": 1, "RightArm": 2, "LeftLeg": 3, "RightLeg": 4 }, "palette": { "LeftArm": 1, "RightArm": 2, "LeftLeg": 3, "RightLeg": 4 } }""")]
    [InlineData("""{ "palette": {} }""")]
    [InlineData("""{ "palette": null }""")]
    [InlineData("""{ "notPalette": { "LeftArm": 1, "RightArm": 2, "LeftLeg": 3, "RightLeg": 4 } }""")]
    [InlineData("""{ "palette": { "": 1, "LeftArm": 1, "RightArm": 2, "LeftLeg": 3, "RightLeg": 4 } }""")]
    [InlineData("""{ "palette": { "   ": 1, "LeftArm": 1, "RightArm": 2, "LeftLeg": 3, "RightLeg": 4 } }""")]
    [InlineData("""[]""")]
    [InlineData("null")]
    [InlineData("{ oops")]
    public void TryParse_RejectsAnInvalidPalette(string json)
    {
        var ok = UnitMaskPalette.TryParse(json, out var palette, out var error);

        ok.ShouldBeFalse();
        palette.ShouldBeNull();
        error.ShouldNotBeNullOrWhiteSpace();
    }
}
