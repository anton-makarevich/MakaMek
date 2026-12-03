using Sanet.MakaMek.Avalonia;
using Shouldly;

namespace MakaMek.Avalonia.Tests;

public class ViewLayoutSelectorTests
{
    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1920)]
    [InlineData(true, 0)]
    [InlineData(true, 1920)]
    public void Native_Mobile_Always_Uses_Narrow_Layout(bool isBrowser, double viewportWidth)
    {
        new ViewLayoutSelector(true, isBrowser, viewportWidth).UseNarrowLayout.ShouldBeTrue();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(375)]
    [InlineData(799)]
    [InlineData(799.9)]
    public void Browser_Viewport_Below_Breakpoint_Uses_Narrow_Layout(double viewportWidth)
    {
        new ViewLayoutSelector(false, true, viewportWidth).UseNarrowLayout.ShouldBeTrue();
    }

    [Theory]
    [InlineData(800)]
    [InlineData(1024)]
    [InlineData(1920)]
    public void Browser_Viewport_At_Or_Above_Breakpoint_Uses_Wide_Layout(double viewportWidth)
    {
        new ViewLayoutSelector(false, true, viewportWidth).UseNarrowLayout.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Browser_Without_A_Valid_Viewport_Uses_Wide_Layout(double viewportWidth)
    {
        new ViewLayoutSelector(false, true, viewportWidth).UseNarrowLayout.ShouldBeFalse();
    }

    [Fact]
    public void Non_Mobile_Non_Browser_Platform_Uses_Wide_Layout()
    {
        new ViewLayoutSelector(false, false, 375).UseNarrowLayout.ShouldBeFalse();
    }

    [Fact]
    public void Breakpoint_Matches_The_Wide_Views_Container_Queries()
    {
        ViewLayoutSelector.NarrowViewportBreakpoint.ShouldBe(800);
    }
}
