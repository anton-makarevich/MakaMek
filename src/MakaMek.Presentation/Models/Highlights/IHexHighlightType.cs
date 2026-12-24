using Sanet.Localization;

namespace Sanet.MakaMek.Presentation.Models.Highlights;

/// <summary>
/// Interface for different types of hex highlights.
/// Supports polymorphic, collection-based highlighting with multiple simultaneous types.
/// </summary>
public interface IHexHighlightType
{
    /// <summary>
    /// The render order for this highlight type. Lower values are rendered first (underneath).
    /// </summary>
    int RenderOrder { get; }
    
    /// <summary>
    /// The name of this highlight type.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Identifies the region this highlight belongs to. Hexes with the same key share one boundary
    /// outline and one outline color.
    /// </summary>
    string RegionKey => Name;

    /// <summary>
    /// Localized text describing this highlight for UI display.
    /// </summary>
    string Render(ILocalizationService localizationService);
}
