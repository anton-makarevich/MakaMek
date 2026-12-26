using System.Collections.Generic;
using Avalonia.Media.Imaging;
using Sanet.MakaMek.Assets.Models.Units;

namespace Sanet.MakaMek.Avalonia.Services;

/// <summary>
/// A unit's decoded visuals: the sprite atlas (when the package animates the unit), the static
/// <c>unit.png</c>, the optional <c>unit-prone.png</c> and the destroyed-part mask atlases for the
/// top-down and prone views.
/// </summary>
/// <remarks>
/// The atlas bitmaps are kept alive because the cropped frames reference them. <see cref="StaticImage"/>,
/// <see cref="ProneImage"/> and the mask sets come from the same package, so a damage variant can mask
/// the static art, every animation frame and the prone still with one owner entry.
/// </remarks>
public sealed record UnitSpriteSet(
    string Model,
    Bitmap? Atlas,
    Bitmap? StaticImage,
    int CellWidth,
    int CellHeight,
    IReadOnlyDictionary<string, UnitSpriteClip> Clips,
    UnitPartMaskSet? PartMasks,
    Bitmap? ProneImage = null,
    UnitPartMaskSet? PronePartMasks = null);

/// <summary>The decoded destroyed-part mask atlas and the palette/rows that address it.</summary>
public sealed record UnitPartMaskSet(Bitmap Atlas, UnitPartMaskSheet Sheet);
