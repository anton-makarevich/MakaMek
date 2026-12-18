namespace Sanet.MakaMek.Presentation.ViewModels.Maps;

/// <summary>
/// A biome choice shown in the map configuration. Unavailable entries represent the active
/// map's default biome when its package is not loaded.
/// </summary>
public sealed record BiomeOption(string Id, string Name, bool IsAvailable = true)
{
    public override string ToString() => Name;
}
