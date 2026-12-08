using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Maps;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The Today panel's Plan Week (site visits for a week) and the administrators' Physicist Workload.</summary>
public partial class DashboardViewModel
{
    /// <summary>Plan Week is for administrators and physicists (it adds calendar tasks).</summary>
    public bool CanPlanWeek => CurrentUser.CanUsePhysicistApplications;

    private void RegisterPlanningDialogs()
    {
        Dialog.Register<WeekPlanView, WeekPlanViewModel>();
        Dialog.Register<WorkloadView, WorkloadViewModel>();
        Dialog.Register<SiteMapView, SiteMapViewModel>();
    }

    /// <summary>Opens Plan Week; after Create Tasks the schedule, the worklist and the charts are read again.</summary>
    [RelayCommand]
    private void PlanWeek()
    {
        if (!CanPlanWeek) return;
        WeekPlanInput? input = null;
        if (!Try("Plan Week", () => input = ReadWeekPlanInput(CurrentUser, DateTime.Today), failure: "Could not read the units due.")
            || input is null) return;
        var plan = new WeekPlanViewModel(Dialog, input);
        Dialog.CreateDialog(plan)
            .WithSuccessCallback(closed =>
            {
                if (closed.Result is not { } added) return;
                NotifyUser("Plan Week", $"{added.Plural("task")} added to the calendar");
                RefreshSchedule();
                Refresh();
            })
            .Dismissible()
            .Show();
    }

    /// <summary>
    /// What Plan Week needs: the units in use and their schedule, the units already on the calendar, and the physicists:
    /// the viewer, and for an administrator every account named as a unit's Primary physicist.
    /// </summary>
    public static WeekPlanInput ReadWeekPlanInput(User viewer, DateTime today)
    {
        var units = EquipmentManager.GetUnits().Where(u => !u.IsRetired).ToList();
        var schedule = TestSchedule.GetSchedule(units, EquipmentManager.GetSites(), today);
        var physicists = new List<User> { viewer };
        if (viewer.IsAdministrator)
            physicists.AddRange(CalendarTaskRepository.GetUsers()
                .Where(u => u.UserId != viewer.UserId && units.Any(unit => WeekPlanner.IsPrimaryPhysicist(unit.Owner, u))));
        return new WeekPlanInput(schedule, CalendarTaskRepository.OpenTaskUnitIds(), UnitWork.OpenTaskNames(), physicists, viewer, today);
    }

    /// <summary>The Site Map is for administrators and physicists (clients don't see it).</summary>
    public bool CanShowSiteMap => CurrentUser.CanUsePhysicistApplications;

    /// <summary>Opens the Site Map; after a location was saved there the worklist is read again.</summary>
    [RelayCommand]
    private void ShowSiteMap()
    {
        if (!CanShowSiteMap) return;
        SiteMapViewModel? map = null;
        if (!Try("Site Map", () => map = new SiteMapViewModel(Dialog, CurrentUser, () => SiteMapViewModel.ReadInput(DateTime.Today),
                MapTileCache.ForApp(), Geocoder.ForApp()), failure: "Could not read the sites.") || map is null) return;
        Dialog.CreateDialog(map)
            .WithSuccessCallback(closed =>
            {
                if (closed.Changed) Refresh();
            })
            .Dismissible()
            .Show();
    }

    /// <summary>The Physicist Workload dialog is for administrators (Reassign changes units).</summary>
    public bool CanShowWorkload => IsAdmin;

    /// <summary>Opens Physicist Workload; after a reassignment the charts and the worklist are read again.</summary>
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
