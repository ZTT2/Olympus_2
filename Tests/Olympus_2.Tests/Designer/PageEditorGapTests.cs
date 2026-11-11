using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Designer;

/// <summary>The page editor gaps (P5 5.5, 5.6, 5.19): editable page cells, layer origin tags with Revert To Base, and the meter file mapping.</summary>
public sealed class PageEditorGapTests
{
    private static SuitePage MakePage() => new()
    {
        Id = "p",
        Name = "Page",
        Tables =
        {
            new PageTable
            {
                Id = "t",
                Label = "Table",
                Rows = new PageRows { Mode = PageRows.Fixed, Labels = new List<string> { "A", "B" } },
                Columns =
                {
                    new PageColumn { Id = "x", Label = "X", Kind = PageColumn.Reading },
                    new PageColumn { Id = "note", Label = "Note", Kind = PageColumn.Text },
                    new PageColumn { Id = "y", Label = "Y", Kind = PageColumn.Calculated, Formula = "{x} * 2" }
                }
            }
        },
        Cells =
        {
            new PageCell { Id = "r", Label = "Reading", Kind = PageColumn.Reading },
            new PageCell { Id = "c", Label = "Calc", Kind = PageColumn.Calculated, Formula = "{r} * 2" }
        }
    };

    // ----- (1) page cells are editable -----

    [Fact]
    public void Editing_a_page_cell_writes_the_model_and_calls_the_page_editor_callback()
    {
        var page = MakePage();
        var edits = 0;
        var form = new PageEditorViewModel(page, () => edits++);
        var reading = form.Cells[0];
        var calculated = form.Cells[1];

        reading.Label = "Entrance dose"; reading.Unit = "mGy";
        Assert.Equal("Entrance dose", page.Cells[0].Label);
        Assert.Equal("mGy", page.Cells[0].Unit);
        Assert.Equal(2, edits);

        calculated.Decimals = 3; calculated.Formula = "{r} * 3"; calculated.Unit = "mGy";
        Assert.Equal(3, page.Cells[1].Decimals);
        Assert.Equal("{r} * 3", page.Cells[1].Formula);
        Assert.Equal("mGy", page.Cells[1].Unit);
        Assert.Equal(5, edits);

        Assert.Equal("r", reading.Id);
        Assert.Equal(PageColumn.Reading, reading.Kind);
        Assert.False(reading.IsIdLocked);
    }

    [Fact]
    public void A_reading_cell_refuses_decimals_and_a_formula_and_a_blank_unit_clears()
    {
        var page = MakePage();
        var edits = 0;
        var form = new PageEditorViewModel(page, () => edits++);
        var reading = form.Cells[0];

        reading.Decimals = 2; reading.Formula = "{c}";
        Assert.Null(page.Cells[0].Decimals);
        Assert.Null(page.Cells[0].Formula);
        Assert.Equal(0, edits);

        reading.Unit = "mGy"; reading.Unit = " ";
        Assert.Null(page.Cells[0].Unit);
        reading.DemoText = "1.5";
        Assert.Equal(1.5, page.Cells[0].Demo);
        reading.DemoText = string.Empty;
        Assert.Null(page.Cells[0].Demo);
    }

    [Fact]
    public void A_read_only_page_refuses_cell_edits_and_a_rename_refreshes_the_cell_editor()
    {
        var page = MakePage();
        var form = new PageEditorViewModel(page);
        Assert.Null(form.Rename(null, "r", "reading_a", "Renamed"));
        Assert.Equal("reading_a", form.Cells[0].Id);
        Assert.Equal("Renamed", form.Cells[0].Label);

        form.IsReadOnly = true;
        form.Cells[0].Unit = "mGy";
        Assert.Null(page.Cells[0].Unit);
    }

    // ----- (2) layer origin tags and Revert To Base -----

    private static (SuitePage Edited, SuitePage Base) LayerPages()
    {
        var basePage = MakePage();
        var edited = TestPageCopier.Clone(basePage);
        edited.Tables[0].Columns[0].Unit = "mGy";                                             // changed column
        edited.Tables[0].Columns.Add(new PageColumn { Id = "extra", Kind = PageColumn.Text }); // added column
        edited.Cells.RemoveAll(c => c.Id == "c");                                              // removed cell
        edited.Cells.Add(new PageCell { Id = "n", Kind = PageColumn.Reading });                // added cell
        return (edited, basePage);
    }

    [Fact]
    public void A_layer_page_tags_each_item_against_the_base_and_other_pages_have_no_tags()
    {
        var (edited, basePage) = LayerPages();
        var layer = new PageEditorViewModel(edited, basePage: basePage, isLayer: true);

        Assert.Equal(PageEditorViewModel.TagChanged, layer.PageOriginTag);
        Assert.Equal(PageEditorViewModel.TagChanged, layer.OriginTag("t", null));
        Assert.Equal(PageEditorViewModel.TagChanged, layer.OriginTag("t", "x"));
        Assert.Equal(PageEditorViewModel.TagBase, layer.OriginTag("t", "note"));
        Assert.Equal(PageEditorViewModel.TagAdded, layer.OriginTag("t", "extra"));
        Assert.Equal(PageEditorViewModel.TagBase, layer.OriginTag(null, "r"));
        Assert.Equal(PageEditorViewModel.TagAdded, layer.OriginTag(null, "n"));
        Assert.Equal(PageEditorViewModel.TagAdded, layer.Cells[1].OriginTag);
        Assert.Contains(layer.Tables[0].LayerColumns, t => t.Id == "x" && t.Tag == PageEditorViewModel.TagChanged);
        Assert.Contains(layer.RemovedItems, i => i.CellId == "c");

        var plain = new PageEditorViewModel(MakePage());
        Assert.Equal(string.Empty, plain.PageOriginTag);
        Assert.Equal(string.Empty, plain.OriginTag("t", "x"));
        Assert.False(plain.Tables[0].IsLayer);
        Assert.False(plain.RevertToBase("t", "x"));
    }

    [Fact]
    public void Revert_To_Base_restores_a_column_a_removed_cell_and_the_whole_page_through_PageRevert()
    {
        var (edited, basePage) = LayerPages();
        var edits = 0;
        var layer = new PageEditorViewModel(edited, () => edits++, basePage: basePage, isLayer: true);

        Assert.True(layer.RevertToBase("t", "x"));
        Assert.Null(edited.Tables[0].Columns[0].Unit);
        Assert.Equal(PageEditorViewModel.TagBase, layer.OriginTag("t", "x"));
        Assert.Equal(1, edits);

        Assert.True(layer.RevertToBase(null, "c"));
        Assert.Contains(edited.Cells, c => c.Id == "c");
        Assert.Empty(layer.RemovedItems);
        Assert.Equal(edited.Cells.Count, layer.Cells.Count);

        Assert.True(layer.RevertToBase(null, null));
        Assert.Equal(PageEditorViewModel.TagBase, layer.PageOriginTag);
        Assert.DoesNotContain(edited.Tables[0].Columns, c => c.Id == "extra");
        Assert.DoesNotContain(edited.Cells, c => c.Id == "n");
        Assert.Equal(edited.Tables[0].Columns.Count, layer.Tables[0].Columns.Count);
    }

    [AvaloniaFact]
    public void The_view_shows_the_layer_tags_and_Revert_To_Base_only_in_a_layer()
    {
        var (edited, basePage) = LayerPages();
        var view = new PageEditorView { DataContext = new PageEditorViewModel(edited, basePage: basePage, isLayer: true) };
        var window = new Window { Content = view };
        window.Show();
        try
        {
            Assert.True(view.FindControl<Button>("RevertPageButton")!.IsEffectivelyVisible);
            Assert.True(view.FindControl<Control>("RemovedItemsPanel")!.IsEffectivelyVisible);

            view.DataContext = new PageEditorViewModel(MakePage());
            Assert.False(view.FindControl<Button>("RevertPageButton")!.IsEffectivelyVisible);
            Assert.False(view.FindControl<Control>("RemovedItemsPanel")!.IsEffectivelyVisible);
        }
        finally
        {
            window.Close();
        }
    }

    // ----- (3) meter file mapping -----

    [Fact]
    public void The_meter_file_mapping_is_editable_and_every_edit_calls_the_page_editor()
    {
        var page = MakePage();
        var edits = 0;
        var form = new PageEditorViewModel(page, () => edits++);
        var table = form.Tables[0];

        Assert.False(table.SetImportSkipRows(1));   // no mapping yet
        Assert.True(table.AddImportMapping());
        Assert.NotNull(page.Tables[0].Import);
        Assert.True(table.HasImport);

        Assert.True(table.SetImportRowHeader("Position"));
        Assert.True(table.SetImportSkipRows(2));
        Assert.True(table.SetImportDecimal("comma"));
        Assert.False(table.SetImportDecimal("semicolon"));
        Assert.Equal("Position", page.Tables[0].Import!.RowHeader);
        Assert.Equal(2, page.Tables[0].Import!.SkipRows);
        Assert.Equal("comma", page.Tables[0].Import!.Decimal);

        Assert.True(table.SetImportSkipRows(99));
        Assert.Equal(20, page.Tables[0].Import!.SkipRows);   // kept inside the S423 limit

        Assert.True(table.SetImportAliases("x", "Dose, Air kerma ,"));
        Assert.Equal(new[] { "Dose", "Air kerma" }, page.Tables[0].Import!.Columns!["x"]);
        Assert.False(table.SetImportAliases("y", "Total"));    // a calculated column has no file header
        Assert.Contains(table.ImportAliases, a => a.ColumnId == "x" && a.Names == "Dose, Air kerma");
        Assert.DoesNotContain(table.ImportAliases, a => a.ColumnId == "y");
        Assert.True(table.SetImportAliases("x", " "));
        Assert.Null(page.Tables[0].Import!.Columns);

        Assert.Equal(7, edits);   // add, row header, skip rows, decimal, skip rows again, aliases, aliases cleared; refused calls do not count
        Assert.True(table.RemoveImportMapping());
        Assert.Null(page.Tables[0].Import);
    }

    [Fact]
    public void An_open_table_has_no_import_row_header_and_a_read_only_page_refuses_the_mapping()
    {
        var page = MakePage();
        var form = new PageEditorViewModel(page);
        var open = form.AddTable(true)!;
        Assert.True(open.AddImportMapping());
        Assert.False(open.CanEditImportRowHeader);
        Assert.False(open.SetImportRowHeader("Position"));
        Assert.Null(open.Model.Import!.RowHeader);

        form.IsReadOnly = true;
        Assert.False(form.Tables[0].AddImportMapping());
    }
}
