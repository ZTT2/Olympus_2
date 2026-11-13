using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>The four groups of the Dashboard's worklist, one per attention tile.</summary>
public enum AttentionKind
{
    /// <summary>Units past their due date, or never tested (<see cref="DueItem.IsOverdue"/>).</summary>
    Overdue,

    /// <summary>Units due within <see cref="TestSchedule.DueSoonDays"/> days (<see cref="DueItem.IsDueSoon"/>).</summary>
    DueSoon,

    /// <summary>Test equipment whose calibration has expired.</summary>
    CalibrationExpired,

    /// <summary>Test equipment whose calibration is due soon or not recorded.</summary>
    CalibrationDue
}

/// <summary>
/// One attention tile at the top of the Dashboard: a count, and a click that filters the worklist to that group
/// (a second click clears the filter).
/// </summary>
public sealed partial class AttentionTile : ObservableObject
{
    public AttentionTile(AttentionKind kind, string label, string hint, string groupTitle)
    {
        Kind = kind;
        Label = label;
        Hint = hint;
        GroupTitle = groupTitle;
    }

    public AttentionKind Kind { get; }

    /// <summary>The tile's name, over its count.</summary>
    public string Label { get; }

    /// <summary>One line under the count saying what it counts.</summary>
    public string Hint { get; }

    /// <summary>The heading of this tile's group in the worklist.</summary>
    public string GroupTitle { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasItems))]
    [NotifyPropertyChangedFor(nameof(IsUrgent))]
    [NotifyPropertyChangedFor(nameof(IsWarning))]
    [NotifyPropertyChangedFor(nameof(StateWord))]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private int _count;

    /// <summary>The worklist is filtered to this tile.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private bool _isActive;

    public bool HasItems => Count > 0;

    /// <summary>Overdue units and expired calibrations need action now; the two "due" tiles can be planned.</summary>
    public bool IsSevere => Kind is AttentionKind.Overdue or AttentionKind.CalibrationExpired;

    /// <summary>A severe tile with items: error colour and "Urgent".</summary>
    public bool IsUrgent => HasItems && IsSevere;

    /// <summary>A "due" tile with items: warning colour and "Due soon".</summary>
    public bool IsWarning => HasItems && !IsSevere;

    /// <summary>The word beside the tile's state icon, so the state is never shown by colour alone.</summary>
    public string StateWord => !HasItems ? "All clear" : IsSevere ? "Urgent" : "Due soon";

    /// <summary>Tooltip and screen-reader name, e.g. "Overdue: 3. Click to show only these."</summary>
    public string AccessibleName => $"{Label}: {Count}. " + (IsActive ? "Click to show everything again." : "Click to show only these.");
}

/// <summary>
/// One row of the worklist: a unit due for testing (<see cref="Unit"/>) or a test equipment calibration
/// (<see cref="Calibration"/>), with the texts the row shows.
/// </summary>
public sealed record WorkItem(AttentionKind Kind, string Title, string Detail, string StateText, bool IsFail, string? DueText,
    DueItem? Unit = null, CalibrationDueItem? Calibration = null)
{
    /// <summary>A unit row offers "Add this test to your schedule".</summary>
    public bool CanSchedule => Unit is not null;

    public bool HasDueText => !string.IsNullOrEmpty(DueText);

    public static WorkItem For(DueItem item) =>
        new(item.IsOverdue ? AttentionKind.Overdue : AttentionKind.DueSoon, item.UnitLabel, item.Detail, item.StateText,
            item.IsOverdue, $"Due {item.NextDueDisplay}", Unit: item);

    public static WorkItem For(CalibrationDueItem item) =>
        new(item.IsExpired ? AttentionKind.CalibrationExpired : AttentionKind.CalibrationDue, item.Label, item.Detail,
            item.StateText, item.IsExpired, null, Calibration: item);
}

/// <summary>A titled group of the worklist (one per tile), e.g. "Overdue for testing (3)".</summary>
public sealed record WorkGroup(AttentionKind Kind, string Title, IReadOnlyList<WorkItem> Items)
{
    public string Header => $"{Title} ({Items.Count})";
}
