using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Core.Data.Units;

namespace Sanet.MakaMek.Assets.Services.PackageReaders;

/// <summary>
/// Parsed contents of an MMUX unit package: the unit data, its static image and, for v2 packages,
/// the optional sprite atlas and destroyed-part mask atlas with their metadata.
/// </summary>
/// <param name="Data">Unit data from <c>unit.json</c>.</param>
/// <param name="Image">Static <c>unit.png</c>, always present and used as the reduced-motion/idle fallback.</param>
/// <param name="Animation">Optional v2 sprite atlas and metadata; <c>null</c> for v1 or broken sprite entries.</param>
/// <param name="SpriteError">Why an optional v2 sprite payload was skipped, so the caller can log it.</param>
/// <param name="PartMasks">
/// Optional v2 destroyed-part mask atlas and metadata; <c>null</c> for v1, static-only art without masks,
/// or a broken mask pair.
/// </param>
/// <param name="PartMaskError">Why an optional v2 mask payload was skipped, so the caller can log it.</param>
public sealed record UnitPackage(
    UnitData Data,
    byte[] Image,
    UnitAnimationData? Animation = null,
    string? SpriteError = null,
    UnitPartMaskData? PartMasks = null,
    string? PartMaskError = null);
