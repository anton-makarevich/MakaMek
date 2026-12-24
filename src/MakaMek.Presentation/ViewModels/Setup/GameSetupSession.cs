using System.Collections.ObjectModel;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Bots.Models;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Players;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;

namespace Sanet.MakaMek.Presentation.ViewModels.Setup;

/// <summary>
/// The shared game-setup workflow behind <see cref="NewGameViewModel"/>: the player lobby, the
/// available-unit catalogue, the local client game, the default-player cache, the setup dialogs and
/// the join/ready commands. Keeping it here means the base view model stays a thin forwarding facade
/// for both the host and the join screens instead of owning every setup collaborator itself.
/// </summary>
public sealed class GameSetupSession
{
    private readonly IUnitsLoader _unitsLoader;
    internal readonly IDispatcherService Dispatcher;
    private readonly IGameFactory _gameFactory;
    private readonly IMechFactory _mechFactory;
    private readonly IBattleValueCalculator _battleValueCalculator;
    private readonly IBotManager _botManager;
    private readonly DefaultPlayerStore _defaultPlayerStore;
    private readonly GameSetupDialogService _dialogs;
    private readonly LocalPlayerCommands _localPlayerCommands;
    private readonly RandomUnitSelector _randomUnitSelector;
    private readonly IPilotProvider _pilotProvider;
    private IReadOnlyList<UnitData> _availableUnits = [];
    private GameServerConfig _serverConfig = GameServerConfig.Unlimited;
    private int _availableUnitsLoadsInProgress;
    private readonly object _availableUnitsPublishLock = new();
    private long _availableUnitsLoadVersion;
    private long _publishedAvailableUnitsLoadVersion;

    public GameSetupSession(
        IUnitsLoader unitsLoader,
        IDispatcherService dispatcherService,
        IGameFactory gameFactory,
        IMechFactory mechFactory,
        IBattleValueCalculator battleValueCalculator,
        IBotManager botManager,
        DefaultPlayerStore defaultPlayerStore,
        GameSetupDialogService dialogs,
        LocalPlayerCommands localPlayerCommands,
        RandomUnitSelector randomUnitSelector,
        IPilotProvider pilotProvider)
    {
        _unitsLoader = unitsLoader;
        Dispatcher = dispatcherService;
        _gameFactory = gameFactory;
        _mechFactory = mechFactory;
        _battleValueCalculator = battleValueCalculator;
        _botManager = botManager;
        _defaultPlayerStore = defaultPlayerStore;
        _dialogs = dialogs;
        _localPlayerCommands = localPlayerCommands;
        _randomUnitSelector = randomUnitSelector;
        _pilotProvider = pilotProvider;
    }

    /// <summary>
    /// The local player lobby. Shared with the view model so both the host and join screens mutate
    /// the same observable collection.
    /// </summary>
    public ObservableCollection<PlayerViewModel> Players { get; } = [];

    /// <summary>
    /// The local <see cref="ClientGame"/> mirrored by the setup screen, when one has been created.
    /// </summary>
    public ClientGame? LocalGame { get; set; }

    /// <summary>
    /// The last catalogue read, projected for the available-units dialog.
    /// </summary>
    public IReadOnlyList<UnitData> AvailableUnits => Volatile.Read(ref _availableUnits);

    public int? MaxBattleValuePerPlayer => _serverConfig.MaxBattleValuePerPlayer;

    /// <summary>
    /// Whether the catalogue read is still pending; random assembly is unavailable until it finishes.
    /// </summary>
    public bool IsAvailableUnitsLoading => Volatile.Read(ref _availableUnitsLoadsInProgress) > 0;

    /// <summary>
    /// Calculates the design Battle Value for a unit data entry through the real factory and calculator.
    /// </summary>
    public int CalculateDesignBattleValue(UnitData unitData)
    {
        var unit = _mechFactory.Create(unitData);
        return _battleValueCalculator.CalculateBattleValue(unit).Total;
    }

    /// <summary>
    /// The lobby session's pilot provider; shared by every local player in this session.
    /// </summary>
    internal IPilotProvider PilotProvider => _pilotProvider;

    /// <summary>
    /// Applies the server configuration shown on this screen and refreshes every player's budget.
    /// Staged units are kept even when they no longer fit; joining stays blocked until they do.
    /// </summary>
    public void ApplyServerConfig(GameServerConfig config)
    {
        _serverConfig = config;
        foreach (var player in Players)
        {
            player.ApplyBattleValueLimit(config.MaxBattleValuePerPlayer);
        }
    }

    internal GameSetupDialogService Dialogs => _dialogs;

    internal IGameFactory GameFactory => _gameFactory;

    internal IBotManager BotManager => _botManager;

    /// <summary>
    /// Whether a player has joined or is ready. Such a lobby must not be re-created.
    /// </summary>
    public bool HasJoinedPlayers =>
        Players.Any(p => p.Player.Status is PlayerStatus.Joined or PlayerStatus.Ready);

    /// <summary>
    /// Whether every player has units and is ready. Connection health is the screen's concern.
    /// </summary>
    public bool AllPlayersReady =>
        Players.Count > 0 && Players.All(p => p.Units.Count > 0 && p.Player.Status == PlayerStatus.Ready);

    /// <summary>
    /// Reads the unit catalogue, replacing the previous snapshot.
    /// </summary>
    public async Task LoadAvailableUnitsAsync()
    {
        var loadVersion = Interlocked.Increment(ref _availableUnitsLoadVersion);
        if (Interlocked.Increment(ref _availableUnitsLoadsInProgress) == 1)
        {
            this.RefreshPlayersRandomAddStateOnUiThread();
        }
        try
        {
            var units = await _unitsLoader.LoadUnits();
            PublishAvailableUnits(loadVersion, units);
        }
        finally
        {
            if (Interlocked.Decrement(ref _availableUnitsLoadsInProgress) == 0)
            {
                this.RefreshPlayersRandomAddStateOnUiThread();
            }
        }
    }

    private void PublishAvailableUnits(long loadVersion, IReadOnlyList<UnitData> units)
    {
        lock (_availableUnitsPublishLock)
        {
            if (loadVersion <= _publishedAvailableUnitsLoadVersion) return;

            Volatile.Write(ref _availableUnits, units);
            _publishedAvailableUnitsLoadVersion = loadVersion;
        }
    }

    /// <summary>
    /// Whether random assembly may be offered to this player right now. Every check is repeated when
    /// the command executes, because the lobby can change while the button is being clicked.
    /// </summary>
    public bool CanAddRandomUnits(PlayerViewModel? playerVm) =>
        playerVm is { IsLocalPlayer: true }
        && playerVm.Status == PlayerStatus.NotJoined
        && MaxBattleValuePerPlayer.HasValue
        && !IsAvailableUnitsLoading
        && AvailableUnits.Count > 0
        && (playerVm.RemainingBattleValue ?? 0) > 0;

    /// <summary>
    /// Fills the player's remaining design-BV budget with randomly selected units. Staged units are
    /// preserved and every addition goes through <see cref="PlayerViewModel.AddUnit"/> so pilots,
    /// notifications and the eventual join payload stay on the normal setup path.
    /// </summary>
    /// <returns><c>false</c> when no positive-BV unit fits the remaining budget.</returns>
    public async Task<bool> AddRandomUnitsAsync(PlayerViewModel? playerVm)
    {
        if (!CanAddRandomUnits(playerVm)) return false;

        var catalogue = AvailableUnits;
        var remainingBudget = playerVm!.RemainingBattleValue!.Value;
        var selections = await Task.Run(
            () => _randomUnitSelector.SelectUnits(catalogue, CalculateDesignBattleValue, remainingBudget));
        if (selections.Count == 0) return false;

        var addedAny = false;
        foreach (var selection in selections)
        {
            if (!CanAddRandomUnits(playerVm)) break;

            var remainingBattleValue = playerVm.RemainingBattleValue ?? 0;
            if (selection.BattleValue <= 0 || selection.BattleValue > remainingBattleValue) break;

            await playerVm.AddUnit(selection.Unit, battleValue: selection.BattleValue);
            addedAny = true;
        }

        return addedAny;
    }

    internal void RefreshPlayersRandomAddState()
    {
        foreach (var player in Players)
        {
            player.RefreshRandomAddState();
        }
    }

    /// <summary>
    /// Adds a player to the lobby, building the view model through the derived screen's factory.
    /// </summary>
    public Task AddPlayerAsync(
        PlayerData? playerData,
        PlayerControlType controlType,
        Func<Player, bool, PlayerViewModel> createPlayerViewModel,
        bool canAddPlayer)
    {
        if (!canAddPlayer) return Task.CompletedTask;
        var isDefaultPlayer = playerData != null;

        // Generate a vibrant random tint for a fresh player.
        playerData ??= PlayerData.CreateDefault().WithRandomTint();

        var newPlayer = new Player(playerData.Value, controlType, Guid.NewGuid());
        var playerVm = createPlayerViewModel(newPlayer, isDefaultPlayer);
        playerVm.ApplyBattleValueLimit(_serverConfig.MaxBattleValuePerPlayer);
        Players.Add(playerVm);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Removes a removable player from the lobby.
    /// </summary>
    public Task RemovePlayerAsync(PlayerViewModel? playerVm)
    {
        if (playerVm?.IsRemovable != true) return Task.CompletedTask;

        Players.Remove(playerVm);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Adds the cached/created default player when the screen allows it. Admission is evaluated again
    /// after the cache read because the lobby may have filled up while it was pending.
    /// </summary>
    /// <returns><c>true</c> when a player was actually added.</returns>
    public async Task<bool> AddDefaultPlayerAsync(
        Func<Player, bool, PlayerViewModel> createPlayerViewModel,
        Func<bool> canAddPlayer)
    {
        if (!canAddPlayer()) return false;

        var defaultPlayer = await _defaultPlayerStore.LoadOrCreateAsync(LocalGame?.Logger);
        if (!canAddPlayer()) return false;

        await AddPlayerAsync(defaultPlayer, PlayerControlType.Human, createPlayerViewModel, canAddPlayer: true);
        return true;
    }

    /// <summary>
    /// Persists the default player so the next launch reuses its name and tint.
    /// </summary>
    public Task SaveDefaultPlayerAsync(PlayerData playerData) =>
        _defaultPlayerStore.SaveAsync(playerData, LocalGame?.Logger);

    /// <summary>
    /// Publishes the local player's join (and registers its bot when it is one).
    /// </summary>
    public void PublishJoinCommand(PlayerViewModel playerVm)
    {
        if (LocalGame == null) return;

        _ = _localPlayerCommands.PublishJoin(LocalGame, playerVm);
    }

    /// <summary>
    /// Publishes the local player's ready status.
    /// </summary>
    public void PublishSetReadyCommand(PlayerViewModel playerVm)
    {
        if (LocalGame == null) return;

        LocalGame.PublishSetReady(playerVm);
    }

}

