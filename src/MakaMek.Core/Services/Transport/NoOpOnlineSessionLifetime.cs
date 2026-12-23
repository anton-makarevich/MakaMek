namespace Sanet.MakaMek.Core.Services.Transport;

/// <summary>
/// Online session lifetime for platforms that do not require a background execution resource.
/// </summary>
public class NoOpOnlineSessionLifetime : IOnlineSessionLifetime
{
    /// <inheritdoc />
    public void Acquire(OnlineSessionRole role)
    {
    }

    /// <inheritdoc />
    public void Release()
    {
    }
}
