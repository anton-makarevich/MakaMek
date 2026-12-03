using System;

namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// A bounded, self-removing visual for one resolved weapon attack. The battle map keeps these in a
/// single list so detaching the view disposes every renderer family the same way.
/// </summary>
internal interface IWeaponAttackEffect : IDisposable
{
    event EventHandler? Completed;
}
