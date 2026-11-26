using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;

namespace Olympus_2.Services;

/// <summary>A thickness as read from free text: mm, and whether it is a lead equivalent (mm Pb).</summary>
public readonly record struct ThicknessValue(double Millimetres, bool IsLeadEquivalent)
{
    /// <summary>"80 mm" or "0.8 mm Pb".</summary>
    public override string ToString() =>
        Millimetres.ToString("0.##", CultureInfo.CurrentCulture) + (IsLeadEquivalent ? " mm Pb" : " mm");
}

/// <summary>How the thickness-text rule (D124) changed the reading of one saved text.</summary>
public enum ThicknessTextChange
{
    /// <summary>Read as a number before, unreadable now.</summary>
    Unreadable,

    /// <summary>Read as a lead equivalent before and not now (or the other way round).</summary>
    LeadChanged,

    /// <summary>Read as another number of mm.</summary>
    ValueChanged
}

/// <summary>
/// One saved thickness text that the rule reads differently: a design barrier's field (<see cref="VerificationId"/> null)
/// or a Complete or Signed verification barrier's specification. <see cref="Now"/> is null when the text is now unreadable.
/// </summary>
public sealed record ThicknessTextReviewEntry(
    int DesignId,
    int? VerificationId,
    DateTime? Date,
    string? Status,
    string BarrierKey,
    string? BarrierName,
    string Field,
    string Text,
    ThicknessValue? Was,
    ThicknessValue? Now)
{
    public ThicknessTextChange Change =>
        Now is null ? ThicknessTextChange.Unreadable
        : Was is { } was && was.IsLeadEquivalent != Now.Value.IsLeadEquivalent ? ThicknessTextChange.LeadChanged
        : ThicknessTextChange.ValueChanged;
}

/// <summary>
/// "Thickness text re-read" (A15-02, D124): saved thickness text whose reading by <see cref="ThicknessParser"/> differs
/// from <see cref="LegacyThicknessParser"/>'s, for the text as it is now (computed, never stored). Design barriers of
/// designs that are not drafts (Existing, Specified, Required (designer)) and verification barriers' Specified of
/// Complete or Signed verifications; a draft just uses the rule. Read-only: nothing is recalculated, re-evaluated or
/// written. A design barrier shows and prints <see cref="Note"/>.
/// </summary>
public static class ThicknessTextReview
{
    /// <summary>The review list's section and reason, and the note's opening words.</summary>
    public const string Reason = "Thickness text re-read";

    /// <summary>The field names, as the design editor labels them.</summary>
    public const string ExistingField = "Existing";

    public const string SpecifiedField = "Specified";
    public const string RequiredField = "Required (designer)";

    private const string DraftStatus = "Draft";

    private static CultureInfo C => CultureInfo.CurrentCulture;

    /// <summary>The reading of <paramref name="text"/> by the rule in force; null when unreadable.</summary>
    public static ThicknessValue? Read(string? text) =>
        ThicknessParser.TryParse(text, out var mm, out var lead) ? new ThicknessValue(mm, lead) : null;

    /// <summary>
    /// The reading before the rule; null when unreadable. The old reader throws on some saved text (non-ASCII digits reach
    /// double parsing): such text was unreadable then too, so one bad record never stops the review.
    /// </summary>
    internal static ThicknessValue? ReadLegacy(string? text)
    {
        try
        {
            return LegacyThicknessParser.TryParse(text, out var mm, out var lead) ? new ThicknessValue(mm, lead) : null;
        }
        catch (Exception e) when (e is FormatException or OverflowException)
        {
            return null;
        }
    }

    /// <summary>True when the old and new readings of a non-blank <paramref name="text"/> differ.</summary>
    public static bool IsReRead(string? text, out ThicknessValue? was, out ThicknessValue? now)
    {
        was = null;
        now = null;
        if (string.IsNullOrWhiteSpace(text)) return false;
        was = ReadLegacy(text);
        now = Read(text);
        return (was, now) switch
        {
            (null, null) => false,
            ({ } a, { } b) => a.IsLeadEquivalent != b.IsLeadEquivalent || Math.Abs(a.Millimetres - b.Millimetres) > 1e-9,
            _ => true
        };
    }

    /// <summary>"Thickness text re-read 25/11/2026 (software correction): '8 CMU' was read as 80 mm, now unreadable".</summary>
    public static string Note(DateTime date, string text, ThicknessValue? was, ThicknessValue? now) =>
        $"{Reason} {date.ToString("d", C)} (software correction): '{text.Trim()}' was read as {Describe(was)}, now {Describe(now)}";

    /// <inheritdoc cref="Note(DateTime, string, ThicknessValue?, ThicknessValue?)"/>
    public static string Note(DateTime date, ThicknessTextReviewEntry entry) => Note(date, entry.Text, entry.Was, entry.Now);

    /// <summary>A reading as text, "unreadable" for none.</summary>
    public static string Describe(ThicknessValue? value) => value?.ToString() ?? "unreadable";

    /// <summary>Each re-read field of the design's barriers, in barrier order; none for a draft design.</summary>
    internal static List<(ShieldingBarrier Barrier, ThicknessTextReviewEntry Entry)> Reviewed(ShieldingDesign design)
    {
        var list = new List<(ShieldingBarrier, ThicknessTextReviewEntry)>();
        if (string.Equals(design.Status, DraftStatus, StringComparison.Ordinal)) return list;
        foreach (var barrier in design.Barriers)
        foreach (var (field, text) in Fields(barrier))
            if (IsReRead(text, out var was, out var now))
                list.Add((barrier, new ThicknessTextReviewEntry(design.DesignID ?? 0, null, null, design.Status,
                    ShieldingVerificationBarrier.KeyFor(barrier), barrier.Name, field, text!, was, now)));
        return list;
    }

    /// <summary>The design's re-read fields, in barrier order; none for a draft design.</summary>
    public static List<ThicknessTextReviewEntry> ReviewDesign(ShieldingDesign design) => Reviewed(design).Select(r => r.Entry).ToList();

    /// <summary>The re-read specifications of a Complete or Signed verification (none otherwise). Its stored result is not re-evaluated.</summary>
    public static List<ThicknessTextReviewEntry> ReviewVerification(ShieldingVerification v)
    {
        var list = new List<ThicknessTextReviewEntry>();
        if (!v.IsComplete || v.Id is not { } id) return list;
        foreach (var barrier in v.Barriers)
            if (IsReRead(barrier.SpecifiedThickness, out var was, out var now))
                list.Add(new ThicknessTextReviewEntry(v.DesignId, id, v.Date, v.Status, barrier.BarrierKey, barrier.BarrierName,
                    SpecifiedField, barrier.SpecifiedThickness!, was, now));
        return list;
    }

    /// <summary>The notes a design barrier shows and prints, one line per re-read field; null when none (or a draft design).</summary>
    public static string? NoteFor(ShieldingDesign design, ShieldingBarrier barrier, DateTime today)
    {
        if (string.Equals(design.Status, DraftStatus, StringComparison.Ordinal)) return null;
        var notes = new List<string>();
        foreach (var (_, text) in Fields(barrier))
            if (IsReRead(text, out var was, out var now))
                notes.Add(Note(today, text!, was, now));
        return notes.Count == 0 ? null : string.Join(Environment.NewLine, notes);
    }

    /// <summary>Every listed design field (design id order), then every listed verification specification. Only reads.</summary>
    public static List<ThicknessTextReviewEntry> Scan()
    {
        var entries = new List<ThicknessTextReviewEntry>();
        var designs = ShieldingManager.GetDesignCountsByUnit().Keys.Order()
            .SelectMany(unitId => ShieldingManager.GetDesignsForUnit(unitId))
            .Where(d => d.DesignID is not null)
            .OrderBy(d => d.DesignID)
            .ToList();
        foreach (var summary in designs.Where(d => !string.Equals(d.Status, DraftStatus, StringComparison.Ordinal)))
            if (ShieldingManager.GetDesign(summary.DesignID!.Value) is { } design)
                entries.AddRange(ReviewDesign(design));

        foreach (var summary in designs)
        foreach (var row in ShieldingVerificationManager.GetForDesign(summary.DesignID!.Value).Where(v => v is { IsComplete: true, Id: not null }))
            if (ShieldingVerificationManager.Get(row.Id!.Value) is { } v)
                entries.AddRange(ReviewVerification(v));

        return entries;
    }

    private static IEnumerable<(string Field, string? Text)> Fields(ShieldingBarrier barrier)
    {
        yield return (ExistingField, barrier.Thickness);
        yield return (SpecifiedField, barrier.SpecifiedThickness);
        yield return (RequiredField, barrier.RequiredByDesigner);
    }
}
