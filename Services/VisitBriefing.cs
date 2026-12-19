using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Reporting;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>A unit on the briefing: its name and room, due state, and what the last test found.</summary>
public sealed record BriefingUnit(string Unit, string? Room, string DueText, bool IsOverdue, string LastTime);

/// <summary>The lore of one make and model on the briefing (B4.18): lines from the practice's own findings, and whether the Claude API reworded them.</summary>
public sealed record ModelLoreSection(string Model, IReadOnlyList<string> Lines, bool Reworded);

/// <summary>Everything on a pre-visit briefing sheet (SWS.01), in the order printed.</summary>
public sealed record VisitBriefingData(
    string Site,
    string? Address,
    DateTime VisitDay,
    IReadOnlyList<BriefingUnit> Units,
    IReadOnlyList<string> OpenFollowUps,
    IReadOnlyList<string> Contacts,
    IReadOnlyList<(string Label, string Value)> Access,
    IReadOnlyList<string> PinnedNotes,
    IReadOnlyList<PackingLine> Packing,
    IReadOnlyList<ModelLoreSection>? ModelLore = null);

/// <summary>
/// The pre-visit briefing sheet (glossary: briefing sheet, SWS.01): one printable page before a visit with the due units and what
/// their last test found, the open follow-ups, contacts, the site's access and rules (door codes, PPE), pinned notes and the
/// equipment to pack (shared block #14). <see cref="DueUnits"/> picks the units; <see cref="Pdf"/> prints it with QuestPDF.
/// </summary>
public static class VisitBriefing
{
    /// <summary>How far ahead a unit counts as due on the briefing.</summary>
    public const int DueWithinDays = 60;

    private const string Ink = "#111113", Muted = "#5F5F66", Bad = "#B42318";

    /// <summary>The units to test on the visit: in service, overdue, never tested or due within <see cref="DueWithinDays"/> days of the visit.</summary>
    public static IReadOnlyList<DueItem> DueUnits(IEnumerable<DueItem> units, DateTime visitDay) =>
        units.Where(d => d.Unit.IsInService && d.State is not (DueState.Retired or DueState.NotScheduled)
                         && (d.State is DueState.Overdue or DueState.NeverTested || d.NextDue is { } due && due <= visitDay.Date.AddDays(DueWithinDays)))
            .OrderBy(d => d.NextDue ?? DateTime.MinValue).ToList();

    /// <summary>"15 of 16 passed · failed: CTDIvol accuracy", or "No completed test yet".</summary>
    public static string LastTimeText(DateTime? testDate, SessionResultCount? count) =>
        testDate is null ? "No completed test yet"
        : $"{testDate.Value.ToIsoDay()}: " + (count is null ? "completed"
            : count.FailedTests.Count == 0 ? $"all {count.Judged} passed"
            : $"{count.Passed} of {count.Judged} passed · failed: {string.Join(", ", count.FailedTests.Take(4))}{(count.FailedTests.Count > 4 ? " …" : "")}");

    public static string FileName(string site, DateTime day) => $"{GlobalConfig.SafeFileName(site, "Site")}_briefing_{day.ToIsoDay()}.pdf";

    public static byte[] Pdf(VisitBriefingData b, ReportLetterhead letterhead)
    {
        TestReportService.Configure();
        using var output = new MemoryStream();
        Document.Create(document => document.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(0.6f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(9.5f).FontColor(Ink));
                page.Header().Column(h =>
                {
                    h.Item().Text($"Briefing: {b.Site}").SemiBold().FontSize(15);
                    h.Item().Text(string.Join(" · ", new[] { b.Address, "Visit " + b.VisitDay.ToIsoDay() }.Where(t => !string.IsNullOrWhiteSpace(t))))
                        .FontColor(Muted);
                });
                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(4);
                    Heading(col, $"Due units ({b.Units.Count})");
                    if (b.Units.Count == 0) col.Item().Text("No unit is due.").FontColor(Muted);
                    foreach (var u in b.Units)
                        col.Item().Row(row =>
                        {
                            row.RelativeItem(3).Text(u.Unit + (string.IsNullOrWhiteSpace(u.Room) ? "" : $" · room {u.Room}")).SemiBold();
                            row.RelativeItem(2).AlignRight().Text(u.DueText).FontColor(u.IsOverdue ? Bad : Ink);
                            row.ConstantItem(8);
                            row.RelativeItem(5).Text("Last time " + u.LastTime).FontColor(Muted);
                        });
                    if (b.ModelLore is { Count: > 0 } lore)
                    {
                        Heading(col, "What our own findings say about these models");
                        foreach (var section in lore)
                        {
                            col.Item().Text(section.Model).SemiBold();
                            foreach (var line in section.Lines) col.Item().PaddingLeft(8).Text("• " + line);
                        }
                        if (lore.Any(l => l.Reworded)) col.Item().Text("Reworded by AI (Claude) from counts Olympus made: check it.").FontSize(8).FontColor(Muted);
                    }

                    List(col, "Pinned notes", b.PinnedNotes);
                    List(col, $"Open follow-ups ({b.OpenFollowUps.Count})", b.OpenFollowUps, "No open follow-ups.");
                    if (b.Access.Count > 0)
                    {
                        Heading(col, "Access and rules");
                        foreach (var (label, value) in b.Access)
                            col.Item().Row(row =>
                            {
                                row.ConstantItem(120).Text(label).FontColor(Muted);
                                row.RelativeItem().Text(value);
                            });
                    }

                    List(col, "Contacts", b.Contacts, "No contacts recorded.");
                    Heading(col, "Pack");
                    if (b.Packing.Count == 0) col.Item().Text("No kit is set up for these modalities.").FontColor(Muted);
                    foreach (var p in b.Packing)
                        col.Item().Text($"[ ] {p.KitName}: {p.InstrumentName} ({p.StateText})").FontColor(p.IsProblem ? Bad : Ink);
                });
                page.Footer().AlignRight().Text($"Generated {DateTime.Now.ToString("g", CultureInfo.CurrentCulture)} by Olympus").FontSize(7).FontColor(Muted);
            }))
            .WithMetadata(new DocumentMetadata { Title = $"Briefing: {b.Site}", Creator = letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }

    private static void Heading(ColumnDescriptor col, string text) =>
        col.Item().PaddingTop(8).BorderBottom(0.5f).BorderColor(Muted).PaddingBottom(2).Text(text).SemiBold().FontSize(11);

    private static void List(ColumnDescriptor col, string heading, IReadOnlyList<string> lines, string? empty = null)
    {
        if (lines.Count == 0 && empty is null) return;
        Heading(col, heading);
        if (lines.Count == 0) col.Item().Text(empty!).FontColor(Muted);
        foreach (var line in lines) col.Item().Text("• " + line);
    }
}
