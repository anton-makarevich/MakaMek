using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;

namespace Sanet.MakaMek.Core.Models.Game.Phases;

public class HeatPhase(ServerGame game) : GamePhase(game)
{
    private int _currentPlayerIndex;
    private int _currentUnitIndex;
    
    // List of players in initiative order for heat resolution
    private List<IPlayer> _playersInOrder = [];
    private List<IUnit> _currentPlayerUnits = [];

    public override void Enter()
    {
        // Initialize a heat resolution process
        _playersInOrder = [.. Game.InitiativeOrder];
        _currentPlayerIndex = 0;
        _currentUnitIndex = 0;
        _currentPlayerUnits = SnapshotUnits();
        
        // Start processing heat for all units
        ProcessNextUnitHeat();
    }

    public override void HandleCommand(IGameCommand command)
    {
        // No commands to handle in this phase
    }

    public override PhaseNames Name => PhaseNames.Heat;
    
    private void ProcessNextUnitHeat()
    {
        // Check if we've processed all players
        if (_currentPlayerIndex >= _playersInOrder.Count)
        {
            Game.TransitionToNextPhase(Name);
            return;
        }

        // Check if we've processed all units for the current player
        if (_currentUnitIndex >= _currentPlayerUnits.Count)
        {
            MoveToNextPlayer();
            ProcessNextUnitHeat();
            return;
        }

        var currentUnit = _currentPlayerUnits[_currentUnitIndex];
        
        // Calculate and apply heat for the current unit
        CalculateAndApplyHeat(currentUnit);
        
        // Move to the next unit
        _currentUnitIndex++;
        
        // Continue processing heat for the next unit
        ProcessNextUnitHeat();
    }
    
    private void MoveToNextPlayer()
    {
        _currentPlayerIndex++;
        _currentUnitIndex = 0;
        _currentPlayerUnits = SnapshotUnits();
    }

    private List<IUnit> SnapshotUnits() =>
        _currentPlayerIndex < _playersInOrder.Count
            ? [.. _playersInOrder[_currentPlayerIndex].Units.Where(unit => !unit.IsDestroyed)]
            : [];
    
    private void CalculateAndApplyHeat(IUnit unit)
    {
        // Store previous heat before applying new heat
        var previousHeat = unit.CurrentHeat;
        
        // Get heat data from the unit
        var heatData = unit.GetHeatData(Game.RulesProvider);
        
        // Publish heat updated command
        PublishHeatUpdatedCommand(
            unit, 
            heatData,
            previousHeat);
    }
    
    private void PublishHeatUpdatedCommand(
        IUnit unit, 
        HeatData heatData,
        int previousHeat)
    {
        var command = new HeatUpdatedCommand
        {
            UnitId = unit.Id,
            HeatData = heatData,
            PreviousHeat = previousHeat,
            Timestamp = DateTime.UtcNow,
            GameOriginId = Game.Id
        };
        
        Game.OnHeatUpdate(command);

        Game.CommandPublisher.PublishCommand(command);

        // Check for heat shutdown after applying heat
        CheckForUnitHeatShutdown(unit);

        // Check for heat-triggered ammo explosions
        var ammoExplosionResolved = CheckForUnitHeatAmmoExplosion(unit);

        // Check for automatic restart if unit was shutdown due to heat
        CheckForUnitAutomaticRestart(unit);

        // Process consciousness rolls for any remaining heat damage to the pilot
        if (!ammoExplosionResolved)
            ProcessConsciousnessRollsForUnit(unit);
    }

    private void CheckForUnitAutomaticRestart(IUnit unit)
    {
        if (unit is not Mech mech) return;
        if (!mech.IsShutdown) return;
        if (!mech.CurrentShutdownData.HasValue) return;

        var shutdownData = mech.CurrentShutdownData.Value;

        // Only check for automatic restart for heat shutdowns from previous turns
        if (shutdownData.Reason != ShutdownReason.Heat || shutdownData.Turn >= Game.Turn) return;

        var restartCommand = Game.HeatEffectsCalculator.AttemptRestart(mech, Game.Turn);
        if (restartCommand == null) return;
        
        var broadcastCommand = restartCommand.Value;
        broadcastCommand.GameOriginId = Game.Id;

        Game.OnMechRestart(broadcastCommand);
        Game.CommandPublisher.PublishCommand(broadcastCommand);
    }

    private void CheckForUnitHeatShutdown(IUnit unit)
    {
        if (unit is not Mech mech) return;

        var shutdownCommand = Game.HeatEffectsCalculator.CheckForHeatShutdown(mech, Game.Turn);
        if (shutdownCommand == null) return;

        var broadcastCommand = shutdownCommand.Value;
        broadcastCommand.GameOriginId = Game.Id;
        Game.OnUnitShutdown(broadcastCommand);
        Game.CommandPublisher.PublishCommand(broadcastCommand);
    }

    private bool CheckForUnitHeatAmmoExplosion(IUnit unit)
    {
        if (unit is not Mech mech) return false;

        var explosionCommand = Game.HeatEffectsCalculator.CheckForHeatAmmoExplosion(mech);
        if (explosionCommand == null) return false;

        Game.ResolveAmmoExplosionAndPilotConsequences(
            explosionCommand.Value,
            Game.CommandPublisher.PublishCommand);
        return true;
    }
}
