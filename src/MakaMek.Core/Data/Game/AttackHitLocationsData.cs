using Sanet.MakaMek.Core.Models.Game.Dice;

namespace Sanet.MakaMek.Core.Data.Game;

/// <summary>
/// Represents all hit locations from a weapon attack
/// </summary>
public record AttackHitLocationsData(
    List<LocationHitData> HitLocations,
    int TotalDamage,
    List<DiceResult> ClusterRoll,
    int MissilesHit):HitLocationsData(HitLocations,TotalDamage);