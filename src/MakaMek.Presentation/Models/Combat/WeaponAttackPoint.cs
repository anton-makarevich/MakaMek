namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// A point in map/content coordinates: the same space as <c>HexCoordinates.H</c>/<c>V</c> and the
/// canvas children that draw the board. Keeping it framework-neutral lets the origin and impact
/// geometry be tested without Avalonia.
/// </summary>
public readonly record struct WeaponAttackPoint(double X, double Y);
