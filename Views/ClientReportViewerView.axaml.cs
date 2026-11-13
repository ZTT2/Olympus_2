using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class ClientReportViewerView : UserControl
{
    public ClientReportViewerView()
    {
        InitializeComponent();
        // As on the Equipment Manager: on the site picker a click on a site row opens the site (Enter and a double-click
        // do too, through ListShortcuts.OpenCommand). A click on a state or facility row only selects or expands it.
        SiteDataGrid.AddHandler(TappedEvent, OnSiteRowTapped);
    }

    private void OnSiteRowTapped(object? sender, TappedEventArgs e)
    {
        if (!ListShortcuts.IsOnRow(e.Source as Visual, SiteDataGrid)) return;   // not a header or the expander
        if (DataContext is ClientReportViewerViewModel { FacilitySelected: true } vm && vm.OpenSelectedSiteCommand.CanExecute(null))
            vm.OpenSelectedSiteCommand.Execute(null);
    }
}
