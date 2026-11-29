using System.Text.Json.Serialization;

namespace Sanet.MakaMek.Assets.Models.Units;

/// <summary>
/// Metadata for the optional destroyed-part mask atlas shipped inside an MMUX v2 package
/// (<c>unit-parts.json</c>). The atlas uses the same cell grid as <c>unit-sprites.png</c> and stores
/// one part id per pixel, so a damaged unit can erase exactly the pixels of a destroyed limb.
/// </summary>
/// <remarks>
/// The pair is independent from the sprite pair: a package can ship a mask atlas without animations
/// (static-only art) and the other way around. Everything here is data — palette ids, rows and the
/// static cell — so the runtime never hard-codes a part layout.
/// </remarks>
public sealed record UnitPartMaskSheet
{
    /// <summary>Width of one mask cell in atlas pixels (1×; the atlas is not supersampled).</summary>
    public int CellWidth { get; init; }

    /// <summary>Height of one mask cell in atlas pixels.</summary>
    public int CellHeight { get; init; }

    /// <summary>Gutter between cells and around the atlas edge, in pixels.</summary>
    public int Padding { get; init; }

    /// <summary>
    /// Part id per <see cref="Core.Models.Units.PartLocation"/> name (for example <c>LeftArm</c>).
    /// <c>0</c> always means "no part" and is never destroyed.
    /// </summary>
    public Dictionary<string, int> Palette { get; init; } = [];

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
    /// True when the sheet carries enough information to build a mask (the four limbs are the
    /// required erasable parts; torsos and head are optional tint-only ids).
    /// </summary>
    [JsonIgnore]
    public bool IsValid =>
        CellWidth > 0 &&
        CellHeight > 0 &&
        Padding >= 0 &&
        Palette is not null &&
        Palette.Count > 0 &&
        Palette.All(entry => entry.Value > 0 && entry.Value < 256) &&
        Palette.Values.Distinct().Count() == Palette.Count &&
        Palette.Keys.Any(name => name.Equals(nameof(Core.Models.Units.PartLocation.LeftArm), StringComparison.OrdinalIgnoreCase)) &&
        Palette.Keys.Any(name => name.Equals(nameof(Core.Models.Units.PartLocation.RightArm), StringComparison.OrdinalIgnoreCase)) &&
        Palette.Keys.Any(name => name.Equals(nameof(Core.Models.Units.PartLocation.LeftLeg), StringComparison.OrdinalIgnoreCase)) &&
        Palette.Keys.Any(name => name.Equals(nameof(Core.Models.Units.PartLocation.RightLeg), StringComparison.OrdinalIgnoreCase)) &&
        Animations is not null &&
        (Animations.Count > 0 || Static is not null);
}