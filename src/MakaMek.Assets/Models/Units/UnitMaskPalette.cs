using System.Collections.ObjectModel;
using System.Text.Json;
using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Assets.Models.Units;

/// <summary>
/// Package-level destroyed-part mask palette (<c>unit-mask-palette.json</c>) shared by every view's
/// mask geometry. The palette maps <see cref="PartLocation"/> names to byte-sized ids, reserving
/// <c>0</c> for the background.
/// </summary>
public sealed class UnitMaskPalette
{
    /// <summary>Root-level archive and staging entry name carrying the shared palette.</summary>
    public const string EntryName = "unit-mask-palette.json";

    /// <summary>Name of the root property holding the part-name-to-id mapping.</summary>
    public const string PalettePropertyName = "palette";

    private static readonly string[] RequiredParts =
    [
        nameof(PartLocation.LeftArm),
        nameof(PartLocation.RightArm),
        nameof(PartLocation.LeftLeg),
        nameof(PartLocation.RightLeg)
    ];

    private UnitMaskPalette(IReadOnlyDictionary<string, int> parts)
    {
        Parts = parts;
    }

    /// <summary>The shared, read-only part-name-to-id mapping.</summary>
    public IReadOnlyDictionary<string, int> Parts { get; }

    /// <summary>
    /// Parses and validates a <c>unit-mask-palette.json</c> document of the shape
    /// <c>{ "palette": { "LeftArm": 102, ... } }</c>.
    /// </summary>
    public static bool TryParse(
        string json,
        out UnitMaskPalette? palette,
        out string? error)
    {
        palette = null;
        error = null;

        try
        {
            using var document = JsonDocument.Parse(json);
            return TryReadPalette(document.RootElement, out palette, out error);
        }
        catch (JsonException ex)
        {
            error = $"malformed JSON ({ex.Message})";
            return false;
        }
    }

    private static bool TryReadPalette(
        JsonElement root,
        out UnitMaskPalette? palette,
        out string? error)
    {
        palette = null;
        error = null;

        if (root.ValueKind != JsonValueKind.Object)
        {
            error = "palette file must be a JSON object";
            return false;
        }

        var paletteProperties = FindPaletteProperties(root);
        if (paletteProperties.Count == 0)
        {
            error = "missing palette property";
            return false;
        }

        if (paletteProperties.Count > 1)
        {
            error = "duplicate palette property";
            return false;
        }

        var paletteElement = paletteProperties[0];
        if (paletteElement.ValueKind != JsonValueKind.Object)
        {
            error = "palette must be a JSON object";
            return false;
        }

        if (!TryReadEntries(paletteElement, out var entries, out error))
        {
            return false;
        }

        if (entries.Count == 0)
        {
            error = "palette is empty";
            return false;
        }

        var missing = RequiredParts.FirstOrDefault(required =>
            !entries.ContainsKey(required));
        if (missing is not null)
        {
            error = $"palette is missing required part '{missing}'";
            return false;
        }

        palette = new UnitMaskPalette(new ReadOnlyDictionary<string, int>(entries));
        return true;
    }

    private static List<JsonElement> FindPaletteProperties(JsonElement root)
    {
        var matches = new List<JsonElement>();
        foreach (var property in root.EnumerateObject())
        {
            if (string.Equals(property.Name, PalettePropertyName, StringComparison.OrdinalIgnoreCase))
            {
                matches.Add(property.Value);
            }
        }

        return matches;
    }

    private static bool TryReadEntries(
        JsonElement paletteElement,
        out Dictionary<string, int> entries,
        out string? error)
    {
        entries = [with(StringComparer.OrdinalIgnoreCase)];
        error = null;
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenIds = new HashSet<int>();

        foreach (var property in paletteElement.EnumerateObject())
        {
            if (!TryReadEntry(property, seenIds, out var id, out error))
            {
                return false;
            }

            if (!seenNames.Add(property.Name))
            {
                error = $"duplicate part name '{property.Name}'";
                return false;
            }

            entries[property.Name] = id;
        }

        return true;
    }

    private static bool TryReadEntry(
        JsonProperty property,
        HashSet<int> seenIds,
        out int id,
        out string? error)
    {
        id = 0;
        error = null;

        if (string.IsNullOrWhiteSpace(property.Name))
        {
            error = "palette contains an empty part name";
            return false;
        }

        if (property.Value.ValueKind != JsonValueKind.Number
            || !property.Value.TryGetInt32(out id))
        {
            error = $"part '{property.Name}' id is not an integer";
            return false;
        }

        if (id is < 1 or > 255)
        {
            error = $"part '{property.Name}' id {id} is outside 1..255";
            return false;
        }

        if (!seenIds.Add(id))
        {
            error = $"duplicate part id {id}";
            return false;
        }

        return true;
    }
}
