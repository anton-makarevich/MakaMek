using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Game.Players;

public class PlayerTests
{
    private readonly MechFactory _mechFactory = new MechFactory(
        new TotalWarfareRulesProvider(),
        new ClassicBattletechComponentProvider(),
        Substitute.For<ILocalizationService>());
    
    private Unit CreateMech()
    {
        var unitData = MechFactoryTests.CreateDummyMechData();
        unitData.Id = Guid.NewGuid();
        return _mechFactory.Create(unitData);
    }
    
    private static LocationHitData CreateHitDataForLocation(PartLocation partLocation,
        int damage,
        int[]? aimedShotRoll = null,
        int[]? locationRoll = null)
    {
        return new LocationHitData(
        [
            new LocationDamageData(partLocation,
                damage-1,
                1,
                false)
        ], aimedShotRoll??[], locationRoll??[], partLocation);
    }
    
    [Fact]
    public void Constructor_ShouldInitializeProperties()
    {
        // Arrange
        var id = Guid.NewGuid();
        const string name = "Test Player";
        const string tint = "#FF0000";
        
        // Act
        var player = new Player(id, name, PlayerControlType.Human, tint);
        
        // Assert
        player.Id.ShouldBe(id);
        player.Name.ShouldBe(name);
        player.Tint.ShouldBe(tint);
        player.Status.ShouldBe(PlayerStatus.NotJoined);
        player.Units.ShouldBeEmpty();
        player.CanAct.ShouldBeFalse();
        player.ControlType.ShouldBe(PlayerControlType.Human);
    }
    
    [Fact]
    public void Constructor_WithDefaultTint_ShouldUseWhite()
    {
        // Arrange
        var id = Guid.NewGuid();
        const string name = "Test Player";
        
        // Act
        var player = new Player(id, name, PlayerControlType.Human);
        
        // Assert
        player.Tint.ShouldBe("#ffffff");
    }
    
    [Fact]
    public void Constructor_WithPlayerData_ShouldInitializeProperties()
    {
        // Arrange
        var playerData = new PlayerData
        {
            Id = Guid.NewGuid(),
            Name = "Test Player From Data",
            Tint = "#00FF00"
        };
        
        // Act
        var player = new Player(playerData, PlayerControlType.Human);
        
        // Assert
        player.Id.ShouldBe(playerData.Id);
        player.Name.ShouldBe(playerData.Name);
        player.Tint.ShouldBe(playerData.Tint);
        player.Status.ShouldBe(PlayerStatus.NotJoined);
        player.Units.ShouldBeEmpty();
        player.CanAct.ShouldBeFalse();
        player.ControlType.ShouldBe(PlayerControlType.Human);
    }
    
    [Fact]
    public void Constructor_WithPlayerDataAndIdOverride_ShouldUseOverrideForId()
    {
        // Arrange
        var playerData = new PlayerData
        {
            Id = Guid.NewGuid(),
            Name = "Test Player From Data",
            Tint = "#00FF00"
        };
        var idOverride = Guid.NewGuid();
        
        // Act
        var player = new Player(playerData, PlayerControlType.Human, idOverride);
        
        // Assert
        player.Id.ShouldBe(idOverride);
    }

    [Fact]
    public void AddUnit_ShouldAddUnitToCollection()
    {
        // Arrange
        var player = new Player(Guid.NewGuid(), "Test Player", PlayerControlType.Human);
        var unit = CreateMech();
        
        // Act
        player.AddUnit(unit);
        
        // Assert
        player.Units.Count.ShouldBe(1);
        player.Units.First().ShouldBe(unit);
    }

    [Fact]
    public void AddUnit_ShouldSetUnitOwner()
    {
        // Arrange
        var player = new Player(Guid.NewGuid(), "Test Player", PlayerControlType.Human);
        var unit = CreateMech();
        
        // Act
        player.AddUnit(unit);
        
        // Assert
        unit.Owner.ShouldBe(player);
    }
    
    [Fact]
    public void AddUnit_ShouldAllowPlayerToAct()
    {
        // Arrange
        var player = new Player(Guid.NewGuid(), "Test Player", PlayerControlType.Human);
        var unit = CreateMech();
        
        // Act
        player.AddUnit(unit);
        
        // Assert
        player.CanAct.ShouldBeTrue();
    }
    
    [Fact]
    public void Status_ShouldBeSettable()
    {
        // Arrange
        var player = new Player(Guid.NewGuid(), "Test Player", PlayerControlType.Human)
        {
            // Act
            Status = PlayerStatus.Joined
        };

        // Assert
        player.Status.ShouldBe(PlayerStatus.Joined);
    }
    
    [Fact]
    public void Name_ShouldBeSettable()
    {
        // Arrange
        var player = new Player(Guid.NewGuid(), "Original Name", PlayerControlType.Human);
        const string newName = "Updated Name";
        
        // Act
        player.Name = newName;
        
        // Assert
        player.Name.ShouldBe(newName);
    }

    [Fact]
    public void Units_ShouldBeReadOnly()
    {
        // Arrange
        var player = new Player(Guid.NewGuid(), "Test Player", PlayerControlType.Human);
        var unit = CreateMech();
        
        // Act
        player.AddUnit(unit);
        
        // Assert
        player.Units.ShouldBeAssignableTo<IReadOnlyList<Unit>>();
    }

    [Fact]
    public void AliveUnits_ShouldReturnOnlyOperationalUnits()
    {
        var player = new Player(Guid.NewGuid(), "Test Player", PlayerControlType.Human);
        var aliveUnit = CreateMech();
        var destroyedUnit = CreateMech();
        // Destroy the head of the destroyed unit
        destroyedUnit.ApplyDamage([CreateHitDataForLocation(PartLocation.Head, 100)], HitDirection.Front);
        var pilotlessUnit = CreateMech();
        pilotlessUnit.AssignPilot(new MechWarrior("John", "Doe"));
        pilotlessUnit.Pilot!.Kill();
        player.AddUnit(aliveUnit);
        player.AddUnit(destroyedUnit);
        player.AddUnit(pilotlessUnit);
        player.AliveUnits.ShouldBe([aliveUnit]);
    }
}
