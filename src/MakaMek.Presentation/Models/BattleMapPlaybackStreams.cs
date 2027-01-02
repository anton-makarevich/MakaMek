using System.Reactive.Linq;
using System.Reactive.Subjects;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Combat;
using Sanet.MakaMek.Presentation.Models.Movement;
using Sanet.MakaMek.Presentation.Models.Settings;
using Sanet.MakaMek.Presentation.ViewModels.Settings;
using Sanet.MakaMek.Services;

namespace Sanet.MakaMek.Presentation.Models;

/// <summary>
/// The presentation streams unit controls subscribe to: movement commands, placement interruptions,
/// resolved weapon effects and immutable unit state snapshots. Only publishing and disposal live
/// here; the board decides when to reset.
/// </summary>
public sealed class BattleMapPlaybackStreams : IDisposable
{
    private readonly GamePresentationService? _gamePresentation;
    private readonly Subject<MoveUnitCommand> _unitMoveCommands = new();
    private readonly Subject<UnitPlaybackInterruption> _playbackInterruptions = new();
    private readonly Subject<WeaponAttackVisualRequest> _weaponAttackVisuals = new();
    private readonly BattleMapUnitStatePublisher? _unitStatePublisher;
    private bool _disposed;

    public BattleMapPlaybackStreams(
        GamePresentationService? gamePresentation = null,
        IDispatcherService? dispatcherService = null,
        Func<IReadOnlyList<UnitState>>? createUnitStates = null)
    {
        _gamePresentation = gamePresentation;
        if (dispatcherService is not null && createUnitStates is not null)
        {
            _unitStatePublisher = new BattleMapUnitStatePublisher(
                dispatcherService.Scheduler,
                createUnitStates);
        }
        else if (dispatcherService is not null || createUnitStates is not null)
        {
            throw new ArgumentException(
                "Unit state snapshots require both a dispatcher service and a state provider.");
        }
    }

    /// <summary>
    /// Movement commands, already delivered on the UI dispatcher, for unit controls to animate along
    /// their path.
    /// </summary>
    public IObservable<MoveUnitCommand> UnitMoveCommands => _unitMoveCommands.AsObservable();

    /// <summary>
    /// Placement changes that must cancel a running movement playback.
    /// </summary>
    public IObservable<UnitPlaybackInterruption> UnitPlaybackInterruptions =>
        _playbackInterruptions.AsObservable();

    /// <summary>
    /// Resolved weapon attacks that should be shown as a board effect.
    /// </summary>
    public IObservable<WeaponAttackVisualRequest> WeaponAttackVisuals =>
        _weaponAttackVisuals.AsObservable();

    /// <summary>
    /// Immutable unit snapshots emitted on the UI dispatcher whenever unit-visible state changes.
    /// </summary>
    public IObservable<UnitState> UnitStates =>
        _unitStatePublisher?.States
        ?? throw new InvalidOperationException("Unit state snapshots are not configured.");

    /// <summary>
    /// Marks the unit snapshots stale and schedules one coalesced dispatcher flush.
    /// </summary>
    public void InvalidateUnitStates() => _unitStatePublisher?.Invalidate();

    /// <summary>
    /// Length of one movement playback, from the user's settings. Units move instantly while unit
    /// animations are disabled because no playback command is published in that case.
    /// </summary>
    public TimeSpan UnitAnimationDuration =>
        _gamePresentation?.UnitAnimation.Duration
        ?? UnitAnimationSettings.Default.Duration;

    /// <summary>
    /// Forwards playback-relevant commands to the unit controls. Movement commands animate along their
    /// path; placement-changing commands cancel a playback that the model has already superseded.
    /// </summary>
    public void Publish(IGameCommand command)
    {
        if (_disposed) return;

        if (command is MoveUnitCommand { MovementPath.Count: > 0 } move
            && _gamePresentation?.UnitAnimation.IsEnabled == true
            && move.MovementType != MovementType.StandingStill)
        {
            _unitMoveCommands.OnNext(move);
            return;
        }

        if (command.TryGetPlaybackInterruption(out var interruption))
            _playbackInterruptions.OnNext(interruption);
    }

    public void PublishWeaponAttackVisual(WeaponAttackVisualRequest request)
    {
        if (_disposed) return;
        _weaponAttackVisuals.OnNext(request);
    }

    /// <summary>
    /// Cancels every running playback; called when the game or the view is replaced.
    /// </summary>
    public void Reset()
    {
        if (_disposed) return;
        _playbackInterruptions.OnNext(UnitPlaybackInterruption.ResetAll);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _unitMoveCommands.OnCompleted();
        _unitMoveCommands.Dispose();
        _playbackInterruptions.OnCompleted();
        _playbackInterruptions.Dispose();
        _weaponAttackVisuals.OnCompleted();
        _weaponAttackVisuals.Dispose();
        _unitStatePublisher?.Dispose();
    }
}
