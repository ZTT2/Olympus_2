using Avalonia.Headless.XUnit;
using Olympus_2.Tests.Services;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

public class MeterImportPreviewViewModelTests
{
    [AvaloniaFact]
    public void Ignoring_a_column_does_not_turn_the_unit_row_into_data_or_move_ticks()
    {
        var table = MeterImportFixture.Table(); var current = new MeterImportFixture.Cells(table);
        current.Entries.TableCell("t", "kvp", 1, "65");
        var preview = new MeterImportPreviewViewModel("kvp;exposure\nkV;mR\n70;1", table, current);
        Assert.Single(preview.Changes).IsTicked = true;
        preview.Mappings[1].Selected = preview.Mappings[1].Choices.First(c => c.Id is null);
        Assert.True(Assert.Single(preview.Changes).IsTicked);
        Assert.Equal(1, preview.Changes[0].Change.Row);
        Assert.Empty(preview.Warnings);
    }
    [AvaloniaFact]
    public void Mapping_changes_replan_without_changing_the_definition_and_keep_remaining_ticks()
    {
        var table = MeterImportFixture.Table();
        var current = new MeterImportFixture.Cells(table);
        current.Entries.TableCell("t", "kvp", 1, "65"); current.Entries.TableCell("t", "exposure", 1, "1");
        var preview = new MeterImportPreviewViewModel("kvp;exposure\n70;2", table, current);
        Assert.Equal(2, preview.Changes.Count);
        preview.Changes.Single(c => c.Change.ColumnId == "kvp").IsTicked = true;
        var mapping = preview.Mappings[1]; mapping.Selected = mapping.Choices.First(c => c.Id is null);
        Assert.True(Assert.Single(preview.Changes).IsTicked);
        Assert.Equal("kvp", preview.Changes[0].Change.ColumnId);
        Assert.Null(table.Import);
        mapping.Selected = mapping.Choices.First(c => c.Id == "exposure");
        Assert.True(preview.Changes.Single(c => c.Change.ColumnId == "kvp").IsTicked);
        Assert.False(preview.Changes.Single(c => c.Change.ColumnId == "exposure").IsTicked);
    }
    [AvaloniaFact]
    public void Select_all_none_sort_apply_and_cancel_use_the_whole_list()
    {
        var table = MeterImportFixture.Table(); var current = new MeterImportFixture.Cells(table);
        current.Entries.TableCell("t", "kvp", 1, "65");
        current.Entries.TableCell("t", "exposure", 1, "1");
        var preview = new MeterImportPreviewViewModel("kvp;exposure\n70;2\n80;3", table, current);
        Assert.Equal("Apply: 2 new values, 0 replaced", preview.ApplyText);
        preview.SelectAllCommand.Execute(null);
        Assert.Equal("Apply: 2 new values, 2 replaced", preview.ApplyText);
        preview.SortByColumnCommand.Execute(null);
        Assert.Equal("Exposure", preview.Changes[0].Column);
        preview.SelectNoneCommand.Execute(null);
        preview.ApplyCommand.Execute(null);
        Assert.Equal(2, preview.Result!.Count);
        Assert.All(preview.Result, w => Assert.Equal(2, w.Row));
        Assert.Equal(2, preview.LeftUnticked);
        preview.CancelCommand.Execute(null); Assert.Null(preview.Result);
        Assert.Equal("65", current.Stored(1, "kvp"));
    }
    [AvaloniaFact]
    public void Displayed_default_replacements_count_as_replaced_and_start_ticked()
    {
        var table = MeterImportFixture.Table(); table.Columns[0].Defaults = new() { System.Text.Json.Nodes.JsonValue.Create(70) };
        var preview = new MeterImportPreviewViewModel("kvp\n80", table, new MeterImportFixture.Cells(table));
        Assert.Equal("default", Assert.Single(preview.Changes).Cue);
        Assert.Equal("Apply: 0 new values, 1 replaced", preview.ApplyText);
    }
}
