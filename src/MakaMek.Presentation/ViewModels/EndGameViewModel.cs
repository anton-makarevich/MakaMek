using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using AsyncAwaitBestPractices.MVVM;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Utils;
using Sanet.Localization;
using Sanet.MakaMek.Presentation.Models.Logger;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.Models;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.Presentation.ViewModels;

/// <summary>
/// ViewModel for the end game summary screen
/// Displays all players, their units, and the victory status
/// </summary>
public class EndGameViewModel : BaseViewModel
{
    private readonly ILocalizationService _localizationService;
    private readonly IMechFactory _mechFactory;
    private readonly IBattleValueCalculator _battleValueCalculator;
    private readonly IGameManager? _gameManager;
    private IClientGame? _game;
    private GameEndReason _endReason;

    public EndGameViewModel(ILocalizationService localizationService, IMechFactory mechFactory,
        IBattleValueCalculator battleValueCalculator, IImageService imageService,
        IGameManager? gameManager = null)
    {
        _localizationService = localizationService;
        _mechFactory = mechFactory;
        _battleValueCalculator = battleValueCalculator;
        _gameManager = gameManager;
        ImageService = imageService;
        ReturnToMenuCommand = new AsyncCommand(ReturnToMenu);
        ShowUnitInfoCommand = new AsyncCommand<EndGameUnitViewModel>(ShowUnitInfo);
    }

    /// <summary>
    /// Image service the unit cards load their preview from. Exposed so the view can hand it to
    /// the controls it declares; the platform-specific cast stays in the view.
    /// </summary>
    public IImageService ImageService { get; }

    /// <summary>
    /// Initialize the view model with the game and end reason
    /// </summary>
    public void Initialize(IClientGame game, GameEndReason endReason)
    {
        _game = game;
        _endReason = endReason;
        InitializePlayers();
        NotifyPropertyChanged(nameof(TitleText));
        NotifyPropertyChanged(nameof(SubtitleText));
    }

    /// <summary>
    /// Gets the list of players ordered by victory status (victor first, then others)
    /// </summary>
    public ObservableCollection<EndGamePlayerViewModel> Players { get; } = [];

    /// <summary>
    /// Gets the title text for the end game screen
    /// </summary>
    public string TitleText => _endReason == GameEndReason.Victory && Players.Any(p => p.IsVictor)
        ? _localizationService.GetString("EndGame_Victory_Title")
        : _localizationService.GetString("EndGame_Title");

    /// <summary>
    /// Gets the subtitle text describing the outcome
    /// </summary>
    public string SubtitleText
    {
        get
        {
            if (_endReason != GameEndReason.Victory)
                return _localizationService.GetString($"EndGame_{_endReason}_Subtitle");

            var victor = Players.FirstOrDefault(p => p.IsVictor);
            return victor != null 
                ? string.Format(CultureInfo.InvariantCulture,
                    _localizationService.GetString("EndGame_Victory_Subtitle"), victor.Name) 
                : _localizationService.GetString("EndGame_Draw_Subtitle");
        }
    }

    /// <summary>
    /// Command to return to the main menu
    /// </summary>
    public ICommand ReturnToMenuCommand { get; }

    /// <summary>
    /// Command to show the read-only record sheet of an end game unit
    /// </summary>
    public ICommand ShowUnitInfoCommand { get; }

    public string ReturnToMenuText => _localizationService.GetString("EndGame_ReturnToMenu");

    private void InitializePlayers()
    {
        if (_game == null) return;

        // Determine the victor (player with alive units, if any)
        var alivePlayers = _game.AlivePlayers.ToList();
        var victorId = alivePlayers.Count == 1 ? alivePlayers[0].Id : (Guid?)null;
        
        Players.Clear();

        // Create view models for all players, ordered by victory status
        var playerViewModels = _game.Players
            .Select(p => new EndGamePlayerViewModel(p, p.Id == victorId, _localizationService))
            .OrderByDescending(p => p.IsVictor)
            .ThenBy(p => p.Name, StringComparer.InvariantCulture);

        foreach (var playerVm in playerViewModels)
        {
            Players.Add(playerVm);
        }
    }

    private async Task ReturnToMenu()
    {
        if (!await StopHostingAsync())
        {
            await ShowHostingShutdownFailedAsync();
            return;
        }

        // Dispose the game
        _game?.Dispose();

        // Navigate back to the main menu
        await NavigationService.NavigateToRootAsync();
    }

    private async Task<bool> StopHostingAsync()
    {
        if (_gameManager is null) return true;

        try
        {
            await _gameManager.StopHosting();
        }
        catch (Exception ex)
        {
            _game?.Logger.LogErrorStoppingHosting(ex);
            return false;
        }

        // A failed room lock returns with the relay session still active so a
        // later attempt can retry it; keep the player on this screen for that.
        return !_gameManager.IsOnlineServerRunning
            && string.IsNullOrEmpty(_gameManager.RoomCode);
    }

    private async Task ShowHostingShutdownFailedAsync()
    {
        var okAction = new UiAction
        {
            Title = _localizationService.GetString("Dialog_Ok")
        };

        await NavigationService.AskForActionAsync(
            _localizationService.GetString("Dialog_HostingShutdownFailed_Title"),
            _localizationService.GetString("Dialog_HostingShutdownFailed_Message"),
            okAction);
    }

    private async Task ShowUnitInfo(EndGameUnitViewModel? unit)
    {
        if (unit == null) return;

        // Editing makes no sense on the victory screen, so the record sheet is read-only
        var infoViewModel = new UnitInfoViewModel(
            unit.UnitData, unit.PilotData, _mechFactory, _battleValueCalculator, canEdit: false);
        infoViewModel.SetNavigationService(NavigationService);

        await NavigationService.ShowViewModelForResultAsync<UnitInfoViewModel, PilotEditResult?>(infoViewModel);
    }
}

