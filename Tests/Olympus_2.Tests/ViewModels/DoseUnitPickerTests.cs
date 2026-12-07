using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The dose report editor's "Units used" dropdown: grouping, search, chips and what is saved.</summary>
public class DoseUnitPickerTests
{
    private static Units Unit(int id, string modality, string make, string model, string room, string serial) =>
        new() { id = id, SiteID = 1, Modality = modality, Make = make, Model = model, Room = room, SerialNumber = serial };

    private static DoseUnitPicker Picker(params int[] ticked)
    {
        var units = new[]
        {
            Unit(1, Modalities.CT, "GE HealthCare", "Revolution EVO", "120", "CT-401"),
            Unit(2, Modalities.XRayRoom, "Siemens Healthineers", "Ysio Max", "101", "DX-1"),
            Unit(3, Modalities.CT, "Siemens Healthineers", "SOMATOM go.Up", "121", "CT-402"),
        };
        return new DoseUnitPicker(units.Select(u => new DoseUnitChoice(u, ticked.Contains(u.id!.Value))));
    }

    [Fact]
    public void Units_are_grouped_by_modality_group_with_counts()
    {
        var picker = Picker();
        Assert.Equal(2, picker.Groups.Count);
        var ct = Assert.Single(picker.Groups, g => g.Units.Count == 2);
        Assert.All(ct.Units, u => Assert.Equal(Modalities.CT, u.Unit.Modality));
        Assert.EndsWith("(2)", ct.Heading);
    }

    [Fact]
    public void Search_matches_every_word_across_make_model_serial_and_room()
    {
        var picker = Picker();
        picker.Search = "siemens 121";
        var shown = picker.Choices.Where(c => c.IsShown).ToList();
        Assert.Equal(3, Assert.Single(shown).Unit.id);
        Assert.Single(picker.Groups, g => g.IsShown);
        Assert.False(picker.HasNoMatches);

        picker.Search = "nothing like this";
        Assert.True(picker.HasNoMatches);

        picker.Search = "";
        Assert.All(picker.Choices, c => Assert.True(c.IsShown));
    }

    [Fact]
    public void Ticking_fills_the_chips_summary_and_saved_ids_and_a_chip_removes_its_unit()
    {
        var picker = Picker(2);
        Assert.Equal(new[] { 2 }, picker.SelectedIds);
        Assert.Contains("Ysio Max", picker.Summary);

        picker.Choices.Single(c => c.Unit.id == 1).IsSelected = true;
        Assert.Equal(2, picker.Selected.Count);
        Assert.Equal("2 units", picker.Summary);
        Assert.Contains("1 of 2", picker.Groups.Single(g => g.Units.Count == 2).Heading);

        picker.RemoveCommand.Execute(picker.Selected.Single(c => c.Unit.id == 2));
        Assert.Equal(new[] { 1 }, picker.SelectedIds);

        picker.ClearAllCommand.Execute(null);
        Assert.False(picker.HasSelected);
        Assert.Null(picker.Summary);
        Assert.Equal("Choose the units used", picker.EmptyText);
    }

    [Fact]
    public void A_site_with_no_units_says_so()
    {
        var picker = new DoseUnitPicker([]);
        Assert.True(picker.HasNone);
        Assert.Equal("This site has no units recorded", picker.EmptyText);
        Assert.False(picker.HasNoMatches);
    }
}
