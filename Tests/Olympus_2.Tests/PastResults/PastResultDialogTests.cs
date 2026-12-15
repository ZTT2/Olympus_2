using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LiveChartsCore.SkiaSharpView;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.PastResults;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.PastResults;
using Olympus_2.Views.PastResults;
using DialogManager = ShadUI.DialogManager;

namespace Olympus_2.Tests.PastResults;

/// <summary>Import Past Results as a person meets it (Q37): the dialog, its preview, the list of imports, and the marks on every screen and export.</summary>
public class PastResultDialogTests
{
    /// <summary>Six rows of an invented old provider: two ready, a test and a result word to choose, a future date, another machine.</summary>
    internal const string Csv = """
        Serial,Survey date,Test,Result,Units,Pass/Fail,Physicist
        SN-1,2021-03-04,kVp accuracy,2.1,%,Pass,R. Moss
        SN-1,2021-03-04,HVL,3.1,mm Al,Pass,R. Moss
        SN-1,2021-03-04,Half-value layer at 80 kVp,3.2,mm Al,Acceptable-ish,R. Moss
        SN-1,2031-03-04,kVp accuracy,2.1,%,Pass,R. Moss
        SN-9,2021-03-04,kVp accuracy,9.9,%,Pass,R. Moss
        SN-1,2022-03-02,kVp accuracy,2.6,%,Pass,R. Moss
        """;

    internal static (TestDatabase Db, Sites Site, Units Unit) Practice()
    {
        var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit("North Clinic");
        CalendarTaskRepository.EnsureTables();
        PastResultImportsTests.SignIn(1);
        return (db, site, unit);
    }

    internal static string TextOf(Control view) =>
        string.Join("\n", view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));

    private static PastResultFlow Flow(List<string> said, Action? changed = null) => new(new DialogManager(), (title, text, _) => said.Add($"{title}: {text}"), changed ?? (() => { }));

    /// <summary>Imports <see cref="Csv"/> for the unit with every open choice left out: two imported tests.</summary>
    internal static async Task<ImportPastResultsViewModel> ImportAll(Units unit, string csv = Csv)
    {
        var import = (await Flow(new List<string>()).OpenSpreadsheet("old survey.csv", Encoding.UTF8.GetBytes(csv), unit))!;
        import.Company = "Old Physics Ltd";
        await import.NextCommand.ExecuteAsync(null);
        await import.Preview.LeaveOutTheRestCommand.ExecuteAsync(null);
        await import.NextCommand.ExecuteAsync(null);
        Assert.Null(import.ValidationMessage);
        return import;
    }

    [AvaloniaFact]
    public async Task The_preview_shows_each_row_and_nothing_is_stored_before_Import()
    {
        var (db, _, unit) = Practice();
        using var _db = db;
        var import = (await Flow(new List<string>()).OpenSpreadsheet("old survey.csv", Encoding.UTF8.GetBytes(Csv), unit))!;
        var window = TestWindows.Show(new ImportPastResultsView { DataContext = import }, 1100, 900);
        try
        {
            await import.NextCommand.ExecuteAsync(null);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var text = TextOf(window);
            Assert.Contains("Needs a choice", text);
            Assert.Contains("Refused", text);
            Assert.Contains("The row names the unit \"SN-9\"", text);   // another machine is never taken for this one
            Assert.Contains("What does the result \"Acceptable-ish\" mean?", text);

            // A choice is open: Import waits, and the footer says for what.
            Button Primary() => window.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == import.PrimaryText));
            Assert.Equal("Import", import.PrimaryText);
            Assert.False(Primary().IsEffectivelyEnabled);
            Assert.Contains("needs a choice. Answer every choice, or leave", text);
            await import.NextCommand.ExecuteAsync(null);   // and its key does nothing
            Assert.Empty(TestManager.GetSessions(unit.id!.Value));

            foreach (var question in import.Preview.Questions.ToList()) question.Selected = question.Options.First(o => o.Value is not null);
            await import.Preview.Checking;
            Assert.False(import.Preview.HasOpenQuestions);
            await import.Preview.LeaveOutTheRestCommand.ExecuteAsync(null);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var plan = import.Preview.Plan!;
            Assert.True(plan.Refused > 0);
            Assert.Equal($"Import {plan.Ready} results, leave out {plan.Refused + plan.LeftOut}", import.PrimaryText);   // the button says what it does
            Assert.True(Primary().IsEffectivelyEnabled);
            Assert.DoesNotContain("needs a choice. Answer", TextOf(window));
            await import.NextCommand.ExecuteAsync(null);
            Assert.Null(import.ValidationMessage);
            var tests = TestManager.GetSessions(unit.id.Value);
            Assert.Equal(new[] { "2022-03-02", "2021-03-04" }, tests.Select(t => t.TestDate.ToIsoDay()));
            Assert.All(tests, t => Assert.True(t.IsImported && !t.IsSigned));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task The_same_file_again_says_so_and_adds_nothing()
    {
        var (db, _, unit) = Practice();
        using var _db = db;
        await ImportAll(unit);
        var again = (await Flow(new List<string>()).OpenSpreadsheet("renamed.csv", Encoding.UTF8.GetBytes(Csv), unit))!;
        Assert.Contains("This file was imported before. Imported by Dr Test", again.EarlierNotice!);
        await again.NextCommand.ExecuteAsync(null);
        await again.Preview.LeaveOutTheRestCommand.ExecuteAsync(null);
        Assert.Equal(0, again.Preview.Plan!.Ready);
        Assert.Contains(again.Preview.Plan.Rows, r => r.IsRefused && r.Reason.StartsWith("Already imported"));
        await again.NextCommand.ExecuteAsync(null);
        Assert.Contains("Nothing to import", again.FooterText!);
        Assert.Equal(2, TestManager.GetSessions(unit.id!.Value).Count);
    }

    [AvaloniaFact]
    public async Task An_Excel_workbook_goes_the_same_way()
    {
        var (db, _, unit) = Practice();
        using var _db = db;
        var book = PastResultFileTests.Workbook("<si><t>Test date</t></si><si><t>kVp accuracy (%)</t></si>", null,
            ("2021", "<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"B1\" t=\"s\"><v>1</v></c></row><row r=\"2\"><c r=\"A2\" s=\"1\"><v>44259</v></c><c r=\"B2\"><v>2.1</v></c></row>"));
        var import = (await Flow(new List<string>()).OpenSpreadsheet("old.xlsx", book, unit))!;
        await import.NextCommand.ExecuteAsync(null);
        await import.NextCommand.ExecuteAsync(null);
        Assert.Null(import.ValidationMessage);
        var test = TestManager.GetSession(Assert.Single(TestManager.GetSessions(unit.id!.Value)).Id!.Value)!;
        Assert.Equal("2021-03-04", test.TestDate.ToIsoDay());
        Assert.Equal(2.1, Assert.Single(test.Results).ResultValue);
        Assert.Equal(TestStatus.Recorded, test.Results[0].Status);   // no pass or fail in the file: none is made up
    }

    [AvaloniaFact]
    public async Task A_file_that_cannot_be_read_says_why()
    {
        var (db, _, unit) = Practice();
        using var _db = db;
        var said = new List<string>();
        Assert.Null(await Flow(said).OpenSpreadsheet("old.xls", new byte[] { 0xD0, 0xCF, 0x11, 0xE0 }, unit));
        Assert.Contains(".xlsx", Assert.Single(said));
    }

    [AvaloniaFact]
    public async Task The_list_of_imports_undoes_one_after_a_question()
    {
        var (db, _, unit) = Practice();
        using var _db = db;
        await ImportAll(unit);
        var changed = 0;
        var list = new PastResultImportsViewModel(new DialogManager(), unit.id, "Imports", () => changed++);
        var row = Assert.Single(list.Imports);
        var window = TestWindows.Show(new PastResultImportsView { DataContext = list }, 1100, 800);
        try
        {
            Assert.Contains("old survey.csv · Old Physics Ltd", TextOf(window));
            list.UndoCommand.Execute(row);   // not without the question
            Assert.Equal(2, TestManager.GetSessions(unit.id!.Value).Count);
            list.AskUndoCommand.Execute(row);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Contains(row.ConfirmText, TextOf(window));
            list.UndoCommand.Execute(row);
            Assert.Empty(TestManager.GetSessions(unit.id.Value));
            Assert.Equal((0, 1), (list.Imports.Count, changed));
        }
        finally
        {
            window.Close();
        }

        await ImportAll(unit);
        PastResultImportsTests.SignIn(2, name: "Other Person");
        var other = Assert.Single(new PastResultImportsViewModel(new DialogManager(), unit.id, "Imports", () => { }).Imports);
        Assert.False(other.CanUndo);
        Assert.Equal(PastResultImports.UndoRefusal, other.BlockedText);
    }

    [AvaloniaFact]
    public async Task The_history_shows_imported_tests_apart_from_signed_ones()
    {
        var (db, site, unit) = Practice();
        using var _db = db;
        await ImportAll(unit);
        var vm = new UnitTestingViewModel(new DialogManager(), readOnly: false, (_, _, _) => { });
        vm.Load(unit, site);
        Assert.Equal(2, vm.Sessions.Count);
        var chip = Assert.IsType<Border>(UnitTestingViewModel.SignedCell(vm.Sessions[0]));
        Assert.StartsWith("Imported by Dr Test on ", (string)ToolTip.GetTip(chip)!);
        vm.SelectedSession = vm.Sessions[0];
        Assert.False(vm.CanDeleteSession);
        Assert.Equal("Open", vm.OpenText);
    }

    [AvaloniaFact]
    public async Task The_pdf_and_the_csv_say_imported()
    {
        var (db, site, unit) = Practice();
        using var _db = db;
        await ImportAll(unit);
        var test = TestManager.GetSession(TestManager.GetSessions(unit.id!.Value)[0].Id!.Value)!;
        var pdf = string.Join("\n", PdfText.PageTexts(await TestReportService.GeneratePdfAsync(site, unit, test, new RenderOptions(), default)));
        Assert.Contains("Imported past results", pdf);
        Assert.Contains("Imported by Dr Test", pdf);
        Assert.Contains("R. Moss", pdf);
        Assert.Contains("not done", pdf, StringComparison.OrdinalIgnoreCase);

        var csv = CsvWriter.Results(new[] { unit.id.Value }).Split('\n');
        Assert.EndsWith("Imported", csv[0].Trim());
        Assert.Equal(3, csv.Count(l => l.Contains("Imported by Dr Test")));
    }

    [AvaloniaFact]
    public async Task A_signed_tests_report_says_where_its_previous_values_come_from()
    {
        var (db, site, unit) = Practice();
        using var _db = db;
        await ImportAll(unit);
        var current = TestManager.GetSession(TestingTestData.CompleteSession(unit, new DateTime(2025, 3, 4)).Id!.Value)!;
        var layout = new ReportLayout
        {
            Body = { Reporting.ReportTestContext.Block("summaryTable", """{"columns":["test","result","previous"]}""") }
        };
        var context = await ReportContextBuilder.CreateAsync(site, unit, current, layout, TestContext.Current.CancellationToken);

        var text = string.Join("\n", PdfText.PageTexts(ReportRenderer.Render(layout, context, new RenderOptions()))).ReplaceLineEndings(" ");

        Assert.Contains("The previous values (2022-03-02) were not measured in Olympus. Imported by Dr Test on", text);
    }

    [AvaloniaFact]
    public async Task The_chart_marks_the_imported_points_with_who_and_when()
    {
        var (db, site, unit) = Practice();
        using var _db = db;
        await ImportAll(unit);
        TestingTestData.CompleteSession(unit, new DateTime(2025, 3, 4));
        var tests = new UnitTestingViewModel(new DialogManager(), readOnly: false, (_, _, _) => { });
        tests.Load(unit, site);
        tests.ActiveTab = UnitTestingViewModel.PerformanceTab;
        for (var i = 0; i < 50 && tests.ChartTests.Count == 0; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(40, TestContext.Current.CancellationToken);
        }

        tests.SelectedChartTest = tests.ChartTests.Single(t => t.TestName.StartsWith("kVp accuracy", StringComparison.Ordinal));

        Assert.Contains(tests.HistoryKey, k => k.Name == "Imported, not done in Olympus");
        var marks = Assert.IsType<LineSeries<double?>>(tests.HistorySeries.Single(s => s.Name == TestSession.Imported));
        Assert.Equal(new double?[] { 2.1, 2.6, null }, marks.Values!);   // the test done in Olympus carries no mark
        Assert.NotNull(marks.YToolTipLabelFormatter);
        Assert.Equal("1", tests.PerformanceTiles[0].Value);
        Assert.Contains("2 imported", tests.PerformanceTiles[0].Caption);
    }

    [AvaloniaFact]
    public async Task The_site_workspace_lists_imported_tests_and_counts_none_as_completed()
    {
        var (db, site, unit) = Practice();
        using var _db = db;
        await ImportAll(unit);
        var record = SiteWorkspaceData.ReadRecord(site.SiteID!.Value, unit.id, DateTime.Today)!;
        Assert.Empty(record.Sessions);
        Assert.Equal(2, record.ImportedTests.Count);

        PastResultImportsTests.SignIn(3, AccessLevels.Client, "Client User");
        Assert.Empty(SiteWorkspaceData.ReadRecord(site.SiteID!.Value, unit.id, DateTime.Today)?.ImportedTests ?? []);
    }

    [Fact]
    public void The_unit_timeline_marks_an_imported_test_and_takes_none_as_the_acceptance_test()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        PastResultImportsTests.SignIn(1);
        PastResultImports.Import(PastResultImportsTests.Plan(unit, "2021-04-03"), PastResultImportsTests.Source());
        var events = UnitTimeline.Build(new UnitHistory(EquipmentManager.GetUnit(unit.id!.Value)!, TestManager.GetSessions(unit.id.Value), [], [], new Dictionary<int, ReportDelivery>(), [], []));
        var one = Assert.Single(events, e => e.Target == TimelineTarget.Session);
        Assert.StartsWith("Imported test", one.What);
        Assert.Contains("Imported by Dr Test", one.Detail!);
        Assert.DoesNotContain(events, e => e.Step == TimelineStep.Signed);
    }

    [Fact]
    public void An_imported_test_takes_no_images()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        PastResultImportsTests.SignIn(1);
        PastResultImports.Import(PastResultImportsTests.Plan(unit, "2021-04-03"), PastResultImportsTests.Source());
        var test = TestManager.GetSessions(unit.id!.Value)[0];
        var refused = Assert.Throws<InvalidOperationException>(() => Olympus_2.Models.Imaging.ImageSeriesManager.Register(
            new Olympus_2.Models.Imaging.ImageSeries { UnitId = unit.id.Value, TestSessionId = test.Id, ScanSetting = "Flat field", Kind = Olympus_2.Models.Imaging.SeriesKinds.Test }, [], []));
        Assert.Contains("imported", refused.Message);
    }
}
