using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Privacy;

/// <summary>Read the nameplate (B3.32): the rules on a nameplate's text, Claude's answer, and the unit editor's review.</summary>
public class NameplateReaderTests
{
    private static string? ValueOf(IReadOnlyList<NameplateFinding> found, NameplateField field) => found.FirstOrDefault(f => f.Field == field)?.Value;

    [Fact]
    public void The_labels_of_a_nameplate_give_its_fields()
    {
        var found = NameplateReader.Read("""
                                         Manufacturer: GE Healthcare
                                         Model: Optima XR240amx
                                         REF 5184000-2
                                         SN: 123456WX7
                                         Date of manufacture: 2019-05
                                         Made in USA
                                         """);

        Assert.Equal("GE Healthcare", ValueOf(found, NameplateField.Make));
        Assert.Equal("Optima XR240amx", ValueOf(found, NameplateField.Model));
        Assert.Equal("5184000-2", ValueOf(found, NameplateField.ModelNumber));
        Assert.Equal("123456WX7", ValueOf(found, NameplateField.SerialNumber));
        Assert.Equal("2019-05-01", ValueOf(found, NameplateField.ManufactureDate));
    }

    [Fact]
    public void Other_spellings_and_words_that_only_look_like_labels()
    {
        var found = NameplateReader.Read("Mfr. Hologic\nType: Selenia Dimensions  S/N 87654321\nManufactured May 2016\nsnapshot of console");
        Assert.Equal("Hologic", ValueOf(found, NameplateField.Make));
        Assert.Equal("Selenia Dimensions", ValueOf(found, NameplateField.Model));
        Assert.Equal("87654321", ValueOf(found, NameplateField.SerialNumber));
        Assert.Equal("2016-05-01", ValueOf(found, NameplateField.ManufactureDate));
        Assert.Null(NameplateReader.Date("Date: 1890"));
        Assert.Empty(NameplateReader.Read("Half-value layer 3.1 mm"));
    }

    [Fact]
    public void A_day_and_month_follow_the_culture_with_a_note_when_either_way_works()
    {
        var us = NameplateReader.DateOf("05/06/2019", new System.Globalization.CultureInfo("en-US"));
        var uk = NameplateReader.DateOf("05/06/2019", new System.Globalization.CultureInfo("en-GB"));
        Assert.Equal(new DateTime(2019, 5, 6), us.Day);
        Assert.Equal(new DateTime(2019, 6, 5), uk.Day);
        Assert.Contains("day first", uk.Note);
        var clear = NameplateReader.DateOf("25/06/2019", new System.Globalization.CultureInfo("en-US"));
        Assert.Equal((new DateTime(2019, 6, 25), (string?)null), clear);
    }

    [Fact]
    public void Claude_is_sent_the_label_lines_only()
    {
        var text = string.Join("\n", Enumerable.Range(1, 400).Select(i => $"Section {i} of the service manual"));
        var prompt = NameplateAssistant.Prompt(text + "\nSerial No.: 778899\n" + text);
        Assert.Contains("778899", prompt);
        Assert.Contains("Section 400", prompt);   // the line before it
        Assert.DoesNotContain("Section 200", prompt);
    }

    [Fact]
    public void Claude_answers_become_findings_and_a_bad_date_is_left_out()
    {
        var found = NameplateAssistant.ParseText("""```json {"make": "Siemens", "serialNumber": "10234", "manufactureDate": "soon", "colour": "blue"} ```""");
        Assert.Equal([NameplateField.Make, NameplateField.SerialNumber], found.Select(f => f.Field));
        Assert.All(found, f => Assert.Equal(NameplateAssistant.ClaudeSource, f.Source));
        Assert.Contains("serialNumber", NameplateAssistant.Prompt());
    }

    [AvaloniaFact]
    public void The_editor_fills_ticked_values_and_holds_a_make_it_does_not_list()
    {
        using var db = TestDatabase.Create();
        ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.XRay, Make = "GE Healthcare", Model = "Optima XR240amx" });
        var (site, unit) = db.AddSiteAndUnit("Plate Site", "SN-PLATE");
        var editor = new UnitEditorViewModel(new DialogManager(), site, unit);

        editor.ShowNameplate([
            new NameplateFinding(NameplateField.Model, "Optima XR240amx", "Model: Optima XR240amx"),   // before the make: still looked up under it
            new NameplateFinding(NameplateField.Make, "GE", "Mfr: GE"),
            new NameplateFinding(NameplateField.SerialNumber, "999", "SN 999"),
            new NameplateFinding(NameplateField.ManufactureDate, "2019-05-01", "DOM 2019-05"),
        ]);
        NameplateFindingRow Row(NameplateField f) => editor.NameplateFindings.Single(r => r.Finding.Field == f);
        Assert.False(Row(NameplateField.SerialNumber).IsUsed);   // it would replace the unit's serial: unticked, with a warning
        Assert.Contains("SN-PLATE", Row(NameplateField.SerialNumber).Warning);
        Assert.Equal("Fills GE Healthcare", Row(NameplateField.Make).FillText);
        Assert.Contains("Replaces Siemens", Row(NameplateField.Make).Warning);
        Assert.True(Row(NameplateField.Model).CanUse);
        Assert.True(Row(NameplateField.ManufactureDate).IsUsed);
        Row(NameplateField.Make).IsUsed = true;
        Row(NameplateField.Model).IsUsed = true;

        editor.UseNameplateCommand.Execute(null);
        Assert.Equal(("GE Healthcare", "Optima XR240amx", "SN-PLATE", new DateTime(2019, 5, 1)), (editor.Make, editor.Model, editor.SerialNumber, editor.ManufactureDate));
        Assert.Contains("3 values filled in", editor.NameplateMessage);

        editor.ShowNameplate([new NameplateFinding(NameplateField.Make, "Carestream", "Mfr: Carestream")]);
        var other = editor.NameplateFindings.Single(r => r.Value == "Carestream");
        Assert.False(other.CanUse);
        Assert.Contains("reference models", other.Warning);
    }

    [Fact]
    public void A_year_zero_is_not_a_date() => Assert.Null(NameplateReader.DateOf("01/01/0000").Day);
}
