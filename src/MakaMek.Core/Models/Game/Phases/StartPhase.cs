using Sanet.MakaMek.Core.Models.Logger;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Core.Models.Game.Phases;

public class StartPhase(ServerGame game) : GamePhase(game)
{
    public override void HandleCommand(IGameCommand command)
    {
        switch (command)
        {
            case JoinGameCommand joinGameCommand:
                Game.Logger.LogJoinGameCommandReceived(joinGameCommand.PlayerName);
                // Players join with roster data only; battle state is established by the host.
                var acceptedJoinCommand = joinGameCommand with
                {
                    Units = [.. joinGameCommand.Units.Select(unit => unit with { State = null })]
                };
                var broadcastJoinCommand = acceptedJoinCommand with { GameOriginId = Game.Id };
                var admission = Game.AdmitPlayer(acceptedJoinCommand);
                if (admission.IsValid)
                {
                    Game.CommandPublisher.PublishCommand(broadcastJoinCommand);
                }
                else
                {
                    Game.RejectCommand(joinGameCommand, admission.ErrorCode ?? ErrorCode.UnknownError);
                }
                break;
            case UpdatePlayerStatusCommand playerStatusCommand:
                Game.Logger.LogUpdatePlayerStatusCommandReceived(playerStatusCommand.PlayerId, playerStatusCommand.PlayerStatus);
                var broadcastStatusCommand = playerStatusCommand with { GameOriginId = Game.Id };
                Game.OnPlayerStatusUpdated(playerStatusCommand);
                Game.CommandPublisher.PublishCommand(broadcastStatusCommand);
                break;
            case RequestGameLobbyStatusCommand:
                // Send information about all currently joined players to the requesting client
                SendLobbyStatusToClients();
                break;
        }
    }

    private void SendLobbyStatusToClients()
    {
        // Snapshot the config and roster under the roster lock so the snapshot cannot be
        // published after (and overwrite) a newer config update on the clients.
        lock (Game.PlayerRosterLock)
        {
            // Publish the current server config first so clients can validate/filter before staging
            Game.CommandPublisher.PublishCommand(Game.CreateGameServerConfigUpdatedCommand(Game.ServerConfig));

            foreach (var player in Game.Players)
            {
                Game.CommandPublisher.PublishCommand(CreateJoinCommand(player));
            }
        }

        // Send the current battle map to the requesting client so late joiners see the lobby map
        if (Game.BattleMap != null)
        {
            var mapCommand = new SetBattleMapCommand
            {
                GameOriginId = Game.Id,
                MapData = Game.BattleMap.ToData()
            };
            Game.CommandPublisher.PublishCommand(mapCommand);
        }
    }

    private JoinGameCommand CreateJoinCommand(IPlayer player)
    {
        var unitDataList = new List<UnitData>();
        var pilotAssignments = new List<PilotAssignmentData>();
        foreach (var unit in player.Units)
        {
            unitDataList.Add(unit.ToData());
            pilotAssignments.Add(new PilotAssignmentData
            {
                UnitId = unit.Id,
                PilotData = unit.Pilot!.ToData()
            });
        }

        return new JoinGameCommand
        {
            PlayerId = player.Id,
            PlayerName = player.Name,
            Tint = player.Tint,
            Units = unitDataList,
            GameOriginId = Game.Id,
            Timestamp = DateTime.UtcNow,
            PilotAssignments = pilotAssignments
        };
    }

    private bool AllPlayersReady()
    {
        return Game.Players.Count > 0 && 
               Game.Players.Count(p => p.Status == PlayerStatus.Ready) == Game.Players.Count;
    }

    public override PhaseNames Name => PhaseNames.Start;

    public void TryTransitionToNextPhase()
    {
        // Check if all players are ready AND the map is set
        if (AllPlayersReady() && Game.BattleMap != null)
        {
            Game.TransitionToNextPhase(Name);
        }
    }
}
