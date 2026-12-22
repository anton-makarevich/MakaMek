namespace Sanet.MakaMek.Core.Services.Transport;

/// <summary>
/// Keeps the platform alive while an online hosting session is active.
/// Implementations must tolerate repeated <see cref="Acquire"/> and <see cref="Release"/> calls.
/// </summary>
public interface IHostingSessionLifetime
{
    /// <summary>
    /// Requests platform resources for the active hosting session.
    /// </summary>
    void Acquire();

    /// <summary>
    /// Releases platform resources once no hosting session remains.
    /// </summary>
    void Release();
}
