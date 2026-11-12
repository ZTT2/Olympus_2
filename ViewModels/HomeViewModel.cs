using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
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

    /// <summary>The test-suite upgrade banner (failure, postponed or fallback).</summary>
    public SuiteSeedBannerViewModel SeedBanner { get; } = new();

    public HomeViewModel(PageFactory pageFactory)
    {
        _pageFactory = pageFactory;
        PageGroups = new[] { PhysicsTesting, RadiationSafety, PhysicsTools };
        ShowStartPage();
    }

    // ------------------------------------------------------------------ sidebar page groups

    public SidebarPageGroup PhysicsTesting { get; } = new("Physics Testing", LucideIconKind.FlaskConical,
        ApplicationPageNames.EquipmentManager, ApplicationPageNames.QualityControl,
        ApplicationPageNames.FollowUps, ApplicationPageNames.TestEquipment);

    public SidebarPageGroup RadiationSafety { get; } = new("Radiation Safety", LucideIconKind.Radiation,
        ApplicationPageNames.Shielding, ApplicationPageNames.Dosimetry);

    public SidebarPageGroup PhysicsTools { get; } = new("Physics Tools", LucideIconKind.Toolbox,
        ApplicationPageNames.DicomViewer, ApplicationPageNames.Resource,
        ApplicationPageNames.TestSuites, ApplicationPageNames.ReportTemplates);

    /// <summary>The page groups in sidebar order.</summary>
    public IReadOnlyList<SidebarPageGroup> PageGroups { get; }

    /// <summary>The page in <see cref="CurrentView"/> (null before the first page opens).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentRoute))]
    private ApplicationPageNames? _currentPageName;

    /// <summary>
    /// The sidebar's current route: each sidebar item's <c>Route</c> is its page name, and ShadUI highlights the
    /// item whose route matches.
    /// </summary>
    public string CurrentRoute => CurrentPageName?.ToString() ?? string.Empty;

    /// <summary>Shows a page and opens the page group that holds it. Callers check access first.</summary>
    private void Open(ApplicationPageNames page, string title)
    {
        ViewTitleName = title;
        using (Services.LogService.Time($"Open page {page}"))
            CurrentView = _pageFactory.GetPageViewModel(page);
        CurrentPageName = page;
        foreach (var group in PageGroups) group.ShowCurrentPage(page);
    }

    /// <summary>
    /// Physicist applications (Dashboard and the pages in the Physics Testing, Radiation Safety and Physics Tools
    /// groups) are for administrators and physicists. The sidebar hides them from clients, and each command checks
    /// again so they can't be opened any other way.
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
        Open(ApplicationPageNames.ClientReportViewer, "Client Report Viewer");
    }

    [RelayCommand]
    private void GoToDashboard()
    {
        if (!CanOpenPhysicistApplications) return;
        Open(ApplicationPageNames.Dashboard, "Dashboard");
    }

    [RelayCommand]
    public void GoToEquipmentManager()
    {
        if (!CanOpenPhysicistApplications) return;
        Open(ApplicationPageNames.EquipmentManager, "Equipment Manager");
    }
    [RelayCommand]
    private void GoToShielding()
    {
        if (!CanOpenPhysicistApplications) return;
        Open(ApplicationPageNames.Shielding, "Shielding");
    }

    [RelayCommand]
    private void GoToTestEquipment()
    {
        if (!CanOpenPhysicistApplications) return;
        Open(ApplicationPageNames.TestEquipment, "Test Equipment");
    }

    [RelayCommand]
    private void GoToQualityControl()
    {
        if (!CanOpenPhysicistApplications) return;
        Open(ApplicationPageNames.QualityControl, "QC");
    }

    [RelayCommand]
    private void GoToDosimetry()
    {
        if (!CanOpenPhysicistApplications) return;
        Open(ApplicationPageNames.Dosimetry, "Dosimetry");
    }

    [RelayCommand]
    private void GoToDicomViewer()
    {
        if (!CanOpenPhysicistApplications) return;
        Open(ApplicationPageNames.DicomViewer, "DICOM Viewer");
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
        Open(ApplicationPageNames.FollowUps, "Follow-ups");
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
    public void RefreshSearchIndex() =>
        _ = Loading.Run("the search index", GlobalSearch.BuildIndex, index => _searchIndex = index);

    partial void OnSearchTextChanged(string? value)
    {
        SearchResults.Clear();
        if (!string.IsNullOrWhiteSpace(value))
        {
            if (_searchIndex is null && !Loading.HasError) RefreshSearchIndex();
            // A failed index load leaves no index: the search finds nothing until the next focus or Retry
            // (typing does not re-run the failed build).
            if (_searchIndex is not null)
                foreach (var hit in GlobalSearch.Find(_searchIndex, value, 12)) SearchResults.Add(hit);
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
        Open(ApplicationPageNames.Resource, "Resources");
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
        Open(ApplicationPageNames.Admin, "Administration");
    }

    /// <summary>Opens the Test Suites page (administrators only, like <see cref="CanOpenAdmin"/>).</summary>
    [RelayCommand]
    private void GoToTestSuites()
    {
        if (!CanOpenAdmin) return;
        Open(ApplicationPageNames.TestSuites, "Test Suites");
    }

    /// <summary>Opens the Report Templates page (administrators only, like <see cref="CanOpenAdmin"/>).</summary>
    [RelayCommand]
    private void GoToReportTemplates()
    {
        if (!CanOpenAdmin) return;
        Open(ApplicationPageNames.ReportTemplates, "Report Templates");
    }

    [RelayCommand]
    private void GoToSettings()
    {
        Open(ApplicationPageNames.Settings, "Settings");
    }
}
