using AsyncAwaitBestPractices.MVVM;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Sanet.MakaMek.Assets.Configuration;
using Sanet.MakaMek.Assets.ResourceProviders;
using Sanet.MakaMek.Assets.Services;
using Sanet.Transport.SignalR.Client.Relay;
using Sanet.Localization;
using Sanet.MakaMek.TestHelpers;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Settings;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.Services;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels;

public class SettingsViewModelTests
{
    private readonly IFileCachingService _fileCachingService = Substitute.For<IFileCachingService>();
    private readonly IUnitCachingService _unitCachingService = Substitute.For<IUnitCachingService>();
    private readonly ITerrainAssetService _terrainAssetService = Substitute.For<ITerrainAssetService>();
    private readonly IRelayHubConfigurationProvider _hubConfigurationProvider = Substitute.For<IRelayHubConfigurationProvider>();
    private readonly IRelayRoomClient _relayRoomClient = Substitute.For<IRelayRoomClient>();
    private readonly IAssetProviderConfigurationProvider _assetProviderConfigurationProvider = Substitute.For<IAssetProviderConfigurationProvider>();
    private readonly ILocalizationService _localizationService = TestLocalizationService.Create();
    private readonly IDispatcherService _dispatcherService = Substitute.For<IDispatcherService>();
    private ILogger<SettingsViewModel> _logger = null!;
    private readonly ILogger<HubSettingsService> _hubLogger = Substitute.For<ILogger<HubSettingsService>>();
    private readonly ILogger<AssetProviderSettingsService> _assetProviderLogger = Substitute.For<ILogger<AssetProviderSettingsService>>();
    private GamePresentationService _gamePresentation = null!;
    private SettingsViewModel _sut = null!;

    private static async Task WaitFor(Func<bool> condition, int timeoutMs = 1000, int intervalMs = 50)
    {
        var start = DateTime.UtcNow;
        while (!condition())
        {
            if ((DateTime.UtcNow - start).TotalMilliseconds > timeoutMs)
                throw new TimeoutException("Condition not met within timeout");
            await Task.Delay(intervalMs);
        }
    }

    private void CreateSut(ILogger<SettingsViewModel>? logger = null)
    {
        _logger = logger ?? Substitute.For<ILogger<SettingsViewModel>>();
        var assetLoadingViewModel = new AssetLoadingViewModel(
            _unitCachingService,
            _terrainAssetService,
            _localizationService,
            _dispatcherService,
            Substitute.For<ILogger<AssetLoadingViewModel>>(),
            _assetProviderConfigurationProvider,
            Substitute.For<IResourceStreamProviderFactory>());
        _gamePresentation = new GamePresentationService(
            _fileCachingService,
            Substitute.For<ILogger<GamePresentationService>>());
        _sut = new SettingsViewModel(
            _localizationService,
            assetLoadingViewModel,
            new HubSettingsService(
                _hubConfigurationProvider,
                _relayRoomClient,
                _localizationService,
                _hubLogger),
            new AssetProviderSettingsService(
                _assetProviderConfigurationProvider,
                _unitCachingService,
                _terrainAssetService,
                _localizationService,
                _assetProviderLogger),
            _gamePresentation,
            new AssetCacheService(_fileCachingService, _unitCachingService, _terrainAssetService),
            _logger);
    }

    [Fact]
    public void Constructor_ShouldInitializeClearCacheCommand()
    {
        // Arrange
        CreateSut();

        // Assert
        _sut.ClearCacheCommand.ShouldNotBeNull();
    }

    [Fact]
    public void DataSectionTitle_ShouldReturnLocalizedString()
    {
        // Arrange
        CreateSut();

        // Act
        var result = _sut.DataSectionTitle;

        // Assert
        result.ShouldBe("Data");
    }

    [Fact]
    public void ClearCacheButton_ShouldReturnLocalizedString()
    {
        // Arrange
        CreateSut();

        // Act
        var result = _sut.ClearCacheButton;

        // Assert
        result.ShouldBe("Clear Cache");
    }

    [Fact]
    public void GameSectionLabels_ShouldReturnLocalizedStrings()
    {
        // Arrange
        CreateSut();

        // Assert
        _sut.GameSectionTitle.ShouldBe("Game");
        _sut.UnitAnimationEnabledLabel.ShouldBe("Unit animations");
        _sut.UnitAnimationDurationLabel.ShouldBe("Movement animation length");
        _sut.UnitAnimationAssetsNote.ShouldBe(
            "Animation requires unit assets packaged with movement frames.");
    }

    [Fact]
    public void UnitAnimationSettings_ShouldDefaultToEnabledAndThreeSeconds()
    {
        // Arrange
        CreateSut();

        // Assert
        _sut.IsUnitAnimationEnabled.ShouldBeTrue();
        _sut.UnitAnimationDuration.ShouldBe(3);
        _sut.UnitAnimationDurationValue.ShouldBe("3 s");
    }

    [Fact]
    public async Task IsUnitAnimationEnabled_ShouldUpdateTheSettingAndPersistIt()
    {
        // Arrange
        CreateSut();

        // Act
        _sut.IsUnitAnimationEnabled = false;
        await _gamePresentation.EnsureLoadedAsync();

        // Assert
        _sut.IsUnitAnimationEnabled.ShouldBeFalse();
        _gamePresentation.UnitAnimation.IsEnabled.ShouldBeFalse();
        await _fileCachingService.Received(1).SaveToCache(
            Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<string?>());
    }

    [Fact]
    public void UnitAnimationDuration_ShouldClampToTheSliderRangeAndPersist()
    {
        // Arrange
        CreateSut();

        // Act
        _sut.UnitAnimationDuration = 4;
        var inRange = _sut.UnitAnimationDuration;
        _sut.UnitAnimationDuration = 9;
        var clamped = _sut.UnitAnimationDuration;

        // Assert
        inRange.ShouldBe(4);
        clamped.ShouldBe(5);
        _gamePresentation.UnitAnimation.DurationSeconds.ShouldBe(5);
        _sut.UnitAnimationDurationValue.ShouldBe("5 s");
    }

    [Fact]
    public async Task AttachHandlers_ShouldLoadPersistedUnitAnimationSettings()
    {
        // Arrange
        var content = System.Text.Encoding.UTF8.GetBytes(
            "{\"IsEnabled\":true,\"DurationSeconds\":2}");
        _fileCachingService.TryGetCachedFile("GamePresentationSettings").Returns(content);
        CreateSut();

        // Act
        _sut.AttachHandlers();

        // Assert
        await WaitFor(() => _sut.IsUnitAnimationEnabled);
        _sut.UnitAnimationDuration.ShouldBe(2);
        _sut.UnitAnimationDurationValue.ShouldBe("2 s");
    }

    [Fact]
    public async Task ClearCacheCommand_ShouldClearAllCaches()
    {
        // Arrange
        _unitCachingService.GetAvailableModels().Returns([]);
        _terrainAssetService.GetLoadedBiomes().Returns([]);
        CreateSut();

        // Act
        await ((IAsyncCommand)_sut.ClearCacheCommand).ExecuteAsync();

        // Assert
        await _fileCachingService.Received(1).ClearCache();
        await _unitCachingService.Received(1).ClearCache();
        await _terrainAssetService.Received(1).ClearCache();
    }

    [Fact]
    public async Task ClearCacheCommand_ShouldSetIsBusyToTrueDuringExecution()
    {
        // Arrange
        _fileCachingService.ClearCache().Returns(Task.Delay(100));
        _unitCachingService.GetAvailableModels().Returns([]);
        _terrainAssetService.GetLoadedBiomes().Returns([]);
        CreateSut();

        // Act
        var task = ((IAsyncCommand)_sut.ClearCacheCommand).ExecuteAsync();
        
        // Assert
        _sut.IsBusy.ShouldBeTrue();
        await task;
        _sut.IsBusy.ShouldBeFalse();
    }

    [Fact]
    public async Task ClearCacheCommand_ShouldUpdateDataStatusToClearing()
    {
        // Arrange
        _fileCachingService.ClearCache().Returns(Task.Delay(100));
        _unitCachingService.GetAvailableModels().Returns([]);
        _terrainAssetService.GetLoadedBiomes().Returns([]);
        CreateSut();

        // Act
        var task = ((IAsyncCommand)_sut.ClearCacheCommand).ExecuteAsync();
        
        // Assert
        _sut.DataStatus.ShouldBe("Clearing cache...");
        await task;
    }

    [Fact]
    public async Task ClearCacheCommand_ShouldUpdateDataStatusToClearedAfterSuccess()
    {
        // Arrange
        _unitCachingService.GetAvailableModels().Returns([]);
        _terrainAssetService.GetLoadedBiomes().Returns([]);
        CreateSut();

        // Act
        await ((IAsyncCommand)_sut.ClearCacheCommand).ExecuteAsync();

        // Assert
        _sut.DataStatus.ShouldBe("Cache cleared successfully");
    }

    [Fact]
    public async Task ClearCacheCommand_ShouldSetIsBusyToFalseAfterCompletion()
    {
        // Arrange
        _unitCachingService.GetAvailableModels().Returns([]);
        _terrainAssetService.GetLoadedBiomes().Returns([]);
        CreateSut();

        // Act
        await ((IAsyncCommand)_sut.ClearCacheCommand).ExecuteAsync();

        // Assert
        _sut.IsBusy.ShouldBeFalse();
    }

    [Fact]
    public async Task ClearCacheCommand_WhenExceptionThrown_ShouldLogError()
    {
        // Arrange
        _fileCachingService.ClearCache().Returns(Task.FromException(new Exception("Test error")));
        CreateSut();

        // Act
        await ((IAsyncCommand)_sut.ClearCacheCommand).ExecuteAsync();

        // Assert
        _logger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("Failed to clear cache")),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>()!);
    }

    [Fact]
    public async Task ClearCacheCommand_ShouldZeroCachedCountOnAllProviders()
    {
        // Arrange
        SetupAssetProviders([
            Provider("p1"),
            new AssetProviderConfigData("p2", ProviderType.Bucket, AssetType.Hexes, "h1", IsActive: true, IsDefault: true, SortOrder: 1)
        ]);
        _unitCachingService.GetCachedCount("p1").Returns(5);
        _terrainAssetService.GetCachedCount("p2").Returns(3);
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 2);
        _sut.AssetProviders.First(p => p.Id == "p1").CachedCount.ShouldBe(5);
        _sut.AssetProviders.First(p => p.Id == "p2").CachedCount.ShouldBe(3);

        // Act
        await ((IAsyncCommand)_sut.ClearCacheCommand).ExecuteAsync();

        // Assert
        _sut.AssetProviders.First(p => p.Id == "p1").CachedCount.ShouldBe(0);
        _sut.AssetProviders.First(p => p.Id == "p2").CachedCount.ShouldBe(0);
    }

    [Fact]
    public async Task ClearCacheCommand_WhenExceptionThrown_ShouldSetIsBusyToFalse()
    {
        // Arrange
        _fileCachingService.ClearCache().Returns(Task.FromException(new Exception("Test error")));
        CreateSut();

        // Act
        await ((IAsyncCommand)_sut.ClearCacheCommand).ExecuteAsync();

        // Assert
        _sut.IsBusy.ShouldBeFalse();
    }

    private static HubConfigData DemoHub => new("demo", "Demo Hub", "http://demo.local", string.Empty, true);
    private static HubConfigData CustomHub => new("custom-1", "My Hub", "http://my-hub.example", "secret", false);

    private void SetupProviderHubs(IReadOnlyList<HubConfigData> hubs, string activeHubId)
    {
        _hubConfigurationProvider.GetHubs().Returns(Task.FromResult(hubs));
        _hubConfigurationProvider.GetActiveHubId().Returns(Task.FromResult(activeHubId));
    }

    [Fact]
    public void Constructor_ShouldInitializeHubCommands()
    {
        // Arrange
        CreateSut();

        // Assert
        _sut.AddHubCommand.ShouldNotBeNull();
        _sut.RemoveHubCommand.ShouldNotBeNull();
    }

    [Fact]
    public void HubSectionTitle_ShouldReturnLocalizedString()
    {
        // Arrange
        CreateSut();

        // Act
        var result = _sut.HubSectionTitle;

        // Assert
        result.ShouldBe("Relay Hub");
    }

    [Fact]
    public void HubSelectLabel_ShouldReturnLocalizedString()
    {
        // Arrange
        CreateSut();

        // Act
        var result = _sut.HubSelectLabel;

        // Assert
        result.ShouldBe("Active hub");
    }

    [Fact]
    public void HubAddHubLabel_ShouldReturnLocalizedString()
    {
        // Arrange
        CreateSut();

        // Act
        var result = _sut.HubAddHubLabel;

        // Assert
        result.ShouldBe("Add Hub");
    }

    [Fact]
    public async Task AttachHandlers_ShouldLoadHubsAndSelectActiveHub()
    {
        // Arrange
        SetupProviderHubs([DemoHub, CustomHub], "demo");
        CreateSut();

        // Act
        _sut.AttachHandlers();
        await WaitFor(() => _sut.Hubs.Count == 2);

        // Assert
        _sut.Hubs.Count.ShouldBe(2);
        _sut.SelectedHub.ShouldNotBeNull();
        _sut.SelectedHub!.Id.ShouldBe("demo");
        _sut.Hubs[0].IsBuiltIn.ShouldBeTrue();
        _sut.Hubs[1].IsNew.ShouldBeFalse();
        _sut.Hubs[1].CanEdit.ShouldBeTrue();
        _sut.Hubs[1].CanRemove.ShouldBeTrue();
    }

    [Fact]
    public async Task SelectedHub_WhenChanged_ShouldPersistSelection()
    {
        // Arrange
        SetupProviderHubs([DemoHub, CustomHub], "demo");
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.Hubs.Count == 2);

        // Act
        _sut.SelectedHub = _sut.Hubs.First(h => h.Id == "custom-1");

        // Assert
        await WaitFor(() => _hubConfigurationProvider.ReceivedCalls()
            .Any(c => c.GetMethodInfo().Name == nameof(IRelayHubConfigurationProvider.SelectHub)));
        await _hubConfigurationProvider.Received(1).SelectHub("custom-1");
    }

    [Fact]
    public async Task SelectedHub_ConsecutiveSelections_PersistInSelectionOrder_EvenIfFirstCompletesLate()
    {
        // Arrange
        SetupProviderHubs([DemoHub, CustomHub], "demo");
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.Hubs.Count == 2);

        var firstSelection = new TaskCompletionSource();
        _hubConfigurationProvider.SelectHub("custom-1").Returns(firstSelection.Task);
        _hubConfigurationProvider.SelectHub("demo").Returns(Task.CompletedTask);

        // Act - select custom-1 first, then demo while the first write is still in flight
        _sut.SelectedHub = _sut.Hubs.First(h => h.Id == "custom-1");
        await WaitFor(() => _hubConfigurationProvider.ReceivedCalls()
            .Any(c => c.GetMethodInfo().Name == nameof(IRelayHubConfigurationProvider.SelectHub)));
        _sut.SelectedHub = _sut.Hubs.First(h => h.Id == "demo");

        // Assert - the second selection must wait for the first one to finish
        await _hubConfigurationProvider.Received(1).SelectHub("custom-1");
        await _hubConfigurationProvider.DidNotReceive().SelectHub("demo");

        // Complete the first selection; only then is the second issued
        firstSelection.SetResult();
        await WaitFor(() => _hubConfigurationProvider.ReceivedCalls().Any(c =>
            c.GetMethodInfo().Name == nameof(IRelayHubConfigurationProvider.SelectHub)
            && c.GetArguments()[0] as string == "demo"));

        Received.InOrder(() =>
        {
            _hubConfigurationProvider.SelectHub("custom-1");
            _hubConfigurationProvider.SelectHub("demo");
        });
    }

    [Fact]
    public async Task SelectedHub_WhenEarlierSelectionFails_LaterSelectionStillPersists()
    {
        // Arrange
        SetupProviderHubs([DemoHub, CustomHub], "demo");
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.Hubs.Count == 2);

        var firstSelection = new TaskCompletionSource();
        _hubConfigurationProvider.SelectHub("custom-1").Returns(firstSelection.Task);
        _hubConfigurationProvider.SelectHub("demo").Returns(Task.CompletedTask);

        // Act - select custom-1 first, then demo while the first write is still in flight
        _sut.SelectedHub = _sut.Hubs.First(h => h.Id == "custom-1");
        await WaitFor(() => _hubConfigurationProvider.ReceivedCalls()
            .Any(c => c.GetMethodInfo().Name == nameof(IRelayHubConfigurationProvider.SelectHub)));
        _sut.SelectedHub = _sut.Hubs.First(h => h.Id == "demo");

        // The second selection must wait for the first one to finish
        await _hubConfigurationProvider.Received(1).SelectHub("custom-1");
        await _hubConfigurationProvider.DidNotReceive().SelectHub("demo");

        // Fail the first selection; the later selection must still go through
        firstSelection.SetException(new Exception("selection failed"));
        await WaitFor(() => _hubConfigurationProvider.ReceivedCalls().Any(c =>
            c.GetMethodInfo().Name == nameof(IRelayHubConfigurationProvider.SelectHub)
            && c.GetArguments()[0] as string == "demo"));

        await _hubConfigurationProvider.Received(1).SelectHub("demo");
    }

    [Fact]
    public async Task AddHubCommand_WhenExecuted_ShouldShowAddHubDialog()
    {
        // Arrange
        var navigationService = Substitute.For<INavigationService>();
        CreateSut();
        _sut.SetNavigationService(navigationService);

        // Act
        await ((IAsyncCommand)_sut.AddHubCommand).ExecuteAsync();

        // Assert
        await navigationService.Received(1).ShowViewModelForResultAsync<AddHubViewModel, AddHubResult?>(Arg.Any<AddHubViewModel>());
        _sut.Hubs.ShouldBeEmpty();
    }

    [Fact]
    public async Task AddHub_WhenCancelled_ShouldNotAddHub()
    {
        // Arrange
        var navigationService = Substitute.For<INavigationService>();
        SetupProviderHubs([], "demo");
        CreateSut();
        _sut.SetNavigationService(navigationService);
        navigationService.ShowViewModelForResultAsync<AddHubViewModel, AddHubResult?>(Arg.Any<AddHubViewModel>())
            .Returns((AddHubResult?)null);

        // Act
        await ((IAsyncCommand)_sut.AddHubCommand).ExecuteAsync();

        // Assert
        await _hubConfigurationProvider.DidNotReceive().AddHub(Arg.Any<HubConfigData>());
        _sut.Hubs.ShouldBeEmpty();
    }

    [Fact]
    public async Task AddHub_WhenConfirmed_ShouldAddHubToProvider()
    {
        // Arrange
        var navigationService = Substitute.For<INavigationService>();
        SetupProviderHubs([], "demo");
        CreateSut();
        _sut.SetNavigationService(navigationService);
        navigationService.ShowViewModelForResultAsync<AddHubViewModel, AddHubResult?>(Arg.Any<AddHubViewModel>())
            .Returns(new AddHubResult { Name = "My Hub", BaseUrl = "http://my-hub.example", ApiKey = "secret" });

        // Act
        await ((IAsyncCommand)_sut.AddHubCommand).ExecuteAsync();

        // Assert
        await _hubConfigurationProvider.Received(1).AddHub(Arg.Is<HubConfigData>(h =>
            h.Name == "My Hub" && h.BaseUrl == "http://my-hub.example" && h.ApiKey == "secret" && !h.IsBuiltIn));
        await _hubConfigurationProvider.Received(1).GetHubs();
    }

    [Fact]
    public async Task EditExistingHub_WhenSaved_ShouldUpdateHubInProvider()
    {
        // Arrange
        SetupProviderHubs([DemoHub, CustomHub], "demo");
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.Hubs.Count == 2);
        var entry = _sut.Hubs.First(h => h.Id == "custom-1");

        // Act
        await ((IAsyncCommand)entry.StartEditingCommand).ExecuteAsync();
        entry.EditableName = "Renamed";
        entry.EditableBaseUrl = "http://new.example";
        entry.EditableApiKey = "new-key";
        await ((IAsyncCommand)entry.SaveCommand).ExecuteAsync();

        // Assert
        await _hubConfigurationProvider.Received(1).UpdateHub("custom-1", "Renamed", "http://new.example", "new-key");
    }

    [Fact]
    public async Task EditExistingHub_WhenCancelled_ShouldRestoreEditableValues()
    {
        // Arrange
        SetupProviderHubs([DemoHub, CustomHub], "demo");
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.Hubs.Count == 2);
        var entry = _sut.Hubs.First(h => h.Id == "custom-1");
        await ((IAsyncCommand)entry.StartEditingCommand).ExecuteAsync();
        entry.EditableName = "Renamed";

        // Act
        await ((IAsyncCommand)entry.CancelCommand).ExecuteAsync();

        // Assert
        entry.IsEditing.ShouldBeFalse();
        entry.EditableName.ShouldBe("My Hub");
        entry.EditableBaseUrl.ShouldBe("http://my-hub.example");
        await _hubConfigurationProvider.DidNotReceive().UpdateHub(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task AddHub_WhenPersistenceFails_ShouldLogErrorAndReloadHubs()
    {
        // Arrange
        var navigationService = Substitute.For<INavigationService>();
        _hubConfigurationProvider.AddHub(Arg.Any<HubConfigData>())
            .ThrowsAsync(new Exception("persist failed"));
        SetupProviderHubs([], "demo");
        CreateSut();
        _sut.SetNavigationService(navigationService);
        navigationService.ShowViewModelForResultAsync<AddHubViewModel, AddHubResult?>(Arg.Any<AddHubViewModel>())
            .Returns(new AddHubResult { Name = "My Hub", BaseUrl = "http://my-hub.example", ApiKey = "secret" });

        // Act
        await ((IAsyncCommand)_sut.AddHubCommand).ExecuteAsync();

        // Assert
        await _hubConfigurationProvider.Received(1).AddHub(Arg.Any<HubConfigData>());
        _hubLogger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("Failed to add hub")),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>()!);
    }

    [Fact]
    public async Task EditExistingHub_WhenPersistenceFails_KeepsEditorOpenAndDoesNotCommit()
    {
        // Arrange
        SetupProviderHubs([DemoHub, CustomHub], "demo");
        _hubConfigurationProvider.UpdateHub(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .ThrowsAsync(new Exception("persist failed"));
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.Hubs.Count == 2);
        var entry = _sut.Hubs.First(h => h.Id == "custom-1");
        await ((IAsyncCommand)entry.StartEditingCommand).ExecuteAsync();
        entry.EditableName = "Renamed";
        entry.EditableBaseUrl = "http://new.example";
        entry.EditableApiKey = "new-key";

        // Act & Assert
        await Should.ThrowAsync<Exception>(() => ((IAsyncCommand)entry.SaveCommand).ExecuteAsync());

        // The editor stays open with the edited values so the save can be retried
        entry.IsEditing.ShouldBeTrue();
        entry.EditableName.ShouldBe("Renamed");
        entry.EditableBaseUrl.ShouldBe("http://new.example");
        entry.EditableApiKey.ShouldBe("new-key");
        // The committed hub still holds the previous values
        entry.Name.ShouldBe("My Hub");
        entry.BaseUrl.ShouldBe("http://my-hub.example");
        entry.ApiKey.ShouldBe("secret");
    }

    [Fact]
    public async Task RemoveHubCommand_WhenExecuted_ShouldRemoveHubFromProvider()
    {
        // Arrange
        SetupProviderHubs([DemoHub, CustomHub], "demo");
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.Hubs.Count == 2);
        var entry = _sut.Hubs.First(h => h.Id == "custom-1");

        // Act
        await ((IAsyncCommand<HubEntryViewModel>)_sut.RemoveHubCommand).ExecuteAsync(entry);

        // Assert
        await _hubConfigurationProvider.Received(1).RemoveHub("custom-1");
    }

    [Fact]
    public async Task RemoveHubCommand_WhenExecutedWithNull_ShouldNotRemove()
    {
        // Arrange
        CreateSut();

        // Act
        await ((IAsyncCommand<HubEntryViewModel>)_sut.RemoveHubCommand).ExecuteAsync(null!);

        // Assert
        await _hubConfigurationProvider.DidNotReceive().RemoveHub(Arg.Any<string>());
    }

    [Fact]
    public async Task RemoveHubCommand_WhenBuiltIn_ShouldNotRemove()
    {
        // Arrange
        SetupProviderHubs([DemoHub], "demo");
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.Hubs.Count == 1);
        var entry = _sut.Hubs.Single();

        // Act
        await ((IAsyncCommand<HubEntryViewModel>)_sut.RemoveHubCommand).ExecuteAsync(entry);

        // Assert
        await _hubConfigurationProvider.DidNotReceive().RemoveHub(Arg.Any<string>());
    }

    [Fact]
    public async Task BuiltInHub_ShouldNotAllowEditing()
    {
        // Arrange
        CreateSut();
        var entry = new HubEntryViewModel(DemoHub);

        // Act
        await ((IAsyncCommand)entry.StartEditingCommand).ExecuteAsync();

        // Assert
        entry.IsEditing.ShouldBeFalse();
    }

    [Fact]
    public async Task AttachHandlers_ShouldProbeStatusForEachHub()
    {
        // Arrange
        SetupProviderHubs([DemoHub, CustomHub], "demo");
        _relayRoomClient.Health(Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions>())
            .Returns((RelayClientError?)null);
        CreateSut();

        // Act
        _sut.AttachHandlers();
        await WaitFor(() => _sut.Hubs.Count == 2);
        await WaitFor(() => _relayRoomClient.ReceivedCalls()
            .Any(c => c.GetMethodInfo().Name == nameof(IRelayRoomClient.Health)));

        // Assert
        await _relayRoomClient.Received(2).Health(Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions>());
        await WaitFor(() => _sut.Hubs.All(h => h.Status == HubStatus.Online));
    }

    [Fact]
    public async Task LoadHubs_Probe_UsesHubBaseUrlAndApiKey()
    {
        // Arrange
        SetupProviderHubs([CustomHub], "custom-1");
        _relayRoomClient.Health(Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions>())
            .Returns((RelayClientError?)null);
        CreateSut();

        // Act
        _sut.AttachHandlers();
        await WaitFor(() => _sut.Hubs.Count == 1);
        await WaitFor(() => _relayRoomClient.ReceivedCalls()
            .Any(c => c.GetMethodInfo().Name == nameof(IRelayRoomClient.Health)));

        // Assert
        await _relayRoomClient.Received(1).Health(
            Arg.Any<CancellationToken>(),
            Arg.Is<RelayClientOptions>(o =>
                o.BaseUrl == CustomHub.BaseUrl && o.ApiKey == CustomHub.ApiKey));
    }

    [Fact]
    public async Task LoadHubs_WhenProbeThrows_LogsErrorAndMarksOffline()
    {
        // Arrange
        SetupProviderHubs([CustomHub], "custom-1");
        _relayRoomClient.Health(Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions>())
            .Returns(Task.FromException<RelayClientError?>(new Exception("probe failed")));
        CreateSut();

        // Act
        _sut.AttachHandlers();
        await WaitFor(() => _sut.Hubs.Count == 1);
        var entry = _sut.Hubs.Single();
        await WaitFor(() => entry.Status == HubStatus.Offline);

        // Assert
        entry.Status.ShouldBe(HubStatus.Offline);
        _hubLogger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("probe failed")),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>()!);
    }

    [Fact]
    public async Task AddHub_WhenConfirmed_ShouldProbeStatusForPersistedRow()
    {
        // Arrange
        var hubs = new List<HubConfigData> { DemoHub };
        _hubConfigurationProvider.GetHubs()
            .Returns(_ => Task.FromResult<IReadOnlyList<HubConfigData>>(hubs.ToArray()));
        _hubConfigurationProvider.GetActiveHubId().Returns(Task.FromResult("demo"));
        _hubConfigurationProvider.AddHub(Arg.Any<HubConfigData>())
            .Returns(Task.CompletedTask)
            .AndDoes(callInfo => hubs.Add(callInfo.Arg<HubConfigData>()));
        var navigationService = Substitute.For<INavigationService>();
        navigationService.ShowViewModelForResultAsync<AddHubViewModel, AddHubResult?>(Arg.Any<AddHubViewModel>())
            .Returns(new AddHubResult { Name = "My Hub", BaseUrl = "http://my-hub.example", ApiKey = "secret" });
        _relayRoomClient.Health(Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions>())
            .Returns((RelayClientError?)null);
        CreateSut();
        _sut.SetNavigationService(navigationService);

        // Act
        await ((IAsyncCommand)_sut.AddHubCommand).ExecuteAsync();

        // Assert
        await _hubConfigurationProvider.Received(1).AddHub(Arg.Any<HubConfigData>());
        await WaitFor(() => _relayRoomClient.ReceivedCalls()
            .Any(c => c.GetMethodInfo().Name == nameof(IRelayRoomClient.Health)));
        var persisted = _sut.Hubs.Single(h => h.Name == "My Hub");
        await WaitFor(() => persisted.Status == HubStatus.Online);
    }

    private static AssetProviderConfigData Provider(string id, AssetType assetType = AssetType.Units, bool isActive = true, bool isDefault = true) =>
        new(id, ProviderType.Bucket, assetType, "https://data/" + id, isActive, isDefault, 0);

    private void SetupAssetProviders(IReadOnlyList<AssetProviderConfigData> providers)
    {
        _assetProviderConfigurationProvider.GetProviders().Returns(Task.FromResult(providers));
    }

    [Fact]
    public async Task AttachHandlers_ShouldLoadAssetProviders()
    {
        // Arrange
        SetupAssetProviders([
            Provider("bucket"),
            Provider("local", isDefault: false)
        ]);
        CreateSut();

        // Act
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 2);

        // Assert
        _sut.AssetProviders[0].Id.ShouldBe("bucket");
        _sut.AssetProviders[1].Id.ShouldBe("local");
        _sut.AssetProviders[1].CanRemove.ShouldBeTrue();
        _sut.AssetProviders[0].CanRemove.ShouldBeFalse();
    }

    [Fact]
    public async Task AttachHandlers_ShouldPopulateCachedCountsFromServices()
    {
        // Arrange
        SetupAssetProviders([
            Provider("units-provider"),
            new AssetProviderConfigData("hex-provider", ProviderType.Bucket, AssetType.Hexes, "h1", IsActive: true, IsDefault: true, SortOrder: 1)
        ]);
        _unitCachingService.GetCachedCount("units-provider").Returns(7);
        _terrainAssetService.GetCachedCount("hex-provider").Returns(3);
        CreateSut();

        // Act
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 2);

        // Assert
        _sut.AssetProviders.First(p => p.Id == "units-provider").CachedCount.ShouldBe(7);
        _sut.AssetProviders.First(p => p.Id == "hex-provider").CachedCount.ShouldBe(3);
        await _unitCachingService.Received(1).GetCachedCount("units-provider");
        await _terrainAssetService.Received(1).GetCachedCount("hex-provider");
    }

    [Fact]
    public async Task AttachHandlers_WhenOnlyActiveForAssetType_CanDeactivateIsFalse()
    {
        // Arrange
        SetupAssetProviders([
            new AssetProviderConfigData("a", ProviderType.Bucket, AssetType.Units, "u1", IsActive: true, IsDefault: true, SortOrder: 0)
        ]);
        CreateSut();

        // Act
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 1);

        // Assert
        _sut.AssetProviders.Single().CanDeactivate.ShouldBeFalse();
    }

    [Fact]
    public async Task AttachHandlers_WhenAnotherActiveOfSameAssetType_CanDeactivateIsTrue()
    {
        // Arrange
        SetupAssetProviders([
            new AssetProviderConfigData("a", ProviderType.Bucket, AssetType.Units, "u1", IsActive: true, IsDefault: true, SortOrder: 0),
            new AssetProviderConfigData("b", ProviderType.Bucket, AssetType.Units, "u2", IsActive: true, IsDefault: true, SortOrder: 1)
        ]);
        CreateSut();

        // Act
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 2);

        // Assert
        _sut.AssetProviders.ShouldAllBe(p => p.CanDeactivate);
    }

    [Fact]
    public async Task AttachHandlers_WhenInactiveProvider_CanDeactivateIsTrue()
    {
        // Arrange
        SetupAssetProviders([
            new AssetProviderConfigData("a", ProviderType.Bucket, AssetType.Units, "u1", IsActive: false, IsDefault: true, SortOrder: 0)
        ]);
        CreateSut();

        // Act
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 1);

        // Assert
        _sut.AssetProviders.Single().CanDeactivate.ShouldBeTrue();
    }

    [Fact]
    public async Task ToggleActiveCommand_WhenExecuted_PersistsActivationAndReloads()
    {
        // Arrange
        var providers = new List<AssetProviderConfigData>
        {
            new("a", ProviderType.Bucket, AssetType.Units, "u1", IsActive: true, IsDefault: true, SortOrder: 0),
            new("b", ProviderType.Bucket, AssetType.Units, "u2", IsActive: true, IsDefault: true, SortOrder: 1)
        };
        _assetProviderConfigurationProvider.GetProviders()
            .Returns(_ => Task.FromResult<IReadOnlyList<AssetProviderConfigData>>(providers.ToArray()));
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 2);
        var entry = _sut.AssetProviders.First(p => p.Id == "a");

        // Act
        await ((IAsyncCommand)entry.ToggleActiveCommand).ExecuteAsync();

        // Assert
        await _assetProviderConfigurationProvider.Received(1).SetProviderActive("a", false);
    }

    [Fact]
    public async Task RemoveAssetProviderCommand_WhenExecuted_RemovesProvider()
    {
        // Arrange
        var providers = new List<AssetProviderConfigData>
        {
            new("a", ProviderType.Bucket, AssetType.Units, "u1", IsActive: true, IsDefault: true, SortOrder: 0),
            new("local", ProviderType.Filesystem, AssetType.Units, "u2", IsActive: true, IsDefault: false, SortOrder: 1)
        };
        _assetProviderConfigurationProvider.GetProviders()
            .Returns(_ => Task.FromResult<IReadOnlyList<AssetProviderConfigData>>(providers.ToArray()));
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 2);
        var entry = _sut.AssetProviders.First(p => p.Id == "local");

        // Act
        await ((IAsyncCommand<AssetProviderEntryViewModel>)_sut.RemoveAssetProviderCommand).ExecuteAsync(entry);

        // Assert
        await _assetProviderConfigurationProvider.Received(1).RemoveProvider("local");
    }

    [Fact]
    public async Task RemoveAssetProviderCommand_WhenExecutedWithNull_DoesNotRemove()
    {
        // Arrange
        SetupAssetProviders([Provider("a")]);
        CreateSut();

        // Act
        await ((IAsyncCommand<AssetProviderEntryViewModel>)_sut.RemoveAssetProviderCommand).ExecuteAsync(null!);

        // Assert
        await _assetProviderConfigurationProvider.DidNotReceive().RemoveProvider(Arg.Any<string>());
    }

    [Fact]
    public async Task RemoveAssetProviderCommand_WhenDefault_DoesNotCallProvider()
    {
        // Arrange
        var providers = new List<AssetProviderConfigData>
        {
            new("a", ProviderType.Bucket, AssetType.Units, "u1", IsActive: true, IsDefault: true, SortOrder: 0),
            new("b", ProviderType.Bucket, AssetType.Units, "u2", IsActive: true, IsDefault: true, SortOrder: 1)
        };
        _assetProviderConfigurationProvider.GetProviders()
            .Returns(_ => Task.FromResult<IReadOnlyList<AssetProviderConfigData>>(providers.ToArray()));
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 2);
        var defaultEntry = _sut.AssetProviders.First(p => p.Id == "a");

        // Act
        await ((IAsyncCommand<AssetProviderEntryViewModel>)_sut.RemoveAssetProviderCommand).ExecuteAsync(defaultEntry);

        // Assert
        await _assetProviderConfigurationProvider.DidNotReceive().RemoveProvider(Arg.Any<string>());
    }

    [Fact]
    public async Task LoadAssetProvidersAsync_WhenGetProvidersThrows_ShouldLogError()
    {
        // Arrange
        _assetProviderConfigurationProvider.GetProviders()
            .Returns(Task.FromException<IReadOnlyList<AssetProviderConfigData>>(new Exception("providers unavailable")));
        CreateSut();

        // Act
        _sut.AttachHandlers();
        await WaitFor(() => _assetProviderLogger.ReceivedCalls().Any());

        // Assert
        _assetProviderLogger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("Failed to load asset providers")),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>()!);
    }

    [Fact]
    public async Task ToggleActiveCommand_WhenSetProviderActiveThrowsInvalidOperation_ShouldLogWarning()
    {
        // Arrange
        var providers = new List<AssetProviderConfigData>
        {
            new("a", ProviderType.Bucket, AssetType.Units, "u1", IsActive: true, IsDefault: true, SortOrder: 0),
            new("b", ProviderType.Bucket, AssetType.Units, "u2", IsActive: true, IsDefault: true, SortOrder: 1)
        };
        _assetProviderConfigurationProvider.GetProviders()
            .Returns(_ => Task.FromResult<IReadOnlyList<AssetProviderConfigData>>(providers.ToArray()));
        _assetProviderConfigurationProvider.SetProviderActive("a", false)
            .ThrowsAsync(new InvalidOperationException("cannot deactivate"));
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 2);
        var entry = _sut.AssetProviders.First(p => p.Id == "a");

        // Act
        await ((IAsyncCommand)entry.ToggleActiveCommand).ExecuteAsync();

        // Assert
        _assetProviderLogger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("Cannot toggle provider")),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>()!);
    }

    [Fact]
    public async Task ToggleActiveCommand_WhenSetProviderActiveThrows_ShouldLogError()
    {
        // Arrange
        var providers = new List<AssetProviderConfigData>
        {
            new("a", ProviderType.Bucket, AssetType.Units, "u1", IsActive: true, IsDefault: true, SortOrder: 0),
            new("b", ProviderType.Bucket, AssetType.Units, "u2", IsActive: true, IsDefault: true, SortOrder: 1)
        };
        _assetProviderConfigurationProvider.GetProviders()
            .Returns(_ => Task.FromResult<IReadOnlyList<AssetProviderConfigData>>(providers.ToArray()));
        _assetProviderConfigurationProvider.SetProviderActive("a", false)
            .ThrowsAsync(new Exception("unexpected failure"));
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 2);
        var entry = _sut.AssetProviders.First(p => p.Id == "a");

        // Act
        await ((IAsyncCommand)entry.ToggleActiveCommand).ExecuteAsync();

        // Assert
        _assetProviderLogger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("Failed to toggle provider")),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>()!);
    }

    [Fact]
    public async Task RemoveAssetProviderCommand_WhenRemoveProviderThrowsInvalidOperation_ShouldLogWarning()
    {
        // Arrange
        var providers = new List<AssetProviderConfigData>
        {
            new("a", ProviderType.Bucket, AssetType.Units, "u1", IsActive: true, IsDefault: true, SortOrder: 0),
            new("local", ProviderType.Filesystem, AssetType.Units, "u2", IsActive: true, IsDefault: false, SortOrder: 1)
        };
        _assetProviderConfigurationProvider.GetProviders()
            .Returns(_ => Task.FromResult<IReadOnlyList<AssetProviderConfigData>>(providers.ToArray()));
        _assetProviderConfigurationProvider.RemoveProvider("local")
            .ThrowsAsync(new InvalidOperationException("cannot remove"));
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 2);
        var entry = _sut.AssetProviders.First(p => p.Id == "local");

        // Act
        await ((IAsyncCommand<AssetProviderEntryViewModel>)_sut.RemoveAssetProviderCommand).ExecuteAsync(entry);

        // Assert
        _assetProviderLogger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("Cannot remove provider")),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>()!);
    }

    [Fact]
    public async Task RemoveAssetProviderCommand_WhenRemoveProviderThrows_ShouldLogError()
    {
        // Arrange
        var providers = new List<AssetProviderConfigData>
        {
            new("a", ProviderType.Bucket, AssetType.Units, "u1", IsActive: true, IsDefault: true, SortOrder: 0),
            new("local", ProviderType.Filesystem, AssetType.Units, "u2", IsActive: true, IsDefault: false, SortOrder: 1)
        };
        _assetProviderConfigurationProvider.GetProviders()
            .Returns(_ => Task.FromResult<IReadOnlyList<AssetProviderConfigData>>(providers.ToArray()));
        _assetProviderConfigurationProvider.RemoveProvider("local")
            .ThrowsAsync(new Exception("unexpected failure"));
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 2);
        var entry = _sut.AssetProviders.First(p => p.Id == "local");

        // Act
        await ((IAsyncCommand<AssetProviderEntryViewModel>)_sut.RemoveAssetProviderCommand).ExecuteAsync(entry);

        // Assert
        _assetProviderLogger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("Failed to remove provider")),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>()!);
    }

    private void SetupGrowingAssetProviders(List<AssetProviderConfigData> providers)
    {
        _assetProviderConfigurationProvider.GetProviders()
            .Returns(_ => Task.FromResult<IReadOnlyList<AssetProviderConfigData>>(providers.ToArray()));
        _assetProviderConfigurationProvider.AddProvider(Arg.Any<AssetProviderConfigData>())
            .Returns(Task.CompletedTask)
            .AndDoes(callInfo => providers.Add(callInfo.Arg<AssetProviderConfigData>()));
    }

    [Fact]
    public async Task AddProviderCommand_WhenExecuted_ShouldShowAddProviderDialog()
    {
        // Arrange
        var navigationService = Substitute.For<INavigationService>();
        SetupAssetProviders([]);
        CreateSut();
        _sut.SetNavigationService(navigationService);

        // Act
        await ((IAsyncCommand)_sut.AddProviderCommand).ExecuteAsync();

        // Assert
        await navigationService.Received(1).ShowViewModelForResultAsync<AddProviderViewModel, AddProviderResult?>(Arg.Any<AddProviderViewModel>());
        _sut.AssetProviders.ShouldBeEmpty();
    }

    [Fact]
    public async Task AddProvider_WhenCancelled_ShouldNotAddProvider()
    {
        // Arrange
        var navigationService = Substitute.For<INavigationService>();
        var providers = new List<AssetProviderConfigData>();
        SetupGrowingAssetProviders(providers);
        CreateSut();
        _sut.SetNavigationService(navigationService);
        navigationService.ShowViewModelForResultAsync<AddProviderViewModel, AddProviderResult?>(Arg.Any<AddProviderViewModel>())
            .Returns((AddProviderResult?)null);

        // Act
        await ((IAsyncCommand)_sut.AddProviderCommand).ExecuteAsync();

        // Assert
        await _assetProviderConfigurationProvider.DidNotReceive().AddProvider(Arg.Any<AssetProviderConfigData>());
        _sut.AssetProviders.ShouldBeEmpty();
    }

    [Fact]
    public async Task AddProvider_WhenConfirmed_ShouldAddProviderToProvider()
    {
        // Arrange
        var navigationService = Substitute.For<INavigationService>();
        var providers = new List<AssetProviderConfigData>();
        SetupGrowingAssetProviders(providers);
        CreateSut();
        _sut.SetNavigationService(navigationService);
        navigationService.ShowViewModelForResultAsync<AddProviderViewModel, AddProviderResult?>(Arg.Any<AddProviderViewModel>())
            .Returns(new AddProviderResult
            {
                ProviderType = ProviderType.Filesystem,
                AssetType = AssetType.Hexes,
                UrlOrPath = "/data/hexes"
            });

        // Act
        await ((IAsyncCommand)_sut.AddProviderCommand).ExecuteAsync();

        // Assert
        await _assetProviderConfigurationProvider.Received(1).AddProvider(Arg.Is<AssetProviderConfigData>(p =>
            p.ProviderType == ProviderType.Filesystem &&
            p.AssetType == AssetType.Hexes &&
            p.UrlOrPath == "/data/hexes" &&
            p.SortOrder == 0 &&
            p.IsActive &&
            !p.IsDefault));
    }

    [Fact]
    public async Task AddProviderCommand_WhenAddProviderThrows_ShouldLogError()
    {
        // Arrange
        var navigationService = Substitute.For<INavigationService>();
        _assetProviderConfigurationProvider.GetProviders()
            .Returns(Task.FromResult<IReadOnlyList<AssetProviderConfigData>>([]));
        _assetProviderConfigurationProvider.AddProvider(Arg.Any<AssetProviderConfigData>())
            .ThrowsAsync(new Exception("persist failed"));
        CreateSut();
        _sut.SetNavigationService(navigationService);
        navigationService.ShowViewModelForResultAsync<AddProviderViewModel, AddProviderResult?>(Arg.Any<AddProviderViewModel>())
            .Returns(new AddProviderResult
            {
                ProviderType = ProviderType.Bucket,
                AssetType = AssetType.Units,
                UrlOrPath = "/data/units"
            });

        // Act
        await ((IAsyncCommand)_sut.AddProviderCommand).ExecuteAsync();

        // Assert
        _assetProviderLogger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("Failed to add asset provider")),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>()!);
    }

    [Fact]
    public async Task AddProvider_WhenReloadAfterPersistFails_ShouldLogError()
    {
        // Arrange
        var navigationService = Substitute.For<INavigationService>();
        var providers = new List<AssetProviderConfigData>();
        _assetProviderConfigurationProvider.GetProviders()
            .Returns(
                _ => Task.FromResult<IReadOnlyList<AssetProviderConfigData>>(providers.ToArray()),
                _ => Task.FromException<IReadOnlyList<AssetProviderConfigData>>(new Exception("reload failed")));
        _assetProviderConfigurationProvider.AddProvider(Arg.Any<AssetProviderConfigData>())
            .Returns(Task.CompletedTask)
            .AndDoes(callInfo => providers.Add(callInfo.Arg<AssetProviderConfigData>()));
        CreateSut();
        _sut.SetNavigationService(navigationService);
        navigationService.ShowViewModelForResultAsync<AddProviderViewModel, AddProviderResult?>(Arg.Any<AddProviderViewModel>())
            .Returns(new AddProviderResult
            {
                ProviderType = ProviderType.Bucket,
                AssetType = AssetType.Units,
                UrlOrPath = "/data/units"
            });

        // Act
        await ((IAsyncCommand)_sut.AddProviderCommand).ExecuteAsync();

        // Assert: the provider was persisted once; the failed reload is logged, not thrown
        await _assetProviderConfigurationProvider.Received(1).AddProvider(Arg.Any<AssetProviderConfigData>());
        _assetProviderLogger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("Failed to load asset providers")),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>()!);
    }

    [Fact]
    public async Task ReloadProvidersCommand_WhenExecuted_ShouldTriggerAssetReloadAndRefreshProviderCounts()
    {
        // Arrange
        SetupAssetProviders([Provider("a")]);
        _unitCachingService.GetCachedCount(Arg.Any<string>()).Returns(7);
        _terrainAssetService.GetCachedCount(Arg.Any<string>()).Returns(3);
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 1);

        // Act
        await ((IAsyncCommand)_sut.ReloadProvidersCommand).ExecuteAsync();

        // Assert
        await _unitCachingService.Received(1).ClearCache();
        await _terrainAssetService.Received(1).ClearCache();
        _sut.AssetProviders.Single().CachedCount.ShouldBe(7);
        _sut.AssetProviders.Single().CachedCountLabel.ShouldBe("7 items");
        _sut.IsBusy.ShouldBeFalse();
    }

    [Fact]
    public async Task ReloadProvidersCommand_AfterClearCache_ShouldUpdateDataStatusToReloaded()
    {
        // Arrange
        SetupAssetProviders([Provider("a")]);
        _unitCachingService.GetCachedCount(Arg.Any<string>()).Returns(7);
        _terrainAssetService.GetCachedCount(Arg.Any<string>()).Returns(3);
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 1);

        // Clear the cache first, so the status label shows "Cache cleared successfully"
        await ((IAsyncCommand)_sut.ClearCacheCommand).ExecuteAsync();
        _sut.DataStatus.ShouldBe("Cache cleared successfully");

        // Act - reload assets afterwards
        await ((IAsyncCommand)_sut.ReloadProvidersCommand).ExecuteAsync();

        // Assert - the status should reflect that assets were reloaded, not that the cache was cleared
        _sut.DataStatus.ShouldBe("Assets reloaded");
    }

    [Fact]
    public async Task ReloadProvidersCommand_WhenReloadThrows_ShouldLogErrorAndResetIsBusy()
    {
        // Arrange
        SetupAssetProviders([Provider("a")]);
        _unitCachingService.ClearCache().Returns(Task.FromException(new Exception("reload failed")));
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 1);

        // Act
        await ((IAsyncCommand)_sut.ReloadProvidersCommand).ExecuteAsync();

        // Assert
        _sut.IsBusy.ShouldBeFalse();
        _logger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("Failed to reload asset providers")),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>()!);
    }

    [Fact]
    public async Task ReloadProvidersCommand_WhenProviderLoadingFails_ShouldNotReportSuccessfulReload()
    {
        // Arrange
        SetupAssetProviders([Provider("a")]);
        _unitCachingService.GetCachedCount(Arg.Any<string>()).Returns(7);
        _terrainAssetService.GetCachedCount(Arg.Any<string>()).Returns(3);
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 1);

        _assetProviderConfigurationProvider.GetProviders()
            .Returns(Task.FromException<IReadOnlyList<AssetProviderConfigData>>(new Exception("providers unavailable")));

        // Act
        await ((IAsyncCommand)_sut.ReloadProvidersCommand).ExecuteAsync();

        // Assert - a failed provider reload must not be reported as successful
        _sut.DataStatus.ShouldBeEmpty();
    }

    [Fact]
    public void ProviderTypes_ShouldExposeAllProviderTypes()
    {
        // Arrange
        CreateSut();

        // Assert
        _sut.ProviderTypes.ShouldBe([ProviderType.Bucket, ProviderType.GitHub, ProviderType.Filesystem]);
        _sut.AssetTypes.ShouldBe([AssetType.Units, AssetType.Hexes]);
    }

    [Fact]
    public void ProvidersSectionTitle_ShouldReturnLocalizedString()
    {
        // Arrange
        CreateSut();

        // Act
        var result = _sut.ProvidersSectionTitle;

        // Assert
        result.ShouldBe("Asset Providers");
    }

    [Fact]
    public void AddProviderLabel_ShouldReturnLocalizedString()
    {
        // Arrange
        CreateSut();

        // Act
        var result = _sut.AddProviderLabel;

        // Assert
        result.ShouldBe("Add Provider");
    }

    [Fact]
    public void ProviderTypeLabel_ShouldReturnLocalizedString()
    {
        // Arrange
        CreateSut();

        // Act
        var result = _sut.ProviderTypeLabel;

        // Assert
        result.ShouldBe("Type");
    }

    [Fact]
    public void AssetTypeLabel_ShouldReturnLocalizedString()
    {
        // Arrange
        CreateSut();

        // Act
        var result = _sut.AssetTypeLabel;

        // Assert
        result.ShouldBe("Asset Type");
    }

    [Fact]
    public void ProviderUrlOrPathLabel_ShouldReturnLocalizedString()
    {
        // Arrange
        CreateSut();

        // Act
        var result = _sut.ProviderUrlOrPathLabel;

        // Assert
        result.ShouldBe("URL or Path");
    }

    [Fact]
    public void ReloadProvidersLabel_ShouldReturnLocalizedString()
    {
        // Arrange
        CreateSut();

        // Act
        var result = _sut.ReloadProvidersLabel;

        // Assert
        result.ShouldBe("Reload Assets");
    }

    [Fact]
    public async Task SaveProviderCommand_WhenExecuted_UpdatesProviderAndReloads()
    {
        // Arrange
        var providers = new List<AssetProviderConfigData>
        {
            new("local", ProviderType.Filesystem, AssetType.Units, "/assets/units", IsActive: true, IsDefault: false, SortOrder: 2)
        };
        _assetProviderConfigurationProvider.GetProviders()
            .Returns(_ => Task.FromResult<IReadOnlyList<AssetProviderConfigData>>(providers.ToArray()));
        _assetProviderConfigurationProvider.UpdateProvider(Arg.Any<string>(), Arg.Any<AssetProviderConfigData>())
            .Returns(Task.CompletedTask)
            .AndDoes(callInfo =>
            {
                var updated = callInfo.Arg<AssetProviderConfigData>();
                var idx = providers.FindIndex(p => p.Id == callInfo.Arg<string>());
                if (idx >= 0) providers[idx] = updated;
            });
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 1);
        var entry = _sut.AssetProviders.Single();
        await entry.StartEditing();
        entry.EditableProviderType = ProviderType.GitHub;
        entry.EditableAssetType = AssetType.Hexes;
        entry.EditableUrlOrPath = "https://updated";

        // Act
        await ((IAsyncCommand)entry.SaveCommand).ExecuteAsync();
        await WaitFor(() => _sut.AssetProviders.Single().ProviderType == ProviderType.GitHub);

        // Assert
        await _assetProviderConfigurationProvider.Received(1).UpdateProvider(
            "local",
            Arg.Is<AssetProviderConfigData>(p =>
                p.ProviderType == ProviderType.GitHub &&
                p.AssetType == AssetType.Hexes &&
                p.UrlOrPath == "https://updated"));
        var reloaded = _sut.AssetProviders.Single();
        reloaded.IsEditing.ShouldBeFalse();
        reloaded.UrlOrPath.ShouldBe("https://updated");
    }

    [Fact]
    public async Task SaveProviderCommand_WhenUpdateProviderThrowsInvalidOperation_ShouldLogWarningAndRethrow()
    {
        // Arrange
        SetupAssetProviders([
            new AssetProviderConfigData("local", ProviderType.Filesystem, AssetType.Units, "/assets/units", IsActive: true, IsDefault: false, SortOrder: 2)
        ]);
        _assetProviderConfigurationProvider.UpdateProvider(Arg.Any<string>(), Arg.Any<AssetProviderConfigData>())
            .ThrowsAsync(new InvalidOperationException("cannot update"));
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 1);
        var entry = _sut.AssetProviders.Single();
        await entry.StartEditing();
        entry.EditableUrlOrPath = "https://updated";

        // Act & Assert
        await Should.ThrowAsync<InvalidOperationException>(() => ((IAsyncCommand)entry.SaveCommand).ExecuteAsync());

        // The failed write keeps the edited values and leaves the editor open for retry
        entry.IsEditing.ShouldBeTrue();
        entry.EditableUrlOrPath.ShouldBe("https://updated");
        _assetProviderLogger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("Cannot update provider")),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>()!);
    }

    [Fact]
    public async Task SaveProviderCommand_WhenUpdateProviderThrows_ShouldLogErrorAndRethrow()
    {
        // Arrange
        SetupAssetProviders([
            new AssetProviderConfigData("local", ProviderType.Filesystem, AssetType.Units, "/assets/units", IsActive: true, IsDefault: false, SortOrder: 2)
        ]);
        _assetProviderConfigurationProvider.UpdateProvider(Arg.Any<string>(), Arg.Any<AssetProviderConfigData>())
            .ThrowsAsync(new Exception("update failed"));
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 1);
        var entry = _sut.AssetProviders.Single();
        await entry.StartEditing();
        entry.EditableUrlOrPath = "https://updated";

        // Act & Assert
        await Should.ThrowAsync<Exception>(() => ((IAsyncCommand)entry.SaveCommand).ExecuteAsync());

        // The failed write keeps the edited values and leaves the editor open for retry
        entry.IsEditing.ShouldBeTrue();
        entry.EditableUrlOrPath.ShouldBe("https://updated");
        _assetProviderLogger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("Failed to update provider")),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>()!);
    }

    [Fact]
    public async Task SaveProviderCommand_WhenReloadAfterSaveFails_ThrowsAndKeepsEditorOpen()
    {
        // Arrange - the write succeeds, but the follow-up catalogue read fails
        var providers = new List<AssetProviderConfigData>
        {
            new("local", ProviderType.Filesystem, AssetType.Units, "/assets/units", IsActive: true, IsDefault: false, SortOrder: 2)
        };
        _assetProviderConfigurationProvider.GetProviders()
            .Returns(
                _ => Task.FromResult<IReadOnlyList<AssetProviderConfigData>>(providers.ToArray()),
                _ => Task.FromException<IReadOnlyList<AssetProviderConfigData>>(new Exception("reload failed")));
        _assetProviderConfigurationProvider.UpdateProvider(Arg.Any<string>(), Arg.Any<AssetProviderConfigData>())
            .Returns(Task.CompletedTask);
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 1);
        var entry = _sut.AssetProviders.Single();
        await entry.StartEditing();
        entry.EditableUrlOrPath = "https://updated";

        // Act & Assert - a save followed by a failed reload is reported as a failed save
        var exception = await Should.ThrowAsync<InvalidOperationException>(
            () => ((IAsyncCommand)entry.SaveCommand).ExecuteAsync());

        exception.Message.ShouldBe("Failed to reload asset providers after save");
        // The editor stays open with the pending values instead of closing on a stale list
        entry.IsEditing.ShouldBeTrue();
        entry.EditableUrlOrPath.ShouldBe("https://updated");
        await _assetProviderConfigurationProvider.Received(1).UpdateProvider(
            "local",
            Arg.Is<AssetProviderConfigData>(p => p.UrlOrPath == "https://updated"));
    }

    [Fact]
    public async Task SaveProviderCommand_WhenCancelled_InvokesCancelCallbackAndKeepsEntryInList()
    {
        // Arrange
        SetupAssetProviders([
            new AssetProviderConfigData("local", ProviderType.Filesystem, AssetType.Units, "/assets/units", IsActive: true, IsDefault: false, SortOrder: 2)
        ]);
        CreateSut();
        _sut.AttachHandlers();
        await WaitFor(() => _sut.AssetProviders.Count == 1);
        var entry = _sut.AssetProviders.Single();
        await entry.StartEditing();
        entry.EditableUrlOrPath = "https://changed";

        // Act
        await ((IAsyncCommand)entry.CancelCommand).ExecuteAsync();

        // Assert - the cancel callback runs without error and the row stays in the collection
        _sut.AssetProviders.Count.ShouldBe(1);
        entry.IsEditing.ShouldBeFalse();
        entry.UrlOrPath.ShouldBe("/assets/units");
        await _assetProviderConfigurationProvider.DidNotReceive().UpdateProvider(Arg.Any<string>(), Arg.Any<AssetProviderConfigData>());
    }

    [Fact]
    public void AssetLoading_ShouldExposeComposedAssetLoadingViewModel()
    {
        // Arrange
        CreateSut();

        // Act & Assert
        _sut.AssetLoading.ShouldNotBeNull();
    }
}
