using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using Olympus.Simulation.Phantoms;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using static Olympus_2.Tests.Simulation.StudyPreviewTests;

namespace Olympus_2.Tests.Simulation;

/// <summary>WP-10c: the New Study dialog skips definitions a newer version saved (and says so); Delete keeps unsaved typing when it fails.</summary>
public class SimulationDialogsTests
{
    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
    private static readonly User Sam = new() { UserId = 3, Username = "sam", FirstName = "Sam", AccessLevel = AccessLevels.Physicist };

    private static T As<T>(User user, Func<T> action)
    {
        GlobalConfig.currentUser = user;
        try { return action(); }
        finally { GlobalConfig.currentUser = null; }
    }

    /// <summary>A built-in definition's JSON with its schema version raised by one (what a newer Olympus would save).</summary>
    private static string Newer(string json, int current) =>
        Regex.Replace(json, "\"schemaVersion\"\\s*:\\s*" + current, "\"schemaVersion\": " + (current + 1));

    private static string NewerPhantomJson()
    {
        var registry = BuiltInDefinitions.Phantoms;
        var phantom = registry.Latest(registry.KeysAtVersion.First().Split('@')[0]);
        return Newer(PhantomJson.Write(phantom), PhantomJson.CurrentSchemaVersion);
    }

    private static string NewerUnitJson()
    {
        var registry = BuiltInDefinitions.Units;
        var unit = registry.Latest(registry.KeysAtVersion.First().Split('@')[0]);
        return Newer(SimulatedUnitJson.Write(unit), SimulatedUnitJson.CurrentSchemaVersion);
    }

    [AvaloniaFact]
    public void New_Study_skips_a_phantom_and_a_unit_saved_by_a_newer_version_and_says_so()
    {
        using var db = TestDatabase.Create();
        PhantomManager.Save(new Phantom { Name = "From the future", DefinitionJson = NewerPhantomJson() });
        SimulatedUnitManager.Save(new SimulatedUnit { Name = "Unit from the future", Modality = "Ct", ParametersJson = NewerUnitJson() });

        var dialog = As(Pat, () => new NewStudyViewModel(null));

        Assert.DoesNotContain(dialog.Phantoms, p => p.Name == "From the future");
        Assert.DoesNotContain(dialog.Units, u => u.Name == "Unit from the future");
        Assert.NotEmpty(dialog.Phantoms);
        Assert.NotEmpty(dialog.Units);
        Assert.True(dialog.HasNewerVersionNote);
        Assert.Contains("1 saved phantom and 1 saved simulated unit were made by a newer version of Olympus", dialog.NewerVersionNote);
    }

    [AvaloniaFact]
    public async Task New_Study_disposes_its_phantom_thumbnails_when_the_dialog_closes()
    {
        using var db = TestDatabase.Create();
        var dialog = As(Pat, () => new NewStudyViewModel(null));
        await dialog.ThumbnailsTask;
        Assert.Contains(dialog.Phantoms, p => p.HasThumbnail);

        dialog.Dispose();

        Assert.All(dialog.Phantoms, p => Assert.False(p.HasThumbnail));
    }

    [Fact]
    public void A_set_up_number_field_reads_a_decimal_comma_on_a_comma_computer_as_the_Reconstruct_dialog_does()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var field = new UnitNumberField("Rotation time", "s", "hint", 0.1, 5, 1) { Text = "0,5" };

            Assert.Equal(0.5, field.Value);
            Assert.False(field.HasError);
            field.Text = "0.5";
            Assert.Equal(0.5, field.Value);
            field.Text = "abc";
            Assert.True(field.HasError);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [AvaloniaFact]
    public void New_Study_has_no_note_when_every_saved_definition_is_readable()
    {
        using var db = TestDatabase.Create();
        var dialog = As(Pat, () => new NewStudyViewModel(null));
        Assert.False(dialog.HasNewerVersionNote);
        Assert.Null(dialog.NewerVersionNote);
    }

    [AvaloniaFact]
    public async Task A_failed_Delete_keeps_the_typed_notes_and_set_up_waiting_and_a_later_flush_saves_them()
    {
        using var db = TestDatabase.Create();
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Draft, "Pat's study");
        GlobalConfig.currentUser = Sam;   // a physicist may edit a colleague's Draft but not delete it
        try
        {
            using var study = new StudyScreenViewModel(id);
            await PumpUntil(() => study.HasSetup, "the study did not load");
            study.Notes = "typed before the failed delete";
            study.Setup.Kv.Text = "100";

            study.DeleteCommand.Execute(null);

            Assert.NotNull(SimulationManager.Get(id));              // the manager refused
            study.FlushNotes();
            Assert.True(study.FlushSetup());
            var stored = SimulationManager.Get(id)!;
            Assert.Equal("typed before the failed delete", stored.Notes);
            Assert.Equal(100, Olympus_2.Services.Simulation.SimulationRequestMapper.Settings(stored).Kv);
        }
        finally { GlobalConfig.currentUser = null; }
    }
}
