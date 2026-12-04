using System.Collections.Generic;
using Avalonia.Media;
using Sanet.MakaMek.Avalonia.Controls.Services;

namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>The colors one particle system draws from: a palette and the color its particles cool to.</summary>
internal sealed record ParticlePalette(IReadOnlyList<Color> Colors, Color EndColor);

/// <summary>
/// Resolves the particle palettes from the weapon-attack colors in <c>Colors.axaml</c>. Keeping the
/// resource keys here means the renderers never spell out a hex value and the palette stays with
/// the rest of the weapon-attack colors.
/// </summary>
internal static class ParticlePalettes
{
    public static ParticlePalette Flamer(IAvaloniaResourcesLocator resourcesLocator) =>
        new(
            [
                Resolve(resourcesLocator, "WeaponAttackFlamerCoreColor", Colors.White),
                Resolve(resourcesLocator, "WeaponAttackFlamerColor", Colors.Orange),
                Resolve(resourcesLocator, "WeaponAttackFlamerEmberColor", Colors.OrangeRed)
            ],
            Resolve(resourcesLocator, "WeaponAttackFlamerEndColor", Colors.OrangeRed));

    public static ParticlePalette MissileSmoke(IAvaloniaResourcesLocator resourcesLocator) =>
        new(
            [
                Resolve(resourcesLocator, "WeaponAttackSmokeLightColor", Colors.LightGray),
                Resolve(resourcesLocator, "WeaponAttackSmokeColor", Colors.Gray),
                Resolve(resourcesLocator, "WeaponAttackSmokeDarkColor", Colors.DimGray)
            ],
            Resolve(resourcesLocator, "WeaponAttackSmokeEndColor", Colors.DarkGray));

    private static Color Resolve(
        IAvaloniaResourcesLocator resourcesLocator,
        string resourceKey,
        Color fallback) =>
        resourcesLocator.TryFindResource(resourceKey) is Color color ? color : fallback;
}
