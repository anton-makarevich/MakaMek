using System.Text;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Services.Logger;

namespace Sanet.MakaMek.Core.Models.Units.Pilots;

/// <summary>
/// Draws each pilot name from a resource-backed list at most once per provider instance.
/// </summary>
public sealed class PilotProvider : IPilotProvider
{
    private const string FallbackFirstName = "MechWarrior";
    private readonly Func<Stream?> _openNamesStream;
    private readonly ILogger<PilotProvider> _logger;
    private readonly Func<int, int> _nextIndex;
    private List<PilotName>? _names;
    private int _cursor;
    private bool _fallbackWarningLogged;

    public PilotProvider(Func<Stream?> openNamesStream, ILogger<PilotProvider> logger)
        : this(openNamesStream, logger, count => Random.Shared.Next(count))
    {
    }

    internal PilotProvider(
        Func<Stream?> openNamesStream,
        ILogger<PilotProvider> logger,
        Func<int, int> nextIndex)
    {
        _openNamesStream = openNamesStream;
        _logger = logger;
        _nextIndex = nextIndex;
    }

    public PilotData CreatePilot()
    {
        _names ??= LoadNames();
        if (_cursor >= _names.Count)
        {
            LogFallbackOnce();
            return PilotData.CreateDefaultPilot(FallbackFirstName, string.Empty);
        }

        var name = _names[_cursor++];
        return PilotData.CreateDefaultPilot(name.FirstName, name.LastName);
    }

    private List<PilotName> LoadNames()
    {
        var names = new List<PilotName>();
        using var stream = _openNamesStream();
        if (stream == null) return names;

        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (reader.ReadLine() is { } line)
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#')) continue;

            var (firstName, lastName) = SplitName(trimmed);
            var key = string.IsNullOrEmpty(lastName) ? firstName : $"{firstName} {lastName}";
            if (!seen.Add(key)) continue;

            names.Add(new PilotName(firstName, lastName));
        }

        Shuffle(names);
        return names;
    }

    private static (string FirstName, string LastName) SplitName(string line)
    {
        var separatorIndex = line.IndexOfAny([' ', '\t']);
        if (separatorIndex < 0) return (line, string.Empty);

        var firstName = line[..separatorIndex];
        var lastName = line[(separatorIndex + 1)..].Trim();
        return (firstName, lastName);
    }

    private void Shuffle(List<PilotName> names)
    {
        for (var i = names.Count - 1; i > 0; i--)
        {
            var j = _nextIndex(i + 1);
            (names[i], names[j]) = (names[j], names[i]);
        }
    }

    private void LogFallbackOnce()
    {
        if (_fallbackWarningLogged) return;

        _fallbackWarningLogged = true;
        _logger.LogPilotNamesFallback();
    }

    private readonly record struct PilotName(string FirstName, string LastName);
}
