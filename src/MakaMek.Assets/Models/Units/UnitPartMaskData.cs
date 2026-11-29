namespace Sanet.MakaMek.Assets.Models.Units;

/// <summary>Mask atlas bytes plus their parsed metadata, as stored in the unit cache.</summary>
public sealed record UnitPartMaskData(byte[] Atlas, UnitPartMaskSheet Sheet);