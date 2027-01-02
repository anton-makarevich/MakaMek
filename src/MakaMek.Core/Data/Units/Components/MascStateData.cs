namespace Sanet.MakaMek.Core.Data.Units.Components;

/// <summary>
/// State data specific to MASC components.
/// </summary>
public record MascStateData(int ConsecutiveUseTier, bool WasUsedLastTurn) : ComponentSpecificData;
