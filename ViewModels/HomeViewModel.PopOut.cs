using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Saved views (the header's Views menu) and Pop out (a page window): the page on screen opened again in a window of its own,
/// for a second monitor, while the main window goes back to the start page.
/// </summary>
public partial class HomeViewModel
{
    /// <summary>The header's Views menu: the saved views of the page on screen (shown for pages that keep filters).</summary>
    public SavedViewsViewModel ListViews { get; } = new();

    /// <summary>The account that opened the page on screen: its filters are kept for that account when the page is left.</summary>
    private int? _listViewUser;

    /// <summary>Keeps the filters of the page on screen for the account that opened it (on Exit Olympus; leaving a page does this itself).</summary>
    public void RememberListView() => ListViewMemory.Remember(CurrentView, _listViewUser);

    /// <summary>
    /// The pages that are never popped out, because a second copy is not safe: Administration and Settings (account and
    /// installation settings, one place to change them), Test Suites and Report Templates (one open draft editor, saved on
    /// leave), Shielding (asks about an unsaved design when left), Resources (one shared page), the DICOM Viewer (it has its own
    /// viewer windows), and the simulation pages Sim Rad, Sim Med and Sim Physics (running jobs, panel windows, hardware).
    /// </summary>
    public static IReadOnlySet<ApplicationPageNames> NeverPoppedOut { get; } = new HashSet<ApplicationPageNames>
    {
        ApplicationPageNames.Login, ApplicationPageNames.Home, ApplicationPageNames.UnlockDatabase,
        ApplicationPageNames.Admin, ApplicationPageNames.Settings, ApplicationPageNames.TestSuites, ApplicationPageNames.ReportTemplates,
        ApplicationPageNames.Shielding, ApplicationPageNames.Resource, ApplicationPageNames.DicomViewer,
        ApplicationPageNames.Simulation, ApplicationPageNames.SimMed, ApplicationPageNames.SimPhysics,
    };

    public static bool CanPopOutPage(ApplicationPageNames? page) => page is { } name && !NeverPoppedOut.Contains(name);

    /// <summary>The page on screen can be popped out (the header's Pop out button and Ctrl+Shift+O).</summary>
    public bool CanPopOut => CanPopOutPage(CurrentPageName);

    /// <summary>Shows a page window; the app's is <see cref="Views.PageWindow.Show"/>, tests replace it.</summary>
    internal static Action<PageWindowViewModel> ShowPageWindow { get; set; } = window => Views.PageWindow.Show(window);

    /// <summary>
    /// Pop out: a new copy of the page on screen (from the page factory, with the account's filters as they are now) in a page
    /// window, wired to this shell like the sidebar's page; the main window then goes back to the start page.
    /// </summary>
    [RelayCommand]
    private void PopOut()
    {
        if (CurrentPageName is not { } name || !CanPopOutPage(name)) return;
        // The copy opens with the filters on screen now.
        RememberListView();
        var page = _pageFactory.GetPageViewModel(name);
        ListViewMemory.Restore(page);
        WirePoppedOut(page);
        ShowPageWindow(new PageWindowViewModel(page, name, ViewTitleName, ListViewMemory.UserId));
        // The window has its own copy: the main window's kept copy goes (disposed as the start page replaces it), so one page
        // is never live twice and the next visit in the main window opens a new one.
        KeptPages.Forget(name);
        ShowStartPage();
    }

    /// <summary>The shell's wiring of a page in a page window: its links open their pages in the main window.</summary>
    private void WirePoppedOut(PageViewModel page)
    {
        switch (page)
        {
            case DashboardViewModel dashboard:
                dashboard.OpenBoards = GoToBoards;
                dashboard.OpenRequested += OpenDashboardDestination;
                break;
            case ClientDashboardViewModel clientDashboard:
                clientDashboard.OpenRequested += OpenClientDashboardDestination;
                break;
            case Boards.BoardsViewModel boards:
                boards.OpenUnit = unit => OpenEquipmentManager(equipment => equipment.Reveal(unit.SiteID, unit.id));
                break;
            case SiteWorkspaceViewModel workspace:
                workspace.OpenElsewhere = OpenDashboardDestination;
                break;
        }
    }
}
