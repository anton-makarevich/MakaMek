using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Bots.Models;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Sanet.MakaMek.Services;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels;

public class NewGameViewModelTests
{
    [Fact]
    public void Defaults_DescribeReadOnlyNonHostScreenWithoutBattleValueLimit()
    {
        var sut = CreateSut();

        sut.IsHost.ShouldBeFalse();
        sut.IsBattleValueLimitEnabled.ShouldBeFalse();
        sut.BattleValueLimit.ShouldBe(GameServerConfig.DefaultBattleValueLimit);
        sut.CanEditBattleValueLimit.ShouldBeFalse();
        sut.BattleValueSettingsSummary.ShouldBe(string.Empty);
    }

    [Fact]
    public void BattleValueLimitSetters_AreIgnoredOnTheBaseScreen()
    {
        var sut = CreateSut();

        sut.IsBattleValueLimitEnabled = true;
        sut.BattleValueLimit = 1200;

        sut.IsBattleValueLimitEnabled.ShouldBeFalse();
        sut.BattleValueLimit.ShouldBe(GameServerConfig.DefaultBattleValueLimit);
    }

    [Fact]
    public async Task LocallyCreatedPlayers_ShareTheSessionPilotProvider_WithoutRepeatingNames()
    {
        var sut = CreateSut(CreatePilotProvider("Alpha One\nBeta Two\n"));

        await sut.AddPlayerForTest();
        await sut.AddPlayerForTest();
        await sut.Players[0].AddUnit(MechFactoryTests.CreateDummyMechData() with { Id = Guid.NewGuid() }, battleValue: 0);
        await sut.Players[1].AddUnit(MechFactoryTests.CreateDummyMechData() with { Id = Guid.NewGuid() }, battleValue: 0);

        var names = sut.Players.Select(p => p.Units.Single().PilotName).ToHashSet();
        names.Count.ShouldBe(2);
        names.ShouldContain("Alpha One");
        names.ShouldContain("Beta Two");
    }

    [Fact]
    public async Task NewSession_GetsAFreshPilotProviderCursor()
    {
        var firstSession = CreateSut(CreatePilotProvider("Alpha One\nBeta Two\n"));
        var secondSession = CreateSut(CreatePilotProvider("Alpha One\nBeta Two\n"));

        await firstSession.AddPlayerForTest();
        await firstSession.Players[0].AddUnit(MechFactoryTests.CreateDummyMechData() with { Id = Guid.NewGuid() }, battleValue: 0);
        await firstSession.Players[0].AddUnit(MechFactoryTests.CreateDummyMechData() with { Id = Guid.NewGuid() }, battleValue: 0);
        var firstSessionNames = firstSession.Players[0].Units.Select(u => u.PilotName).ToHashSet();

        await secondSession.AddPlayerForTest();
        await secondSession.Players[0].AddUnit(MechFactoryTests.CreateDummyMechData() with { Id = Guid.NewGuid() }, battleValue: 0);
        await secondSession.Players[0].AddUnit(MechFactoryTests.CreateDummyMechData() with { Id = Guid.NewGuid() }, battleValue: 0);
        var secondSessionNames = secondSession.Players[0].Units.Select(u => u.PilotName).ToHashSet();

        firstSessionNames.Count.ShouldBe(2);
        secondSessionNames.SetEquals(firstSessionNames).ShouldBeTrue();
    }

    private static PilotProvider CreatePilotProvider(string content) =>
        new(
            () => new MemoryStream(Encoding.UTF8.GetBytes(content)),
            NullLogger<PilotProvider>.Instance);

    private static TestNewGameViewModel CreateSut(IPilotProvider? pilotProvider = null)
    {
        var cachingService = Substitute.For<IFileCachingService>();
        var session = new GameSetupSession(
            Substitute.For<IUnitsLoader>(),
            Substitute.For<IDispatcherService>(),
            Substitute.For<IGameFactory>(),
            Substitute.For<IMechFactory>(),
            Substitute.For<IBattleValueCalculator>(),
            Substitute.For<IBotManager>(),
            new DefaultPlayerStore(cachingService),
            new GameSetupDialogService(
                Substitute.For<IMechFactory>(),
                Substitute.For<IBattleValueCalculator>(),
                tint => new ColorPickerViewModel(tint)),
            new LocalPlayerCommands(Substitute.For<IBotManager>()),
            new RandomUnitSelector(),
            pilotProvider ?? Substitute.For<IPilotProvider>());

        return new TestNewGameViewModel(
            session,
            Substitute.For<IImageService>(),
            Substitute.For<ILogger>());
    }

    private sealed class TestNewGameViewModel : NewGameViewModel
    {
        public TestNewGameViewModel(GameSetupSession session, IImageService imageService, ILogger logger)
            : base(session, imageService, logger)
        {
        }

        public override bool CanPublishCommands => false;

        public Task AddPlayerForTest() => AddPlayer();

        protected override Task HandleCommandInternal(IGameCommand command) => Task.CompletedTask;
    }
}
