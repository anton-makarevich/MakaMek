using Sanet.MakaMek.Map.Models.Highlights;

namespace Sanet.MakaMek.Presentation.Models.Highlights;

/// <summary>
/// Border outline rendering data for a highlighted hex.
/// </summary>
/// <param name="EdgeMask">The 6-bit edge mask to draw.</param>
/// <param name="HighlightType">The highlight the outline belongs to; the renderer resolves its themed brush.</param>
/// <param name="Thickness">The outline stroke thickness.</param>
public sealed record HighlightBoundaryOutline(byte EdgeMask, IHexHighlightType HighlightType, double Thickness);
