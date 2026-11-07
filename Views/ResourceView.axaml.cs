using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class ResourceView : UserControl
{
    public ResourceView()
    {
        InitializeComponent();
    }

    // Double-clicking a resource row opens it in the viewer (a double-click on a column header doesn't).
    private void OnResourceDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Control { DataContext: ModalityResourcesViewModel tab } || !IsOnRow(e.Source as Visual)) return;
        if (tab.ViewCommand.CanExecute(null) && tab.CanView) tab.ViewCommand.Execute(null);
    }

    private static bool IsOnRow(Visual? visual)
    {
        for (var v = visual; v is not null; v = v.GetVisualParent())
        {
            var name = v.GetType().Name;
            if (name.Contains("ColumnHeader")) return false;
            if (name == "TreeDataGridRow") return true;
        }

        return false;
    }
}
