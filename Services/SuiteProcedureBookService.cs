using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>One step of a test in the procedure book: its text, and the picture (bytes) when it has one that can be read.</summary>
public sealed record ProcedureStep(string Text, byte[]? Image, string? Caption);

/// <summary>One test of the procedure book.</summary>
public sealed record ProcedureTest(string Group, string Name, string? Purpose, IReadOnlyList<string> Equipment, IReadOnlyList<ProcedureStep> Steps,
    string Limits, string? Criteria, string? Source, IReadOnlyList<string> Notes, double? Minutes);

/// <summary>
/// A published suite version as a printable procedure (SUI.17): purpose, equipment, steps with pictures, limits and sources per test, on the
/// practice letterhead. Built by the caller from the suite definition; drawn by <see cref="SuiteProcedureBookService"/>.
/// </summary>
public sealed record ProcedureBook(ReportLetterhead Letterhead, string Title, string Subtitle, IReadOnlyList<string> Equipment, IReadOnlyList<string> GeneralNotes,
    IReadOnlyList<ProcedureTest> Tests, DateTime Generated)
{
    /// <summary>The book of <paramref name="definition"/>.</summary>
    /// <param name="limits">The limits line of a test, as the suite viewer writes it.</param>
    /// <param name="source">The readable reference of a test (a cited document as "Title · p. N").</param>
    /// <param name="image">The bytes of a stored step picture, or null.</param>
    public static ProcedureBook For(SuiteDefinition definition, string suiteName, int? versionNumber, string modality, ReportLetterhead letterhead,
        Func<SuiteTest, string> limits, Func<SuiteTest, string> source, Func<string, byte[]?> image, DateTime generated)
    {
        var tests = definition.Tests.Select(t => new ProcedureTest(
            string.IsNullOrWhiteSpace(t.Section) ? "General" : t.Section.Trim(),
            t.Name,
            t.Walkthrough.Purpose.NullIfBlank(),
            t.Walkthrough.Equipment.Where(e => !string.IsNullOrWhiteSpace(e)).ToList(),
            t.Walkthrough.Steps.Where(s => !string.IsNullOrWhiteSpace(s.Text) || s.Image is not null)
                .Select(s => new ProcedureStep(s.Text?.Trim() ?? string.Empty, s.Image is { } path ? image(path) : null, s.Caption.NullIfBlank())).ToList(),
            limits(t),
            t.Criteria.NullIfBlank(),
            source(t).NullIfBlank(),
            t.Walkthrough.Notes.Where(n => !string.IsNullOrWhiteSpace(n)).ToList(),
            t.Minutes)).ToList();
        var estimate = SuiteMinutes.Estimate(definition);
        var subtitle = string.Join(" · ", new[]
        {
            modality, versionNumber is { } n ? $"Version {n}" : null, tests.Count == 1 ? "1 test" : $"{tests.Count} tests",
            estimate.HasEstimate ? estimate.Text : null
        }.Where(p => !string.IsNullOrEmpty(p)));
        return new ProcedureBook(letterhead, suiteName, subtitle, definition.Equipment.Where(e => !string.IsNullOrWhiteSpace(e)).ToList(),
            definition.GeneralNotes.Where(n => !string.IsNullOrWhiteSpace(n)).ToList(), tests, generated);
    }
}

/// <summary>Draws a <see cref="ProcedureBook"/> as a PDF (SUI.17, Print Procedure Book). Call it on the pool.</summary>
public static class SuiteProcedureBookService
{
    private const string Ink = "#111113";
    private const string Muted = "#5F5F66";
    private const string Rule = "#D4D4D8";

    /// <summary>"CT annual_Procedure Book.pdf".</summary>
    public static string FileName(ProcedureBook book) => GlobalConfig.SafeFileName(book.Title, "Suite") + "_Procedure Book.pdf";

    public static byte[] GeneratePdf(ProcedureBook book)
    {
        using var output = new MemoryStream();
        TestReportService.Configure();
        Document.Create(document => document.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(0.6f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(9.5f).FontColor(Ink));
                page.Header().Column(header =>
                {
                    header.Item().Element(c => ReportLetterhead.Compose(c, book.Letterhead));
                    header.Item().BorderBottom(0.75f).BorderColor(Rule).PaddingBottom(6).Column(col =>
                    {
                        col.Item().Text("TEST PROCEDURE").FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
                        col.Item().Text(book.Title).FontSize(16).SemiBold();
                        col.Item().Text(book.Subtitle).FontColor(Muted);
                    });
                });
                page.Content().PaddingVertical(10).Column(col =>
                {
                    if (book.Equipment.Count > 0) Section(col, "Equipment", book.Equipment);
                    if (book.GeneralNotes.Count > 0) Section(col, "General notes", book.GeneralNotes);
                    if (book.Tests.Count == 0) col.Item().Text("This suite version has no tests.").FontColor(Muted);
                    foreach (var group in book.Tests.GroupBy(t => t.Group))
                    {
                        col.Item().PaddingTop(12).Text(group.Key.ToUpperInvariant()).FontSize(8).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
                        foreach (var test in group) Test(col, test);
                    }
                });
                page.Footer().BorderTop(0.75f).BorderColor(Rule).PaddingTop(5).Row(row =>
                {
                    row.RelativeItem().Text($"Generated {book.Generated.ToString("g", CultureInfo.CurrentCulture)} by {book.Letterhead.CreatorName}")
                        .FontSize(7).FontColor(Muted);
                    row.AutoItem().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(7).FontColor(Muted));
                        t.Span("Page ");
                        t.CurrentPageNumber();
                        t.Span(" of ");
                        t.TotalPages();
                    });
                });
            }))
            .GeneratePdf(output);
        return output.ToArray();
    }

    private static void Section(ColumnDescriptor col, string title, IReadOnlyList<string> lines)
    {
        col.Item().PaddingTop(8).Text(title.ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
        foreach (var line in lines) col.Item().Text("• " + line);
    }

    private static void Test(ColumnDescriptor col, ProcedureTest test)
    {
        col.Item().PaddingTop(8).BorderTop(0.5f).BorderColor(Rule).PaddingTop(6).Column(t =>
        {
            t.Item().Row(row =>
            {
                row.RelativeItem().Text(test.Name).FontSize(12).SemiBold();
                if (test.Minutes is { } m) row.AutoItem().Text($"about {SuiteMinutes.Text(m)}").FontColor(Muted);
            });
            if (test.Purpose is { } purpose) t.Item().PaddingTop(2).Text(purpose);
            if (test.Equipment.Count > 0) t.Item().PaddingTop(4).Text("Equipment: " + string.Join(", ", test.Equipment)).FontColor(Muted);
            var n = 0;
            foreach (var step in test.Steps)
            {
                n++;
                t.Item().PaddingTop(4).Row(row =>
                {
                    row.ConstantItem(18).Text($"{n}.").SemiBold();
                    row.RelativeItem().Column(s =>
                    {
                        if (step.Text.Length > 0) s.Item().Text(step.Text);
                        if (step.Image is { } bytes)
                        {
                            s.Item().PaddingTop(3).MaxHeight(180).AlignLeft().Image(bytes).FitArea();
                            if (step.Caption is { } caption) s.Item().Text(caption).FontSize(8).Italic().FontColor(Muted);
                        }
                    });
                });
            }
            foreach (var note in test.Notes) t.Item().PaddingTop(3).Text("Note: " + note).FontColor(Muted);
            if (test.Limits.Length > 0) t.Item().PaddingTop(5).Text(x => { x.Span("Limits: ").SemiBold(); x.Span(test.Limits); });
            if (test.Criteria is { } criteria && !string.Equals(criteria, test.Limits, StringComparison.Ordinal))
                t.Item().Text(x => { x.Span("Pass criteria: ").SemiBold(); x.Span(criteria); });
            if (test.Source is { } source) t.Item().Text(x => { x.Span("Source: ").SemiBold(); x.Span(source); });
        });
    }
}
