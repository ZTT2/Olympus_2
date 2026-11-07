using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class DosimetryView : UserControl
{
    public DosimetryView()
    {
        InitializeComponent();
    }

    private void OnRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is DosimetryViewModel { HasSelected: true } vm && vm.EditCommand.CanExecute(null)) vm.EditCommand.Execute(null);
    }
}
