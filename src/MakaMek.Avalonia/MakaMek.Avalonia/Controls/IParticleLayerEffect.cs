namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// A weapon attack effect that emits particles into the map's shared <c>ParticleLayer</c> scene. The
/// battle map keeps the scene attached only while at least one such effect is alive, because the
/// scene ticks every frame while it is attached.
/// </summary>
internal interface IParticleLayerEffect : IWeaponAttackEffect
{
}
