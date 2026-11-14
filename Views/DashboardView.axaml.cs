using System;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class DashboardView : UserControl
{
    private DashboardViewModel? _dashboard;

    public DashboardView()
    {
        InitializeComponent();
    }

    /// <summary>Listens to the page's "open this page" requests (Start test and Open on the worklist).</summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_dashboard is not null) _dashboard.OpenRequested -= OnOpenRequested;
        _dashboard = DataContext as DashboardViewModel;
        if (_dashboard is not null) _dashboard.OpenRequested += OnOpenRequested;
    }

    /// <summary>
    /// Passes a worklist row's destination to the shell, the way a search result is opened
    /// (<see cref="HomeViewModel.OpenSearchHit"/>): the shell's own page commands check access, then the Equipment Manager
    /// reveals the unit on its Test Results tab. Outside the shell (a plain window in tests) nothing happens.
    /// </summary>
    private void OnOpenRequested(DashboardDestination destination)
    {
        if (this.FindAncestorOfType<HomeView>()?.DataContext is not HomeViewModel home) return;
        switch (destination.Page)
        {
            case ApplicationPageNames.EquipmentManager:
                home.GoToEquipmentManager();
                if (home.CurrentView is EquipmentManagerViewModel equipment)
                    equipment.Reveal(destination.SiteId, destination.UnitId, destination.UnitTab);
                break;
            case ApplicationPageNames.TestEquipment:
                home.GoToTestEquipmentCommand.Execute(null);
                break;
            case ApplicationPageNames.FollowUps:
                home.GoToFollowUpsCommand.Execute(null);
                break;
        }
    }

    /// <summary>
    /// The "Go to chart" dropdown is an action, not a second title: a pick opens that chart, then the dropdown goes back
    /// to its placeholder (after its own selection change has finished).
    /// </summary>
    private void OnGoToChartPicked(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox { SelectedIndex: >= 0 } dropdown || DataContext is not DashboardViewModel dashboard) return;
        dashboard.GoToChartCommand.Execute(dropdown.SelectedIndex);
        Dispatcher.UIThread.Post(() => dropdown.SelectedIndex = -1);
    }
}
