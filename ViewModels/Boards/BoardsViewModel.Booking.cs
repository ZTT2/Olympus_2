using System;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Planning;
using Olympus_2.ViewModels.Planning;

namespace Olympus_2.ViewModels.Boards;

/// <summary>Booking on Boards: the warnings before a day is booked (Q14, Q35), the shaded days, Reschedule Day (Q15), cover (Q16) and Directions (Q66).</summary>
public partial class BoardsViewModel
{
    /// <summary>Directions… on a card with a site.</summary>
    [RelayCommand]
    private void CardDirections(BoardCardViewModel? card)
    {
        if (card?.Tag is not CalendarTask { WorkSiteId: { } siteId }) return;
        Sites? site = null;
        if (Try("Directions", () => site = EquipmentManager.GetSite(siteId), failure: "Could not read the site.")) DirectionsViewModel.Show(Dialog, site);
    }

    // ------------------------------------------------------------------ Reschedule Day (Q15), time off and cover (Q14, Q16)

    /// <summary>Reschedule Day… on a day of the planning lane, or from the ⋯ menu for today.</summary>
    [RelayCommand]
    private void RescheduleDay(WeekDayCell? day) => ShowRescheduleDay(day?.Date ?? DateTime.Today, null);

    internal void ShowRescheduleDay(DateTime day, User? person)
    {
        if (!CanPlanWeek) return;
        RescheduleDayViewModel? dialog = null;
        if (!Try("Reschedule Day", () => dialog = new RescheduleDayViewModel(Dialog, CurrentUser, CalendarTaskRepository.GetUsers(), day, person),
                failure: "Could not read the staff list.") || dialog is null) return;
        RescheduleDayViewModel.Show(Dialog, dialog, TasksChanged, problem => NotifyUser("Reschedule Day", problem, false));
    }

    [RelayCommand]
    private void ShowTimeOff()
    {
        if (!CanPlanWeek) return;
        TimeOffViewModel? dialog = null;
        if (!Try("Time Off and Cover", () => dialog = new TimeOffViewModel(Dialog, CurrentUser, CalendarTaskRepository.GetUsers(), DateTime.Today),
                failure: "Could not read the time off.") || dialog is null) return;
        TimeOffViewModel.Show(Dialog, dialog, TasksChanged);
    }

    private CalendarTask? _confirmedLaneMove;

    /// <summary>Runs <paramref name="book"/> for a task on new dates, after Book Anyway when there are warnings. An Away task has none.</summary>
    private bool BookTask(CalendarTask task, DateTime start, DateTime end, Func<bool> book, Action? cancelled = null)
    {
        if (task.Kind == TaskKind.Away) return book();
        if (task.Kind == TaskKind.Visit && task.VisitUnitIds is null && task.Id != 0) Attempt(() => CalendarTaskRepository.FillVisitUnits([task]), "Could not read the visit's units.");
        return BookingGuard.Run(Dialog, Booking.Of(task, start, end), book, cancelled);
    }
}
