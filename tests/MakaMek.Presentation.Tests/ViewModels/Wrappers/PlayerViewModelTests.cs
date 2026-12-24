using AsyncAwaitBestPractices.MVVM;
using NSubstitute;
using Sanet.MakaMek.Core.Data.Game.Players;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.Wrappers;

public class PlayerViewModelTests
{
    [Fact]
    public async Task ShowUnitInfoCommand_ShouldInvokeShowUnitInfoDelegate_WhenUnitExists()
    {
        var showUnitInfo = Substitute.For<Func<UnitData, PilotData?, bool, Task<PilotEditResult?>>>();
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, true, showUnitInfo: showUnitInfo);
        var unitData = MechFactoryTests.CreateDummyMechData();
        await sut.AddUnit(unitData);
        var unitId = sut.Units.First().Id;

        await ((IAsyncCommand<Guid>)sut.ShowUnitInfoCommand).ExecuteAsync(unitId);

        await showUnitInfo.Received(1).Invoke(Arg.Is<UnitData>(u => u.Id == unitId), Arg.Any<PilotData?>(), Arg.Any<bool>());
    }

    [Fact]
    public async Task ShowUnitInfoCommand_ShouldNotInvokeDelegate_WhenUnitIdIsEmpty()
    {
        var showUnitInfo = Substitute.For<Func<UnitData, PilotData?, bool, Task<PilotEditResult?>>>();
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, true, showUnitInfo: showUnitInfo);

        await ((IAsyncCommand<Guid>)sut.ShowUnitInfoCommand).ExecuteAsync(Guid.Empty);

        await showUnitInfo.DidNotReceive().Invoke(Arg.Any<UnitData>(), Arg.Any<PilotData?>(), Arg.Any<bool>());
    }

    [Fact]
    public async Task ShowUnitInfoCommand_ShouldNotInvokeDelegate_WhenUnitNotFound()
    {
        var showUnitInfo = Substitute.For<Func<UnitData, PilotData?, bool, Task<PilotEditResult?>>>();
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, true, showUnitInfo: showUnitInfo);
        var unknownId = Guid.NewGuid();

        await ((IAsyncCommand<Guid>)sut.ShowUnitInfoCommand).ExecuteAsync(unknownId);

        await showUnitInfo.DidNotReceive().Invoke(Arg.Any<UnitData>(), Arg.Any<PilotData?>(), Arg.Any<bool>());
    }

    [Fact]
    public async Task ShowUnitInfoCommand_ShouldNotThrow_WhenDelegateIsNull()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, true);
        var unitData = MechFactoryTests.CreateDummyMechData();
        await sut.AddUnit(unitData);
        var unitId = sut.Units.First().Id;

        await ((IAsyncCommand<Guid>)sut.ShowUnitInfoCommand).ExecuteAsync(unitId);
    }

    [Fact]
    public async Task ShowUnitInfoCommand_ShouldPassCorrectPilotData_WhenUnitHasPilot()
    {
        var showUnitInfo = Substitute.For<Func<UnitData, PilotData?, bool, Task<PilotEditResult?>>>();
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, true, showUnitInfo: showUnitInfo);
        var unitData = MechFactoryTests.CreateDummyMechData();
        var pilotData = new PilotData();
        await sut.AddUnit(unitData, pilotData);
        var unitId = sut.Units.First().Id;

        await ((IAsyncCommand<Guid>)sut.ShowUnitInfoCommand).ExecuteAsync(unitId);

        await showUnitInfo.Received(1).Invoke(
            Arg.Is<UnitData>(u => u.Id == unitId),
            Arg.Is<PilotData>(p => p.Equals(pilotData)),
            Arg.Any<bool>());
    }

    [Fact]
    public async Task ShowUnitInfoCommand_ShouldPassDefaultPilotData_WhenUnitHasNoExplicitPilot()
    {
        var showUnitInfo = Substitute.For<Func<UnitData, PilotData?, bool, Task<PilotEditResult?>>>();
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, true, showUnitInfo: showUnitInfo);
        var unitData = MechFactoryTests.CreateDummyMechData();
        await sut.AddUnit(unitData);
        var unitId = sut.Units.First().Id;

        await ((IAsyncCommand<Guid>)sut.ShowUnitInfoCommand).ExecuteAsync(unitId);

        await showUnitInfo.Received(1).Invoke(
            Arg.Is<UnitData>(u => u.Id == unitId),
            Arg.Any<PilotData?>(),
            Arg.Any<bool>());
    }

    [Fact]
    public async Task RemoveUnitCommand_ShouldNotRemoveUnit_WhenCanRemoveUnitIsFalse()
    {
        // isLocalPlayer: false => CanRemoveUnit is false
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, false);
        var unitData = MechFactoryTests.CreateDummyMechData();
        await sut.AddUnit(unitData);
        var unitId = sut.Units.First().Id;

        await ((IAsyncCommand<Guid>)sut.RemoveUnitCommand).ExecuteAsync(unitId);

        sut.Units.Count.ShouldBe(1);
    }

    [Fact]
    public async Task RemoveUnitCommand_ShouldNotRemoveUnit_WhenUnitIdIsEmpty()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, true);
        var unitData = MechFactoryTests.CreateDummyMechData();
        await sut.AddUnit(unitData);

        await ((IAsyncCommand<Guid>)sut.RemoveUnitCommand).ExecuteAsync(Guid.Empty);

        sut.Units.Count.ShouldBe(1);
    }

    [Fact]
    public async Task RemoveUnitCommand_ShouldNotRemoveUnit_WhenUnitNotFound()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, true);
        var unitData = MechFactoryTests.CreateDummyMechData();
        await sut.AddUnit(unitData);

        await ((IAsyncCommand<Guid>)sut.RemoveUnitCommand).ExecuteAsync(Guid.NewGuid());

        sut.Units.Count.ShouldBe(1);
    }

    [Fact]
    public async Task RemoveUnitCommand_ShouldRemoveUnit_WhenUnitExists()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, true);
        var unitData = MechFactoryTests.CreateDummyMechData();
        await sut.AddUnit(unitData);
        var unitId = sut.Units.First().Id;

        await ((IAsyncCommand<Guid>)sut.RemoveUnitCommand).ExecuteAsync(unitId);

        sut.Units.ShouldBeEmpty();
    }

    [Fact]
    public async Task RemoveUnitCommand_ShouldRemovePilotData_WhenUnitIsRemoved()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, true);
        var unitData = MechFactoryTests.CreateDummyMechData();
        var pilotData = new PilotData();
        await sut.AddUnit(unitData, pilotData);
        var unitId = sut.Units.First().Id;

        await ((IAsyncCommand<Guid>)sut.RemoveUnitCommand).ExecuteAsync(unitId);

        sut.GetPilotDataForUnit(unitId).ShouldBeNull();
    }

    [Fact]
    public async Task RemoveUnitCommand_ShouldNotifyCanJoinAndCanSetReady_WhenUnitIsRemoved()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, true);
        var unitData = MechFactoryTests.CreateDummyMechData();
        await sut.AddUnit(unitData);
        var unitId = sut.Units.First().Id;

        var changedProperties = new List<string>();
        sut.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != null) changedProperties.Add(e.PropertyName);
        };

        await ((IAsyncCommand<Guid>)sut.RemoveUnitCommand).ExecuteAsync(unitId);

        changedProperties.ShouldContain(nameof(sut.CanJoin));
        changedProperties.ShouldContain(nameof(sut.CanSetReady));
    }

    [Fact]
    public async Task ExecuteShowUnitInfo_UpdatesPilot_WhenResultReturned()
    {
        var pilotData = new PilotData
        {
            FirstName = "John",
            LastName = "Doe",
            Gunnery = 4,
            Piloting = 5
        };
        var unitData = MechFactoryTests.CreateDummyMechData();
        var editedPilot = new PilotData
        {
            FirstName = "Jane",
            LastName = "Smith",
            Gunnery = 2,
            Piloting = 3
        };
        var editedResult = new PilotEditResult(unitData, editedPilot);
        var showUnitInfo = Substitute.For<Func<UnitData, PilotData?, bool, Task<PilotEditResult?>>>();
        showUnitInfo.Invoke(Arg.Any<UnitData>(), Arg.Any<PilotData?>(), Arg.Any<bool>())
            .Returns(Task.FromResult<PilotEditResult?>(editedResult));

        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, true, showUnitInfo: showUnitInfo);
        await sut.AddUnit(unitData, pilotData);
        var unitId = sut.Units.First().Id;

        await ((IAsyncCommand<Guid>)sut.ShowUnitInfoCommand).ExecuteAsync(unitId);

        var updatedPilot = sut.GetPilotDataForUnit(unitId);
        updatedPilot.ShouldNotBeNull();
        updatedPilot.Value.FirstName.ShouldBe("Jane");
        updatedPilot.Value.LastName.ShouldBe("Smith");
        updatedPilot.Value.Gunnery.ShouldBe(2);
        updatedPilot.Value.Piloting.ShouldBe(3);
    }

    [Fact]
    public async Task ExecuteShowUnitInfo_UpdatesUnitName_WhenResultContainsNewName()
    {
        var unitData = MechFactoryTests.CreateDummyMechData() with { Name = "OldName" };
        var editedUnitData = unitData with { Name = "NewName" };
        var pilotData = new PilotData();
        var editedResult = new PilotEditResult(editedUnitData, pilotData);
        var showUnitInfo = Substitute.For<Func<UnitData, PilotData?, bool, Task<PilotEditResult?>>>();
        showUnitInfo.Invoke(Arg.Any<UnitData>(), Arg.Any<PilotData?>(), Arg.Any<bool>())
            .Returns(Task.FromResult<PilotEditResult?>(editedResult));

        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, true, showUnitInfo: showUnitInfo);
        await sut.AddUnit(unitData, pilotData);
        var unitId = sut.Units.First().Id;

        await ((IAsyncCommand<Guid>)sut.ShowUnitInfoCommand).ExecuteAsync(unitId);

        sut.Units.First().DisplayName.ShouldBe("NewName");
    }

    [Fact]
    public async Task ExecuteShowUnitInfo_DoesNotUpdate_WhenResultIsNull()
    {
        var pilotData = new PilotData
        {
            FirstName = "John",
            LastName = "Doe",
            Gunnery = 4,
            Piloting = 5
        };
        var unitData = MechFactoryTests.CreateDummyMechData();
        var showUnitInfo = Substitute.For<Func<UnitData, PilotData?, bool, Task<PilotEditResult?>>>();
        showUnitInfo.Invoke(Arg.Any<UnitData>(), Arg.Any<PilotData?>(), Arg.Any<bool>())
            .Returns(Task.FromResult<PilotEditResult?>(null));

        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, true, showUnitInfo: showUnitInfo);
        await sut.AddUnit(unitData, pilotData);
        var unitId = sut.Units.First().Id;

        await ((IAsyncCommand<Guid>)sut.ShowUnitInfoCommand).ExecuteAsync(unitId);

        var pilotResult = sut.GetPilotDataForUnit(unitId);
        pilotResult.ShouldNotBeNull();
        pilotResult.Value.FirstName.ShouldBe("John");
        pilotResult.Value.LastName.ShouldBe("Doe");
    }

    [Fact]
    public async Task RemoveUnitCommand_ShouldInvokeOnUnitChanged_WhenUnitIsRemoved()
    {
        var onUnitChangedCalled = false;
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, true, onUnitChanged: () => onUnitChangedCalled = true);
        var unitData = MechFactoryTests.CreateDummyMechData();
        await sut.AddUnit(unitData);
        // Reset the flag since AddUnit also invokes onUnitChanged
        onUnitChangedCalled = false;
        var unitId = sut.Units.First().Id;

        await ((IAsyncCommand<Guid>)sut.RemoveUnitCommand).ExecuteAsync(unitId);

        onUnitChangedCalled.ShouldBeTrue();
    }

    [Fact]
    public async Task AddUnit_ShouldPassPilotData_ToUnitViewModel()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, true);
        var unitData = MechFactoryTests.CreateDummyMechData();
        var pilotData = new PilotData
        {
            FirstName = "John",
            LastName = "Doe",
            Gunnery = 3,
            Piloting = 4
        };

        await sut.AddUnit(unitData, pilotData);

        sut.Units.First().PilotName.ShouldBe("John Doe");
    }

    [Fact]
    public async Task AddUnit_ShouldSetDefaultPilotName_WhenNoPilotProvided()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, true);
        var unitData = MechFactoryTests.CreateDummyMechData();

        await sut.AddUnit(unitData);

        sut.Units.First().PilotName.ShouldBe("MechWarrior");
    }

    [Fact]
    public async Task AddUnit_ShouldUseInjectedDefaultPilotFactory_WhenNoPilotProvided()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var expectedPilot = PilotData.CreateDefaultPilot("Random", "Pilot");
        var sut = new PlayerViewModel(player, true, createDefaultPilot: () => expectedPilot);
        var unitData = MechFactoryTests.CreateDummyMechData();

        await sut.AddUnit(unitData);

        sut.Units.First().PilotName.ShouldBe("Random Pilot");
        sut.GetPilotDataForUnit(sut.Units.First().Id).ShouldBe(expectedPilot);
    }

    [Fact]
    public async Task AddUnit_ShouldBypassDefaultPilotFactory_WhenExplicitPilotProvided()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var createDefaultPilot = Substitute.For<Func<PilotData>>();
        var explicitPilot = PilotData.CreateDefaultPilot("Dialog", "Edit");
        var sut = new PlayerViewModel(player, true, createDefaultPilot: createDefaultPilot);
        var unitData = MechFactoryTests.CreateDummyMechData();

        await sut.AddUnit(unitData, explicitPilot);

        sut.Units.First().PilotName.ShouldBe("Dialog Edit");
        createDefaultPilot.DidNotReceive().Invoke();
    }

    [Fact]
    public async Task AddUnit_ShouldRequestDistinctDefaultPilots_ForEachAddedUnit()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var pilotNames = new Queue<string>(["Alpha One", "Beta Two"]);
        var sut = new PlayerViewModel(
            player,
            true,
            createDefaultPilot: () =>
            {
                var parts = pilotNames.Dequeue().Split(' ');
                return PilotData.CreateDefaultPilot(parts[0], parts[1]);
            });

        await sut.AddUnit(MechFactoryTests.CreateDummyMechData() with { Id = Guid.NewGuid() });
        await sut.AddUnit(MechFactoryTests.CreateDummyMechData() with { Id = Guid.NewGuid() });

        sut.Units.Select(u => u.PilotName).ShouldBe(["Alpha One", "Beta Two"]);
    }

    [Fact]
    public void AddUnits_ShouldPreserveSuppliedAssignments_AndNotConsumeDefaultPilotFactory()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var createDefaultPilot = Substitute.For<Func<PilotData>>();
        var sut = new PlayerViewModel(player, true, createDefaultPilot: createDefaultPilot);
        var firstUnit = MechFactoryTests.CreateDummyMechData() with { Id = Guid.NewGuid() };
        var secondUnit = MechFactoryTests.CreateDummyMechData() with { Id = Guid.NewGuid() };

        sut.AddUnits(
            [firstUnit, secondUnit],
            [
                new PilotAssignmentData
                {
                    UnitId = firstUnit.Id!.Value,
                    PilotData = PilotData.CreateDefaultPilot("First", "Pilot")
                },
                new PilotAssignmentData
                {
                    UnitId = secondUnit.Id!.Value,
                    PilotData = PilotData.CreateDefaultPilot("Second", "Pilot")
                }
            ]);

        sut.Units.Select(u => u.PilotName).ShouldBe(["First Pilot", "Second Pilot"]);
        createDefaultPilot.DidNotReceive().Invoke();
    }

    [Fact]
    public async Task UpdatePilotForUnit_ShouldRefreshUnitViewModelPilotName()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, true);
        var unitData = MechFactoryTests.CreateDummyMechData();
        var pilotData = new PilotData
        {
            FirstName = "John",
            LastName = "Doe"
        };
        await sut.AddUnit(unitData, pilotData);
        var unitId = sut.Units.First().Id;
        sut.Units.First().PilotName.ShouldBe("John Doe");

        var updatedPilot = new PilotData
        {
            FirstName = "Jane",
            LastName = "Smith"
        };
        sut.UpdatePilotForUnit(unitId, updatedPilot);

        sut.Units.First().PilotName.ShouldBe("Jane Smith");
        sut.GetPilotDataForUnit(unitId)!.Value.FirstName.ShouldBe("Jane");
        sut.GetPilotDataForUnit(unitId)!.Value.LastName.ShouldBe("Smith");
    }

    [Fact]
    public async Task ExecuteShowUnitInfo_ShouldRefreshDisplayNameAndPilotName_WhenEditResultReturned()
    {
        var pilotData = new PilotData
        {
            FirstName = "John",
            LastName = "Doe"
        };
        var unitData = MechFactoryTests.CreateDummyMechData() with { Name = "OldName" };
        var editedUnitData = unitData with { Name = "NewName" };
        var editedPilot = new PilotData
        {
            FirstName = "Jane",
            LastName = "Smith"
        };
        var editedResult = new PilotEditResult(editedUnitData, editedPilot);
        var showUnitInfo = Substitute.For<Func<UnitData, PilotData?, bool, Task<PilotEditResult?>>>();
        showUnitInfo.Invoke(Arg.Any<UnitData>(), Arg.Any<PilotData?>(), Arg.Any<bool>())
            .Returns(Task.FromResult<PilotEditResult?>(editedResult));

        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, true, showUnitInfo: showUnitInfo);
        await sut.AddUnit(unitData, pilotData);
        var unitId = sut.Units.First().Id;
        sut.Units.First().DisplayName.ShouldBe("OldName");
        sut.Units.First().PilotName.ShouldBe("John Doe");

        await ((IAsyncCommand<Guid>)sut.ShowUnitInfoCommand).ExecuteAsync(unitId);

        sut.Units.First().DisplayName.ShouldBe("NewName");
        sut.Units.First().PilotName.ShouldBe("Jane Smith");
    }

    [Fact]
    public void CanEditTint_ShouldBeTrue_ForLocalPlayerBeforeJoining()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, isLocalPlayer: true);

        sut.CanEditTint.ShouldBeTrue();
    }

    [Fact]
    public void CanEditTint_ShouldBeFalse_ForRemotePlayer()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Remote);
        var sut = new PlayerViewModel(player, isLocalPlayer: false);

        sut.CanEditTint.ShouldBeFalse();
    }

    [Fact]
    public void CanEditTint_ShouldBeFalse_AfterJoining()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, isLocalPlayer: true);

        player.Status = PlayerStatus.Joined;
        sut.RefreshStatus();

        sut.CanEditTint.ShouldBeFalse();
    }

    [Fact]
    public void RefreshStatus_ShouldNotifyCanEditTint()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, isLocalPlayer: true);
        var changedProperties = new List<string?>();
        sut.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        player.Status = PlayerStatus.Joined;
        sut.RefreshStatus();

        changedProperties.ShouldContain(nameof(PlayerViewModel.CanEditTint));
    }

    [Fact]
    public async Task ShowColorPickerCommand_ShouldInvokeDelegate_WhenTintIsEditable()
    {
        var showColorPicker = Substitute.For<Func<PlayerViewModel, Task>>();
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, isLocalPlayer: true, showColorPicker: showColorPicker);

        await ((IAsyncCommand)sut.ShowColorPickerCommand).ExecuteAsync();

        await showColorPicker.Received(1).Invoke(sut);
    }

    [Fact]
    public async Task ShowColorPickerCommand_ShouldNotInvokeDelegate_WhenPlayerHasJoined()
    {
        var showColorPicker = Substitute.For<Func<PlayerViewModel, Task>>();
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human)
        {
            Status = PlayerStatus.Joined
        };
        var sut = new PlayerViewModel(player, isLocalPlayer: true, showColorPicker: showColorPicker);

        await ((IAsyncCommand)sut.ShowColorPickerCommand).ExecuteAsync();

        await showColorPicker.DidNotReceive().Invoke(Arg.Any<PlayerViewModel>());
    }

    [Fact]
    public void UpdateTint_ShouldNormalizeAndApplyTheTintToThePlayer()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, isLocalPlayer: true);

        sut.UpdateTint("#ab12cd");

        player.Tint.ShouldBe("#AB12CD");
        sut.Tint.ShouldBe("#AB12CD");
    }

    [Fact]
    public void UpdateTint_ShouldNotifyTintChange()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, isLocalPlayer: true);
        var changedProperties = new List<string?>();
        sut.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        sut.UpdateTint("#123456");

        changedProperties.ShouldContain(nameof(PlayerViewModel.Tint));
    }

    [Fact]
    public void UpdateTint_ShouldNotifyOwner_SoTheChoiceCanBePersisted()
    {
        var onPlayerTintChanged = Substitute.For<Func<Player, Task>>();
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(
            player,
            isLocalPlayer: true,
            onPlayerTintChanged: onPlayerTintChanged);

        sut.UpdateTint("#654321");

        onPlayerTintChanged.Received(1).Invoke(player);
    }

    [Fact]
    public void UpdateTint_ShouldFallBackToTheDefaultTint_WhenTheNewValueCannotBeParsed()
    {
        var player = new Player(PlayerData.CreateDefault() with { Tint = "#112233" },
            PlayerControlType.Human);
        var sut = new PlayerViewModel(player, isLocalPlayer: true);

        sut.UpdateTint("not-a-color");

        player.Tint.ShouldBe(PlayerTint.Default);
        sut.Tint.ShouldBe(PlayerTint.Default);
    }

    [Fact]
    public void Name_ShouldReturnThePlayerName()
    {
        var player = new Player(PlayerData.CreateDefault() with { Name = "Ace" },
            PlayerControlType.Human);
        var sut = new PlayerViewModel(player, isLocalPlayer: true);

        sut.Name.ShouldBe("Ace");
    }

    [Fact]
    public void EditableName_ShouldStoreTheValue()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, isLocalPlayer: true);

        sut.EditableName = "New Name";

        sut.EditableName.ShouldBe("New Name");
    }

    [Fact]
    public void AggressivenessIndex_ShouldStoreTheValueAndNotify()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Bot);
        var sut = new PlayerViewModel(player, isLocalPlayer: false);
        var changedProperties = new List<string?>();
        sut.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        sut.AggressivenessIndex = 0.75f;

        sut.AggressivenessIndex.ShouldBe(0.75f);
        changedProperties.ShouldContain(nameof(PlayerViewModel.AggressivenessIndex));
    }

    [Theory]
    [InlineData(true, PlayerStatus.NotJoined, true)]
    [InlineData(true, PlayerStatus.Joined, false)]
    [InlineData(false, PlayerStatus.NotJoined, false)]
    public void CanSelectUnit_ShouldRequireALocalPlayerBeforeJoining(
        bool isLocalPlayer, PlayerStatus status, bool expected)
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human)
        {
            Status = status
        };
        var sut = new PlayerViewModel(player, isLocalPlayer);

        sut.CanSelectUnit.ShouldBe(expected);
    }

    [Theory]
    [InlineData(PlayerControlType.Bot, PlayerStatus.NotJoined, true)]
    [InlineData(PlayerControlType.Bot, PlayerStatus.Joined, false)]
    [InlineData(PlayerControlType.Human, PlayerStatus.NotJoined, false)]
    public void CanEditAggressiveness_ShouldRequireABotBeforeJoining(
        PlayerControlType controlType, PlayerStatus status, bool expected)
    {
        var player = new Player(PlayerData.CreateDefault(), controlType)
        {
            Status = status
        };
        var sut = new PlayerViewModel(player, isLocalPlayer: controlType != PlayerControlType.Remote);

        sut.CanEditAggressiveness.ShouldBe(expected);
    }

    [Fact]
    public void StartEditingName_ShouldCopyTheCurrentNameAndEnterEditMode()
    {
        var player = new Player(PlayerData.CreateDefault() with { Name = "Ace" },
            PlayerControlType.Human);
        var sut = new PlayerViewModel(player, isLocalPlayer: true);

        sut.StartEditingName();

        sut.IsEditingName.ShouldBeTrue();
        sut.EditableName.ShouldBe("Ace");
    }

    [Fact]
    public void StartEditingName_WhenTheNameCannotBeEdited_ShouldDoNothing()
    {
        var player = new Player(PlayerData.CreateDefault() with { Name = "Ace" },
            PlayerControlType.Human);
        var sut = new PlayerViewModel(player, isLocalPlayer: false);

        sut.StartEditingName();

        sut.IsEditingName.ShouldBeFalse();
        sut.EditableName.ShouldBe("Ace");
    }

    [Fact]
    public void SaveName_WhenTheNameIsBlank_ShouldRestoreTheCurrentName()
    {
        var onPlayerNameChanged = Substitute.For<Func<Player, Task>>();
        var player = new Player(PlayerData.CreateDefault() with { Name = "Ace" },
            PlayerControlType.Human);
        var sut = new PlayerViewModel(
            player,
            isLocalPlayer: true,
            onPlayerNameChanged: onPlayerNameChanged);
        sut.StartEditingName();
        sut.EditableName = "   ";

        sut.SaveName();

        player.Name.ShouldBe("Ace");
        sut.EditableName.ShouldBe("Ace");
        sut.IsEditingName.ShouldBeFalse();
        onPlayerNameChanged.DidNotReceive().Invoke(Arg.Any<Player>());
    }

    [Fact]
    public void CancelEditName_ShouldRestoreTheCurrentNameAndStopEditing()
    {
        var player = new Player(PlayerData.CreateDefault() with { Name = "Ace" },
            PlayerControlType.Human);
        var sut = new PlayerViewModel(player, isLocalPlayer: true);
        sut.StartEditingName();
        sut.EditableName = "Edited";

        sut.CancelEditName();

        player.Name.ShouldBe("Ace");
        sut.EditableName.ShouldBe("Ace");
        sut.IsEditingName.ShouldBeFalse();
    }

    [Fact]
    public async Task BattleValueBudget_TracksUsedRemainingAndOverBudgetThroughAddAndRemove()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, isLocalPlayer: true, calculateBattleValue: u => u.Mass);
        sut.ApplyBattleValueLimit(100);
        var unit1 = MechFactoryTests.CreateDummyMechData() with { Id = Guid.NewGuid(), Mass = 40 };
        var unit2 = MechFactoryTests.CreateDummyMechData() with { Id = Guid.NewGuid(), Mass = 60 };

        await sut.AddUnit(unit1);

        sut.UsedBattleValue.ShouldBe(40);
        sut.RemainingBattleValue.ShouldBe(60);
        sut.IsOverBattleValueBudget.ShouldBeFalse();
        sut.CanJoin.ShouldBeTrue();

        await sut.AddUnit(unit2);

        sut.UsedBattleValue.ShouldBe(100);
        sut.RemainingBattleValue.ShouldBe(0);
        sut.IsOverBattleValueBudget.ShouldBeFalse();
        sut.CanJoin.ShouldBeTrue();

        await ((IAsyncCommand<Guid>)sut.RemoveUnitCommand).ExecuteAsync(unit1.Id!.Value);

        sut.UsedBattleValue.ShouldBe(60);
        sut.RemainingBattleValue.ShouldBe(40);
        sut.CanJoin.ShouldBeTrue();

        sut.ApplyBattleValueLimit(50);

        sut.Units.Count.ShouldBe(1);
        sut.RemainingBattleValue.ShouldBe(-10);
        sut.IsOverBattleValueBudget.ShouldBeTrue();
        sut.OverBattleValueBudget.ShouldBe(10);
        sut.CanJoin.ShouldBeFalse();

        sut.ApplyBattleValueLimit(60);

        sut.IsOverBattleValueBudget.ShouldBeFalse();
        sut.CanJoin.ShouldBeTrue();

        sut.ApplyBattleValueLimit(null);

        sut.HasBattleValueLimit.ShouldBeFalse();
        sut.RemainingBattleValue.ShouldBeNull();
        sut.IsOverBattleValueBudget.ShouldBeFalse();
        sut.CanJoin.ShouldBeTrue();
    }

    [Fact]
    public void BattleValueBudget_RecomputesAndNotifiesAfterBulkAddAndClear()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, isLocalPlayer: true, calculateBattleValue: u => u.Mass);
        sut.ApplyBattleValueLimit(100);
        var changedProperties = new List<string?>();
        sut.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        sut.AddUnits(
            [
                MechFactoryTests.CreateDummyMechData() with { Id = Guid.NewGuid(), Mass = 30 },
                MechFactoryTests.CreateDummyMechData() with { Id = Guid.NewGuid(), Mass = 70 }
            ],
            []);

        sut.UsedBattleValue.ShouldBe(100);
        sut.RemainingBattleValue.ShouldBe(0);
        sut.CanJoin.ShouldBeTrue();

        changedProperties.Clear();
        sut.AddUnits([], []);

        sut.UsedBattleValue.ShouldBe(0);
        sut.RemainingBattleValue.ShouldBe(100);
        changedProperties.ShouldContain(nameof(PlayerViewModel.UsedBattleValue));
        changedProperties.ShouldContain(nameof(PlayerViewModel.CanJoin));
    }

    [Fact]
    public async Task CanJoin_ShouldRespectConnectionReadinessCallback_WhileUnitsStayEditable()
    {
        var isReady = false;
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(
            player,
            isLocalPlayer: true,
            isConnectionAvailable: () => isReady,
            calculateBattleValue: _ => 100);
        await sut.AddUnit(MechFactoryTests.CreateDummyMechData());

        sut.CanAddUnit.ShouldBeTrue();
        sut.CanJoin.ShouldBeFalse();

        isReady = true;
        sut.RefreshStatus();

        sut.CanJoin.ShouldBeTrue();
    }

    [Theory]
    [InlineData(true, 100, true)]
    [InlineData(true, null, false)]
    [InlineData(false, 100, false)]
    public void IsRandomAddVisible_ShouldDependOnCanAddUnitAndBattleValueLimit(
        bool isLocalPlayer,
        int? battleValueLimit,
        bool expected)
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(player, isLocalPlayer);

        sut.ApplyBattleValueLimit(battleValueLimit);

        sut.IsRandomAddVisible.ShouldBe(expected);
    }

    [Fact]
    public async Task AddRandomUnitsCommand_ShouldNotRunAgain_WhileTheFirstExecutionIsPending()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var completion = new TaskCompletionSource<bool>();
        var executions = 0;
        var sut = new PlayerViewModel(
            player,
            isLocalPlayer: true,
            canAddRandomUnits: _ => true,
            addRandomUnits: async _ =>
            {
                Interlocked.Increment(ref executions);
                await completion.Task;
                return true;
            });
        sut.ApplyBattleValueLimit(200);
        var command = (IAsyncCommand)sut.AddRandomUnitsCommand;

        var first = command.ExecuteAsync();
        sut.CanAddRandomUnits.ShouldBeFalse("the command is busy");
        var second = command.ExecuteAsync();
        completion.SetResult(true);
        await Task.WhenAll(first, second);

        executions.ShouldBe(1);
    }

    [Fact]
    public async Task AddRandomUnitsCommand_ShouldRepublishState_WhenFillThrows()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var sut = new PlayerViewModel(
            player,
            isLocalPlayer: true,
            canAddRandomUnits: _ => true,
            addRandomUnits: _ => Task.FromException<bool>(new InvalidOperationException("boom")));
        sut.ApplyBattleValueLimit(200);
        var notifications = new List<string>();
        sut.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != null) notifications.Add(e.PropertyName);
        };

        await Should.ThrowAsync<InvalidOperationException>(
            () => ((IAsyncCommand)sut.AddRandomUnitsCommand).ExecuteAsync());

        sut.CanAddRandomUnits.ShouldBeTrue();
        sut.HasRandomAddWarning.ShouldBeFalse();
        notifications.ShouldContain(nameof(PlayerViewModel.CanAddRandomUnits));
    }

    [Fact]
    public async Task AddRandomUnitsCommand_ShouldNotShowWarning_WhenEligibilityChangesDuringExecution()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var canAdd = true;
        var sut = new PlayerViewModel(
            player,
            isLocalPlayer: true,
            canAddRandomUnits: _ => canAdd,
            addRandomUnits: _ =>
            {
                canAdd = false;
                return Task.FromResult(false);
            });
        sut.ApplyBattleValueLimit(100);

        await ((IAsyncCommand)sut.AddRandomUnitsCommand).ExecuteAsync();

        sut.HasRandomAddWarning.ShouldBeFalse();
    }
}
