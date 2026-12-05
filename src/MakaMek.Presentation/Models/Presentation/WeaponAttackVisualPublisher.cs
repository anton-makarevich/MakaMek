using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Presentation.Models.Combat;
using Sanet.MakaMek.Presentation.ViewModels.Settings;

namespace Sanet.MakaMek.Presentation.Models.Presentation;

/// <summary>
/// Turns a weapon attack resolution into the request the board uses to draw the attack. A resolution
/// is published at most once: the id is recorded before the visual is resolved, so a replay cannot
/// draw the same effect twice.
/// </summary>
public sealed class WeaponAttackVisualPublisher
{
    private readonly GamePresentationService? _gamePresentation;
    private readonly HashSet<Guid> _shownResolutions = [];

    public WeaponAttackVisualPublisher(GamePresentationService? gamePresentation)
    {
        _gamePresentation = gamePresentation;
    }

    /// <summary>
    /// Builds the board effect for a resolution, or returns null when the effect must not be drawn.
    /// The gate is armed by the view only after it has confirmed the units carry the v2 part
    /// metadata the effect needs.
    /// </summary>
    public WeaponAttackVisualRequest? CreateRequest(IClientGame? game,
        WeaponAttackResolutionCommand command)
    {
        if (game == null || _gamePresentation?.UnitAnimation.IsEnabled != true) return null;
        if (command.WeaponData.Assignments.Count == 0) return null;
        if (!_shownResolutions.Add(command.ResolutionId)) return null;

        var style = command.WeaponData.Type.Resolve();
        if (style is null) return null;

        var units = game.GetAllUnits();
        var attacker = units.FirstOrDefault(unit => unit.Id == command.AttackerId);
        var target = units.FirstOrDefault(unit => unit.Id == command.TargetId);
        if (attacker == null || target == null) return null;

        var missilesHit = command.ResolutionData.HitLocationsData?.MissilesHit ?? 0;
        var assignment = command.WeaponData.Assignments[0];
        var (clusterSize, clusterCount) = attacker.GetMountedWeaponClusters(
            assignment.Location, assignment.FirstSlot);
        return new WeaponAttackVisualRequest(
            attacker.Id,
            target.Id,
            command.WeaponData.Type,
            assignment.Location,
            ResolveTargetPart(command.ResolutionData),
            command.ResolutionData.IsHit,
            attacker.Owner?.Tint ?? "#FFFFFF",
            command.WeaponData.Type.ResolveSalvoCount(missilesHit),
            style,
            clusterSize,
            clusterCount);
    }

    /// <summary>
    /// Allows resolutions to be published again after the game or the view is replaced.
    /// </summary>
    public void Reset() => _shownResolutions.Clear();

    private static PartLocation ResolveTargetPart(AttackResolutionData resolution)
    {
        var hitLocation = resolution.HitLocationsData?.HitLocations.FirstOrDefault();
        if (hitLocation is null) return PartLocation.CenterTorso;

        return hitLocation.Damage.Count > 0
            ? hitLocation.Damage[0].Location
            : hitLocation.InitialLocation;
    }
}
