using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The page studio of the Input Pages screen (item 31): jagged rows, the Properties panel, layer values and the layer buttons.</summary>
public sealed class PageStudioTests
{
    private static SuiteDefinition Definition() => new()
    {
        Pages =
        {
            new SuitePage
            {
                Id = "kvp", Name = "kVp",
                Tables =
                {
                    new PageTable
                    {
                        Id = "stations", Label = "Stations", Rows = new PageRows { Labels = new() { "Station 1", "Station 2" } },
                        Columns =
                        {
                            new PageColumn { Id = "set", Label = "Set kVp", Unit = "kV" },
                            new PageColumn { Id = "meas", Label = "Measured", Unit = "kV" },
                            new PageColumn { Id = "time", Label = "Time", Unit = "ms", InRows = new() { 2 } },
                        }
                    }
                }
            }
        }
    };

    private static MakeModelChoices Choices() => new(new[] { ("GE", "Optima"), ("Siemens", "Ysio") });

    private static (InputPagesCardViewModel Card, ScopeViewModel Layers, SuiteDefinition D) Card(SuiteDefinition? d = null)
    {
        d ??= Definition();
        var layers = new ScopeViewModel(d, () => { }, true, Choices, null, "X-Ray Room");
        var card = new InputPagesCardViewModel(new SuitePageScope(d), d, layers) { CountPageResults = _ => (0, 0), Panels = new StudioPanelsViewModel(null, null) };
        card.SelectedPage = card.Pages.First();
        return (card, layers, d);
    }

    private static StudioCellViewModel Cell(PageStudioViewModel studio, string column, int row) =>
        studio.AllCells().Single(c => c.ColumnId == column && c.Row == row);

    [Fact]
    public void The_grid_shows_each_row_with_only_its_own_cells()
    {
        var (card, _, _) = Card();
        var studio = card.Studio;
        var table = Assert.Single(studio.Tables);
        Assert.Equal(new[] { 2, 3 }, table.Rows.Select(r => r.Cells.Count));
        Assert.Equal("Station 2", table.Rows[1].Label);
        Assert.True(card.ShowStudio);
    }

    [Fact]
    public void A_fixed_value_set_in_the_Properties_panel_is_written_to_the_page()
    {
        var (card, _, d) = Card();
        var studio = card.Studio;
        studio.SelectCellCommand.Execute(Cell(studio, "set", 2));
        var properties = Assert.IsType<CellPropertiesViewModel>(studio.Properties);
        properties.Source = CellPropertiesViewModel.FixedSource;
        properties.Value = "80";
        properties.Name = "Set kVp (station 2)";

        var settings = Assert.Single(d.Pages[0].Tables[0].Cells!);
        Assert.Equal(PageTableCell.Fixed, settings.Source);
        Assert.Equal(80, settings.Value!.GetValue<double>());
        Assert.Equal("Set kVp (station 2)", settings.Label);
        Assert.Equal("set_2", settings.Id);
        Assert.Equal("Fixed", Cell(studio, "set", 2).Badge);
        Assert.Same(properties, studio.Properties);
    }

    [Fact]
    public void A_bad_id_or_value_is_refused_with_the_reason()
    {
        var (card, _, d) = Card();
        var studio = card.Studio;
        studio.SelectCellCommand.Execute(Cell(studio, "meas", 1));
        var properties = studio.Properties!;
        properties.Value = "abc";
        Assert.Equal("Type a number.", properties.ValueProblem);
        properties.Id = "stations";
        Assert.Contains("stations", properties.IdProblem);
        Assert.Null(d.Pages[0].Tables[0].Cells);
    }

    [Fact]
    public void Add_Cell_and_Remove_Cell_change_only_that_row()
    {
        var (card, _, d) = Card();
        var studio = card.Studio;
        studio.AddCellCommand.Execute(studio.Tables[0].Rows[0]);
        var added = d.Pages[0].Tables[0].Columns.Last();
        Assert.Equal(new[] { 1 }, added.InRows);
        Assert.Equal(added.Id, studio.SelectedCell!.ColumnId);
        Assert.Equal(3, studio.Tables[0].Rows[0].Cells.Count);
        Assert.Equal(3, studio.Tables[0].Rows[1].Cells.Count);

        studio.SelectCellCommand.Execute(Cell(studio, "meas", 1));
        studio.RemoveCellCommand.Execute(null);
        Assert.Equal(new[] { 2 }, d.Pages[0].Tables[0].Columns.First(c => c.Id == "meas").InRows);
        Assert.Null(studio.Properties);
    }

    [Fact]
    public void Add_Row_copies_the_cells_of_the_last_row()
    {
        var (card, _, d) = Card();
        var studio = card.Studio;
        studio.AddRowCommand.Execute(studio.Tables[0]);
        Assert.Equal(3, d.Pages[0].Tables[0].Rows.Labels!.Count);
        Assert.Equal(new[] { 2, 3 }, d.Pages[0].Tables[0].Columns.First(c => c.Id == "time").InRows);
        studio.RemoveRowCommand.Execute(studio.Tables[0].Rows[0]);
        Assert.Equal(new[] { "Station 2", "Row 3" }, d.Pages[0].Tables[0].Rows.Labels);
    }

    [Fact]
    public void Add_Layer_and_Edit_Layer_work_from_the_screen()
    {
        var (card, layers, d) = Card();
        card.AddLayerCommand.Execute(null);
        Assert.True(card.IsAddingLayer);
        layers.NewMake = "GE";
        card.ConfirmAddLayerCommand.Execute(null);
        Assert.False(card.IsAddingLayer);
        Assert.Equal("GE", Assert.Single(d.Overrides).Make);
        Assert.Same(d.Overrides[0], card.SelectedScopeChoice!.Layer);

        card.EditLayerCommand.Execute(null);
        card.EditLayerModel = "Optima";
        card.SaveLayerCommand.Execute(null);
        Assert.Equal("Optima", d.Overrides[0].Model);
        Assert.Equal("GE / Optima", card.SelectedScopeChoice!.Name);

        card.EditLayerCommand.Execute(null);
        card.RemoveLayerCommand.Execute(null);
        Assert.True(card.IsConfirmingRemoveLayer);
        card.ConfirmRemoveLayerCommand.Execute(null);
        Assert.Empty(d.Overrides);
        Assert.Null(card.SelectedScopeChoice!.Layer);
    }

    [Fact]
    public void A_model_value_is_a_layer_patch_and_shows_a_model_chip()
    {
        var d = Definition();
        d.Overrides.Add(new OverrideLayer { Make = "GE" });
        var (card, layers, _) = Card(d);
        var studio = card.Studio;
        studio.SelectCellCommand.Execute(Cell(studio, "set", 1));
        var row = Assert.Single(studio.Properties!.ModelRows);
        Assert.Equal("GE", row.Layer);
        row.Value = "81";
        Assert.Equal(string.Empty, row.Problem);

        Assert.NotNull(d.Pages[0].Tables[0].Cells);
        var resolved = SuiteResolver.ResolveLayers(d, d.Overrides[0], null).Pages[0].Tables[0];
        Assert.Equal("81", PageGrid.ValueText(resolved, "set", 1));
        Assert.Null(PageGrid.ValueText(d.Pages[0].Tables[0], "set", 1));
        Assert.Equal("1 model", Cell(studio, "set", 1).ModelChip);
        Assert.NotNull(layers);
    }

    [Fact]
    public void A_structure_edit_in_a_layer_is_refused()
    {
        var d = Definition();
        d.Overrides.Add(new OverrideLayer { Make = "GE" });
        var (card, _, _) = Card(d);
        card.SelectedScopeChoice = card.ScopeChoices.First(c => c.Layer is not null);
        var studio = card.Studio;
        Assert.True(studio.IsLayer);
        Assert.False(studio.CanEditStructure);
        studio.AddRowCommand.Execute(studio.Tables[0]);
        Assert.Equal(2, d.Pages[0].Tables[0].Rows.Labels!.Count);
    }

    [Fact]
    public void Copy_Table_and_Paste_Table_give_new_ids_on_the_other_page()
    {
        var d = Definition();
        d.Pages[0].Tables[0].Cells = new() { new PageTableCell { Id = "set_kvp", Row = 1, Column = "set", Source = PageTableCell.Fixed, Value = 80 } };
        d.Pages.Add(new SuitePage { Id = "other", Name = "Other" });
        var (card, _, _) = Card(d);
        var studio = card.Studio;
        studio.CopyTableCommand.Execute(studio.Tables[0]);
        studio.PasteTableCommand.Execute(null);
        Assert.Equal(new[] { "stations", "stations_2" }, d.Pages[0].Tables.Select(t => t.Id));
        Assert.Equal("set_kvp_2", d.Pages[0].Tables[1].Cells![0].Id);

        card.SelectedPage = card.Pages.First(p => p.Page.Id == "other");
        card.Studio.PasteTableCommand.Execute(null);
        Assert.Equal("stations", Assert.Single(d.Pages[1].Tables).Id);
        Assert.Equal("set_kvp", d.Pages[1].Tables[0].Cells![0].Id);
        PageStudioViewModel.CopiedTable = null;
    }

    [Fact]
    public void The_View_toggles_show_the_preview_and_the_model_table_and_hide_the_chips()
    {
        var d = Definition();
        d.Overrides.Add(new OverrideLayer { Make = "GE" });
        var (card, _, _) = Card(d);
        var studio = card.Studio;
        studio.SelectCellCommand.Execute(Cell(studio, "set", 1));
        studio.Properties!.ModelRows[0].Value = "81";
        Assert.False(studio.HasPreview);
        Assert.False(studio.HasModelTable);
        Assert.True(card.ShowPageTabs);

        card.Panels.TesterPreview = true;
        card.Panels.ModelTable = true;
        card.Panels.ModelChips = false;
        card.Panels.PageTabs = false;
        Assert.True(studio.HasPreview);
        Assert.True(studio.HasModelTable);
        var line = Assert.Single(studio.ModelTable);
        Assert.Equal(new[] { "81" }, line.Values);
        Assert.Equal(string.Empty, Cell(studio, "set", 1).ModelChip);
        Assert.False(card.ShowPageTabs);
    }

    [Fact]
    public void The_View_toggles_are_remembered_per_account()
    {
        var path = Path.Combine(Path.GetTempPath(), "studio-panels-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var store = new Olympus_2.Services.StudioPanelsStore(() => path);
            new StudioPanelsViewModel(store, 7) { TesterPreview = true, PageList = false };
            var again = new StudioPanelsViewModel(store, 7);
            Assert.True(again.TesterPreview);
            Assert.False(again.PageList);
            Assert.True(new StudioPanelsViewModel(store, 8).PageList);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void The_formula_bar_edits_the_value_or_the_formula()
    {
        var (card, _, d) = Card();
        var studio = card.Studio;
        studio.SelectCellCommand.Execute(Cell(studio, "set", 1));
        Assert.Equal("=", studio.Properties!.FormulaBarMark);
        studio.Properties.FormulaBarText = "70";
        Assert.Equal("70", PageGrid.ValueText(d.Pages[0].Tables[0], "set", 1));
    }

    [Fact]
    public void The_arrow_keys_move_the_selection_across_and_down()
    {
        var (card, _, _) = Card();
        var studio = card.Studio;
        studio.MoveSelection(1, 0);
        Assert.Equal(("set", 1), (studio.SelectedCell!.ColumnId, studio.SelectedCell.Row));
        studio.MoveSelection(1, 0);
        studio.MoveSelection(0, 1);
        Assert.Equal(("meas", 2), (studio.SelectedCell!.ColumnId, studio.SelectedCell.Row));
    }
}
