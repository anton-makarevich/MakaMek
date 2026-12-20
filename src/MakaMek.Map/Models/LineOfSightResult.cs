namespace Sanet.MakaMek.Map.Models;

/// <summary>
/// Rich result of a <see cref="IBattleMap.GetLineOfSight"/> calculation.
/// Carries the boolean outcome plus contextual data about how and where the result was determined.
/// </summary>
public record LineOfSightResult
{
    /// <summary>Source hex coordinates for this calculation.</summary>
    public required HexCoordinates From { get; init; }

    /// <summary>Target hex coordinates for this calculation.</summary>
    public required HexCoordinates To { get; init; }

    /// <summary>
    /// Height of the attacking unit at <see cref="From"/> as an absolute LOS level: for a grounded
    /// endpoint it is the surface standing level plus <c>attackHeight</c>; for an airborne endpoint
    /// it is <see cref="HexPosition.AirborneLevel"/> plus <c>attackHeight</c>.
    /// </summary>
    public required int AttackerLosLevel { get; init; }

    /// <summary>
    /// Height of the target unit at <see cref="To"/> as an absolute LOS level: for a grounded
    /// endpoint it is the surface standing level plus <c>targetHeight</c>; for an airborne endpoint
    /// it is <see cref="HexPosition.AirborneLevel"/> plus <c>targetHeight</c>.
    /// </summary>
    public required int TargetLosLevel { get; init; }

    /// <summary>True when there is a clear line of sight from <see cref="From"/> to <see cref="To"/>.</summary>
    public required bool HasLineOfSight { get; init; }

    /// <summary>
    /// Resolved LOS hexes in traversal order from the attacker toward the target, each with its
    /// interpolated LOS height and intervening factor contribution. The attacker hex is never
    /// included. An unblocked result ends with the target hex; a blocked result stops at and
    /// includes the blocking hex. Early failures such as an off-map or missing endpoint and water
    /// submersion return an empty path.
    /// </summary>
    public required IReadOnlyList<LineOfSightHexInfo> HexPath { get; init; }

    /// <summary>
    /// Coordinates of the first hex that blocked the LOS; null when unblocked.
    /// </summary>
    public HexCoordinates? BlockingHexCoordinates { get; init; }

    /// <summary>
    /// The reason LOS was blocked; null when unblocked.
    /// </summary>
    public LineOfSightBlockReason? BlockReason { get; init; }

    /// <summary>
    /// Total accumulated intervening terrain factor across the intervening hexes on
    /// <see cref="HexPath"/>, excluding the attacker and the target hex.
    /// </summary>
    public required int TotalInterveningFactor { get; init; }

    // -------------------------------------------------------------------------
    // Static factory helpers — intended for mocks and simple early-exit cases.
    // -------------------------------------------------------------------------
    /// <summary>
    /// Creates a minimal unblocked result. Useful for NSubstitute mock setups and early-exit
    /// cases where full context is not needed. An unblocked <paramref name="hexPath"/> follows the
    /// <see cref="HexPath"/> contract and ends with the target hex, which is excluded from
    /// <see cref="TotalInterveningFactor"/>.
    /// </summary>
    public static LineOfSightResult Unblocked(
        HexCoordinates from,
        HexCoordinates to,
        int attackerLosLevel = 0,
        int targetLosLevel = 0,
        IReadOnlyList<LineOfSightHexInfo>? hexPath = null) => new()
    {
        From = from,
        To = to,
        AttackerLosLevel = attackerLosLevel,
        TargetLosLevel = targetLosLevel,
        HasLineOfSight = true,
        HexPath = hexPath ?? [],
        TotalInterveningFactor = SumInterveningFactor(hexPath, to)
    };

    /// <summary>
    /// Creates a minimal blocked result. Useful for NSubstitute mock setups and early-exit
    /// cases where full context is not needed. A blocked <paramref name="hexPath"/> follows the
    /// <see cref="HexPath"/> contract and stops at the blocking hex; any target entry is excluded
    /// from <see cref="TotalInterveningFactor"/>.
    /// </summary>
    public static LineOfSightResult Blocked(
        HexCoordinates from,
        HexCoordinates to,
        HexCoordinates blockingHex,
        LineOfSightBlockReason reason = LineOfSightBlockReason.InvalidCoordinates,
        int attackerLosLevel = 0,
        int targetLosLevel = 0,
        IReadOnlyList<LineOfSightHexInfo>? hexPath = null) => new()
    {
        From = from,
        To = to,
        AttackerLosLevel = attackerLosLevel,
        TargetLosLevel = targetLosLevel,
        HasLineOfSight = false,
        HexPath = hexPath ?? [],
        BlockingHexCoordinates = blockingHex,
        BlockReason = reason,
        TotalInterveningFactor = SumInterveningFactor(hexPath, to)
    };

    private static int SumInterveningFactor(IReadOnlyList<LineOfSightHexInfo>? hexPath, HexCoordinates to) =>
        hexPath?.Where(h => h.Hex.Coordinates != to).Sum(h => h.InterveningFactor) ?? 0;
}

