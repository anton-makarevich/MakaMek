using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;

namespace Sanet.MakaMek.Presentation.Models.Assets;

/// <summary>
/// Immutable snapshot of every mapped location of a unit. The snapshot compares structurally so
/// controls can poll a unit and recompose their visuals only when armor, structure, rear armor or
/// destruction changes.
/// </summary>
public sealed class UnitDamageSnapshot : IEquatable<UnitDamageSnapshot>
{
    private readonly UnitPartDamage[] _parts;

    /// <summary>Nothing to show: the unit has no mapped parts or is undamaged and not destroyed.</summary>
    public static UnitDamageSnapshot Empty { get; } = new([]);

    public UnitDamageSnapshot(IReadOnlyList<UnitPartDamage> parts)
    {
        _parts = [.. parts.OrderBy(part => part.Location)];
        IsPristine = _parts.All(part =>
            !part.IsDestroyed &&
            part.CurrentArmor == part.MaxArmor &&
            part.CurrentRearArmor == part.MaxRearArmor &&
            part.CurrentStructure == part.MaxStructure);
    }

    /// <summary>The captured locations in a stable order.</summary>
    public IReadOnlyList<UnitPartDamage> Parts => _parts;

    /// <summary>True when every mapped part is undamaged and not destroyed.</summary>
    public bool IsPristine { get; }

    /// <summary>
    /// Snapshots the current armor, rear armor, structure and destruction state of every part the
    /// unit exposes.
    /// </summary>
    public static UnitDamageSnapshot Capture(IUnit unit)
    {
        var parts = unit.Parts;
        if (parts is null || parts.Count == 0)
        {
            return Empty;
        }

        var captured = new List<UnitPartDamage>(parts.Count);
        foreach (var location in Enum.GetValues<PartLocation>())
        {
            if (!parts.TryGetValue(location, out var part))
            {
                continue;
            }

            var torso = part as Torso;
            captured.Add(new UnitPartDamage(
                location,
                part.IsDestroyed,
                part.CurrentArmor,
                part.MaxArmor,
                torso?.CurrentRearArmor ?? 0,
                torso?.MaxRearArmor ?? 0,
                part.CurrentStructure,
                part.MaxStructure));
        }

        return captured.Count == 0 ? Empty : new UnitDamageSnapshot(captured);
    }

    public bool Equals(UnitDamageSnapshot? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null || _parts.Length != other._parts.Length) return false;

        for (var index = 0; index < _parts.Length; index++)
        {
            if (!_parts[index].Equals(other._parts[index])) return false;
        }

        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as UnitDamageSnapshot);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var part in _parts)
        {
            hash.Add(part);
        }

        return hash.ToHashCode();
    }
}
