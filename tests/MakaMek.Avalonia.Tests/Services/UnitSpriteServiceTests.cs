using Avalonia.Headless;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Assets.Services;
using Sanet.MakaMek.Avalonia.Services;
using Shouldly;

namespace MakaMek.Avalonia.Tests.Services;

/// <summary>
/// The sprite atlas is an optional extra on top of the static image: a failed lookup must never stop
/// the unit from rendering, and the failure must not be cached so a provider reload can recover.
/// </summary>
public class UnitSpriteServiceTests
{
    private readonly IUnitCachingService _unitCachingService = Substitute.For<IUnitCachingService>();
    private readonly UnitSpriteService _sut;

    public UnitSpriteServiceTests()
    {
        _sut = new UnitSpriteService(_unitCachingService, NullLogger<UnitSpriteService>.Instance);
    }

    [Fact]
    public async Task GetSpriteSet_ReturnsNull_WhenTheAnimationLookupThrows()
    {
        _unitCachingService.GetUnitAnimation(Arg.Any<string>())
            .Returns<Task<UnitAnimationData?>>(_ => throw new InvalidOperationException("Package cache failed"));

        var result = await _sut.GetSpriteSet("AS7-D");

        result.ShouldBeNull();
    }

    [Fact]
    public async Task GetSpriteSet_DoesNotCacheTheFailure()
    {
        _unitCachingService.GetUnitAnimation(Arg.Any<string>())
            .Returns<Task<UnitAnimationData?>>(_ => throw new InvalidOperationException("Package cache failed"));

        await _sut.GetSpriteSet("AS7-D");
        await _sut.GetSpriteSet("AS7-D");

        await _unitCachingService.Received(2).GetUnitAnimation("AS7-D");
    }

    [Fact]
    public async Task GetSpriteSet_ReturnsNull_WhenTheUnitHasNoSpritePackage()
    {
        _unitCachingService.GetUnitAnimation("AS7-D")
            .Returns(Task.FromResult<UnitAnimationData?>(null));

        var result = await _sut.GetSpriteSet("AS7-D");

        result.ShouldBeNull();
    }

    [Fact]
    public Task GetMaskedSpriteSet_KeepsStandingVisuals_WhenOnlyProneMasksArePresent() => DispatchAsync(async () =>
    {
        const string model = "AS7-D";
        var png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
        _unitCachingService.GetUnitAnimation(model).Returns(Task.FromResult<UnitAnimationData?>(
            new UnitAnimationData(png, new UnitSpriteSheet
            {
                CellWidth = 1,
                CellHeight = 1,
                Animations = new Dictionary<string, UnitSpriteAnimation>
                {
                    ["Walk"] = new() { Row = 0, Frames = 1, Loop = true, Fps = 1, DistancePerCycle = 1 }
                }
            })));
        var palette = new Dictionary<string, int>
        {
            ["LeftArm"] = 1,
            ["RightArm"] = 2,
            ["LeftLeg"] = 3,
            ["RightLeg"] = 4
        };
        _unitCachingService.GetUnitPartMasks(model).Returns(Task.FromResult<UnitPartMaskData?>(null));
        _unitCachingService.GetUnitPronePartMasks(model).Returns(Task.FromResult<UnitPartMaskData?>(
            new UnitPartMaskData(png, new UnitPartMaskSheet
            {
                CellWidth = 1,
                CellHeight = 1,
                Static = new UnitPartMaskCell { Width = 1, Height = 1 }
            }, palette)));
        _unitCachingService.GetUnitImage(model).Returns(Task.FromResult<byte[]?>(png));
        _unitCachingService.GetUnitProneImage(model).Returns(Task.FromResult<byte[]?>(png));

        var pristine = await _sut.GetSpriteSet(model);
        var masked = _sut.GetMaskedSpriteSet(model, 1, [1]);

        pristine.ShouldNotBeNull();
        pristine.MaskPalette.ShouldBeSameAs(palette);
        masked.ShouldNotBeNull();
        masked.Atlas.ShouldBeSameAs(pristine.Atlas);
        masked.StaticImage.ShouldBeSameAs(pristine.StaticImage);
        masked.Clips.Count.ShouldBe(1);
        masked.ProneImage.ShouldNotBeNull();
        masked.ProneImage.ShouldNotBeSameAs(pristine.ProneImage);
        masked.MaskPalette.ShouldBeSameAs(palette);
    });

    private static Task DispatchAsync(Func<Task> action) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(UnitSpriteServiceTests).Assembly)
            .Dispatch(async () =>
            {
                await action();
                return true;
            }, CancellationToken.None);
}
