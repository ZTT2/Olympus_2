using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;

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
        ApplyAccountPreferences();
        Jobs =new Simulation.JobsIndicatorViewModel(() => (CurrentView as Simulation.SimulationViewModel)?.OpenStudy?.StudyUid);
        Services.Simulation.SimulationNavigator.OpenHandler = OpenSimulationStudy;
        Services.SiteWorkspaceNavigator.OpenHandler = OpenSiteWorkspace;
        Services.BoardsNavigator.OpenHandler = OpenBoards;
        Services.SimMedNavigator.OpenHandler = OpenSimMedScenario;
        Services.CbtNavigator.OpenHandler = OpenCbtSection;
        Services.SimPhysicsNavigator.OpenHandler = OpenSimPhysicsCase;
        NotificationCentre = CreateNotificationCentre();
        WireShellHeader();
        if (!CanOpenPhysicistApplications)
        {
            IsPhysicsToolsExpanded = true;
            IsEducationExpanded = true;
        }
        ShowStartPage();
    }

    /// <summary>The top bar's simulation jobs indicator and its flyout (on every page while an acquisition exists).</summary>
    public Simulation.JobsIndicatorViewModel Jobs { get; }

    /// <summary>The sidebar's sync status indicator and its flyout (while the signed-in account syncs here; 3b W4).</summary>
    public SyncStatusViewModel SyncStatus { get; } = new();

    /// <summary>The header clock: today's date and the time, at the end of the header's status cluster.</summary>
    public HeaderClockViewModel Clock { get; } = new();

    /// <summary>
    /// Open on a job's flyout row or its completion toast: the Simulation page with the study on screen (the page is kept when it is
    /// already shown). A study that no longer exists says so.
    /// </summary>
    internal void OpenSimulationStudy(string studyUid)
    {
        if (!CanOpenEducationApplications) return;
        if (Models.Simulation.SimulationManager.GetByUid(studyUid) is not { } study)
        {
            Services.UserNotices.Warn("Open", Models.Simulation.SimulationManager.NotFoundMessage);
            return;
        }
        // On another page the study opens once the Simulation page does, also when the leave guard runs the page change later.
        if (CurrentView is Simulation.SimulationViewModel shown) shown.Open(study.Id);
        else OpenSimulation(page => page.Open(study.Id));
    }

    /// <summary>The page in <see cref="CurrentView"/> (null before the first page opens).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentRoute), nameof(CanPopOut), nameof(ShowSidebarSiteSwitcher))]
    private ApplicationPageNames? _currentPageName;

    /// <summary>Whether the collapsible Physics tools sidebar section is open.</summary>
    [ObservableProperty] private bool _isPhysicsToolsExpanded;

    /// <summary>Whether the collapsible Education and training sidebar section is open.</summary>
    [ObservableProperty] private bool _isEducationExpanded;

    /// <summary>Hide the duplicate site switcher while already inside the Site Workspace (where the full tree is right beside it).</summary>
    public bool ShowSidebarSiteSwitcher => CurrentPageName != ApplicationPageNames.SiteWorkspace;

    partial void OnCurrentPageNameChanged(ApplicationPageNames? value)
    {
        if (value is ApplicationPageNames.DicomViewer or ApplicationPageNames.Resource
            or ApplicationPageNames.TestSuites or ApplicationPageNames.ReportTemplates)
            IsPhysicsToolsExpanded = true;
        else if (value is ApplicationPageNames.Simulation or ApplicationPageNames.SimPhysics
            or ApplicationPageNames.SimMed or ApplicationPageNames.Cbt or ApplicationPageNames.Logbook)
            IsEducationExpanded = true;
    }

    /// <summary>
    /// The sidebar's current route: each sidebar item's <c>Route</c> is its page name, and ShadUI highlights the
    /// item whose route matches.
    /// </summary>
    public string CurrentRoute => CurrentPageName?.ToString() ?? string.Empty;

    /// <summary>True while a page change the user confirmed is being carried out (the page is not asked again).</summary>
    private bool _leaveConfirmed;

    /// <summary>
    /// Asks the current page whether it can be left (see <see cref="IPageLeaveGuard"/>): a page with unsaved work
    /// asks the user first. False means "not now": the page keeps <paramref name="retry"/> and runs it if the user
    /// chooses to save or discard, so the navigation they asked for still happens.
    /// </summary>
    /// <remarks>Sign out and Exit Olympus ask too (through <c>MainViewModel</c>): they also leave the page.</remarks>
    internal bool MayLeaveCurrentPage(Action retry)
    {
        if (_leaveConfirmed || CurrentView is not IPageLeaveGuard guard) return true;
        return guard.TryLeave(() =>
        {
            _leaveConfirmed = true;
            try { retry(); }
            finally { _leaveConfirmed = false; }
        });
    }

    /// <summary>
    /// Shows a page and makes it the current page (highlighted in the sidebar), then runs <paramref name="opened"/> on it: the
    /// shell's wiring for that page (the Dashboard's Open Boards, a unit card of Boards, a study on the Simulation page). Callers
    /// check access first. A page change the leave guard defers runs this same method later, wiring included, so the page the
    /// user gets after Save or Discard is wired exactly like one opened at once.
    /// </summary>
    private void Open(ApplicationPageNames page, string title, Action<PageViewModel>? opened = null)
    {
        if (!MayLeaveCurrentPage(() => Open(page, title, opened))) return;
        // Deletes waiting for their Undo time run before the page they were made on goes (Services/PendingDeletes).
        Services.PendingDeletes.Current.FlushAll();
        ViewTitleName = title;
        bool kept;
        using (Services.LogService.Time($"Open page {page}"))
            CurrentView = PageFor(page, out kept);
        CurrentPageName = page;
        // A kept page still has its own filters and reads again in place; a new one gets the account's last filters first,
        // so a reveal the wiring asks for (which clears a hiding filter) wins.
        if (kept) ShowKeptPage(CurrentView);
        else ListViewMemory.Restore(CurrentView);
        opened?.Invoke(CurrentView);
    }

    /// <summary>
    /// <see cref="Open(ApplicationPageNames, string, Action{PageViewModel}?)"/> with wiring for the page's own type. A page of
    /// another type (the plain pages of a test's page factory) is shown without it.
    /// </summary>
    private void Open<TPage>(ApplicationPageNames page, string title, Action<TPage> opened) where TPage : PageViewModel =>
        Open(page, title, view =>
        {
            if (view is TPage typed) opened(typed);
        });

    /// <summary>
    /// Physicist applications (Dashboard and the pages in the Physics testing, Radiation safety, Physics tools and
    /// Education and training sidebar sections) are for administrators and physicists. The sidebar hides them from clients, and each command checks
    /// again so they can't be opened any other way. Trainee accounts open only the education pages (<see cref="CanOpenEducationApplications"/>).
    /// </summary>
    public static bool CanOpenPhysicistApplications =>
        GlobalConfig.currentUser?.CanUsePhysicistApplications == true;

    /// <summary>
    /// The education pages (D163): Sim Rad, Sim Physics, CBT, Resources and the DICOM Viewer, for administrators, physicists and
    /// trainees. Sim Med is open to every account (D152).
    /// </summary>
    public static bool CanOpenEducationApplications =>
        GlobalConfig.currentUser?.CanUseEducationApplications == true;

    /// <summary>
    /// The Equipment Manager: physicist applications, and a supervised trainee, which tests units there under its supervisor
    /// (D306; the rest of the page is read-only for it).
    /// </summary>
    public static bool CanOpenEquipmentManager =>
        CanOpenPhysicistApplications || GlobalConfig.currentUser is { IsSupervisedTrainee: true };

    /// <summary>Where each sign-in starts: the Dashboard, Sim Med for trainees, or for clients the Client Dashboard.</summary>
    public void ShowStartPage()
    {
        // A new sign-in never meets the last user's page: the start page opens without asking that page anything. (Sign out
        // asks about unsaved work before it signs out, so nothing is waiting here unless the session ended another way.)
        _leaveConfirmed = true;
        try
        {
            if (CanOpenPhysicistApplications) GoToChosenStartPage();
            else if (GlobalConfig.currentUser is { IsTrainee: true }) GoToSimMed();
            else if (GlobalConfig.currentUser is not null) GoToClientDashboard();
            else GoToSettings();
        }
        finally
        {
            _leaveConfirmed = false;
        }

        // The first-run tour's offer, once the start page is on screen (not after Don't Ask Again or a tour taken).
        Tour.OfferIfFirstRun(GlobalConfig.currentUser);
        PrepareSearch();
    }

    /// <summary>The page a physicist or administrator chose in Settings › Start page (SET-08): Dashboard, Boards or Site Workspace.</summary>
    private void GoToChosenStartPage()
    {
        switch (StartPageStore.Default.StartOn(GlobalConfig.currentUser?.UserId))
        {
            case StartPageState.Boards: GoToBoards(); break;
            case StartPageState.SiteWorkspace: GoToSiteWorkspace(); break;
            default: GoToDashboard(); break;
        }
    }

    /// <summary>
    /// Read-only view of sites, units, shielding designs and reports. Clients see only the sites assigned
    /// to them; everyone else sees every site.
    /// </summary>
    [RelayCommand]
    private void GoToClientReportViewer()
    {
        if (GlobalConfig.currentUser is null or { IsTrainee: true }) return;
        Open(ApplicationPageNames.ClientReportViewer, "Client Report Viewer");
    }

    /// <summary>
    /// The Client Dashboard (the client-dashboard decision): a client's units, what is overdue and due, planned visits, told
    /// follow-ups, reports and charts, for its assigned sites. Not for trainees. Its rows open the Client Report Viewer.
    /// </summary>
    [RelayCommand]
    private void GoToClientDashboard()
    {
        if (GlobalConfig.currentUser is null or { IsTrainee: true }) return;
        Open<ClientDashboardViewModel>(ApplicationPageNames.ClientDashboard, "Client Dashboard", dashboard =>
        {
            dashboard.OpenRequested -= OpenClientDashboardDestination;
            dashboard.OpenRequested += OpenClientDashboardDestination;
            dashboard.OpenDailyQc = GoToDailyQc;
        });
    }

    /// <summary>Opens a Client Dashboard row's site or unit in the Client Report Viewer, on the tab the row names.</summary>
    internal void OpenClientDashboardDestination(ClientDashboardDestination destination)
    {
        GoToClientReportViewer();
        if (CurrentView is ClientReportViewerViewModel viewer) viewer.Reveal(destination.SiteId, destination.UnitId, destination.UnitTab);
    }

    [RelayCommand]
    private void GoToDashboard()
    {
        if (!CanOpenPhysicistApplications) return;
        Open<DashboardViewModel>(ApplicationPageNames.Dashboard, "Dashboard", dashboard =>
        {
            dashboard.OpenSiteWorkspace = GoToSiteWorkspace;   // the header's primary (Ctrl+Shift+W)
            dashboard.OpenRequested -= OpenDashboardDestination;
            dashboard.OpenRequested += OpenDashboardDestination;
        });
    }

    /// <summary>
    /// Opens a Dashboard worklist row's destination the way a search result is opened (<see cref="OpenSearchHit"/>): the page
    /// commands check access, then the Equipment Manager reveals the unit on the tab the row names.
    /// </summary>
    internal void OpenDashboardDestination(DashboardDestination destination)
    {
        switch (destination.Page)
        {
            case ApplicationPageNames.Compliance: OpenCompliance(null); break;
            case ApplicationPageNames.Messages: OpenMessages(destination.ConversationKey); break;
            case ApplicationPageNames.EquipmentManager:
                // A unit or site (its tests, a new test, the visit) opens in the Site Workspace (EQM-04); the register keeps the lens.
                if (destination is { LensView: null, SiteId: { } hubSite } && CanOpenPhysicistApplications)
                {
                    OpenSiteWorkspace(destination switch
                    {
                        { SessionId: { } s, UnitId: { } u } => Services.SiteWorkspaceRequest.OpenTest(hubSite, u, s),
                        { StartsNewTest: true, UnitId: { } u } => Services.SiteWorkspaceRequest.StartTest(hubSite, u),
                        { StartsSurvey: true } => Services.SiteWorkspaceRequest.StartVisit(hubSite),
                        _ => Services.SiteWorkspaceRequest.FromEquipmentTab(hubSite, destination.UnitId, destination.UnitTab)
                    });
                    break;
                }

                // A supervised trainee (no Site Workspace) tests on the Equipment Manager's unit testing view (D306).
                OpenEquipmentManager(equipment =>
                {
                    if (destination.LensView is { } lens) equipment.ApplyListView(lens);   // a Dashboard tile or chart mark (DSH-05)
                    else equipment.Reveal(destination.SiteId, destination.UnitId, destination.UnitTab);
                    if (destination is { SessionId: { } session, UnitId: { } unit }) equipment.Testing.RevealSession(unit, session, open: true);
                    else if (destination is { StartsNewTest: true, UnitId: { } newTestUnit }) equipment.Testing.StartNewTest(newTestUnit);
                });
                break;
            case ApplicationPageNames.TestEquipment:
                GoToTestEquipmentCommand.Execute(null);
                break;
            case ApplicationPageNames.Dashboard:
                GoToDashboardCommand.Execute(null); break;
            case ApplicationPageNames.ServiceAgreements when destination.AgreementId is { } agreement: OpenServiceAgreement(agreement); break;
            case ApplicationPageNames.QualityControl:
                OpenCrossSiteList(GoToQualityControlCommand, destination);
                break;
            case ApplicationPageNames.DailyQc:
                GoToDailyQcCommand.Execute(null);
                break;
            case ApplicationPageNames.FollowUps:
                OpenCrossSiteList(GoToFollowUpsCommand, destination);
                break;
            case ApplicationPageNames.Dosimetry:
                OpenCrossSiteList(GoToDosimetryCommand, destination);
                break;
            case ApplicationPageNames.Shielding:
                OpenCrossSiteList(GoToShieldingCommand, destination);
                break;
            case ApplicationPageNames.Resource:
                GoToResourcesCommand.Execute(null);
                break;
            case ApplicationPageNames.SiteWorkspace when destination is { SiteId: { } siteId, WorkspaceTab: { } tab }:
                OpenSiteWorkspace(new Services.SiteWorkspaceRequest(siteId, destination.UnitId, tab, destination.WorkspaceRow));
                break;
            case ApplicationPageNames.SiteWorkspace when destination.SiteId is { } siteId:
                OpenSiteWorkspace(siteId, destination.UnitId);
                break;
        }
    }

    /// <summary>
    /// Start test from anywhere in the shell: the unit in the Site Workspace with its testing screen open on a new test session
    /// (<see cref="DashboardDestination.NewTest"/>; a supervised trainee: the Equipment Manager's unit testing view).
    /// </summary>
    public void StartNewTest(int siteId, int unitId) => OpenDashboardDestination(DashboardDestination.NewTest(siteId, unitId));

    /// <summary>Opens an existing test session (a draft to resume, a completed test) in the Site Workspace's testing screen.</summary>
    public void OpenTestSession(int siteId, int unitId, int sessionId) =>
        OpenDashboardDestination(DashboardDestination.ExistingTest(siteId, unitId, sessionId));

    /// <summary>
    /// Site Workspace (the Site Workspace decision): everything stored about one site or unit, beside the Equipment Manager. Administrators and
    /// physicists. Its links to other pages come back here (<see cref="OpenDashboardDestination"/>).
    /// </summary>
    [RelayCommand]
    private void GoToSiteWorkspace() => OpenSiteWorkspacePage(static page => page.SetReturn(null, null));

    /// <summary>Opens the Site Workspace on a site, or a unit of it (search, a Dashboard row).</summary>
    internal void OpenSiteWorkspace(int siteId, int? unitId) => OpenSiteWorkspace(new Services.SiteWorkspaceRequest(siteId, unitId));

    /// <summary>
    /// The hub hand-off (<see cref="Services.SiteWorkspaceNavigator"/>, S9): the Site Workspace where the request says, with a return
    /// chip back to the page it came from (that page's title, or the request's own label). From the workspace itself no chip
    /// is added and one already shown stays.
    /// </summary>
    internal void OpenSiteWorkspace(Services.SiteWorkspaceRequest request)
    {
        var from = CurrentView is SiteWorkspaceViewModel or null ? (ApplicationPageNames?)null : CurrentPageName;
        var label = request.ReturnLabel ?? ViewTitleName;
        OpenSiteWorkspacePage(page =>
        {
            if (from is { } source)
            {
                if (source == ApplicationPageNames.Dashboard) page.SetReturn(null, null);
                else page.SetReturn(label, () => GoToPage(source));
            }
            page.Show(request);
        });
    }

    private void OpenSiteWorkspacePage(Action<SiteWorkspaceViewModel> opened)
    {
        if (!CanOpenPhysicistApplications) return;
        // On the page already: show the record in place (the page keeps its filter and tab state).
        if (CurrentView is SiteWorkspaceViewModel shown)
        {
            opened(shown);
            return;
        }

        Open<SiteWorkspaceViewModel>(ApplicationPageNames.SiteWorkspace, "Site Workspace", page =>
        {
            page.OpenElsewhere = OpenDashboardDestination;
            opened(page);
        });
    }

    /// <summary>
    /// Boards: task boards, My tasks, the unit pipeline and the archive. Its cards open their work in the Site Workspace
    /// (<see cref="Services.SiteWorkspaceNavigator"/>), so the page needs no wiring.
    /// </summary>
    [RelayCommand]
    private void GoToBoards()
    {
        if (!CanOpenPhysicistApplications) return;
        Open(ApplicationPageNames.Boards, "Boards");
    }

    /// <summary>Boards from another page (<see cref="Services.BoardsNavigator"/>): a week, Plan Week or a task in the side sheet.</summary>
    private void OpenBoards(Services.BoardsRequest request)
    {
        if (!CanOpenPhysicistApplications) return;
        Open<Boards.BoardsViewModel>(ApplicationPageNames.Boards, "Boards", boards => boards.Show(request));
    }

    [RelayCommand]
    public void GoToEquipmentManager() => OpenEquipmentManager(static _ => { });

    /// <summary>Opens Equipment Manager, then runs <paramref name="opened"/> on it (reveal a site or unit).</summary>
    private void OpenEquipmentManager(Action<EquipmentManagerViewModel> opened)
    {
        if (!CanOpenEquipmentManager) return;
        Open(ApplicationPageNames.EquipmentManager, "Equipment Manager", opened);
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
        // Staff, and a site technologist's client account for its own sites (D305).
        if (!CanOpenPhysicistApplications && GlobalConfig.currentUser is not { IsDailyQcTechnologist: true }) return;
        Open(ApplicationPageNames.QualityControl, "QC");
    }

    /// <summary>
    /// Daily QC (wave 7): a site technologist's Today list of its site's checks. View last 4 weeks opens the QC page. Staff use
    /// the QC page itself.
    /// </summary>
    [RelayCommand]
    private void GoToDailyQc()
    {
        if (GlobalConfig.currentUser is not { IsDailyQcTechnologist: true }) return;
        Open<DailyQcViewModel>(ApplicationPageNames.DailyQc, DailyQcViewModel.Title, page => page.OpenAllChecks = GoToQualityControl);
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
        if (!CanOpenEducationApplications) return;
        Open(ApplicationPageNames.DicomViewer, "DICOM Viewer");
    }

    /// <summary>Sim Rad (the Simulation page): synthetic phantoms and simulated imaging (administrators, physicists and trainees; hidden from clients).</summary>
    [RelayCommand]
    private void GoToSimulation() => OpenSimulation(static _ => { });

    /// <summary>Opens the Simulation page, then runs <paramref name="opened"/> on it (show a study).</summary>
    private void OpenSimulation(Action<Simulation.SimulationViewModel> opened)
    {
        if (!CanOpenEducationApplications) return;
        Open(ApplicationPageNames.Simulation, "Sim Rad", opened);
    }

    /// <summary>Sim Med: medical simulation for education and training. Every signed-in account, client accounts too (D152).</summary>
    [RelayCommand]
    private void GoToSimMed()
    {
        if (!Models.SimMed.SimMedAccess.CanOpen(GlobalConfig.currentUser)) return;
        Open(ApplicationPageNames.SimMed, "Sim Med");
    }

    /// <summary>A CBT exercise's Start Exercise: Sim Med on Prepare with the scenario chosen (CBT-10).</summary>
    internal void OpenSimMedScenario(string name)
    {
        if (!Models.SimMed.SimMedAccess.CanOpen(GlobalConfig.currentUser)) return;
        if (CurrentView is SimMedViewModel shown) shown.ShowScenario(name);
        else Open<SimMedViewModel>(ApplicationPageNames.SimMed, "Sim Med", page => page.ShowScenario(name));
    }

    /// <summary>Sim Rad's Add to CBT toast: the CBT page on the section the item went to (SRD-10).</summary>
    internal void OpenCbtSection(string library, int? sectionId)
    {
        if (!CanOpenEducationApplications) return;
        if (CurrentView is CbtViewModel shown) shown.Navigate(library, sectionId);
        else Open<CbtViewModel>(ApplicationPageNames.Cbt, "CBT", page => page.Navigate(library, sectionId));
    }

    /// <summary>Opens Sim Physics at a case (SPH.01: a failed test's look-alike), from another page through <see cref="Services.SimPhysicsNavigator"/>.</summary>
    internal void OpenSimPhysicsCase(string caseKey)
    {
        if (!CanOpenEducationApplications) return;
        if (CurrentView is SimPhysicsViewModel shown) shown.OpenCase(caseKey);
        else Open<SimPhysicsViewModel>(ApplicationPageNames.SimPhysics, "Sim Physics", page => page.OpenCase(caseKey));
    }

    /// <summary>Sim Physics: the training bench for physics tasks (administrators, physicists and trainees).</summary>
    [RelayCommand]
    private void GoToSimPhysics()
    {
        if (!CanOpenEducationApplications) return;
        Open(ApplicationPageNames.SimPhysics, "Sim Physics");
    }

    /// <summary>CBT: training courses (administrators, physicists and trainees; a placeholder page for now).</summary>
    [RelayCommand]
    private void GoToCbt()
    {
        if (!CanOpenEducationApplications) return;
        Open(ApplicationPageNames.Cbt, "CBT");
    }

    /// <summary>
    /// Pages that hold resources (the DICOM Viewer's decoded frames and temporary files) release them when left: the shell disposes
    /// the page it leaves, once (a page that is not kept gets a new copy on every visit; the app's page factory creates the
    /// disposable pages outside the service container, so nothing else holds or disposes them). A page the leave guard keeps
    /// (Stay) is never left, so never disposed. A kept page (<see cref="IKeptPage"/>) is disposed when the cache lets it go
    /// (<see cref="Release"/>), not when it is left.
    /// </summary>
    partial void OnCurrentViewChanged(PageViewModel? oldValue, PageViewModel newValue)
    {
        if (oldValue is Simulation.SimulationViewModel oldSimulation) oldSimulation.PropertyChanged -= OnSimulationPageChanged;
        // The page's filters are kept for the next visit of the account that opened it (list views), before a disposable page
        // lets go of them.
        ListViewMemory.Remember(oldValue, _listViewUser);
        _listViewUser = ListViewMemory.UserId;
        if (!ReferenceEquals(oldValue, newValue) && oldValue is IDisposable disposable && !KeptPages.Contains(oldValue)) disposable.Dispose();
        ListViews?.Attach(newValue);
        // The jobs indicator leaves out the study on screen, so it follows the page and the study it shows.
        if (newValue is Simulation.SimulationViewModel simulation) simulation.PropertyChanged += OnSimulationPageChanged;
        Jobs?.Refresh();
        // The bell reads at a sign-in's first page; then when opened, on its timer and after sync runs (SHL-03).
        _ = NotificationCentre?.RefreshForSignInAsync();
        RefreshSignInExtras();
    }

    private void OnSimulationPageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Simulation.SimulationViewModel.OpenStudy)) Jobs.Refresh();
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

    public bool HasNoSearchResults => !string.IsNullOrWhiteSpace(SearchText) && SearchResults.Count == 0 && !IsSearchingDocuments && !IsAsking;

    /// <summary>Raised by <see cref="ResetSearch"/>: an index load started before it is for another account and is dropped.</summary>
    private int _searchGeneration;

    /// <summary>Re-reads what can be searched (called when the box gets focus, so new units and tests are found).</summary>
    public void RefreshSearchIndex()
    {
        var generation = _searchGeneration;
        // New or changed documents are read into the document index in the background.
        _ = DocumentIndex.RefreshInBackground();
        _ = Loading.Run("the search index", GlobalSearch.BuildIndex, index =>
        {
            if (generation != _searchGeneration) return;
            _searchIndex = index;
            // Results typed while the index loaded came from the old index: find them again in the new one.
            if (!string.IsNullOrWhiteSpace(SearchText)) OnSearchTextChanged(SearchText);
        });
    }

    /// <summary>
    /// Forgets the index, the text and the results (on sign-in and sign-out): the index holds only the sites the
    /// signed-in account may see, so the next account must never search or see it.
    /// </summary>
    public void ResetSearch()
    {
        _searchGeneration++;
        _searchIndex = null;
        CloseSearch();
        SearchResults.Clear();
        SelectedHit = null;
        OnPropertyChanged(nameof(HasNoSearchResults));
    }

    partial void OnSearchTextChanged(string? value)
    {
        // With the shell's timer, plain text waits for a pause and searches in the background (SHL-04, HomeViewModel.Search).
        if (DeferSearch(value)) return;
        SearchResults.Clear();
        if (RecordLinks.Parse(value) is { } link)
        {
            // A scanned QR label (a barcode scanner types the record link and Enter): only the record it names.
            SearchHit? scanned = null;
            if (Attempt(() => scanned = RecordLinks.Resolve(link, GlobalConfig.currentUser), "Could not read the label.") is null && scanned is not null)
                foreach (var hit in Models.Qc.QcLabelScan.Results(scanned, GlobalConfig.currentUser)) SearchResults.Add(hit);   // QC.18: and Record today's QC
        }
        else if (!string.IsNullOrWhiteSpace(value))
        {
            if (_searchIndex is null && !Loading.HasError)
            {
                RefreshSearchIndex();
                // Built at once (inline loading): its apply step has already searched this text, so the hits are not added twice (A18-02).
                if (_searchIndex is not null) return;
            }
            AddAskRow(value);   // a question gets the Ask Olympus row first (SHL.20)
            // A failed index load leaves no index: the search finds nothing until the next focus or Retry
            // (typing does not re-run the failed build).
            if (_searchIndex is not null)
                foreach (var hit in GlobalSearch.Find(_searchIndex, value, 12)) SearchResults.Add(hit);
            // The Documents group: text inside attached PDFs (the local document index).
            foreach (var hit in GlobalSearch.ScopedDocuments(_searchIndex, value, text => DocumentIndex.Hits(text, GlobalConfig.currentUser))) SearchResults.Add(hit);
            // The Actions group below: pages and general actions even without an index, a site's or unit's once it is read.
            foreach (var action in GlobalSearch.ScopedActions(_searchIndex, value, GlobalConfig.currentUser)) SearchResults.Add(action);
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

    /// <summary>
    /// Opens a result: a site or unit in the Site Workspace (the Site Workspace decision), a test on the Equipment Manager's Test Results tab, or
    /// for clients the site (and unit) on the Client Report Viewer. A search action runs (<see cref="RunSearchAction"/>).
    /// </summary>
    [RelayCommand]
    public void OpenSearchHit(SearchHit? hit)
    {
        hit ??= SelectedHit;
        if (hit is null || GlobalConfig.currentUser is { IsTrainee: true }) return;
        if (OpenAskRow(hit) || OpenSiteGroup(hit)) return;   // Ask Olympus (SHL.20); a site group (Q31)
        RememberPlace(hit);   // the Recent group and the site switcher (SHL-01, SHL-04)
        if (hit.Kind == SearchHit.Document)
        {
            // A dialog over the current page: nothing is left.
            CloseSearch();
            OpenDocument(hit);
            return;
        }
        if (hit.Action is { Kind: SearchActionKind.SignOut })
        {
            // Sign out asks about unsaved work itself.
            CloseSearch();
            SignOut?.Invoke();
            return;
        }
        if (!MayLeaveCurrentPage(() => OpenSearchHit(hit))) return;
        if (hit.Action is { } action)
        {
            CloseSearch();
            RunSearchAction(action);
            return;
        }
        if (hit is { Kind: SearchHit.Message, ConversationKey: { } conversation })
        {
            // A conversation opens on the Messages page (MSG.09).
            OpenMessages(conversation);
            CloseSearch();
            return;
        }
        if (CanOpenPhysicistApplications && hit.SiteId is { } siteId)
        {
            // A test opens on its unit's Tests tab (EQM-04: the Equipment Manager no longer shows unit tabs).
            OpenSiteWorkspace(hit.Kind == SearchHit.Test && hit.UnitId is { } testUnit
                ? Services.SiteWorkspaceRequest.Unit(siteId, testUnit, WorkspaceTabKind.Tests)
                : new Services.SiteWorkspaceRequest(siteId, hit.UnitId));
            CloseSearch();
            return;
        }

        if (CanOpenPhysicistApplications) GoToEquipmentManager();
        else GoToClientReportViewer();
        if (CurrentView is EquipmentManagerViewModel page)
            page.Reveal(hit.SiteId, hit.UnitId, hit.Kind == SearchHit.Test ? 1 : null);
        CloseSearch();
    }

    /// <summary>Sign out (the account menu's command), set by the main window; the search box's Sign out action runs it.</summary>
    public Action? SignOut { get; set; }

    /// <summary>
    /// Carries out a search action through the same commands as the sidebar and the pages, so each checks access again. A dialog
    /// (Add Site, New task, Plan Visit, New Test) opens once the page it belongs to is on screen.
    /// </summary>
    internal void RunSearchAction(SearchAction action)
    {
        switch (action.Kind)
        {
            case SearchActionKind.GoToPage when action.Page is { } page:
                GoToPage(page);
                break;
            case SearchActionKind.OpenSiteWorkspace when action.SiteId is { } siteId:
                OpenSiteWorkspace(siteId, action.UnitId);
                break;
            case SearchActionKind.OpenUnit:
                if (CanOpenPhysicistApplications && action.SiteId is { } unitSite) OpenSiteWorkspace(unitSite, action.UnitId);
                else OpenEquipmentManager(page => page.Reveal(action.SiteId, action.UnitId));
                break;
            case SearchActionKind.NewTest when action is { SiteId: { } siteId, UnitId: { } unitId }:
                if (ClientAccess.CanEdit(GlobalConfig.currentUser)) StartNewTest(siteId, unitId);
                break;
            case SearchActionKind.PlanVisit when action.SiteId is { } visitSite:
                // Plan Visit is Start Visit's Choose units step in the Site Workspace (SWS-04).
                if (ClientAccess.CanEdit(GlobalConfig.currentUser)) OpenSiteWorkspace(Services.SiteWorkspaceRequest.StartVisit(visitSite));
                break;
            case SearchActionKind.StartSurvey when action.SiteId is { } siteId:
                if (ClientAccess.CanEdit(GlobalConfig.currentUser)) OpenDashboardDestination(DashboardDestination.Survey(siteId));
                break;
            case SearchActionKind.AddSite:
                if (!ClientAccess.CanEdit(GlobalConfig.currentUser)) return;
                OpenEquipmentManager(page => WhenShown(() => page.AddNewSiteCommand.Execute(null)));
                break;
            case SearchActionKind.NewTask:
                // Tasks are added and edited on Boards (DSH-14); the Dashboard only shows them.
                if (!CanOpenPhysicistApplications) return;
                Open<Boards.BoardsViewModel>(ApplicationPageNames.Boards, "Boards", boards => WhenShown(() => boards.AddTaskCommand.Execute(null)));
                break;
            case SearchActionKind.MonitorPatterns: OpenMonitorPatterns(); break;   // B3.04
            case SearchActionKind.SignOut:
                SignOut?.Invoke();
                break;
            case SearchActionKind.RecordQc when action is { SiteId: { } qcSite, UnitId: { } qcUnit }: OpenUnitQc(qcSite, qcUnit); break;   // QC.18
            case SearchActionKind.OpenInstrument when action.InstrumentId is { } instrumentId:
                if (!CanOpenPhysicistApplications) return;
                Open<TestEquipmentViewModel>(ApplicationPageNames.TestEquipment, "Test Equipment", page => page.Reveal(instrumentId));
                break;
        }
    }

    /// <summary>Opens a page through its sidebar command (each checks access).</summary>
    internal void GoToPage(ApplicationPageNames page)
    {
        switch (page)
        {
            case ApplicationPageNames.Dashboard: GoToDashboard(); break;
            case ApplicationPageNames.Boards: GoToBoards(); break;
            case ApplicationPageNames.EquipmentManager: GoToEquipmentManager(); break;
            case ApplicationPageNames.SiteWorkspace: GoToSiteWorkspace(); break;
            case ApplicationPageNames.QualityControl: GoToQualityControl(); break;
            case ApplicationPageNames.DailyQc: GoToDailyQc(); break;
            case ApplicationPageNames.Messages: GoToMessages(); break;
            case ApplicationPageNames.Compliance: GoToCompliance(); break; case ApplicationPageNames.Logbook: GoToLogbook(); break;
            case ApplicationPageNames.FollowUps: GoToFollowUps(); break;
            case ApplicationPageNames.HealthSystems: GoToHealthSystems(); break;
            case ApplicationPageNames.ServiceAgreements: GoToServiceAgreements(); break;
            case ApplicationPageNames.TestEquipment: GoToTestEquipment(); break;
            case ApplicationPageNames.Shielding: GoToShielding(); break;
            case ApplicationPageNames.Dosimetry: GoToDosimetry(); break;
            case ApplicationPageNames.DicomViewer: GoToDicomViewer(); break;
            case ApplicationPageNames.Resource: GoToResources(); break;
            case ApplicationPageNames.TestSuites: GoToTestSuites(); break;
            case ApplicationPageNames.ReportTemplates: GoToReportTemplates(); break;
            case ApplicationPageNames.Simulation: GoToSimulation(); break;
            case ApplicationPageNames.SimPhysics: GoToSimPhysics(); break;
            case ApplicationPageNames.SimMed: GoToSimMed(); break;
            case ApplicationPageNames.Cbt: GoToCbt(); break;
            case ApplicationPageNames.ClientDashboard: GoToClientDashboard(); break;
            case ApplicationPageNames.ClientReportViewer: GoToClientReportViewer(); break;
            case ApplicationPageNames.Settings: GoToSettings(); break;
            case ApplicationPageNames.Admin: GoToAdmin(); break;
        }
    }

    public void CloseSearch()
    {
        IsSearchOpen = false;
        SearchText = string.Empty;
    }

    [RelayCommand]
    private void GoToResources()
    {
        if (!CanOpenEducationApplications) return;
        Open(ApplicationPageNames.Resource, "Resources");
    }

    /// <summary>
    /// The Admin page is only for access level 0. The account menu hides Administration for everyone else,
    /// and this check stops it opening any other way.
    /// </summary>
    public static bool CanOpenAdmin => Permissions.Has(GlobalConfig.currentUser, Permission.ManageAccounts);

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
        Open<SettingsViewModel>(ApplicationPageNames.Settings, "Settings", WireSettings);
    }
}
