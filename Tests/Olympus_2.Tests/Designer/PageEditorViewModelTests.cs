using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The page editor view model: columns, the id rules around publishing, the delayed Problems strip and the preview. No window.</summary>
public sealed class PageEditorViewModelTests
{
    private sealed class FakeTimer : IDraftTimer
    {
        public event Action? Tick;
        public bool Running;
        public TimeSpan? Interval;

        public void Start(TimeSpan interval)
        {
            Running = true;
            Interval = interval;
        }

        public void Stop() => Running = false;

        public void Fire() => Tick?.Invoke();
    }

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

        Assert.Null(form.Rename("t", "x", "reading", "Reading"));
        Assert.Equal("reading", page.Tables[0].Columns[0].Id);
        Assert.Equal("Reading", table.Columns[0].Label);
        Assert.Contains("{reading}", page.Tables[0].Columns[1].Formula);
    }

    [Fact]
    public void A_label_can_change_after_publish_but_an_id_cannot()
    {
        var page = MakePage();
        var published = new SuiteDefinition { Pages = { MakePage() } };
        var form = new PageEditorViewModel(page, null, new PageEditorContext { Definition = new SuiteDefinition { Pages = { page } }, Published = new[] { published } });

        Assert.Null(form.Rename("t", "x", null, "Kerma"));
        Assert.Equal("Kerma", page.Tables[0].Columns[0].Label);
        Assert.NotNull(form.Rename("t", "x", "kerma"));
        Assert.Equal("x", page.Tables[0].Columns[0].Id);
        Assert.NotNull(form.Rename(null, null, "q"));
        Assert.Equal("p", page.Id);
        Assert.True(form.Tables[0].Columns[0].IsIdLocked);
        Assert.False(form.Tables[0].AddColumn()!.IsIdLocked);
    }

    [Fact]
    public void Before_the_first_publish_a_rename_rewrites_the_formulas_of_the_draft()
    {
        var page = MakePage();
        var reader = ReaderOf("t1");
        var definition = new SuiteDefinition { Pages = { page }, Tests = { reader } };
        var form = new PageEditorViewModel(page, null, new PageEditorContext { Definition = definition });

        Assert.Null(form.Rename("t", "x", "dose"));
        Assert.Equal("mean({data.p.t.dose})", reader.Formula);
        Assert.Null(form.Rename("t", null, "grid"));
        Assert.Equal("mean({data.p.grid.dose})", reader.Formula);
        Assert.Null(form.Rename(null, null, "q"));
        Assert.Equal("mean({data.q.grid.dose})", reader.Formula);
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
