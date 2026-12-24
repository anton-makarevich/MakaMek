using Sanet.MakaMek.Core.Data.Units;

namespace Sanet.MakaMek.Core.Models.Units.Pilots;

/// <summary>
/// Supplies pilot data for units added without an explicit pilot.
/// </summary>
public interface IPilotProvider
{
    /// <summary>
    /// Creates a fresh pilot with default skills and health.
    /// </summary>
    PilotData CreatePilot();
}
