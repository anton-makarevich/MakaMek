using System.Collections.Generic;
using Avalonia.Media.Imaging;
using Sanet.MakaMek.Assets.Models.Units;

namespace Sanet.MakaMek.Avalonia.Services;

/// <summary>
/// A unit's decoded visuals: the sprite atlas (when the package animates the unit), the static
/// <c>unit.png</c> and, when the package ships one, the destroyed-part mask atlas.
/// </summary>
/// <remarks>
/// The atlas bitmaps are kept alive because the cropped frames reference them. <see cref="StaticImage"/>
/// and <see cref="PartMasks"/> come from the same package, so a damage variant can mask the static art
/// and every animation frame with one owner entry.
/// </remarks>
public sealed record UnitSpriteSet(
    string Model,
    Bitmap? Atlas,
    Bitmap? StaticImage,
    int CellWidth,
    int CellHeight,
    IReadOnlyDictionary<string, UnitSpriteClip> Clips,
    UnitPartMaskSet? PartMasks);

/// <summary>The decoded destroyed-part mask atlas and the palette/rows that address it.</summary>
public sealed record UnitPartMaskSet(Bitmap Atlas, UnitPartMaskSheet Sheet);
