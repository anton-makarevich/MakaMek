namespace Sanet.MakaMek.Presentation.Models.Assets;

/// <summary>
/// The destroyed-part state of one unit resolved against a package's mask palette: a stable
/// <see cref="Signature"/> for caching the damage overlay, plus the part ids the renderer must
/// darken to black.
/// </summary>
public sealed class DestroyedPartMaskState : IEquatable<DestroyedPartMaskState>
{
    public DestroyedPartMaskState(int signature, IReadOnlyList<int> blackenedPartIds)
    {
        Signature = signature;
        BlackenedPartIds = blackenedPartIds;
    }

    /// <summary>Bit per destroyed limb, stable for a palette and a damage state.</summary>
    public int Signature { get; }

    /// <summary>Mask ids of the destroyed limbs to darken to black, ascending.</summary>
    public IReadOnlyList<int> BlackenedPartIds { get; }

    /// <summary>Nothing to darken: the unit is undamaged or the package has no usable masks.</summary>
    public static DestroyedPartMaskState None { get; } = new(0, []);

    /// <summary>True when at least one limb must be darkened to black.</summary>
    public bool HasBlackenedParts => BlackenedPartIds.Count > 0;

    public bool Equals(DestroyedPartMaskState? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null || Signature != other.Signature ||
            BlackenedPartIds.Count != other.BlackenedPartIds.Count)
        {
            return false;
        }

        for (var index = 0; index < BlackenedPartIds.Count; index++)
        {
            if (BlackenedPartIds[index] != other.BlackenedPartIds[index]) return false;
        }

        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as DestroyedPartMaskState);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Signature);
        foreach (var id in BlackenedPartIds)
        {
            hash.Add(id);
        }

        return hash.ToHashCode();
    }
}
