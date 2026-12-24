namespace Sanet.MakaMek.Presentation.ViewModels.Maps;

/// <summary>
/// Filter option for the map source dropdown. A <c>null</c> source represents all sources.
/// </summary>
public sealed record MapSourceFilterOption(string? Source, string Label);
