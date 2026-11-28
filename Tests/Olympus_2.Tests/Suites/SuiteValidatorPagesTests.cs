using System.Text.Json.Nodes;
using Olympus_2.Models.Testing.Suites;
using Xunit;
namespace Olympus_2.Tests.Suites;
public class SuiteValidatorPagesTests
{
    private static SuiteDefinition D() => new() { Tests = { new() { Id = "a", Name = "A", Inputs = { new() { Id = "x", Label = "X" } }, Formula = "{x}" } }, Pages = { new() { Id = "Kvp_Run", Name = "Readings", Test = "a", Tables = { new() { Id = "t", Rows = new() { Labels = new() { "A", "B" } }, Columns = { new() { Id = "x" }, new() { Id = "filter", Kind = PageColumn.Choice, Items = new() { "None", "Al" } }, new() { Id = "note", Kind = PageColumn.Text } } } } } } };
    private static PageTable T(SuiteDefinition d) => d.Pages[0].Tables[0];
    private static void Has(SuiteDefinition d, string code) => Assert.Contains(SuiteValidator.Validate(d), p => p.Code == code);
    [Fact] public void The_D2_example_without_applies_passes_the_structure_checks() => Assert.DoesNotContain(SuiteValidator.Validate(PageFixtures.Definition()), p => p.Code is "S414" or "S415" or "S416" or "S422" or "S423");
    [Fact] public void S414_when_an_input_is_named_data_and_pages_exist() { var d = D(); d.Tests[0].Inputs[0].Id = "data"; Has(d,"S414"); d.Pages.Clear(); Assert.DoesNotContain(SuiteValidator.Validate(d), p => p.Code == "S414"); }
    [Theory] [InlineData("pages")] [InlineData("tables")] [InlineData("cells")] [InlineData("columns")] [InlineData("rows")] [InlineData("start")]
    public void S415_for_each_count_limit(string what)
    {
        var d = D();
        if (what == "pages") for (var i=0;i<21;i++) d.Pages.Add(new() { Id = "p"+i, Cells = { new() { Id = "x" } } });
        if (what == "tables") for (var i=0;i<11;i++) d.Pages[0].Tables.Add(new() { Id = "t"+i });
        if (what == "cells") for (var i=0;i<51;i++) d.Pages[0].Cells.Add(new() { Id = "c"+i });
        if (what == "columns") T(d).Columns.Clear();
        if (what == "rows") T(d).Rows.Labels = new();
        if (what == "start") T(d).Rows = new() { Mode = PageRows.Open, Start = 10, MaxRows = 5 };
        Has(d,"S415");
    }
    [Theory] [InlineData("duplicate")] [InlineData("reserved")] [InlineData("defaults")] [InlineData("empty")] [InlineData("stat")] [InlineData("rowLabel")] [InlineData("decimal")] [InlineData("formula")] [InlineData("demo")]
    public void S415_for_each_structure_rule(string what)
    {
        var d = D(); var t = T(d);
        if (what == "duplicate") d.Pages[0].Cells.Add(new() { Id = "t" });
        if (what == "reserved") t.Columns[0].Id = "mean";
        if (what == "defaults") t.Columns[0].Defaults = new() { JsonValue.Create(1) };
        if (what == "empty") { d.Pages[0].Tables.Clear(); }
        if (what == "stat") t.StatColumns = new() { "filter" };
        if (what == "rowLabel") { t.Rows = new() { Mode = PageRows.Open }; t.RowLabel = "Row"; }
        if (what == "decimal") t.Columns[0].Decimals = 7;
        if (what == "formula") t.Columns[0].Formula = "1";
        if (what == "demo") t.Columns[0].Demo = new() { JsonValue.Create(1), JsonValue.Create(2), JsonValue.Create(3) };
        Has(d,"S415");
    }
    [Theory] [InlineData("missing")] [InlineData("checklist")]
    public void S416_when_the_owning_test_is_missing_or_a_checklist(string what)
    {
        var d = D(); if (what == "missing") d.Pages[0].Test = "absent"; else d.Tests[0].Kind = SuiteTest.Checklist; Has(d,"S416");
    }
    [Fact] public void S416_is_checked_in_a_layer_scope()
    {
        var d = D(); d.Overrides.Add(new() { Make = "Acme", Ops = { new() { Op = OverrideOp.AddPage, Page = new() { Id = "extra", Test = "missing", Cells = { new() { Id = "c" } } } } } });
        Assert.Contains(SuiteValidator.Validate(d), p => p.Code == "S416" && p.Scope == "Acme");
    }
    [Fact] public void A_layer_that_removes_the_owner_gives_no_S416()
    {
        var d = D(); d.Overrides.Add(new() { Make = "Acme", Ops = { new() { Op = OverrideOp.Remove, Id = "a" } } }); Assert.DoesNotContain(SuiteValidator.Validate(d), p => p.Code == "S416");
    }
    [Theory] [InlineData("items")] [InlineData("duplicate")] [InlineData("entry")] [InlineData("text")] [InlineData("property")]
    public void S422_for_items_defaults_and_text_limits(string what)
    {
        var d = D(); var c = T(d).Columns[1];
        if (what == "items") c.Items = new();
        if (what == "duplicate") c.Items = new() { "Al  1 mm", " al 1 mm " };
        if (what == "entry") c.Defaults = new() { JsonValue.Create("Cu"), null };
        if (what == "text") T(d).Columns[2].Defaults = new() { JsonValue.Create(new string('a',1001)), null };
        if (what == "property") c.Decimals = 2;
        Has(d,"S422");
    }
    [Theory] [InlineData("missing")] [InlineData("calculated")] [InlineData("headers")] [InlineData("rows")] [InlineData("skip")]
    public void S423_for_each_mapping_rule(string what)
    {
        var d = D(); var t = T(d); t.Import = new() { Columns = new() { ["x"] = new() { "Reading" } } };
        if (what == "missing") t.Import.Columns["absent"] = new() { "Other" };
        if (what == "calculated") { t.Columns.Add(new() { Id = "calc", Kind = PageColumn.Calculated, Formula = "1" }); t.Import.Columns["calc"] = new(); }
        if (what == "headers") t.Import.Columns["filter"] = new() { " reading " };
        if (what == "rows") { t.Rows = new() { Mode = PageRows.Open }; t.Import.RowHeader = "Row"; }
        if (what == "skip") t.Import.SkipRows = 21;
        Has(d,"S423");
    }
    [Fact] public void W512_when_a_published_item_is_removed_or_changed()
    {
        var a = D(); var b = SuiteDefinition.FromJson(a.ToJson()); T(b).Columns[1].Items!.Remove("Al"); Assert.Contains(SuiteValidator.Validate(b,lastPublished:a), p => p.Code == "W512");
        T(b).Columns[1].Items!.Add("Al"); T(b).Columns[1].Items!.Add("Cu"); Assert.DoesNotContain(SuiteValidator.Validate(b,lastPublished:a), p => p.Code == "W512");
    }
    [Fact] public void S425_is_not_raised_for_pages_at_publish_or_save()
    {
        var d = D(); Assert.DoesNotContain(SuiteValidator.Validate(d), p => p.Code == "S425"); Assert.DoesNotContain(SuiteValidator.Validate(d,forPublish:true), p => p.Code == "S425");
        Assert.DoesNotContain(SuiteValidator.Validate(new(),forPublish:true), p => p.Code == "S425");
    }
    [Fact] public void S425_is_not_raised_for_a_layer_page_op()
    {
        var d = new SuiteDefinition { Overrides = { new() { Make = "Acme", Ops = { new() { Op = OverrideOp.RemovePage, Id = "p" } } } } }; Assert.DoesNotContain(SuiteValidator.Validate(d,forPublish:true), p => p.Code == "S425");
    }
    [Theory] [InlineData("Kvp_Run",true)] [InlineData("1bad",false)] [InlineData("_bad",false)]
    public void Page_ids_follow_the_page_rule(string id, bool ok)
    {
        var d = D(); d.Pages[0].Id = id; Assert.Equal(!ok,SuiteValidator.Validate(d).Any(p => p.Code == "S415"));
    }

    [Fact] public void A_page_id_ending_in_a_newline_is_refused_as_S415() { var d = D(); d.Pages[0].Id = "Kvp_Run\n"; Has(d,"S415"); }
    [Fact] public void A_test_id_ending_in_a_newline_is_refused_as_S408() { var d = D(); d.Tests[0].Id = "a\n"; Has(d,"S408"); }
}
