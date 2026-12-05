using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Designer;

/// <summary>Redesign C1, stage 2: the input page docked under the formula, and Pick From Page putting references in at the caret.</summary>
public sealed class PickFromPageTests
{
    private static SuiteDefinition Definition()
    {
        var shots = new PageTable
        {
            Id = "shots", Label = "Shots", Rows = new PageRows { Mode = PageRows.Fixed, Labels = new List<string> { "Shot 1", "Shot 2" } },
            Columns =
            {
                new PageColumn { Id = "kvp", Label = "Set kVp", Unit = "kV" },
                new PageColumn { Id = "note", Label = "Note", Kind = PageColumn.Text },
                new PageColumn { Id = "result", Label = "Result", Kind = PageColumn.Choice, Items = new List<string> { "Pass", "Fail" } },
                new PageColumn { Id = "ok", Label = "OK?", Kind = PageColumn.Calculated, Formula = "{row.kvp} > 50" }
            }
        };
        var technique = new SuitePage { Id = "technique", Name = "Technique", Tables = { shots }, Cells = { new PageCell { Id = "sid", Label = "SID", Demo = 100 } } };
        var other = new SuitePage { Id = "other", Name = "Another page" };
        var owned = new SuitePage { Id = "owned", Name = "Owned by another test", Test = "someoneElse" };
        var test = new SuiteTest { Id = "kvpAccuracy", Name = "kVp Accuracy", Formula = "max({data.technique.shots.kvp})" };
        return new SuiteDefinition { Pages = { other, technique, owned }, Tests = { test } };
    }

    [Fact]
    public void The_dock_opens_on_the_page_the_test_reads_and_names_every_reference()
    {
        var definition = Definition();
        var picker = new PagePickerViewModel(definition, definition.Tests[0]);

        Assert.Equal("technique", picker.SelectedPage!.Id);
        var table = Assert.Single(picker.Tables);
        Assert.Equal("{data.technique.shots.kvp}", table.Headings[0].Reference);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal("Shot 2", table.Rows[1].Label);
        Assert.Equal("{data.technique.shots.kvp.2}", table.Rows[1].Cells[0].Reference);
        Assert.False(table.Headings[1].IsUsable);   // a text column cannot be read by a formula
        Assert.False(table.Headings[2].IsUsable);   // nor a choice column (it is compared with = "item")
        Assert.False(table.Rows[0].Cells[2].IsUsable);
        Assert.DoesNotContain(picker.Pages, p => p.Id == "owned");   // another test's own page
        Assert.Equal("{data.technique.sid}", Assert.Single(picker.Cells).Reference);
        Assert.Equal("100", picker.Cells[0].Value);
    }

    [Fact]
    public void A_click_inserts_only_while_Pick_From_Page_is_on_and_never_for_text()
    {
        var definition = Definition();
        var picker = new PagePickerViewModel(definition, definition.Tests[0]);
        var picked = new List<string>();
        picker.ReferencePicked += picked.Add;
        var cell = picker.Tables[0].Rows[0].Cells[0];

        cell.PickCommand.Execute(null);
        Assert.Empty(picked);

        picker.IsPicking = true;
        cell.PickCommand.Execute(null);
        picker.Tables[0].Rows[0].Cells[1].PickCommand.Execute(null);   // the text column
        Assert.Equal(new[] { "{data.technique.shots.kvp.1}" }, picked);
    }

    [AvaloniaTheory]
    [InlineData("", 0, "{r}")]
    [InlineData("max(a", 5, "max(a, {r}")]
    [InlineData("sd(", 3, "sd({r}")]
    [InlineData("a + ", 4, "a + {r}")]
    [InlineData("a +", 3, "a + {r}")]
    [InlineData("max() / 2", 4, "max({r}) / 2")]
    [InlineData("{x}", 3, "{x} {r}")]
    [InlineData("max(, 2)", 4, "max({r}, 2)")]
    [InlineData("max(2)", 4, "max({r}, 2)")]
    public void InsertReference_joins_at_the_caret(string text, int caret, string expected)
    {
        var editor = new FormulaEditor { Text = text };
        var window = new Window { Content = editor };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var box = editor.GetVisualDescendants().OfType<TextBox>().First();
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        box.CaretIndex = caret;
        box.SelectionStart = box.SelectionEnd = caret;

        editor.InsertReference("{r}");

        Assert.Equal(expected, editor.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void A_box_that_never_had_the_focus_gets_the_reference_at_the_end()
    {
        var editor = new FormulaEditor { Text = "mean({a})" };
        var window = new Window { Content = editor };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        editor.InsertReference("{r}");

        Assert.Equal("mean({a}) {r}", editor.Text);
        window.Close();
    }
}
