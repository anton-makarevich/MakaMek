using NSubstitute;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Bots.Models;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Players;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units.Pilots;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Setup;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.Setup;

public class LobbyCommandHandlerTests
{
    private readonly Guid _serverGameId = Guid.NewGuid();
    private readonly IGameManager _gameManager = Substitute.For<IGameManager>();
    private readonly GameSetupSession _session;

    public LobbyCommandHandlerTests()
    {
        _gameManager.ServerGameId.Returns(_serverGameId);
        _session = new GameSetupSession(
            Substitute.For<IUnitsLoader>(),
            Substitute.For<IDispatcherService>(),
            Substitute.For<IGameFactory>(),
            Substitute.For<IMechFactory>(),
            Substitute.For<IBattleValueCalculator>(),
            Substitute.For<IBotManager>(),
            new DefaultPlayerStore(Substitute.For<IFileCachingService>()),
            new GameSetupDialogService(
                Substitute.For<IMechFactory>(),
                Substitute.For<IBattleValueCalculator>(),
                tint => new ColorPickerViewModel(tint)),
            new LocalPlayerCommands(Substitute.For<IBotManager>()),
            new RandomUnitSelector(),
            Substitute.For<IPilotProvider>());
    }

    [Fact]
    public async Task HandleAsync_JoinEcho_ForLocalPlayer_ClearsJoinError()
    {
        var playerVm = CreateLocalPlayerOutOfLobby();

        await CreateHandler().HandleAsync(new JoinGameCommand
        {
            GameOriginId = _serverGameId,
            PlayerId = playerVm.Player.Id,
            PlayerName = playerVm.Player.Name,
            Units = [],
            Tint = "#FFFFFF",
            PilotAssignments = []
        }, _ => { });

        playerVm.Player.Status.ShouldBe(PlayerStatus.Joined);
        playerVm.JoinErrorMessage.ShouldBeNull();
    }

    [Theory]
    [InlineData(PlayerStatus.Joined)]
    [InlineData(PlayerStatus.Ready)]
    public async Task HandleAsync_AcceptedStatusUpdate_ClearsJoinError(PlayerStatus status)
    {
        var playerVm = CreateLocalPlayerOutOfLobby();

        await CreateHandler().HandleAsync(new UpdatePlayerStatusCommand
        {
            GameOriginId = _serverGameId,
            PlayerId = playerVm.Player.Id,
            PlayerStatus = status
        }, _ => { });

        playerVm.Player.Status.ShouldBe(status);
        playerVm.JoinErrorMessage.ShouldBeNull();
    }

    [Fact]
    public async Task HandleAsync_StatusUpdateToNotJoined_KeepsJoinError()
    {
        var playerVm = CreateLocalPlayerOutOfLobby();

        await CreateHandler().HandleAsync(new UpdatePlayerStatusCommand
        {
            GameOriginId = _serverGameId,
            PlayerId = playerVm.Player.Id,
            PlayerStatus = PlayerStatus.NotJoined
        }, _ => { });

        playerVm.JoinErrorMessage.ShouldBe("Join failed");
    }

    private LobbyCommandHandler CreateHandler() => new(_gameManager, _session);

    private PlayerViewModel CreateLocalPlayerOutOfLobby()
    {
        var player = new Player(PlayerData.CreateDefault(), PlayerControlType.Human);
        var playerVm = new PlayerViewModel(player, isLocalPlayer: true)
        {
            JoinErrorMessage = "Join failed"
        };
        _session.Players.Add(playerVm);
        return playerVm;
    }
}
