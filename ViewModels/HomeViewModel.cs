using System;
using System.Collections.ObjectModel;
using System.Linq;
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
    private void GoToQualityControl()
    {
        if (!CanOpenPhysicistApplications) return;
        ViewTitleName = "Daily QC";
        CurrentView = _pageFactory.GetPageViewModel(ApplicationPageNames.QualityControl);
    }

    [RelayCommand]
    private void GoToDosimetry()
    {
        if (!CanOpenPhysicistApplications) return;
        ViewTitleName = "Dosimetry";
        CurrentView = _pageFactory.GetPageViewModel(ApplicationPageNames.Dosimetry);
    }

    [RelayCommand]
    private void GoToDicomViewer()
    {
        if (!CanOpenPhysicistApplications) return;
        ViewTitleName = "DICOM Viewer";
        CurrentView = _pageFactory.GetPageViewModel(ApplicationPageNames.DicomViewer);
    }

    /// <summary>Pages that hold resources (the DICOM Viewer's decoded frames and temporary files) release them when left.</summary>
    partial void OnCurrentViewChanged(PageViewModel? oldValue, PageViewModel newValue)
    {
        if (!ReferenceEquals(oldValue, newValue) && oldValue is IDisposable disposable) disposable.Dispose();
    }

    [RelayCommand]
    private void GoToFollowUps()
    {
        if (!CanOpenPhysicistApplications) return;
        ViewTitleName = "Follow-ups";
        CurrentView = _pageFactory.GetPageViewModel(ApplicationPageNames.FollowUps);
    }

    // ------------------------------------------------------------------ search (Ctrl+K)

    private SearchIndex? _searchIndex;

    /// <summary>What has been typed in the search box at the top of every page.</summary>
    [ObservableProperty] private string? _searchText;

    public ObservableCollection<SearchHit> SearchResults { get; } = new();

    [ObservableProperty] private SearchHit? _selectedHit;

    [ObservableProperty] private bool _isSearchOpen;

    public bool HasNoSearchResults => !string.IsNullOrWhiteSpace(SearchText) && SearchResults.Count == 0;

    /// <summary>Re-reads what can be searched (called when the box gets focus, so new units and tests are found).</summary>
    public void RefreshSearchIndex()
    {
        try
        {
            _searchIndex = GlobalSearch.BuildIndex();
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not prepare the search: {e.Message}");
            _searchIndex = new SearchIndex();
        }
    }

    partial void OnSearchTextChanged(string? value)
    {
        SearchResults.Clear();
        if (!string.IsNullOrWhiteSpace(value))
        {
            if (_searchIndex is null) RefreshSearchIndex();
            foreach (var hit in GlobalSearch.Find(_searchIndex!, value, 12)) SearchResults.Add(hit);
        }

        SelectedHit = SearchResults.FirstOrDefault();
        IsSearchOpen = !string.IsNullOrWhiteSpace(value);
        OnPropertyChanged(nameof(HasNoSearchResults));
    }

    /// <summary>Moves the highlighted result (arrow keys).</summary>
    public void MoveSearchSelection(int step)
    {
        if (SearchResults.Count == 0) return;
        var index = SelectedHit is null ? -1 : SearchResults.IndexOf(SelectedHit);
        SelectedHit = SearchResults[Math.Clamp(index + step, 0, SearchResults.Count - 1)];
    }

    /// <summary>Opens a result: its site (and unit) on the Equipment Manager, or on the Client Report Viewer for clients.</summary>
    [RelayCommand]
    public void OpenSearchHit(SearchHit? hit)
    {
        hit ??= SelectedHit;
        if (hit is null) return;
        if (CanOpenPhysicistApplications) GoToEquipmentManager();
        else GoToClientReportViewer();
        if (CurrentView is EquipmentManagerViewModel page)
            page.Reveal(hit.SiteId, hit.UnitId, hit.Kind == SearchHit.Test ? 1 : null);
        CloseSearch();
    }

    public void CloseSearch()
    {
        IsSearchOpen = false;
        SearchText = string.Empty;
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
