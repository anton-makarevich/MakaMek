using Avalonia.Controls;
using Sanet.MVVM.Core.Views;

namespace Sanet.MakaMek.Avalonia.Views;

public partial class ColorPickerView : UserControl, IBaseView
{
    public ColorPickerView()
    {
        InitializeComponent();
    }

    public object? ViewModel
    {
        get => DataContext;
        set => DataContext = value;
    }
}
