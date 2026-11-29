namespace Sanet.MakaMek.Assets.Models.Units;

/// <summary>
/// Preview bytes plus their parsed metadata, as stored in the unit cache. <see cref="Sheet"/> is
/// <c>null</c> when the metadata is missing or unusable; the caller then uses the full canvas rect.
/// </summary>
/// <param name="Image">Preview PNG bytes.</param>
/// <param name="Sheet">Parsed <c>unit-preview.json</c>, or <c>null</c> for the full-canvas fallback.</param>
/// <param name="Error">Why the metadata was skipped, so the caller can log it.</param>
public sealed record UnitPreviewData(
    byte[] Image,
    UnitPreviewSheet? Sheet = null,
    string? Error = null);
