namespace Sanet.MakaMek.Services;

/// <summary>
/// Exact value-type key for a resolved unit damage mask overlay. It stores sorted part entries
/// (destroyed limbs and damaged locations) rather than a fixed set of location slots, so it supports
/// any number of unit parts while remaining structural for dictionary equality and hashing.
/// </summary>
public readonly struct UnitDamageMaskKey : IEquatable<UnitDamageMaskKey>
{
    private readonly (int PartId, bool Blackened, double Damage)[]? _effects;
    private readonly int _hashCode;

    public UnitDamageMaskKey(
        IReadOnlyCollection<int> blackenedPartIds,
        IReadOnlyDictionary<int, double> damageByPartId)
    {
        var count = blackenedPartIds.Count + damageByPartId.Count;
        if (count == 0)
        {
            _effects = null;
            _hashCode = 0;
            return;
        }

        var effects = new (int PartId, bool Blackened, double Damage)[count];
        var index = 0;
        foreach (var partId in blackenedPartIds)
        {
            effects[index++] = (partId, true, 0d);
        }

        foreach (var pair in damageByPartId)
        {
            effects[index++] = (pair.Key, false, pair.Value);
        }

        Array.Sort(effects);
        _effects = effects;

        var hash = new HashCode();
        foreach (var effect in effects)
        {
            hash.Add(effect.PartId);
            hash.Add(effect.Blackened);
            hash.Add(effect.Damage);
        }

        _hashCode = hash.ToHashCode();
    }

    public bool IsEmpty => _effects is null || _effects.Length == 0;

    public bool Equals(UnitDamageMaskKey other)
    {
        if (ReferenceEquals(_effects, other._effects)) return true;
        if (_effects is null || other._effects is null || _effects.Length != other._effects.Length)
        {
            return false;
        }

        for (var index = 0; index < _effects.Length; index++)
        {
            if (_effects[index] != other._effects[index]) return false;
        }

        return true;
    }

    public override bool Equals(object? obj) => obj is UnitDamageMaskKey other && Equals(other);

    public override int GetHashCode() => _hashCode;

    public static bool operator ==(UnitDamageMaskKey left, UnitDamageMaskKey right) => left.Equals(right);

    public static bool operator !=(UnitDamageMaskKey left, UnitDamageMaskKey right) => !left.Equals(right);
}
