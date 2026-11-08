using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class UnitImagesPanel : UserControl
{
    public UnitImagesPanel()
    {
        InitializeComponent();
    }

    private void OnRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is UnitImagesViewModel { HasSelected: true } vm) vm.OpenCommand.Execute(null);
    }
}
