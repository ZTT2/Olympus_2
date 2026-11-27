using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Designer;

/// <summary>The page editor view model: columns, labels and fixed ids, the delayed Problems strip and the preview. No window.</summary>
public sealed class PageEditorViewModelTests
{
    private static SuitePage MakePage(string? owner = null) => new()
    {
        Id = "p",
        Name = "Page",
        Test = owner,
        Tables =
        {
            new PageTable
            {
                Id = "t",
                Label = "Table",
                Rows = new PageRows { Mode = PageRows.Fixed, Labels = new List<string> { "A", "B", "C" } },
                Columns =
                {
                    new PageColumn { Id = "x", Label = "X", Kind = PageColumn.Reading },
                    new PageColumn { Id = "y", Label = "Y", Kind = PageColumn.Calculated, Formula = "{x} * 2" },
                    new PageColumn { Id = "note", Label = "Note", Kind = PageColumn.Text }
                }
            }
        }
    };

    private static SuiteTest ReaderOf(string id, string formula = "mean({data.p.t.x})") => new() { Id = id, Name = id, Formula = formula };

    [Fact]
    public void Add_move_remove_and_rename_a_column_keep_the_model_and_the_editors_in_step()
    {
        var page = MakePage();
        var form = new PageEditorViewModel(page);
        var table = form.Tables[0];

        var added = table.AddColumn(PageColumn.Choice);
        Assert.NotNull(added);
        Assert.Equal(4, page.Tables[0].Columns.Count);
        Assert.Equal(PageColumn.Choice, page.Tables[0].Columns[3].Kind);
        Assert.Equal(new[] { "Yes", "No" }, page.Tables[0].Columns[3].Items);

        var newId = page.Tables[0].Columns[3].Id;
        Assert.True(table.MoveColumn("t", newId, 0));
        Assert.Equal(newId, page.Tables[0].Columns[0].Id);
        Assert.Same(added, table.Columns[0]);

        Assert.True(table.RemoveColumn(newId));
        Assert.Equal(3, page.Tables[0].Columns.Count);
        Assert.Equal(3, table.Columns.Count);

        table.Columns[0].Label = "Reading";
        Assert.Equal("x", page.Tables[0].Columns[0].Id);
        Assert.Equal("Reading", page.Tables[0].Columns[0].Label);
        Assert.Equal("Reading", table.Columns[0].Label);
        Assert.Contains("{x}", page.Tables[0].Columns[1].Formula);
    }

    [Fact]
    public void A_label_can_change_after_publish_and_ids_stay_fixed()
    {
        var page = MakePage();
        var published = new SuiteDefinition { Pages = { MakePage() } };
        var form = new PageEditorViewModel(page, null, new PageEditorContext { Definition = new SuiteDefinition { Pages = { page } }, Published = new[] { published } });

        form.Tables[0].Columns[0].Label = "Kerma";
        Assert.Equal("Kerma", page.Tables[0].Columns[0].Label);
        Assert.Equal("x", page.Tables[0].Columns[0].Id);
        form.Tables[0].Label = "Grid";
        Assert.Equal("Grid", page.Tables[0].Label);
        Assert.Equal("t", page.Tables[0].Id);
        Assert.Equal("p", page.Id);
    }

    [Fact]
    public void Rename_changes_the_label_of_the_page_a_table_a_column_or_a_cell_and_never_an_id()
    {
        var page = MakePage();
        page.Cells.Add(new PageCell { Id = "c", Kind = PageColumn.Reading });
        var edits = 0;
        var form = new PageEditorViewModel(page, () => edits++);

        Assert.Null(form.Rename(null, null, "New name"));
        Assert.Equal("New name", page.Name);
        Assert.Null(form.Rename("t", null, "Grid"));
        Assert.Equal("Grid", page.Tables[0].Label);
        Assert.Null(form.Rename("t", "x", "Kerma"));
        Assert.Equal("Kerma", page.Tables[0].Columns[0].Label);
        Assert.Null(form.Rename(null, "c", "Cell"));
        Assert.Equal("Cell", page.Cells[0].Label);
        Assert.Equal(4, edits);
        Assert.Equal(("p", "t", "x", "c"), (page.Id, page.Tables[0].Id, page.Tables[0].Columns[0].Id, page.Cells[0].Id));

        Assert.NotNull(form.Rename("nope", null, "X"));
        Assert.NotNull(form.Rename("t", "nope", "X"));
        Assert.NotNull(form.Rename(null, "nope", "X"));
        form.IsReadOnly = true;
        Assert.NotNull(form.Rename(null, null, "Blocked"));
        Assert.Equal("New name", page.Name);
    }

    [Fact]
    public void UsedBy_lists_the_tests_that_read_the_page()
    {
        var page = MakePage();
        var definition = new SuiteDefinition { Pages = { page }, Tests = { ReaderOf("t1") } };
        var form = new PageEditorViewModel(page, null, new PageEditorContext { Definition = definition });

        Assert.Equal(new[] { "t1" }, form.UsedBy);
    }

    [Fact]
    public void The_problems_strip_shows_F221_and_refreshes_once_300_ms_after_the_last_change()
    {
        var page = MakePage("t1");
        var definition = new SuiteDefinition { Pages = { page }, Tests = { ReaderOf("t1") } };
        var timer = new FakeTimer();
        var form = new PageEditorViewModel(page, null, new PageEditorContext { Definition = definition, ProblemsTimer = timer });
        Assert.DoesNotContain(form.Problems, p => p.Code == "F221");

        definition.Tests.Add(ReaderOf("t2"));
        form.AddCell();
        form.AddCell();

        Assert.True(timer.Running);
        Assert.Equal(TimeSpan.FromMilliseconds(300), timer.Interval);
        Assert.DoesNotContain(form.Problems, p => p.Code == "F221");

        timer.Fire();

        Assert.Contains(form.Problems, p => p.Code == "F221");
        Assert.False(timer.Running);
        Assert.DoesNotContain(form.Problems, p => p.Code == "S425");
    }

    [Fact]
    public void The_preview_equals_the_entry_view_model_of_the_same_page_and_calculates_its_cells()
    {
        var page = MakePage();
        var form = new PageEditorViewModel(page);
        var entry = new InputPageViewModel(page, PageDemoData.Fill(page));

        Assert.NotNull(form.Preview);
        var preview = form.Preview!.Tables[0];
        var expected = entry.Tables[0];
        Assert.Equal(expected.Rows.Count, preview.Rows.Count);
        for (var row = 0; row < expected.Rows.Count; row++)
        {
            Assert.Equal(expected.Rows[row].Cells[0].Text, preview.Rows[row].Cells[0].Text);
            Assert.Equal(expected.Rows[row].Cells[2].Text, preview.Rows[row].Cells[2].Text);
            Assert.False(string.IsNullOrEmpty(preview.Rows[row].Cells[1].Text));
        }
    }

    [Fact]
    public void A_text_column_offers_no_formula()
    {
        var page = MakePage();
        var table = new PageEditorViewModel(page).Tables[0];

        Assert.False(table.ColumnOffersFormula("note"));
        Assert.False(table.SetFormula("note", "1"));
        Assert.Null(page.Tables[0].Columns[2].Formula);
        Assert.True(table.ColumnOffersFormula("y"));
        Assert.True(table.SetFormula("y", "{x} * 3"));
        Assert.Equal("{x} * 3", page.Tables[0].Columns[1].Formula);
    }
}
