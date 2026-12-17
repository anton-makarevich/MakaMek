using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Map.Models;
using Shouldly;

namespace Sanet.MakaMek.Assets.Tests.Services;

public class TerrainVariantSelectorTests
{
    private static readonly int[] Variants = [0, 1, 2, 3, 4];

    [Fact]
    public void SelectVariant_ShouldBeDeterministic_ForSameCoordinates()
    {
        var coordinates = new HexCoordinates(4, 7);

        var first = TerrainVariantSelector.SelectVariant(Variants, "grasslands", "lightwoods", coordinates);
        var second = TerrainVariantSelector.SelectVariant(Variants, "grasslands", "lightwoods", coordinates);

        first.ShouldBe(second);
        Variants.ShouldContain(first);
    }

    [Fact]
    public void SelectVariant_ShouldUseCoordinatesSeed_ToSpreadVariantsAcrossHexes()
    {
        var selected = Enumerable.Range(0, 40)
            .Select(index => new HexCoordinates(index % 8, index / 8))
            .Select(coordinates => TerrainVariantSelector.SelectVariant(Variants, "grasslands", "lightwoods", coordinates))
            .Distinct()
            .ToList();

        selected.Count.ShouldBeGreaterThan(1,
            "adjacent hexes must be able to select different variants, not one global variant");
    }

    [Fact]
    public void SelectVariant_ShouldReturnOnlyAvailableVariant_WhenSingleVariantExists()
    {
        var selected = TerrainVariantSelector.SelectVariant([3], "grasslands", "rough", new HexCoordinates(1, 1));

        selected.ShouldBe(3);
    }

    [Fact]
    public void SelectVariant_ShouldReturnZero_WhenNoVariantsExist()
    {
        TerrainVariantSelector.SelectVariant([], "grasslands", "rough", new HexCoordinates(1, 1))
            .ShouldBe(0);
    }

    [Fact]
    public void GetSelectionSeed_ShouldMatchEdgeSeedFormula()
    {
        TerrainVariantSelector.GetSelectionSeed(new HexCoordinates(4, 7))
            .ShouldBe(4 + 7 * TerrainVariantSelector.SelectionSeedRowFactor);
    }
}
