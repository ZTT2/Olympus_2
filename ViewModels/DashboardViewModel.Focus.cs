using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Dashboard;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Dashboard's focus cards (ideas wave): the Next visit card (DSH.01), the readiness check of the planned visits (DSH.02), My day
/// (DSH.15: a Today toggle that shows the day's route, tasks and what is overdue and yours in place of the headline) and Do next
/// (DSH.06: one ranked list of what to do now, each with its reason and one action). Reads only.
/// </summary>
public partial class DashboardViewModel
{
    /* ===== Next visit and visit readiness (DSH.01, DSH.02) ===== */

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NextVisit), nameof(HasNextVisit), nameof(HasVisitToday), nameof(PrimaryActionText), nameof(PrimaryActionIcon), nameof(LaterVisits), nameof(HasLaterVisits))]
    private VisitPlanning _visitPlanning = VisitPlanning.None;

    public NextVisitInfo? NextVisit => VisitPlanning.Next;

    public bool HasNextVisit => NextVisit is not null && CurrentUser.CanUsePhysicistApplications;

    /// <summary>True when the next planned visit is scheduled for today.</summary>
    public bool HasVisitToday => HasNextVisit && NextVisit?.Visit.StartAt.Date == DateTime.Today;

    /// <summary>Context-aware Dashboard header primary action.</summary>
    public string PrimaryActionText => HasVisitToday ? "Start Next Visit" : "Open Site Workspace";

    public string PrimaryActionIcon => HasVisitToday ? "Play" : "Hospital";

    [RelayCommand]
    private void RunPrimaryAction()
    {
        if (HasVisitToday) StartNextVisit();
        else OpenWorkspaceCommand.Execute(null);
    }

    /// <summary>"Today 09:00 · Cedar Ridge".</summary>
    public string NextVisitTitle => NextVisit is { } n ? $"{n.Visit.WhenText(DateTime.Today)} · {n.Visit.SiteText}" : string.Empty;

    /// <summary>The planned visits after the next one, each with its readiness (DSH.02).</summary>
    public IReadOnlyList<VisitReadinessCheck> LaterVisits => VisitPlanning.Upcoming.Skip(1).ToList();

    public bool HasLaterVisits => LaterVisits.Count > 0 && CurrentUser.CanUsePhysicistApplications;

    private void LoadVisitPlanning(OverviewInputs inputs)
    {
        var user = CurrentUser;
        if (!user.CanUsePhysicistApplications) return;
        var group = GroupChoice.Sites;
        _ = Loading.RunHeavy("your planned visits", () => DashboardVisits.Read(user, inputs.Data.Units, inputs.Data.Sites, inputs.Schedule, DateTime.Now, group), planning =>
        {
            VisitPlanning = planning;
            LoadForecasts(planning, inputs.Data.Sites);
            OnPropertyChanged(nameof(NextVisitTitle));
            ShowNextActions();
        });
    }

    /// <summary>Start Survey: the Site Workspace on the visit's site with Start Visit (DSH.01).</summary>
    [RelayCommand]
    private void StartNextVisit()
    {
        if (NextVisit?.Visit is not { } visit || !SiteWorkspaceNavigator.IsAvailable) return;
        SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.StartVisit(visit.SiteId) with { ReturnLabel = ReturnLabel });
    }

    /// <summary>A planned visit's site in the Site Workspace (the Next visit card's Open Site, a readiness row).</summary>
    [RelayCommand]
    private void OpenVisitSite(UpcomingVisit? visit)
    {
        visit ??= NextVisit?.Visit;
        if (visit is null || !SiteWorkspaceNavigator.IsAvailable) return;
        SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.Site(visit.SiteId, WorkspaceTabKind.Units) with { ReturnLabel = ReturnLabel });
    }

    /* ===== My day (DSH.15) ===== */

    /// <summary>The Today toggle: My day in place of the headline and tiles (kept per account).</summary>
    public bool IsMyDay
    {
        get => _state.MyDay;
        set
        {
            if (_state.MyDay == value) return;
            _state.MyDay = value;
            SaveLayout();
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowsHeadline));
            OnPropertyChanged(nameof(IsOverviewSection));
            if (value && _inputs is { } inputs) LoadMyDay(inputs);
        }
    }

    /// <summary>The headline and tiles show: not on the first run and not in My day.</summary>
    public bool ShowsHeadline => !IsFirstRun && !IsMyDay;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMyDayRoute), nameof(HasMyDayOverdue), nameof(HasMyDayToday), nameof(HasMyOverdueUnits))]
    private MyDayPlan? _myDay;

    public bool HasMyOverdueUnits => MyDay is { OverdueUnits: > 0 };

    public bool HasMyDayRoute => MyDay?.HasRoute == true;
    public bool HasMyDayOverdue => MyDay is { Overdue.Count: > 0 };
    public bool HasMyDayToday => MyDay is { Today.Count: > 0 };

    private void LoadMyDay(OverviewInputs inputs)
    {
        var user = CurrentUser;
        if (!IsMyDay || user.UserId is not { } me) return;
        var name = user.DisplayName.Trim();
        var overdueUnits = name.Length == 0 ? 0
            : inputs.Schedule.Count(d => d.IsOverdue && (string.Equals(d.Unit.Owner?.Trim(), name, StringComparison.OrdinalIgnoreCase) || inputs.Cover.Covers(d.Unit.Owner)));
        _ = Loading.RunHeavy("your day", () =>
        {
            var now = DateTime.Now;
            var today = CalendarTaskRepository.GetTasksInRange(now.Date, now.Date, user).Where(t => t.AssignedUserId == me).ToList();
            var covered = CalendarTaskRepository.CoveredTasks(inputs.Cover, now).ToList();
            today.AddRange(covered.Where(t => t.IsScheduled && t.StartAt < now.Date.AddDays(1) && t.EndAt > now.Date));
            var late = CalendarTaskRepository.GetTasksAssignedTo(me, now).Concat(covered).Where(t => t.EndAt >= now.Date.AddDays(-Models.Dashboard.MyDay.OverdueDays));
            return Models.Dashboard.MyDay.Build(today, late, inputs.Data.Sites, overdueUnits, now);
        }, plan => MyDay = plan);
    }

    /// <summary>A line of My day: its task on Boards (where tasks are opened and edited).</summary>
    [RelayCommand]
    private void OpenMyDayItem(MyDayItem? item)
    {
        if (item?.TaskId is { } id && BoardsNavigator.IsAvailable) BoardsNavigator.OpenTask(id);
        else if (item?.SiteId is { } site && SiteWorkspaceNavigator.IsAvailable) SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.Site(site) with { ReturnLabel = ReturnLabel });
    }

    /// <summary>My day's overdue units: the Equipment Manager's overdue list on My units.</summary>
    [RelayCommand]
    private void OpenMyOverdueUnits()
    {
        if (Scopes.FirstOrDefault(s => s.Label == DashboardScope.MyUnitsLabel) is { } mine) SelectedScope = mine;
        OpenTile(TileRow.FirstOrDefault(t => t.Key == "Overdue") ?? new DashboardTile("Overdue", "", 0, "", "", ""));
    }

    /* ===== Do next (DSH.06) ===== */

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNextActions), nameof(ShownNextActions), nameof(HasMoreNextActions), nameof(MoreNextActionsText))]
    private IReadOnlyList<NextAction> _nextActions = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownNextActions), nameof(HasMoreNextActions), nameof(MoreNextActionsText))]
    private bool _showAllNextActions;

    public bool HasNextActions => NextActions.Count > 0 && CurrentUser.CanUsePhysicistApplications;

    public IReadOnlyList<NextAction> ShownNextActions => ShowAllNextActions ? NextActions : NextActions.Take(Models.Dashboard.NextActions.Shown).ToList();

    public bool HasMoreNextActions => !ShowAllNextActions && NextActions.Count > Models.Dashboard.NextActions.Shown;

    public string MoreNextActionsText => $"Show all {NextActions.Count}";

    [RelayCommand]
    private void ShowAllActions() => ShowAllNextActions = true;

    /// <summary>Ranks what this refresh read so far; called again as each read lands.</summary>
    private void ShowNextActions()
    {
        if (_inputs is not { } inputs || !CurrentUser.CanUsePhysicistApplications)
        {
            NextActions = [];
            return;
        }
        var today = inputs.Today;
        var list = new List<NextAction>();
        foreach (var item in ClientRequestRows)
            if (item.Request is { } r)
                list.Add(Models.Dashboard.NextActions.ClientRequest(r.Id, r.Title, inputs.Data.Sites.FirstOrDefault(s => s.SiteID == r.SiteId)?.Name ?? "A site",
                    Math.Max(0, (today - r.CreatedDate.Date).Days), r.SiteId));
        list.AddRange(DownMarkActions(today));
        list.AddRange(KeyActions(today));
        foreach (var check in VisitPlanning.Upcoming)
        foreach (var line in check.Lines.Where(l => l.IsProblem))
            list.Add(Models.Dashboard.NextActions.Readiness(check.Visit, line, today));
        if (Models.Compliance.ComplianceAttention.Read(Olympus_2.Data.GlobalConfig.currentUser, inputs.Data.Sites.Select(s => s.SiteID).OfType<int>(), today) is { Total: > 0 } compliance) list.Add(Models.Dashboard.NextActions.Compliance(compliance));
        foreach (var deadline in RegulatoryDeadlines.Where(d => d.DaysLeft <= RegulatoryClock.SoonDays))
            list.Add(Models.Dashboard.NextActions.Regulatory(deadline));
        foreach (var review in ReviewsForMe)
            list.Add(Models.Dashboard.NextActions.Review(review.SessionId, review.UnitLabel, Math.Max(0, (today - review.RequestedDate.Date).Days), review.SiteId,
                review.UnitId));
        if (Turnaround is { } t)
            foreach (var report in t.Waiting.Where(w => w.DaysWaiting > t.TargetDays))
                list.Add(Models.Dashboard.NextActions.ReportToSign(report, t.TargetDays));
        foreach (var row in DraftRows.Where(d => d.IsStale))
            list.Add(Models.Dashboard.NextActions.StaleDraft(row.Draft.SessionId, row.Draft.UnitLabel, row.Draft.SiteName, row.AgeDays, row.Draft.SiteId, row.Draft.UnitId));
        if (IsAdmin && _awaitingApproval > 0 && !GroupChoice.IsActive) list.Add(Models.Dashboard.NextActions.ApproveTasks(_awaitingApproval));
        if (Overview is { } o)
            foreach (var site in o.SitesNeedingAttention.Where(s => s.Overdue > 0).Take(5))
                list.Add(Models.Dashboard.NextActions.OverdueSite(site.SiteId, site.Name, site.Overdue));
        foreach (var week in _capacity.Where(c => c.IsOver))
            list.Add(Models.Dashboard.NextActions.OverloadedWeek(week));
        if (SiteWaiting is { } waiting)
        {
            var units = inputs.Data.Units.Where(u => u.id is not null).GroupBy(u => u.id!.Value).ToDictionary(g => g.Key, g => g.First());
            var sites = inputs.Data.Sites.Where(s => s.SiteID is not null).GroupBy(s => s.SiteID!.Value).ToDictionary(g => g.Key, g => g.First().Name);
            foreach (var item in waiting.Items.Where(i => i.DaysWaiting >= WaitingOnSites.LongDays))
            {
                var unit = units.GetValueOrDefault(item.Issue.UnitId);
                list.Add(Models.Dashboard.NextActions.WaitingOnSite(item, unit is null ? "a unit" : Units.MakeModelLabel(unit),
                    unit?.SiteID is { } s ? sites.GetValueOrDefault(s) : null) with { SiteId = unit?.SiteID });
            }
        }
        NextActions = Models.Dashboard.NextActions.Rank(list);
    }

    /// <summary>Keys and badges past their due-back day (B3.01), for staff who may change records.</summary>
    private static IEnumerable<NextAction> KeyActions(DateTime today) =>
        Olympus_2.Models.ClientAccess.CanEdit(Olympus_2.Data.GlobalConfig.currentUser)
            ? Olympus_2.Models.SiteKeys.Overdue(today).Select(p => Models.Dashboard.NextActions.KeyOverdue(p.Key.Id, p.Key.Label, p.Key.HolderName, p.Site, p.Key.DaysOverdue(today), p.Key.SiteId))
            : [];

    private int _awaitingApproval;

    private void LoadAwaitingApproval()
    {
        if (!IsAdmin) return;
        _ = Loading.RunHeavy("the tasks to approve", CalendarTaskRepository.CountAwaitingApproval, n =>
        {
            _awaitingApproval = n;
            ShowNextActions();
        });
    }

    /// <summary>A Do next line's action: the record it names, where it is worked on.</summary>
    [RelayCommand]
    private void DoNextAction(NextAction? action)
    {
        if (action is null) return;
        var workspace = SiteWorkspaceNavigator.IsAvailable;
        switch (action.Kind)
        {
            case NextActionKind.ClientRequest when _requestItems.FirstOrDefault(r => r.Request?.Id == action.Id) is { } request && workspace:
                OpenClientRequest(request);
                break;
            case NextActionKind.UnitDown when DownMarkRows.FirstOrDefault(r => r.Status.Mark.Id == action.Id) is { } mark:
                AnswerDownMark(mark);
                break;
            case NextActionKind.Review or NextActionKind.ReportToSign or NextActionKind.StaleDraft when action is { Id: { } session, UnitId: { } unit }:
                if (action.SiteId is { } s && workspace)
                    SiteWorkspaceNavigator.Open((action.Kind == NextActionKind.ReportToSign
                        ? SiteWorkspaceRequest.SignTest(s, unit, session)
                        : SiteWorkspaceRequest.Test(s, unit, session)) with { ReturnLabel = ReturnLabel });
                else OpenRequested?.Invoke(DashboardDestination.ExistingTest(action.SiteId, unit, session));
                break;
            case NextActionKind.ApproveTasks or NextActionKind.OverloadedWeek when BoardsNavigator.IsAvailable:
                if (action.Day is { } week) BoardsNavigator.OpenWeek(week);
                else BoardsNavigator.PlanWeek(null);
                break;
            case NextActionKind.WaitingOnSite when action is { SiteId: { } site, Id: { } issue } && workspace:
                SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.FollowUp(site, action.UnitId, issue) with { ReturnLabel = ReturnLabel });
                break;
            case NextActionKind.KeyOverdue when action.SiteId is { } keySite && workspace:
                SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.Site(keySite) with { ReturnLabel = ReturnLabel });
                break;
            case NextActionKind.Compliance:
                OpenRequested?.Invoke(new DashboardDestination(Olympus_2.Data.ApplicationPageNames.Compliance));
                break;
            case NextActionKind.RegulatoryDeadline when action.SiteId is { } site && workspace:
                SiteWorkspaceNavigator.Open((action.Id is { } doc ? SiteWorkspaceRequest.Document(site, doc)
                    : action.UnitId is { } u ? SiteWorkspaceRequest.UnitRow(site, u) : SiteWorkspaceRequest.Site(site)) with { ReturnLabel = ReturnLabel });
                break;
            default:
                if (action.SiteId is { } any && workspace)
                    SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.Site(any, WorkspaceTabKind.Units) with { ReturnLabel = ReturnLabel });
                break;
        }
    }
}
