using System.Security.Cryptography;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Floorplan;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// WP-34c (A18-29): the design editor maps its form onto a design in one place. The unsaved-changes snapshot keeps its lenient
/// numbers (an invalid form still gives a snapshot), Save writes onto a copy that replaces the live design only after the manager
/// succeeded, and a failed save puts back every floorplan file it wrote.
/// </summary>
public class ShieldingDesignFormMappingTests
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = false };

    private static ShieldingDesign Stored(Units unit) => new()
    {
        UnitID = unit.id, Name = "Rich Design", Revision = 3, DesignType = ShieldingOptions.DesignTypes[0], Status = "Draft",
        CalculationMethod = ShieldingOptions.CalculationMethods[0], Designer = "Dr A", WorkloadDistribution = "Rad Room (all barriers)",
        PatientsPerWeek = 33.3333333, WorkloadPerPatient = 1.23456789, BeamKvp = 100, TubeOutput = 0.0512345678,
        HeadProceduresPerWeek = 12.3456789, BodyProceduresPerWeek = 45.0000001, HeadDlp = 1234.56789, BodyDlp = 567.0004,
        CtKvp = 140, CtContrastRepeatPercent = 33.33333, NmHourlyCheck = false,
        OutsideDesigner = "J. Smith", OutsideCompany = "Acme Shielding", OutsideReportReference = "Report 7", Notes = "Some notes",
        Barriers = { new ShieldingBarrier { Name = "East (by hand)", BarrierType = "Primary", Material = "Lead", Distance = 2.4384, OccupancyFactor = 0.0625, UseFactor = 0.5, DesignGoal = 0.02 } }
    };

    private static (ShieldingDesignEditorViewModel Editor, ShieldingDesign Loaded) OpenStored(Sites site, Units unit)
    {
        var id = ShieldingManager.AddDesign(Stored(unit));
        var loaded = ShieldingManager.GetDesign(id)!;
        return (ShieldingEditorTestHelper.NewEditor(site, unit, ShieldingEditorMode.Edit, loaded), loaded);
    }

    private static void Save(ShieldingDesignEditorViewModel editor)
    {
        editor.Closed = _ => { };   // no dialog is shown: closing only reports back
        editor.SaveCommand.Execute(null);
    }

    /// <summary>Every file in the shielding asset folder with a hash of its bytes.</summary>
    private static Dictionary<string, string> Files() =>
        Directory.GetFiles(GlobalConfig.assetPath_Shielding)
            .ToDictionary(f => f, f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))));

    [AvaloniaFact]
    public void The_snapshot_of_an_invalid_form_is_field_for_field_what_it_was()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        try
        {
            var (editor, loaded) = OpenStored(site, unit);
            editor.Name = "   ";                      // the snapshot names it "Untitled design"; Save would refuse
            editor.RevisionText = "abc";              // the snapshot keeps the stored revision
            editor.Workload.PatientsPerWeekText = "many";      // not a number: the snapshot holds null
            editor.Designer = "  Dr B  ";
            editor.MethodInputs.OutsideCompany = "  Acme  ";
            editor.Notes = " kept as typed ";

            var snapshot = editor.CurrentDesignSnapshot();

            var expected = new ShieldingDesign
            {
                DesignID = loaded.DesignID, UnitID = unit.id, Name = "Untitled design", Revision = 3,
                DesignType = loaded.DesignType, CalculationMethod = loaded.CalculationMethod, Status = "Draft", Designer = "Dr B",
                WorkloadDistribution = "Rad Room (all barriers)", PatientsPerWeek = null, WorkloadPerPatient = 1.23456789,
                BeamKvp = 100, TubeOutput = 0.0512345678, HeadProceduresPerWeek = 12.3456789, BodyProceduresPerWeek = 45.0000001,
                HeadDlp = 1234.56789, BodyDlp = 567.0004, CtKvp = 140, CtContrastRepeatPercent = 33.33333, NmHourlyCheck = false,
                OutsideDesigner = "J. Smith", OutsideCompany = "Acme", OutsideReportReference = "Report 7", Notes = " kept as typed ",
                FloorplanImagePath = null, FloorplanData = null,   // the snapshot never carried the floorplan files
                CreatedDate = loaded.CreatedDate, ModifiedDate = loaded.ModifiedDate, Barriers = snapshot.Barriers
            };
            Assert.Single(snapshot.Barriers);
            Assert.Equal("East (by hand)", snapshot.Barriers[0].Name);
            Assert.Equal(JsonSerializer.Serialize(expected, Json), JsonSerializer.Serialize(snapshot, Json));
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void An_unchanged_design_reports_no_unsaved_changes_and_an_edit_does()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        try
        {
            var (editor, _) = OpenStored(site, unit);
            Assert.False(editor.HasUnsavedChanges);
            Assert.False(editor.HasUnsavedChanges);   // reading it twice changes nothing

            editor.Notes = "Changed";
            Assert.True(editor.HasUnsavedChanges);
            editor.Notes = "Some notes";
            Assert.False(editor.HasUnsavedChanges);

            editor.Workload.PatientsPerWeekText = "50";
            Assert.True(editor.HasUnsavedChanges);
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public async Task A_failed_save_leaves_the_live_design_the_form_and_the_files_as_they_were()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        try
        {
            // A saved design with its floorplan files on disk.
            var first = ShieldingEditorTestHelper.NewEditor(site, unit);
            first.Name = "Traced";
            Assert.True(await first.DrawingImport.LoadPdfDrawingAsync(PdfImportAndScaleTests.MakePdf((612, 792))));
            Save(first);
            Assert.False(first.HasValidationMessage, first.ValidationMessage);
            var id = Assert.Single(ShieldingManager.GetDesignsForUnit(unit.id)).DesignID!.Value;
            var stored = ShieldingManager.GetDesign(id)!;
            Assert.NotNull(stored.FloorplanImagePath);

            var editor = ShieldingEditorTestHelper.NewEditor(site, unit, ShieldingEditorMode.Edit, stored);
            var underlayPath = editor.Floorplan.UnderlayPath;
            Assert.NotNull(underlayPath);
            editor.Name = "Renamed";
            Assert.True(await editor.DrawingImport.LoadPdfDrawingAsync(PdfImportAndScaleTests.MakePdf((400, 300))));   // rewrites both files in place
            Assert.True(editor.UnderlayChanged);
            var filesBefore = Files();
            var imagePath = stored.FloorplanImagePath;
            var data = stored.FloorplanData;

            GlobalConfig.currentUser = new User { FirstName = "Client", LastName = "Account", AccessLevel = AccessLevels.Client };   // the manager refuses
            Save(editor);

            Assert.False(string.IsNullOrWhiteSpace(editor.ValidationMessage));
            Assert.False(editor.IsClosed);
            Assert.Same(stored, editor.LiveDesign);
            Assert.Equal("Traced", editor.LiveDesign.Name);
            Assert.Equal(imagePath, editor.LiveDesign.FloorplanImagePath);
            Assert.Equal(data, editor.LiveDesign.FloorplanData);
            Assert.Equal(underlayPath, editor.Floorplan.UnderlayPath);
            Assert.True(editor.UnderlayChanged);
            Assert.Equal("Renamed", editor.Name);
            Assert.True(editor.HasUnsavedChanges);
            Assert.Equal(filesBefore, Files());   // the overwritten files hold their old bytes again
            GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
            Assert.Equal("Traced", ShieldingManager.GetDesign(id)!.Name);
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public async Task A_failed_first_save_deletes_the_floorplan_files_it_wrote()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        try
        {
            var editor = ShieldingEditorTestHelper.NewEditor(site, unit);
            editor.Name = "Never saved";
            Assert.True(await editor.DrawingImport.LoadPdfDrawingAsync(PdfImportAndScaleTests.MakePdf((612, 792))));
            var filesBefore = Files();

            GlobalConfig.currentUser = new User { FirstName = "Client", LastName = "Account", AccessLevel = AccessLevels.Client };
            Save(editor);

            Assert.False(string.IsNullOrWhiteSpace(editor.ValidationMessage));
            Assert.Equal(filesBefore, Files());
            Assert.Null(editor.LiveDesign.DesignID);
            Assert.Null(editor.LiveDesign.FloorplanImagePath);
            Assert.Null(editor.Floorplan.UnderlayPath);
            Assert.True(editor.UnderlayChanged);
            Assert.Empty(ShieldingManager.GetDesignsForUnit(unit.id));
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public async Task A_failed_save_says_so_when_a_floorplan_file_cannot_be_put_back()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var restore = ShieldingDesignEditorViewModel.RestoreFile;
        try
        {
            var first = ShieldingEditorTestHelper.NewEditor(site, unit);
            first.Name = "Traced";
            Assert.True(await first.DrawingImport.LoadPdfDrawingAsync(PdfImportAndScaleTests.MakePdf((612, 792))));
            Save(first);
            var stored = ShieldingManager.GetDesign(Assert.Single(ShieldingManager.GetDesignsForUnit(unit.id)).DesignID)!;

            var editor = ShieldingEditorTestHelper.NewEditor(site, unit, ShieldingEditorMode.Edit, stored);
            Assert.True(await editor.DrawingImport.LoadPdfDrawingAsync(PdfImportAndScaleTests.MakePdf((400, 300))));   // overwrites both files
            ShieldingDesignEditorViewModel.RestoreFile = (_, _) => throw new IOException("locked");
            GlobalConfig.currentUser = new User { FirstName = "Client", LastName = "Account", AccessLevel = AccessLevels.Client };
            Save(editor);

            Assert.Contains("The floorplan files could not be put back.", editor.ValidationMessage);
            Assert.False(editor.IsClosed);
            GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
            Assert.Equal("Traced", ShieldingManager.GetDesign(stored.DesignID)!.Name);
        }
        finally
        {
            ShieldingDesignEditorViewModel.RestoreFile = restore;
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_successful_save_replaces_the_live_design_with_the_saved_copy()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        try
        {
            var (editor, loaded) = OpenStored(site, unit);
            editor.Name = "  New name ";
            editor.Notes = "New notes";
            Save(editor);

            Assert.False(editor.HasValidationMessage, editor.ValidationMessage);
            Assert.NotSame(loaded, editor.LiveDesign);
            Assert.Equal("Rich Design", loaded.Name);   // the design it was opened on is not edited in place
            Assert.Equal("New name", editor.LiveDesign.Name);
            Assert.Equal("New notes", editor.LiveDesign.Notes);
            Assert.Equal(loaded.DesignID, editor.LiveDesign.DesignID);
            var stored = ShieldingManager.GetDesign(loaded.DesignID)!;
            Assert.Equal("New name", stored.Name);
            Assert.Equal(1.23456789, stored.WorkloadPerPatient);
            Assert.Equal(33.3333333, stored.PatientsPerWeek);
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void A_successful_first_save_gives_the_live_design_its_id()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        try
        {
            var editor = ShieldingEditorTestHelper.NewEditor(site, unit);
            editor.Name = "Fresh";
            Save(editor);

            Assert.False(editor.HasValidationMessage, editor.ValidationMessage);
            var stored = Assert.Single(ShieldingManager.GetDesignsForUnit(unit.id));
            Assert.Equal(stored.DesignID, editor.LiveDesign.DesignID);
        }
        finally { GlobalConfig.currentUser = null; }
    }
}
