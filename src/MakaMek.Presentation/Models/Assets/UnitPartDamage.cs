using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Presentation.Models.Assets;

/// <summary>
/// Immutable damage state of one unit location, captured from an <see cref="IUnit"/>.
/// </summary>
public readonly record struct UnitPartDamage(
    PartLocation Location,
    bool IsDestroyed,
    int CurrentArmor,
    int MaxArmor,
    int CurrentRearArmor,
    int MaxRearArmor,
    int CurrentStructure,
    int MaxStructure);
