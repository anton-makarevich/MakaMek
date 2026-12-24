using System.Globalization;
using Avalonia.Data;
using Sanet.MakaMek.Avalonia.Converters;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Converters;

public class SquadTileAccessibleNameConverterTests
{
    private readonly SquadTileAccessibleNameConverter _sut = new();

    private object Convert(params object?[] values) =>
        _sut.Convert(values, typeof(string), null, CultureInfo.InvariantCulture);

    [Fact]
    public void Convert_WithPilotAndModel_JoinsThem()
    {
        Convert("Ann Lee 1", "MON-68", "Mongoose").ShouldBe("Ann Lee 1 MON-68");
    }

    [Fact]
    public void Convert_WithEmptyModel_UsesChassis()
    {
        Convert("Ann Lee 1", "", "Mongoose").ShouldBe("Ann Lee 1 Mongoose");
    }

    [Fact]
    public void Convert_WithoutPilot_UsesUnitLabelWithoutLeadingSpace()
    {
        Convert(null, "MON-68", "Mongoose").ShouldBe("MON-68");
    }

    [Fact]
    public void Convert_WithNoLabels_ReturnsEmptyString()
    {
        Convert(null, "", " ").ShouldBe(string.Empty);
    }

    [Fact]
    public void ConvertBack_DoesNothing()
    {
        _sut.ConvertBack(["Ann Lee 1"], typeof(object), null, CultureInfo.InvariantCulture)
            .ShouldBe(BindingOperations.DoNothing);
    }
}
