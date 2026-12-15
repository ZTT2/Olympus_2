using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.PastResults;
using Olympus_2.Services;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels.PastResults;
using Olympus_2.Views.PastResults;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using DialogManager = ShadUI.DialogManager;

namespace Olympus_2.Tests.PastResults;

/// <summary>Import Provider Report with real PDF files (Q38): read, corrected, confirmed and imported like a spreadsheet.</summary>
public class ProviderReportDialogTests
{
    private static readonly string[][] Rows =
    {
        ["kVp accuracy", "2.1 %", "≤ 5 %", "Pass"],
        ["Half-value layer at 80 kVp", "3.1 mm Al", "≥ 2.9 mm Al", "Pass"],
        ["mAs linearity", "0.04", "≤ 0.10", "Pass"],
        ["Grid alignment", "1 mm", "", "Pass"],
        ["Collimation and alignment", "", "", "Pass"]
    };

    /// <summary>An invented provider's report as a PDF with a real table; with <paramref name="scan"/> the page is a picture only.</summary>
    internal static byte[] Pdf(bool scan = false, string serial = "SN-1")
    {
        QuestPDF.Settings.License = LicenseType.Community;
        return Make(scan, serial);
    }

    private static byte[] Make(bool scan, string serial) => Document.Create(d => d.Page(page =>
    {
        page.Size(PageSizes.Letter);
        page.Margin(40);
        if (scan)
        {
            page.Content().Background(Colors.Grey.Lighten3).Height(400);
            return;
        }

        page.Content().Column(c =>
        {
            c.Spacing(6);
            c.Item().Text("Annual radiographic survey").FontSize(18);
            c.Item().Text("Testing company: Example Physics Group");
            c.Item().Text("Report date: 2021-04-30");
            c.Item().Text($"Make: Siemens    Model: Ysio    Serial number: {serial}");
            c.Item().Text("Test date: 2021-03-04    Physicist: R. Moss, MS");
            c.Item().Table(t =>
            {
                t.ColumnsDefinition(x =>
                {
                    x.RelativeColumn(3);
                    x.RelativeColumn();
                    x.RelativeColumn();
                    x.RelativeColumn();
                });
                foreach (var cell in Rows.Prepend(["Test", "Result", "Limit", "Pass/Fail"]).SelectMany(r => r)) t.Cell().Border(0.5f).Padding(4).Text(cell);
            });
            c.Item().Text("Overall result: Pass");
        });
    })).GeneratePdf();

    private static async Task<ImportProviderReportViewModel> Opened(Units unit, byte[] pdf)
    {
        var import = new ImportProviderReportViewModel(new DialogManager(), (_, _) => Task.FromResult<ProviderReportDraft?>(PastResultFlow.ReadReport("survey 2021.pdf", pdf, unit)),
            (plan, source) => PastResultImports.Import(plan, source));
        await import.Open(null, null);
        return import;
    }

    [AvaloniaFact]
    public async Task Confirmed_lines_of_a_report_become_an_imported_test_with_the_pdf_kept()
    {
        var (db, _, unit) = PastResultDialogTests.Practice();
        using var _db = db;
        var pdf = Pdf();
        var import = await Opened(unit, pdf);
        Assert.Null(import.ValidationMessage);
        Assert.Equal("Example Physics Group", import.Company);
        var section = Assert.Single(import.Sections);
        Assert.Equal((unit.id, "2021-03-04", "R. Moss, MS", "Pass", ""), (section.SelectedUnit?.Id, section.DateText, section.Physicist, section.Overall, section.ChecksText));
        Assert.Equal(new[] { "Matched", "Matched", "Matched", "Check", "Matched" }, section.Lines.Select(l => l.StateText));
        Assert.Equal(("3.1", "mm Al", "2.9"), (section.Lines[1].Value, section.Lines[1].UnitText, section.Lines[1].LimitMin));

        await import.NextCommand.ExecuteAsync(null);   // nothing is confirmed yet
        Assert.Equal("Confirm the lines to import first.", import.ValidationMessage);
        foreach (var line in section.Lines.Take(2)) line.IsConfirmed = true;
        await import.NextCommand.ExecuteAsync(null);
        Assert.Contains("Confirm the unit and the test date", import.ValidationMessage);
        Assert.True(import.IsReview);

        section.ConfirmMatchedCommand.Execute(null);
        section.Lines[0].Value = "2.2";   // the person corrects a digit that the PDF got wrong
        await import.NextCommand.ExecuteAsync(null);
        Assert.True(import.IsPreview);
        Assert.Equal((4, 0, 0), (import.Preview!.Plan!.Ready, import.Preview.Plan.NeedChoice, import.Preview.Plan.Refused));
        Assert.Empty(TestManager.GetSessions(unit.id!.Value));   // nothing before Import
        await import.NextCommand.ExecuteAsync(null);
        Assert.Null(import.ValidationMessage);
        Assert.Equal("4 results imported in 1 test", import.ResultText);

        var test = TestManager.GetSession(Assert.Single(TestManager.GetSessions(unit.id.Value)).Id!.Value)!;
        Assert.True(test is { IsImported: true, IsSigned: false, IsComplete: false });
        Assert.Equal(("R. Moss, MS", "Pass", 4), (test.Physicist!, test.OverallResult!, test.Results.Count));
        Assert.Equal(2.2, test.Results.Single(r => r.TestId == "kvpAccuracy").ResultValue);
        Assert.Contains("Corrected by hand.", test.Results.Single(r => r.TestId == "kvpAccuracy").Notes);
        Assert.Contains("Report page 1: \"Half-value layer", test.Results.Single(r => r.TestId == "hvl").Notes);
        var stored = Assert.Single(PastResultImports.All(unit.id));
        Assert.Equal((PastResultSource.Report, "survey 2021.pdf"), (stored.Kind, stored.FileName));
        Assert.Equal(pdf, PastResultImports.SourceOf(stored));
    }

    [AvaloniaFact]
    public async Task A_scan_and_a_file_that_is_no_pdf_say_so()
    {
        var (db, _, unit) = PastResultDialogTests.Practice();
        using var _db = db;
        var scan = await Opened(unit, Pdf(scan: true));
        Assert.Equal(ProviderReportFile.NoText, scan.ValidationMessage);
        Assert.True(scan.IsChoose);
        Assert.Equal(ProviderReportFile.NotPdf, (await Opened(unit, "hello"u8.ToArray())).ValidationMessage);
        Assert.Contains("can't open this PDF", (await Opened(unit, "%PDF-1.7 broken"u8.ToArray())).ValidationMessage!);
    }

    [AvaloniaFact]
    public async Task Another_unit_matches_the_lines_again_and_a_missing_line_is_typed()
    {
        var (db, _, unit) = PastResultDialogTests.Practice();
        using var _db = db;
        var import = await Opened(unit, Pdf(serial: "ZZ-404"));
        var section = Assert.Single(import.Sections);
        Assert.Null(section.SelectedUnit);
        Assert.Contains("No unit in Olympus has the serial number ZZ-404", section.ChecksText);
        Assert.NotNull(section.Problem);
        section.SelectedUnit = section.Units.Single(u => u.Id == unit.id);
        Assert.Null(section.Problem);
        Assert.Equal(5, section.Lines.Count);

        section.AddLineCommand.Execute(null);
        var typed = section.Lines[^1];
        typed.SelectedTest = typed.Tests.Single(t => t.Test.Id == "entranceDose");
        (typed.Value, typed.UnitText, typed.Status) = ("0.12", "mGy", TestStatus.Pass);
        typed.IsConfirmed = section.IsConfirmed = true;
        import.CancelCommand.Execute(null);   // a confirmed line is not lost by one click
        Assert.Contains("Choose Cancel again", import.ValidationMessage);
        await import.NextCommand.ExecuteAsync(null);
        await import.NextCommand.ExecuteAsync(null);
        var result = Assert.Single(TestManager.GetSession(Assert.Single(TestManager.GetSessions(unit.id!.Value)).Id!.Value)!.Results);
        Assert.Equal(("entranceDose", 0.12), (result.TestId, result.ResultValue));
        Assert.Contains("Typed by hand", result.Notes);
    }

    [AvaloniaFact]
    public async Task The_draft_shows_each_line_with_its_page_and_state()
    {
        var (db, _, unit) = PastResultDialogTests.Practice();
        using var _db = db;
        var import = await Opened(unit, Pdf());
        var window = TestWindows.Show(new ImportProviderReportView { DataContext = import }, 1400, 900);
        try
        {
            var text = PastResultDialogTests.TextOf(window);
            Assert.Contains("Page 1: kVp accuracy", text);
            Assert.Contains("Matched", text);
            Assert.Contains("Check", text);
            Assert.Contains("No test of this unit's suite has this name", text);
            Assert.Contains("0 of 5 lines confirmed", text);
        }
        finally
        {
            window.Close();
        }
    }
}
