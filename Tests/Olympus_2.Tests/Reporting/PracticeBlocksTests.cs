using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Services.Reporting.Blocks;
using Xunit;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Reporting;

/// <summary>
/// The blocks that reproduce a practice's printed reports: a <c>when</c> over unit attributes and test applicability, the page table,
/// the data chart and the cover page. DB-free.
/// </summary>
public sealed class PracticeBlocksTests
{
    // ------------------------------------------------------------------ fixture

    private static SuitePage LightPage() => new()
    {
        Id = "light", Name = "Light field",
        Cells =
        {
            new PageCell { Id = "dist", Label = "Distance", Unit = "cm", Kind = PageColumn.Reading },
            new PageCell { Id = "peak", Label = "Peak", Unit = "lx", Kind = PageColumn.Calculated, Formula = "max({data.light.t.lux})", Decimals = 0 }
        },
        Tables =
        {
            new PageTable
            {
                Id = "t", Label = "Brightness", RowLabel = "Row",
                Rows = new PageRows { Mode = PageRows.Fixed, Labels = new() { "A", "B", "C", "D" } },
                Columns =
                {
                    new PageColumn { Id = "lux", Label = "Lux", Unit = "lx", Kind = PageColumn.Reading, Decimals = 1 },
                    new PageColumn { Id = "calc", Label = "Calc", Kind = PageColumn.Calculated, Formula = "{lux} * 0.3315 - 14.423", Decimals = 1 },
                    new PageColumn { Id = "note", Label = "Note", Kind = PageColumn.Text }
                }
            }
        }
    };

    private static string Key(int row, string column) => PageKeys.TableCell("light", "t", column, row);

    /// <summary>The sample context with a suite that has the light page, rows A, C and D used (B empty), and hvl Not performed.</summary>
    internal static ReportContext Context()
    {
        var sample = ReportTestContext.Sample();
        var hvl = sample.Session.Results.Single(r => r.TestId == "hvl");
        hvl.Status = TestStatus.NotPerformed;
        var page = new TestResult { TestId = "light", TestName = "Light", Status = TestStatus.Recorded };
        page.Inputs[Key(1, "lux")] = "100";
        page.Inputs[Key(3, "lux")] = "250";
        page.Inputs[Key(4, "lux")] = "400";
        page.Inputs[Key(4, "note")] = "bright";
        page.Inputs[PageKeys.Cell("light", "dist")] = "40";
        sample.Session.Results.Add(page);
        var suite = new ResolvedSuite
        {
            Tests = new List<ResolvedTest> { new(new SuiteTest { Id = "light", Name = "Light", Section = "Light", Formula = "mean({data.light.t.lux})" }, "base") },
            Pages = new[] { LightPage() }
        };
        return sample with { Suite = suite };
    }

    private static List<string> Pages(ReportContext context, params ReportBlock[] body) => Pages(context, new ReportLayout { Body = body.ToList() });

    private static List<string> Pages(ReportContext context, ReportLayout layout) =>
        PdfText.PageTexts(ReportRenderer.Render(layout, context, new RenderOptions())).ToList();

    private static string Flat(IEnumerable<string> pages) => Regex.Replace(string.Join(" ", pages), @"\s+", "");

    private static ReportBlock Text(string text, string? when = null, string id = "b1")
    {
        var block = ReportTestContext.Block("text", "{\"text\":\"" + text + "\"}", id);
        block.When = when;
        return block;
    }

    // ------------------------------------------------------------------ when

    [Fact]
    public void A_false_unit_attribute_hides_the_block_and_a_true_one_shows_it()
    {
        var context = Context() with
        {
            UnitAttributes = new Dictionary<string, UnitAttributeValue> { ["aecWall"] = new("AEC wall", FormulaValue.Of(false)), ["aecTable"] = new("AEC table", FormulaValue.Of(true)) }
        };
        var flat = Flat(Pages(context, Text("WALLSECTION", "{unit.aecWall}"), Text("TABLESECTION", "{unit.aecTable}", "b2")));
        Assert.DoesNotContain("WALLSECTION", flat);
        Assert.Contains("TABLESECTION", flat);
    }

    [Fact]
    public void Test_performed_is_false_for_a_not_performed_test_and_an_unknown_one_and_a_broken_when_keeps_the_block()
    {
        var flat = Flat(Pages(Context(),
            Text("HVLSECTION", "{test.hvl.performed}"),
            Text("KVPSECTION", "{test.kvp.performed}", "b2"),
            Text("NOSUCHSECTION", "{test.nosuch.performed}", "b3"),
            Text("BROKENSECTION", "{test.kvp.performed} and", "b4"),
            Text("NOTSECTION", "not {test.hvl.performed}", "b5")));
        Assert.DoesNotContain("HVLSECTION", flat);
        Assert.Contains("KVPSECTION", flat);
        Assert.DoesNotContain("NOSUCHSECTION", flat);
        Assert.Contains("BROKENSECTION", flat);
        Assert.Contains("NOTSECTION", flat);
    }

    [Fact]
    public void The_validator_accepts_unit_and_performed_in_a_block_when_and_still_reports_other_families()
    {
        Assert.True(FormulaValidator.ValidateBlockWhen("{unit.aecWall}").Ok);
        Assert.True(FormulaValidator.ValidateBlockWhen("{test.wallAecBalance.performed} and {session.failCount} = 0").Ok);
        Assert.False(FormulaValidator.ValidateBlockWhen("{test.kvp.result} > 0").Ok);
        Assert.False(FormulaValidator.ValidateBlockWhen("{foo.bar} > 0").Ok);
        Assert.False(FormulaValidator.ValidateBlockWhen("{test.kvp.performed} + 1").Ok);

        var block = Text("x", "{unit.aecWall} or {test.x.performed}");
        Assert.DoesNotContain(TemplateValidator.Validate(new ReportLayout { Body = { block } }, "X-Ray (Fixed)", null), p => p.Code == "R605");
        block.When = "{nonsense.x} > 1";
        Assert.Contains(TemplateValidator.Validate(new ReportLayout { Body = { block } }, "X-Ray (Fixed)", null), p => p.Code == "R605");
    }

    [Fact]
    public void Performed_outside_a_report_stays_an_error()
    {
        var scope = new FormulaScope();
        Assert.False(FormulaEvaluator.EvaluateBlockWhen("{test.kvp.performed}", scope).Ok);
    }

    // ------------------------------------------------------------------ page table

    private static ReportBlock PageDataBlockOf(string extra = "") => ReportTestContext.Block("pageData",
        "{\"title\":\"Light check\",\"page\":\"light\",\"table\":\"t\",\"columns\":[\"#row | Position\",\"lux | Brightness | Lux\",\"calc\",\"note\"]" + extra + "}");

    [Fact]
    public void A_page_table_prints_its_headers_suffixes_row_labels_and_calculated_cells_and_skips_unused_rows()
    {
        var flat = Flat(Pages(Context(), PageDataBlockOf(",\"group\":[\"Readings | 2\"]")));
        Assert.Contains("LIGHTCHECK", flat);
        Assert.Contains("Readings", flat);
        Assert.Contains("Position", flat);
        Assert.Contains("Brightness", flat);
        Assert.Contains("100Lux", flat);
        Assert.Contains("400Lux", flat);
        Assert.Contains("118.2", flat);   // 400 * 0.3315 - 14.423 at one decimal
        Assert.Contains("bright", flat);

        var table = PageDataBlock.Build(PageDataBlockOf(), ReportPageData.Prepare(Context(), new ReportLayout { Body = { PageDataBlockOf() } }))!;
        Assert.Equal(new[] { "Position", "Brightness", "Calc", "Note" }, table.Headers);
        Assert.Equal(new[] { "A", "C", "D" }, table.Rows.Select(r => r[0]));
    }

    [Fact]
    public void Unused_rows_print_when_asked_and_decimals_round_every_number()
    {
        var block = PageDataBlockOf(",\"skipUnusedRows\":false,\"decimals\":2");
        var table = PageDataBlock.Build(block, ReportPageData.Prepare(Context(), new ReportLayout { Body = { block } }))!;
        Assert.Equal(new[] { "A", "B", "C", "D" }, table.Rows.Select(r => r[0]));
        Assert.Equal("100.00 Lux", table.Rows[0][1]);
        Assert.Equal("", table.Rows[1][1]);
        Assert.Equal("118.18", table.Rows[3][2]);
    }

    [Fact]
    public void Page_cells_print_as_one_row_or_as_label_and_value_rows()
    {
        var row = ReportTestContext.Block("pageData", "{\"page\":\"light\",\"cells\":[\"dist\",\"peak | Brightest | lx\",\"ghost\"]}");
        var table = PageDataBlock.Build(row, ReportPageData.Prepare(Context(), new ReportLayout { Body = { row } }))!;
        Assert.Equal(new[] { "Distance (cm)", "Brightest" }, table.Headers);
        Assert.Equal(new[] { "40", "400 lx" }, table.Rows.Single());

        var column = ReportTestContext.Block("pageData", "{\"page\":\"light\",\"cells\":[\"dist\",\"peak\"],\"cellLayout\":\"column\",\"valueHeader\":\"Measured\"}");
        table = PageDataBlock.Build(column, ReportPageData.Prepare(Context(), new ReportLayout { Body = { column } }))!;
        Assert.Equal(new[] { "Item", "Measured" }, table.Headers);
        Assert.Equal(new[] { "Peak (lx)", "400" }, table.Rows[1]);
        Assert.Contains("400", Flat(Pages(Context(), column)));
    }

    [Fact]
    public void A_missing_page_or_table_prints_nothing()
    {
        var missing = ReportTestContext.Block("pageData", "{\"title\":\"Ghost table\",\"page\":\"light\",\"table\":\"nope\",\"columns\":[\"lux\"]}");
        var flat = Flat(Pages(Context(), missing, Text("AFTER", id: "b2")));
        Assert.DoesNotContain("GHOSTTABLE", flat);
        Assert.Contains("AFTER", flat);
        Assert.DoesNotContain("GHOST", Flat(Pages(ReportTestContext.Sample(), missing, Text("AFTER", id: "b2"))));
    }

    private static PrintedPageData? Built(ReportBlock block, ReportContext? context = null) =>
        PageDataBlock.Build(block, ReportPageData.Prepare(context ?? Context(), new ReportLayout { Body = { block } }));

    [Fact]
    public void One_row_prints_only_that_row_and_an_unused_row_prints_nothing()
    {
        Assert.Equal(new[] { "C" }, Built(PageDataBlockOf(",\"row\":3"))!.Rows.Select(r => r[0]));
        Assert.Null(Built(PageDataBlockOf(",\"row\":2")));   // row B has no readings
        var flat = Flat(Pages(Context(), PageDataBlockOf(",\"row\":2,\"hideWhenEmpty\":true"), Text("AFTER", id: "b2")));
        Assert.DoesNotContain("LIGHTCHECK", flat);
        Assert.Contains("AFTER", flat);
    }

    [Fact]
    public void A_fixed_text_column_prints_its_text_on_every_row()
    {
        var block = ReportTestContext.Block("pageData", "{\"page\":\"light\",\"table\":\"t\",\"columns\":[\"#row\",\"lux\",\"=± 5 % | Pass Criteria\"]}");
        var table = Built(block)!;
        Assert.Equal(new[] { "Row", "Lux (lx)", "Pass Criteria" }, table.Headers);
        Assert.All(table.Rows, r => Assert.Equal("± 5 %", r[2]));
        Assert.DoesNotContain(TemplateValidator.Validate(new ReportLayout { Body = { block } }, "Any", Context().Suite), p => p.Message.Contains("column"));
    }

    [Fact]
    public void A_blank_column_or_one_whose_condition_holds_is_left_out_and_its_super_header_narrows()
    {
        // Row A has no note: the Note column is left out, and the "Other" super-header over Calc and Note spans one column.
        var table = Built(PageDataBlockOf(",\"row\":1,\"hideBlankColumns\":[\"note\"],\"group\":[\"Readings | 2\",\"Other | 2\"]"))!;
        Assert.Equal(new[] { "Position", "Brightness", "Calc" }, table.Headers);
        Assert.Equal(new[] { ("Readings", 2), ("Other", 1) }, table.Groups.Select(g => (g.Header, g.Span)));
        // Row D has one: the column stays.
        Assert.Contains("Note", Built(PageDataBlockOf(",\"row\":4,\"hideBlankColumns\":[\"note\"]"))!.Headers);

        Assert.DoesNotContain("Calc", Built(PageDataBlockOf(",\"hideColumnWhen\":[\"calc | 1 = 1\"]"))!.Headers);
        Assert.Contains("Calc", Built(PageDataBlockOf(",\"hideColumnWhen\":[\"calc | 1 = 2\"]"))!.Headers);
    }

    [Fact]
    public void Readings_print_as_typed_unless_the_block_asks_for_their_decimals()
    {
        Assert.Equal("100 Lux", Built(PageDataBlockOf())!.Rows[0][1]);
        Assert.Equal("100.0 Lux", Built(PageDataBlockOf(",\"readingDecimals\":true"))!.Rows[0][1]);
        Assert.Equal("bright", Built(PageDataBlockOf(",\"readingDecimals\":true"))!.Rows[2][3]);   // text as typed
    }

    [Fact]
    public void A_turned_table_prints_a_row_per_column_and_a_column_per_row()
    {
        var table = Built(PageDataBlockOf(",\"transpose\":true,\"group\":[\"Results | 4\"]"))!;
        Assert.Equal(new[] { "", "A", "C", "D" }, table.Headers);
        Assert.Equal(new[] { "Brightness", "100 Lux", "250 Lux", "400 Lux" }, table.Rows[0]);
        Assert.Equal(new[] { "Calc", "Note" }, table.Rows.Skip(1).Select(r => r[0]));
        Assert.Equal(new[] { ("Results", 4) }, table.Groups.Select(g => (g.Header, g.Span)));
        Assert.Contains("250Lux", Flat(Pages(Context(), PageDataBlockOf(",\"transpose\":true"))));
    }

    [Fact]
    public void A_gauge_draws_a_band_per_series_up_to_its_end_labelled_with_its_value()
    {
        var block = ReportTestContext.Block("dataChart", "{\"kind\":\"gauge\",\"yLabel\":\"min\",\"series\":[\"2 Gy | 2 | 2000 / {data.light.t.lux.4}\",\"5 Gy | 5 | 5000 / {data.light.t.lux.4}\",\"15 Gy | 15 | 15000 / {data.light.t.lux.4}\"]}");
        var plot = DataChartBlock.Plot(block, ReportPageData.Prepare(Context(), new ReportLayout { Body = { block } }));
        var bands = DataChartBlock.GaugeBands(plot);
        Assert.Equal(new[] { 0.0, 0.133333, 0.333333 }, bands.Select(b => System.Math.Round(b.From, 6)));
        Assert.Equal(1.0, bands[^1].To);
        var svg = DataChartBlock.Svg(plot, block, 300, 90);
        Assert.Equal(3, svg.Split("<path").Length - 1);
        Assert.Contains("2 Gy: 5 min", svg);        // 2000 / 400
        Assert.Contains("15 Gy: 37.5 min", svg);
        Assert.Equal("gauge", DataChartBlock.KindOf(block));
        Assert.Null(ReportDataLines.SeriesProblem("2 Gy | 2 | 1000", "gauge"));
    }

    [Fact]
    public void Repeated_values_and_blanks_under_a_value_merge_into_one_cell()
    {
        IReadOnlyList<IReadOnlyList<string>> rows = new[] { new[] { "x", "a" }, new[] { "x", "" }, new[] { "y", "" }, new[] { "y", "b" } };
        var spans = PageDataBlock.Spans(rows, new[] { "c1", "c2" }, new[] { "c1" }, new[] { "c2" })!;
        Assert.Equal(new[] { 2, 0, 2, 0 }, spans.Select(r => r[0]));
        Assert.Equal(new[] { 3, 0, 0, 1 }, spans.Select(r => r[1]));
        Assert.Null(PageDataBlock.Spans(rows, new[] { "c1", "c2" }, Array.Empty<string>(), Array.Empty<string>()));

        // Drawn: rows A to D with B blank; Lux merges B into A, and the PDF still renders every value.
        var flat = Flat(Pages(Context(), PageDataBlockOf(",\"skipUnusedRows\":false,\"mergeBlanks\":[\"lux\"],\"mergeRepeated\":[\"calc\"]")));
        Assert.Contains("100Lux", flat);
        Assert.Contains("400Lux", flat);
    }

    [Fact]
    public void A_summary_table_prints_its_text_for_a_test_not_performed_and_takes_indented_and_compact_rows()
    {
        var standard = ReportTestContext.Block("summaryTable", "{\"columns\":[\"test\",\"status\"],\"notPerformedText\":\"N/A\"}");
        var flat = Flat(Pages(Context(), standard));
        Assert.Contains("N/A", flat);
        Assert.DoesNotContain("Notperformed", flat);

        var practice = ReportTestContext.Block("summaryTable", "{\"columns\":[\"test\",\"status\"],\"style\":\"practice\",\"indent\":[\"hvl\"],\"compact\":true}");
        Assert.Contains("N/A", Flat(Pages(Context(), practice)));
    }

    // ------------------------------------------------------------------ data chart

    private static ReportBlock Chart(string kind, params string[] series) => ReportTestContext.Block("dataChart",
        "{\"title\":\"Linearity\",\"kind\":\"" + kind + "\",\"xLabel\":\"Lux\",\"yLabel\":\"Calc\",\"series\":["
        + string.Join(",", series.Select(s => "\"" + s + "\"")) + "],\"lines\":[\"Limit | 100 | dashed\",\"Broken | {data.light.nope}\"]}");

    [Theory]
    [InlineData("scatter", "Readings | {data.light.t.lux} | {data.light.t.calc} | points")]
    [InlineData("line", "Readings | {data.light.t.lux} | {data.light.t.calc} | line")]
    [InlineData("bar", "Readings | | {data.light.t.lux}")]
    [InlineData("numberLine", "Mean | mean({data.light.t.calc})")]
    [InlineData("gauge", "2 Gy | 2 | 2000 / {data.light.t.lux.4}")]
    public void Each_chart_kind_renders(string kind, string series)
    {
        var flat = Flat(Pages(Context(), Chart(kind, series, "Other | 1 | {test.kvp.result}")));
        Assert.Contains("LINEARITY", flat);
    }

    [Fact]
    public void A_failing_series_or_line_is_left_out_and_the_rest_is_drawn()
    {
        var block = Chart("scatter", "Good | {data.light.t.lux} | {data.light.t.calc}", "Bad | {data.light.t.nope} | 1", "Worse | 1 | {test.hvl.result}", "Ugly | 1 | 1 +");
        var context = ReportPageData.Prepare(Context(), new ReportLayout { Body = { block } });
        var plot = DataChartBlock.Plot(block, context);
        Assert.Equal(new[] { "Good" }, plot.Series.Select(s => s.Label));
        Assert.Equal(3, plot.Series[0].Points.Count);
        Assert.Equal(new[] { "Limit" }, plot.Lines.Select(l => l.Label));
        Assert.Contains("LINEARITY", Flat(Pages(Context(), block)));
    }

    [Fact]
    public void A_series_written_as_a_semicolon_list_draws_the_chosen_cells_and_keeps_the_pairs_aligned()
    {
        var block = Chart("scatter", "All | {data.light.t.lux} | {data.light.t.calc}",
            "Chosen | {data.light.t.lux.1} ; {data.light.t.lux.4} | {data.light.t.calc.1} ; {data.light.t.calc.4} | points+fit",
            "Gap | {data.light.t.lux.1} ; {data.light.t.nope.1} ; {data.light.t.lux.4} | {data.light.t.calc.1} ; 5 ; {data.light.t.calc.4}",
            "Half | {data.light.t.lux.1} ; {data.light.t.lux.3} ; {data.light.t.lux.4} | {data.light.t.calc.1} ; {data.light.t.nope.1} ; {data.light.t.calc.4}",
            "Numbers | 1 ; 2 | 3 ; 4");
        var plot = DataChartBlock.Plot(block, ReportPageData.Prepare(Context(), new ReportLayout { Body = { block } }));
        var all = plot.Series.Single(s => s.Label == "All").Points;
        var chosen = plot.Series.Single(s => s.Label == "Chosen");
        Assert.Equal(new[] { all[0], all[2] }, chosen.Points);
        Assert.NotNull(chosen.Fit);
        Assert.Equal(new[] { all[0], all[2] }, plot.Series.Single(s => s.Label == "Gap").Points);     // the failing x part took its y part with it
        Assert.Equal(new[] { all[0], all[2] }, plot.Series.Single(s => s.Label == "Half").Points);     // and a failing y part its x part
        Assert.Equal(new[] { (1.0, 3.0), (2.0, 4.0) }, plot.Series.Single(s => s.Label == "Numbers").Points);
    }

    [Fact]
    public void The_validator_checks_every_part_of_a_semicolon_list()
    {
        var block = ReportTestContext.Block("dataChart", "{\"kind\":\"scatter\",\"series\":[\"ok | 1 ; 2 | 3 ; 4\",\"bad | 1 ; (2 | 3 ; 4\"]}");
        var problems = TemplateValidator.Validate(new ReportLayout { Body = { block } }, "X-Ray (Fixed)", null).Where(p => p.Code == "R607").ToList();
        Assert.Single(problems);
        Assert.Contains("(2", problems[0].Message);
        Assert.Equal(new[] { "1", "2" }, ReportDataLines.ListParts("1 ; 2 ;"));
        Assert.True(ReportDataLines.IsList("1 ; 2"));
        Assert.False(ReportDataLines.IsList("1 + 2"));
    }

    [Fact]
    public void A_semicolon_list_is_not_split_inside_quoted_text()
    {
        Assert.Equal(new[] { "cases(1 \"if\" {unit.x} = \"a;b\", 2 \"otherwise\")", "3" },
            ReportDataLines.ListParts("cases(1 \"if\" {unit.x} = \"a;b\", 2 \"otherwise\") ; 3"));
        Assert.False(ReportDataLines.IsList("cases(1 \"if\" {unit.x} = \"a;b\", 2 \"otherwise\")"));
        Assert.True(ReportDataLines.IsList("\"a;b\" ; 2"));
    }

    [Theory]
    [InlineData("bar")]
    [InlineData("numberLine")]
    public void A_failed_part_of_a_bar_or_number_line_list_is_a_gap_so_the_rest_keep_their_positions(string kind)
    {
        var series = kind == "bar" ? "Exams | | 1 ; {data.light.t.nope.1} ; 3" : "Exams | 1 ; {data.light.t.nope.1} ; 3";
        var block = Chart(kind, series);
        var plot = DataChartBlock.Plot(block, ReportPageData.Prepare(Context(), new ReportLayout { Body = { block } }));
        Assert.Equal(new[] { (0.0, 1.0), (2.0, 3.0) }, plot.Series.Single().Points);
        Assert.Equal(3, DataChartBlock.Positions(plot.Series.Single()));
        Assert.Null(DataChartBlock.ValueAt(plot.Series.Single(), 1));
        Assert.Equal(3.0, DataChartBlock.ValueAt(plot.Series.Single(), 2));
        if (kind == "bar")
            Assert.Equal(new (int, double?, string)[] { (0, 1.0, "Exams 1"), (0, null, "Exams 2"), (0, 3.0, "Exams 3") }, DataChartBlock.BarSlots(plot));
    }

    [Fact]
    public void Grouped_bars_keep_each_series_under_its_category_when_a_part_fails()
    {
        var block = ReportTestContext.Block("dataChart",
            "{\"kind\":\"bar\",\"grouped\":true,\"series\":[\"Site | | 1 ; 2 ; 3\",\"DRL | | {data.light.t.nope.1} ; 5 ; 6\"]}");
        var plot = DataChartBlock.Plot(block, ReportPageData.Prepare(Context(), new ReportLayout { Body = { block } }));
        Assert.Equal(3, DataChartBlock.Categories(plot));
        var drl = plot.Series.Single(s => s.Label == "DRL");
        Assert.Null(DataChartBlock.ValueAt(drl, 0));
        Assert.Equal(5.0, DataChartBlock.ValueAt(drl, 1));   // under the second category, not the first
        Assert.Contains("<rect", DataChartBlock.Svg(plot, block, 300, 200));
    }

    [Fact]
    public void A_points_and_fit_series_prints_the_trendline_label()
    {
        var block = Chart("scatter", "Readings | {data.light.t.lux} | {data.light.t.calc} | points+fit");
        var flat = Flat(Pages(Context(), block));
        Assert.Contains("y=0.3315x-14.4230", flat);
        Assert.Equal("y = 2.0000x + 0.5000", DataChartBlock.FitLabel(DataChartBlock.LeastSquares(new[] { (0.0, 0.5), (1.0, 2.5), (2.0, 4.5) })!.Value));
        Assert.Null(DataChartBlock.LeastSquares(new[] { (1.0, 1.0), (1.0, 2.0) }));
    }

    [Fact]
    public void Chart_ticks_are_distinct_round_values_and_number_line_labels_have_at_most_two_decimals()
    {
        var ticks = DataChartBlock.Ticks(10.5, 13.5);
        Assert.Equal(new[] { 11.0, 12.0, 13.0 }, ticks);
        var fine = DataChartBlock.Ticks(10.7, 11.3);
        Assert.Equal(fine.Count, fine.Distinct().Count());
        Assert.Equal(fine.Count, fine.Select(t => t.ToString("F" + DataChartBlock.TickDecimals(DataChartBlock.NiceRange(10.7, 11.3).Step))).Distinct().Count());
        Assert.Equal("24.49", DataChartBlock.Short(24.4867));
        Assert.Equal("25", DataChartBlock.Short(25.0));
    }

    [Fact]
    public void A_whole_number_x_axis_ticks_in_whole_numbers_and_end_points_get_half_a_step_of_room()
    {
        var (lo, hi, step) = DataChartBlock.XAxis(new[] { 2024.0, 2025.0, 2026.0 });
        Assert.Equal(1, step);
        Assert.Equal(2023.5, lo);
        Assert.Equal(2026.5, hi);
        Assert.Equal(new[] { 2024.0, 2025.0, 2026.0 }, DataChartBlock.Ticks(lo, hi, step));
        Assert.Equal(0, DataChartBlock.TickDecimals(step));
        var (fLo, fHi, fStep) = DataChartBlock.XAxis(new[] { 0.3, 1.7 });   // fractional values keep their fine step
        Assert.True(fStep < 1);
        Assert.True(fLo <= 0.3 && fHi >= 1.7);

        var block = ReportTestContext.Block("dataChart", "{\"kind\":\"scatter\",\"series\":[\"Max | 1 | 2\"]}");
        var svg = DataChartBlock.Svg(new ChartPlot("scatter", new[] { new ChartSeries("Max", "points", "#104378", new[] { (2025.0, 10.0), (2026.0, 12.0) }, null) },
            Array.Empty<ChartReference>()), block, 300, 160);
        Assert.Contains(">2025<", svg);
        Assert.DoesNotContain("2025.0", svg);
        Assert.DoesNotContain("2025.5", svg);
    }

    [Fact]
    public void Grouped_bars_stand_side_by_side_per_category_under_the_category_labels_with_a_legend()
    {
        var block = ReportTestContext.Block("dataChart",
            "{\"kind\":\"bar\",\"grouped\":true,\"categories\":[\"Lumbar\",\"Chest\"],\"series\":[\"Site | | 3\",\"AD | | 4\"]}");
        var plot = new ChartPlot("bar", new[]
        {
            new ChartSeries("Site", "points", "#104378", new[] { (0.0, 3.0), (1.0, 1.0) }, null),
            new ChartSeries("AD", "points", "#5A7FA6", new[] { (0.0, 4.0), (1.0, 2.0) }, null)
        }, Array.Empty<ChartReference>());
        var svg = DataChartBlock.Svg(plot, block, 300, 160);
        Assert.Equal(4, System.Text.RegularExpressions.Regex.Matches(svg, "<rect x=").Count - 1);   // one clip rect plus four bars
        Assert.Contains(">Lumbar<", svg);
        Assert.Contains(">Chest<", svg);
        Assert.DoesNotContain(">Site 1<", svg);
        var legend = Flat(Pages(Context(), ReportTestContext.Block("dataChart",
            "{\"kind\":\"bar\",\"grouped\":true,\"series\":[\"SITEDOSE | | 3\",\"ACHIEVABLE | | 4\"]}")));
        Assert.Contains("SITEDOSE", legend);
        Assert.Contains("ACHIEVABLE", legend);
    }

    [Fact]
    public void Reference_line_labels_close_together_do_not_overlap()
    {
        var placed = DataChartBlock.LineLabels(new[] { (50.0, "Max"), (52.0, "Mean"), (54.0, "Min") }, 8, 140);
        for (var i = 0; i < placed.Count; i++)
            for (var j = i + 1; j < placed.Count; j++)
                Assert.True(placed[i].AtRight != placed[j].AtRight || Math.Abs(placed[i].Y - placed[j].Y) >= 8,
                    $"labels {i} and {j} overlap at {placed[i].Y} and {placed[j].Y}");
        var far = DataChartBlock.LineLabels(new[] { (30.0, "A"), (90.0, "B") }, 8, 140);
        Assert.All(far, l => Assert.True(l.AtRight));
        Assert.Equal(28, far[0].Y);
    }

    // ------------------------------------------------------------------ comments box from an input page item

    [Fact]
    public void A_notes_block_prints_the_entries_of_a_page_text_column_or_a_page_cell_as_a_comments_box()
    {
        var column = ReportTestContext.Block("notes", "{\"title\":\"Comments\",\"source\":\"page\",\"pageItem\":\"light.t.note\",\"style\":\"practice\",\"hideWhenEmpty\":false}");
        var flat = Flat(Pages(Context(), column));
        Assert.Contains("Comments", flat);
        Assert.Contains("bright", flat);
        Assert.DoesNotContain("Thesessionnotes", flat);

        var cell = ReportTestContext.Block("notes", "{\"title\":\"Distance\",\"source\":\"page\",\"pageItem\":\"light.dist\"}");
        Assert.Contains("40", Flat(Pages(Context(), cell)));

        var empty = ReportTestContext.Block("notes", "{\"title\":\"NOTESHIDDEN\",\"source\":\"page\",\"pageItem\":\"light.t.missing\"}");
        Assert.DoesNotContain("NOTESHIDDEN", Flat(Pages(Context(), empty, ReportTestContext.Block("text", "{\"text\":\"AFTER\"}", "b2"))));
    }

    [Fact]
    public void The_validator_warns_about_a_notes_block_whose_page_item_is_missing()
    {
        var suite = Context().Suite;
        var good = ReportTestContext.Block("notes", "{\"source\":\"page\",\"pageItem\":\"light.t.note\"}");
        var bad = ReportTestContext.Block("notes", "{\"source\":\"page\",\"pageItem\":\"light.t.nope\"}", "b2");
        var none = ReportTestContext.Block("notes", "{\"source\":\"page\"}", "b3");
        var problems = TemplateValidator.Validate(new ReportLayout { Body = { good, bad, none } }, "X-Ray (Fixed)", suite);
        Assert.DoesNotContain(problems, p => p.BlockId == "b1" && p.Code == "R603");
        Assert.Contains(problems, p => p.BlockId == "b2" && p.Code == "R603");
        Assert.Contains(problems, p => p.BlockId == "b3" && p.Code == "R603");
    }

    [Fact]
    public void The_validator_checks_series_and_line_formats_and_formulas()
    {
        var block = ReportTestContext.Block("dataChart",
            "{\"kind\":\"scatter\",\"series\":[\"ok | 1 | 2 | points+fit\",\"too few | 1\",\"bad style | 1 | 2 | wiggly\",\"bad formula | 1 | (2\"],\"lines\":[\"Min | 0.9 * 3\",\"no formula\"]}");
        var problems = TemplateValidator.Validate(new ReportLayout { Body = { block } }, "X-Ray (Fixed)", null).Where(p => p.Code == "R607").ToList();
        Assert.Equal(4, problems.Count);
        Assert.Contains(problems, p => p.Message.Contains("too few"));
        Assert.Contains(problems, p => p.Message.Contains("wiggly"));
        Assert.Contains(problems, p => p.Message.Contains("(2"));
        Assert.Contains(problems, p => p.Message.Contains("no formula"));

        var numberLine = ReportTestContext.Block("dataChart", "{\"kind\":\"numberLine\",\"series\":[\"Mean | 3\"],\"lines\":[\"Min | 0.9 * 3\"]}");
        Assert.DoesNotContain(TemplateValidator.Validate(new ReportLayout { Body = { numberLine } }, "X-Ray (Fixed)", null), p => p.Code == "R607");
    }

    // ------------------------------------------------------------------ cover page

    private static ReportLayout CoverLayout()
    {
        var layout = new ReportLayout();
        layout.Header.Add(ReportTestContext.Block("text", "{\"text\":\"HEADERTEXT\"}", "b1"));
        layout.Footer.Add(ReportTestContext.Block("text", "{\"text\":\"Page {page.number} of {page.count}\"}", "b2"));
        layout.Body.Add(ReportTestContext.Block("coverPage",
            "{\"title\":\"X-Ray Physics\\nEvaluation\",\"subtitle\":\"Annual\",\"lines\":[\"{site.name}\"],\"performedBy\":[\"Performed by {session.physicist}\"],\"date\":\"COVERDATE\",\"footer\":\"COVERFOOTER\"}", "b3"));
        layout.Body.Add(ReportTestContext.Block("text", "{\"text\":\"BODYTEXT\"}", "b4"));
        return layout;
    }

    [Fact]
    public void A_cover_page_is_page_one_without_header_or_footer_and_the_body_counts_from_one_after_it()
    {
        var pages = Pages(ReportTestContext.Sample(), CoverLayout());
        Assert.Equal(2, pages.Count);
        var cover = Flat(new[] { pages[0] });
        Assert.Contains("X-RayPhysics", cover);
        Assert.Contains("RiversideImaging", cover);
        Assert.Contains("PerformedbyPatPhysicist", cover);
        Assert.Contains("COVERFOOTER", cover);
        Assert.DoesNotContain("HEADERTEXT", cover);
        Assert.DoesNotContain("Page1", cover);
        Assert.DoesNotContain("BODYTEXT", cover);

        var body = Flat(new[] { pages[1] });
        Assert.Contains("HEADERTEXT", body);
        Assert.Contains("BODYTEXT", body);
        Assert.Contains("Page1of1", body);
    }

    [Fact]
    public void A_cover_page_whose_when_is_false_is_left_out()
    {
        var layout = CoverLayout();
        layout.Body[0].When = "{session.failCount} > 99";
        var pages = Pages(ReportTestContext.Sample(), layout);
        Assert.Single(pages);
        Assert.Contains("Page1of1", Flat(pages));
    }

    [Fact]
    public void The_validator_reports_a_cover_page_that_is_not_first_and_a_bad_band_colour()
    {
        Assert.DoesNotContain(TemplateValidator.Validate(CoverLayout(), "X-Ray (Fixed)", null), p => p.Code == "R604");

        var layout = CoverLayout();
        (layout.Body[0], layout.Body[1]) = (layout.Body[1], layout.Body[0]);
        layout.Body[1].Props["bandColor"] = "blue";
        var problems = TemplateValidator.Validate(layout, "X-Ray (Fixed)", null);
        Assert.Contains(problems, p => p.Code == "R604" && p.BlockId == "b3" && p.Severity == ProblemSeverity.Error);
        Assert.Contains(problems, p => p.Code == "R607" && p.Message.Contains("bandColor"));
    }

    // ------------------------------------------------------------------ catalogue and summaries

    [Fact]
    public void The_new_blocks_are_in_the_catalogue_with_summaries()
    {
        Assert.Equal(BlockPlacement.Body, BlockCatalogue.Find("coverPage")!.Placement);
        Assert.Equal("Page Data Table · light.t, 4 columns", BlockSummaries.Summarize(PageDataBlockOf(), null));
        Assert.Equal("Data Chart · scatter chart, 1 series", BlockSummaries.Summarize(Chart("scatter", "a | 1 | 2"), null));
        Assert.Equal("Cover Page · X-Ray Physics Evaluation", BlockSummaries.Summarize(CoverLayout().Body[0], null));
        Assert.Equal("Page Data Table · no table chosen", BlockSummaries.Summarize(ReportTestContext.Block("pageData"), null));
    }

    [Fact]
    public void The_page_table_validator_warns_about_ids_the_suite_lacks()
    {
        var suite = Context().Suite;
        var block = ReportTestContext.Block("pageData", "{\"page\":\"light\",\"table\":\"t\",\"columns\":[\"#row\",\"lux\",\"ghost\"],\"group\":[\"bad\"]}");
        var problems = TemplateValidator.Validate(new ReportLayout { Body = { block } }, "X-Ray (Fixed)", suite);
        Assert.Contains(problems, p => p.Code == "R603" && p.Message.Contains("ghost") && p.Severity == ProblemSeverity.Warning);
        Assert.DoesNotContain(problems, p => p.Code == "R603" && p.Message.Contains("'light.t.lux'"));
        Assert.Contains(problems, p => p.Code == "R607" && p.Message.Contains("group"));
    }
}
