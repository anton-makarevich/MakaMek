namespace Sanet.MakaMek.Services.Models.UnitPreviews;

/// <summary>
/// A view-specific destroyed-part mask image (platform-specific object) with the package's shared
/// part-name-to-id palette.
/// </summary>
public sealed class UnitPartMask<T>
{
    public UnitPartMask(T image, IReadOnlyDictionary<string, int> palette)
    {
        Image = image;
        Palette = palette;
    }

    public T Image { get; }

    public IReadOnlyDictionary<string, int> Palette { get; }
}
