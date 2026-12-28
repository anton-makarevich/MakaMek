namespace Sanet.MakaMek.Assets.Models.Units;

/// <summary>
/// Mask atlas bytes, their view geometry, and the package-level palette shared by every mask view,
/// as stored in the unit cache.
/// </summary>
public sealed class UnitPartMaskData(
    byte[] atlas,
    UnitPartMaskSheet sheet,
    IReadOnlyDictionary<string, int> palette)
{
    /// <summary>Encoded mask PNG bytes.</summary>
    public byte[] Atlas { get; } = atlas;

    /// <summary>View-specific geometry (cells, rects, rows, static cell).</summary>
    public UnitPartMaskSheet Sheet { get; } = sheet;

    /// <summary>The shared package palette mapping part names to mask ids.</summary>
    public IReadOnlyDictionary<string, int> Palette { get; } = palette;
}
