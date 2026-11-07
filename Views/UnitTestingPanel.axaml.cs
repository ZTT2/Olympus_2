using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class UnitTestingPanel : UserControl
{
    public UnitTestingPanel()
    {
        InitializeComponent();
    }

    /// <summary>Double-clicking a test opens it.</summary>
    private void OnSessionDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is UnitTestingViewModel { HasSelectedSession: true } vm && vm.OpenTestCommand.CanExecute(null))
            vm.OpenTestCommand.Execute(null);
    }
}
