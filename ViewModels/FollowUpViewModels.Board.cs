using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

// The Board view (FUP.11): the filtered follow-ups as lanes by stage (Not told, Told, Awaiting service, Retest booked, Resolved).
// Dragging a card to another lane (or its Move To menu) changes what the stage stands for: the day told, what it waits on, or
// Resolve. The board is a view of the filter bar's view switch, so the List stays the default.
public partial class FollowUpsViewModel
{
    public const string BoardMode = "Board";

    /// <summary>Resolved follow-ups closed within this many days are shown in the Resolved lane.</summary>
    public const int BoardResolvedDays = 30;

    public bool IsBoard => Filters.ViewMode == BoardMode;

    /// <summary>The board's lanes, in stage order.</summary>
    public BulkObservableCollection<FollowUpLane> BoardLanes { get; } = new();

    private void RebuildBoard(FilterQuery query)
    {
        if (!IsBoard)
        {
            if (BoardLanes.Count > 0) BoardLanes.ReplaceAll(Array.Empty<FollowUpLane>());
            return;
        }

        var since = DateTime.Today.AddDays(-BoardResolvedDays);
        var resolved = _all.Where(r => !r.Issue.IsOpen && r.Issue.ResolvedDate?.ToLocalTime().Date >= since && MatchesFilters(r, query))
            .OrderByDescending(r => r.Issue.ResolvedDate);
        var cards = Items.Concat(resolved).ToList();
        BoardLanes.ReplaceAll(FollowUpStages.All.Select(stage => new FollowUpLane(stage, cards.Where(r => r.Stage == stage).ToList(), this)));
    }

    /// <summary>A card can move to <paramref name="stage"/>: the user may edit, the card is open and the stage is another one.</summary>
    public bool CanMove(IssueRow row, string stage) => CanEdit && row.Issue.IsOpen && row.Stage != stage && FollowUpStages.All.Contains(stage)
                                                      && (stage != FollowUpStages.RetestBooked || row.Unit is not null)
                                                      && (row.Stage != FollowUpStages.RetestBooked || stage == FollowUpStages.Resolved);

    /// <summary>
    /// Moves a card to another lane (a drop, or the card's Move To menu), in one write with Undo: Not told clears the day told;
    /// Told sets it (today, when not set) and clears the waiting reason; Awaiting service and Retest booked set the waiting
    /// reason (and the day told); Resolved selects the card and asks for the resolution in the sheet.
    /// </summary>
    public async Task MoveToStage(IssueRow row, string stage)
    {
        if (!CanMove(row, stage)) return;
        if (stage == FollowUpStages.Resolved)
        {
            Selected = row;
            ValidationMessage = row.HasPassedSince
                ? "A later test passed this test: use Resolve on the banner, or Resolve… to describe the fix."
                : "Describe how the fault was fixed with Resolve… to close it.";
            return;
        }

        var issue = row.Issue;
        if (stage == FollowUpStages.RetestBooked)
        {
            BookRetestFromBoard(row);
            return;
        }

        DateTime? told = stage == FollowUpStages.NotTold ? null : issue.NotifiedDate ?? DateTime.Today;
        var waiting = stage == FollowUpStages.AwaitingService
            ? issue.Track.WaitingOn is WaitingReasons.ServiceEngineer or WaitingReasons.Parts ? issue.Track.WaitingOn : WaitingReasons.ServiceEngineer
            : row.IsAwaitingService ? null : issue.Track.WaitingOn;   // leaving Awaiting service ends that wait; other waits stay
        var tracking = issue.Track with
        {
            WaitingOn = waiting, RemindDate = waiting is null ? null : issue.Track.RemindDate, WaitingNote = waiting is null ? null : issue.Track.WaitingNote
        };
        var (id, severity, responsible, oldTold, oldTracking) = (issue.Id, issue.Severity, issue.Responsible, issue.NotifiedDate, issue.Track);
        await WriteWithUndoAsync($"Moved to {stage}", () => TestIssues.Update(id, severity, responsible, told, tracking),
            () => TestIssues.Update(id, severity, responsible, oldTold, oldTracking), new[] { id }, "Could not move the follow-up.");
    }

    /// <summary>A drop on Retest booked: the unit's retest goes on the calendar today (the corrective action loop's Book Retest).</summary>
    private void BookRetestFromBoard(IssueRow row)
    {
        if (row.Unit is not { } unit || GlobalConfig.currentUser is not { } me) return;
        Planning.BookingGuard.Run(Dialog, RetestOffer.TodayBooking(unit, me), () => BookRetestNow(row, unit));
    }

    private bool BookRetestNow(IssueRow row, Units unit)
    {
        int? taskId = null;
        if (!Try("Calendar", () => taskId = RetestOffer.BookToday(unit, row.ServiceCall), failure: RetestOffer.Failure)) return false;
        NotifyUser("Calendar", RetestOffer.Booked(taskId), taskId is not null);
        Reload(keepEdits: true);
        return true;
    }

    /// <summary>The units of open follow-ups whose test is already on the calendar (an open task), for the Retest booked lane.</summary>
    private static HashSet<int> BookedUnits(IEnumerable<TestIssue> issues, IReadOnlyDictionary<int, Models.Units> units) =>
        issues.Where(i => i.IsOpen).Select(i => i.UnitId).Distinct()
            .Where(id => units.TryGetValue(id, out var unit) && RetestBooking.IsBooked(unit)).ToHashSet();

    /// <summary>A card's Move To menu item (the keyboard way to move a card).</summary>
    [RelayCommand]
    private Task MoveCard(FollowUpMove? move) => move is null ? Task.CompletedTask : MoveToStage(move.Row, move.Stage);
}

/// <summary>A lane of the Follow-ups board: its stage, its cards and a count.</summary>
public sealed partial class FollowUpLane : ObservableObject
{
    public FollowUpLane(string stage, IReadOnlyList<IssueRow> cards, FollowUpsViewModel page)
    {
        Stage = stage;
        Cards = cards.Select(c => new FollowUpCard(c, page)).ToList();
    }

    public string Stage { get; }
    public IReadOnlyList<FollowUpCard> Cards { get; }
    public string CountText => Cards.Count.ToString(System.Globalization.CultureInfo.CurrentCulture);
    public bool IsEmpty => Cards.Count == 0;

    /// <summary>A dragged card is over this lane and may drop here.</summary>
    [ObservableProperty] private bool _isDropTarget;
}

/// <summary>A card on the board: the row and the lanes it can move to (its Move To menu).</summary>
public sealed class FollowUpCard
{
    public FollowUpCard(IssueRow row, FollowUpsViewModel page)
    {
        Row = row;
        Moves = FollowUpStages.All.Where(s => page.CanMove(row, s)).Select(s => new FollowUpMove(row, s)).ToList();
    }

    public IssueRow Row { get; }
    public IReadOnlyList<FollowUpMove> Moves { get; }
    public bool CanMove => Moves.Count > 0;
}

/// <summary>One Move To choice of a card.</summary>
public sealed record FollowUpMove(IssueRow Row, string Stage)
{
    public string Label => "Move to " + Stage;
}
