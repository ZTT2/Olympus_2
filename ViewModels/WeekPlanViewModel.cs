using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A labelled choice of the Plan Week dialog's lists (a week's Monday, a visit day or Next week, a number).</summary>
public sealed record PlanChoice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>What Plan Week works from (<see cref="Read"/>): the units' schedule, what is on the calendar already and the physicists to choose from.</summary>
public sealed record WeekPlanInput(IReadOnlyList<DueItem> Schedule, IReadOnlySet<int> ScheduledUnitIds, IReadOnlySet<string> OpenTaskNames,
    IReadOnlyList<User> Physicists, User Viewer, DateTime Today)
{
    /// <summary>The colleagues the viewer covers for today (Q16): their units are planned with the viewer's own, on the viewer's tasks.</summary>
    public Models.Planning.CoverSet Cover { get; init; } = Models.Planning.CoverSet.None;

    /// <summary>The site groups to choose from.</summary>
    public HealthSystemTree Groups { get; init; } = HealthSystemTree.Empty;

    /// <summary>
    /// Reads what Plan Week needs: the units in use and their schedule, the units already on the calendar, and the physicists:
    /// the viewer, and for an administrator every account named as a unit's Primary physicist. Boards opens Plan Week with it.
    /// </summary>
    public static WeekPlanInput Read(User viewer, DateTime today)
    {
        var units = EquipmentManager.GetUnits().Where(u => !u.IsRetired).ToList();
        var schedule = TestSchedule.GetSchedule(units, EquipmentManager.GetSites(), today);
        var physicists = new List<User> { viewer };
        if (viewer.IsAdministrator)
            physicists.AddRange(CalendarTaskRepository.GetUsers()
                .Where(u => u.UserId != viewer.UserId && units.Any(unit => WeekPlanner.IsPrimaryPhysicist(unit.Owner, u))));
        return new WeekPlanInput(schedule, CalendarTaskRepository.OpenTaskUnitIds(), UnitWork.OpenTaskNames(), physicists, viewer, today)
        {
            Cover = Models.Planning.WorkCoverStore.For(viewer, today),
            Groups = HealthSystemTree.Read()
        };
    }
}

/// <summary>One site of the plan: ticked to plan it, and the day it goes on (a working day of the week or Next week).</summary>
public partial class WeekPlanSiteRow : ObservableObject
{
    private readonly Action _changed;

    public WeekPlanSiteRow(WeekPlanSite site, IReadOnlyList<PlanChoice<DateTime?>> days, DateTime? suggested, Action changed)
    {
        Site = site;
        Days = days;
        _selectedDay = days.FirstOrDefault(d => d.Value == suggested) ?? days[^1];
        _changed = changed;
    }

    public WeekPlanSite Site { get; }
    public IReadOnlyList<PlanChoice<DateTime?>> Days { get; }

    /// <summary>"Cover for Dana Reyes" when a unit here is a covered colleague's (Q16), else null.</summary>
    public string? CoverText { get; init; }
    public bool IsCover => CoverText is not null;

    [ObservableProperty] private bool _isIncluded = true;
    [ObservableProperty] private PlanChoice<DateTime?> _selectedDay;

    partial void OnIsIncludedChanged(bool value) => _changed();
    partial void OnSelectedDayChanged(PlanChoice<DateTime?> value) => _changed();

    /// <summary>The units, one line: "GE Revolution (overdue), Hologic Selenia".</summary>
    public string UnitsText => string.Join(", ", Site.Units.Select(u => u.IsOverdue ? $"{u.UnitLabel} (overdue)" : u.UnitLabel));
}

/// <summary>One working day of the plan with its planned time ("Mon 15 Dec · 5.5 h of 7 h").</summary>
public sealed record WeekPlanDay(string Text, bool IsOverLimit, string? Shade = null)
{
    /// <summary>A public holiday or somebody's time off (Q14).</summary>
    public bool IsShaded => Shade is not null;
    public string Tip => Shade ?? "Planned time on this day";
}

/// <summary>
/// The Plan Week dialog: suggests site visits for a week (<see cref="WeekPlanner"/>) for one physicist's units (by Primary
/// physicist), lets the user tick sites and move them to another day, then Create Tasks adds the calendar tasks
/// (<see cref="WeekPlanner.Tasks"/>). <see cref="Result"/> is the number of tasks added.
/// </summary>
public partial class WeekPlanViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly WeekPlanInput _input;
    private bool _building;

    public WeekPlanViewModel(DialogManager dialog, WeekPlanInput input)
    {
        _dialog = dialog;
        _input = input;
        var thisMonday = WeekPlanner.MondayOf(input.Today);
        Weeks = new[] { "This week", "Next week", "In 2 weeks", "In 3 weeks" }
            .Select((label, i) => new PlanChoice<DateTime>(thisMonday.AddDays(7 * i),
                $"{label} ({thisMonday.AddDays(7 * i).ToString("MMM d", CultureInfo.CurrentCulture)})"))
            .ToList();
        Physicists = input.Physicists.Select(p => new PlanChoice<User>(p, p.DisplayName)).ToList();
        WindowChoices = new[] { 30, WeekPlanner.DefaultWindowDays, 60, 90 }.Select(d => new PlanChoice<int>(d, $"{d} days")).ToList();
        LimitChoices = new[] { 5, 6, WeekPlanner.DefaultDailyLimitMinutes / 60, 8, 9 }.Select(h => new PlanChoice<int>(h * 60, $"{h} h")).ToList();
        _week = Weeks[1];
        _physicist = Physicists.FirstOrDefault(p => p.Value.UserId == input.Viewer.UserId) ?? Physicists.FirstOrDefault();
        _window = WindowChoices[1];
        _limit = LimitChoices[2];
        GroupChoice.Use(input.Groups);
        GroupChoice.Changed += Build;
        Build();
    }

    public IReadOnlyList<PlanChoice<DateTime>> Weeks { get; }
    public IReadOnlyList<PlanChoice<User>> Physicists { get; }
    public IReadOnlyList<PlanChoice<int>> WindowChoices { get; }
    public IReadOnlyList<PlanChoice<int>> LimitChoices { get; }

    /// <summary>Plans only the sites of one site group, and of the groups in it.</summary>
    public SiteGroupChoice GroupChoice { get; } = new();

    /// <summary>Administrators plan for any physicist with units; a physicist plans their own.</summary>
    public bool CanChoosePhysicist => _input.Viewer.IsAdministrator && Physicists.Count > 1;

    [ObservableProperty] private PlanChoice<DateTime> _week;
    [ObservableProperty] private PlanChoice<User>? _physicist;
    [ObservableProperty] private PlanChoice<int> _window;
    [ObservableProperty] private PlanChoice<int> _limit;

    partial void OnWeekChanged(PlanChoice<DateTime> value) => Build();
    partial void OnPhysicistChanged(PlanChoice<User>? value) => Build();
    partial void OnWindowChanged(PlanChoice<int> value) => Build();
    partial void OnLimitChanged(PlanChoice<int> value) => Build();

    public BulkObservableCollection<WeekPlanSiteRow> Sites { get; } = new();
    public BulkObservableCollection<WeekPlanDay> Days { get; } = new();

    public bool HasSites => Sites.Count > 0;

    /// <summary>What is wrong with the chosen days (Q14, Q35); Create Tasks asks for a second press.</summary>
    public Planning.BookingCheck Booking { get; } = new();

    private Models.Planning.PlanningDays _planningDays = Models.Planning.PlanningDays.Empty;

    public string EmptyText => Physicist is null
        ? "No physicist to plan for."
        : $"No units of {Physicist.Label}{(GroupChoice.Chosen is { } group ? " in " + group : "")} are overdue or due in the next {Window.Value} days, or they are on the calendar already.";

    /// <summary>"4 sites · 12 units · 2 for next week".</summary>
    [ObservableProperty] private string _summary = string.Empty;

    [ObservableProperty] private string? _errorMessage;

    public int? Result { get; private set; }

    /// <summary>Plans the week again from the choices (a changed week, physicist, window or limit drops the user's moves).</summary>
    private void Build()
    {
        ErrorMessage = null;
        var days = WeekPlanner.WorkingDays(Week.Value, _input.Today);
        _planningDays = Models.Planning.PlanningDays.Empty;
        Attempt(() => _planningDays = Models.Planning.PlanningDays.Read(Week.Value, Week.Value.AddDays(6)));
        var dayChoices = days.Select(d => new PlanChoice<DateTime?>(d, d.ToString("ddd MMM d", CultureInfo.CurrentCulture) + DayNote(d)))
            .Append(new PlanChoice<DateTime?>(null, "Next week")).ToList();
        var physicist = Physicist?.Value;
        var units = physicist is null
            ? new List<DueItem>()
            : _input.Schedule.Where(i => GroupChoice.Keep(i.Unit.SiteID)
                && (WeekPlanner.IsPrimaryPhysicist(i.Unit.Owner, physicist) || physicist.UserId == _input.Viewer.UserId && _input.Cover.Covers(i.Unit.Owner))).ToList();
        var plan = WeekPlanner.Plan(units, Week.Value, _input.Today, Window.Value, Limit.Value,
            i => i.Unit.id is { } id && _input.ScheduledUnitIds.Contains(id) || _input.OpenTaskNames.Contains(i.TaskName));
        _building = true;
        Sites.ReplaceAll(plan.Select(e => new WeekPlanSiteRow(e.Site, dayChoices, e.Day, Recount)
        {
            CoverText = e.Site.Units.Select(u => _input.Cover.MarkFor(u.Unit.Owner)).FirstOrDefault(m => m is not null)
        }));
        _building = false;
        OnPropertyChanged(nameof(HasSites));
        OnPropertyChanged(nameof(EmptyText));
        Recount();
    }

    /// <summary>" (holiday)" or " (away)" beside a day the physicist should not be booked on.</summary>
    private string DayNote(DateTime day) => _planningDays.HolidayOn(day) is not null ? " (holiday)"
        : Physicist?.Value.UserId is { } id && _planningDays.IsAway(id, day) ? " (away)" : string.Empty;

    /// <summary>The time planned per day and the summary, after a tick or a move.</summary>
    private void Recount()
    {
        if (_building) return;
        var chosen = Sites.Where(s => s.IsIncluded).ToList();
        var days = Sites.FirstOrDefault()?.Days.Where(d => d.Value is not null) ?? Enumerable.Empty<PlanChoice<DateTime?>>();
        Days.ReplaceAll(days.Select(d =>
        {
            var minutes = chosen.Where(s => s.SelectedDay.Value == d.Value).Sum(s => s.Site.Minutes);
            return new WeekPlanDay($"{d.Label} · {WeekPlanner.HoursText(minutes)}", minutes > Limit.Value, _planningDays.TextFor(d.Value!.Value));
        }));
        Booking.Show(Physicist is not { } person ? Array.Empty<Models.Planning.Booking>()
            : chosen.Where(s => s.SelectedDay.Value is not null)
                .Select(s => Models.Planning.Booking.Visit(person.Value, s.Site.SiteId, s.Site.Units.Select(u => u.Unit.id).OfType<int>().ToList(), s.SelectedDay.Value!.Value)).ToList());
        var later = chosen.Count(s => s.SelectedDay.Value is null);
        Summary = string.Join(" · ", new[]
        {
            chosen.Count.Plural("site"), chosen.Sum(s => s.Site.Units.Count).Plural("unit"),
            later > 0 ? $"{later} for next week" : null
        }.Where(s => s is not null));
        CreateTasksCommand.NotifyCanExecuteChanged();
    }

    private bool CanCreateTasks() => Physicist is not null && Sites.Any(s => s.IsIncluded && s.SelectedDay.Value is not null);

    /// <summary>Adds a "Site visit" task per ticked site on its day, and a linked "Test due" task per unit, assigned to the physicist.</summary>
    [RelayCommand(CanExecute = nameof(CanCreateTasks))]
    private void CreateTasks()
    {
        ErrorMessage = null;
        if (Physicist is not { } physicist) return;
        if (Booking.Stops())
        {
            ErrorMessage = Planning.BookingCheck.SaveAgain;
            return;
        }

        var tasks = WeekPlanner.Tasks(Sites.Where(s => s.IsIncluded).Select(s => new WeekPlanEntry(s.Site, s.SelectedDay.Value)), physicist.Value);
        var added = 0;
        ErrorMessage = Attempt(() =>
        {
            foreach (var task in tasks)
            {
                CalendarTaskRepository.SaveTask(task, Array.Empty<TaskAttachment>(), Array.Empty<int>(), _input.Viewer);
                added++;
            }
        }, "Could not add the tasks to the calendar.");
        if (ErrorMessage is not null)
        {
            if (added > 0) ErrorMessage += $" {added.Plural("task")} were added before the error.";
            return;
        }

        Result = added;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel()
    {
        Result = null;
        _dialog.Close(this);
    }
}
