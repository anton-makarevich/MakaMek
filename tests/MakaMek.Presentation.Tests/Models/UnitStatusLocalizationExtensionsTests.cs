using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Presentation.Models;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models;

public class UnitStatusLocalizationExtensionsTests
{
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();

    [Fact]
    public void ToLocalizedString_NotDeployed_MapsToSingleFlagKey()
    {
        _localizationService.GetString("UnitStatus_NotDeployed").Returns("Not Deployed");

        var result = UnitStatus.NotDeployed.ToLocalizedString(_localizationService);

        result.ShouldBe("Not Deployed");
    }

    [Fact]
    public void ToLocalizedString_ActiveProne_JoinsLocalizedFlagsInEnumOrder()
    {
        _localizationService.GetString("UnitStatus_Active").Returns("Active");
        _localizationService.GetString("UnitStatus_Prone").Returns("Prone");

        var result = (UnitStatus.Active | UnitStatus.Prone).ToLocalizedString(_localizationService);

        result.ShouldBe("Active, Prone");
    }

    [Fact]
    public void ToLocalizedString_Destroyed_MapsToDestroyedKey()
    {
        _localizationService.GetString("UnitStatus_Destroyed").Returns("Destroyed");

        var result = UnitStatus.Destroyed.ToLocalizedString(_localizationService);

        result.ShouldBe("Destroyed");
    }

    [Fact]
    public void ToLocalizedString_CompositeFlags_JoinsLocalizedFlagsInEnumOrder()
    {
        _localizationService.GetString("UnitStatus_Shutdown").Returns("Shutdown");
        _localizationService.GetString("UnitStatus_Prone").Returns("Prone");
        _localizationService.GetString("UnitStatus_Immobile").Returns("Immobile");

        var result = (UnitStatus.Shutdown | UnitStatus.Prone | UnitStatus.Immobile)
            .ToLocalizedString(_localizationService);

        result.ShouldBe("Shutdown, Prone, Immobile");
    }

    [Fact]
    public void ToLocalizedString_None_MapsToNoneKey()
    {
        _localizationService.GetString("UnitStatus_None").Returns("None");

        var result = UnitStatus.None.ToLocalizedString(_localizationService);

        result.ShouldBe("None");
    }

    [Fact]
    public void ToLocalizedString_NullService_Throws()
    {
        Should.Throw<ArgumentNullException>(() =>
            UnitStatus.Active.ToLocalizedString(null!));
    }
}
