using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>What the QC page's cross-site list asks of its page: opening a unit, reviewing records, reading again.</summary>
public interface IQcLensHost
{
    /// <summary>Staff may Mark Reviewed and Reject (a technologist's own page never does).</summary>
    bool CanReview { get; }

    /// <summary>Opens the unit's QC: in the Site Workspace's QC tab, or on this page when the hub is not there (a technologist, tests).</summary>
    void OpenUnit(QcLensRow row);

    /// <summary>Opens the unit's QC on this page (the floor plan and day grid), whatever the hub.</summary>
    void ShowHere(int siteId, int? unitId);

    /// <summary>Marks the records reviewed (one undo toast for all of them).</summary>
    void MarkReviewed(IReadOnlyList<QcReviewRow> rows);

    /// <summary>Rejects the records with one note, asked in a short dialog.</summary>
    void Reject(IReadOnlyList<QcReviewRow> rows);

    void Reload();

    /// <summary>QC.12: saves last week's digest as a PDF: every site, or the one site given.</summary>
    void SaveWeeklyDigest(int? siteId, IReadOnlySet<int>? groupSites, string? groupName) { }

    /// <summary>Schedule this report…: the dialog for the weekly digest of the site or site group given (null: every site).</summary>
    void ScheduleWeeklyDigest(int? siteId, string? siteName, string? groupKey) { }
}

/// <summary>
/// The QC page as a cross-site lens (QC-01, QC-03, QC-10, standard S9): one row per unit at every site, worst first, filtered with
/// the standard filter bar (search, Due today, Missed, Out of limit, Awaiting review, No checklist, Site, Modality), and an Awaiting
/// review tab with every technologist record waiting, reviewed several at a time. A unit row opens in the Site Workspace's QC tab.
/// </summary>
public sealed partial class QcLensViewModel : ObservableObject, IDisposable
{
    public const string Lead = "Routine QC at every site, worst first. Open a unit to record and review it in the Site Workspace.";

    // Filter chip keys (saved views store them).
    public const string DueKey = "Due", MissedKey = "Missed", OutOfLimitKey = "OutOfLimit", ReviewKey = "Review", NoChecklistKey = "NoChecklist",
        SiteKey = "Site", ModalityKey = "Modality";

    private readonly IQcLensHost _host;
    private List<QcLensRow> _all = [];
    private List<QcReviewRow> _allReview = [];

    public QcLensViewModel(IQcLensHost host)
    {
        _host = host;
        Filters.AddToggle(DueKey, "Due today");
        Filters.AddToggle(MissedKey, "Missed", FilterChip.Warn);
        Filters.AddToggle(OutOfLimitKey, "Out of limit", FilterChip.Bad);
        Filters.AddToggle(ReviewKey, "Awaiting review", FilterChip.Warn);
        Filters.AddToggle(NoChecklistKey, "No checklist");
        Filters.Changed += (_, _) => _ = ApplyFilters();
    }

    /// <summary>The filter bar shared by both tabs: search (Ctrl+F) and the chips with their counts.</summary>
    public FilterBarState Filters { get; } = new() { SearchKey = "Search" };

    /// <summary>The units the filters keep, worst first.</summary>
    public BulkObservableCollection<QcLensRow> Rows { get; } = new();

    /// <summary>The records awaiting review the filters keep, newest first.</summary>
    public BulkObservableCollection<QcReviewRow> ReviewRows { get; } = new();

    public IReadOnlyList<QcLensRow> AllRows => _all;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelection))]
    private QcLensRow? _selectedRow;

    public bool HasSelection => SelectedRow is not null;

    /// <summary>0: Units, 1: Awaiting review, 2: Fleet heat map (QC.17).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsUnitsTab), nameof(IsReviewTab))]
    private int _selectedTab;

    public bool IsUnitsTab => SelectedTab == 0;
    public bool IsReviewTab => SelectedTab == 1;

    /// <summary>The first read has shown its rows (until then a skeleton, never "no units").</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsSkeleton), nameof(HasNoUnits), nameof(NoUnitsMatch), nameof(HasNoReview))]
    private bool _isLoaded;

    public bool ShowsSkeleton => !IsLoaded;
    public bool HasNoUnits => IsLoaded && _all.Count == 0;
    public bool NoUnitsMatch => IsLoaded && _all.Count > 0 && Rows.Count == 0;
    public bool HasNoReview => IsLoaded && ReviewRows.Count == 0;

    /// <summary>The Awaiting review tab's count (every record waiting, before the filters); null until read.</summary>
    public int? ReviewCount => IsLoaded ? _allReview.Count : null;

    public string ReviewCountText => ReviewCount?.ToString(System.Globalization.CultureInfo.CurrentCulture) ?? string.Empty;
    public bool HasReviewCount => ReviewCount > 0;

    /// <summary>The scope chip (S8): "All sites", or the site the Site chip picks.</summary>
    public string ScopeText => Filters.ValueOf(SiteKey) ?? GroupChip.Chosen ?? "All sites";

    public bool CanReview => _host.CanReview;

    /// <summary>How many review rows are ticked (Mark Reviewed and Reject act on them).</summary>
    public int CheckedCount => _allReview.Count(r => r.IsChecked);

    public bool HasChecked => CheckedCount > 0;
    public string CheckedText => CheckedCount == 0 ? string.Empty : $"{CheckedCount} selected";

    /// <summary>Shows a fresh read: the rows, the chips' choices and counts, then filters. Ticks stay on records still waiting.</summary>
    public Task Show(QcLensRead read)
    {
        _all = read.Units.Select(u => new QcLensRow(u)).ToList();
        var units = _all.ToDictionary(r => r.UnitId);
        var ticked = _allReview.Where(r => r.IsChecked).Select(r => r.RecordId).ToHashSet();
        foreach (var old in _allReview) old.PropertyChanged -= OnReviewTicked;
        _allReview = read.AwaitingReview.Select(i => units.TryGetValue(i.Record.UnitId, out var u)
                ? new QcReviewRow(i, u.UnitText, u.SiteName, u.SiteId) { IsChecked = ticked.Contains(i.Record.Id) }
                : null)
            .OfType<QcReviewRow>().ToList();
        foreach (var row in _allReview) row.PropertyChanged += OnReviewTicked;
        UpdateChips();
        TagChip.Refresh();
        GroupChip.Refresh();
        OnPropertyChanged(nameof(AllRows));
        return ApplyFilters();
    }

    private void OnReviewTicked(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(QcReviewRow.IsChecked)) return;
        OnPropertyChanged(nameof(CheckedCount));
        OnPropertyChanged(nameof(HasChecked));
        OnPropertyChanged(nameof(CheckedText));
    }

    /// <summary>The Tag chip (Q70).</summary>
    private TagFilter TagChip => field ??= new TagFilter(Filters);

    /// <summary>The Site group chip.</summary>
    private SiteGroupFilter GroupChip => field ??= new SiteGroupFilter(Filters);

    private void UpdateChips()
    {
        var sites = _all.Select(r => r.SiteName).Where(n => n.Length > 0).Distinct().Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        var modalities = _all.Select(r => r.Modality).Where(m => m.Length > 0).Distinct()
            .OrderBy(m => Array.IndexOf(Modalities.All, m) is var i && i < 0 ? int.MaxValue : i).ThenBy(m => m, StringComparer.CurrentCultureIgnoreCase).ToList();
        var wanted = new (string Key, string Label, IReadOnlyList<string> Options)[] { (SiteKey, "Site", sites), (ModalityKey, "Modality", modalities) };
        if (!wanted.All(w => Filters.Chip(w.Key) is { } chip && chip.Options.SequenceEqual(w.Options)))
        {
            var kept = Filters.CaptureInto(new ListViewState());
            foreach (var (key, _, _) in wanted)
                if (Filters.Chip(key) is { } old) Filters.Remove(old);
            foreach (var (key, label, options) in wanted)
                if (options.Count > 1) Filters.AddChoice(key, label, options);
            Filters.ApplyFrom(kept);
        }

        Count(DueKey, r => r.Due > 0);
        Count(MissedKey, r => r.Missed > 0);
        Count(OutOfLimitKey, r => r.OutOfLimit > 0);
        Count(ReviewKey, r => r.AwaitingReview > 0);
        Count(NoChecklistKey, r => !r.HasChecklist);
    }

    private void Count(string key, Func<QcLensRow, bool> when)
    {
        if (Filters.Chip(key) is { } chip) chip.Count = _all.Count(when);
    }

    /// <summary>True when the unit passes the filters (the on/off chips are "any of", so Missed + Out of limit shows both).</summary>
    public static bool Keep(QcLensRow r, FilterQuery q)
    {
        if (!q.Matches(r.UnitText, r.SiteName, r.Modality, r.Room, r.Data.Unit.SerialNumber, r.StatusWord)) return false;
        if (q.ValueOf(SiteKey) is { } site && !string.Equals(r.SiteName, site, StringComparison.CurrentCultureIgnoreCase)) return false;
        if (q.ValueOf(ModalityKey) is { } modality && r.Modality != modality) return false;
        var states = new (string Key, bool On)[]
        {
            (DueKey, r.Due > 0), (MissedKey, r.Missed > 0), (OutOfLimitKey, r.OutOfLimit > 0), (ReviewKey, r.AwaitingReview > 0),
            (NoChecklistKey, !r.HasChecklist)
        };
        var asked = states.Where(s => q.IsOn(s.Key)).ToList();
        return asked.Count == 0 || asked.Any(s => s.On);
    }

    /// <summary>A record waiting for review passes the search and the Site and Modality chips (the state chips are about units).</summary>
    public static bool KeepReview(QcReviewRow r, string modality, FilterQuery q) =>
        q.Matches(r.UnitText, r.SiteName, r.CheckName, r.EnteredBy, modality)
        && (q.ValueOf(SiteKey) is not { } site || string.Equals(r.SiteName, site, StringComparison.CurrentCultureIgnoreCase))
        && (q.ValueOf(ModalityKey) is not { } m || modality == m);

    /// <summary>Worst first (out of limit, missed, awaiting review, due, up to date, no checklist), then site and unit.</summary>
    public static IEnumerable<QcLensRow> Sorted(IEnumerable<QcLensRow> rows) =>
        rows.OrderBy(r => r.Severity).ThenByDescending(r => r.OutOfLimit + r.Missed).ThenBy(r => r.SiteName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(r => r.UnitText, StringComparer.CurrentCultureIgnoreCase);

    /// <summary>Filters off the UI thread (FND-04), keeping the selected unit when it is still shown.</summary>
    public async Task ApplyFilters()
    {
        if (await Filters.FilterAsync(_all, (r, q) => Keep(r, q) && TagChip.Keep(q, r.SiteId, r.UnitId) && GroupChip.Keep(q, r.SiteId)) is not { } kept) return;
        var keep = SelectedRow?.UnitId;
        Rows.ReplaceAll(Sorted(kept));
        SelectedRow = Rows.FirstOrDefault(r => r.UnitId == keep);

        var query = Filters.Query;
        var modality = _all.ToDictionary(r => r.UnitId, r => r.Modality);
        var review = _allReview.Where(r => KeepReview(r, modality.GetValueOrDefault(r.UnitId) ?? string.Empty, query) && TagChip.Keep(query, r.SiteId, r.UnitId) && GroupChip.Keep(query, r.SiteId)).ToList();
        _passingShown = review.Where(r => !r.IsException).ToList();
        ReviewRows.ReplaceAll(ReviewByException(review, ExceptionsOnly));

        Filters.ResultText = $"{Rows.Count} of {_all.Count.Plural("unit")}";
        IsLoaded = true;
        foreach (var name in new[] { nameof(HasNoUnits), nameof(NoUnitsMatch), nameof(HasNoReview), nameof(ReviewCount), nameof(ReviewCountText),
                     nameof(HasReviewCount), nameof(ScopeText), nameof(CheckedCount), nameof(HasChecked), nameof(CheckedText),
                     nameof(PassingCount), nameof(HasPassing), nameof(PassingText), nameof(ReviewEmptyTitle) })
            OnPropertyChanged(name);
        MarkAllPassingReviewedCommand.NotifyCanExecuteChanged();
        if (IsHeatmapTab) _ = LoadHeatmapAsync();
    }

    // QC.11 review by exception: the Awaiting review tab shows failures and notes first and, by default, hides passing values
    // with no note; Mark All Passing Reviewed reviews those in one go.

    /// <summary>Hide passing values with no note (on by default).</summary>
    [ObservableProperty] private bool _exceptionsOnly = true;

    partial void OnExceptionsOnlyChanged(bool value) => _ = ApplyFilters();

    private List<QcReviewRow> _passingShown = [];

    /// <summary>The passing values with no note that the filters keep (hidden or not).</summary>
    public int PassingCount => _passingShown.Count;

    /// <summary>The Awaiting review empty state: "No exceptions to review" when only passing values wait (QC.11).</summary>
    public string ReviewEmptyTitle => PassingCount > 0 && ExceptionsOnly ? "No exceptions to review" : "Nothing awaiting review";

    public bool HasPassing => CanReview && PassingCount > 0;

    public string PassingText => PassingCount == 0 ? string.Empty
        : ExceptionsOnly ? $"{PassingCount.Plural("passing value")} with no note hidden" : $"{PassingCount.Plural("passing value")} with no note";

    /// <summary>The review rows in review-by-exception order (failures, notes, the rest; oldest first in each), without the passing ones when asked.</summary>
    public static IEnumerable<QcReviewRow> ReviewByException(IEnumerable<QcReviewRow> rows, bool exceptionsOnly) =>
        rows.Where(r => !exceptionsOnly || r.IsException).OrderBy(r => r.ExceptionRank).ThenBy(r => r.Performed).ThenBy(r => r.RecordId);

    /// <summary>Marks every passing value with no note (that the filters keep) reviewed.</summary>
    [RelayCommand(CanExecute = nameof(HasPassing))]
    private void MarkAllPassingReviewed()
    {
        if (HasPassing) _host.MarkReviewed(_passingShown.ToList());
    }

    /// <summary>Enter or double-click: the unit's QC in the Site Workspace.</summary>
    [RelayCommand]
    private void Open()
    {
        if (SelectedRow is { } row) _host.OpenUnit(row);
    }

    /// <summary>The row menu's "Show Floor Plan Here": the site's floor plan on this page with the unit open.</summary>
    [RelayCommand]
    private void ShowHere()
    {
        if (SelectedRow is { } row) _host.ShowHere(row.SiteId, row.UnitId);
    }

    /// <summary>A review row's unit, in the Site Workspace (its check's history is there).</summary>
    [RelayCommand]
    private void OpenReviewUnit(QcReviewRow? row)
    {
        if (row is null || _all.FirstOrDefault(r => r.UnitId == row.UnitId) is not { } unit) return;
        _host.OpenUnit(unit);
    }

    private IReadOnlyList<QcReviewRow> Ticked() => ReviewRows.Where(r => r.IsChecked).ToList();

    [RelayCommand]
    private void MarkReviewed()
    {
        if (CanReview && Ticked() is { Count: > 0 } rows) _host.MarkReviewed(rows);
    }

    [RelayCommand]
    private void Reject()
    {
        if (CanReview && Ticked() is { Count: > 0 } rows) _host.Reject(rows);
    }

    /// <summary>Ticks every shown record, or clears the ticks when all are ticked.</summary>
    [RelayCommand]
    private void ToggleAllReview()
    {
        var all = ReviewRows.Count > 0 && ReviewRows.All(r => r.IsChecked);
        foreach (var row in ReviewRows) row.IsChecked = !all;
    }

    [RelayCommand]
    private void Reload() => _host.Reload();

    /// <summary>QC.12: last week's digest as a PDF, for the site the Site chip picks, the sites of the group chosen, or every site.</summary>
    [RelayCommand]
    private void SaveWeeklyDigest() =>
        _host.SaveWeeklyDigest(Filters.ValueOf(SiteKey) is { } site ? _all.FirstOrDefault(r => string.Equals(r.SiteName, site, StringComparison.CurrentCultureIgnoreCase))?.SiteId : null, GroupChip.Sites, GroupChip.Chosen);

    /// <summary>Schedule Weekly Digest…: the same digest, emailed by a schedule.</summary>
    [RelayCommand]
    private void ScheduleWeeklyDigest()
    {
        var row = Filters.ValueOf(SiteKey) is { } site ? _all.FirstOrDefault(r => string.Equals(r.SiteName, site, StringComparison.CurrentCultureIgnoreCase)) : null;
        _host.ScheduleWeeklyDigest(row?.SiteId, row?.SiteName, row is null ? Filters.ValueOf(SiteGroupFilter.Key) : null);
    }

    [RelayCommand]
    private void ClearFilters() => Filters.ClearAll();

    public void Dispose() => Filters.Dispose();
}
