using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class ShieldingView : UserControl
{
    public ShieldingView()
    {
        InitializeComponent();
        // On the site picker a click on a site row opens the site (Enter and a double-click do too, through
        // ListShortcuts.OpenCommand). A click on a state or facility row only selects or expands it.
        SiteDataGrid.AddHandler(TappedEvent, OnSiteRowTapped);
    }

    private void OnSiteRowTapped(object? sender, TappedEventArgs e)
    {
        if (!ListShortcuts.IsOnRow(e.Source as Visual, SiteDataGrid)) return;   // not a header or the expander
        if (DataContext is ShieldingViewModel { FacilitySelected: true } vm && vm.OpenSelectedSiteCommand.CanExecute(null))
            vm.OpenSelectedSiteCommand.Execute(null);
    }
}
