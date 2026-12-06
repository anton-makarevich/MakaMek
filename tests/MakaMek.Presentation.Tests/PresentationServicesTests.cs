using System.Reactive.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Assets.Services;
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
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Substitute.For<ILocalizationService>());
        services.AddSingleton(Substitute.For<IDispatcherService>());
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
        services.AddCombatUiStateFactory();
        services.AddBattleMapServices();
        services.AddTransient<BattleMapViewModel>();

        // Act
        using var provider = services.BuildServiceProvider();

        // Assert
        provider.GetRequiredService<IUiStateFactory>().ShouldBeOfType<BattleMapUiStateFactory>();
        provider.GetRequiredService<PhaseAnimationGate>().ShouldNotBeNull();
        provider.GetRequiredService<PhaseAnimationScheduler>().ShouldNotBeNull();
        provider.GetRequiredService<BattleMapChildViewModelsFactory>().ShouldNotBeNull();
        provider.GetRequiredService<BattleMapViewModel>().ShouldNotBeNull();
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
}
