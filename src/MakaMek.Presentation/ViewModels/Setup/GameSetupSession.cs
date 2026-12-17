using System.Collections.ObjectModel;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Bots.Models;
using Sanet.MakaMek.Bots.Services;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Players;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Services.Transport;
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
    private List<UnitData> _availableUnits = [];
    private GameServerConfig _serverConfig = GameServerConfig.Unlimited;
    private bool _isServerConfigSynchronized = true;
    private bool _isHostSession = true;

    public GameSetupSession(
        IUnitsLoader unitsLoader,
        IDispatcherService dispatcherService,
        IGameFactory gameFactory,
        IMechFactory mechFactory,
        IBattleValueCalculator battleValueCalculator,
        IBotManager botManager,
        DefaultPlayerStore defaultPlayerStore,
        GameSetupDialogService dialogs,
        LocalPlayerCommands localPlayerCommands)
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
    public IReadOnlyList<UnitData> AvailableUnits => _availableUnits;

    public GameServerConfig ServerConfig => _serverConfig;

    public int? MaxBattleValuePerPlayer => _serverConfig.MaxBattleValuePerPlayer;

    public bool IsServerConfigSynchronized => _isServerConfigSynchronized;

    public bool IsHostSession => _isHostSession;

    /// <summary>
    /// Calculates the design Battle Value for a unit data entry through the real factory and calculator.
    /// </summary>
    public int CalculateDesignBattleValue(UnitData unitData)
    {
        var unit = _mechFactory.Create(unitData);
        return _battleValueCalculator.CalculateBattleValue(unit).Total;
    }

    public void InitializeHostSession()
    {
        _isHostSession = true;
        _serverConfig = GameServerConfig.Unlimited;
        _isServerConfigSynchronized = true;
        RefreshPlayerBattleValueBudgets(notifyStatus: false);
        LocalGame?.ApplyHostServerConfig(_serverConfig);
    }

    public void InitializeJoinClientSession()
    {
        _isHostSession = false;
        _serverConfig = GameServerConfig.Unlimited;
        _isServerConfigSynchronized = false;
        RefreshPlayerBattleValueBudgets(notifyStatus: true);
    }

    public void ApplyHostServerConfig(GameServerConfig config)
    {
        if (!_isHostSession) return;

        _serverConfig = config;
        _isServerConfigSynchronized = true;
        RefreshPlayerBattleValueBudgets(notifyStatus: false);
        LocalGame?.ApplyHostServerConfig(config);
    }

    public void ApplyServerConfigSnapshot(GameServerConfig config)
    {
        var becameSynchronized = !_isServerConfigSynchronized;
        _serverConfig = config;
        _isServerConfigSynchronized = true;
        RefreshPlayerBattleValueBudgets(notifyStatus: becameSynchronized);
    }

    internal GameSetupDialogService Dialogs => _dialogs;

    private void RefreshPlayerBattleValueBudgets(bool notifyStatus)
    {
        foreach (var player in Players)
        {
            player.ApplyBattleValueLimit(_serverConfig.MaxBattleValuePerPlayer);
            if (notifyStatus)
            {
                player.RefreshStatus();
            }
        }
    }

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
    public async Task LoadAvailableUnitsAsync() =>
        _availableUnits = await _unitsLoader.LoadUnits();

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
        playerData ??= PlayerData.CreateDefault() with { Tint = PlayerTint.Generate() };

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

    /// <summary>
    /// Creates the local <see cref="ClientGame"/> via <see cref="IGameFactory"/>, constructs a
    /// <see cref="DecisionEngineProvider"/> for it, and initializes the <see cref="IBotManager"/>.
    /// Any previously created local game is disposed first so the setup is safe to run repeatedly.
    /// </summary>
    public ClientGame CreateAndInitializeLocalGame(
        ICommandPublisher publisher,
        Guid? serverGameId = null)
    {
        if (LocalGame != null)
        {
            LocalGame.Dispose();
            LocalGame = null;
        }

        var localGame = _gameFactory.CreateClientGame(publisher, serverGameId);
        LocalGame = localGame;
        if (_isHostSession)
        {
            localGame?.ApplyHostServerConfig(_serverConfig);
        }
        _botManager.Initialize(localGame, new DecisionEngineProvider(localGame));
        return localGame;
    }

}

