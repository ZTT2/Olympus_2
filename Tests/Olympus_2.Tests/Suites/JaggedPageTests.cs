using System.Text.Json.Nodes;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.ViewModels;
namespace Olympus_2.Tests.Suites;

/// <summary>Schema 6: jagged rows (<see cref="PageColumn.InRows"/>) and table cell settings (<see cref="PageTableCell"/>), architecture.md D???.</summary>
public class JaggedPageTests
{
    // Station 1: set (fixed 60), meas, err. Station 2: set (fixed 80), meas, err, time (only here). Station 3: set (entry, starts at 100), meas.
    internal static SuitePage Stations() => new()
    {
        Id = "kvp", Name = "kVp accuracy",
        Tables =
        {
            new PageTable
            {
                Id = "stations", Label = "X-ray stations", Rows = new() { Labels = new() { "Station 1", "Station 2", "Station 3" } },
                Columns =
                {
                    new() { Id = "set", Label = "Set kVp", Unit = "kV" },
                    new() { Id = "meas", Label = "Measured kVp", Unit = "kV" },
                    new() { Id = "err", Label = "kVp error", Kind = PageColumn.Calculated, Formula = "({meas} - {set}) / {set} * 100", Decimals = 1, InRows = new() { 1, 2 } },
                    new() { Id = "time", Label = "Exposure time", Unit = "ms", InRows = new() { 2 } }
                },
                Cells = new()
                {
                    new() { Id = "set_kvp_1", Row = 1, Column = "set", Source = PageTableCell.Fixed, Value = JsonValue.Create(60) },
                    new() { Id = "set_kvp_2", Row = 2, Column = "set", Source = PageTableCell.Fixed, Value = JsonValue.Create(80) },
                    new() { Id = "set_kvp_3", Row = 3, Column = "set", Value = JsonValue.Create(100) },
                    new() { Id = "meas_1", Row = 1, Column = "meas", Tolerance = new() { Within = 5, Percent = true, Of = "set" } }
                }
            }
        }
    };

    private static SuiteDefinition Suite() => new()
    {
        Pages = { Stations() },
        Tests = { new() { Id = "kvpAcc", Name = "kVp accuracy", Formula = "{data.kvp.stations.err.1}", Decimals = 1 } }
    };

    [Fact]
    public void A_table_without_schema_6_fields_writes_and_hashes_as_before()
    {
        var old = SuiteJson.Read(PageFixtures.D2Example).Definition!;
        var canonical = SuiteJson.Canonical(old);
        Assert.DoesNotContain("\"inRows\"", canonical);
        Assert.DoesNotContain("\"cells\":[]", canonical.Replace(" ", ""));
        Assert.Equal(canonical, SuiteJson.Canonical(SuiteDefinition.FromJson(old.ToJson())));
        Assert.Equal(6, SuiteDefinition.CurrentSchemaVersion);
    }

    [Fact]
    public void Jagged_rows_and_cell_settings_round_trip_through_the_strict_reader()
    {
        var page = Stations();
        var node = SuiteJson.PageNode(page);
        var back = SuiteJson.ReadPageNode(node, out var errors);
        Assert.Empty(errors);
        Assert.Equal(node.ToJsonString(), SuiteJson.PageNode(back).ToJsonString());
        Assert.Equal(new[] { 2 }, back.Tables[0].Columns[3].InRows);
        var settings = back.Tables[0].Cells!;
        Assert.Equal(PageTableCell.Fixed, settings[0].Source);
        Assert.Null(settings[2].Source);
        Assert.True(settings[3].Tolerance!.Percent);
    }

    [Fact]
    public void The_jagged_view_lists_each_row_with_its_own_cells()
    {
        var rows = PageGrid.Rows(Stations().Tables[0]);
        Assert.Equal(new[] { 3, 4, 2 }, rows.Select(r => r.Cells.Count));
        Assert.Equal("set_kvp_2", rows[1].Cells[0].Id);
        Assert.True(rows[1].Cells[0].IsFixed);
        Assert.Equal("80", rows[1].Cells[0].ValueText);
        Assert.Equal("{data.kvp.stations.time.2}", rows[1].Cells[3].Reference("kvp"));
    }

    [Fact]
    public void A_fixed_value_is_read_without_an_entry_and_does_not_use_the_row()
    {
        var page = Stations();
        var entries = new PageEntries();
        entries.TableCell("stations", "meas", 1, "61.5");
        var slots = PageSlots.From(page, entries);
        var table = slots.Tables["stations"];
        Assert.Equal(60, table.Cell("set", 1).Value!.Value.Number);
        Assert.Equal(new[] { 1 }, table.UsedRows);
        Assert.False(table.Has("time", 1));
        Assert.True(table.Has("time", 2));

        var result = SuiteTestEvaluator.EvaluateSuite(Suite().Tests, new List<SuiteConstant>(), new Dictionary<string, IReadOnlyDictionary<string, string?>>(),
            pages: new Dictionary<string, PageSlots> { ["kvp"] = slots });
        Assert.Equal(2.5, Assert.Single(result).StoredValue!.Value, 6);
    }

    [Fact]
    public void Row_statistics_and_column_lists_skip_missing_cells()
    {
        var page = Stations();
        var table = page.Tables[0];
        table.StatColumns = new() { "meas", "time" };
        var entries = new PageEntries();
        entries.TableCell("stations", "meas", 1, "60");
        entries.TableCell("stations", "meas", 2, "80");
        entries.TableCell("stations", "time", 2, "100");
        var slots = new Dictionary<string, PageSlots> { ["kvp"] = PageSlots.From(page, entries) };
        var tests = new List<SuiteTest>
        {
            new() { Id = "row1", Name = "r1", Formula = "{data.kvp.stations.r1.count}" },
            new() { Id = "times", Name = "t", Formula = "count({data.kvp.stations.time})" }
        };
        var result = SuiteTestEvaluator.EvaluateSuite(tests, new List<SuiteConstant>(), new Dictionary<string, IReadOnlyDictionary<string, string?>>(), pages: slots);
        Assert.Equal(1, result[0].StoredValue);
        Assert.Equal(1, result[1].StoredValue);
    }

    [Fact]
    public void Reading_a_missing_cell_is_F219_and_bad_cell_settings_are_S422()
    {
        var d = Suite();
        d.Tests.Add(new() { Id = "time1", Name = "Time", Formula = "{data.kvp.stations.time.1}" });
        var t = d.Pages[0].Tables[0];
        t.Cells!.Add(new() { Id = "err_fixed", Row = 1, Column = "err", Source = PageTableCell.Fixed, Value = JsonValue.Create(1) });
        t.Cells.Add(new() { Id = "set_kvp_1", Row = 2, Column = "meas" });
        var problems = SuiteValidator.Validate(d);
        Assert.Contains(problems, p => p.Code == "F219" && p.Message.Contains("has no \"Exposure time\" cell"));
        Assert.Contains(problems, p => p.Code == "S422" && p.Message.Contains("calculated cell cannot have a fixed value"));
        Assert.Contains(problems, p => p.Code == "S415" && p.Message.Contains("duplicate id 'set_kvp_1'"));
    }

    [Fact]
    public void A_calculated_column_that_reads_a_missing_cell_is_S422()
    {
        var d = Suite();
        d.Pages[0].Tables[0].Columns[2].InRows = null;   // err in every row, but meas... is everywhere; make it read time
        d.Pages[0].Tables[0].Columns[2].Formula = "{time} * 2";
        Assert.Contains(SuiteValidator.Validate(d), p => p.Code == "S422" && p.Message.Contains("reads 'time', which has no cell in row 1"));
    }

    [Fact]
    public void The_valid_jagged_suite_has_no_page_errors()
    {
        var problems = SuiteValidator.Validate(Suite());
        Assert.DoesNotContain(problems, p => p.IsError && p.IsPageProblem);
    }

    [Fact]
    public void A_layer_changes_one_cell_value_for_a_model()
    {
        var d = Suite();
        var edited = TestPageCopier.Clone(d.Pages[0]);
        edited.Tables[0].Cells!.First(c => c.Id == "set_kvp_2").Value = JsonValue.Create(81);
        var op = OverrideOpBuilder.DerivePage(d.Pages[0], edited)!;
        Assert.Equal("""{"tables":{"stations":{"cells":{"set_kvp_2":{"value":81}}}}}""", op.Set!.ToJsonString());
        d.Overrides.Add(new() { Make = "Siemens", Model = "Ysio Max", Ops = { op } });
        var resolved = SuiteResolver.ResolveLayers(d, null, d.Overrides[0]);
        Assert.Empty(resolved.Problems);
        Assert.Equal("81", PageGrid.ValueText(resolved.Pages[0].Tables[0], "set", 2));
        Assert.Equal("80", PageGrid.ValueText(d.Pages[0].Tables[0], "set", 2));
    }

    [Fact]
    public void A_layer_adds_settings_to_a_cell_that_had_none()
    {
        var d = Suite();
        var edited = TestPageCopier.Clone(d.Pages[0]);
        var cell = PageGrid.EnsureSettings(edited, edited.Tables[0], "time", 2);
        cell.Value = JsonValue.Create(100);
        var op = OverrideOpBuilder.DerivePage(d.Pages[0], edited)!;
        d.Overrides.Add(new() { Make = "GE", Ops = { op } });
        var resolved = SuiteResolver.ResolveLayers(d, d.Overrides[0], null);
        Assert.Empty(resolved.Problems);
        Assert.Equal("100", PageGrid.ValueText(resolved.Pages[0].Tables[0], "time", 2));
    }

    [Fact]
    public void Adding_and_removing_cells_keeps_rows_jagged()
    {
        var page = Stations();
        var table = page.Tables[0];
        var added = PageGrid.AddCell(page, table, 3, label: "Note");
        Assert.Equal(new[] { 3 }, added.InRows);
        Assert.Equal(3, PageGrid.Rows(table)[2].Cells.Count);

        PageGrid.RemoveCell(table, "meas", 1);
        Assert.Equal(new[] { 2, 3 }, table.Columns.First(c => c.Id == "meas").InRows);
        Assert.DoesNotContain(table.Cells!, c => c.Id == "meas_1");

        PageGrid.RemoveCell(table, "time", 2);   // its last cell: the column goes
        Assert.DoesNotContain(table.Columns, c => c.Id == "time");

        PageGrid.RestoreCell(table, "meas", 1);
        Assert.Null(table.Columns.First(c => c.Id == "meas").InRows);
    }

    [Fact]
    public void Inserting_and_removing_rows_moves_settings_and_cell_rows()
    {
        var page = Stations();
        var table = page.Tables[0];
        PageGrid.InsertRow(table, 2, "Station 1b");
        Assert.Equal(4, table.Rows.Labels!.Count);
        Assert.Equal(3, table.Cells!.First(c => c.Id == "set_kvp_2").Row);
        Assert.Equal(new[] { 3 }, table.Columns.First(c => c.Id == "time").InRows);
        Assert.Equal(new[] { 1, 3 }, table.Columns.First(c => c.Id == "err").InRows);

        PageGrid.RemoveRow(table, 3);
        Assert.DoesNotContain(table.Cells!, c => c.Id == "set_kvp_2");
        Assert.DoesNotContain(table.Columns, c => c.Id == "time");
        Assert.Equal(3, table.Rows.Labels!.Count);
        Assert.DoesNotContain(SuiteValidator.Validate(new SuiteDefinition { Pages = { page }, Tests = Suite().Tests }), p => p.Code is "S415" or "S422");
    }

    [Fact]
    public void Cell_ids_are_unique_per_page()
    {
        var page = Stations();
        Assert.Equal("set_kvp_1_2", PageGrid.UniqueId(page, "set_kvp_1"));
        Assert.Equal("stations_2", PageGrid.UniqueId(page, "stations"));
        Assert.Equal("set_kvp_1", PageGrid.UniqueId(page, "set_kvp_1", except: "set_kvp_1"));
    }

    [Fact]
    public void A_tolerance_flags_a_reading_outside_it()
    {
        var tolerance = new PageTolerance { Within = 5, Percent = true, Of = "set" };
        Assert.False(PageGrid.OutOfTolerance(tolerance, 62, _ => 60));
        Assert.True(PageGrid.OutOfTolerance(tolerance, 64, _ => 60));
        Assert.Null(PageGrid.OutOfTolerance(tolerance, 64, _ => null));
        Assert.True(PageGrid.OutOfTolerance(new PageTolerance { Min = 2.9 }, 2.5, _ => null));
        Assert.Equal("± 5 % of Set kVp", PageGrid.ToleranceText(Stations().Tables[0], tolerance));
    }

    [Fact]
    public void The_data_entry_page_locks_fixed_and_missing_cells()
    {
        var page = new InputPageViewModel(Stations());
        var rows = page.Tables[0].Rows;
        Assert.True(rows[0].Cells[0].IsFixed);
        Assert.Equal("60", rows[0].Cells[0].Text);
        Assert.True(rows[0].Cells[0].IsReadOnly);
        Assert.True(rows[0].Cells[3].IsAbsent);
        Assert.False(rows[1].Cells[3].IsAbsent);
        Assert.Equal("100", rows[2].Cells[0].Text);
        Assert.False(rows[2].Cells[0].IsReadOnly);
        Assert.False(page.KnownKey(PageKeys.TableCell("kvp", "stations", "set", 1)));
        Assert.False(page.KnownKey(PageKeys.TableCell("kvp", "stations", "time", 1)));
        Assert.True(page.KnownKey(PageKeys.TableCell("kvp", "stations", "time", 2)));
    }
}
