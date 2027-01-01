namespace Sanet.MakaMek.Services;

/// <summary>
/// Exact value-type key for a resolved unit damage mask overlay. Damage slots are indexed by
/// presentation <c>PartLocation</c> order (head, center torso, left torso, right torso, left arm,
/// right arm, left leg, right leg) so two different visible damage states never share a cached
/// overlay while orderings with identical intensities do.
/// </summary>
public readonly struct UnitDamageMaskKey : IEquatable<UnitDamageMaskKey>
{
    public const int LocationSlotCount = 8;

    private readonly int _blackenedLocations;
    private readonly double _damage0;
    private readonly double _damage1;
    private readonly double _damage2;
    private readonly double _damage3;
    private readonly double _damage4;
    private readonly double _damage5;
    private readonly double _damage6;
    private readonly double _damage7;

    public UnitDamageMaskKey(int blackenedLocations, ReadOnlySpan<double> damageByLocation)
    {
        if (damageByLocation.Length != LocationSlotCount)
        {
            throw new ArgumentException(
                $"A damage mask key needs {LocationSlotCount} location slots.",
                nameof(damageByLocation));
        }

        _blackenedLocations = blackenedLocations;
        _damage0 = damageByLocation[0];
        _damage1 = damageByLocation[1];
        _damage2 = damageByLocation[2];
        _damage3 = damageByLocation[3];
        _damage4 = damageByLocation[4];
        _damage5 = damageByLocation[5];
        _damage6 = damageByLocation[6];
        _damage7 = damageByLocation[7];
    }

    public bool IsEmpty =>
        _blackenedLocations == 0 &&
        _damage0 == 0 &&
        _damage1 == 0 &&
        _damage2 == 0 &&
        _damage3 == 0 &&
        _damage4 == 0 &&
        _damage5 == 0 &&
        _damage6 == 0 &&
        _damage7 == 0;

    public bool Equals(UnitDamageMaskKey other) =>
        _blackenedLocations == other._blackenedLocations &&
        _damage0.Equals(other._damage0) &&
        _damage1.Equals(other._damage1) &&
        _damage2.Equals(other._damage2) &&
        _damage3.Equals(other._damage3) &&
        _damage4.Equals(other._damage4) &&
        _damage5.Equals(other._damage5) &&
        _damage6.Equals(other._damage6) &&
        _damage7.Equals(other._damage7);

    public override bool Equals(object? obj) => obj is UnitDamageMaskKey other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(_blackenedLocations);
        hash.Add(_damage0);
        hash.Add(_damage1);
        hash.Add(_damage2);
        hash.Add(_damage3);
        hash.Add(_damage4);
        hash.Add(_damage5);
        hash.Add(_damage6);
        hash.Add(_damage7);
        return hash.ToHashCode();
    }

    public static bool operator ==(UnitDamageMaskKey left, UnitDamageMaskKey right) => left.Equals(right);

    public static bool operator !=(UnitDamageMaskKey left, UnitDamageMaskKey right) => !left.Equals(right);
}
