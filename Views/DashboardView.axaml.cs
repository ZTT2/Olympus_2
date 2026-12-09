using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class DashboardView : UserControl
{
    public DashboardView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, handledEventsToo: false);
    }

    /// <summary>F5 reads the page again (DSH-01, DSH-19); tiles, rows and marks are buttons, so Tab and Enter reach and open them.</summary>
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.F5 || e.KeyModifiers != KeyModifiers.None || DataContext is not DashboardViewModel dashboard) return;
        dashboard.RefreshCommand.Execute(null);
        e.Handled = true;
    }
}
