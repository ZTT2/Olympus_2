using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

public partial class HomeViewModel : PageViewModel
{
    
    [ObservableProperty] private PageViewModel _currentView;

    private readonly PageFactory _pageFactory;
    [ObservableProperty] private string _viewTitleName;

    public HomeViewModel(PageFactory pageFactory)
    {
        _pageFactory = pageFactory;
        GoToDashboard();
    }

    [RelayCommand]
    private void GoToDashboard()
    {
        ViewTitleName = "Dashboard";
        CurrentView = _pageFactory.GetPageViewModel(ApplicationPageNames.Dashboard);
    }

    [RelayCommand]
    public void GoToEquipmentManager()
    {
        ViewTitleName = "Equipment Manager";
        CurrentView = _pageFactory.GetPageViewModel(ApplicationPageNames.EquipmentManager);
    }
    [RelayCommand]
    private void GoToResources()
    {
        ViewTitleName = "Resources";
        CurrentView = _pageFactory.GetPageViewModel(ApplicationPageNames.Resource);
    }
    
}