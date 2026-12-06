using Sanet.MakaMek.Presentation.Models;
using Sanet.MakaMek.Presentation.ViewModels.BattleMapIndicators;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;

namespace Sanet.MakaMek.Presentation.ViewModels.BattleMapChildren;

/// <summary>
/// The child ViewModels and playback collaborators of one battle map. Grouped so the map view model
/// does not construct them itself; build instances through <see cref="BattleMapChildViewModelsFactory"/>.
/// </summary>
public sealed record BattleMapChildViewModels(
    PhasePresentationCoordinator Presentation,
    BattleMapPlaybackStreams PlaybackStreams,
    WeaponAttackVisualPublisher VisualPublisher,
    HighlightBoundaryOutlineTracker OutlineTracker,
    WeaponAttackIndicatorsViewModel WeaponAttackIndicators,
    PhysicalAttackIndicatorsViewModel PhysicalAttackIndicators,
    InitiativeTracker InitiativeTracker,
    TurnNotificationsViewModel TurnNotifications,
    CommandFeedbackViewModel CommandFeedback,
    SquadNavigationViewModel SquadNavigation,
    UtilityPanelsViewModel UtilityPanels,
    MapExportViewModel MapExport,
    BattleMapSessionLifecycleViewModel SessionLifecycle,
    HeatProjectionViewModel HeatProjection,
    HeatProjectionViewModel SelectedUnitHeatProjection,
    HexRenderConfigurationViewModel HexConfiguration,
    ConnectionStatusViewModel ConnectionStatus);
