using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Bots.Models;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.Services;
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

    private static TestNewGameViewModel CreateSut()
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
            new RandomUnitSelector());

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

        protected override Task HandleCommandInternal(IGameCommand command) => Task.CompletedTask;
    }
}
