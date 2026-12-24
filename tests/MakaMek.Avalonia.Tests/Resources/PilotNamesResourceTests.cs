using System.Text;
using Sanet.MakaMek.Avalonia;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Resources;

public class PilotNamesResourceTests
{
    private const string ResourceName = "Sanet.MakaMek.Avalonia.Resources.Pilots.pilot-names.txt";

    [Fact]
    public void Resource_IsEmbedded_AndContainsUniqueNonBlankNames()
    {
        using var stream = typeof(App).Assembly.GetManifestResourceStream(ResourceName);

        stream.ShouldNotBeNull("pilot-names.txt must be embedded in the Avalonia assembly");

        using var reader = new StreamReader(stream, Encoding.UTF8);
        var lines = new List<string>();
        while (reader.ReadLine() is { } line)
        {
            lines.Add(line);
        }

        lines.Count.ShouldBeGreaterThan(0);
        lines.Any(string.IsNullOrWhiteSpace).ShouldBeFalse();
        lines.Select(line => line.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count()
            .ShouldBe(lines.Count);
    }
}
