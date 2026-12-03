namespace Sanet.MakaMek.Avalonia;

/// <summary>
/// Platform facts captured at startup that decide between the Narrow and Wide variants of the
/// pre-game screens.
/// </summary>
internal sealed record ViewLayoutSelector(bool IsNativeMobile, bool IsBrowser, double ViewportWidth)
{
    /// <summary>
    /// Browser viewport width (CSS pixels) below which the Narrow views are used. This must stay
    /// in sync with the <c>min-width:800</c> container queries in the Wide views.
    /// </summary>
    internal const double NarrowViewportBreakpoint = 800;

    /// <summary>
    /// Native iOS and Android always use the Narrow views. Browsers use them only when the
    /// viewport captured by <c>main.js</c> is narrower than <see cref="NarrowViewportBreakpoint"/>;
    /// a missing width (0) falls back to the Wide views.
    /// </summary>
    internal bool UseNarrowLayout =>
        IsNativeMobile || (IsBrowser && ViewportWidth > 0 && ViewportWidth < NarrowViewportBreakpoint);
}
