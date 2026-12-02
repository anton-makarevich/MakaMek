using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.Setup;

public class PlayerTintTests
{
    [Fact]
    public void Generate_ShouldReturnAnOpaqueUppercaseHexColor()
    {
        var tint = PlayerTint.Generate();

        tint.ShouldMatch("^#[0-9A-F]{6}$");
    }

    [Theory]
    [InlineData("#ff0000", "#FF0000")]
    [InlineData("00ff00", "#00FF00")]
    [InlineData("  #AbCdEf  ", "#ABCDEF")]
    [InlineData("#CC00FF00", "#00FF00")]
    [InlineData(null, PlayerTint.Default)]
    [InlineData("  ", PlayerTint.Default)]
    [InlineData("#12345", PlayerTint.Default)]
    [InlineData("#GGGGGG", PlayerTint.Default)]
    [InlineData("#GG123456", PlayerTint.Default)]
    [InlineData("# 12345", PlayerTint.Default)]
    public void Normalize_ShouldReturnAnOpaqueUppercaseHexColor(string? tint, string expected)
    {
        PlayerTint.Normalize(tint).ShouldBe(expected);
    }
}
