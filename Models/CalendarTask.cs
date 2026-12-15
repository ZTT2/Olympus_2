using System;
using System.IO;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Boards;

namespace Olympus_2.Models;

/// <summary>
/// A task: a card on a task board and, when it has a date, an entry on the dashboard calendar. A completed and
/// approved task stays on its board's Done column and counts as archived after the board's archive period.
/// </summary>
public partial class CalendarTask : ObservableObject
{
    /// <summary>UI state only: highlighted in the dashboard agenda. Not stored.</summary>
    [ObservableProperty] private bool _isSelected;

    public CalendarTask()
    {
    }

    /// <summary>A copy of <paramref name="other"/>'s data (not its UI state <see cref="IsSelected"/>): a task editor works on this and writes it back with <see cref="CopyFrom"/> only after the save succeeded.</summary>
    public CalendarTask(CalendarTask other) => CopyFrom(other);

    /// <summary>Copies every stored or read-with-the-task property of <paramref name="other"/> into this task; <see cref="IsSelected"/> is UI state and stays.</summary>
    public void CopyFrom(CalendarTask other)
    {
        Id = other.Id;
        Name = other.Name;
        Description = other.Description;
        StartAt = other.StartAt;
        EndAt = other.EndAt;
        Notes = other.Notes;
        AssignedUserId = other.AssignedUserId;
        AssignedUserName = other.AssignedUserName;
        CreatedByUserId = other.CreatedByUserId;
        IsCompleted = other.IsCompleted;
        CompletedAt = other.CompletedAt;
        IsApproved = other.IsApproved;
        ApprovedByUserId = other.ApprovedByUserId;
        ApprovedAt = other.ApprovedAt;
        BoardId = other.BoardId;
        ColumnId = other.ColumnId;
        CardOrder = other.CardOrder;
        IsScheduled = other.IsScheduled;
        UnitId = other.UnitId;
        SiteId = other.SiteId;
        FollowUpId = other.FollowUpId;
        BoardName = other.BoardName;
        ColumnName = other.ColumnName;
        ColumnType = other.ColumnType;
        ArchiveAfterDays = other.ArchiveAfterDays;
        UnitSerialNumber = other.UnitSerialNumber;
        UnitModality = other.UnitModality;
        SiteName = other.SiteName;
        FollowUpName = other.FollowUpName;
        FollowUpSeverity = other.FollowUpSeverity;
        Kind = other.Kind;
        UnitSiteId = other.UnitSiteId;
        VisitUnitIds = other.VisitUnitIds is null ? null : new System.Collections.Generic.List<int>(other.VisitUnitIds);
        VisitUnitsTested = other.VisitUnitsTested;
        SiteAnswer = other.SiteAnswer;
        CoverMark = other.CoverMark;
        CopyPlanFrom(other);
    }

    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime StartAt { get; set; }
    public DateTime EndAt { get; set; }
    public string? Notes { get; set; }

    public int AssignedUserId { get; set; }
    public string AssignedUserName { get; set; } = string.Empty;
    public int CreatedByUserId { get; set; }

    public bool IsCompleted { get; set; }
    public DateTime? CompletedAt { get; set; }

    public bool IsApproved { get; set; }
    public int? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }

    /// <summary>The board the task is on (0 until it is saved; a new task goes on the default board).</summary>
    public int BoardId { get; set; }

    /// <summary>The board column the task sits in (0 until it is saved; a new task goes in the board's first To do column).</summary>
    public int ColumnId { get; set; }

    /// <summary>Position in its column, smallest first.</summary>
    public int CardOrder { get; set; }

    /// <summary>False for a task with no date yet: it is on a board only and never on the calendar.</summary>
    public bool IsScheduled { get; set; } = true;

    /// <summary>Optional links to the unit, site and follow-up the task is about.</summary>
    public int? UnitId { get; set; }
    public int? SiteId { get; set; }
    public int? FollowUpId { get; set; }

    /// <summary>What the work is: a visit, a retest, a test that is due, or any other task (BRD-02).</summary>
    public TaskKind Kind { get; set; }

    /// <summary>
    /// A visit's units (<c>CalendarTaskUnits</c>): read with <see cref="CalendarTaskRepository.FillVisitUnits"/>, written by the
    /// save when not null (null leaves the stored list as it is).
    /// </summary>
    public System.Collections.Generic.List<int>? VisitUnitIds { get; set; }

    /// <summary>How many of the visit's units have a test on or after the visit's day (read with the units, never written).</summary>
    public int VisitUnitsTested { get; set; }

    /// <summary>The site's newest visit answer to this planned task (BRD.17), read with the visit units; never written.</summary>
    public VisitAnswer? SiteAnswer { get; set; }

    /// <summary>"3 of 5 units tested" for a visit that lists units; null otherwise.</summary>
    public string? VisitProgressText => Kind == TaskKind.Visit && VisitUnitIds is { Count: > 0 } units
        ? TaskKinds.VisitProgressText(VisitUnitsTested, units.Count) : null;

    /// <summary>The site of the linked unit (read with the task, never written).</summary>
    public int? UnitSiteId { get; set; }

    /// <summary>The site the task is about: its own site link, else its unit's site; null for neither.</summary>
    public int? WorkSiteId => SiteId ?? UnitSiteId;

    /// <summary>The kind in words ("Visit", "Test due").</summary>
    public string KindText => TaskKinds.Text(Kind);

    // Read with the task, never written: the names behind the IDs above.
    public string BoardName { get; set; } = string.Empty;
    public string ColumnName { get; set; } = string.Empty;
    public BoardColumnType ColumnType { get; set; }
    public int ArchiveAfterDays { get; set; } = TaskBoard.DefaultArchiveAfterDays;
    public string? UnitSerialNumber { get; set; }
    public string? UnitModality { get; set; }
    public string? SiteName { get; set; }
    public string? FollowUpName { get; set; }
    public string? FollowUpSeverity { get; set; }

    public bool HasUnit => UnitId is not null;
    public bool HasSite => SiteId is not null;
    public bool HasFollowUp => FollowUpId is not null;

    /// <summary>One line naming what the task is linked to ("DEMO-CT-401 · Providence Imaging Center"); empty when nothing.</summary>
    public string LinkText
    {
        get
        {
            var parts = new System.Collections.Generic.List<string>();
            if (HasUnit) parts.Add(string.IsNullOrWhiteSpace(UnitSerialNumber) ? "Unit" : UnitSerialNumber!);
            if (!string.IsNullOrWhiteSpace(SiteName)) parts.Add(SiteName!);
            if (HasFollowUp) parts.Add(string.IsNullOrWhiteSpace(FollowUpSeverity) ? "follow-up" : $"follow-up, {FollowUpSeverity}");
            return string.Join(" · ", parts);
        }
    }

    public bool HasLink => LinkText.Length > 0;

    /// <summary>Where the card sits, as the Schedule shows it ("Practice · In progress"); empty before the task is saved.</summary>
    public string BoardColumnText => string.IsNullOrWhiteSpace(ColumnName) ? string.Empty : $"{BoardName} · {ColumnName}";

    public bool HasBoardColumn => BoardColumnText.Length > 0;

    /// <summary>Completed and approved: finished, off the calendar, in a Done column until it is archived.</summary>
    public bool IsFinished => IsCompleted && IsApproved;

    /// <summary>The day a finished task is archived; null while it is not finished.</summary>
    public DateTime? ArchivesOn => BoardRules.ArchivesOn(IsCompleted, IsApproved, CompletedAt, ApprovedAt, ArchiveAfterDays);

    /// <summary>The date line of a card: "Not scheduled", "Today", "Thu 12 Nov", or when it was completed or will be archived.</summary>
    public string CardDateText
    {
        get
        {
            if (IsFinished && ArchivesOn is { } archive) return $"Archives {archive:d MMM}";
            if (IsCompleted && CompletedAt is { } done) return $"Completed {done:d MMM}";
            if (!IsScheduled) return "Not scheduled";
            return StartAt.Date == DateTime.Today ? "Today" : $"{StartAt:ddd d MMM}";
        }
    }

    public string TimeRangeText => StartAt.Date == EndAt.Date
        ? $"{StartAt:h:mm tt} – {EndAt:h:mm tt}"
        : $"{StartAt:MMM d, h:mm tt} – {EndAt:MMM d, h:mm tt}";

    /// <summary>Not yet completed and already past its end time.</summary>
    public bool IsOverdue => IsScheduled && !IsCompleted && EndAt < DateTime.Now;

    /// <summary>Completed by the assignee and waiting for an administrator's sign-off.</summary>
    public bool IsAwaitingApproval => IsCompleted && !IsApproved;

    /// <summary>Approved before completion: waiting for the assignee to finish.</summary>
    public bool IsApprovedPending => IsApproved && !IsCompleted;

    public bool IsOpen => !IsCompleted && !IsApproved && !IsOverdue;

    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);

    public string StatusText => IsAwaitingApproval ? "Awaiting approval"
        : IsApprovedPending ? "Approved – not yet complete"
        : IsOverdue ? "Overdue"
        : "Open";

    /// <summary>Time shown on a day's agenda: "All day", a time range, or the span for multi-day tasks.</summary>
    public string ScheduleText => !IsScheduled ? "Not scheduled"
        : StartAt.Date == EndAt.Date || EndAt == StartAt.Date.AddDays(1)
            ? (StartAt.TimeOfDay == TimeSpan.Zero && EndAt == StartAt.Date.AddDays(1) ? "All day" : TimeRangeText)
            : $"{StartAt:ddd MMM d, h:mm tt} – {EndAt:ddd MMM d, h:mm tt}";

    public string AssigneeInitials => User.InitialsOf(AssignedUserName);
}

/// <summary>An image attached to a task. The bytes live in the database, not on disk.</summary>
public class TaskAttachment
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public byte[] Data { get; set; } = Array.Empty<byte>();
    public DateTime AddedAt { get; set; }

    /// <summary>Decoded once when loaded so the UI does not re-decode on every binding pass.</summary>
    public Bitmap? Thumbnail { get; private set; }

    public void LoadThumbnail()
    {
        try
        {
            using var stream = new MemoryStream(Data);
            Thumbnail = new Bitmap(stream);
        }
        catch (Exception)
        {
            Thumbnail = null; // Not a decodable image; the UI falls back to the file name.
        }
    }
}
