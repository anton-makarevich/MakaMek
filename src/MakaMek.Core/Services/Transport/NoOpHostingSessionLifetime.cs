namespace Sanet.MakaMek.Core.Services.Transport;

/// <summary>
/// Hosting lifetime for platforms that do not require a background execution resource.
/// </summary>
public class NoOpHostingSessionLifetime : IHostingSessionLifetime
{
    /// <inheritdoc />
    public void Acquire()
    {
    }

    /// <inheritdoc />
    public void Release()
    {
    }
}
