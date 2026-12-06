using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Presentation.ViewModels.BattleMapChildren;
using Sanet.MakaMek.Services;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.BattleMapChildren;

public class MapExportViewModelTests
{
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();
    private readonly IPdfExportService _pdfExportService = Substitute.For<IPdfExportService>();
    private readonly IFileService _fileService = Substitute.For<IFileService>();
    private readonly IClientGame _game = Substitute.For<IClientGame>();

    private MapExportViewModel CreateSut(
        IPdfExportService? pdfExportService = null,
        IFileService? fileService = null) =>
        new(_localizationService,
            pdfExportService,
            fileService,
            () => _game);

    [Fact]
    public void CanExport_DependsOnBuildConfiguration()
    {
        var sut = CreateSut(_pdfExportService, _fileService);
#if DEBUG
        sut.CanExportPdf.ShouldBeTrue();
#else
        sut.CanExportPdf.ShouldBeFalse();
#endif
    }

    [Fact]
    public async Task ExportMapToPdfCommand_DoesNothing_WhenCaptureMapIsNull()
    {
        var sut = CreateSut(_pdfExportService, _fileService);

        await sut.ExportMapToPdfCommand.ExecuteAsync();

        await _pdfExportService.DidNotReceive().GeneratePdfFromPngAsync(
            Arg.Any<byte[]>(), Arg.Any<int>(), Arg.Any<int>());
        await _fileService.DidNotReceive().SaveBinaryFile(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task ExportMapToPdfCommand_DoesNothing_WhenPdfExportServiceIsNull()
    {
        var sut = CreateSut(pdfExportService: null, fileService: _fileService);
        sut.CaptureMap = () => Task.FromResult((new byte[] { 1 }, 100, 100));

        await sut.ExportMapToPdfCommand.ExecuteAsync();

        await _fileService.DidNotReceive().SaveBinaryFile(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task ExportMapToPdfCommand_DoesNothing_WhenFileServiceIsNull()
    {
        var sut = CreateSut(_pdfExportService, fileService: null);
        sut.CaptureMap = () => Task.FromResult((new byte[] { 1 }, 100, 100));

        await sut.ExportMapToPdfCommand.ExecuteAsync();

        await _pdfExportService.DidNotReceive().GeneratePdfFromPngAsync(
            Arg.Any<byte[]>(), Arg.Any<int>(), Arg.Any<int>());
    }

    [Fact]
    public async Task ExportMapToPdfCommand_DoesNothing_WhenPngBytesAreEmpty()
    {
        var sut = CreateSut(_pdfExportService, _fileService);
        sut.CaptureMap = () => Task.FromResult((Array.Empty<byte>(), 100, 100));

        await sut.ExportMapToPdfCommand.ExecuteAsync();

        await _pdfExportService.DidNotReceive().GeneratePdfFromPngAsync(
            Arg.Any<byte[]>(), Arg.Any<int>(), Arg.Any<int>());
    }

    [Fact]
    public async Task ExportMapToPdfCommand_ExportsPdf_WhenCaptureSucceeds()
    {
        var pngBytes = new byte[] { 1, 2, 3 };
        var pdfBytes = new byte[] { 4, 5, 6 };
        _pdfExportService.GeneratePdfFromPngAsync(pngBytes, 150, 225).Returns(pdfBytes);
        _localizationService.GetString("BattleMap_ExportPdfDialogTitle").Returns("Export map");
        var sut = CreateSut(_pdfExportService, _fileService);
        sut.CaptureMap = () => Task.FromResult((pngBytes, 200, 300));

        await sut.ExportMapToPdfCommand.ExecuteAsync();

        await _pdfExportService.Received(1).GeneratePdfFromPngAsync(pngBytes, 150, 225);
        await _fileService.Received(1).SaveBinaryFile(
            "Export map",
            "map.pdf",
            pdfBytes,
            "pdf",
            "PDF files");
    }

    [Fact]
    public async Task ExportMapToPdfCommand_LogsError_WhenCaptureThrows()
    {
        var logger = Substitute.For<ILogger>();
        _game.Logger.Returns(logger);
        var sut = CreateSut(_pdfExportService, _fileService);
        sut.CaptureMap = () => throw new InvalidOperationException("capture failed");

        await sut.ExportMapToPdfCommand.ExecuteAsync();

        logger.Received(1).Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception, string>>()!);
    }

    [Fact]
    public void CenterMapCommand_InvokesAssignedCallback()
    {
        var called = false;
        var sut = CreateSut(_pdfExportService, _fileService);
        sut.CenterMap = () => called = true;

        sut.CenterMapCommand.Execute(null);

        called.ShouldBeTrue();
    }

    [Fact]
    public void CenterMapCommand_WithoutCallback_DoesNotThrow()
    {
        var sut = CreateSut(_pdfExportService, _fileService);

        Should.NotThrow(() => sut.CenterMapCommand.Execute(null));
    }

    [Fact]
    public void CenterMapCommand_IsCreatedOnlyOnce()
    {
        var sut = CreateSut(_pdfExportService, _fileService);

        sut.CenterMapCommand.ShouldBeSameAs(sut.CenterMapCommand);
    }

    [Fact]
    public void ExportMapToPdfCommand_IsCreatedOnlyOnce()
    {
        var sut = CreateSut(_pdfExportService, _fileService);

        sut.ExportMapToPdfCommand.ShouldBeSameAs(sut.ExportMapToPdfCommand);
    }
}
