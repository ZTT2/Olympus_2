using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

public partial class HomeViewModel : PageViewModel
{
    
    // Assigned by ShowStartPage() in the constructor.
    [ObservableProperty] private PageViewModel _currentView = null!;

    private readonly PageFactory _pageFactory;
    [ObservableProperty] private string _viewTitleName = string.Empty;

    public HomeViewModel(PageFactory pageFactory)
    {
        _pageFactory = pageFactory;
        ShowStartPage();
    }

    /// <summary>
    /// Physicist applications (Dashboard, Equipment Manager, Shielding, Resources) are for administrators and
    /// physicists. The sidebar hides them from clients, and each command checks again so they can't be
    /// opened any other way.
    /// </summary>
    public static bool CanOpenPhysicistApplications =>
        GlobalConfig.currentUser?.CanUsePhysicistApplications == true;

    /// <summary>Where each sign-in starts: the Dashboard, or for clients the Client Report Viewer.</summary>
    public void ShowStartPage()
    {
        if (CanOpenPhysicistApplications) GoToDashboard();
        else if (GlobalConfig.currentUser is not null) GoToClientReportViewer();
        else GoToSettings();
    }

    /// <summary>
    /// Read-only view of sites, units, shielding designs and reports. Clients see only the sites assigned
    /// to them; everyone else sees every site.
    /// </summary>
    [RelayCommand]
    private void GoToClientReportViewer()
    {
        if (GlobalConfig.currentUser is null) return;
        ViewTitleName = "Client Report Viewer";
        CurrentView = _pageFactory.GetPageViewModel(ApplicationPageNames.ClientReportViewer);
    }

    [RelayCommand]
    private void GoToDashboard()
    {
        if (!CanOpenPhysicistApplications) return;
        ViewTitleName = "Dashboard";
        CurrentView = _pageFactory.GetPageViewModel(ApplicationPageNames.Dashboard);
    }

    [RelayCommand]
    public void GoToEquipmentManager()
    {
        if (!CanOpenPhysicistApplications) return;
        ViewTitleName = "Equipment Manager";
        CurrentView = _pageFactory.GetPageViewModel(ApplicationPageNames.EquipmentManager);
    }
    [RelayCommand]
    private void GoToShielding()
    {
        if (!CanOpenPhysicistApplications) return;
        ViewTitleName = "Shielding";
        CurrentView = _pageFactory.GetPageViewModel(ApplicationPageNames.Shielding);
    }

    [RelayCommand]
    private void GoToTestEquipment()
    {
        if (!CanOpenPhysicistApplications) return;
        ViewTitleName = "Test Equipment";
        CurrentView = _pageFactory.GetPageViewModel(ApplicationPageNames.TestEquipment);
    }

    [RelayCommand]
    private void GoToResources()
    {
        if (!CanOpenPhysicistApplications) return;
        ViewTitleName = "Resources";
        CurrentView = _pageFactory.GetPageViewModel(ApplicationPageNames.Resource);
    }

    /// <summary>
    /// The Admin page is only for access level 0. The sidebar hides its button for everyone else,
    /// and this check stops it opening any other way.
    /// </summary>
    public static bool CanOpenAdmin => GlobalConfig.currentUser?.IsAdministrator == true;

    [RelayCommand]
    private void GoToAdmin()
    {
        if (!CanOpenAdmin) return;
        ViewTitleName = "Administration";
        CurrentView = _pageFactory.GetPageViewModel(ApplicationPageNames.Admin);
    }

    [RelayCommand]
    private void GoToSettings()
    {
        ViewTitleName = "Settings";
        CurrentView = _pageFactory.GetPageViewModel(ApplicationPageNames.Settings);
    }
}
