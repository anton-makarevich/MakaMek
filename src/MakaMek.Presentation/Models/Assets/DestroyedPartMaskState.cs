namespace Sanet.MakaMek.Presentation.Models.Assets;

/// <summary>
/// The destroyed-part state of one unit resolved against a package's mask palette: a stable
/// <see cref="Signature"/> for caching the masked atlas, plus the part ids the renderer must erase.
/// </summary>
public sealed class DestroyedPartMaskState : IEquatable<DestroyedPartMaskState>
{
    public DestroyedPartMaskState(int signature, IReadOnlyList<int> hiddenPartIds)
    {
        Signature = signature;
        HiddenPartIds = hiddenPartIds;
    }

    /// <summary>Bit per erasable part, stable for a palette and a damage state.</summary>
    public int Signature { get; }

    /// <summary>Mask ids of the destroyed limbs, ascending.</summary>
    public IReadOnlyList<int> HiddenPartIds { get; }

    /// <summary>Nothing to erase: the unit is undamaged or the package has no usable masks.</summary>
    public static DestroyedPartMaskState None { get; } = new(0, []);

    /// <summary>True when at least one limb must be hidden.</summary>
    public bool HasHiddenParts => HiddenPartIds.Count > 0;

    public bool Equals(DestroyedPartMaskState? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null || Signature != other.Signature ||
            HiddenPartIds.Count != other.HiddenPartIds.Count)
        {
            return false;
        }

        for (var index = 0; index < HiddenPartIds.Count; index++)
        {
            if (HiddenPartIds[index] != other.HiddenPartIds[index]) return false;
        }

        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as DestroyedPartMaskState);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Signature);
        foreach (var id in HiddenPartIds)
        {
            hash.Add(id);
        }

        return hash.ToHashCode();
    }
}
