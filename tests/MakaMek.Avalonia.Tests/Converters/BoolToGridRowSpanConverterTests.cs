using System.Globalization;
using Avalonia.Data;
using Sanet.MakaMek.Avalonia.Converters;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Converters;

public class BoolToGridRowSpanConverterTests
{
    private readonly BoolToGridRowSpanConverter _sut = new();

    [Fact]
    public void Convert_WithTrue_ReturnsSingleRow()
    {
        var result = _sut.Convert(true, typeof(int), null, CultureInfo.InvariantCulture);

        result.ShouldBe(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    [InlineData("not a bool")]
    public void Convert_WithFalseOrNonBool_ReturnsTwoRows(object? value)
    {
        var result = _sut.Convert(value, typeof(int), null, CultureInfo.InvariantCulture);

        result.ShouldBe(2);
    }

    [Fact]
    public void ConvertBack_ReturnsDoNothing()
    {
        var result = _sut.ConvertBack(1, typeof(bool), null, CultureInfo.InvariantCulture);

        result.ShouldBe(BindingOperations.DoNothing);
    }
}
