using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// WP-07 (A18-19, A05-04, Q5 (a)): reference Number fields and number lists accept "7,5" and "7.5" when typed, store
/// one invariant form, show the number the way the computer writes it, and never rewrite ambiguous stored text when a
/// model is opened and saved.
/// </summary>
public class ReferenceNumberEntryTests
{
    private static ReferenceField Field(string group, string type, string key) =>
        ReferenceModelSchema.FieldsFor(group, type).Single(f => f.Key == key);

    private static ReferenceField SmallSpot => Field(ModalityGroup.XRay, Modalities.XRayRoom, "focalSpotSmall");
    private static ReferenceField KvSettings => Field(ModalityGroup.CT, Modalities.CT, "kvSettings");

    [Theory]
    [InlineData("de-DE", "7,5", "7.5")]
    [InlineData("en-US", "7,5", "7.5")]
    [InlineData("de-DE", "0,125", "0.125")]
    [InlineData("de-DE", "7,50", "7.50")]
    [InlineData("de-DE", "1,5E-3", "1.5E-3")]
    [InlineData("en-US", "7.5", "7.5")]
    [InlineData("en-US", " 3.0 ", "3.0")]
    public void A_typed_number_is_stored_with_a_point(string culture, string typed, string stored)
    {
        using var _ = TestCulture.Use(culture);
        var editor = new ReferenceFieldEditor(SmallSpot, null) { Value = typed };
        Assert.Equal(stored, editor.EffectiveValue);
        Assert.Null(ReferenceModelSchema.Validate(SmallSpot, editor.EffectiveValue));
    }

    /// <summary>"1,000" on an English computer and "1.000" on a German one read today as no value and as 1: kept as typed.</summary>
    [Theory]
    [InlineData("en-US", "1,000")]
    [InlineData("de-DE", "1.000")]
    [InlineData("en-US", "12,500")]
    public void A_typed_thousands_form_is_kept_as_typed(string culture, string typed)
    {
        using var _ = TestCulture.Use(culture);
        var editor = new ReferenceFieldEditor(SmallSpot, null) { Value = typed };
        Assert.Equal(typed, editor.EffectiveValue);
    }

    [Fact]
    public void A_stored_number_is_shown_with_the_computers_decimal_mark_and_saved_unchanged()
    {
        using var _ = TestCulture.Use("de-DE");
        var editor = new ReferenceFieldEditor(SmallSpot, "0.60");
        Assert.Equal("0,60", editor.Value);
        Assert.Equal("0.60", editor.EffectiveValue);

        var old = new ReferenceFieldEditor(SmallSpot, "1,5");
        Assert.Equal("1,5", old.Value);
        Assert.Equal("1,5", old.EffectiveValue);
    }

    [Fact]
    public void On_a_German_computer_a_typed_list_is_separated_by_semicolons_and_stored_with_points()
    {
        using var _ = TestCulture.Use("de-DE");
        var editor = new ReferenceFieldEditor(KvSettings, null) { NewItem = "7,5; 8\n0,125" };
        editor.AddItemCommand.Execute(null);
        Assert.Equal(new[] { "7.5", "8", "0.125" }, editor.Items.Select(i => i.Value));
        Assert.Equal(new[] { "7,5", "8", "0,125" }, editor.Items.Select(i => i.Text));
        Assert.Equal("7.5; 8; 0.125", editor.EffectiveValue);
    }

    [Fact]
    public void On_an_English_computer_a_comma_still_separates_typed_list_items()
    {
        using var _ = TestCulture.Use("en-US");
        var editor = new ReferenceFieldEditor(KvSettings, null) { NewItem = "70, 80, 100" };
        editor.AddItemCommand.Execute(null);
        Assert.Equal("70; 80; 100", editor.EffectiveValue);
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void A_stored_list_of_one_comma_is_one_chip_to_check_and_is_saved_unchanged(string culture)
    {
        using var _ = TestCulture.Use(culture);
        var editor = new ReferenceFieldEditor(KvSettings, "7,5");
        var chip = Assert.Single(editor.Items);
        Assert.True(chip.IsCheck);
        Assert.Equal("check: 7,5 may be one number", chip.CheckText);
        Assert.Equal("7,5", editor.EffectiveValue);
    }

    [AvaloniaTheory]
    [InlineData("7,5")]
    [InlineData("70 / 80 / 7,5")]
    [InlineData("70/7,5")]
    [InlineData("0,6 / 1,2")]
    [InlineData("70, 7,5")]
    public void Opening_and_saving_a_model_whose_list_may_hold_a_decimal_comma_keeps_the_stored_text(string stored)
    {
        using var db = TestDatabase.Create();
        var model = new ReferenceModel { Modality = ModalityGroup.CT, UnitType = Modalities.CT, Make = "Acme", Model = "C1" };
        model.Values["kvSettings"] = stored;
        ReferenceDataManager.AddReferenceModel(model);
        var before = ReferenceModelSchema.NumbersOf(stored);

        var editor = new ReferenceModelEditorViewModel(new DialogManager(), ModalityGroup.CT, ReferenceDataManager.GetReferenceModel(model.Id));
        editor.Notes = "changed another field";
        var saved = editor.BuildModel();
        Assert.NotNull(saved);
        ReferenceDataManager.UpdateReferenceModel(saved!);

        var back = ReferenceDataManager.GetReferenceModel(model.Id)!;
        Assert.Equal(stored, back["kvSettings"]);
        Assert.Equal("changed another field", back.Notes);
        Assert.True(NumberText.IsAmbiguousStoredList(back["kvSettings"]));
        Assert.Equal(before, ReferenceModelSchema.NumbersOf(back["kvSettings"]));
        Assert.True(Assert.Single(editor.Sections.SelectMany(s => s.Fields).Single(f => f.Field.Key == "kvSettings").Items).IsCheck);
    }

    /// <summary>A stored "7,5" that formulas do not read is still refused by validation in English and is marked to check; typed again, it is stored with a point.</summary>
    [Fact]
    public void A_stored_number_with_a_comma_is_marked_and_validated_as_before()
    {
        using var _ = TestCulture.Use("en-US");
        var editor = new ReferenceFieldEditor(SmallSpot, "7,5");
        Assert.Equal("7,5", editor.EffectiveValue);
        Assert.NotNull(ReferenceModelSchema.Validate(SmallSpot, editor.EffectiveValue));
        Assert.StartsWith("check: stored as 7,5", editor.NumberCheck);

        editor.Value = "7,5 ";
        Assert.Equal("7.5", editor.EffectiveValue);
        Assert.Null(ReferenceModelSchema.Validate(SmallSpot, editor.EffectiveValue));
        Assert.Null(editor.NumberCheck);
    }

    [Theory]
    [InlineData("de-DE", "1.500", "1.500", "check: 1.500 is read as 1,5")]
    [InlineData("de-DE", "1,000", "1.000", null)]
    [InlineData("en-US", "1.500", "1.500", null)]
    [InlineData("en-US", "1,000", "1,000", null)]
    public void A_typed_number_that_reads_two_ways_says_how_it_is_read(string culture, string typed, string stored, string? check)
    {
        using var _ = TestCulture.Use(culture);
        var editor = new ReferenceFieldEditor(SmallSpot, null) { Value = typed };
        Assert.Equal(stored, editor.EffectiveValue);
        Assert.Equal(check, editor.NumberCheck);
    }

    /// <summary>The focal-spot upgrade (ReferenceModelRetiredKeys) read "0,6 / 1,2" as small 0 and large 6.</summary>
    [AvaloniaFact]
    public void Opening_and_saving_a_model_whose_focal_spots_hold_decimal_commas_keeps_them()
    {
        using var db = TestDatabase.Create();
        var model = new ReferenceModel { Modality = ModalityGroup.XRay, UnitType = Modalities.XRayRoom, Make = "Acme", Model = "X1" };
        model.Values["focalSpots"] = "0,6 / 1,2";
        ReferenceDataManager.AddReferenceModel(model);

        var editor = new ReferenceModelEditorViewModel(new DialogManager(), ModalityGroup.XRay, ReferenceDataManager.GetReferenceModel(model.Id));
        var saved = editor.BuildModel();
        Assert.NotNull(saved);
        ReferenceDataManager.UpdateReferenceModel(saved!);

        var back = ReferenceDataManager.GetReferenceModel(model.Id)!;
        Assert.Equal("0,6 / 1,2", back["focalSpots"]);
        Assert.Null(back["focalSpotSmall"]);
        Assert.Null(back["focalSpotLarge"]);
    }

    [Fact]
    public void The_details_list_shows_numbers_with_the_computers_decimal_mark()
    {
        var model = new ReferenceModel { Modality = ModalityGroup.CT, UnitType = Modalities.CT, Make = "Acme", Model = "C1" };
        model.Values["kvSettings"] = "70, 80.5";
        model.Values["focalSpots"] = "7,5";
        string Shown(string key) => ModalityResourcesViewModel.BuildSections(model).SelectMany(s => s.Rows)
            .Single(r => r.Label == ReferenceModelSchema.FieldsFor(ModalityGroup.CT, Modalities.CT).Single(f => f.Key == key).DisplayLabel).Value;

        using (TestCulture.Use("en-US"))
        {
            Assert.Equal("70, 80.5", Shown("kvSettings"));
            Assert.Equal("7,5 (check: may be one number)", Shown("focalSpots"));
        }

        using (TestCulture.Use("de-DE"))
            Assert.Equal("70; 80,5", Shown("kvSettings"));
    }
}
