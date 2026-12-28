using System.Text.Json.Serialization;

namespace Sanet.MakaMek.Assets.Models.Units;

/// <summary>
/// Geometry metadata for one view of the optional destroyed-part mask shipped inside an MMUX v2
/// package (<c>unit-parts.json</c>, <c>unit-preview-parts.json</c>, <c>unit-prone-parts.json</c>).
/// The part-id palette lives once at package level in <see cref="UnitMaskPalette.EntryName"/>.
/// </summary>
/// <remarks>
/// The pair is independent from the sprite pair: a package can ship a mask atlas without animations
/// (static-only art) and the other way around. Everything here is geometry — rows, cell rects and the
/// static cell — so the runtime never hard-codes a part layout.
/// </remarks>
public sealed class UnitPartMaskSheet
{
    /// <summary>Width of one mask cell in atlas pixels (1×; the atlas is not supersampled).</summary>
    public int CellWidth { get; init; }

    /// <summary>Height of one mask cell in atlas pixels.</summary>
    public int CellHeight { get; init; }

    /// <summary>Gutter between cells and around the atlas edge, in pixels.</summary>
    public int Padding { get; init; }

    /// <summary>Atlas row and frame count per clip name matching the sprite sheet.</summary>
    public Dictionary<string, UnitPartMaskAnimation> Animations { get; init; } = [];

    /// <summary>
    /// Bounding box per part name in cell coordinates of the static pose (the same space as
    /// <c>unit.png</c> and every sprite frame). Effects such as weapon-fire origins can use these without
    /// reading mask pixels at runtime.
    /// </summary>
    public Dictionary<string, UnitPartMaskCell> Rects { get; init; } = [];

    /// <summary>
    /// Rect of the mask cell that belongs to the static <c>unit.png</c>, when the package ships one.
    /// <c>null</c> means the static image cannot be masked and keeps today's art.
    /// </summary>
    public UnitPartMaskCell? Static { get; init; }

    /// <summary>
    /// True when the view geometry can build a mask (one animated row or a static cell). The four
    /// required limbs and the part ids are validated once on the shared package palette.
    /// </summary>
    [JsonIgnore]
    public bool IsValid =>
        CellWidth > 0 &&
        CellHeight > 0 &&
        Padding >= 0 &&
        Animations is not null &&
        (Animations.Count > 0 || Static is not null);
}
