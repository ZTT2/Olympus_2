using System;
using Avalonia.Controls;
using Avalonia.Threading;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class DashboardView : UserControl
{
    public DashboardView()
    {
        InitializeComponent();
    }

    /// <summary>
    /// The "Go to chart" dropdown is an action, not a second title: a pick opens that chart, then the dropdown goes back
    /// to its placeholder (after its own selection change has finished).
    /// </summary>
    private void OnGoToChartPicked(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox { SelectedIndex: >= 0 } dropdown || DataContext is not DashboardViewModel dashboard) return;
        dashboard.Charts.GoToCommand.Execute(dropdown.SelectedIndex);
        Dispatcher.UIThread.Post(() => dropdown.SelectedIndex = -1);
    }
}
