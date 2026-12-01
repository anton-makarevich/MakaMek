namespace Sanet.MakaMek.Presentation.ViewModels.Wrappers;

/// <summary>
/// Wrapper class for the tint dialog result to satisfy the reference type constraint.
/// </summary>
public class ColorSelectionResult
{
    /// <summary>
    /// The chosen tint as an opaque <c>#RRGGBB</c> string, or null if cancelled.
    /// </summary>
    public string? Tint { get; init; }

    /// <summary>
    /// Creates a result with the chosen tint.
    /// </summary>
    public static ColorSelectionResult WithTint(string tint) => new() { Tint = tint };

    /// <summary>
    /// Creates a result indicating cancellation (the tint is unchanged).
    /// </summary>
    public static ColorSelectionResult Cancelled() => new() { Tint = null };
}
