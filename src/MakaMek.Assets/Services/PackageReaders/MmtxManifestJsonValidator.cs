using System.Text.Json;

namespace Sanet.MakaMek.Assets.Services.PackageReaders;

/// <summary>
/// Validates manifest JSON structure that cannot be expressed by the typed manifest model.
/// </summary>
internal static class MmtxManifestJsonValidator
{
    public static void EnsureNoConflictingProperties(string jsonContent)
    {
        using var document = JsonDocument.Parse(jsonContent);
        if (document.RootElement.ValueKind != JsonValueKind.Object) return;

        var propertyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (!propertyNames.Add(property.Name))
            {
                throw new InvalidOperationException(
                    $"MMTX package manifest declares conflicting case variants for property '{property.Name}'");
            }
        }
    }
}
