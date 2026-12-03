namespace Sanet.MakaMek.Services;

/// <summary>
/// Service for detecting the platform the application is running on.
/// </summary>
public interface IPlatformService
{
    /// <summary>
    /// Gets a value indicating whether the application is running on a mobile device (iOS or Android).
    /// </summary>
    bool IsMobile { get; }

    /// <summary>
    /// Gets a value indicating whether the application is running in a browser.
    /// </summary>
    bool IsBrowser { get; }
}

