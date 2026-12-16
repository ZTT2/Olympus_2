using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

// The sheet's tracking fields (the follow-up ideas wave): fix-by day (FUP.01), waiting on with a reminder (FUP.03), clinical
// impact (FUP.08), all kept by Save; resolution snippets (FUP.07); Resolve when a later test passed (FUP.13); bulk Resolve with
// one note (FUP.18); grouping under one root cause (FUP.04).
public partial class FollowUpsViewModel
{
    public const string NotWaiting = "Not waiting", ImpactNotRecorded = "Not recorded";

    /// <summary>The fix-by day typed in the sheet (empty = the severity's default).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsDirty), nameof(DueHint))] private DateTime? _dueDate;

    /// <summary>What the follow-up waits on (null = not waiting).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsDirty), nameof(WaitingChoice), nameof(IsWaitingChosen))] private string? _waitingOn;

    /// <summary>A note beside the waiting reason ("tube on order").</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsDirty))] private string? _waitingNote;

    /// <summary>The day to check on a waiting follow-up again.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsDirty))] private DateTime? _remindDate;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsDirty), nameof(ImpactChoice), nameof(IsImpactChosen))] private string? _clinicalImpact;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsDirty))] private string? _impactNote;

    public IReadOnlyList<string> WaitingChoices { get; } = WaitingReasons.All.Prepend(NotWaiting).ToList();

    public IReadOnlyList<string> ImpactChoices { get; } = ClinicalImpacts.All.Prepend(ImpactNotRecorded).ToList();

    /// <summary>The Waiting on box: Not waiting, or a reason.</summary>
    public string WaitingChoice
    {
        get => WaitingOn ?? NotWaiting;
        set => WaitingOn = value == NotWaiting ? null : value;
    }

    public bool IsWaitingChosen => WaitingOn is not null;

    /// <summary>The Clinical impact box: Not recorded, or an impact.</summary>
    public string ImpactChoice
    {
        get => ClinicalImpact ?? ImpactNotRecorded;
        set => ClinicalImpact = value == ImpactNotRecorded ? null : value;
    }

    public bool IsImpactChosen => ClinicalImpact is not null && ClinicalImpact != ClinicalImpacts.NoRestriction;

    /// <summary>"Default for Critical: 7 days from opening (2026-12-18)", under the Fix by box.</summary>
    public string DueHint => Selected is not { } row ? string.Empty
        : $"Default for {Severity}: {FollowUpDue.DefaultDays(Severity)} days from opening "
          + $"({row.Issue.OpenedDate.ToLocalTime().Date.AddDays(FollowUpDue.DefaultDays(Severity)).ToIsoDay()})";

    partial void OnSeverityChanged(string value) => OnPropertyChanged(nameof(DueHint));

    /// <summary>The tracking fields in the sheet differ from the stored ones.</summary>
    private bool IsTrackingDirty(IssueRow row)
    {
        var t = row.Issue.Track;
        return DueDate?.Date != t.DueDate?.Date || (WaitingOn ?? "") != (t.WaitingOn ?? "")
               || (WaitingOn is null ? null : RemindDate?.Date) != t.RemindDate?.Date
               || (WaitingOn is null ? "" : WaitingNote.NullIfBlank()?.Trim() ?? "") != (t.WaitingNote?.Trim() ?? "")
               || (ClinicalImpact ?? "") != (t.ClinicalImpact ?? "") || (ImpactNote.NullIfBlank()?.Trim() ?? "") != (t.ClinicalImpactNote?.Trim() ?? "");
    }

    /// <summary>What Save writes: the sheet's tracking fields, with the stored root cause.</summary>
    private FollowUpTracking SheetTracking(IssueRow row) =>
        new(DueDate?.Date, WaitingOn, WaitingOn is null ? null : RemindDate?.Date, ClinicalImpact, ImpactNote.NullIfBlank()?.Trim(), row.Issue.Track.RootCauseId,
            WaitingOn is null ? null : WaitingNote.NullIfBlank()?.Trim());

    /// <summary>The sheet shows another follow-up: snippets, the notice and the unit's context are read for it.</summary>
    private void OnSelectedChangedForIdeas(IssueRow? value)
    {
        OnPropertyChanged(nameof(DueHint));
        OnPropertyChanged(nameof(PassedSinceNotice));
        OnPropertyChanged(nameof(RootCauseCandidates));
        OnPropertyChanged(nameof(HasRootCauseCandidates));
        OnPropertyChanged(nameof(LinkedRows));
        SelectedRootCause = null;
        _ = LoadResolutionSuggestionsAsync(value);
        ResetNotice();
        _ = LoadUnitContextAsync(value);
        _ = LoadAttachmentsAsync(value);
        _ = LoadEngineerAnswersAsync(value);
    }

    // ------------------------------------------------------------------ Resolution snippets (FUP.07)

    /// <summary>Earlier resolutions of the same test, then of the same modality: one click puts one in the Resolve box.</summary>
    public BulkObservableCollection<string> ResolutionSuggestions { get; } = new();

    public bool HasResolutionSuggestions => ResolutionSuggestions.Count > 0;

    private int _suggestionRequest;

    private async Task LoadResolutionSuggestionsAsync(IssueRow? row)
    {
        var request = ++_suggestionRequest;
        ResolutionSuggestions.Clear();
        OnPropertyChanged(nameof(HasResolutionSuggestions));
        if (row is not { Issue.IsOpen: true }) return;
        var (testId, modality, id) = (row.Issue.TestId, row.Unit?.Modality, row.Issue.Id);
        List<string> found = new();
        if (await AttemptAsync(async () => found = await Loader.Heavy(() => TestIssues.PastResolutions(testId, modality, id))) is not null) return;
        if (request != _suggestionRequest) return;
        ResolutionSuggestions.ReplaceAll(found);
        OnPropertyChanged(nameof(HasResolutionSuggestions));
    }

    /// <summary>A snippet: puts its words in the Resolve box (to send as they are or change first).</summary>
    [RelayCommand]
    private void UseResolution(string? text)
    {
        if (!string.IsNullOrWhiteSpace(text)) Resolution = text;
    }

    // ------------------------------------------------------------------ A later test passed (FUP.13)

    /// <summary>The sheet's banner when a later signed test of the unit passed this test, or null.</summary>
    public string? PassedSinceNotice => CanChange && Selected is { HasPassedSince: true, PassedOn: { } day }
        ? $"A later signed test passed this test on {day.ToIsoDay()}. Resolve the follow-up?"
        : null;

    /// <summary>*Resolve* on the banner: closes the follow-up with "Later test passed on {day}", with Undo.</summary>
    [RelayCommand]
    private async Task ResolvePassed()
    {
        if (!CanChange || Selected is not { PassedOn: { } day } row) return;
        var id = row.Issue.Id;
        var text = LaterTestPassedPrefix + day.ToIsoDay();
        await WriteWithUndoAsync("Follow-up resolved", () => TestIssues.ResolveMany(new[] { id }, text, DateTime.UtcNow),
            () => TestIssues.ReopenMany(new[] { id }), new[] { id }, "Could not resolve the follow-up.");
    }

    /// <summary>How the resolution of a follow-up closed from a later passing test starts.</summary>
    public const string LaterTestPassedPrefix = "Later test passed on ";

    // ------------------------------------------------------------------ Bulk Resolve with one note (FUP.18)

    /// <summary>The one resolution the bulk bar's Resolve… gives every selected open follow-up.</summary>
    [ObservableProperty] private string? _bulkResolution;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasBulkMessage))] private string? _bulkMessage;

    public bool HasBulkMessage => !string.IsNullOrWhiteSpace(BulkMessage);

    /// <summary>*Resolve* (bulk bar): every selected open follow-up closes with the one note, in one write with Undo.</summary>
    [RelayCommand]
    private async Task ResolveSelected()
    {
        var rows = SelectedRows.Where(r => r.Issue.IsOpen).ToList();
        if (!CanEdit || rows.Count == 0) return;
        BulkMessage = null;
        if (string.IsNullOrWhiteSpace(BulkResolution))
        {
            BulkMessage = "Describe how the faults were fixed (for example: 'Tube replaced; retest passed').";
            return;
        }

        var ids = rows.Select(r => r.Issue.Id).ToList();
        var text = BulkResolution!.Trim();
        await WriteWithUndoAsync($"Resolved {ids.Count} follow-ups", () => TestIssues.ResolveMany(ids, text, DateTime.UtcNow),
            () => TestIssues.ReopenMany(ids), ids, "Could not resolve the follow-ups.");
        BulkResolution = null;
    }

    // ------------------------------------------------------------------ Root cause (FUP.04)

    /// <summary>The open follow-ups of the same unit the selected one can be grouped under (not itself, not one of its own).</summary>
    public IReadOnlyList<IssueRow> RootCauseCandidates => Selected is { Issue.IsOpen: true } row && !row.HasLinked
        ? _all.Where(r => r.Issue.IsOpen && r.Issue.Id != row.Issue.Id && r.Issue.UnitId == row.Issue.UnitId && r.RootCause is null)
            .OrderBy(r => r.Issue.TestName, StringComparer.CurrentCultureIgnoreCase).ToList()
        : Array.Empty<IssueRow>();

    public bool HasRootCauseCandidates => CanEdit && Selected?.HasRootCause != true && RootCauseCandidates.Count > 0;

    /// <summary>The follow-ups grouped under the selected one.</summary>
    public IReadOnlyList<IssueRow> LinkedRows => Selected is { } row
        ? _all.Where(r => ReferenceEquals(r.RootCause, row)).ToList()
        : Array.Empty<IssueRow>();

    [ObservableProperty] private IssueRow? _selectedRootCause;

    /// <summary>*Group Under*: the selected follow-up becomes part of the chosen root cause (resolving that one resolves this one).</summary>
    [RelayCommand]
    private Task GroupUnderRootCause() => SelectedRootCause is { } root && Selected is { } row
        ? GroupAsync(root, new[] { row })
        : Task.CompletedTask;

    /// <summary>*Group* (bulk bar): the oldest selected follow-up becomes the root cause of the others (same unit only).</summary>
    [RelayCommand]
    private Task GroupSelected()
    {
        var rows = SelectedRows.Where(r => r.Issue.IsOpen).ToList();
        if (rows.Count < 2) return Task.CompletedTask;
        if (rows.Select(r => r.Issue.UnitId).Distinct().Count() > 1)
        {
            NotifyUser("Follow-ups", "Only follow-ups of one unit can share a root cause.", success: false);
            return Task.CompletedTask;
        }

        var root = rows.FirstOrDefault(r => r.HasLinked) ?? rows.OrderBy(r => r.Issue.OpenedDate).ThenBy(r => r.Issue.Id).First();
        return GroupAsync(root, rows.Where(r => !ReferenceEquals(r, root)).ToList());
    }

    /// <summary>*Ungroup*: the selected follow-up is no longer part of its root cause.</summary>
    [RelayCommand]
    private Task Ungroup() => Selected is { HasRootCause: true } row
        ? ChangeTrackingAsync(new[] { row }, t => t with { RootCauseId = null }, "Ungrouped")
        : Task.CompletedTask;

    private Task GroupAsync(IssueRow root, IReadOnlyList<IssueRow> rows)
    {
        if (!CanEdit || rows.Count == 0) return Task.CompletedTask;
        // A follow-up that was a root itself brings its own group along.
        var children = rows.SelectMany(r => _all.Where(c => ReferenceEquals(c.RootCause, r)).Prepend(r)).Distinct().Where(r => !ReferenceEquals(r, root)).ToList();
        var rootId = root.Issue.Id;
        return ChangeTrackingAsync(children, t => t with { RootCauseId = rootId },
            children.Count == 1 ? $"Grouped under {root.Issue.TestName}" : $"Grouped {children.Count} under {root.Issue.TestName}");
    }

    /// <summary>One tracking write for several follow-ups with Undo (the stored values go back), then only those rows patched.</summary>
    private Task ChangeTrackingAsync(IReadOnlyList<IssueRow> rows, Func<FollowUpTracking, FollowUpTracking> change, string done)
    {
        if (!CanEdit || rows.Count == 0) return Task.CompletedTask;
        var after = rows.Select(r => (r.Issue.Id, change(r.Issue.Track))).ToList();
        var before = rows.Select(r => (r.Issue.Id, r.Issue.Track)).ToList();
        return WriteWithUndoAsync(done, () => TestIssues.UpdateTrackingMany(after), () => TestIssues.UpdateTrackingMany(before),
            rows.Select(r => r.Issue.Id).ToList(), "Could not save the follow-ups.");
    }
}
