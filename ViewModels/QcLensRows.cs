using System;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// One unit in the QC page's cross-site list (QC-01): its site, its checks due, missed and out of limit today, records awaiting
/// review, the last record, and one status word (S5). Plain data built from <see cref="QcLensUnit"/>; Enter opens it in the Site Workspace.
/// </summary>
public sealed class QcLensRow
{
    // Status words, worst first (the list's default order).
    public const string OutOfLimitWord = "Out of limit", MissedWord = "Missed", ReviewWord = "Awaiting review", DueWord = "Due today",
        UpToDateWord = "Up to date", NoChecklistWord = "No checklist";

    public QcLensRow(QcLensUnit data)
    {
        Data = data;
        UnitText = ExportService.UnitLabel(data.Unit);
        (StatusWord, StatusTone, Severity) = data switch
        {
            { Checks: 0 } => (NoChecklistWord, StatusBadgeCell.Neutral, 5),
            { OutOfLimit: > 0 } => (OutOfLimitWord, StatusBadgeCell.Bad, 0),
            { Missed: > 0 } => (MissedWord, StatusBadgeCell.Warn, 1),
            { AwaitingReview: > 0 } => (ReviewWord, StatusBadgeCell.Info, 2),
            { Due: > 0 } => (DueWord, StatusBadgeCell.Info, 3),
            _ => (UpToDateWord, StatusBadgeCell.Ok, 4)
        };
    }

    public QcLensUnit Data { get; }
    public int SiteId => Data.SiteId;
    public int UnitId => Data.Unit.id ?? 0;
    public string UnitText { get; }
    public string SiteName => Data.SiteName;
    public string Modality => Data.Unit.Modality ?? string.Empty;
    public string Room => Data.Unit.Room is { Length: > 0 } r ? $"Room {r}" : string.Empty;
    public bool HasChecklist => Data.Checks > 0;
    public int Due => Data.Due;
    public int Missed => Data.Missed;
    public int OutOfLimit => Data.OutOfLimit;
    public int AwaitingReview => Data.AwaitingReview;
    public bool HasMissed => Missed > 0;
    public bool HasOutOfLimit => OutOfLimit > 0;

    // A zero shows as a dash, so the numbers that matter stand out; a unit with no checklist shows dashes throughout.
    public string DueText => Count(Due);
    public string MissedText => Count(Missed);
    public string OutOfLimitText => Count(OutOfLimit);
    public string ReviewText => Count(AwaitingReview);
    public string LastRecordedText => Data.LastRecorded is { } d ? d.ToIsoDay() : "Never";

    public string StatusWord { get; }
    public string StatusTone { get; }

    /// <summary>0 for the worst (out of limit) to 5 (no checklist): the list's worst-first order.</summary>
    public int Severity { get; }

    /// <summary>The row's line for a screen reader.</summary>
    public string AccessibleText => $"{UnitText}, {SiteName}: {StatusWord}";

    private static string Count(int n) => n == 0 ? "–" : n.ToString(CultureInfo.CurrentCulture);
}

/// <summary>A technologist's record waiting for review, as a row of the QC page's Awaiting review tab (QC-03).</summary>
public sealed partial class QcReviewRow : ObservableObject
{
    public QcReviewRow(QcReviewItem item, string unitText, string siteName, int siteId)
    {
        Item = item;
        UnitText = unitText;
        SiteName = siteName;
        SiteId = siteId;
    }

    public QcReviewItem Item { get; }
    public int RecordId => Item.Record.Id;
    public int UnitId => Item.Record.UnitId;
    public int SiteId { get; }
    public string UnitText { get; }
    public string SiteName { get; }
    public string CheckName => Item.CheckName;
    public string ValueText => Item.Record.Value?.ToString(CultureInfo.CurrentCulture) ?? "No value";
    public string LimitText => Item.LimitText;
    public bool IsOutOfLimit => Item.Record.Status == QualityControl.Fail;

    /// <summary>The result as a word (S5): Pass, Out of limit, or Recorded for a check with no limits.</summary>
    public string ResultWord => Item.Record.Status switch
    {
        QualityControl.Fail => QcLensRow.OutOfLimitWord,
        QualityControl.Pass => "Pass",
        _ => "Recorded"
    };

    public string ResultTone => Item.Record.Status switch
    {
        QualityControl.Fail => StatusBadgeCell.Bad,
        QualityControl.Pass => StatusBadgeCell.Ok,
        _ => StatusBadgeCell.Neutral
    };

    public string EnteredBy => Item.Record.PerformedBy ?? string.Empty;
    public string WhenText => Item.Record.Performed.ToIsoDay();
    public DateTime Performed => Item.Record.Performed;

    /// <summary>Ticked for Mark Reviewed or Reject (several at once).</summary>
    [ObservableProperty] private bool _isChecked;

    /// <summary>The technologist's note on the value, or null.</summary>
    public string? Notes => string.IsNullOrWhiteSpace(Item.Record.Notes) ? null : Item.Record.Notes.Trim();

    public bool HasNotes => Notes is not null;

    /// <summary>QC.11: a value the review must look at: out of limit, or with a note. A passing value with no note is not.</summary>
    public bool IsException => IsOutOfLimit || HasNotes;

    /// <summary>Review by exception's order (QC.11): failures, then notes, then the rest.</summary>
    public int ExceptionRank => IsOutOfLimit ? 0 : HasNotes ? 1 : 2;
}
