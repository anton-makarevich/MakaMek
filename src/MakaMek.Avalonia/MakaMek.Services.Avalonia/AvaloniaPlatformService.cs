namespace Sanet.MakaMek.Services.Avalonia;

/// <summary>
/// Avalonia implementation of IPlatformService that detects mobile and browser platforms.
/// </summary>
public class AvaloniaPlatformService : IPlatformService
{
    /// <inheritdoc />
    public bool IsMobile { get; } = OperatingSystem.IsIOS() || OperatingSystem.IsAndroid();

    /// <inheritdoc />
    public bool IsBrowser { get; } = OperatingSystem.IsBrowser();
}

