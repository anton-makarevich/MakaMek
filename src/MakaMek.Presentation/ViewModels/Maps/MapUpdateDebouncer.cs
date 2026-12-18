using System.Reactive.Linq;
using System.Reactive.Subjects;

namespace Sanet.MakaMek.Presentation.ViewModels.Maps;

/// <summary>
/// Coalesces rapid parameter changes into one delayed update callback.
/// </summary>
internal sealed class MapUpdateDebouncer : IDisposable
{
    private readonly Subject<bool> _changes = new();
    private readonly IDisposable _subscription;

    public MapUpdateDebouncer(Action onUpdate)
    {
        ArgumentNullException.ThrowIfNull(onUpdate);
        _subscription = _changes
            .Throttle(TimeSpan.FromMilliseconds(300))
            .Subscribe(_ => onUpdate());
    }

    public void Trigger() => _changes.OnNext(true);

    public void Dispose()
    {
        _subscription.Dispose();
        _changes.Dispose();
    }
}
