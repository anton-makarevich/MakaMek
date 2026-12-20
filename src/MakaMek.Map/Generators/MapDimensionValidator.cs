namespace Sanet.MakaMek.Map.Generators;

internal static class MapDimensionValidator
{
    public static void Validate(int width, int height)
    {
        if (width < 1)
            throw new ArgumentOutOfRangeException(nameof(width), "Width must be at least 1.");
        if (height < 1)
            throw new ArgumentOutOfRangeException(nameof(height), "Height must be at least 1.");
    }
}
