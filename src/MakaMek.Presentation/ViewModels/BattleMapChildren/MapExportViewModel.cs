using AsyncAwaitBestPractices.MVVM;
using Sanet.Localization;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Presentation.Models.Logger;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.Presentation.ViewModels.BattleMapChildren;

/// <summary>
/// Captures the rendered map and saves it as a PDF. The capture and centering callbacks are
/// supplied by the view, which owns the pixels; this ViewModel owns the export flow.
/// </summary>
public class MapExportViewModel : BaseViewModel
{
    private readonly ILocalizationService _localizationService;
    private readonly IPdfExportService? _pdfExportService;
    private readonly IFileService? _fileService;
    private readonly Func<IClientGame?> _gameAccessor;

    public MapExportViewModel(
        ILocalizationService localizationService,
        IPdfExportService? pdfExportService,
        IFileService? fileService,
        Func<IClientGame?> gameAccessor)
    {
        _localizationService = localizationService;
        _pdfExportService = pdfExportService;
        _fileService = fileService;
        _gameAccessor = gameAccessor;
    }

    /// <summary>
    /// Callback provided by the view to capture the current map as PNG bytes.
    /// Returns (PngBytes, WidthPixels, HeightPixels).
    /// </summary>
    public Func<Task<(byte[] PngBytes, int WidthPixels, int HeightPixels)>>? CaptureMap { get; set; }

    /// <summary>
    /// Callback provided by the view to center the map viewport.
    /// </summary>
    public Action? CenterMap { get; set; }

    public IAsyncCommand CenterMapCommand => field ??= new AsyncCommand(() =>
    {
        CenterMap?.Invoke();
        return Task.CompletedTask;
    });

    public IAsyncCommand ExportMapToPdfCommand => field ??= new AsyncCommand(async () =>
    {
        if (CaptureMap == null || _pdfExportService == null || _fileService == null) return;
        try
        {
            var (pngBytes, widthPixels, heightPixels) = await CaptureMap();
            if (pngBytes.Length == 0) return;
            var widthPoints = widthPixels * 72 / 96;
            var heightPoints = heightPixels * 72 / 96;
            var pdfBytes = await _pdfExportService.GeneratePdfFromPngAsync(
                pngBytes, widthPoints, heightPoints);
            await _fileService.SaveBinaryFile(
                _localizationService.GetString("BattleMap_ExportPdfDialogTitle"),
                "map.pdf",
                pdfBytes,
                "pdf",
                "PDF files");
        }
        catch (Exception ex)
        {
            _gameAccessor()?.Logger.LogPdfMapExportFailed(ex);
        }
    });

    private readonly bool _canExportPdf =
#if DEBUG
        true;
#else
        false;
#endif

    public bool CanExportPdf => _canExportPdf;
}
