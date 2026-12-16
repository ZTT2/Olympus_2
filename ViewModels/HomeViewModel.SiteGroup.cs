using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

public partial class HomeViewModel
{
    /// <summary>Opens a page for a Dashboard number; with a list view (the site group) the page's list shows what the number counts.</summary>
    private void OpenCrossSiteList(IRelayCommand open, DashboardDestination destination)
    {
        open.Execute(null);
        if (destination.LensView is { } view && CurrentPageName == destination.Page) DashboardLists.Show(CurrentView, view);   // not when the page refused to open
    }
}
