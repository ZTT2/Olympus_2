using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class UnitTestingPanel : UserControl
{
    public UnitTestingPanel()
    {
        InitializeComponent();
    }

    /// <summary>Double-clicking a test opens it.</summary>
    private void OnSessionDoubleTapped(object? sender, TappedEventArgs e) => OpenFromTap(e.Source as Visual);

    /// <summary>
    /// Opens the selected test for a double-click on <paramref name="source"/>. A double-click on a column header or on the empty
    /// area under the rows is not a click on a test, so it opens nothing. True when the open command was run.
    /// </summary>
    internal bool OpenFromTap(Visual? source)
    {
        if (!ListShortcuts.IsOnRow(source, this)) return false;
        if (DataContext is not UnitTestingViewModel { HasSelectedSession: true } vm || !vm.OpenTestCommand.CanExecute(null)) return false;
        vm.OpenRowCommand.Execute(null);   // a client account views the report (CRV-07); staff open the test
        return true;
    }
}
