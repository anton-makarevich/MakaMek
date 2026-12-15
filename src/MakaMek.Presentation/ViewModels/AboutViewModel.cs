using System.Windows.Input;
using AsyncAwaitBestPractices.MVVM;
using Sanet.MVVM.Core.Services;
using Sanet.Localization;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.Presentation.ViewModels;

/// <summary>
/// ViewModel for the About page that displays information about the application.
/// </summary>
public class AboutViewModel : BaseViewModel
{
    private readonly ILocalizationService _localizationService;

    public AboutViewModel(IExternalNavigationService externalNavigationService, ILocalizationService localizationService)
    {
        _localizationService = localizationService;

        // Get version from entry assembly
        var assembly = GetType().Assembly;
        Version = $"v{assembly.GetName().Version?.ToString()}";

        OpenGitHubCommand = new AsyncCommand(() => externalNavigationService.OpenUrlAsync(GitHubUrl));
        OpenMegaMekCommand = new AsyncCommand(() => externalNavigationService.OpenUrlAsync(MegaMekUrl));
        OpenPiranhaGamesCommand = new AsyncCommand(() => externalNavigationService.OpenUrlAsync(PiranhaGamesUrl));
        OpenGameContentRulesCommand = new AsyncCommand(() => externalNavigationService.OpenUrlAsync(GameContentRulesUrl));
        OpenDiscordCommand = new AsyncCommand(() => externalNavigationService.OpenUrlAsync(DiscordUrl));
        OpenContactEmailCommand = new AsyncCommand(() => externalNavigationService.OpenEmailAsync(ContactEmail, $"MakaMek {Version} question"));
        OpenCalebGitHubCommand = new AsyncCommand(() => externalNavigationService.OpenUrlAsync(CalebGitHubUrl));
        OpenRemyGitHubCommand = new AsyncCommand(() => externalNavigationService.OpenUrlAsync(RemyGitHubUrl));
    }

    public string Version { get; }

    public ICommand OpenGitHubCommand { get; }
    public ICommand OpenMegaMekCommand { get; }
    public ICommand OpenPiranhaGamesCommand { get; }
    public ICommand OpenGameContentRulesCommand { get; }
    public ICommand OpenDiscordCommand { get; }
    public ICommand OpenContactEmailCommand { get; }
    public ICommand OpenCalebGitHubCommand { get; }
    public ICommand OpenRemyGitHubCommand { get; }

    // URLs
    private const string GitHubUrl = "https://github.com/anton-makarevich/MakaMek";
    private const string MegaMekUrl = "https://megamek.org";
    private const string PiranhaGamesUrl = "https://piranhagames.com";
    private const string GameContentRulesUrl = "https://www.xbox.com/en-US/developers/rules";
    private const string DiscordUrl = "https://discord.gg/tsJFnpjhd4";
    private const string ContactEmail = "anton.makarevich@gmail.com";
    private const string CalebGitHubUrl = "https://github.com/Caleb68864";
    private const string RemyGitHubUrl = "https://github.com/JoMarker";

    // Content
    public string GameDescription => _localizationService.GetString("About_GameDescription");
    public string MegaMekAttribution => _localizationService.GetString("About_MegaMekAttribution");
    public string ContactStatement => _localizationService.GetString("About_ContactStatement");
    public string FreeAndOpenSourceStatement => _localizationService.GetString("About_FreeAndOpenSourceStatement");
    public string TrademarkNotice1 => _localizationService.GetString("About_TrademarkNotice1");
    public string TrademarkNotice2 => _localizationService.GetString("About_TrademarkNotice2");
    public string GameContentRulesNotice => _localizationService.GetString("About_GameContentRulesNotice");
}