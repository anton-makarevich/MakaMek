using AsyncAwaitBestPractices.MVVM;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.BattleMapChildren;
using Sanet.MakaMek.Services;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.BattleMapChildren;

public class SquadNavigationViewModelTests
{
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();
    private readonly IClientGame _game = Substitute.For<IClientGame>();
    private readonly List<IUnit> _units = [];
    private readonly List<IUnit> _focused = [];
    private readonly List<IUnit> _selectionRequests = [];
    private IPlayer _player;
    private IUiState _state;
    private IUnit? _selected;
    private bool _isCatchingUp;
    private bool _acceptSelection = true;
    private bool _hasPresentedPhaseStepState = true;

    public SquadNavigationViewModelTests()
    {
        _player = CreatePlayer("Player1", PlayerControlType.Human);
        var localPlayerIds = new List<Guid> { _player.Id };
        _game.LocalPlayers.Returns(localPlayerIds);
        _game.CanActivePlayerAct.Returns(true);
        _state = CreateEndState();
    }

    private IPlayer CreatePlayer(string name, PlayerControlType controlType)
    {
        var player = Substitute.For<IPlayer>();
        player.Id.Returns(Guid.NewGuid());
        player.Name.Returns(name);
        player.Tint.Returns("#FF0000");
        player.ControlType.Returns(controlType);
        player.Units.Returns(_units);
        return player;
    }

    private IUnit AddUnit()
    {
        var unit = Substitute.For<IUnit>();
        unit.Id.Returns(Guid.NewGuid());
        unit.Owner.Returns(_player);
        _units.Add(unit);
        return unit;
    }

    /// <summary>
    /// A state that allows browsing any live unit, which is the end-phase behaviour.
    /// </summary>
    private IUiState CreateEndState()
    {
        var viewModel = TestHelpers.BattleMapViewModelTestFactory.Create(
            Substitute.For<IImageService>(),
            Substitute.For<ITerrainAssetService>(),
            _localizationService,
            Substitute.For<IDispatcherService>(),
            Substitute.For<IRulesProvider>(),
            Substitute.For<IPlatformService>(),
            Substitute.For<ICombatUiStateFactory>(),
            Substitute.For<ICommandPublisher>(),
            Substitute.For<ILogger<BattleMapViewModel>>());
        return new EndState(viewModel);
    }

    /// <summary>
    /// A state that is neither the end phase nor a concrete action phase, so it reaches the
    /// player/ownership checks and the switch fallback of the availability rules.
    /// </summary>
    private IUiState CreateControllableState()
    {
        var state = Substitute.For<IUiState>();
        state.IsPresentationCatchingUp.Returns(false);
        state.Game.Returns(_game);
        state.CanSelectUnit(Arg.Any<IUnit>()).Returns(true);
        _game.PhaseStepState.Returns(new PhaseStepState(PhaseNames.End, _player, 0));
        return state;
    }

    private SquadNavigationViewModel CreateSut()
    {
        var sut = new SquadNavigationViewModel(
            () => _state,
            () => _selected,
            () => _hasPresentedPhaseStepState
                ? new PhaseStepState(PhaseNames.End, _player, _units.Count)
                : null,
            () => _game,
            () => _isCatchingUp,
            unit =>
            {
                _selectionRequests.Add(unit!);
                if (_acceptSelection) _selected = unit;
            });
        sut.FocusUnit = _focused.Add;
        return sut;
    }

    [Fact]
    public void LocalUnits_IsEmpty_BeforeAnyLocalPlayerJoins()
    {
        _game.LocalPlayers.Returns([]);
        var sut = CreateSut();

        sut.LocalUnits.ShouldBeEmpty();
        sut.IsSquadStatusBarVisible.ShouldBeFalse();
        sut.IsNextAvailableUnitVisible.ShouldBeFalse();
    }

    [Fact]
    public void LocalUnits_ListsTheActiveLocalPlayersUnits()
    {
        var unit = AddUnit();
        var sut = CreateSut();

        sut.LocalUnits.ShouldBe([unit]);
        sut.IsSquadStatusBarVisible.ShouldBeTrue();
        sut.IsNextAvailableUnitVisible.ShouldBeTrue();
    }

    [Fact]
    public void LocalUnits_IsHidden_ForARemotePlayersTurn()
    {
        _player = CreatePlayer("Remote", PlayerControlType.Remote);
        AddUnit();
        var sut = CreateSut();

        sut.LocalUnits.ShouldBeEmpty();
        sut.IsSquadStatusBarVisible.ShouldBeFalse();
    }

    [Fact]
    public void LocalUnits_IsHidden_ForABotTurn()
    {
        _player = CreatePlayer("Bot", PlayerControlType.Bot);
        AddUnit();
        var sut = CreateSut();

        sut.LocalUnits.ShouldBeEmpty();
        sut.IsSquadStatusBarVisible.ShouldBeFalse();
    }

    [Fact]
    public void LocalUnits_IsANewList_EachTimeItIsRead()
    {
        AddUnit();
        var sut = CreateSut();

        sut.LocalUnits.ShouldNotBeSameAs(sut.LocalUnits);
    }

    [Fact]
    public void LocalUnits_IsEmpty_WhenNoPhaseStepStateIsPresented()
    {
        AddUnit();
        var sut = CreateSut();
        _hasPresentedPhaseStepState = false;

        sut.LocalUnits.ShouldBeEmpty();
        sut.IsSquadStatusBarVisible.ShouldBeFalse();
    }

    [Fact]
    public async Task SelectNextAvailableUnit_CyclesThroughTheSquadAndFocusesEachUnit()
    {
        var first = AddUnit();
        var second = AddUnit();
        var sut = CreateSut();

        await sut.SelectNextAvailableUnit();
        _selected.ShouldBe(first);
        _focused.ShouldBe([first]);

        await sut.SelectNextAvailableUnit();
        _selected.ShouldBe(second);
        _focused.ShouldBe([first, second]);

        await sut.SelectNextAvailableUnit();
        _selected.ShouldBe(first);
        _focused.ShouldBe([first, second, first]);
    }

    [Fact]
    public async Task SelectNextAvailableUnit_SkipsShutdownAndOutOfCommissionUnits()
    {
        var available = AddUnit();
        var shutdown = AddUnit();
        shutdown.IsShutdown.Returns(true);
        var destroyed = AddUnit();
        destroyed.IsOutOfCommission.Returns(true);
        var sut = CreateSut();

        await sut.SelectNextAvailableUnit();
        _selected.ShouldBe(available);

        await sut.SelectNextAvailableUnit();
        _selected.ShouldBe(available);
        _focused.ShouldBe([available, available]);
    }

    [Fact]
    public async Task SelectNextAvailableUnit_DoesNothing_WhenTheSquadIsEmpty()
    {
        var sut = CreateSut();

        await sut.SelectNextAvailableUnit();

        _selectionRequests.ShouldBeEmpty();
        sut.IsNextAvailableUnitVisible.ShouldBeFalse();
    }

    [Fact]
    public async Task SelectNextAvailableUnit_DoesNothing_WhileCatchingUp()
    {
        AddUnit();
        var sut = CreateSut();
        _isCatchingUp = true;

        await sut.SelectNextAvailableUnit();

        _selectionRequests.ShouldBeEmpty();
    }

    [Fact]
    public async Task SelectNextAvailableUnit_WhenTheOnlyUnitIsSelected_FocusesWithoutSelectingAgain()
    {
        var unit = AddUnit();
        _selected = unit;
        var sut = CreateSut();

        await sut.SelectNextAvailableUnit();

        _selectionRequests.ShouldBeEmpty();
        _focused.ShouldBe([unit]);
    }

    [Fact]
    public void SelectSquadUnit_SelectsAndFocusesTheUnit()
    {
        var unit = AddUnit();
        var sut = CreateSut();

        sut.SelectSquadUnit(unit);

        _selectionRequests.ShouldBe([unit]);
        _focused.ShouldBe([unit]);
    }

    [Fact]
    public void SelectSquadUnit_WhenTheUnitIsAlreadySelected_FocusesOnly()
    {
        var unit = AddUnit();
        _selected = unit;
        var sut = CreateSut();

        sut.SelectSquadUnit(unit);

        _selectionRequests.ShouldBeEmpty();
        _focused.ShouldBe([unit]);
    }

    [Fact]
    public void SelectSquadUnit_WithNoUnit_DoesNothing()
    {
        var sut = CreateSut();

        sut.SelectSquadUnit(null);

        _selectionRequests.ShouldBeEmpty();
        _focused.ShouldBeEmpty();
    }

    [Fact]
    public void SelectSquadUnit_WhileCatchingUp_DoesNothing()
    {
        var unit = AddUnit();
        var sut = CreateSut();
        _isCatchingUp = true;

        sut.SelectSquadUnit(unit);

        _selectionRequests.ShouldBeEmpty();
    }

    [Fact]
    public void SelectSquadUnit_WhenTheStateRefusesTheUnit_DoesNotFocusIt()
    {
        var unit = AddUnit();
        var sut = CreateSut();
        _acceptSelection = false;

        sut.SelectSquadUnit(unit);

        _selectionRequests.ShouldBe([unit]);
        _focused.ShouldBeEmpty();
    }

    [Fact]
    public void SelectSquadUnitCommand_CanExecute_OnlyForAnAvailableUnit()
    {
        var available = AddUnit();
        var shutdown = AddUnit();
        shutdown.IsShutdown.Returns(true);
        var sut = CreateSut();

        sut.SelectSquadUnitCommand.CanExecute(available).ShouldBeTrue();
        sut.SelectSquadUnitCommand.CanExecute(shutdown).ShouldBeFalse();
        sut.SelectSquadUnitCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public async Task NextAvailableUnitCommand_SelectsTheNextUnit()
    {
        var unit = AddUnit();
        var sut = CreateSut();

        await ((AsyncCommand)sut.NextAvailableUnitCommand).ExecuteAsync();

        _selected.ShouldBe(unit);
    }

    [Fact]
    public async Task SelectNextAvailableUnit_WithoutFocusCallback_StillSelectsTheUnit()
    {
        var unit = AddUnit();
        var sut = CreateSut();
        sut.FocusUnit = null;

        await sut.SelectNextAvailableUnit();

        _selected.ShouldBe(unit);
    }

    [Fact]
    public void IsNextAvailableUnitVisible_IsFalse_WhenTheActivePlayerCannotAct()
    {
        AddUnit();
        _state = CreateControllableState();
        _game.CanActivePlayerAct.Returns(false);
        var sut = CreateSut();

        sut.IsNextAvailableUnitVisible.ShouldBeFalse();
    }

    [Fact]
    public void IsNextAvailableUnitVisible_IsFalse_WhenTheUnitBelongsToAnotherPlayer()
    {
        var unit = AddUnit();
        var otherPlayer = CreatePlayer("Other", PlayerControlType.Human);
        unit.Owner.Returns(otherPlayer);
        _state = CreateControllableState();
        var sut = CreateSut();

        sut.IsNextAvailableUnitVisible.ShouldBeFalse();
    }

    [Fact]
    public void IsNextAvailableUnitVisible_IsFalse_WhenTheUnitHasNoOwner()
    {
        var unit = AddUnit();
        unit.Owner.Returns((IPlayer?)null);
        _state = CreateControllableState();
        var sut = CreateSut();

        sut.IsNextAvailableUnitVisible.ShouldBeFalse();
    }

    [Fact]
    public void IsNextAvailableUnitVisible_IsFalse_ForAStateWithoutNavigationRules()
    {
        AddUnit();
        _state = CreateControllableState();
        var sut = CreateSut();

        sut.IsNextAvailableUnitVisible.ShouldBeFalse();
    }
}
