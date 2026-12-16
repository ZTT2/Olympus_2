using System;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Maps;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The header overflow's planning links (DSH-15): Plan Week opens on Boards, where planning happens; Site Map and the
/// administrators' Physicist Workload (with Reassign, which has no other home yet) stay as dialogs here.
/// </summary>
public partial class DashboardViewModel
{
    /// <summary>Plan Week is for administrators and physicists, and only while Boards can be opened (not in tests).</summary>
    public bool CanPlanWeek => CurrentUser.CanUsePhysicistApplications && BoardsNavigator.IsAvailable;

    /// <summary>Boards can be opened from here (the shell listens): the week strip, the due horizon and Open Boards.</summary>
    public bool CanOpenBoards => BoardsNavigator.IsAvailable;

    private void RegisterPlanningDialogs()
    {
        Dialog.Register<WorkloadView, WorkloadViewModel>();
    }

    /// <summary>Plan Week on Boards (next week, Plan Week's own default).</summary>
    [RelayCommand]
    private void PlanWeek()
    {
        if (CanPlanWeek) BoardsNavigator.PlanWeek();
    }

    /// <summary>Open Boards: the board on this week.</summary>
    [RelayCommand]
    private void OpenBoardsPage()
    {
        if (CanOpenBoards) BoardsNavigator.OpenWeek(DateTime.Today);
    }

    /// <summary>The Site Map is for administrators and physicists (clients don't see it).</summary>
    public bool CanShowSiteMap => CurrentUser.CanUsePhysicistApplications;

    /// <summary>Shows the Site Map window; the app's is <see cref="SiteMapWindow.Show"/>, tests replace it.</summary>
    internal static Action<SiteMapViewModel> ShowSiteMapWindow { get; set; } = map => SiteMapWindow.Show(map);

    /// <summary>Opens the Site Map window, or brings it to the front; after a location was saved there the page is read again.</summary>
    [RelayCommand]
    private void ShowSiteMap()
    {
        if (!CanShowSiteMap || SiteMapWindow.TryActivate()) return;
        SiteMapViewModel? map = null;
        if (!Try("Site Map", () => map = new SiteMapViewModel(CurrentUser, () => SiteMapViewModel.ReadInput(DateTime.Today),
                MapTileCache.ForApp(), Geocoder.ForApp()), failure: "Could not read the sites.") || map is null) return;
        map.RecordsChanged += Refresh;
        ShowSiteMapWindow(map);
    }

    /// <summary>The Physicist Workload dialog is for administrators (Reassign changes units).</summary>
    public bool CanShowWorkload => IsAdmin;

    /// <summary>Opens Physicist Workload; after a reassignment the page is read again.</summary>
    [RelayCommand]
    private void ShowWorkload()
    {
        if (!CanShowWorkload) return;
        WorkloadViewModel? workload = null;
        if (!Try("Physicist Workload", () =>
            {
                var names = PhysicistWorkload.PhysicistNames(CalendarTaskRepository.GetUsers(), EquipmentManager.GetUnits().Select(u => u.Owner));
                workload = new WorkloadViewModel(Dialog, CurrentUser, names);
            }, failure: "Could not read the physicists' workload.") || workload is null) return;
        Dialog.CreateDialog(workload)
            .WithSuccessCallback(closed =>
            {
                if (closed.Changed) Refresh();
            })
            .Dismissible()
            .Show();
    }
}
