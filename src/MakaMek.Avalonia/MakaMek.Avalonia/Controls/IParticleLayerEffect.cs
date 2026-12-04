namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// A weapon attack effect that emits particles into the map's shared <c>ParticleLayer</c> scene. The
/// battle map keeps the scene attached only while at least one such effect is alive, because the
/// scene ticks every frame while it is attached.
/// </summary>
internal interface IParticleLayerEffect : IWeaponAttackEffect
{
    /// <summary>
    /// Whether this effect will emit into the particle scene. A reduced-motion effect keeps its
    /// static fallback, so it must not make the map attach a scene that ticks every frame.
    /// </summary>
    bool UsesParticleLayer { get; }
}
