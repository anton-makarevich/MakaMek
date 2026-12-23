using System.Reactive.Concurrency;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Map.Services;
using Sanet.MakaMek.Presentation.Models;
using Sanet.MakaMek.Presentation.UiStates;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.BattleMapChildren;
using Sanet.MakaMek.Presentation.ViewModels.Settings;
using Sanet.MakaMek.Services;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests;

public class PresentationServicesTests
{
    [Fact]
    public void AddCombatUiStateFactory_RegistersFactory()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton(Substitute.For<ILocalizationService>());

        // Act
        services.AddCombatUiStateFactory();

        // Assert
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<ICombatUiStateFactory>().ShouldBeOfType<CombatUiStateFactory>();
    }

    [Fact]
    public void AddCombatUiStateFactory_ReturnsTheSameCollection()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        var result = services.AddCombatUiStateFactory();

        // Assert
        result.ShouldBeSameAs(services);
    }

    [Fact]
    public void AddBattleMapServices_ResolvesTheBattleMapAndItsInjectedCollaborators()
    {
        // Act
        using var provider = BuildBattleMapProvider(Substitute.For<IDispatcherService>());

        // Assert
        provider.GetRequiredService<IUiStateFactory>().ShouldBeOfType<BattleMapUiStateFactory>();
        provider.GetRequiredService<PhaseAnimationGate>().ShouldNotBeNull();
        provider.GetRequiredService<PhaseAnimationScheduler>().ShouldNotBeNull();
        provider.GetRequiredService<BattleMapChildViewModelsFactory>().ShouldNotBeNull();
        provider.GetRequiredService<BattleMapViewModel>().ShouldNotBeNull();
    }

    [Fact]
    public void AddBattleMapServices_GivesEachBattleMapItsOwnAnimationQueue()
    {
        // Arrange
        var dispatcherService = Substitute.For<IDispatcherService>();
        dispatcherService.Scheduler.Returns(Scheduler.Immediate);
        dispatcherService.RunOnUIThread(Arg.InvokeDelegate<Action>());
        using var provider = BuildBattleMapProvider(dispatcherService);

        var first = provider.GetRequiredService<BattleMapViewModel>();
        var second = provider.GetRequiredService<BattleMapViewModel>();
        try
        {
            var commands = new Subject<IGameCommand>();
            var game = Substitute.For<IClientGame>();
            game.Turn.Returns(1);
            game.TurnPhase.Returns(PhaseNames.Movement);
            game.AlivePlayers.Returns([]);
            game.Commands.Returns(commands);
            game.TurnChanges.Returns(Observable.Never<int>());
            game.PhaseChanges.Returns(Observable.Never<PhaseNames>());
            game.PhaseStepChanges.Returns(Observable.Never<PhaseStepState?>());
            first.Game = game;

            first.NotifyPhaseAnimationStarted(TimeSpan.FromSeconds(30));
            var commandLogLength = first.CommandLog.Count;
            commands.OnNext(new ChangePhaseCommand
            {
                GameOriginId = Guid.NewGuid(),
                Phase = PhaseNames.End
            });
            first.IsPresentationCatchingUp.ShouldBeTrue("the phase change waits behind the animation");

            // Act: the other board tearing down must not clear this board's queue.
            second.Dispose();
            first.ExpirePhaseAnimationDeadline();

            // Assert
            first.IsPresentationCatchingUp.ShouldBeFalse();
            first.CommandLog.Count.ShouldBe(commandLogLength + 1,
                "the first board's phase change must replay on its own deadline");
        }
        finally
        {
            first.Dispose();
            second.Dispose();
        }
    }

    [Fact]
    public void AddBattleMapServices_InjectsGameManagerForHostingTeardown()
    {
        // Arrange
        var dispatcherService = Substitute.For<IDispatcherService>();
        var gameManager = Substitute.For<IGameManager>();
        using var provider = BuildBattleMapProvider(dispatcherService, gameManager);
        var board = provider.GetRequiredService<BattleMapViewModel>();

        // Act
        board.Dispose();

        // Assert
        gameManager.Received(1).StopHosting();
    }

    [Fact]
    public void AddBattleMapServices_ReturnsTheSameCollection()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        var result = services.AddBattleMapServices();

        // Assert
        result.ShouldBeSameAs(services);
    }

    private static ServiceProvider BuildBattleMapProvider(
        IDispatcherService dispatcherService,
        IGameManager? gameManager = null)
    {
        var localizationService = Substitute.For<ILocalizationService>();
        localizationService.GetString(Arg.Any<string>()).Returns("{0}");

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(localizationService);
        services.AddSingleton(dispatcherService);
        services.AddSingleton(Substitute.For<IRulesProvider>());
        services.AddSingleton(Substitute.For<IImageService>());
        services.AddSingleton(Substitute.For<ITerrainAssetService>());
        services.AddSingleton(Substitute.For<IPlatformService>());
        services.AddSingleton(Substitute.For<ITerrainBitmaskService>());
        services.AddSingleton(Substitute.For<IPdfExportService>());
        services.AddSingleton(Substitute.For<IFileService>());
        services.AddSingleton(new GamePresentationService(
            Substitute.For<IFileCachingService>(),
            NullLogger<GamePresentationService>.Instance));
        var adapter = Substitute.For<ICommandTransportAdapter>();
        adapter.ConnectionStatusChanges.Returns(Observable.Never<ConnectionStatus>());
        var commandPublisher = Substitute.For<ICommandPublisher>();
        commandPublisher.Adapter.Returns(adapter);
        services.AddSingleton(commandPublisher);
        services.AddSingleton(gameManager ?? Substitute.For<IGameManager>());
        services.AddCombatUiStateFactory();
        services.AddBattleMapServices();
        services.AddTransient<BattleMapViewModel>();

        return services.BuildServiceProvider();
    }
}
