using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>The Dashboard's attention tiles and the worklist they filter.</summary>
public partial class DashboardViewModel
{
    /* ===== To-do first: four attention tiles that filter one worklist ===== */

    public AttentionTile OverdueTile { get; } = new(AttentionKind.Overdue, "Overdue",
        "Past their due date, or never tested", "Overdue for testing");

    public AttentionTile DueSoonTile { get; } = new(AttentionKind.DueSoon, $"Due in {TestSchedule.DueSoonDays} days",
        "Units to schedule next", $"Due for testing in {TestSchedule.DueSoonDays} days");

    public AttentionTile CalibrationExpiredTile { get; } = new(AttentionKind.CalibrationExpired, "Calibration expired",
        "Test equipment out of date", "Test equipment calibration expired");

    public AttentionTile CalibrationDueTile { get; } = new(AttentionKind.CalibrationDue, "Calibration due",
        $"Due in {TestInstrument.DueSoonDays} days, or not recorded", "Test equipment calibration due or not recorded");

    /// <summary>The four tiles, left to right.</summary>
    public IReadOnlyList<AttentionTile> Tiles => _tiles ??= new[] { OverdueTile, DueSoonTile, CalibrationExpiredTile, CalibrationDueTile };

    private AttentionTile[]? _tiles;

    /// <summary>Test equipment whose calibration has expired (part of <see cref="DueCalibrations"/>).</summary>
    public int ExpiredCalibrationCount => DueCalibrations.Count(c => c.IsExpired);

    /// <summary>Test equipment whose calibration is due soon or not recorded (the rest of <see cref="DueCalibrations"/>).</summary>
    public int CalibrationDueCount => DueCalibrations.Count(c => !c.IsExpired);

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

    /// <summary>The worklist's groups that are shown: every non-empty group, or only the active tile's.</summary>
    public BulkObservableCollection<WorkGroup> WorklistGroups { get; } = new();

    /// <summary>Every row of the shown groups, in order.</summary>
    public IEnumerable<WorkItem> WorklistItems => WorklistGroups.SelectMany(g => g.Items);

    public bool HasWorklistItems => WorklistGroups.Count > 0;

    public string WorklistTitle => Tiles.FirstOrDefault(t => t.Kind == ActiveFilter)?.GroupTitle ?? "Needs attention";

    public string WorklistHint => IsFiltered
        ? "Filtered by the tile above"
        : "Units due for testing and test equipment calibrations, most urgent first";

    /// <summary>The empty state: nothing at all, or nothing in the filtered group.</summary>
    public string WorklistEmptyTitle => IsFiltered ? "Nothing in this group" : "Nothing needs attention";

    public string WorklistEmptyHint => IsFiltered
        ? "Show everything to see the other groups."
        : $"No units are overdue or due in the next {TestSchedule.DueSoonDays} days, and every test equipment calibration is current.";

    /// <summary>Rebuilds the tiles' counts and the worklist from <see cref="DueUnits"/> and <see cref="DueCalibrations"/>.</summary>
    private void RebuildWorklist()
    {
        OverdueTile.Count = OverdueCount;
        DueSoonTile.Count = DueSoonCount;
        CalibrationExpiredTile.Count = ExpiredCalibrationCount;
        CalibrationDueTile.Count = CalibrationDueCount;
        foreach (var tile in Tiles) tile.IsActive = tile.Kind == ActiveFilter;

        var items = DueUnits.Select(d => WorkItem.For(d)).Concat(DueCalibrations.Select(c => WorkItem.For(c))).ToList();
        WorklistGroups.ReplaceAll(Tiles
            .Where(t => ActiveFilter is null || t.Kind == ActiveFilter)
            .Select(t => new WorkGroup(t.Kind, t.GroupTitle, items.Where(i => i.Kind == t.Kind).ToList()))
            .Where(g => g.Items.Count > 0));

        foreach (var name in new[]
                 {
                     nameof(ExpiredCalibrationCount), nameof(CalibrationDueCount), nameof(WorklistItems),
                     nameof(HasWorklistItems), nameof(WorklistEmptyTitle), nameof(WorklistEmptyHint)
                 })
            OnPropertyChanged(name);
    }
}
