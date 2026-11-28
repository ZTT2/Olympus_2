using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Models.Testing.Suites;
using Xunit;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.SuiteFormulas;

public class PageRowRuleTests
{
    [Theory]
    [InlineData(3, 50, 0, 3)]
    [InlineData(3, 50, 3, 4)]
    [InlineData(3, 50, 50, 50)]
    [InlineData(20, 100, 5, 20)]
    [InlineData(3, 50, 7, 8)]
    [InlineData(60, 50, 0, 50)]
    public void Display_follows_the_five_worked_examples(int start, int max, int highest, int expected) =>
        Assert.Equal(expected, PageRowRule.DisplayedRows(start, max, highest));

    [Fact]
    public void MaxRows_is_the_label_count_of_a_fixed_table_and_defaults_to_50_for_an_open_one()
    {
        Assert.Equal(2, PageRowRule.MaxRows(new PageTable { Rows = new() { Labels = new() { "A", "B" } } }));
        Assert.Equal(0, PageRowRule.MaxRows(new PageTable()));
        Assert.Equal(50, PageRowRule.MaxRows(new PageTable { Rows = new() { Mode = PageRows.Open, Start = 3 } }));
        Assert.Equal(7, PageRowRule.MaxRows(new PageTable { Rows = new() { Mode = PageRows.Open, MaxRows = 7 } }));
    }

    [Fact]
    public void Text_only_rows_count_and_gaps_keep_their_positions()
    {
        var page = PageDemoDataTests.Page();
        var keys = new Dictionary<string, string?> { ["@p.t.text#7"] = "note" };
        Assert.Equal(7, PageRowRule.HighestStoredPosition(keys, "p", page.Tables[0]));
        Assert.Equal(8, PageRowRule.NewRowPosition(50, 7));
        Assert.Null(PageRowRule.NewRowPosition(50, 50));
    }
}

public class PageDemoDataTests
{
    internal static SuitePage Page() => new()
    {
        Id = "p", Cells = new() { new() { Id = "c" }, new() { Id = "calc", Kind = PageColumn.Calculated } },
        Tables = new() { new() { Id = "t", Rows = new() { Mode = PageRows.Open, Start = 3, MaxRows = 50 },
            Columns = new() { new() { Id = "r" }, new() { Id = "pick", Kind = PageColumn.Choice, Items = new() { "A", "B" } },
                new() { Id = "text", Kind = PageColumn.Text }, new() { Id = "calc", Kind = PageColumn.Calculated } } } }
    };

    [Fact]
    public void Defaults_demo_and_generated_series_are_deterministic()
    {
        var page = Page();
        var columns = page.Tables[0].Columns;
        columns[0].Defaults = new() { JsonValue.Create(22) };
        columns[1].Demo = new() { JsonValue.Create("B") };
        columns[2].Defaults = new() { JsonValue.Create("note") };
        var keys = PageDemoData.Fill(page);
        Assert.Equal("22", keys["@p.t.r#1"]);
        Assert.Equal("11", keys["@p.t.r#2"]);
        Assert.Equal("B", keys["@p.t.pick#1"]);
        Assert.Equal("B", keys["@p.t.pick#2"]);
        Assert.Equal("note", keys["@p.t.text#1"]);
        Assert.Equal("Sample 2", keys["@p.t.text#2"]);
        Assert.Equal("10", keys["@p.c"]);
        Assert.DoesNotContain(keys.Keys, k => k.Contains("calc"));
        Assert.Equal(keys.OrderBy(p => p.Key), PageDemoData.Fill(page).OrderBy(p => p.Key));
        columns[0].Demo = new() { JsonValue.Create(33) };
        Assert.Equal("33", PageDemoData.Fill(page)["@p.t.r#1"]);
        page.Tables[0].Rows = new() { Labels = new() { "One", "Two" } };
        Assert.DoesNotContain("@p.t.r#3", PageDemoData.Fill(page).Keys);
    }
}

public class PageCopierTests
{
    [Fact]
    public void Copies_by_label_keeps_removed_choices_and_counts_skips()
    {
        var old = PageDemoDataTests.Page();
        old.Tables[0].Rows = new() { Labels = new() { "  First Row ", "Old" } };
        var page = PageDemoDataTests.Page();
        page.Tables[0].Rows = new() { Labels = new() { "first row", "New" } };
        var source = new Dictionary<string, string?> { ["@p.t.pick#1"] = "removed", ["@p.t.r#2"] = "2", ["@p.bad"] = "3", ["@p#rev"] = "8" };
        var copy = PageCopier.Copy(source, page, new PageCopyTarget(old));
        Assert.Equal("removed", Assert.Single(copy.Keys).Value);
        Assert.Equal(1, copy.Report.ChangedLabels);
        Assert.Equal(1, copy.Report.MissingKeys);
        Assert.DoesNotContain("@p#rev", copy.Keys.Keys);
        Assert.Contains("labels changed", PageCopier.ToastText(copy.Report));
        var conflict = PageCopier.Copy(source, page, new PageCopyTarget(old, true));
        Assert.Empty(conflict.Keys);
        Assert.Equal(1, conflict.Report.ConflictedPages);
        Assert.Empty(PageCopier.ToastText(PageCopier.Copy(new Dictionary<string, string?>(), page, new PageCopyTarget(old)).Report));
        page.Tables[0].Rows = new() { Mode = PageRows.Open, MaxRows = 1 };
        Assert.Equal(1, PageCopier.Copy(source, page, new PageCopyTarget(old)).Report.BeyondMaxRows);
    }
}

public class PageRevisionTests
{
    private static TestResult Copy(string value, string? revision = null)
    {
        var result = new TestResult { Inputs = new() { ["@p.c"] = value } };
        if (revision is not null) result.Inputs["@p#rev"] = revision;
        return result;
    }

    [Fact]
    public void Highest_revision_wins_and_saves_increase_it()
    {
        var loaded = PageRevisions.Load(new[] { Copy("old"), Copy("new", "4") }, "p");
        Assert.False(loaded.Conflict);
        Assert.Equal("new", loaded.Keys["@p.c"]);
        Assert.Equal("5", loaded.Written(loaded.Keys)!["@p#rev"]);
        Assert.Equal("6", loaded.Written(loaded.Keys)!["@p#rev"]);
        Assert.Equal("7", loaded.Written(loaded.Keys)!["@p#rev"]);
        Assert.Equal("7", loaded.Written(loaded.Keys, hidden: true)!["@p#rev"]);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Conflict_groups_equal_copies_and_blocks_writes_until_resolved(int count)
    {
        var copies = Enumerable.Range(0, count).Select(n => Copy(n.ToString())).ToList();
        copies.Add(Copy("0"));
        var loaded = PageRevisions.Load(copies, "p");
        Assert.True(loaded.Conflict);
        Assert.Equal(count, loaded.Versions.Count);
        Assert.Null(loaded.Written(loaded.Keys));
        var chosen = loaded.Resolve(1);
        Assert.Equal("1", chosen["@p.c"]);
        Assert.Equal("1", loaded.Written(chosen)!["@p#rev"]);
    }

    [Fact]
    public void Equal_content_at_equal_revision_is_not_a_conflict() =>
        Assert.False(PageRevisions.Load(new[] { Copy("same"), Copy("same") }, "p").Conflict);
}
