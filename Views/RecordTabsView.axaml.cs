using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The strip of record tabs below the header (Q32).</summary>
public partial class RecordTabsView : UserControl
{
    public RecordTabsView() => InitializeComponent();

    /// <summary>The middle button closes the tab, as in a browser.</summary>
    private void OnTabPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Middle) return;
        if (sender is not Control { DataContext: RecordTab tab } || DataContext is not RecordTabsViewModel tabs) return;
        tabs.CloseCommand.Execute(tab);
        e.Handled = true;
    }
}
