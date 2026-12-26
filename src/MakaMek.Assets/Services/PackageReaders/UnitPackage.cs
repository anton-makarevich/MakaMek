using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Core.Data.Units;

namespace Sanet.MakaMek.Assets.Services.PackageReaders;

/// <summary>
/// Parsed contents of an MMUX unit package: the unit data, its static image and the optional
/// sprite, destroyed-part mask and preview payloads with their metadata.
/// </summary>
/// <param name="Data">Unit data from <c>unit.json</c>.</param>
/// <param name="Image">Static <c>unit.png</c>, always present and used as the reduced-motion/idle fallback.</param>
/// <param name="ProneImage">
/// Optional standalone <c>unit-prone.png</c>, drawn instead of <c>unit.png</c> while a 'Mech is prone.
/// It is a still token like <c>unit.png</c>, not a sprite-atlas row, and is valid in every manifest version.
/// </param>
/// <param name="Animation">Optional v2 sprite atlas and metadata; <c>null</c> for v1 or broken sprite entries.</param>
/// <param name="SpriteError">Why an optional v2 sprite payload was skipped, so the caller can log it.</param>
/// <param name="PartMasks">
/// Optional v2 destroyed-part mask atlas and metadata; <c>null</c> for v1, static-only art without masks,
/// or a broken mask pair.
/// </param>
/// <param name="PartMaskError">Why an optional v2 mask payload was skipped, so the caller can log it.</param>
/// <param name="Preview">
/// Optional <c>unit-preview.png</c> and <c>unit-preview.json</c>; readable for every supported manifest
/// version and <c>null</c> when the pair is absent or the PNG is unusable.
/// </param>
/// <param name="PreviewError">
/// Why the optional preview metadata was skipped. A valid PNG with broken metadata still returns a
/// <see cref="Preview"/> with a <c>null</c> sheet (full-canvas rect).
/// </param>
/// <param name="PreviewPartMasks">
/// Optional v2 destroyed-part mask for the front preview still (<c>unit-preview-parts.png/json</c>).
/// </param>
/// <param name="PreviewPartMaskError">Why the optional preview mask payload was skipped.</param>
/// <param name="PronePartMasks">
/// Optional v2 destroyed-part mask for the prone still (<c>unit-prone-parts.png/json</c>).
/// </param>
/// <param name="PronePartMaskError">Why the optional prone mask payload was skipped.</param>
public sealed record UnitPackage(
    UnitData Data,
    byte[] Image,
    byte[]? ProneImage = null,
    UnitAnimationData? Animation = null,
    string? SpriteError = null,
    UnitPartMaskData? PartMasks = null,
    string? PartMaskError = null,
    UnitPreviewData? Preview = null,
    string? PreviewError = null,
    UnitPartMaskData? PreviewPartMasks = null,
    string? PreviewPartMaskError = null,
    UnitPartMaskData? PronePartMasks = null,
    string? PronePartMaskError = null);
