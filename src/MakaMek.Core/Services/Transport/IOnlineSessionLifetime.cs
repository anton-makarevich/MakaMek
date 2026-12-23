namespace Sanet.MakaMek.Core.Services.Transport;

/// <summary>
/// Keeps an active online game session alive while the platform app is in the background.
/// Implementations must tolerate repeated <see cref="Acquire"/> and <see cref="Release"/> calls.
/// </summary>
public interface IOnlineSessionLifetime
{
    /// <summary>
    /// Requests platform resources for the active online game session in the given role.
    /// </summary>
    void Acquire(OnlineSessionRole role);

    /// <summary>
    /// Releases platform resources once no online game session remains.
    /// </summary>
    void Release();
}
