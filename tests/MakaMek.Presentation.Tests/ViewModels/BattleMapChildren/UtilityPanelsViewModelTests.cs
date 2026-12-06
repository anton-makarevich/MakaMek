using Sanet.MakaMek.Presentation.ViewModels.BattleMapChildren;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.BattleMapChildren;

public class UtilityPanelsViewModelTests
{
    private readonly UtilityPanelsViewModel _sut = new();

    [Fact]
    public void AllPanels_AreClosedByDefault()
    {
        _sut.IsCommandLogExpanded.ShouldBeFalse();
        _sut.IsRecordSheetExpanded.ShouldBeFalse();
        _sut.IsMapSettingsPanelVisible.ShouldBeFalse();
    }

    [Fact]
    public void ToggleCommandLog_OpensAndClosesThePanel()
    {
        _sut.ToggleCommandLog();
        _sut.IsCommandLogExpanded.ShouldBeTrue();

        _sut.ToggleCommandLog();
        _sut.IsCommandLogExpanded.ShouldBeFalse();
    }

    [Fact]
    public void ToggleMapSettings_OpensAndClosesThePanel()
    {
        _sut.ToggleMapSettings();
        _sut.IsMapSettingsPanelVisible.ShouldBeTrue();

        _sut.ToggleMapSettings();
        _sut.IsMapSettingsPanelVisible.ShouldBeFalse();
    }

    [Fact]
    public void ToggleRecordSheet_OpensAndClosesThePanel()
    {
        _sut.ToggleRecordSheet();
        _sut.IsRecordSheetExpanded.ShouldBeTrue();

        _sut.ToggleRecordSheet();
        _sut.IsRecordSheetExpanded.ShouldBeFalse();
    }

    [Fact]
    public void OpeningCommandLog_ClosesMapSettingsAndRecordSheet()
    {
        _sut.IsMapSettingsPanelVisible = true;
        _sut.IsRecordSheetExpanded = true;

        _sut.ToggleCommandLog();

        _sut.IsCommandLogExpanded.ShouldBeTrue();
        _sut.IsMapSettingsPanelVisible.ShouldBeFalse();
        _sut.IsRecordSheetExpanded.ShouldBeFalse();
    }

    [Fact]
    public void OpeningMapSettings_ClosesCommandLogAndRecordSheet()
    {
        _sut.IsCommandLogExpanded = true;
        _sut.IsRecordSheetExpanded = true;

        _sut.ToggleMapSettings();

        _sut.IsMapSettingsPanelVisible.ShouldBeTrue();
        _sut.IsCommandLogExpanded.ShouldBeFalse();
        _sut.IsRecordSheetExpanded.ShouldBeFalse();
    }

    [Fact]
    public void OpeningRecordSheet_ClosesTheUtilityPanels()
    {
        _sut.IsCommandLogExpanded = true;
        _sut.IsMapSettingsPanelVisible = true;

        _sut.IsRecordSheetExpanded = true;

        _sut.IsRecordSheetExpanded.ShouldBeTrue();
        _sut.IsCommandLogExpanded.ShouldBeFalse();
        _sut.IsMapSettingsPanelVisible.ShouldBeFalse();
    }

    [Fact]
    public void SettingCommandLogExpanded_ClosesOtherPanels()
    {
        _sut.IsMapSettingsPanelVisible = true;
        _sut.IsRecordSheetExpanded = true;

        _sut.IsCommandLogExpanded = true;

        _sut.IsCommandLogExpanded.ShouldBeTrue();
        _sut.IsMapSettingsPanelVisible.ShouldBeFalse();
        _sut.IsRecordSheetExpanded.ShouldBeFalse();
    }

    [Fact]
    public void SettingMapSettingsPanelVisible_ClosesOtherPanels()
    {
        _sut.IsCommandLogExpanded = true;
        _sut.IsRecordSheetExpanded = true;

        _sut.IsMapSettingsPanelVisible = true;

        _sut.IsMapSettingsPanelVisible.ShouldBeTrue();
        _sut.IsCommandLogExpanded.ShouldBeFalse();
        _sut.IsRecordSheetExpanded.ShouldBeFalse();
    }

    [Fact]
    public void ToggleCommandLog_RaisesAPropertyChange()
    {
        var changed = new List<string?>();
        _sut.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        _sut.ToggleCommandLog();

        changed.ShouldContain(nameof(UtilityPanelsViewModel.IsCommandLogExpanded));
    }

    [Fact]
    public void ToggleMapSettings_RaisesAPropertyChange()
    {
        var changed = new List<string?>();
        _sut.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        _sut.ToggleMapSettings();

        changed.ShouldContain(nameof(UtilityPanelsViewModel.IsMapSettingsPanelVisible));
    }

    [Fact]
    public void ToggleRecordSheet_RaisesAPropertyChange()
    {
        var changed = new List<string?>();
        _sut.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        _sut.ToggleRecordSheet();

        changed.ShouldContain(nameof(UtilityPanelsViewModel.IsRecordSheetExpanded));
    }
}
