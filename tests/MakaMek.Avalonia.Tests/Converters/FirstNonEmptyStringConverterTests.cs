using System.Globalization;
using Avalonia.Data;
using Sanet.MakaMek.Avalonia.Converters;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Converters;

public class FirstNonEmptyStringConverterTests
{
    private readonly FirstNonEmptyStringConverter _sut = new();

    private object Convert(params object?[] values) =>
        _sut.Convert(values, typeof(string), null, CultureInfo.InvariantCulture);

    [Fact]
    public void Convert_WithNonEmptyFirstValue_ReturnsFirstValue()
    {
        Convert("MON-68", "Mongoose").ShouldBe("MON-68");
    }

    [Fact]
    public void Convert_WithEmptyFirstValue_ReturnsNextNonEmptyValue()
    {
        Convert("", "Mongoose").ShouldBe("Mongoose");
    }

    [Fact]
    public void Convert_WithWhitespaceFirstValue_ReturnsNextNonEmptyValue()
    {
        Convert("   ", "Mongoose").ShouldBe("Mongoose");
    }

    [Fact]
    public void Convert_WithNoNonEmptyString_ReturnsEmptyString()
    {
        Convert(null, "", " ").ShouldBe(string.Empty);
    }

    [Fact]
    public void ConvertBack_DoesNothing()
    {
        _sut.ConvertBack(["MON-68"], typeof(object), null, CultureInfo.InvariantCulture)
            .ShouldBe(BindingOperations.DoNothing);
    }
}
