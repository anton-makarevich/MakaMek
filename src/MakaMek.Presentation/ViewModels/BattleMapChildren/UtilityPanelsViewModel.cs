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
        set
        {
            if (value && !field)
            {
                IsRecordSheetExpanded = false;
                IsMapSettingsPanelVisible = false;
            }

            SetProperty(ref field, value);
        }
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
        set
        {
            if (value && !field)
            {
                IsRecordSheetExpanded = false;
                IsCommandLogExpanded = false;
            }

            SetProperty(ref field, value);
        }
    }

    public void ToggleCommandLog()
    {
        IsCommandLogExpanded = !IsCommandLogExpanded;
    }

    public void ToggleRecordSheet()
    {
        IsRecordSheetExpanded = !IsRecordSheetExpanded;
    }

    public void ToggleMapSettings()
    {
        IsMapSettingsPanelVisible = !IsMapSettingsPanelVisible;
    }
}
