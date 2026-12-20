using System.Reactive.Disposables;
using System.Reactive.Linq;

namespace Sanet.MakaMek.Map.Models;

/// <summary>
/// Keeps map caches in step with terrain and level mutations on the hexes stored in the map.
/// </summary>
internal sealed class HexTerrainChangeTracker(MovementPathCache movementPathCache, LineOfSightCache losCache)
{
    private readonly Dictionary<HexCoordinates, IDisposable> _subscriptions = [];

    public void Track(Hex hex)
    {
        if (_subscriptions.Remove(hex.Coordinates, out var previousSubscription))
            previousSubscription.Dispose();

        _subscriptions[hex.Coordinates] = new CompositeDisposable(
            hex.TerrainsChanged.Subscribe(_ => Invalidate(hex.Coordinates)),
            hex.LevelChanged.Subscribe(_ => Invalidate(hex.Coordinates)));
    }

    private void Invalidate(HexCoordinates coordinate)
    {
        movementPathCache.Invalidate(coordinate);
        losCache.Invalidate(coordinate);
    }
}
