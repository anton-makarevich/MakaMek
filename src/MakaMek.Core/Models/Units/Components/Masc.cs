using Sanet.MakaMek.Core.Data.Units.Components;

namespace Sanet.MakaMek.Core.Models.Units.Components;

public class Masc : Component
{
    public const int MaxConsecutiveUseTier = 4;

    public static readonly EquipmentDefinition Definition = new(
        "MASC",
        MakaMekComponent.Masc); // Removable

    public Masc(ComponentData? componentData = null)
        : base(Definition, componentData)
    {
        if (componentData?.SpecificData is MascStateData state)
        {
            ConsecutiveUseTier = state.ConsecutiveUseTier;
            WasUsedLastTurn = state.WasUsedLastTurn;
            return;
        }

        // Default to deactivated only for fresh instances; preserve the persisted state.
        Deactivate();
    }

    /// <summary>
    /// The effective consecutive-use tier of the last MASC activation, 0 through 4.
    /// Higher tiers make failure more likely.
    /// </summary>
    public int ConsecutiveUseTier { get; private set; }

    /// <summary>
    /// Whether MASC was active by the end of the previous turn, which makes this use consecutive.
    /// </summary>
    public bool WasUsedLastTurn { get; private set; }

    /// <summary>
    /// The tier a new activation would use: increments while MASC was used last turn, otherwise
    /// keeps the current risk state.
    /// </summary>
    public int NextActivationTier =>
        WasUsedLastTurn
            ? Math.Min(ConsecutiveUseTier + 1, MaxConsecutiveUseTier)
            : ConsecutiveUseTier;

    /// <summary>
    /// Marks MASC as active for the current turn at the given risk tier. Activation remains in
    /// effect whether the activation roll succeeds or fails.
    /// </summary>
    public void ApplyActivation(int tier)
    {
        ConsecutiveUseTier = tier;
        Activate();
    }

    /// <summary>
    /// Applies the end-of-turn transition: records whether MASC was used and cools the risk tier
    /// down by one when it was skipped.
    /// </summary>
    public void CompleteTurn()
    {
        if (IsActive)
        {
            WasUsedLastTurn = true;
        }
        else
        {
            WasUsedLastTurn = false;
            ConsecutiveUseTier = Math.Max(0, ConsecutiveUseTier - 1);
        }

        Deactivate();
    }

    public override void Hit()
    {
        base.Hit();
        Deactivate();
    }

    protected override ComponentSpecificData GetSpecificData() =>
        new MascStateData(ConsecutiveUseTier, WasUsedLastTurn);
}
