using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>The Dashboard's attention tiles and the worklist they filter.</summary>
public partial class DashboardViewModel
{
    /* ===== To-do first: four attention tiles that filter one worklist ===== */

    private const string CalibrationGroupTitle = "Test equipment calibration";

    public AttentionTile OverdueTile { get; } = new(AttentionKind.Overdue, "Overdue units",
        "Past their test due date", "Overdue for testing");

    public AttentionTile DueSoonTile { get; } = new(AttentionKind.DueSoon, $"Due in {TestSchedule.DueSoonDays} days",
        "Schedule these next", "Due soon");

    public AttentionTile FollowUpsTile { get; } = new(AttentionKind.FollowUp, "Open follow-ups",
        "0 not yet reported to the site", "Follow-ups");

    public AttentionTile CalibrationExpiredTile { get; } = new(AttentionKind.CalibrationExpired, "Calibration expired",
        "Test equipment out of date", CalibrationGroupTitle);

    /// <summary>
    /// Calibrations due soon or not recorded. No longer a tile on the page (its rows stay in the
    /// "Test equipment calibration" group); kept so its count and filter remain available.
    /// </summary>
    public AttentionTile CalibrationDueTile { get; } = new(AttentionKind.CalibrationDue, "Calibration due",
        $"Due in {TestInstrument.DueSoonDays} days, or not recorded", CalibrationGroupTitle);

    /// <summary>
    /// Site documents expired or expiring within <see cref="SiteDocumentExpiry.ExpiresSoonDays"/> days. Not a tile on the page
    /// (its rows are the worklist's "Site documents" group); kept, like <see cref="CalibrationDueTile"/>, for its count and title.
    /// </summary>
    public AttentionTile DocumentExpiryTile { get; } = new(AttentionKind.DocumentExpiry, "Site documents",
        $"Expired or expiring in {SiteDocumentExpiry.ExpiresSoonDays} days", "Site documents");

    /// <summary>The four tiles on the page, left to right.</summary>
    public IReadOnlyList<AttentionTile> Tiles => _tiles ??= new[] { OverdueTile, DueSoonTile, FollowUpsTile, CalibrationExpiredTile };

    private AttentionTile[]? _tiles;

    /// <summary>Open client requests (D305): no tile on the page, its rows are the worklist's "Client requests" group.</summary>
    public AttentionTile ClientRequestTile { get; } = new(AttentionKind.ClientRequest, "Client requests",
        "Visits and retests sites asked for", "Client requests");

    /// <summary>Tests waiting for your peer review (D306): no tile on the page, its rows are the worklist's "Reviews for me" group.</summary>
    public AttentionTile PeerReviewTile { get; } = new(AttentionKind.PeerReview, "Reviews for me",
        "Tests other physicists asked you to review", "Reviews for me");

    private IEnumerable<AttentionTile> AllTiles =>
        Tiles.Append(CalibrationDueTile).Append(DocumentExpiryTile).Append(ClientRequestTile).Append(PeerReviewTile);

    /// <summary>The worklist rows of the site documents expired or expiring soon (soonest expiry first).</summary>
    private IReadOnlyList<WorkItem> _documentItems = Array.Empty<WorkItem>();

    /// <summary>Test equipment whose calibration has expired (part of <see cref="DueCalibrations"/>).</summary>
    public int ExpiredCalibrationCount => DueCalibrations.Count(c => c.IsExpired);

    /// <summary>Test equipment whose calibration is due soon or not recorded (the rest of <see cref="DueCalibrations"/>).</summary>
    public int CalibrationDueCount => DueCalibrations.Count(c => !c.IsExpired);

    /// <summary>Open follow-ups (the same query and number as the Follow-ups page's "N open").</summary>
    [ObservableProperty] private int _openFollowUpCount;

    /// <summary>Open follow-ups whose site has not been told yet.</summary>
    [ObservableProperty] private int _unreportedFollowUpCount;

    /// <summary>The worklist rows of the open follow-ups (escalated first, then the oldest first).</summary>
    private IReadOnlyList<WorkItem> _followUpItems = Array.Empty<WorkItem>();

    /// <summary>The tile the worklist is filtered to; null shows every group.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFiltered))]
    [NotifyPropertyChangedFor(nameof(WorklistTitle))]
    [NotifyPropertyChangedFor(nameof(WorklistHint))]
    private AttentionKind? _activeFilter;

    partial void OnActiveFilterChanged(AttentionKind? value) => RebuildWorklist();

    public bool IsFiltered => ActiveFilter is not null;

    /// <summary>Clicking a tile filters the worklist to it; clicking the active tile again shows everything.</summary>
    [RelayCommand]
    private void ToggleFilter(AttentionTile? tile)
    {
        if (tile is null) return;
        ActiveFilter = ActiveFilter == tile.Kind ? null : tile.Kind;
    }

    [RelayCommand]
    private void ClearFilter() => ActiveFilter = null;

    /// <summary>The worklist's groups that are shown: every non-empty group, or only the active tile's rows.</summary>
    public BulkObservableCollection<WorkGroup> WorklistGroups { get; } = new();

    /// <summary>Every row of the shown groups, in order.</summary>

    public bool HasWorklistItems => WorklistGroups.Count > 0;

    public string WorklistTitle => AllTiles.FirstOrDefault(t => t.Kind == ActiveFilter)?.GroupTitle ?? "Needs attention";

    public string WorklistHint => IsFiltered
        ? "Filtered by the tile above"
        : "Units, calibrations, follow-ups and site documents in one list";

    /// <summary>The empty state: nothing at all, or nothing in the filtered group.</summary>
    public string WorklistEmptyTitle => IsFiltered ? "Nothing in this group" : "Nothing needs attention";

    public string WorklistEmptyHint => IsFiltered
        ? "Clear the filter to see the other groups."
        : $"No units are overdue or due in the next {TestSchedule.DueSoonDays} days, every test equipment calibration is current, no follow-ups are open and no site document expires in the next {SiteDocumentExpiry.ExpiresSoonDays} days.";

    /// <summary>
    /// Asks the shell to open another page ("Start test" and "Open"); the view passes it to the shell, as a search
    /// result is opened (<see cref="HomeViewModel.OpenSearchHit"/>).
    /// </summary>
    public event Action<DashboardDestination>? OpenRequested;

    /// <summary>
    /// A row's labelled button: Start test opens the testing dialog on a new test of the unit, over its Test Results tab
    /// (nothing is saved until the dialog's Save Draft or Complete), Schedule opens the New task dialog for the test, Open goes to Test Equipment,
    /// Follow-ups or the site's Documents tab in the Site Workspace.
    /// </summary>
    [RelayCommand]
    private void RunWorkAction(WorkItem? item)
    {
        if (item is null) return;
        if (item.Action == WorkAction.Schedule)
        {
            ScheduleDueTest(item.Unit);
            return;
        }
        if (item.Action == WorkAction.ScheduleRequest)
        {
            ScheduleClientRequest(item.Request);
            return;
        }
        if (item.Destination is { } destination) OpenRequested?.Invoke(destination);
    }

    /// <summary>The group a kind of row sits in: due-soon calibrations sit with the expired ones.</summary>
    private static AttentionKind GroupOf(AttentionKind kind) =>
        kind == AttentionKind.CalibrationDue ? AttentionKind.CalibrationExpired : kind;

    private static readonly AttentionKind[] GroupOrder =
        { AttentionKind.PeerReview, AttentionKind.Overdue, AttentionKind.DueSoon, AttentionKind.CalibrationExpired, AttentionKind.FollowUp, AttentionKind.ClientRequest, AttentionKind.DocumentExpiry };

    /// <summary>
    /// Rebuilds the tiles' counts and the worklist from <see cref="DueUnits"/>, <see cref="DueCalibrations"/>, the
    /// open follow-ups and the site documents expired or expiring soon.
    /// </summary>
    private void RebuildWorklist()
    {
        OverdueTile.Count = OverdueCount;
        DueSoonTile.Count = DueSoonCount;
        FollowUpsTile.Count = OpenFollowUpCount;
        FollowUpsTile.Hint = $"{UnreportedFollowUpCount} not yet reported to the site";
        CalibrationExpiredTile.Count = ExpiredCalibrationCount;
        CalibrationDueTile.Count = CalibrationDueCount;
        DocumentExpiryTile.Count = _documentItems.Count;
        ClientRequestTile.Count = _requestItems.Count;
        PeerReviewTile.Count = _reviewItems.Count;
        foreach (var tile in AllTiles) tile.IsActive = tile.Kind == ActiveFilter;

        var items = DueUnits.Select(d => WorkItem.For(d))
            .Concat(DueCalibrations.Select(c => WorkItem.For(c)).OrderByDescending(i => i.IsFail))   // expired first
            .Concat(_followUpItems)
            .Concat(_requestItems)
            .Concat(_documentItems)
            .Concat(_reviewItems)
            .ToList();
        var titles = AllTiles.GroupBy(t => GroupOf(t.Kind)).ToDictionary(g => g.Key, g => g.First().GroupTitle);
        WorklistGroups.ReplaceAll(GroupOrder
            .Where(g => ActiveFilter is null || GroupOf(ActiveFilter.Value) == g)
            .Select(g => new WorkGroup(g, titles[g],
                items.Where(i => ActiveFilter is { } f ? i.Kind == f : GroupOf(i.Kind) == g).ToList()))
            .Where(g => g.Items.Count > 0));

        foreach (var name in new[]
                 {
                     nameof(ExpiredCalibrationCount), nameof(CalibrationDueCount),
                     nameof(HasWorklistItems), nameof(WorklistEmptyTitle), nameof(WorklistEmptyHint)
                 })
            OnPropertyChanged(name);
    }
}
