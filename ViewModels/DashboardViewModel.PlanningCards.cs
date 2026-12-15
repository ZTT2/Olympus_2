using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dashboard;
using Olympus_2.Models.Planning;
using Olympus_2.Services;
using Olympus_2.Services.Planning;
using Olympus_2.ViewModels.Planning;

namespace Olympus_2.ViewModels;

/// <summary>A visit of the next three days with its day's weather (Q67).</summary>
public sealed record VisitForecastRow(UpcomingVisit Visit, DayForecast Forecast, string WhenText, string Text, bool CanReschedule)
{
    public string Tone => Forecast.IsWarning ? "Warn" : "Info";
    public string PillText => Forecast.Hazard ?? "No warning";
    public bool OffersReschedule => Forecast.IsWarning && CanReschedule;
    public string DetailText => Visit.CoverMark is { } cover ? $"{cover} · {Text}" : Text;
    public string RescheduleName => $"Reschedule {WhenText}, {Visit.SiteName}";
}

/// <summary>
/// The Dashboard's planning cards (QoL B2): who the account covers for (Q16), the weather on the visits of the next three days (Q67)
/// and what is left to do after the visit day (Q63). Each hides when it has nothing to show.
/// </summary>
public partial class DashboardViewModel
{
    private static DateTime _holidaysAskedOn;

    private void LoadPlanningCards()
    {
        OnPropertyChanged(nameof(CoverSummary));
        var user = CurrentUser;
        if (!user.CanUsePhysicistApplications) return;
        _ = Loading.Run("the visit day's wrap-up", () => VisitWrapUp.Read(user, DateTime.Now), wrapUp => WrapUp = wrapUp);
        if (_holidaysAskedOn == DateTime.Today || !user.IsAdministrator) return;
        _holidaysAskedOn = DateTime.Today;
        _ = Task.Run(() => HolidayService.ForApp.LoadMissingQuietlyAsync(user, DateTime.Today));   // Q14: quiet, once a day
    }

    /* ===== Weather on the visits (Q67) ===== */

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasForecasts))] private IReadOnlyList<VisitForecastRow> _forecasts = [];

    public bool HasForecasts => Forecasts.Count > 0;
    public string ForecastAttribution => ForecastService.Attribution;

    /// <summary>The running read of the weather (tests wait for it).</summary>
    internal Task ForecastLoad { get; private set; } = Task.CompletedTask;

    private void LoadForecasts(VisitPlanning planning, IReadOnlyList<Sites> sites)
    {
        var last = DateTime.Today.AddDays(VisitForecastSetting.DaysAhead);
        var visits = planning.Upcoming.Select(u => u.Visit).Where(v => v.StartAt.Date <= last).ToList();
        ForecastLoad = ShowForecasts(visits, sites);
    }

    /// <summary>Asks for the weather off the UI thread; with the setting off, or offline, the card stays away and nothing is said.</summary>
    private async Task ShowForecasts(IReadOnlyList<UpcomingVisit> visits, IReadOnlyList<Sites> sites)
    {
        var user = CurrentUser;
        var metric = RegionInfo.CurrentRegion.IsMetric;
        var rows = new List<VisitForecastRow>();
        await AttemptAsync(async () => rows = await Task.Run(async () =>
        {
            var found = new List<VisitForecastRow>();
            if (visits.Count == 0 || !VisitForecastSetting.IsOn) return found;
            var weather = ForecastService.ForApp;
            var read = visits.Select(async visit =>
            {
                if (sites.FirstOrDefault(s => s.SiteID == visit.SiteId) is not { Latitude: { } latitude, Longitude: { } longitude }) return null;
                var day = visit.StartAt.Date < DateTime.Today ? DateTime.Today : visit.StartAt.Date;
                return await weather.ForDayAsync(latitude, longitude, day) is { } forecast
                    ? new VisitForecastRow(visit, forecast, visit.WhenText(DateTime.Today), forecast.Text(metric), visit.CoverMark is null || user.IsAdministrator)
                    : null;
            }).ToList();
            found.AddRange((await Task.WhenAll(read)).OfType<VisitForecastRow>());
            return found;
        }), "Could not read the visit forecast.");   // quiet: logged only
        Forecasts = rows;
    }

    /// <summary>The Reschedule Day dialog of a row: the visit's day of the person it is assigned to, who is the colleague for a covered visit.</summary>
    internal RescheduleDayViewModel RescheduleFor(VisitForecastRow row)
    {
        var staff = CalendarTaskRepository.GetUsers();
        return new RescheduleDayViewModel(Dialog, CurrentUser, staff, row.Visit.StartAt.Date, staff.FirstOrDefault(u => u.UserId == row.Visit.AssignedUserId));
    }

    /// <summary>A weather warning's Reschedule Day… (Q15) on the visit's day.</summary>
    [RelayCommand]
    private void RescheduleVisitDay(VisitForecastRow? row)
    {
        if (row is null) return;
        RescheduleDayViewModel? dialog = null;
        if (!Try("Reschedule Day", () => dialog = RescheduleFor(row),
                failure: "Could not read the staff list.") || dialog is null) return;
        RescheduleDayViewModel.Show(Dialog, dialog, Refresh, problem => NotifyUser("Reschedule Day", problem, false));
    }

    /* ===== Wrap up the visit day (Q63) ===== */

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasWrapUp), nameof(WrapUpTitle))] private DayWrapUp? _wrapUp;

    public bool HasWrapUp => WrapUp is not null;
    public string WrapUpTitle => WrapUp?.TitleText(DateTime.Today) ?? string.Empty;

    /// <summary>Opens where a line's work is done: the test, the follow-up, Test Equipment, or the mileage of that visit.</summary>
    [RelayCommand]
    private void OpenWrapUpLine(WrapUpLine? line)
    {
        if (line is null) return;
        switch (line)
        {
            case { Kind: WrapUpKind.InstrumentOut }:
                OpenRequested?.Invoke(new DashboardDestination(ApplicationPageNames.TestEquipment));
                break;
            case { Kind: WrapUpKind.MileageMissing, SiteId: { } site } when WrapUp is { } wrapUp:
                VisitMileageViewModel.Show(Dialog, new VisitMileageViewModel(Dialog, site, line.Title, wrapUp.Day), Refresh);
                break;
            case { SiteId: { } site, UnitId: { } unit, RecordId: { } record } when SiteWorkspaceNavigator.IsAvailable:
                SiteWorkspaceNavigator.Open((line.Kind switch
                {
                    WrapUpKind.FollowUpNotTold => SiteWorkspaceRequest.FollowUp(site, unit, record),
                    WrapUpKind.UnsignedTest when !line.IsDraft => SiteWorkspaceRequest.SignTest(site, unit, record),
                    _ => SiteWorkspaceRequest.OpenTest(site, unit, record)
                }) with { ReturnLabel = ReturnLabel });
                break;
        }
    }
}
