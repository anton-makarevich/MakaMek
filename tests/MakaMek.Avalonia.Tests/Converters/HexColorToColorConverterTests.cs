using System.Globalization;
using Avalonia.Media;
using Sanet.MakaMek.Avalonia.Converters;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Converters;

public class HexColorToColorConverterTests
{
    private readonly HexColorToColorConverter _sut = new();

    [Theory]
    [InlineData("#FF0000", 255, 0, 0)]
    [InlineData("#00FF00", 0, 255, 0)]
    [InlineData("#0000FF", 0, 0, 255)]
    [InlineData("#123456", 0x12, 0x34, 0x56)]
    public void Convert_ValidHexColor_ReturnsTheColor(string hexColor, byte r, byte g, byte b)
    {
        var result = _sut.Convert(hexColor, typeof(Color), null, CultureInfo.InvariantCulture);

        var color = result.ShouldBeOfType<Color>();
        color.R.ShouldBe(r);
        color.G.ShouldBe(g);
        color.B.ShouldBe(b);
        color.A.ShouldBe((byte)255);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-color")]
    [InlineData("#12345")]
    public void Convert_InvalidInput_FallsBackToWhite(string? invalidInput)
    {
        var result = _sut.Convert(invalidInput, typeof(Color), null, CultureInfo.InvariantCulture);

        result.ShouldBe(Colors.White);
    }

    [Fact]
    public void Convert_NonStringValue_FallsBackToWhite()
    {
        var result = _sut.Convert(123, typeof(Color), null, CultureInfo.InvariantCulture);

        result.ShouldBe(Colors.White);
    }

    [Theory]
    [InlineData(255, 0, 0, "#FF0000")]
    [InlineData(0x12, 0x34, 0x56, "#123456")]
    public void ConvertBack_Color_ReturnsTheOpaqueHexTint(byte r, byte g, byte b, string expected)
    {
        var result = _sut.ConvertBack(Color.FromRgb(r, g, b), typeof(string), null,
            CultureInfo.InvariantCulture);

        result.ShouldBe(expected);
    }

    [Fact]
    public void ConvertBack_DropsTheAlphaComponent()
    {
        var result = _sut.ConvertBack(Color.FromArgb(0x80, 0x12, 0x34, 0x56), typeof(string), null,
            CultureInfo.InvariantCulture);

        result.ShouldBe("#123456");
    }

    [Fact]
    public void ConvertBack_NonColorValue_FallsBackToWhite()
    {
        var result = _sut.ConvertBack("#123456", typeof(string), null, CultureInfo.InvariantCulture);

        result.ShouldBe("#FFFFFF");
    }
}
