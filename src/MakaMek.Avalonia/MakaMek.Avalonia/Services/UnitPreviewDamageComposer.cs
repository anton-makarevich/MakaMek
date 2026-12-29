using Avalonia;
using Avalonia.Media.Imaging;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Presentation.Models.Assets;
using Sanet.MakaMek.Services.Models.UnitPreviews;

namespace Sanet.MakaMek.Avalonia.Services;

/// <summary>
/// Composes the damage variant of a unit preview: erases destroyed limbs and builds the darkening
/// overlay for damaged locations. Returns <c>null</c> when there is nothing to change.
/// </summary>
internal static class UnitPreviewDamageComposer
{
    public static UnitPartMaskComposition? Compose(
        Bitmap previewImage,
        UnitPartMask<Bitmap>? mask,
        IUnit? unit,
        UnitDamageView view)
    {
        if (mask is null || unit is null)
        {
            return null;
        }

        var state = DestroyedPartMaskResolver.ResolveDamage(unit, mask.Palette, view);
        if (!state.HasEffects)
        {
            return null;
        }

        var imageRect = new PixelRect(
            0, 0, previewImage.PixelSize.Width, previewImage.PixelSize.Height);
        var maskRect = new PixelRect(
            0, 0, mask.Image.PixelSize.Width, mask.Image.PixelSize.Height);
        return UnitPartMaskComposer.ComposeDamaged(
            previewImage,
            imageRect,
            mask.Image,
            maskRect,
            state.HiddenPartIds,
            state.DamageByPartId);
    }
}
