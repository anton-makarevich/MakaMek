using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media.Imaging;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Services;

namespace Sanet.MakaMek.Avalonia.Services;

/// <summary>
/// Reads sprite, static and destroyed-part mask data from <see cref="IUnitCachingService"/> and cuts it
/// into playable frames and per-damage variants.
/// </summary>
/// <remarks>
/// Decoding and cropping happen once per model. Frames are <see cref="CroppedBitmap"/>s over a single
/// decoded atlas, so swapping frames never re-decodes the PNG. Frames are drawn 1:1 at the cell size,
/// which makes the atlas's <c>distancePerCycle</c> values (in sprite pixels) directly comparable with
/// the board's pixel distances.
/// <para>
/// The mask atlas is a third optional product of the same package. A damage variant is one masked
/// copy of the atlas per damage signature, built lazily on the first request and cached, so playback
/// speed and per-frame cost never change.
/// </para>
/// </remarks>
public class UnitSpriteService : IUnitSpriteService<UnitSpriteSet>
{
    private readonly IUnitCachingService _unitCachingService;
    private readonly ILogger<UnitSpriteService> _logger;
    private readonly ConcurrentDictionary<string, UnitSpriteSet?> _cache =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<(string Model, int Signature), UnitSpriteSet> _maskedCache = new();

    public UnitSpriteService(IUnitCachingService unitCachingService, ILogger<UnitSpriteService> logger)
    {
        _unitCachingService = unitCachingService;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<UnitSpriteSet?> GetSpriteSet(string model)
    {
        if (_cache.TryGetValue(model, out var cached)) return cached;

        UnitAnimationData? animation;
        UnitPartMaskData? partMasks;
        UnitPartMaskData? pronePartMasks;
        byte[]? imageBytes;
        byte[]? proneImageBytes;
        try
        {
            animation = await _unitCachingService.GetUnitAnimation(model);
            partMasks = await _unitCachingService.GetUnitPartMasks(model);
            pronePartMasks = await _unitCachingService.GetUnitPronePartMasks(model);
            var hasPackageVisuals = animation is not null || partMasks is not null || pronePartMasks is not null;
            // A static-only package has no package visuals: its still comes from the image service,
            // so decoding it here would only duplicate that work on every v1 board render.
            imageBytes = hasPackageVisuals ? await _unitCachingService.GetUnitImage(model) : null;
            proneImageBytes = hasPackageVisuals ? await _unitCachingService.GetUnitProneImage(model) : null;
        }
        catch (Exception ex)
        {
            // The unit package cache is shared with the static image path, which handles its own
            // failures; a sprite lookup must never stop the unit from rendering at all.
            _logger.LogError(ex, "Error reading the visual data of unit '{Model}'", model);
            return null;
        }

        var decoded = Decode(model, animation, partMasks, pronePartMasks, imageBytes, proneImageBytes);
        _cache[model] = decoded;
        return decoded;
    }

    /// <inheritdoc />
    public UnitSpriteSet? GetMaskedSpriteSet(
        string model,
        int signature,
        IReadOnlyCollection<int> hiddenPartIds)
    {
        if (!_cache.TryGetValue(model, out var pristine) || pristine is null)
        {
            return null;
        }

        if (signature == 0 || hiddenPartIds.Count == 0 || !HasMaskableArt(pristine))
        {
            return pristine;
        }

        if (_maskedCache.TryGetValue((model, signature), out var cached))
        {
            return cached;
        }

        var masked = ComposeMasked(model, pristine, hiddenPartIds);
        if (masked is null)
        {
            return pristine;
        }

        return _maskedCache.GetOrAdd((model, signature), masked);
    }

    /// <summary>
    /// Drops every decoded atlas. Called when the board is rebuilt so a provider change (for example a
    /// newly configured local folder with v2 packages) is picked up.
    /// </summary>
    public void ClearCache()
    {
        var disposed = new HashSet<Bitmap>();
        foreach (var set in _cache.Values)
        {
            DisposeSet(set, disposed);
        }

        foreach (var set in _maskedCache.Values)
        {
            DisposeSet(set, disposed);
        }

        _cache.Clear();
        _maskedCache.Clear();
    }

    private static bool HasMaskableArt(UnitSpriteSet set) =>
        set.PartMasks is not null || set.PronePartMasks is not null;

    private void DisposeSet(UnitSpriteSet? set, HashSet<Bitmap> disposed)
    {
        if (set is null) return;
        if (set.Atlas != null && disposed.Add(set.Atlas) && set.Atlas is not null) set.Atlas.Dispose();
        if (set.StaticImage != null && disposed.Add(set.StaticImage) && set.StaticImage is not null) set.StaticImage.Dispose();
        if (set.ProneImage != null && disposed.Add(set.ProneImage) && set.ProneImage is not null) set.ProneImage.Dispose();
        if (set.PartMasks is not null && disposed.Add(set.PartMasks.Atlas))
        {
            set.PartMasks.Atlas.Dispose();
        }

        if (set.PronePartMasks is not null && disposed.Add(set.PronePartMasks.Atlas))
        {
            set.PronePartMasks.Atlas.Dispose();
        }
    }

    private UnitSpriteSet? Decode(
        string model,
        UnitAnimationData? animation,
        UnitPartMaskData? partMasks,
        UnitPartMaskData? pronePartMasks,
        byte[]? imageBytes,
        byte[]? proneImageBytes)
    {
        Bitmap? atlas = null;
        Bitmap? staticImage = null;
        Bitmap? proneImage = null;
        var cellWidth = animation?.Sheet.CellWidth ?? partMasks?.Sheet.CellWidth ?? 0;
        var cellHeight = animation?.Sheet.CellHeight ?? partMasks?.Sheet.CellHeight ?? 0;
        var clips = new Dictionary<string, UnitSpriteClip>(StringComparer.OrdinalIgnoreCase);
        UnitPartMaskSet? maskSet = null;
        UnitPartMaskSet? proneMaskSet = null;

        try
        {
            if (animation is not null)
            {
                atlas = DecodeBitmap(animation.Atlas, model);
                if (atlas is not null)
                {
                    cellWidth = animation.Sheet.CellWidth;
                    cellHeight = animation.Sheet.CellHeight;
                    DecodeClips(model, atlas, animation.Sheet, clips);
                }
            }

            if (imageBytes is not null)
            {
                staticImage = DecodeBitmap(imageBytes, model);
            }

            if (proneImageBytes is not null)
            {
                proneImage = DecodeBitmap(proneImageBytes, model);
            }

            if (partMasks is not null)
            {
                var maskAtlas = DecodeBitmap(partMasks.Atlas, model);
                if (maskAtlas is not null)
                {
                    if (atlas is not null && (maskAtlas.PixelSize != atlas.PixelSize))
                    {
                        // A mask that does not share the sprite atlas geometry cannot be trusted to erase
                        // the right pixels; keep today's art instead of a wrong hole.
                        _logger.LogWarning(
                            "Mask atlas of unit '{Model}' is {MaskWidth}x{MaskHeight} but its sprite atlas is " +
                            "{AtlasWidth}x{AtlasHeight}; ignoring the mask pair",
                            model, maskAtlas.PixelSize.Width, maskAtlas.PixelSize.Height,
                            atlas.PixelSize.Width, atlas.PixelSize.Height);
                        maskAtlas.Dispose();
                    }
                    else
                    {
                        cellWidth = partMasks.Sheet.CellWidth;
                        cellHeight = partMasks.Sheet.CellHeight;
                        maskSet = new UnitPartMaskSet(maskAtlas, partMasks.Sheet);
                    }
                }
            }

            if (pronePartMasks is not null)
            {
                var proneMaskAtlas = DecodeBitmap(pronePartMasks.Atlas, model);
                if (proneMaskAtlas is not null)
                {
                    if (proneImage is not null && proneMaskAtlas.PixelSize != proneImage.PixelSize)
                    {
                        _logger.LogWarning(
                            "Prone mask atlas of unit '{Model}' is {MaskWidth}x{MaskHeight} but its prone image is " +
                            "{ImageWidth}x{ImageHeight}; ignoring the prone mask pair",
                            model, proneMaskAtlas.PixelSize.Width, proneMaskAtlas.PixelSize.Height,
                            proneImage.PixelSize.Width, proneImage.PixelSize.Height);
                        proneMaskAtlas.Dispose();
                    }
                    else
                    {
                        proneMaskSet = new UnitPartMaskSet(proneMaskAtlas, pronePartMasks.Sheet);
                    }
                }
            }

            if (atlas is null && maskSet is null && proneMaskSet is null)
            {
                // A static-only v1 package (or a corrupt v2 pair) keeps the historical image path; the
                // static bitmap alone is not a reason to switch the control into package-visuals mode.
                staticImage?.Dispose();
                proneImage?.Dispose();
                return null;
            }

            var palette = maskSet is not null
                ? partMasks!.Palette
                : proneMaskSet is not null
                    ? pronePartMasks!.Palette
                    : null;
            return new UnitSpriteSet(model, atlas, staticImage, cellWidth, cellHeight, clips, maskSet,
                proneImage, proneMaskSet, palette);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error decoding the sprite atlas of unit '{Model}'", model);
            atlas?.Dispose();
            staticImage?.Dispose();
            proneImage?.Dispose();
            maskSet?.Atlas.Dispose();
            proneMaskSet?.Atlas.Dispose();
            return null;
        }
    }

    private void DecodeClips(
        string model,
        Bitmap atlas,
        UnitSpriteSheet sheet,
        Dictionary<string, UnitSpriteClip> clips)
    {
        foreach (var (name, clip) in sheet.Animations)
        {
            if (clip.Frames <= 0 || clip.Row < 0) continue;

            var frames = new List<CroppedBitmap>(clip.Frames);
            for (var column = 0; column < clip.Frames; column++)
            {
                var rect = GetFrameRect(sheet.Padding, sheet.CellWidth, sheet.CellHeight, clip.Row, column);

                if (rect.Right > atlas.PixelSize.Width || rect.Bottom > atlas.PixelSize.Height)
                {
                    _logger.LogWarning(
                        "Sprite clip '{Clip}' of unit '{Model}' points outside its atlas " +
                        "({AtlasWidth}x{AtlasHeight}, frame {FrameX},{FrameY} {FrameWidth}x{FrameHeight}); " +
                        "skipping the clip",
                        name, model, atlas.PixelSize.Width, atlas.PixelSize.Height,
                        rect.X, rect.Y, rect.Width, rect.Height);
                    frames.Clear();
                    break;
                }

                frames.Add(new CroppedBitmap(atlas, rect));
            }

            if (frames.Count == 0) continue;

            clips[name] = new UnitSpriteClip(
                name,
                frames,
                clip.DistancePerCycle,
                clip.Loop,
                clip.Fps);
        }
    }

    private UnitSpriteSet? ComposeMasked(
        string model,
        UnitSpriteSet pristine,
        IReadOnlyCollection<int> hiddenPartIds)
    {
        var masks = pristine.PartMasks;
        Bitmap? maskedAtlas = null;
        Bitmap? maskedStatic = null;
        Bitmap? maskedProne = null;
        try
        {
            if (pristine.Atlas is not null && masks is not null)
            {
                maskedAtlas = UnitPartMaskComposer.Compose(
                    pristine.Atlas,
                    new PixelRect(0, 0, pristine.Atlas.PixelSize.Width, pristine.Atlas.PixelSize.Height),
                    masks.Atlas,
                    new PixelRect(0, 0, masks.Atlas.PixelSize.Width, masks.Atlas.PixelSize.Height),
                    hiddenPartIds);
            }

            if (pristine.StaticImage is not null && masks?.Sheet.Static is { } staticCell)
            {
                maskedStatic = UnitPartMaskComposer.Compose(
                    pristine.StaticImage,
                    new PixelRect(0, 0, pristine.StaticImage.PixelSize.Width, pristine.StaticImage.PixelSize.Height),
                    masks.Atlas,
                    new PixelRect(staticCell.X, staticCell.Y, staticCell.Width, staticCell.Height),
                    hiddenPartIds);
            }

            if (pristine.ProneImage is not null && pristine.PronePartMasks is { } proneMasks)
            {
                var proneCell = proneMasks.Sheet.Static;
                maskedProne = UnitPartMaskComposer.Compose(
                    pristine.ProneImage,
                    new PixelRect(0, 0, pristine.ProneImage.PixelSize.Width, pristine.ProneImage.PixelSize.Height),
                    proneMasks.Atlas,
                    proneCell is not null
                        ? new PixelRect(proneCell.X, proneCell.Y, proneCell.Width, proneCell.Height)
                        : new PixelRect(0, 0, proneMasks.Atlas.PixelSize.Width, proneMasks.Atlas.PixelSize.Height),
                    hiddenPartIds);
            }

            var clips = new Dictionary<string, UnitSpriteClip>(StringComparer.OrdinalIgnoreCase);
            if (maskedAtlas is not null)
            {
                foreach (var (name, clip) in pristine.Clips)
                {
                    var frames = clip.Frames
                        .Select(frame => new CroppedBitmap(maskedAtlas, frame.SourceRect))
                        .ToList();
                    clips[name] = clip with { Frames = frames };
                }
            }

            if (maskedAtlas is null && maskedStatic is null && maskedProne is null)
            {
                return null;
            }

            return new UnitSpriteSet(
                model,
                maskedAtlas ?? pristine.Atlas,
                maskedStatic ?? pristine.StaticImage,
                pristine.CellWidth,
                pristine.CellHeight,
                maskedAtlas is not null ? clips : pristine.Clips,
                masks,
                maskedProne ?? pristine.ProneImage,
                pristine.PronePartMasks,
                pristine.MaskPalette);
        }
        catch (Exception ex)
        {
            maskedAtlas?.Dispose();
            maskedStatic?.Dispose();
            maskedProne?.Dispose();
            _logger.LogError(ex, "Error composing the damaged sprite atlas of unit '{Model}'", model);
            return null;
        }
    }

    private Bitmap? DecodeBitmap(byte[] bytes, string model)
    {
        try
        {
            using var stream = new MemoryStream(bytes);
            return new Bitmap(stream);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error decoding bitmap data of unit '{Model}'", model);
            return null;
        }
    }

    /// <summary>
    /// The atlas cell rectangle: one padding gutter at the start of the row/column, then
    /// <c>padding + cell + padding</c> per step. Kept public and pure so the crop contract is testable
    /// without decoding an image.
    /// </summary>
    public static PixelRect GetFrameRect(int padding, int cellWidth, int cellHeight, int row, int column) =>
        new(
            padding + column * (cellWidth + padding),
            padding + row * (cellHeight + padding),
            cellWidth,
            cellHeight);
}
