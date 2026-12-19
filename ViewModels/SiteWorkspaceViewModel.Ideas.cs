using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Site Workspace ideas of the small and medium round: the site's access and rules card (SWS.02), pinned unit notes (SWS.03),
/// Copy Summary (SWS.04), the site's own test rules (SWS.07), the due forecast strip (SWS.08) and the Units tab's trend column
/// (SWS.10).
/// </summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>The months the site Overview's forecast strip shows (SWS.08).</summary>
    public const int ForecastMonths = 12;

    private bool _ideaDialogsRegistered;
    private DateTime? _forecastMonth;

    /// <summary>The pinned notes of the shown unit, as banners under its header (SWS.03).</summary>
    [ObservableProperty] private IReadOnlyList<PinnedNoteRow> _pinnedNoteRows = Array.Empty<PinnedNoteRow>();

    public bool HasPinnedNotes => PinnedNoteRows.Count > 0;

    /// <summary>The unit's lifecycle strip on its Overview (SWS.09); null on a site's record.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasLifecycle))]
    private LifecycleStripData? _lifecycle;

    public bool HasLifecycle => Lifecycle is { HasMarkers: true };

    private static LifecycleStripData? BuildLifecycle(WorkspaceRecordData r) => r.Unit is { } unit
        ? LifecycleStrip.Build(TimelineOf(r, unit).Select(e => (e.When, e.Step, e.What)), r.Today)
        : null;

    partial void OnPinnedNoteRowsChanged(IReadOnlyList<PinnedNoteRow> value) => OnPropertyChanged(nameof(HasPinnedNotes));

    /// <summary>Whether the Units tab shows each unit's trend (SWS.10), kept per user.</summary>
    public bool ShowUnitTrends { get; private set; } = SiteWorkspaceViewStore.LoadShowUnitTrends();

    private void RegisterIdeaDialogs()
    {
        if (_ideaDialogsRegistered) return;
        _ideaDialogsRegistered = true;
        UnitTabDialogs.Ensure<SiteAccessEditorView, SiteAccessEditorViewModel>(Dialog);
        UnitTabDialogs.Ensure<SiteTestRulesEditorView, SiteTestRulesEditorViewModel>(Dialog);
        UnitTabDialogs.Ensure<SiteKeysView, SiteKeysViewModel>(Dialog);
        UnitTabDialogs.Ensure<LoneWorkerView, LoneWorkerViewModel>(Dialog);
        UnitTabDialogs.Ensure<UnitDowntimeView, UnitDowntimeViewModel>(Dialog);
        UnitTabDialogs.Ensure<DecisionNoteView, DecisionNoteViewModel>(Dialog);
        UnitTabDialogs.Ensure<ReportEmailView, ReportEmailViewModel>(Dialog);
        UnitTabDialogs.Ensure<VisitCompareView, VisitCompareViewModel>(Dialog);
        UnitTabDialogs.Ensure<VisitPlannerView, VisitPlannerViewModel>(Dialog);
    }

    // ---- Units tab columns (SWS.10) ----

    private IReadOnlyList<WorkspaceColumn> UnitColumns()
    {
        var columns = new List<WorkspaceColumn> { new("Unit"), new("Room", 90), new("Next due", 180), new("Open", 60) };
        if (ShowUnitTrends) columns.Add(new WorkspaceColumn("Trend", 90));
        return columns;
    }

    private IEnumerable<WorkspaceCell> UnitIdeaCells(WorkspaceRecordData r, Units unit)
    {
        if (!ShowUnitTrends) yield break;
        yield return unit.id is { } id && r.Trends.TryGetValue(id, out var trend) && trend.HasPoints
            ? WorkspaceCell.Trend(trend.PassRates, trend.Tip, trend.IsFalling)
            : new WorkspaceCell("—");
    }

    private void ToggleUnitTrends()
    {
        ShowUnitTrends = !ShowUnitTrends;
        SiteWorkspaceViewStore.SaveShowUnitTrends(ShowUnitTrends);
        ReloadRecord();
    }

    // ---- Pinned notes (SWS.03) ----

    /// <summary>The unit's pinned notes as a details-pane section (nothing when it has none).</summary>
    private static IEnumerable<WorkspaceSection> NoteSections(WorkspaceRecordData r, Units unit)
    {
        foreach (var section in DowntimeSections(r, unit)) yield return section;
        var notes = UnitNotes.Of(r.PinnedNotes, unit.id);
        if (notes.Count == 0) yield break;
        yield return new WorkspaceSection("Pinned notes", notes.Select(n => $"{n.Body} ({n.Byline})").ToList());
    }

    private IReadOnlyList<PinnedNoteRow> BuildPinnedNoteRows(WorkspaceRecordData r)
    {
        if (r.Unit is null) return Array.Empty<PinnedNoteRow>();
        var user = GlobalConfig.currentUser;
        return UnitNotes.Of(r.PinnedNotes, r.Unit.id).Select(n => new PinnedNoteRow(n.Body, n.Byline,
            user is not null && ClientAccess.CanEdit(user) && (user.IsAdministrator || n.AuthorId == user.UserId)
                ? new RelayCommand(() => Unpin(n.Id))
                : null)).ToList();
    }

    private void PinNote(Units unit)
    {
        if (unit.id is not { } unitId || GlobalConfig.currentUser is not { } user) return;
        RegisterIdeaDialogs();
        Dialog.CreateDialog(new DecisionNoteViewModel(Dialog, "Pin Note", Units.MakeModelLabel(unit),
                $"A short warning for whoever tests this unit next, at most {UnitNotes.MaxLength} characters. It shows on the unit's record, the site's Overview and during a test.",
                "Pin Note", "Could not pin the note.", text => UnitNotes.Pin(unitId, text, user)))
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                ReloadRecord();
                NotifyUser("Pinned notes", "Note pinned");
            })
            .Show();
    }

    private void Unpin(long noteId)
    {
        if (GlobalConfig.currentUser is not { } user) return;
        if (Try("Pinned notes", () => UnitNotes.Unpin(noteId, user), failure: "Could not unpin the note."))
        {
            ReloadRecord();
            NotifyUser("Pinned notes", "Note unpinned");
        }
    }

    /// <summary>The site Overview's Pinned notes card: every unit's notes, newest first.</summary>
    private OverviewCard? PinnedNotesCard(WorkspaceRecordData r)
    {
        if (r.Unit is not null || r.PinnedNotes.Count == 0) return null;
        var units = r.Units.Where(d => d.Unit.id is not null).ToDictionary(d => d.Unit.id!.Value, d => d.Unit);
        var items = r.PinnedNotes.Where(n => units.ContainsKey(n.EntityId)).Take(4).Select(n =>
        {
            var unit = units[n.EntityId];
            return new OverviewItem(n.Body, $"{Units.MakeModelLabel(unit)} · {n.Byline}", WorkspaceBadge.Of(StatusBadgeCell.Warning, "Pinned"),
                new RelayCommand(() => OpenUnit(unit)));
        }).ToList();
        return items.Count == 0 ? null : ListCard("Pinned notes", r.PinnedNotes.Count.Plural("pinned note"), items, "", null);
    }

    // ---- Copy Summary (SWS.04) ----

    private void CopySummary(WorkspaceRecordData r, Units unit)
    {
        var text = UnitSummaryText.Build(unit, r.Site.Name, r.Units.FirstOrDefault(d => d.Unit.id == unit.id));
        _ = TryAsync("Copy Summary", async () =>
        {
            var clipboard = ImageSeriesPicker.MainTopLevel()?.Clipboard;
            if (clipboard is null)
            {
                NotifyUser("Copy Summary", "The clipboard is not available.", success: false);
                return;
            }

            await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, text);
            NotifyUser("Copy Summary", "Unit summary copied");
        }, failure: "Could not copy the summary.");
    }

    // ---- Access and rules (SWS.02) ----

    private OverviewCard? AccessCard(WorkspaceRecordData r)
    {
        if (r.Unit is not null || !ClientAccess.CanEdit(GlobalConfig.currentUser)) return null;
        var lines = r.Access.Lines();
        return new OverviewCard("Access and rules", lines.Count == 0 ? "not entered" : lines.Count.Plural("note"), Array.Empty<OverviewItem>(),
            lines.Select(l => new WorkspaceFact(l.Label, l.Value)).ToList(), Array.Empty<ActivityEvent>(),
            "No access notes yet: parking, badge, PPE, MRI rules, door codes.",
            new RelayCommand(() => EditAccess(r)), ViewAllText: lines.Count == 0 ? "Add" : "Edit");
    }

    private void EditAccess(WorkspaceRecordData r)
    {
        RegisterIdeaDialogs();
        Dialog.CreateDialog(new SiteAccessEditorViewModel(Dialog, r.Site, r.Access))
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                ReloadRecord();
                NotifyUser("Access and Rules", "Saved");
            })
            .Show();
    }

    // ---- Site test rules (SWS.07) ----

    private void EditTestRules(WorkspaceRecordData r)
    {
        RegisterIdeaDialogs();
        Dialog.CreateDialog(new SiteTestRulesEditorViewModel(Dialog, r.Site, r.TestRules, r.AllSiteUnits.Select(u => u.Modality)))
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                ReloadRecord();
                NotifyUser("Test Intervals and Rules", "Saved: the due dates follow the new rules");
            })
            .Show();
    }

    // ---- Due forecast strip (SWS.08) ----

    /// <summary>
    /// The site's Next due card with a bar per month for the next year (shared block #12): how many units fall due; a crunch month
    /// (above one and a half times the average of the busy months) is marked. A click on a month lists its units.
    /// </summary>
    private OverviewCard ForecastCard(WorkspaceRecordData r, OverviewCard nextDue)
    {
        var forecast = DueForecast.Build(r.Units, _ => r.Site.Name ?? "Site", r.Today, ForecastMonths);
        var busiest = Math.Max(1, forecast.Max(m => m.Units));
        var busy = forecast.Where(m => m.Units > 0).ToList();
        var average = busy.Count == 0 ? 0 : busy.Average(m => m.Units);
        var selected = _forecastMonth is { } chosen && forecast.Any(m => m.Month == chosen) ? chosen : (DateTime?)null;
        var cells = forecast.Select(m => new ForecastCell(m.Month.ToString("MMM", CultureInfo.CurrentCulture), m.Units,
            busiest, m.Units >= 2 && m.Units > average * 1.5, m.Month == selected,
            $"{m.Month.ToString("MMMM yyyy", CultureInfo.CurrentCulture)}: {m.Units.Plural("unit")} due, about {m.Hours:0.#} h",
            new RelayCommand(() => ChooseForecastMonth(m.Month)))).ToList();
        if (selected is not { } month) return nextDue with { Months = cells };

        var end = month.AddMonths(1);
        var dueIn = r.Units.Where(d => d.Unit.IsInService && d.IntervalMonths is > 0 && DueInMonth(d, month, end, r.Today)).ToList();
        var items = dueIn.Select(d => new OverviewItem(Units.MakeModelLabel(d.Unit), UnitLine(d.Unit), DueBadge(d),
            Go(WorkspaceTabKind.Units, UnitKey(d.Unit)))).ToList();
        return nextDue with
        {
            Meta = $"{month.ToString("MMMM", CultureInfo.CurrentCulture)}: {dueIn.Count.Plural("unit")}",
            Items = items, Months = cells, EmptyText = "No unit falls due that month."
        };
    }

    /// <summary>True when the unit falls due in the month (counting repeats of its interval; overdue counts in the first month).</summary>
    internal static bool DueInMonth(DueItem d, DateTime month, DateTime end, DateTime today)
    {
        var first = new DateTime(today.Year, today.Month, 1);
        var due = d.State == DueState.NeverTested || d.NextDue is null || d.NextDue < first ? first : d.NextDue.Value;
        while (due < end)
        {
            if (due >= month) return true;
            if (d.IntervalMonths is not > 0) return false;
            due = due.AddMonths(d.IntervalMonths.Value);
        }

        return false;
    }

    private void ChooseForecastMonth(DateTime month)
    {
        _forecastMonth = _forecastMonth == month ? null : month;
        if (_record is { } r) BuildOverview(r);
    }

    // ---- Document expiry (SWS.13) ----

    /// <summary>The Documents card with the expired and soon-to-expire documents first.</summary>
    private OverviewCard DocumentsCard(WorkspaceRecordData r, OverviewCard documents)
    {
        var due = SiteDocumentReminders.Due(r.Documents, r.Today);
        if (due.Count == 0) return documents;
        var items = due.Select(d => new OverviewItem(d.Title ?? "Document", $"{d.DocumentType} · expires {d.ExpiryDate?.ToIsoDay()}",
                WorkspaceBadge.Of(d.ExpiryStateOn(r.Today) == DocumentExpiryState.Expired ? StatusBadgeCell.Fail : StatusBadgeCell.Warning,
                    SiteDocumentExpiry.Text(d.ExpiryDate, r.Today)), Go(WorkspaceTabKind.Documents, DocumentKey(d))))
            .Concat(documents.Items).Take(3).ToList();
        return documents with { Meta = $"{due.Count} expiring · {r.Documents.Count.Plural("document")}", Items = items };
    }

    /// <summary>The site header's chip for documents that need renewing.</summary>
    private static IEnumerable<WorkspaceBadge> DocumentBadges(WorkspaceRecordData r, Action go)
    {
        if (r.Unit is not null) yield break;
        var due = SiteDocumentReminders.Due(r.Documents, r.Today);
        if (due.Count == 0) yield break;
        var expired = due.Count(d => d.ExpiryStateOn(r.Today) == DocumentExpiryState.Expired);
        yield return expired > 0
            ? WorkspaceBadge.Of(StatusBadgeCell.Fail, $"{expired.Plural("document")} expired", go)
            : WorkspaceBadge.Of(StatusBadgeCell.Warning, $"{due.Count.Plural("document")} expiring", go);
    }

    private void AddExpiryReminders(WorkspaceRecordData r)
    {
        if (GlobalConfig.currentUser is not { } user) return;
        var added = 0;
        if (Try("Expiry Reminders", () => added = SiteDocumentReminders.Add(r.Documents, r.Site.Name, r.Today, user),
                failure: "Could not add the reminders."))
            NotifyUser("Expiry Reminders", added == 0
                ? "Every expiring document already has its reminder on the calendar."
                : $"{added.Plural("reminder")} added to your calendar, {SiteDocumentReminders.LeadDays} days before each expiry");
    }

    // ---- Offline pack (SWS.20, shared block #24) ----

    /// <summary>True while Prepare Offline Pack runs (the action is not offered twice).</summary>
    private bool _preparingPack;

    /// <summary>The site header's chip for the last offline pack prepared on this computer.</summary>
    private static IEnumerable<WorkspaceBadge> OfflinePackBadges(WorkspaceRecordData r)
    {
        if (r.Unit is not null || r.Site.SiteID is not { } id || Services.OfflinePack.OfflinePacks.Last(id) is not { } last) yield break;
        var text = $"Offline pack {(last.IsReady ? "ready" : "incomplete")} · {last.PreparedAt.ToIsoDay()}";
        yield return WorkspaceBadge.Of(last.IsReady ? StatusBadgeCell.Neutral : StatusBadgeCell.Warning, text);
    }

    private async System.Threading.Tasks.Task PrepareOfflinePack(WorkspaceRecordData r)
    {
        if (_preparingPack || r.Site.SiteID is not { } siteId) return;
        _preparingPack = true;
        try
        {
            NotifyUser("Offline Pack", "Preparing: syncing, then fetching the site's files and image series…");
            var scope = new Services.OfflinePack.OfflinePackScope(siteId, r.Site.Name.TextOr("Site"),
                r.AllSiteUnits.Where(u => u.id is not null && !u.IsRetired).Select(u => u.id!.Value).ToList(),
                r.AllSiteUnits.Select(u => u.Modality).OfType<string>().Distinct().ToList(), r.Today);
            await TryAsync("Offline Pack", async () =>
            {
                var result = await Services.OfflinePack.OfflinePacks.PrepareAsync(scope);
                NotifyUser("Offline Pack", (result.IsReady ? "Ready for the visit. " : "Prepared with gaps. ") + result.Summary.Replace(Environment.NewLine, " · "),
                    success: result.IsReady);
                ReloadRecord();
            }, failure: "Could not prepare the offline pack.");
        }
        finally
        {
            _preparingPack = false;
        }
    }

    // ---- Hooks from the record builders ----

    /// <summary>The extra cards of a site's Overview, after the standard ones.</summary>
    private (IReadOnlyList<OverviewCard> Left, IReadOnlyList<OverviewCard> Right) WithIdeaCards(WorkspaceRecordData r,
        IReadOnlyList<OverviewCard> left, IReadOnlyList<OverviewCard> right)
    {
        var l = left.ToList();
        var rr = right.ToList();
        var nextDueAt = l.FindIndex(c => c.Title == "Next due tests");
        if (nextDueAt >= 0) l[nextDueAt] = ForecastCard(r, l[nextDueAt]);
        var documentsAt = l.FindIndex(c => c.Title == "Documents");
        if (documentsAt >= 0) l[documentsAt] = DocumentsCard(r, l[documentsAt]);
        if (PinnedNotesCard(r) is { } pinned) l.Insert(0, pinned);
        if (AccessCard(r) is { } access) rr.Insert(Math.Min(1, rr.Count), access);
        if (KeysCard(r) is { } keys) rr.Insert(Math.Min(2, rr.Count), keys);
        if (DowntimeCard(r) is { } downtime) rr.Insert(Math.Min(3, rr.Count), downtime);
        if (AgreementCard(r) is { } agreement) rr.Insert(0, agreement);
        if (RatingsCard(r) is { } ratings) rr.Insert(Math.Max(0, rr.Count - 1), ratings);   // above Activity
        return (l, rr);
    }

    /// <summary>The extra ⋯ menu actions of a unit's record.</summary>
    private IEnumerable<WorkspaceAction> UnitIdeaActions(WorkspaceRecordData r, Units unit)
    {
        yield return WorkspaceAction.Of("Copy Summary", () => CopySummary(r, unit));
        if (ClientAccess.CanEdit(GlobalConfig.currentUser)) yield return WorkspaceAction.Of("Pin Note…", () => PinNote(unit));
        if (ClientAccess.CanEdit(GlobalConfig.currentUser)) yield return WorkspaceAction.Of("Unit Downtime…", () => OpenDowntime(r));
        if (RemindMeAction(ReminderKind.Unit, "Units", unit.id, Units.MakeModelLabel(unit)) is { } remind) yield return remind;
        if (WatchAction(unit.id, null, "Unit") is { } watch) yield return watch;
    }

    /// <summary>The extra ⋯ menu actions of a site's record.</summary>
    private IEnumerable<WorkspaceAction> SiteIdeaActions(WorkspaceRecordData r)
    {
        if (RemindMeAction(ReminderKind.Site, "Sites", r.Site.SiteID, r.Site.Name ?? "Site") is { } remind) yield return remind;
        if (WatchAction(null, r.Site.SiteID, "Site") is { } watch) yield return watch;
        if (GlobalConfig.currentUser is { AccessLevel: not AccessLevels.Client })
            yield return WorkspaceAction.Of("Directions…", () => Planning.DirectionsViewModel.Show(Dialog, r.Site));
        if (CanStartTest)
        {
            yield return WorkspaceAction.Of("Briefing Sheet…", () => _ = SaveBriefing(r));
            yield return WorkspaceAction.Of("Plan Visit Days…", () => PlanVisitDays(r));
            yield return WorkspaceAction.Of("Prepare Offline Pack", () => _ = PrepareOfflinePack(r));
        }
        if (ClientAccess.CanEdit(GlobalConfig.currentUser))
        {
            yield return WorkspaceAction.Of("Access and Rules…", () => EditAccess(r));
            yield return WorkspaceAction.Of("Keys and Badges…", () => OpenKeys(r));
            yield return WorkspaceAction.Of("Unit Downtime…", () => OpenDowntime(r));
            if (r.Site.SiteID is { } prepSite)
                yield return WorkspaceAction.Of("Visit Prep List…", () =>
                {
                    if (PrepListViewModel.Open(Dialog, VisitReminders.ScopeSite, prepSite, r.Site.Name ?? "Site") is { } problem) NotifyUser("Prep list", problem, false);
                });
            yield return WorkspaceAction.Of("Test Intervals and Rules…", () => EditTestRules(r));
            if (SiteDocumentReminders.Due(r.Documents, r.Today).Count > 0)
                yield return WorkspaceAction.Of("Add Expiry Reminders", () => AddExpiryReminders(r));
        }

        if (CanStartTest)
        {
            var loneOn = LoneWorkerCheckIns.IsOn();
            if (loneOn) yield return WorkspaceAction.Of("Lone-Worker Check-In…", () => OpenLoneWorker(r));
            yield return WorkspaceAction.Of(loneOn ? "Turn Off Lone-Worker Check-In" : "Turn On Lone-Worker Check-In", () => { SiteWorkspaceViewStore.SaveLoneWorker(!loneOn); ReloadRecord(); });
        }

        yield return WorkspaceAction.Of(ShowUnitTrends ? "Hide Trend Column" : "Show Trend Column", ToggleUnitTrends);
    }
}
