using System;
using Avalonia.Controls;

namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// A bounded, self-removing visual for one resolved weapon attack. The battle map keeps these in a
/// single list so detaching the view disposes every renderer family the same way.
/// </summary>
internal interface IWeaponAttackEffect : IDisposable
{
    event EventHandler? Completed;

    /// <summary>
    /// The control the effect adds to the ambient layer. Exposing it on the interface keeps the
    /// layer addition a compile-time guarantee instead of a runtime cast.
    /// </summary>
    Control Control { get; }
}
