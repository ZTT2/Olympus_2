using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Suites.Practice;
using Olympus_2.ViewModels;
using ShadUI;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The testing dialog's tabs (docs/specs/test-suites-input-pages-entry.md): the Data Entry tab with its table count and each
/// table's Used by line, one section tab per section with its tests done, each card's Readings used and Edit in Data Entry,
/// the Tabs | Side by side layout remembered per account, and the report's data charts on the cards.
/// </summary>
public class TestingTabsTests
{
    /// <summary>A shared page "Beam": a kVp table (set, measured, calculated error, a note), an output table and one cell.</summary>
    private static ResolvedSuite Suite()
    {
        var page = new SuitePage
        {
            Id = "beam", Name = "Beam",
            Tables =
            {
                new() { Id = "kv", Label = "kVp sweep", RowLabel = "Shot", Rows = new() { Mode = PageRows.Open, Start = 3, MaxRows = 10 },
                    Columns = { new() { Id = "set", Label = "Set", Unit = "kVp" }, new() { Id = "meas", Label = "Measured", Unit = "kVp" },
                        new() { Id = "err", Label = "Error", Unit = "%", Kind = PageColumn.Calculated, Formula = "({meas} - {set}) / {set} * 100", Decimals = 1 },
                        new() { Id = "note", Label = "Note", Kind = PageColumn.Text } } },
                new() { Id = "mas", Label = "Output", Rows = new() { Mode = PageRows.Open, Start = 3, MaxRows = 10 },
                    Columns = { new() { Id = "mr", Label = "mR" } } },
            },
            Cells = { new() { Id = "hvl", Label = "HVL", Unit = "mm Al" } }
        };
        SuiteTest Test(string id, string name, string section, string? formula) =>
            new() { Id = id, Name = name, Section = section, Formula = formula };
        var direct = Test("direct", "Direct", "Beam quality", "{x}");
        direct.Inputs.Add(new SuiteInput { Id = "x", Label = "X" });
        return new ResolvedSuite
        {
            Pages = new[] { page },
            Tests = new[]
            {
                new ResolvedTest(Test("accuracy", "Accuracy", "Generator", "max({data.beam.kv.err})"), ResolvedOrigin.Base),
                new ResolvedTest(Test("output", "Output", "Generator", "mean({data.beam.mas.mr})"), ResolvedOrigin.Base),
                new ResolvedTest(Test("hvl", "HVL", "Beam quality", "{data.beam.hvl}"), ResolvedOrigin.Base),
                new ResolvedTest(direct, ResolvedOrigin.Base),
            }
        };
    }

    private static TestSession Session() => new()
    {
        UnitType = "CT", TestDate = new DateTime(2026, 10, 1), TemplateVersionID = 1,
        Results = new() { new() { TestId = "accuracy" }, new() { TestId = "output" }, new() { TestId = "hvl" }, new() { TestId = "direct" } }
    };

    private static TestSessionEditorViewModel Open(Sites site, Units unit, ResolvedSuite? suite = null, TestSession? session = null) =>
        new(new DialogManager(), site, unit, suite ?? Suite(), session ?? Session(), mode: SessionMode.Trial);

    private static ReportLayout ChartLayout() => new()
    {
        Body =
        {
            new ReportBlock { Type = "dataChart", Id = "c1", Props = new JsonObject
            {
                ["title"] = "kVp Accuracy", ["kind"] = "scatter",
                ["series"] = new JsonArray("% Error | {data.beam.kv.set} | {data.beam.kv.err}"),
                ["lines"] = new JsonArray("Limit | 5"),
            } }
        }
    };

    private static TestEntryViewModel Entry(TestSessionEditorViewModel editor, string id) => editor.Tests.Single(t => t.Definition.Id == id);

    [AvaloniaFact]
    public void The_tab_strip_is_data_entry_then_one_tab_per_section_with_their_badges()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var editor = Open(site, unit);

        Assert.True(editor.ShowTabStrip);
        Assert.True(editor.ShowDataEntryTab);
        Assert.True(editor.IsDataEntrySelected);   // a session with input pages opens on Data Entry
        Assert.True(editor.ShowDataEntryPane);
        Assert.False(editor.ShowSectionPane);
        Assert.Equal("3 tables", editor.DataEntryBadge);   // two tables and the page's cells
        Assert.Equal(new[] { "Generator", "Beam quality" }, editor.TestGroups.Select(g => g.Name));
        Assert.All(editor.TestGroups, g => Assert.False(g.IsSelected));
        Assert.Equal("0 / 2", editor.TestGroups[0].ProgressText);

        editor.TestGroups[1].SelectCommand.Execute(null);
        Assert.False(editor.IsDataEntrySelected);
        Assert.True(editor.TestGroups[1].IsSelected);
        Assert.Equal(new[] { "hvl", "direct" }, editor.VisibleTests.Select(t => t.Definition.Id));
        Entry(editor, "direct").Inputs[0].Value = "3";
        Assert.Equal("1 / 2", editor.TestGroups[1].ProgressText);

        editor.SelectDataEntryCommand.Execute(null);
        Assert.True(editor.IsDataEntrySelected);
        Assert.All(editor.TestGroups, g => Assert.False(g.IsSelected));
    }

    [AvaloniaFact]
    public void Each_table_says_which_tests_use_it()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var page = Assert.Single(Open(site, unit).InputPages);

        Assert.Equal("Used by: Accuracy", page.Tables[0].UsedBy);
        Assert.Equal("Used by: Output", page.Tables[1].UsedBy);
        Assert.Equal("Used by: HVL", page.CellsUsedBy);
        Assert.Equal("Used by: A, B, C +2 more", PageTableViewModel.UsedByText(new[] { "A", "B", "C", "D", "E" }).Line);
    }

    [AvaloniaFact]
    public void Readings_used_show_the_columns_a_formula_reads_with_live_values()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var editor = Open(site, unit);
        var accuracy = Entry(editor, "accuracy");
        Assert.True(accuracy.HasReadingsUsed);
        Assert.False(Entry(editor, "direct").HasReadingsUsed);
        Assert.True(accuracy.ReadingsUsed.Single().IsEmpty);

        var kv = editor.InputPages[0].Tables[0];
        kv.Rows[0].Cells[0].Text = "80";
        kv.Rows[0].Cells[1].Text = "82";
        kv.Rows[0].Cells[3].Text = "a note no formula reads";

        // The error column reads set and measured, so all three show; the note column is not read.
        var table = Assert.Single(accuracy.ReadingsUsed);
        Assert.Equal("Beam › kVp sweep", table.Title);
        Assert.Equal("Shot", table.RowHeader);
        Assert.Equal(new[] { "Set (kVp)", "Measured (kVp)", "Error (%)" }, table.Headers);
        var row = Assert.Single(table.Rows);
        Assert.Equal(new[] { "80", "82", "2.5" }, row.Values);

        // The page's cells read by a test: one row of the cells it reads.
        editor.InputPages[0].Cells[0].Text = "3.1";
        var cells = Assert.Single(Entry(editor, "hvl").ReadingsUsed);
        Assert.Equal(new[] { "HVL (mm Al)" }, cells.Headers);
        Assert.Equal("3.1", Assert.Single(cells.Rows).Values.Single());
    }

    [AvaloniaFact]
    public void Edit_in_data_entry_switches_to_the_data_entry_tab_and_highlights_the_table()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var editor = Open(site, unit);
        object? scrolledTo = null;
        editor.DataEntryScrollRequested += target => scrolledTo = target;
        editor.TestGroups[0].SelectCommand.Execute(null);
        Assert.False(editor.IsDataEntrySelected);

        Entry(editor, "output").EditInDataEntryCommand.Execute(null);
        var output = editor.InputPages[0].Tables[1];
        Assert.True(editor.IsDataEntrySelected);
        Assert.True(output.IsHighlighted);
        Assert.False(editor.InputPages[0].Tables[0].IsHighlighted);
        Assert.Same(output, scrolledTo);

        // The page's cells: the next Edit in Data Entry moves the highlight.
        Entry(editor, "hvl").EditInDataEntryCommand.Execute(null);
        Assert.False(output.IsHighlighted);
        Assert.True(editor.InputPages[0].IsCellsHighlighted);
        Assert.Same(editor.InputPages[0], scrolledTo);
    }

    [AvaloniaFact]
    public void Side_by_side_is_remembered_for_the_account_and_shows_both_panes()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = new User { UserId = 9101, Username = "phys", FirstName = "Test", AccessLevel = AccessLevels.Physicist };
        try
        {
            var editor = Open(site, unit);
            Assert.True(editor.CanChooseLayout);
            Assert.True(editor.IsTabsLayout);
            editor.IsSideBySide = true;
            Assert.True(editor.IsSideBySideShown);
            Assert.False(editor.ShowDataEntryTab);
            Assert.False(editor.IsDataEntrySelected);
            Assert.True(editor.ShowDataEntryPane);
            Assert.True(editor.ShowSectionPane);
            Assert.True(editor.TestGroups[0].IsSelected);

            // Edit in Data Entry stays in Side by side: it only highlights.
            Entry(editor, "accuracy").EditInDataEntryCommand.Execute(null);
            Assert.True(editor.IsSideBySide);
            Assert.True(editor.ShowSectionPane);

            var reopened = Open(site, unit);
            Assert.True(reopened.IsSideBySide);
            Assert.False(reopened.IsDataEntrySelected);

            // Another account keeps its own choice.
            GlobalConfig.currentUser = new User { UserId = 9102, Username = "other", FirstName = "Other", AccessLevel = AccessLevels.Physicist };
            Assert.False(Open(site, unit).IsSideBySide);
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void A_suite_without_input_pages_has_no_data_entry_tab_or_layout_toggle()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var suite = Suite();
        var noPages = new ResolvedSuite { Tests = suite.Tests.Where(t => t.Test.Id == "direct").ToArray() };
        var session = new TestSession { UnitType = "CT", TestDate = new DateTime(2026, 10, 1), Results = new() { new() { TestId = "direct" } } };
        var editor = Open(site, unit, noPages, session);
        Assert.False(editor.ShowDataEntryTab);
        Assert.False(editor.CanChooseLayout);
        Assert.False(editor.ShowTabStrip);   // one section, no pages: the cards as before
        Assert.False(editor.ShowDataEntryPane);
        Assert.True(editor.ShowSectionPane);
        Assert.NotNull(editor.FirstEmptyShownReading());
    }

    /// <summary>The shared page "Beam" and a page "Other" that only the test "extra" reads.</summary>
    private static ResolvedSuite SuiteWithOtherPage()
    {
        var suite = Suite();
        var other = new SuitePage { Id = "other", Name = "Other", Cells = { new() { Id = "x", Label = "X" } } };
        var extra = new SuiteTest { Id = "extra", Name = "Extra", Section = "Beam quality", Formula = "{data.other.x}" };
        return new ResolvedSuite { Pages = suite.Pages.Append(other).ToArray(), Tests = suite.Tests.Append(new ResolvedTest(extra, ResolvedOrigin.Base)).ToArray() };
    }

    [AvaloniaFact]
    public void A_retest_lists_only_the_pages_its_tests_read_on_data_entry()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var retest = new TestSession
        {
            UnitType = "CT", TestDate = new DateTime(2026, 10, 1), RetestOfSessionId = 1, Results = new() { new() { TestId = "accuracy" } }
        };
        var editor = Open(site, unit, SuiteWithOtherPage(), retest);

        Assert.Equal(new[] { "accuracy" }, editor.Tests.Select(t => t.Definition.Id));
        Assert.Equal(2, editor.InputPages.Count);   // still evaluated
        var page = Assert.Single(editor.DataEntryPages);   // but only Beam is shown: Other is read by no test of the retest
        Assert.Equal("beam", page.Definition.Id);
        Assert.Equal("3 tables", editor.DataEntryBadge);
        Assert.True(editor.ShowDataEntryTab);

        // A retest of a test that reads no page has no Data Entry tab at all.
        var direct = new TestSession
        {
            UnitType = "CT", TestDate = new DateTime(2026, 10, 1), RetestOfSessionId = 1, Results = new() { new() { TestId = "direct" } }
        };
        var none = Open(site, unit, SuiteWithOtherPage(), direct);
        Assert.Empty(none.DataEntryPages);
        Assert.False(none.ShowDataEntryTab);
        Assert.False(none.CanChooseLayout);
        Assert.True(none.ShowSectionPane);
    }

    [AvaloniaFact]
    public void A_view_only_session_opens_on_the_first_section_and_offers_show_in_data_entry()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, Suite(), Session(), readOnly: true, mode: SessionMode.Trial);

        Assert.True(editor.ShowDataEntryTab);
        Assert.False(editor.IsDataEntrySelected);
        Assert.True(editor.ShowSectionPane);
        Assert.True(editor.TestGroups[0].IsSelected);
        Assert.Equal("Show in Data Entry", Entry(editor, "accuracy").EditInDataEntryText);
        Assert.Null(editor.FirstEmptyPageCell());
        Assert.Equal("Edit in Data Entry", Entry(Open(site, unit), "accuracy").EditInDataEntryText);
    }

    [AvaloniaFact]
    public void The_first_empty_page_reading_is_where_data_entry_starts()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var editor = Open(site, unit);
        var kv = editor.InputPages[0].Tables[0];
        Assert.Same(kv.Rows[0].Cells[0], editor.FirstEmptyPageCell());
        kv.Rows[0].Cells[0].Text = "80";
        Assert.Same(kv.Rows[0].Cells[1], editor.FirstEmptyPageCell());
        editor.TestGroups[0].SelectCommand.Execute(null);
        Assert.Null(editor.FirstEmptyPageCell());   // Data Entry is not shown
    }

    [AvaloniaFact]
    public void A_classic_reading_redraws_neither_the_readings_used_nor_a_chart_that_does_not_name_its_test()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        TestSessionEditorViewModel.ChartLayoutSource = _ => ChartLayout();
        try
        {
            var editor = Open(site, unit);
            var accuracy = Entry(editor, "accuracy");
            _ = accuracy.ReadingsUsed;   // shown on the card
            var chart = accuracy.Charts.Single();
            var readingsChanged = 0;
            var chartChanged = 0;
            accuracy.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(TestEntryViewModel.ReadingsUsed)) readingsChanged++; };
            chart.Changed += () => chartChanged++;

            Entry(editor, "direct").Inputs[0].Value = "3";   // a classic reading: no page changed
            Assert.Equal(0, readingsChanged);
            Assert.Equal(0, chartChanged);

            var kv = editor.InputPages[0].Tables[0];
            kv.Rows[0].Cells[3].Text = "a note no formula reads";   // a page changed, but nothing the card shows
            Assert.Equal(0, readingsChanged);

            kv.Rows[0].Cells[0].Text = "80";   // a value the card shows
            Assert.Equal(1, readingsChanged);
            Assert.True(chartChanged > 0);
        }
        finally { TestSessionEditorViewModel.ChartLayoutSource = TestSessionEditorViewModel.DefaultChartLayout; }
    }

    [Fact]
    public void Many_no_value_notices_become_one_line_with_the_lines_as_details()
    {
        string Applies(string test, string field) => $"'{test}' applies because its applies condition could not be evaluated: This unit has no value for \"{field}\".";
        var lines = new[]
        {
            "Start notice that stays.", Applies("Timer Accuracy", "selectableTimer"), Applies("Exposure Linearity", "selectableMas"),
            Applies("Wall AEC Balance", "aecWall"), Applies("Wall AEC Reproducibility", "aecWall"),
            "'Grid' was included because this unit has no value for 'Grid fitted'.", "'Kind' applies because \"Kind\" isn't chosen yet."
        };
        var (text, details) = SuiteNoticeSummary.Collapse(lines);
        Assert.Equal(new[]
        {
            "Start notice that stays.", "5 tests are included because this unit has no value for selectableTimer, selectableMas, aecWall, Grid fitted.",
            "'Kind' applies because \"Kind\" isn't chosen yet."
        }, text.Split('\n'));
        Assert.Equal(5, details.Split('\n').Length);

        // One such line stays as it is.
        Assert.Equal((lines[1], string.Empty), SuiteNoticeSummary.Collapse(new[] { lines[1] }));
    }

    [AvaloniaFact]
    public void A_report_chart_goes_on_the_test_that_reads_its_columns_and_follows_the_readings()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        TestSessionEditorViewModel.ChartLayoutSource = _ => ChartLayout();
        try
        {
            var editor = Open(site, unit);
            var chart = Assert.Single(Entry(editor, "accuracy").Charts);
            Assert.Empty(Entry(editor, "output").Charts);
            Assert.Equal("kVp Accuracy", chart.Title);
            Assert.False(chart.HasData);

            var kv = editor.InputPages[0].Tables[0];
            kv.Rows[0].Cells[0].Text = "80";
            kv.Rows[0].Cells[1].Text = "82";
            Assert.Equal(1, chart.PointCount);
            Assert.False(chart.HasData);   // drawn from two points on
            kv.Rows[1].Cells[0].Text = "100";
            kv.Rows[1].Cells[1].Text = "99";
            Assert.True(chart.HasData);
            Assert.Equal(new[] { (80d, 2.5), (100d, -1d) }, chart.Plot.Series.Single().Points.Select(p => (p.X, Math.Round(p.Y, 6))));
            Assert.Equal(5, chart.Plot.Lines.Single().Value);
        }
        finally { TestSessionEditorViewModel.ChartLayoutSource = TestSessionEditorViewModel.DefaultChartLayout; }
    }

    [AvaloniaFact]
    public void Among_tests_reading_the_same_columns_a_chart_goes_to_the_one_it_is_titled_after()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var suite = Suite();
        var spread = new SuiteTest { Id = "spread", Name = "kVp Accuracy", Section = "Generator", Formula = "max({data.beam.kv.err}) - min({data.beam.kv.err})" };
        suite = new ResolvedSuite { Pages = suite.Pages, Tests = suite.Tests.Append(new ResolvedTest(spread, ResolvedOrigin.Base)).ToArray() };
        var session = Session();
        session.Results.Add(new Olympus_2.Models.Testing.TestResult { TestId = "spread" });
        TestSessionEditorViewModel.ChartLayoutSource = _ => ChartLayout();
        try
        {
            var editor = Open(site, unit, suite, session);
            Assert.Empty(Entry(editor, "accuracy").Charts);
            Assert.Single(Entry(editor, "spread").Charts);
        }
        finally { TestSessionEditorViewModel.ChartLayoutSource = TestSessionEditorViewModel.DefaultChartLayout; }
    }

    /// <summary>A trial run of the X-ray room practice suite.</summary>
    private static TestSessionEditorViewModel XRay(Sites site, Units unit)
    {
        var definition = PracticeHarness.ReadSuite("xray", "xray-room.olympus-suite.json");
        var resolved = SuiteResolver.Resolve(definition, unit.Make, unit.Model, UnitAttributeReader.ValuesFor(unit));
        var assignment = new SuiteAssignment(new SuiteVersion { Id = 0 }, null, "trial", resolved.Make, resolved.Model, null,
            SuiteManager.GetSuiteByModality(Modalities.XRayRoom), resolved, null);
        return Open(site, unit, resolved, TestSessionFactory.NewFromSuite(unit.id ?? 0, Modalities.XRayRoom, TestSession.TestTypes[0], DateTime.Today, null, assignment));
    }

    /// <summary>Shots 2 to 5 repeat shot 2's technique: their mR/mAs divides by shot 2's Set mAs, so an edit of shot 2 alone carries to all four.</summary>
    [AvaloniaFact]
    public void The_xray_repeat_shots_use_shot_2s_set_mas_and_the_station_cells_are_folded_away()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var editor = XRay(site, unit);
        var technique = editor.InputPages.Single(p => p.Definition.Id == "technique");
        var shots = technique.Tables.Single(t => t.Definition.Id == "shots");
        int Column(string id) => shots.Definition.Columns.FindIndex(c => c.Id == id);
        string Out80() => technique.Cells[technique.Definition.Cells.FindIndex(c => c.Id == "out2")].Text ?? string.Empty;
        for (var row = 1; row <= 4; row++) shots.Rows[row].Cells[Column("mr")].Text = "100";
        Assert.Equal("5.00", Out80());   // 100 mR / 20 mAs

        shots.Rows[1].Cells[Column("mas")].Text = "40";   // only shot 2's Set mAs
        Assert.Equal("2.50", Out80());
        Assert.Equal("2.50", shots.Rows[3].Cells[Column("mrPerMas")].Text);   // shot 4 divides by shot 2's Set mAs too

        // The page's cells are all calculated (each station's output, error and HVL margin): folded under Calculated values.
        Assert.True(technique.CellsAllCalculated);
        Assert.False(technique.ShowCellItems);
        technique.ToggleCellsCommand.Execute(null);
        Assert.True(technique.ShowCellItems);
        Assert.Equal("Hide calculated values", technique.CellsToggleText);
    }

    /// <summary>The X-ray room practice suite with its radiographic report template: its charts find their tests, and the demo readings draw them.</summary>
    [AvaloniaFact]
    public void The_practice_xray_charts_are_built_from_the_session_values()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var definition = PracticeHarness.ReadSuite("xray", "xray-room.olympus-suite.json");
        var layout = PracticeHarness.ReadTemplate("xray", "radiographic.olympus-template.json").Layout!;
        var resolved = SuiteResolver.Resolve(definition, unit.Make, unit.Model, UnitAttributeReader.ValuesFor(unit));
        var assignment = new SuiteAssignment(new SuiteVersion { Id = 0 }, null, "trial", resolved.Make, resolved.Model, null,
            SuiteManager.GetSuiteByModality(Modalities.XRayRoom), resolved, null);
        var session = TestSessionFactory.NewFromSuite(unit.id ?? 0, Modalities.XRayRoom, TestSession.TestTypes[0], DateTime.Today, null, assignment);
        TestSessionEditorViewModel.ChartLayoutSource = _ => layout;
        try
        {
            var editor = Open(site, unit, resolved, session);
            var charts = editor.Tests.SelectMany(t => t.Charts).ToList();
            Assert.NotEmpty(charts);
            Assert.All(charts, c => Assert.False(c.HasData));   // nothing entered yet

            // Each station chart is on the test it shows, not on the first test that reads the shot table's row count.
            string OwnerOf(string title) => editor.Tests.Single(t => t.Charts.Any(c => c.Title == title)).Definition.Id;
            Assert.Equal("kvpAccuracy", OwnerOf("kVp Accuracy"));
            Assert.Equal("timerAccuracy", OwnerOf("Timer Accuracy"));
            Assert.Equal("kvpVsOutput", OwnerOf("kVp vs. mR/mAs"));
            Assert.Equal("hvl", OwnerOf("HVL vs. kVp"));

            foreach (var page in editor.InputPages) page.Replace(PageDemoData.Fill(page.Definition));
            Assert.Contains(charts, c => c.HasData);
            Assert.True(Entry(editor, "kvpAccuracy").Charts.Single().HasData);
            Assert.True(Entry(editor, "hvl").Charts.Single().HasData);

            // Readings used of kVp Accuracy: the shots' set and measured kVp (and the station errors), not every column of the table.
            var shots = Entry(editor, "kvpAccuracy").ReadingsUsed.Single(t => t.Table?.Definition.Id == "shots");
            Assert.Equal(new[] { "Set kVp (kV)", "Meas. kVp (kV)" }, shots.Headers);
        }
        finally { TestSessionEditorViewModel.ChartLayoutSource = TestSessionEditorViewModel.DefaultChartLayout; }
    }
}
