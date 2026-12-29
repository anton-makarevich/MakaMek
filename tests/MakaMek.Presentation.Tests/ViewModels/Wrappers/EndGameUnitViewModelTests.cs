using NSubstitute;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.Localization;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.Wrappers;

public class EndGameUnitViewModelTests
{
    private readonly MechFactory _mechFactory;
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();

    public EndGameUnitViewModelTests()
    {
        _mechFactory = new MechFactory(
            new TotalWarfareRulesProvider(),
            new ClassicBattletechComponentProvider(),
            Substitute.For<ILocalizationService>());
    }

    private Mech CreateMech()
    {
        var mechData = MechFactoryTests.CreateDummyMechData();
        return _mechFactory.Create(mechData);
    }

    [Fact]
    public void Constructor_ShouldInitializeProperties()
    {
        // Arrange
        var mech = CreateMech();
        _localizationService.GetString("UnitStatus_NotDeployed").Returns("Not Deployed");

        // Act
        var sut = new EndGameUnitViewModel(mech, _localizationService);

        // Assert
        sut.Name.ShouldBe(mech.Name);
        sut.Chassis.ShouldBe(mech.Chassis);
        sut.Model.ShouldBe(mech.Model);
        sut.Tonnage.ShouldBe(mech.Tonnage);
        sut.WeightClass.ShouldBe(mech.Class.ToString());
        sut.Status.ShouldBe("Not Deployed");
        sut.UnitData.Chassis.ShouldBe(mech.Chassis);
    }

    [Fact]
    public void Status_ShouldBeLocalizedActiveProne_WhenDeployedAndProne()
    {
        // Arrange
        var mech = CreateMech();
        mech.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);
        mech.AssignPilot(new MechWarrior("Test", "Pilot"));
        mech.SetProne();
        _localizationService.GetString("UnitStatus_Active").Returns("Active");
        _localizationService.GetString("UnitStatus_Prone").Returns("Prone");

        // Act
        var sut = new EndGameUnitViewModel(mech, _localizationService);

        // Assert
        sut.Status.ShouldBe("Active, Prone");
    }

    [Fact]
    public void IsDestroyed_ShouldBeTrue_WhenUnitIsDestroyed()
    {
        // Arrange
        var mech = CreateMech();
        mech.MarkDestroyed();
        _localizationService.GetString("UnitStatus_Destroyed").Returns("Destroyed");

        // Act
        var sut = new EndGameUnitViewModel(mech, _localizationService);

        // Assert
        sut.IsDestroyed.ShouldBeTrue();
        sut.IsAlive.ShouldBeFalse();
        sut.Status.ShouldBe("Destroyed");
    }

    [Fact]
    public void IsAlive_ShouldBeTrue_WhenUnitIsNotDestroyed()
    {
        // Arrange
        var mech = CreateMech();

        // Act
        var sut = new EndGameUnitViewModel(mech);

        // Assert
        sut.IsAlive.ShouldBeTrue();
        sut.IsDestroyed.ShouldBeFalse();
    }

    [Fact]
    public void PilotName_ShouldReturnPilotName_WhenPilotExists()
    {
        // Arrange
        var mech = CreateMech();
        var pilot = new MechWarrior("Test", "Pilot");
        typeof(Unit).GetProperty("Pilot")!.SetValue(mech, pilot);

        // Act
        var sut = new EndGameUnitViewModel(mech);

        // Assert
        sut.PilotName.ShouldBe("Test Pilot");
    }

    [Fact]
    public void PilotName_ShouldBeNull_WhenNoPilot()
    {
        // Arrange
        var mech = CreateMech();

        // Act
        var sut = new EndGameUnitViewModel(mech);

        // Assert
        sut.PilotName.ShouldBeNull();
    }

    [Fact]
    public void PilotData_ShouldBeCaptured_WhenUnitHasPilot()
    {
        // Arrange
        var mech = CreateMech();
        var pilot = new MechWarrior("Test", "Pilot");
        typeof(Unit).GetProperty("Pilot")!.SetValue(mech, pilot);

        // Act
        var sut = new EndGameUnitViewModel(mech);

        // Assert
        sut.PilotData.ShouldNotBeNull();
        sut.PilotData!.Value.FirstName.ShouldBe("Test");
        sut.PilotData.Value.LastName.ShouldBe("Pilot");
    }

    [Fact]
    public void PilotData_ShouldBeNull_WhenUnitHasNoPilot()
    {
        // Arrange
        var mech = CreateMech();

        // Act
        var sut = new EndGameUnitViewModel(mech);

        // Assert
        sut.PilotData.ShouldBeNull();
    }

    [Fact]
    public void CardViewModel_ShouldExposeUnitName_WhenUnitHasNoPilot()
    {
        // Arrange
        var mech = CreateMech();
        var localizationService = Substitute.For<ILocalizationService>();
        localizationService.GetString("UnitItem_NoPilot").Returns("No Pilot");

        // Act
        var sut = new EndGameUnitViewModel(mech, localizationService);

        // Assert
        sut.CardViewModel.ShouldNotBeNull();
        sut.CardViewModel.UnitData.ShouldBe(sut.UnitData);
        sut.CardViewModel.Chassis.ShouldBe(mech.Chassis);
        sut.CardViewModel.Model.ShouldBe(mech.Model);
        sut.CardViewModel.PilotName.ShouldBe("No Pilot");
    }

    [Fact]
    public void CardViewModel_ShouldExposePilotName_WhenUnitHasPilot()
    {
        // Arrange
        var mech = CreateMech();
        var pilot = new MechWarrior("Test", "Pilot");
        typeof(Unit).GetProperty("Pilot")!.SetValue(mech, pilot);

        // Act
        var sut = new EndGameUnitViewModel(mech, Substitute.For<ILocalizationService>());

        // Assert
        sut.CardViewModel.PilotName.ShouldBe("Test Pilot");
    }

    [Fact]
    public void IsPilotDead_ShouldBeTrue_WhenPilotIsDead()
    {
        // Arrange
        var mech = CreateMech();
        var pilot = new MechWarrior("Test", "Pilot");
        // Kill the pilot by applying enough hits
        for (var i = 0; i < 6; i++)
        {
            pilot.Hit();
        }
        typeof(Unit).GetProperty("Pilot")!.SetValue(mech, pilot);

        // Act
        var sut = new EndGameUnitViewModel(mech);

        // Assert
        sut.IsPilotDead.ShouldBeTrue();
    }

    [Fact]
    public void IsPilotDead_ShouldBeFalse_WhenNoPilot()
    {
        // Arrange
        var mech = CreateMech();

        // Act
        var sut = new EndGameUnitViewModel(mech);

        // Assert
        sut.IsPilotDead.ShouldBeFalse();
    }

    [Fact]
    public void IsPilotUnconscious_ShouldBeTrue_WhenPilotIsUnconscious()
    {
        // Arrange
        var mech = CreateMech();
        var pilot = new MechWarrior("Test", "Pilot");
        // Make pilot unconscious by applying hits and knocking unconscious
        for (int i = 0; i < 3; i++)
        {
            pilot.Hit();
        }
        pilot.KnockUnconscious(1);
        typeof(Unit).GetProperty("Pilot")!.SetValue(mech, pilot);

        // Act
        var sut = new EndGameUnitViewModel(mech);

        // Assert
        sut.IsPilotUnconscious.ShouldBeTrue();
    }

    [Fact]
    public void IsPilotUnconscious_ShouldBeFalse_WhenPilotIsConscious()
    {
        // Arrange
        var mech = CreateMech();
        var pilot = new MechWarrior("Test", "Pilot");
        typeof(Unit).GetProperty("Pilot")!.SetValue(mech, pilot);

        // Act
        var sut = new EndGameUnitViewModel(mech);

        // Assert
        sut.IsPilotUnconscious.ShouldBeFalse();
    }

    [Fact]
    public void IsPilotUnconscious_ShouldBeFalse_WhenNoPilot()
    {
        // Arrange
        var mech = CreateMech();

        // Act
        var sut = new EndGameUnitViewModel(mech);

        // Assert
        sut.IsPilotUnconscious.ShouldBeFalse();
    }

    [Fact]
    public void DamageSnapshot_ShouldBeCapturedInTheConstructor()
    {
        // Arrange
        var mech = CreateMech();
        var leftArm = mech.Parts[PartLocation.LeftArm];
        leftArm.ApplyDamage(1, Sanet.MakaMek.Core.Models.Units.HitDirection.Front);

        // Act
        var sut = new EndGameUnitViewModel(mech);
        leftArm.BlowOff();

        // Assert
        sut.DamageSnapshot.IsPristine.ShouldBeFalse();
        var arm = sut.DamageSnapshot.Parts.First(part => part.Location == PartLocation.LeftArm);
        arm.IsDestroyed.ShouldBeFalse("the snapshot was taken before the arm was blown off");
        arm.CurrentArmor.ShouldBeLessThan(arm.MaxArmor);
    }

    [Fact]
    public void DamageSnapshot_ShouldBePristine_ForAnUndamagedUnit()
    {
        var sut = new EndGameUnitViewModel(CreateMech());

        sut.DamageSnapshot.IsPristine.ShouldBeTrue();
    }

    [Fact]
    public void WeightClass_ShouldReturnCorrectClass()
    {
        // Arrange
        var mech = CreateMech();

        // Act
        var sut = new EndGameUnitViewModel(mech);

        // Assert
        sut.WeightClass.ShouldBe(mech.Class.ToString());
    }
}

