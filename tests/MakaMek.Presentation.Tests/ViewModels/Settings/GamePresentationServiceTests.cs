using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.MakaMek.Presentation.Models.Settings;
using Sanet.MakaMek.Presentation.ViewModels.Settings;
using Sanet.MakaMek.Services;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.Settings;

public class GamePresentationServiceTests
{
    private const string CacheKey = "GamePresentationSettings";

    private readonly IFileCachingService _cachingService = Substitute.For<IFileCachingService>();
    private readonly ILogger<GamePresentationService> _logger =
        Substitute.For<ILogger<GamePresentationService>>();

    private GamePresentationService CreateSut() => new(_cachingService, _logger);

    private static byte[] Serialize(bool isEnabled, int durationSeconds) =>
        Encoding.UTF8.GetBytes(
            $"{{\"IsEnabled\":{(isEnabled ? "true" : "false")},\"DurationSeconds\":{durationSeconds}}}");

    [Fact]
    public async Task SetUnitAnimationEnabled_WhileLoadPending_ShouldKeepStoredDurationAndPersistMergedSettings()
    {
        // Arrange
        var readStarted = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _cachingService.TryGetCachedFile(CacheKey).Returns(readStarted.Task);
        var sut = CreateSut();
        var load = sut.EnsureLoadedAsync();

        // Act
        sut.SetUnitAnimationEnabled(true);
        readStarted.SetResult(Serialize(false, 5));
        await load;

        // Assert
        sut.UnitAnimation.ShouldBe(new UnitAnimationSettings(true, 5));
        AssertPersisted(new UnitAnimationSettings(true, 5));
    }

    [Fact]
    public async Task SetUnitAnimationDurationSeconds_WhileLoadPending_ShouldKeepStoredEnabledFlagAndPersistMergedSettings()
    {
        // Arrange
        var readStarted = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _cachingService.TryGetCachedFile(CacheKey).Returns(readStarted.Task);
        var sut = CreateSut();
        var load = sut.EnsureLoadedAsync();

        // Act
        sut.SetUnitAnimationDurationSeconds(4);
        readStarted.SetResult(Serialize(true, 2));
        await load;

        // Assert
        sut.UnitAnimation.ShouldBe(new UnitAnimationSettings(true, 4));
        AssertPersisted(new UnitAnimationSettings(true, 4));
    }

    [Fact]
    public async Task SetUnitAnimationEnabled_WhenLoadNotStarted_ShouldWaitForPersistedValuesBeforeSaving()
    {
        // Arrange
        _cachingService.TryGetCachedFile(CacheKey).Returns(Serialize(false, 5));
        var sut = CreateSut();

        // Act
        sut.SetUnitAnimationEnabled(true);
        await sut.EnsureLoadedAsync();

        // Assert
        sut.UnitAnimation.ShouldBe(new UnitAnimationSettings(true, 5));
        AssertPersisted(new UnitAnimationSettings(true, 5));
    }

    [Fact]
    public async Task SetUnitAnimationEnabled_AfterLoadCompletes_ShouldPersistImmediately()
    {
        // Arrange
        _cachingService.TryGetCachedFile(CacheKey).Returns(Serialize(false, 5));
        var sut = CreateSut();
        await sut.EnsureLoadedAsync();

        // Act
        sut.SetUnitAnimationEnabled(true);

        // Assert
        sut.UnitAnimation.ShouldBe(new UnitAnimationSettings(true, 5));
        AssertPersisted(new UnitAnimationSettings(true, 5));
    }

    [Fact]
    public async Task SetUnitAnimationEnabled_WhileLoadPending_WhenLoadFails_ShouldKeepEditPendingWithoutSavingOverUnreadValues()
    {
        // Arrange
        var readStarted = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _cachingService.TryGetCachedFile(CacheKey).Returns(readStarted.Task);
        var sut = CreateSut();
        var load = sut.EnsureLoadedAsync();

        // Act
        sut.SetUnitAnimationEnabled(true);
        readStarted.SetException(new InvalidOperationException("cache is unavailable"));
        await load;

        // Assert
        sut.UnitAnimation.ShouldBe(new UnitAnimationSettings(true, UnitAnimationSettings.DefaultDurationSeconds));
        await _cachingService.DidNotReceive().SaveToCache(
            Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<string?>());
    }

    [Fact]
    public async Task PendingEdits_WhenLoadFails_ShouldBeMergedWithStoredValuesWhenARetrySucceeds()
    {
        // Arrange
        var readStarted = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _cachingService.TryGetCachedFile(CacheKey).Returns(
            readStarted.Task,
            Task.FromResult<byte[]?>(Serialize(false, 5)));
        var sut = CreateSut();
        var load = sut.EnsureLoadedAsync();

        // Act
        sut.SetUnitAnimationEnabled(true);
        sut.SetUnitAnimationDurationSeconds(4);
        readStarted.SetException(new InvalidOperationException("cache is unavailable"));
        await load;
        await sut.EnsureLoadedAsync();

        // Assert
        sut.UnitAnimation.ShouldBe(new UnitAnimationSettings(true, 4));
        AssertPersisted(new UnitAnimationSettings(true, 4));
    }

    private void AssertPersisted(UnitAnimationSettings expected)
    {
        var saves = _cachingService.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(IFileCachingService.SaveToCache))
            .ToArray();
        saves.Length.ShouldBe(1);
        saves[0].GetArguments()[0].ShouldBe(CacheKey);

        var persisted = saves[0].GetArguments()[1].ShouldBeOfType<byte[]>();
        JsonSerializer.Deserialize<UnitAnimationSettings>(persisted).ShouldBe(expected);
    }
}
