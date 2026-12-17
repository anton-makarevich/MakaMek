using System.Collections.ObjectModel;
using System.Windows.Input;
using AsyncAwaitBestPractices;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Players;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Presentation.Models.Logger;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.Presentation.ViewModels;

/// <summary>
/// Shared setup screen: the player lobby, the available-unit catalogue, the local client game and the
/// join/ready commands. The workflow lives in <see cref="GameSetupSession"/>; this type forwards the
/// derived screens' template hooks to it so the host and join view models only add their own
/// transport-specific behaviour.
/// </summary>
public abstract class NewGameViewModel : BaseViewModel
{
    private readonly GameSetupSession _session;
    protected ILogger Logger { get; }

    /// <summary>
    /// The local player lobby, shared with the setup session.
    /// </summary>
    protected ObservableCollection<PlayerViewModel> PlayerCollection => _session.Players;

    public ICommand? AddPlayerCommand { get; protected set; }
    public ICommand? AddBotCommand { get; protected set; }
    public ICommand RemovePlayerCommand { get; }

    /// <summary>
    /// Creates the setup screen around its lobby session, which the composition root provides so both
    /// setup screens share the same construction path.
    /// </summary>
    protected NewGameViewModel(
        GameSetupSession session,
        IImageService imageService,
        ILogger logger)
    {
        Logger = logger;
        _session = session;
        ImageService = imageService;

        RemovePlayerCommand = SetupCommands.CreateRemovePlayerCommand(RemovePlayer);
        AddPlayerCommand = SetupCommands.CreatePlayerCommand(() => AddPlayer());
        AddBotCommand = SetupCommands.CreatePlayerCommand(() => AddPlayer(controlType: PlayerControlType.Bot));
    }

    /// <summary>
    /// The number of players currently in the lobby.
    /// </summary>
    protected int PlayerCount => PlayerCollection.Count;

    /// <summary>
    /// A materialised snapshot of the lobby players, safe to iterate without observing the
    /// collection type.
    /// </summary>
    protected PlayerViewModel[] PlayerSnapshot => [.. PlayerCollection];

    /// <summary>
    /// Runs a fire-and-forget operation, logging a failure through the screen logger.
    /// </summary>
    protected void RunInBackground(Func<Task> operation, string errorMessage) =>
        operation().SafeFireAndForget(ex => Logger.LogErrorInBackgroundOperation(errorMessage, ex));

    /// <summary>
    /// Image service the lobby unit cards load their preview from. Exposed so the views can
    /// hand it to the controls they declare; the platform-specific cast stays in the view.
    /// </summary>
    public IImageService ImageService { get; }

    // Common command handlers with a template method pattern
    internal void HandleServerCommand(IGameCommand command) =>
        _session.Dispatch(command, HandleCommandInternal);

    // Template method to be implemented by derived classes
    protected abstract Task HandleCommandInternal(IGameCommand command);

    /// <summary>
    /// Publishes the local player's join when this screen may publish commands.
    /// </summary>
    protected void PublishJoinCommand(PlayerViewModel playerVm)
    {
        if (!playerVm.IsLocalPlayer || !CanPublishCommands) return;

        _session.PublishJoinCommand(playerVm);
    }

    /// <summary>
    /// Publishes the local player's ready status when this screen may publish commands.
    /// </summary>
    protected void PublishSetReadyCommand(PlayerViewModel playerVm)
    {
        if (!playerVm.IsLocalPlayer || !CanPublishCommands) return;

        _session.PublishSetReadyCommand(playerVm);
    }

    // Common properties
    public ObservableCollection<PlayerViewModel> Players => PlayerCollection;

    internal ClientGame? LocalGame => _session.LocalGame;

    /// <summary>
    /// The shared setup session, used by the derived screens to wire their coordinators.
    /// </summary>
    protected GameSetupSession Session => _session;

    // Abstract/virtual properties to be implemented by derived classes
    public abstract bool CanPublishCommands { get; }
    public virtual bool CanAddPlayer => (IsConnectedReady || PlayerCount == 0) && PlayerCount < 4;

    /// <summary>
    /// Whether the screen is connected enough to add another player.
    /// </summary>
    protected virtual bool IsConnectedReady => true;

    public virtual bool IsHost => false;

    public virtual bool IsBattleValueLimitEnabled
    {
        get => false;
        set { }
    }

    public virtual int BattleValueLimit
    {
        get => GameServerConfig.DefaultBattleValueLimit;
        set { }
    }

    public virtual bool CanEditBattleValueLimit => false;

    public virtual string BattleValueSettingsSummary => string.Empty;

    public bool IsServerConfigSynchronized => _session.IsServerConfigSynchronized;

    public bool IsConfigSynchronizing => IsConnectedReady && !_session.IsServerConfigSynchronized;

    // Common player creation logic with a template method pattern
    protected virtual Task AddPlayer(PlayerData? playerData = null, PlayerControlType controlType = PlayerControlType.Human)
    {
        var result = _session.AddPlayerAsync(playerData, controlType, CreatePlayerViewModel, CanAddPlayer);
        NotifyPropertyChanged(nameof(CanAddPlayer));
        OnPlayersChanged();
        return result;
    }

    /// <summary>
    /// Hook for derived screens that expose player-dependent state.
    /// </summary>
    protected virtual void OnPlayersChanged()
    {
    }

    // Template method for creating player view models with appropriate callbacks
    protected virtual PlayerViewModel CreatePlayerViewModel(Player player, bool isDefaultPlayer = false) =>
        new(
            player,
            isLocalPlayer: true,
            PublishJoinCommand,
            PublishSetReadyCommand,
            ShowAvailableUnitsTable,
            ShowUnitInfo,
            OnPlayersChanged,
            isDefaultPlayer
                ? OnDefaultPlayerNameChanged
                : null,
            isDefaultPlayer,
            () => IsConnectedReady && _session.IsServerConfigSynchronized,
            showColorPicker: ShowColorPicker,
            onPlayerTintChanged: isDefaultPlayer
                ? OnDefaultPlayerTintChanged
                : null,
            calculateBattleValue: _session.CalculateDesignBattleValue);

    /// <summary>
    /// Removes a player from the game setup
    /// </summary>
    /// <param name="playerVm">The player to remove</param>
    /// <returns>Task representing the async operation</returns>
    protected virtual Task RemovePlayer(PlayerViewModel? playerVm)
    {
        var result = _session.RemovePlayerAsync(playerVm);
        NotifyPropertyChanged(nameof(CanAddPlayer));
        OnPlayersChanged();
        return result;
    }

    public override void AttachHandlers()
    {
        base.AttachHandlers();
        _session.LoadAvailableUnitsAsync().SafeFireAndForget(ex => Logger.LogErrorLoadingAvailableUnits(ex));

        // Auto-add default player
        if (Players.Count == 0)
            AddDefaultPlayer().SafeFireAndForget(
                ex => Logger.LogErrorAddingDefaultPlayer(ex)
                );
    }

    /// <summary>
    /// Adds the default player automatically when the view loads, then raises the same notifications as
    /// <see cref="AddPlayer"/> because the lobby state changed.
    /// </summary>
    private async Task AddDefaultPlayer()
    {
        var added = await _session.AddDefaultPlayerAsync(CreatePlayerViewModel, () => CanAddPlayer);
        if (!added) return;

        NotifyPropertyChanged(nameof(CanAddPlayer));
        OnPlayersChanged();
    }

    /// <summary>
    /// Handles player name changes for the default player
    /// </summary>
    protected Task OnDefaultPlayerNameChanged(Player updatedPlayer) =>
        _session.SaveDefaultPlayerAsync(updatedPlayer.ToData());

    /// <summary>
    /// Persists the tint chosen by the default player so the next session starts with it.
    /// </summary>
    protected Task OnDefaultPlayerTintChanged(Player updatedPlayer) =>
        _session.SaveDefaultPlayerAsync(updatedPlayer.ToData());

    public IReadOnlyList<UnitData> AvailableUnits => _session.AvailableUnits;

    protected Task ShowAvailableUnitsTable(PlayerViewModel playerVm) =>
        _session.ShowAvailableUnitsTableAsync(NavigationService, playerVm);

    protected Task ShowColorPicker(PlayerViewModel playerVm) =>
        _session.ShowColorPickerAsync(NavigationService, playerVm);

    protected Task<PilotEditResult?> ShowUnitInfo(UnitData unitData, PilotData? pilotData,
        bool canEdit = false) =>
        _session.ShowUnitInfoAsync(NavigationService, unitData, pilotData, canEdit);
}


