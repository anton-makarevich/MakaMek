using System.IO.Compression;
using System.Text.Json;
using Sanet.MakaMek.Assets.Services.PackageReaders;
using Shouldly;

namespace Sanet.MakaMek.Assets.Tests.Services.PackageReaders;

public class MmuxPartMaskReaderTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    [Fact]
    public async Task ReadAsync_WhenPaletteEntryIsUnreadable_ReturnsPaletteError()
    {
        var archiveBytes = CreateArchiveWithCorruptedPaletteEntry();

        await using var stream = new MemoryStream(archiveBytes);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

        var result = await MmuxPartMaskReader.ReadAsync(archive, JsonOptions, CancellationToken.None);

        result.PartMasks.ShouldBeNull();
        result.PartMaskError.ShouldNotBeNull();
        result.PartMaskError.ShouldContain("unit-mask-palette.json");
        result.PartMaskError.ShouldContain("unreadable");
    }

    private static byte[] CreateArchiveWithCorruptedPaletteEntry()
    {
        byte[] bytes;
        using (var memoryStream = new MemoryStream())
        {
            using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, true))
            {
                AddTextEntry(archive, "unit-mask-palette.json",
                    """{ "palette": { "LeftArm": 102, "RightArm": 119, "LeftLeg": 153, "RightLeg": 170 } }""");
                AddBinaryEntry(archive, "unit-parts.png", [0x89, 0x50, 0x4E, 0x47, 0x0D]);
                AddTextEntry(archive, "unit-parts.json",
                    """{ "cellWidth": 16, "cellHeight": 18, "padding": 2, "rects": { "LeftArm": { "x": 1, "y": 2, "width": 4, "height": 5 } } }""");
            }

            bytes = memoryStream.ToArray();
        }

        CorruptFirstLocalEntryData(bytes, "unit-mask-palette.json");
        return bytes;
    }

    private static void CorruptFirstLocalEntryData(byte[] bytes, string entryName)
    {
        var nameBytes = System.Text.Encoding.ASCII.GetBytes(entryName);
        var localHeaderIndex = FindSequence(bytes, [0x50, 0x4B, 0x03, 0x04]);
        localHeaderIndex.ShouldBeGreaterThanOrEqualTo(0);

        var nameLength = BitConverter.ToUInt16(bytes, localHeaderIndex + 26);
        var extraLength = BitConverter.ToUInt16(bytes, localHeaderIndex + 28);
        var actualName = System.Text.Encoding.ASCII.GetString(bytes, localHeaderIndex + 30, nameLength);
        actualName.ShouldBe(entryName);

        var dataStart = localHeaderIndex + 30 + nameLength + extraLength;
        var dataEnd = Math.Min(dataStart + 40, bytes.Length - 80);
        dataEnd.ShouldBeGreaterThan(dataStart);

        for (var i = dataStart; i < dataEnd; i++)
        {
            bytes[i] ^= 0xFF;
        }
    }

    private static int FindSequence(byte[] bytes, byte[] sequence)
    {
        for (var i = 0; i <= bytes.Length - sequence.Length; i++)
        {
            var match = true;
            for (var j = 0; j < sequence.Length; j++)
            {
                if (bytes[i + j] != sequence[j])
                {
                    match = false;
                    break;
                }
            }

            if (match)
            {
                return i;
            }
        }

        return -1;
    }

    private static void AddTextEntry(ZipArchive archive, string name, string content)
    {
        var entry = archive.CreateEntry(name);
        using var stream = entry.Open();
        using var writer = new StreamWriter(stream);
        writer.Write(content);
    }

    private static void AddBinaryEntry(ZipArchive archive, string name, byte[] content)
    {
        var entry = archive.CreateEntry(name);
        using var stream = entry.Open();
        stream.Write(content, 0, content.Length);
    }
}
