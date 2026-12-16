using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// The Follow-ups side sheet (FUP-05): the selected follow-up with one Save (Ctrl+S), Resolve… with Undo, the hand-off to the
// Site Workspace (FUP-04) and Open Failed Test (FUP-07). Writes patch the rows they change instead of reading every follow-up
// again (FUP-08).
public partial class FollowUpsViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected), nameof(IsSheetOpen), nameof(CanChange), nameof(CanMarkSiteTold), nameof(MarkSiteToldLabel),
        nameof(History), nameof(ShowSiteNotToldCallout), nameof(NotToldNotice), nameof(CanOpenInSiteWorkspace), nameof(CanOpenFailedTest), nameof(CanLogServiceCall), nameof(CanEmailServiceDesk),
        nameof(SheetTitle), nameof(SheetLead))]
    private IssueRow? _selected;

    /// <summary>The list's selected row (two-way with the list); several selected rows leave the sheet closed.</summary>
    [ObservableProperty] private IssueRow? _inboxSelected;

    // True while the list rows are replaced: the list then drops its selection for a moment, which is not the user's.
    private bool _replacingItems;

    // True while the page moves the selection itself (several rows selected: the sheet closes, the list keeps them).
    private bool _syncingSelection;

    partial void OnInboxSelectedChanged(IssueRow? value)
    {
        if (_replacingItems || _syncingSelection) return;
        if (value is not null)
        {
            if (SelectedRows.Count <= 1) Selected = value;
        }
        else if (IsInbox && Selected is not null && Items.Contains(Selected)) Selected = null;
    }

    public bool HasSelected => Selected is not null;

    /// <summary>The side sheet shows the selected follow-up.</summary>
    public bool IsSheetOpen => Selected is not null;

    public string SheetTitle => Selected?.Issue.TestName ?? string.Empty;

    public string SheetLead => Selected is { } row ? row.PlaceText : string.Empty;

    public bool CanChange => CanEdit && Selected?.Issue.IsOpen == true;
    public bool CanMarkSiteTold => CanEdit && TargetRows.Any(r => r.IsSiteNotTold);
    public string MarkSiteToldLabel => TargetRows.Count > 1 ? $"Mark Site Told ({TargetRows.Count(r => r.IsSiteNotTold)})"
        : Selected?.Issue.NotifiedDate is null ? "Mark Site Told" : "Site Told";
    public bool ShowSiteNotToldCallout => Selected?.IsSiteNotTold == true;

    /// <summary>The sheet's banner while the site does not know yet (null hides it).</summary>
    public string? NotToldNotice => ShowSiteNotToldCallout && CanEdit ? "The site does not know yet. Call or e-mail the site, then mark it told." : null;

    /// <summary>Closes the sheet (Cancel, Esc; the list gets its width back).</summary>
    [RelayCommand]
    private void CloseDetails() => Selected = null;

    /// <summary>Picks a follow-up from the timeline; picking the selected one again closes the sheet.</summary>
    [RelayCommand]
    private void SelectRow(IssueRow? row) => Selected = row is not null && ReferenceEquals(row, Selected) ? null : row;

    partial void OnSelectedChanged(IssueRow? value)
    {
        ValidationMessage = null;
        OnPropertyChanged(nameof(CanRemindMe));
        RemindMeCommand.NotifyCanExecuteChanged();
        var track = value?.Issue.Track ?? FollowUpTracking.None;
        Edits = (value?.Issue.Severity ?? TestIssues.Major, value?.Issue.Responsible, value?.Issue.NotifiedDate?.Date, value?.Issue.Resolution,
            track.DueDate?.Date, track.WaitingOn, track.RemindDate?.Date, track.ClinicalImpact, track.ClinicalImpactNote, track.WaitingNote);
        OnSelectedChangedForIdeas(value);
        if (!_syncingSelection) InboxSelected = value is not null && Items.Contains(value) ? value : null;
        RefreshTimelineSelection();
        LoadArtifacts();
        _ = LoadQcSourceAsync(value);
        _ = LoadSameFindingAsync(value);
        LogServiceCallCommand.NotifyCanExecuteChanged();
    }

    // ------------------------------------------------------------------ The sheet's fields

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsDirty))] private string _severity = TestIssues.Major;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsDirty))] private string? _responsible;
    /// <summary>The day the site was told about the fault (optional).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsDirty))] private DateTime? _notifiedDate;
    /// <summary>What was done (asked for by Resolve…).</summary>
    [ObservableProperty] private string? _resolution;

    private (string Severity, string? Responsible, DateTime? NotifiedDate, string? Resolution, DateTime? DueDate, string? WaitingOn,
        DateTime? RemindDate, string? ClinicalImpact, string? ImpactNote, string? WaitingNote) Edits
    {
        get => (Severity, Responsible, NotifiedDate, Resolution, DueDate, WaitingOn, RemindDate, ClinicalImpact, ImpactNote, WaitingNote);
        set => (Severity, Responsible, NotifiedDate, Resolution, DueDate, WaitingOn, RemindDate, ClinicalImpact, ImpactNote, WaitingNote) = value;
    }

    /// <summary>A field Save keeps differs from the stored follow-up: Save is offered, Esc asks first.</summary>
    public bool IsDirty => Selected is { } row && row.Issue.IsOpen
                           && (Severity != row.Issue.Severity || (Responsible.NullIfBlank()?.Trim() ?? "") != (row.Issue.Responsible?.Trim() ?? "")
                               || NotifiedDate?.Date != row.Issue.NotifiedDate?.Date || IsTrackingDirty(row));

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    /// <summary>The names already used as Responsible, most used first (the sheet's chips and the bulk Assign menu).</summary>
    public BulkObservableCollection<string> KnownResponsibles { get; } = new();

    public bool HasKnownResponsibles => KnownResponsibles.Count > 0;

    /// <summary>A recent name chip: fills Responsible (Save keeps it).</summary>
    [RelayCommand]
    private void UseResponsible(string? name)
    {
        if (CanChange && !string.IsNullOrWhiteSpace(name)) Responsible = name;
    }

    /// <summary>Today, beside Site told: fills today's date (Save keeps it).</summary>
    [RelayCommand]
    private void ToldToday()
    {
        if (CanChange) NotifiedDate = DateTime.Today;
    }

    /// <summary>
    /// What happened to the selected follow-up, oldest first: opened, site told, responsible, service call logged and closed,
    /// retested, resolved (with the resolution when a passing retest resolved it).
    /// </summary>
    public IReadOnlyList<FollowUpHistoryEntry> History
    {
        get
        {
            if (Selected is not { } row) return Array.Empty<FollowUpHistoryEntry>();
            var list = new List<FollowUpHistoryEntry> { new(row.Opened, "Opened from the failed result", FollowUpHistoryEntry.Opened) };
            if (row.Issue.NotifiedDate is { } told) list.Add(new(told.ToIsoDay(), "Site told", FollowUpHistoryEntry.Told));
            if (row.HasResponsible) list.Add(new(string.Empty, "Responsible: " + row.ResponsibleText, FollowUpHistoryEntry.Assigned));
            list.AddRange(ServiceCallHistory(row));
            if (row.Issue.Response is { } answer)
                list.Add(new(answer.Date.ToIsoDay(), $"Site response: {answer.Kind}" + (answer.Note is { } note ? $" ({note})" : string.Empty),
                    FollowUpHistoryEntry.Service));
            if (row.Issue.RetestSessionId is not null) list.Add(new(string.Empty, "Retested", FollowUpHistoryEntry.Retested));
            if (!row.Issue.IsOpen)
                list.Add(new(row.ResolvedText, row.Issue.IsResolvedByRetest ? "Resolved: " + row.Issue.Resolution : "Resolved",
                    FollowUpHistoryEntry.ResolvedKind));
            return list;
        }
    }

    // ------------------------------------------------------------------ Save, Mark Site Told, Assign

    /// <summary>*Save* (Ctrl+S): severity, responsible and the date told as they are in the sheet.</summary>
    [RelayCommand]
    private Task Save() => SaveAsync("Follow-up saved");

    /// <summary>
    /// Saves the sheet's fields; false when nothing was saved. The write runs off the UI thread and only the row is patched
    /// (FUP-08).
    /// </summary>
    private async Task<bool> SaveAsync(string done)
    {
        if (!CanChange || Selected is not { } row) return false;
        ValidationMessage = null;
        var (id, severity, responsible, notified, tracking) = (row.Issue.Id, Severity, Responsible, NotifiedDate?.Date, SheetTracking(row));
        ValidationMessage = await AttemptAsync(() => Write(() => TestIssues.Update(id, severity, responsible, notified, tracking)), "Could not save the follow-up.");
        if (ValidationMessage is not null) return false;
        NotifyUser("Follow-ups", done);
        await PatchRowsAsync(new[] { id });
        return true;
    }

    /// <summary>A follow-up write, off the UI thread in the app (<see cref="Loader.Heavy{T}"/>; at once in tests) (FUP-08).</summary>
    private static Task Write(Action write) => Loader.Heavy(() =>
    {
        write();
        return true;
    });

    /// <summary>The rows the row actions work on: the selected rows (several), or the follow-up in the sheet.</summary>
    private IReadOnlyList<IssueRow> TargetRows => SelectedRows.Count > 1 ? SelectedRows : Selected is { } row ? new[] { row } : Array.Empty<IssueRow>();

    /// <summary>
    /// *Mark Site Told*: the site was told today about every target follow-up not told yet, in one write with Undo (FUP-06).
    /// In the sheet, the other fields keep what was typed.
    /// </summary>
    [RelayCommand]
    private async Task MarkSiteTold()
    {
        if (!CanMarkSiteTold) return;
        var rows = TargetRows.Where(r => r.IsSiteNotTold).ToList();
        var edits = Edits;
        await ChangeRowsAsync(rows, r => (r.Issue.Severity, r.Issue.Responsible, DateTime.Today),
            rows.Count == 1 ? "Site told today" : $"Marked {rows.Count} follow-ups site told");
        if (rows.Count == 1 && Selected?.Issue.Id == rows[0].Issue.Id) Edits = edits with { NotifiedDate = DateTime.Today };
    }

    /// <summary>*Assign* (several rows, or the sheet's recent names): makes <paramref name="name"/> responsible, in one write with Undo.</summary>
    [RelayCommand]
    private async Task Assign(string? name)
    {
        var rows = TargetRows.Where(r => r.Issue.IsOpen).ToList();
        if (!CanEdit || rows.Count == 0) return;
        var who = (name ?? Responsible)?.Trim();
        if (string.IsNullOrWhiteSpace(who))
        {
            ValidationMessage = "Type who is responsible (for example: the service engineer or the site contact).";
            return;
        }

        var edits = Edits;
        await ChangeRowsAsync(rows, r => (r.Issue.Severity, who, r.Issue.NotifiedDate), "Responsible: " + who);
        if (rows.Count == 1 && Selected?.Issue.Id == rows[0].Issue.Id) Edits = edits with { Responsible = who };
    }

    /// <summary>*Set Severity* (bulk bar): every selected open follow-up gets <paramref name="severity"/>, in one write with Undo.</summary>
    [RelayCommand]
    private async Task SetSeverity(string? severity)
    {
        var rows = TargetRows.Where(r => r.Issue.IsOpen).ToList();
        if (!CanEdit || rows.Count == 0 || severity is null || !TestIssues.Severities.Contains(severity)) return;
        await ChangeRowsAsync(rows, r => (severity, r.Issue.Responsible, r.Issue.NotifiedDate), $"Severity {severity}");
    }

    /// <summary>
    /// One write for several follow-ups (off the UI thread, FUP-08), then an Undo toast that writes the old values back; only those
    /// rows are patched.
    /// </summary>
    private async Task ChangeRowsAsync(IReadOnlyList<IssueRow> rows, Func<IssueRow, (string Severity, string? Responsible, DateTime? Told)> change,
        string done)
    {
        if (rows.Count == 0) return;
        var after = rows.Select(r =>
        {
            var (severity, responsible, told) = change(r);
            return (r.Issue.Id, severity, responsible, told);
        }).ToList();
        var before = rows.Select(r => (r.Issue.Id, r.Issue.Severity, r.Issue.Responsible, r.Issue.NotifiedDate)).ToList();
        var ids = rows.Select(r => r.Issue.Id).ToList();
        await WriteWithUndoAsync(done, () => TestIssues.UpdateMany(after), () => TestIssues.UpdateMany(before), ids, "Could not save the follow-ups.");
    }

    /// <summary>
    /// <see cref="ViewModelBase.DoWithUndo"/> with the writes off the UI thread (FUP-08): the write, then the rows patched, then
    /// "<paramref name="done"/> · Undo"; Undo writes <paramref name="undo"/> the same way and patches the rows again.
    /// </summary>
    private async Task WriteWithUndoAsync(string done, Action write, Action undo, IReadOnlyCollection<int> ids, string failure)
    {
        if (!await TryAsync("Follow-ups", () => Write(write), failure: failure)) return;
        await PatchRowsAsync(ids);
        UndoOffers.Offer(new ReversibleAction(done, () => _ = UndoWriteAsync(undo, ids)));
    }

    private async Task UndoWriteAsync(Action undo, IReadOnlyCollection<int> ids)
    {
        await TryAsync("Follow-ups", () => Write(undo), failure: "Could not undo that.");
        await PatchRowsAsync(ids);
    }

    // ------------------------------------------------------------------ Resolve… with Undo

    /// <summary>*Resolve…*: closes the follow-up with what was done (asked for in the Resolve flyout). Undo opens it again for 10 s.</summary>
    [RelayCommand]
    private async Task Resolve()
    {
        if (!CanChange || Selected is not { } row) return;
        ValidationMessage = null;
        if (string.IsNullOrWhiteSpace(Resolution))
        {
            ValidationMessage = "Describe how the fault was fixed (for example: 'Collimator recalibrated by service; retest passed').";
            return;
        }

        var (severity, responsible, notified, resolution, tracking) = (Severity, Responsible, NotifiedDate?.Date, Resolution!, SheetTracking(row));
        var id = row.Issue.Id;
        // A root cause closes with the follow-ups grouped under it (FUP.04): one resolution, one Undo.
        var ids = _all.Where(r => ReferenceEquals(r.RootCause, row) && r.Issue.IsOpen).Select(r => r.Issue.Id).Prepend(id).ToList();
        await WriteWithUndoAsync(ids.Count == 1 ? "Follow-up resolved" : $"Resolved {ids.Count} follow-ups", () =>
        {
            // Resolve keeps what was typed in the sheet too, so nothing is lost.
            TestIssues.Update(id, severity, responsible, notified, tracking);
            TestIssues.ResolveMany(ids, resolution, DateTime.UtcNow);
        }, () => TestIssues.ReopenMany(ids), ids, "Could not resolve the follow-up.");
    }

    /// <summary>
    /// Reads only the follow-ups <paramref name="ids"/> again and puts them in place (a resolved one leaves the open list, a
    /// re-opened one comes back), then the counts, insights and list. The rest is not read again; the read runs off the UI thread
    /// (FUP-08).
    /// </summary>
    private async Task PatchRowsAsync(IReadOnlyCollection<int> ids)
    {
        var keep = Selected?.Issue.Id;
        List<TestIssue> fresh = new();
        var failure = await AttemptAsync(async () => fresh = await Loader.Heavy(() => TestIssues.GetByIds(ids)), "Could not read the follow-ups again.");
        if (failure is not null)
        {
            Refresh();
            return;
        }

        var byId = fresh.ToDictionary(i => i.Id);
        var known = _all.ToDictionary(r => r.Issue.Id);
        var rows = new List<IssueRow>(_all.Count);
        foreach (var row in _all)
        {
            if (!byId.TryGetValue(row.Issue.Id, out var issue)) continue;   // deleted meanwhile
            rows.Add(row.With(issue, notSynced: true));
        }

        _all = _all.Where(r => !ids.Contains(r.Issue.Id)).Concat(rows.Where(r => r.Issue.IsOpen || _loadedResolved)).ToList();
        // A follow-up re-opened by Undo that the page did not hold (resolved ones not read): read everything.
        if (byId.Keys.Any(id => !known.ContainsKey(id)))
        {
            Reload(keepEdits: false);
            return;
        }

        AfterRowsChanged(keep);
    }

    // ------------------------------------------------------------------ Hand-off to the Site Workspace (FUP-04) and the retest (FUP-07)

    /// <summary>The row (or the sheet's follow-up) opens in the Site Workspace only while the shell offers it.</summary>
    public bool CanOpenInSiteWorkspace => !IsHostedInHub && SiteWorkspaceNavigator.IsAvailable && Selected?.SiteId is > 0;

    /// <summary>
    /// *Open in Site Workspace* (Enter, Ctrl+Enter, double-click, row action, sheet header): the unit's Follow-ups tab in the hub
    /// with this follow-up selected; the hub's return chip brings this page back as it was (kept page).
    /// </summary>
    [RelayCommand]
    private void OpenInSiteWorkspace(IssueRow? row)
    {
        row ??= Selected ?? InboxSelected;
        if (!SiteWorkspaceNavigator.IsAvailable || row is not { SiteId: { } siteId } || siteId <= 0) return;
        SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.FollowUp(siteId, row.Unit?.id, row.Issue.Id)
            with { ReturnLabel = $"Follow-ups · {OpenCount} open" });
    }

    /// <summary>The failed test can be opened (a test session's follow-up, not a shielding verification's).</summary>
    public bool CanOpenFailedTest => SiteWorkspaceNavigator.IsAvailable && Selected is { SiteId: > 0, HasSession: true, Unit.id: not null };

    /// <summary>
    /// *Open Failed Test* (FUP-07): the failed test session in the hub, on its unit's Tests tab, where Retest Failed starts the
    /// retest of the failed items.
    /// </summary>
    [RelayCommand]
    private void OpenFailedTest()
    {
        if (!CanOpenFailedTest || Selected is not { SiteId: { } siteId, Unit.id: { } unitId } row) return;
        SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.Test(siteId, unitId, row.Issue.SessionId)
            with { ReturnLabel = $"Follow-ups · {OpenCount} open" });
    }
}
