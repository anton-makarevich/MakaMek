using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Presentation.Models.Assets;

internal static class UnitPartMaskPaletteExtensions
{
    extension(IReadOnlyDictionary<string, int> palette)
    {
        public bool TryGetPartId(PartLocation location, out int id)
        {
            foreach (var (name, value) in palette)
            {
                if (name.Equals(location.ToString(), StringComparison.OrdinalIgnoreCase))
                {
                    id = value;
                    return true;
                }
            }

            id = 0;
            return false;
        }
    }
}
