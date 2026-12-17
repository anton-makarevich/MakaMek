using System.Globalization;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Avalonia.Converters;
using Sanet.MakaMek.Core.Models.Units;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Converters;

public class UnitStatusTextConverterTests
{
    private readonly ILocalizationService _localizationService;
    private readonly UnitStatusTextConverter _sut;

    public UnitStatusTextConverterTests()
    {
        _localizationService = Substitute.For<ILocalizationService>();
        _sut = new UnitStatusTextConverter(_localizationService);
    }

    [Fact]
    public void Convert_NotDeployed_ReturnsLocalizedText()
    {
        _localizationService.GetString("UnitStatus_NotDeployed").Returns("Not Deployed");

        var result = _sut.Convert(UnitStatus.NotDeployed, typeof(string), null, CultureInfo.InvariantCulture);

        result.ShouldBe("Not Deployed");
    }

    [Fact]
    public void Convert_ActiveProne_CombinesLocalizedFlags()
    {
        _localizationService.GetString("UnitStatus_Active").Returns("Active");
        _localizationService.GetString("UnitStatus_Prone").Returns("Prone");

        var result = _sut.Convert(UnitStatus.Active | UnitStatus.Prone, typeof(string), null, CultureInfo.InvariantCulture);

        result.ShouldBe("Active, Prone");
    }

    [Fact]
    public void Convert_Destroyed_ReturnsLocalizedText()
    {
        _localizationService.GetString("UnitStatus_Destroyed").Returns("Destroyed");

        var result = _sut.Convert(UnitStatus.Destroyed, typeof(string), null, CultureInfo.InvariantCulture);

        result.ShouldBe("Destroyed");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not a status")]
    [InlineData(123)]
    public void Convert_InvalidInput_ReturnsLocalizedNone(object? invalidInput)
    {
        _localizationService.GetString("UnitStatus_None").Returns("None");

        var result = _sut.Convert(invalidInput, typeof(string), null, CultureInfo.InvariantCulture);

        result.ShouldBe("None");
    }

    [Fact]
    public void ConvertBack_ThrowsNotImplementedException()
    {
        Should.Throw<NotImplementedException>(() =>
            _sut.ConvertBack("Destroyed", typeof(UnitStatus), null, CultureInfo.InvariantCulture));
    }
}
