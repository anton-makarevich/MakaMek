namespace Sanet.MakaMek.Services.Models.UnitPreviews;

/// <summary>
/// A unit card/tile preview image (platform-specific object) with the metadata needed to anchor the
/// owner tint overlay to the unit itself instead of the full preview canvas.
/// </summary>
public sealed record UnitPreview<T>(T Image, UnitPreviewMetadata Metadata);
