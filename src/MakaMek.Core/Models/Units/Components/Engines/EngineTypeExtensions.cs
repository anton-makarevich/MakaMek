namespace Sanet.MakaMek.Core.Models.Units.Components.Engines;

public static class EngineTypeExtensions
{
    extension(EngineType engineType)
    {
        public decimal GetBattleValueModifier() => engineType switch
        {
            EngineType.Fusion => 1m,
            EngineType.Compact => 1m,
            EngineType.ICE => 1m,
            EngineType.Light => 0.75m,
            EngineType.XLFusion => 0.5m,
            _ => throw new ArgumentOutOfRangeException(
                nameof(engineType), engineType, "Unsupported engine type.")
        };
    }
}
