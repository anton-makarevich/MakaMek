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
    private static readonly PartLocation[] MappedLocations = Enum.GetValues<PartLocation>();
    private readonly UnitPartDamage[] _parts;

    /// <summary>Nothing to show: the unit has no mapped parts or is undamaged and not destroyed.</summary>
    public static UnitDamageSnapshot Empty { get; } = new([], isPristine: true);

    public UnitDamageSnapshot(IReadOnlyList<UnitPartDamage> parts)
    {
        _parts = new UnitPartDamage[parts.Count];
        for (var index = 0; index < parts.Count; index++)
        {
            _parts[index] = parts[index];
        }

        SortByLocation(_parts);
        IsPristine = CalculateIsPristine(_parts);
    }

    private UnitDamageSnapshot(UnitPartDamage[] sortedParts, bool isPristine)
    {
        _parts = sortedParts;
        IsPristine = isPristine;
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

        var captured = new UnitPartDamage[parts.Count];
        var count = 0;
        var isPristine = true;
        foreach (var location in MappedLocations)
        {
            if (!parts.TryGetValue(location, out var part))
            {
                continue;
            }

            var torso = part as Torso;
            var damage = new UnitPartDamage(
                location,
                part.IsDestroyed,
                part.CurrentArmor,
                part.MaxArmor,
                torso?.CurrentRearArmor ?? 0,
                torso?.MaxRearArmor ?? 0,
                part.CurrentStructure,
                part.MaxStructure);
            captured[count++] = damage;
            if (isPristine && !IsPartPristine(damage))
            {
                isPristine = false;
            }
        }

        if (count == 0)
        {
            return Empty;
        }

        if (count < captured.Length)
        {
            Array.Resize(ref captured, count);
        }

        return new UnitDamageSnapshot(captured, isPristine);
    }

    /// <summary>
    /// Allocation-free change detector matching <see cref="Capture"/>. Pollers compare this value
    /// first and only allocate a snapshot when the unit's damage state actually changed.
    /// </summary>
    public static long GetChangeSignature(IUnit unit)
    {
        var parts = unit.Parts;
        if (parts is null || parts.Count == 0)
        {
            return 0;
        }

        var hash = 14695981039346656037UL;
        foreach (var location in MappedLocations)
        {
            if (!parts.TryGetValue(location, out var part))
            {
                continue;
            }

            var torso = part as Torso;
            Mix(ref hash, (int)location);
            Mix(ref hash, part.IsDestroyed ? 1 : 0);
            Mix(ref hash, part.CurrentArmor);
            Mix(ref hash, part.MaxArmor);
            Mix(ref hash, torso?.CurrentRearArmor ?? 0);
            Mix(ref hash, torso?.MaxRearArmor ?? 0);
            Mix(ref hash, part.CurrentStructure);
            Mix(ref hash, part.MaxStructure);
        }

        return unchecked((long)hash);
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

    private static void SortByLocation(UnitPartDamage[] parts)
    {
        for (var index = 1; index < parts.Length; index++)
        {
            var current = parts[index];
            var compare = index - 1;
            while (compare >= 0 && parts[compare].Location > current.Location)
            {
                parts[compare + 1] = parts[compare];
                compare--;
            }

            parts[compare + 1] = current;
        }
    }

    private static bool CalculateIsPristine(UnitPartDamage[] parts)
    {
        foreach (var part in parts)
        {
            if (!IsPartPristine(part)) return false;
        }

        return true;
    }

    private static bool IsPartPristine(UnitPartDamage part) =>
        !part.IsDestroyed &&
        part.CurrentArmor == part.MaxArmor &&
        part.CurrentRearArmor == part.MaxRearArmor &&
        part.CurrentStructure == part.MaxStructure;

    private static void Mix(ref ulong hash, int value)
    {
        hash ^= (uint)value;
        hash *= 1099511628211UL;
    }
}
