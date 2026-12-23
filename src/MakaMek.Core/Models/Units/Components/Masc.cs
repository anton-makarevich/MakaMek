using Sanet.MakaMek.Core.Data.Units.Components;

namespace Sanet.MakaMek.Core.Models.Units.Components;

public class Masc : Component
{
    
    public static readonly EquipmentDefinition Definition = new(
        "MASC",
        MakaMekComponent.Masc); // Removable

    public Masc(ComponentData? componentData = null)
        : base(Definition, componentData)
    {
        // Default to deactivated only for fresh instances; preserve the persisted state.
        if (componentData == null)
            Deactivate();
    }

    public override void Hit()
    {
        base.Hit();
        Deactivate();
    }
}