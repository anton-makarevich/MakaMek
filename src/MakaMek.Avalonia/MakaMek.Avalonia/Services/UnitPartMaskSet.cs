using Avalonia.Media.Imaging;
using Sanet.MakaMek.Assets.Models.Units;

namespace Sanet.MakaMek.Avalonia.Services;

/// <summary>The decoded destroyed-part mask atlas and the view geometry that addresses it.</summary>
public sealed record UnitPartMaskSet(Bitmap Atlas, UnitPartMaskSheet Sheet);
