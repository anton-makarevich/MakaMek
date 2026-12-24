using Sanet.Localization;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Presentation.Models.Highlights;

/// <summary>
/// Highlight for hexes reachable during the movement phase.
/// Each movement type is rendered with its own stroke/fill and forms its own region.
/// </summary>
public record MovementReachableHighlight(MovementType MovementType) : IHexHighlightType
{
    public int RenderOrder => 0;
    public string Name => nameof(MovementReachableHighlight);
    public string RegionKey { get; } = $"{nameof(MovementReachableHighlight)}.{MovementType}";

    public string Render(ILocalizationService localizationService) =>
        MovementType switch
        {
            MovementType.Walk => localizationService.GetString("MovementType_Walk"),
            MovementType.Run => localizationService.GetString("MovementType_Run"),
            MovementType.Jump => localizationService.GetString("MovementType_Jump"),
            _ => MovementType.ToString()
        };
}
