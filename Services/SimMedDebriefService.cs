using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Models.SimMed;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>
/// The debrief of a saved sim run as a PDF (D151): who was on it, the expected actions (met, late, missed), the range of
/// the vitals, the phases, assessments and decisions with the vitals at each, every event, and the notes. For the debrief
/// and the course file; the patient is invented, so nothing in it is a patient record.
/// </summary>
public static class SimMedDebriefService
{
    private const string Ink = "#111113";
    private const string Muted = "#5F5F66";
    private const string Rule = "#D4D4D8";
    private const string Good = "#1B7F4B";
    private const string Bad = "#B42318";

    public static byte[] GeneratePdf(SimRunRecord run, ReportLetterhead letterhead)
    {
        TestReportService.Configure();
        var expectations = SimRunReview.Expectations(run);
        var team = SimRunReview.TeamEvents(run);
        using var ms = new MemoryStream();
        Document.Create(doc => doc.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(0.6f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontSize(9).FontColor(Ink).FontFamily("Lato"));
                page.Header().Column(header =>
                {
                    header.Item().ShowOnce().Element(l => ReportLetterhead.Compose(l, letterhead));
                    header.Item().BorderBottom(0.75f).BorderColor(Rule).PaddingBottom(6).Column(col =>
                    {
                        col.Item().Text("SIM MED DEBRIEF · TRAINING RECORD").FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
                        col.Item().Text(run.Title).FontSize(13).SemiBold();
                        col.Item().Text($"{run.StartedAt.ToLocalTime().ToString("f", CultureInfo.CurrentCulture)} · {SimRunReview.Clock(run.DurationSeconds)}")
                            .FontColor(Muted);
                    });
                });
                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(12);
                    col.Item().Element(c => Facts(c, run));
                    if (expectations.Count > 0) col.Item().Element(c => Expectations(c, expectations));
                    col.Item().Element(c => List(c, "Vitals over the run", SimRunReview.VitalsRange(run)));
                    col.Item().Element(c => Events(c, "Phases, assessments and decisions", team));
                    if (!string.IsNullOrWhiteSpace(run.Notes)) col.Item().Element(c => List(c, "Notes", [run.Notes!]));
                    col.Item().Element(c => Events(c, "Every event", run.Events));
                    col.Item().PaddingTop(8).Text("A simulated patient: the values are teaching values, not clinical data.").FontSize(7.5f).FontColor(Muted);
                });
                page.Footer().BorderTop(0.75f).BorderColor(Rule).PaddingTop(5).Row(row =>
                {
                    row.RelativeItem().Text($"Generated {DateTime.Now.ToString("g", CultureInfo.CurrentCulture)} by Olympus").FontSize(7).FontColor(Muted);
                    row.ConstantItem(80).AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7).FontColor(Muted));
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            }))
            .WithMetadata(new DocumentMetadata
            {
                Title = $"Sim Med debrief: {run.Title}", Author = run.OwnerName, Creator = letterhead.CreatorName, Producer = "Olympus (QuestPDF)"
            })
            .GeneratePdf(ms);
        return ms.ToArray();
    }

    private static void Facts(IContainer c, SimRunRecord run) => c.Table(t =>
    {
        t.ColumnsDefinition(d =>
        {
            d.ConstantColumn(90);
            d.RelativeColumn();
        });
        void Row(string label, string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            t.Cell().PaddingVertical(2).Text(label).FontColor(Muted);
            t.Cell().PaddingVertical(2).Text(value);
        }

        var p = run.Patient;
        Row("Team", run.TeamLabel);
        Row("Trainees", string.Join("; ", run.Trainees.Select(x => string.IsNullOrWhiteSpace(x.Role) ? x.DisplayName : $"{x.Role}: {x.DisplayName}")));
        Row("Patient", $"{p.Name}, {p.AgeYears} y, {p.Sex.ToString().ToLowerInvariant()}, {p.WeightKg.ToString("0.#", CultureInfo.CurrentCulture)} kg" +
                       (string.IsNullOrWhiteSpace(p.PresentingComplaint) ? "" : " · " + p.PresentingComplaint));
        Row("Comorbidities", string.Join(", ", p.Comorbidities.Select(x => Comorbidities.Info(x).Name).Concat(p.CustomComorbidities.Select(x => x.Name))));
        Row("Saved by", run.OwnerName);
    });

    private static void Expectations(IContainer c, IReadOnlyList<ExpectationResult> rows) => c.Column(col =>
    {
        col.Item().Element(Heading("Expected actions"));
        col.Item().Table(t =>
        {
            t.ColumnsDefinition(d =>
            {
                d.RelativeColumn(3);
                d.RelativeColumn(2);
                d.ConstantColumn(50);
                d.ConstantColumn(50);
                d.ConstantColumn(55);
            });
            foreach (var h in new[] { "Action", "Phase", "By", "Done", "Result" })
                t.Cell().BorderBottom(0.5f).BorderColor(Rule).PaddingBottom(2).Text(h).FontColor(Muted).FontSize(8);
            foreach (var r in rows)
            {
                t.Cell().PaddingVertical(2).Text(r.ActionName);
                t.Cell().PaddingVertical(2).Text(r.PhaseName).FontColor(Muted);
                t.Cell().PaddingVertical(2).Text(SimRunReview.Clock(r.BySeconds));
                t.Cell().PaddingVertical(2).Text(r.DoneAt is { } d ? SimRunReview.Clock(d) : "—");
                t.Cell().PaddingVertical(2).Text(r.State.ToString()).SemiBold().FontColor(r.State == ExpectationState.Met ? Good : Bad);
            }
        });
    });

    private static void Events(IContainer c, string title, IReadOnlyList<SimEvent> events) => c.Column(col =>
    {
        col.Item().Element(Heading(title));
        if (events.Count == 0) col.Item().Text("None.").FontColor(Muted);
        col.Item().Table(t =>
        {
            t.ColumnsDefinition(d =>
            {
                d.ConstantColumn(40);
                d.RelativeColumn(3);
                d.RelativeColumn(2);
            });
            foreach (var e in events)
            {
                t.Cell().PaddingVertical(1.5f).Text(SimRunReview.Clock(e.Seconds)).FontColor(Muted);
                t.Cell().PaddingVertical(1.5f).Text(e.Text);
                t.Cell().PaddingVertical(1.5f).Text(e.Vitals.ToString()).FontSize(8).FontColor(Muted);
            }
        });
    });

    private static void List(IContainer c, string title, IEnumerable<string> lines) => c.Column(col =>
    {
        col.Item().Element(Heading(title));
        foreach (var line in lines) col.Item().PaddingTop(2).Text(line);
    });

    private static Action<IContainer> Heading(string title) => c =>
        c.PaddingBottom(2).Text(title.ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
}
