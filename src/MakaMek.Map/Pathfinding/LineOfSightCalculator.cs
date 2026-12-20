using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Map.Pathfinding;

/// <summary>
/// Calculates line of sight between two hexes. The calculator walks the segments produced by
/// <see cref="HexCoordinates.LineTo"/> and evaluates each intervening hex for elevation and
/// terrain obstruction; it never re-implements the line interpolation itself.
/// </summary>
public class LineOfSightCalculator(IHexGrid grid, LineOfSightCache cache)
{
    /// <summary>
    /// Calculates the line of sight between two hexes and returns a result with full context.
    /// </summary>
    /// <param name="from">Source hex coordinates.</param>
    /// <param name="destination">Target hex coordinates.</param>
    /// <param name="attackHeight">Height of the attacking weapon in levels (added to hex level).</param>
    /// <param name="targetHeight">Height of the target unit in levels (added to hex level).</param>
    /// <param name="fromSurface">Surface of the attacker endpoint; null infers the bridge deck when present.</param>
    /// <param name="toSurface">Surface of the target endpoint; null infers the bridge deck when present.</param>
    /// <param name="fromBaseLevel">Absolute base level of an airborne attacker, overriding the standing level.</param>
    /// <param name="toBaseLevel">Absolute base level of an airborne target, overriding the standing level.</param>
    /// <param name="isHeightlessQuery">True for an empty-hex query whose target has no unit height; such queries use interpolation instead of unit adjacency.</param>
    public virtual LineOfSightResult Calculate(
        HexCoordinates from,
        HexCoordinates destination,
        int attackHeight,
        int targetHeight,
        HexSurface? fromSurface,
        HexSurface? toSurface,
        int? fromBaseLevel,
        int? toBaseLevel,
        bool isHeightlessQuery = false)
    {
        var isFromOnMap = grid.IsOnMap(from);
        var isToOnMap = grid.IsOnMap(destination);

        if (!isFromOnMap || !isToOnMap)
        {
            return LineOfSightResult.Blocked(
                from: from,
                to: destination,
                blockingHex: isFromOnMap ? destination : from,
                reason: LineOfSightBlockReason.InvalidCoordinates);
        }

        var fromHex = grid.GetHex(from);
        var toHex = grid.GetHex(destination);

        if (fromHex == null || toHex == null)
        {
            return LineOfSightResult.Blocked(
                from: from,
                to: destination,
                blockingHex: fromHex == null ? from : destination);
        }

        var attacker = ResolveEndpoint(fromHex, fromSurface, attackHeight, fromBaseLevel);
        var target = ResolveEndpoint(toHex, toSurface, targetHeight, toBaseLevel);

        if (attacker.Submerged != target.Submerged)
        {
            return LineOfSightResult.Blocked(
                from: from,
                to: destination,
                blockingHex: attacker.Submerged ? from : destination,
                reason: LineOfSightBlockReason.WaterSubmersion);
        }

        // The same hex always has LOS, no intervening path.
        if (from == destination)
        {
            return LineOfSightResult.Unblocked(
                from: from,
                to: destination,
                attackerLosLevel: attacker.LosLevel,
                targetLosLevel: target.LosLevel,
                hexPath: [CreateTargetHexInfo(toHex, target.LosLevel)]);
        }

        // Resolve the divided line segments, then drop the attacker and target positions.
        var hexLine = ResolveHexesAlongTheLine(from, destination, attacker, target, isHeightlessQuery)
            .Skip(1).SkipLast(1).ToList();

        if (hexLine.Count == 0)
        {
            return LineOfSightResult.Unblocked(
                from: from,
                to: destination,
                attackerLosLevel: attacker.LosLevel,
                targetLosLevel: target.LosLevel,
                hexPath: [CreateTargetHexInfo(toHex, target.LosLevel)]);
        }

        return EvaluatePath(from, destination, hexLine, attacker, target, toHex, isHeightlessQuery);
    }

    /// <summary>
    /// Computes the effective LOS level of an endpoint. An absolute base level (an airborne
    /// position) replaces the surface standing level and is never submerged.
    /// </summary>
    private static LosEndpoint ResolveEndpoint(Hex hex, HexSurface? surface, int height, int? baseLevel)
    {
        if (baseLevel is { } airborneLevel)
            return new LosEndpoint(airborneLevel + height, Submerged: false);

        var (standingLevel, submerged) = hex.GetLosEndpointInfo(surface, height);
        return new LosEndpoint(standingLevel + height, submerged);
    }

    private LineOfSightResult EvaluatePath(
        HexCoordinates from,
        HexCoordinates destination,
        List<HexCoordinates> hexLine,
        LosEndpoint attacker,
        LosEndpoint target,
        Hex toHex,
        bool isHeightlessQuery)
    {
        var accumulator = new LosPathAccumulator();
        var totalDistance = hexLine.Count + 1;

        foreach (var coordinates in hexLine)
        {
            var hex = grid.GetHex(coordinates);
            if (hex == null)
            {
                return CreateBlockedResult(
                    from, destination, attacker, target, accumulator,
                    coordinates: coordinates,
                    reason: LineOfSightBlockReason.InvalidCoordinates);
            }

            var blocked = EvaluateHex(from, destination, hex, coordinates, attacker, target, totalDistance, accumulator, isHeightlessQuery);
            if (blocked != null)
                return blocked;
        }

        // The target hex contributes to the path but never blocks the line of sight.
        accumulator.HexPath.Add(CreateTargetHexInfo(toHex, target.LosLevel));

        return new LineOfSightResult
        {
            From = from,
            To = destination,
            AttackerLosLevel = attacker.LosLevel,
            TargetLosLevel = target.LosLevel,
            HasLineOfSight = true,
            HexPath = accumulator.HexPath,
            TotalInterveningFactor = accumulator.TotalInterveningFactor
        };
    }

    /// <summary>
    /// Evaluates one intervening hex, updating the accumulator, and returns a blocked result when
    /// the hex ends the line of sight.
    /// </summary>
    private static LineOfSightResult? EvaluateHex(
        HexCoordinates from,
        HexCoordinates destination,
        Hex hex,
        HexCoordinates coordinates,
        LosEndpoint attacker,
        LosEndpoint target,
        int totalDistance,
        LosPathAccumulator accumulator,
        bool isHeightlessQuery)
    {
        var interpolatedLosHeight = InterpolateHeight(
            attacker.LosLevel,
            target.LosLevel,
            accumulator.Distance,
            totalDistance);

        var isAdjacentToAttacker = coordinates.DistanceTo(from) == 1;
        var isAdjacentToTarget = coordinates.DistanceTo(destination) == 1;

        // Terrain/features intervene when they reach the interpolated LOS line, are at/above
        // both units' LOS levels, or are adjacent to attacker/target and at/above that endpoint's
        // LOS level (Total Warfare p.100). Heightless empty-hex queries use only the interpolated
        // LOS line, preserving legacy hex-query behavior.
        var ceilingIntervenes = Intervenes(
            hex.GetCeiling(), attacker.LosLevel, target.LosLevel,
            isAdjacentToAttacker, isAdjacentToTarget, interpolatedLosHeight, isHeightlessQuery);
        var contribution = ceilingIntervenes ? hex.GetInterveningFactor() : 0;

        accumulator.HexPath.Add(new LineOfSightHexInfo
        {
            Hex = hex,
            InterpolatedLosHeight = interpolatedLosHeight,
            InterveningFactor = contribution
        });

        accumulator.TotalInterveningFactor += contribution;

        // Intervening hills block LOS entirely (Total Warfare p.100).
        var baseLevel = hex.GetBottomLevel();
        if (Intervenes(baseLevel, attacker.LosLevel, target.LosLevel,
                isAdjacentToAttacker, isAdjacentToTarget, interpolatedLosHeight, isHeightlessQuery))
        {
            return CreateBlockedResult(
                from, destination, attacker, target, accumulator,
                coordinates: coordinates,
                reason: LineOfSightBlockReason.Elevation);
        }

        // Terrain intervening factor threshold check.
        if (accumulator.TotalInterveningFactor >= 3)
        {
            return CreateBlockedResult(
                from, destination, attacker, target, accumulator,
                coordinates: coordinates,
                reason: LineOfSightBlockReason.InterveningTerrain);
        }

        accumulator.Distance++;
        return null;
    }

    private static bool Intervenes(
        int level,
        int attackerLosLevel,
        int targetLosLevel,
        bool isAdjacentToAttacker,
        bool isAdjacentToTarget,
        double interpolatedLosHeight,
        bool isHeightlessQuery)
    {
        if (isHeightlessQuery)
            return level >= interpolatedLosHeight;

        // Total Warfare p.100: intervening terrain is terrain at/above both units' levels,
        // or adjacent to attacker/target and at/above that endpoint's level.
        var adjacentToAttackerBlocks = isAdjacentToAttacker && level >= attackerLosLevel;
        var adjacentToTargetBlocks = isAdjacentToTarget && level >= targetLosLevel;

        return level >= interpolatedLosHeight
            || (level >= attackerLosLevel && level >= targetLosLevel)
            || adjacentToAttackerBlocks
            || adjacentToTargetBlocks;
    }

    private static LineOfSightResult CreateBlockedResult(
        HexCoordinates from,
        HexCoordinates destination,
        LosEndpoint attacker,
        LosEndpoint target,
        LosPathAccumulator accumulator,
        HexCoordinates coordinates,
        LineOfSightBlockReason reason)
    {
        return new LineOfSightResult
        {
            From = from,
            To = destination,
            AttackerLosLevel = attacker.LosLevel,
            TargetLosLevel = target.LosLevel,
            HasLineOfSight = false,
            HexPath = accumulator.HexPath,
            BlockingHexCoordinates = coordinates,
            BlockReason = reason,
            TotalInterveningFactor = accumulator.TotalInterveningFactor
        };
    }

    /// <summary>
    /// Resolves the line into a single hex path, choosing the defender-favouring option for divided
    /// segments and caching the result for both directions and endpoint contexts.
    /// </summary>
    private List<HexCoordinates> ResolveHexesAlongTheLine(
        HexCoordinates from,
        HexCoordinates destination,
        LosEndpoint attacker,
        LosEndpoint target,
        bool isHeightlessQuery)
    {
        if (cache.TryGetPath(from, destination, out var cachedPath,
                attacker.LosLevel, target.LosLevel, isHeightlessQuery))
            return cachedPath!;

        var segments = from.LineTo(destination);

        if (segments.All(s => s.SecondOption == null))
        {
            var path = segments.Select(s => s.MainOption).ToList();
            cache.AddPath(from, destination, path, attacker.LosLevel, target.LosLevel, isHeightlessQuery);
            return path;
        }

        var mainPath = ResolveDividedPath(segments, useSecondaryOptions: false);
        var secondaryPath = ResolveDividedPath(segments, useSecondaryOptions: true);
        var useSecondaryOptions = ShouldUseSecondaryOptions(
            from, destination, mainPath, secondaryPath, attacker, target, isHeightlessQuery);
        var resolvedPath = useSecondaryOptions ? secondaryPath : mainPath;

        cache.AddPath(from, destination, resolvedPath, attacker.LosLevel, target.LosLevel, isHeightlessQuery);

        return resolvedPath;
    }

    private static List<HexCoordinates> ResolveDividedPath(
        List<LineOfSightSegment> segments,
        bool useSecondaryOptions)
    {
        return [.. segments
            .Select(s => s.SecondOption != null && useSecondaryOptions ? s.SecondOption : s.MainOption)];
    }

    /// <summary>
    /// Chooses the divided-segment option that gives the defender the better outcome: a blocking
    /// path wins, otherwise the side with the larger intervening factor wins.
    /// </summary>
    private bool ShouldUseSecondaryOptions(
        HexCoordinates from,
        HexCoordinates destination,
        List<HexCoordinates> mainPath,
        List<HexCoordinates> secondaryPath,
        LosEndpoint attacker,
        LosEndpoint target,
        bool isHeightlessQuery)
    {
        var toHex = grid.GetHex(destination)!;
        var mainResult = EvaluatePath(from, destination, GetInteriorHexes(mainPath),
            attacker, target, toHex, isHeightlessQuery);
        var secondaryResult = EvaluatePath(from, destination, GetInteriorHexes(secondaryPath),
            attacker, target, toHex, isHeightlessQuery);

        if (mainResult.HasLineOfSight != secondaryResult.HasLineOfSight)
            return !secondaryResult.HasLineOfSight;

        if (mainResult.HasLineOfSight)
            return secondaryResult.TotalInterveningFactor > mainResult.TotalInterveningFactor;

        return GetPathRawInterveningFactor(secondaryPath) > GetPathRawInterveningFactor(mainPath);
    }

    private static List<HexCoordinates> GetInteriorHexes(List<HexCoordinates> path)
    {
        return [.. path.Skip(1).SkipLast(1)];
    }

    private int GetPathRawInterveningFactor(List<HexCoordinates> path)
    {
        return GetInteriorHexes(path)
            .Sum(coordinates => grid.GetHex(coordinates)?.GetInterveningFactor() ?? 0);
    }

    private static LineOfSightHexInfo CreateTargetHexInfo(Hex targetHex, int targetLosLevel)
    {
        return new LineOfSightHexInfo
        {
            Hex = targetHex,
            InterpolatedLosHeight = targetLosLevel,
            InterveningFactor = targetHex.GetCeiling() >= targetLosLevel
                ? targetHex.GetInterveningFactor()
                : 0
        };
    }

    /// <summary>
    /// Interpolates height between two points for LOS calculation.
    /// </summary>
    private static double InterpolateHeight(int startHeight, int endHeight, int currentDistance, int totalDistance)
    {
        var t = (double)currentDistance / totalDistance;
        return startHeight + (endHeight - startHeight) * t;
    }

    private readonly record struct LosEndpoint(int LosLevel, bool Submerged);

    private sealed class LosPathAccumulator
    {
        public int Distance { get; set; } = 1;

        public int TotalInterveningFactor { get; set; }

        public List<LineOfSightHexInfo> HexPath { get; } = [];
    }
}
