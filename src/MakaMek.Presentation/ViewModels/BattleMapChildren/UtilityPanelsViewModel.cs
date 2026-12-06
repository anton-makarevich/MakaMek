using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.Presentation.ViewModels.BattleMapChildren;

/// <summary>
/// The utility panels that slide over the battle map. Only one may be open at a time: opening a
/// panel closes the other two.
/// </summary>
public class UtilityPanelsViewModel : BaseViewModel
{
    public bool IsCommandLogExpanded
    {
        get;
        set => SetProperty(ref field, value);
    }

    public bool IsRecordSheetExpanded
    {
        get;
        set
        {
            if (value && !field)
            {
                IsCommandLogExpanded = false;
                IsMapSettingsPanelVisible = false;
            }

            SetProperty(ref field, value);
        }
    }

    public bool IsMapSettingsPanelVisible
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>
    /// Opens or closes the command log while keeping other utility panels exclusive.
    /// </summary>
    public void ToggleCommandLog()
    {
        var shouldExpand = !IsCommandLogExpanded;
        if (shouldExpand)
        {
            IsRecordSheetExpanded = false;
            IsMapSettingsPanelVisible = false;
        }

        IsCommandLogExpanded = shouldExpand;
    }

    public void ToggleRecordSheet()
    {
        IsRecordSheetExpanded = !IsRecordSheetExpanded;
    }

    /// <summary>
    /// Opens or closes map settings while keeping other utility panels exclusive.
    /// </summary>
    public void ToggleMapSettings()
    {
        var shouldShow = !IsMapSettingsPanelVisible;
        if (shouldShow)
        {
            IsRecordSheetExpanded = false;
            IsCommandLogExpanded = false;
        }

        IsMapSettingsPanelVisible = shouldShow;
    }
}
