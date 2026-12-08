using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Integration;

/// <summary>Helpers that record test sessions for the testing, averaging and comparison tests.</summary>
internal static class TestingTestData
{
    /// <summary>Saves a completed session for the unit with every numeric test at its nominal reading (all pass).</summary>
    public static TestSession CompleteSession(Units unit, DateTime date, double scale = 1.0, string status = TestSession.Complete)
    {
        var protocol = TestProtocolService.For(unit.Modality)!;
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = protocol.UnitType, ProtocolName = protocol.Name,
            ProtocolVersion = protocol.Version, TestDate = date, TestType = "Annual survey", Physicist = "Tester", Status = status
        };
        foreach (var test in protocol.Tests)
        {
            var inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var input in test.Inputs)
                inputs[input.Id] = test.IsChecklist
                    ? TestStatus.ItemPass
                    : TestMethods.Is(test.Method, TestMethods.Cov)
                        ? (input.Nominal!.Value * (1 + 0.01 * test.Inputs.IndexOf(input))).ToString(System.Globalization.CultureInfo.InvariantCulture)
                        : ((input.Nominal ?? 1) * (TestMethods.NeedsTarget(test.Method) ? 1 : scale)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var evaluation = TestEvaluator.Evaluate(test, inputs);
            session.Results.Add(new TestResult
            {
                TestId = test.Id, TestName = test.Name, Section = test.Section, Method = test.Method, ResultValue = evaluation.Value,
                ResultUnit = test.ResultUnit, Decimals = test.Decimals, Status = evaluation.Status,
                LimitMin = test.Limits?.Min, LimitMax = test.Limits?.Max, Inputs = inputs
            });
        }

        TestManager.SaveSession(session);
        return session;
    }

    public static int AddReferenceModel(string group, string unitType, string make, string model) =>
        ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = group, UnitType = unitType, Make = make, Model = model });

    public static Units AddUnit(int siteId, string modality, string make, string model, string serial, int? referenceModelId)
    {
        var unit = new Units
        {
            SiteID = siteId, Modality = modality, Make = make, Model = model, SerialNumber = serial, ReferenceModelID = referenceModelId
        };
        Assert.True(EquipmentManager.AddUnit(unit));
        return unit;
    }

    /// <summary>The suite assignment and resolved suite a unit is tested with today (no signed-in user, so the practice default release).</summary>
    public static (SuiteAssignment Assignment, ResolvedSuite Resolved) Resolve(Units unit)
    {
        var assignment = ReleaseManager.ResolveFor((int?)null, unit).Assignment;
        Assert.NotNull(assignment);
        Assert.NotNull(assignment!.Resolved);
        return (assignment, assignment.Resolved!);
    }

    /// <summary>A new, empty draft test session for the unit on its assignment (the New Test path); nothing is saved.</summary>
    public static TestSession NewSession(Units unit, SuiteAssignment assignment) =>
        TestSessionFactory.NewFromSuite(unit.id!.Value, unit.Modality!, "Annual survey", new DateTime(2026, 4, 2), "Tester", assignment);

    public static int AddSite(string name)
    {
        var site = new Sites
        {
            Name = name, FacilityName = "Health", AddressLine1 = "1 Main St", City = "Providence", State = "Rhode Island",
            ZIP = "02903", Shortcode = name[..2].ToUpperInvariant()
        };
        Assert.True(EquipmentManager.AddSite(site));
        return site.SiteID!.Value;
    }
}

public class TestProtocolTests
{
    [Fact]
    public void Every_unit_type_has_a_valid_default_protocol()
    {
        Assert.Equal(Modalities.All.OrderBy(m => m), TestProtocolService.FileNames.Keys.OrderBy(m => m));
        foreach (var unitType in Modalities.All)
        {
            var protocol = TestProtocolService.Default(unitType);
            Assert.NotNull(protocol);
            Assert.Equal(unitType, protocol!.UnitType);
            Assert.Empty(protocol.Validate());
            Assert.NotEmpty(protocol.Tests);
            Assert.All(protocol.Tests, t =>
            {
                Assert.False(string.IsNullOrWhiteSpace(t.Walkthrough.Purpose));
                Assert.NotEmpty(t.Walkthrough.Steps);
                Assert.False(string.IsNullOrWhiteSpace(t.Criteria));
            });
        }

        // Minor modalities have their own tests.
        var room = TestProtocolService.Default(Modalities.XRayRoom)!;
        var portable = TestProtocolService.Default(Modalities.XRayPortable)!;
        Assert.NotEqual(room.Tests.Select(t => t.Id), portable.Tests.Select(t => t.Id));
        Assert.Contains(portable.Tests, t => t.Id == "exposureCord");
        Assert.DoesNotContain(room.Tests, t => t.Id == "exposureCord");
    }

    [Fact]
    public void Protocol_files_are_written_read_back_and_fall_back_when_broken()
    {
        var previous = TestProtocolService.Folder;
        var folder = Path.Combine(TestEnvironment.Root, "protocols_" + Guid.NewGuid().ToString("N"));
        TestProtocolService.Folder = folder;
        TestProtocolService.Reload();
        try
        {
            TestProtocolService.EnsureFiles();
            Assert.Equal(Modalities.All.Length, Directory.GetFiles(folder, "*.json").Length);

            // An edited file is used (after a reload).
            var path = TestProtocolService.PathFor(Modalities.CT);
            var edited = TestProtocolService.Parse(File.ReadAllText(path))!;
            edited.Tests[0].Limits = new TestLimits { Min = -4, Max = 4 };
            edited.Name = "Edited CT protocol";
            File.WriteAllText(path, JsonSerializer.Serialize(edited, TestProtocolService.Json));
            TestProtocolService.Reload();
            var loaded = TestProtocolService.For("CT")!;
            Assert.Equal("Edited CT protocol", loaded.Name);
            Assert.Equal(4, loaded.Tests[0].Limits!.Max);
            Assert.Equal(path, loaded.SourceFile);
            Assert.Null(TestProtocolService.ProblemFor("CT"));

            // A broken file falls back to the built-in default and says why.
            File.WriteAllText(path, "{ not json");
            TestProtocolService.Reload();
            Assert.Equal(TestProtocolService.Default(Modalities.CT)!.Name, TestProtocolService.For(Modalities.CT)!.Name);
            Assert.Contains("ct.json", TestProtocolService.ProblemFor(Modalities.CT));

            // An older file is backed up and replaced by a newer default.
            var old = TestProtocolService.Default(Modalities.MRI)!;
            old.Version = 0;
            File.WriteAllText(TestProtocolService.PathFor(Modalities.MRI), JsonSerializer.Serialize(old, TestProtocolService.Json));
            TestProtocolService.Reload();
            Assert.Equal(1, TestProtocolService.For(Modalities.MRI)!.Version);
            Assert.True(File.Exists(Path.Combine(folder, "mri.v0.bak.json")));

            Assert.Null(TestProtocolService.For("Nope"));
            Assert.NotNull(TestProtocolService.For("Gamma Camera"));          // legacy spelling
        }
        finally
        {
            TestProtocolService.Folder = previous;
            TestProtocolService.Reload();
        }
    }
}

public class TestEvaluatorTests
{
    private static TestDefinition Test(string method, double? min, double? max, params (string Id, double? Nominal)[] inputs) => new()
    {
        Id = "t", Name = "Test", Method = method, Decimals = 2, Limits = new TestLimits { Min = min, Max = max },
        Inputs = inputs.Select(i => new TestInput { Id = i.Id, Label = i.Id, Nominal = i.Nominal }).ToList()
    };

    private static Dictionary<string, string?> Values(params (string Key, string? Value)[] values) =>
        values.ToDictionary(v => v.Key, v => v.Value, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void Each_method_works_out_its_result_and_status()
    {
        TestEnvironment.UseInvariantNumbers();

        var kvp = Test(TestMethods.PercentError, -5, 5, ("a", 80), ("b", 100));
        var r = TestEvaluator.Evaluate(kvp, Values(("a", "82"), ("b", "94")));
        Assert.Equal(-6, r.Value!.Value, 6);                                  // worst error keeps its sign
        Assert.Equal(TestStatus.Fail, r.Status);
        Assert.Equal(TestStatus.Pass, TestEvaluator.Evaluate(kvp, Values(("a", "82"), ("b", "104"))).Status);
        // A changed target replaces the protocol's.
        Assert.Equal(TestStatus.Pass, TestEvaluator.Evaluate(kvp, Values(("a", "82"), ("b", "94"), ("b:target", "95"))).Status);

        var water = Test(TestMethods.Deviation, -7, 7, ("w", 0));
        Assert.Equal(-3.5, TestEvaluator.Evaluate(water, Values(("w", "-3.5"))).Value);

        var cov = Test(TestMethods.Cov, null, 0.05, ("1", 1), ("2", 1), ("3", 1));
        var c = TestEvaluator.Evaluate(cov, Values(("1", "1.0"), ("2", "1.1"), ("3", "0.9")));
        Assert.Equal(0.1, c.Value!.Value, 6);
        Assert.Equal(TestStatus.Fail, c.Status);

        var lin = Test(TestMethods.Linearity, null, 0.1, ("10", 10), ("20", 20));
        var l = TestEvaluator.Evaluate(lin, Values(("10", "0.45"), ("20", "1.0")));   // 0.045 vs 0.05 per mAs
        Assert.Equal((0.05 - 0.045) / (0.05 + 0.045), l.Value!.Value, 6);
        Assert.Equal(TestStatus.Pass, l.Status);

        var hvl = Test(TestMethods.Value, 2.9, null, ("h", 3.4));
        Assert.Equal(TestStatus.Fail, TestEvaluator.Evaluate(hvl, Values(("h", "2.84"))).Status);
        Assert.Equal(TestStatus.Pass, TestEvaluator.Evaluate(hvl, Values(("h", "2.904"))).Status);   // rounds to 2.90
        Assert.Equal(TestStatus.Incomplete, TestEvaluator.Evaluate(hvl, Values(("h", "abc"))).Status);
        Assert.Equal(TestStatus.NotPerformed, TestEvaluator.Evaluate(hvl, Values(), notPerformed: true).Status);

        var checklist = Test(TestMethods.Checklist, null, null, ("x", null), ("y", null));
        Assert.Equal(TestStatus.Incomplete, TestEvaluator.Evaluate(checklist, Values(("x", "Pass"))).Status);
        Assert.Equal(TestStatus.Pass, TestEvaluator.Evaluate(checklist, Values(("x", "Pass"), ("y", "N/A"))).Status);
        Assert.Equal(TestStatus.Fail, TestEvaluator.Evaluate(checklist, Values(("x", "Fail"), ("y", "Pass"))).Status);
        Assert.Null(TestEvaluator.Evaluate(checklist, Values(("x", "Pass"), ("y", "Pass"))).Value);

        Assert.Equal(TestStatus.Fail, TestStatus.Overall(new[] { TestStatus.Pass, TestStatus.Fail, TestStatus.Incomplete }));
        Assert.Equal(TestStatus.Incomplete, TestStatus.Overall(new[] { TestStatus.Pass, TestStatus.Incomplete }));
        Assert.Equal(TestStatus.Pass, TestStatus.Overall(new[] { TestStatus.Pass, TestStatus.NotPerformed }));
        Assert.Equal("≥ 2.90 mm Al", TestFormat.Limits(2.9, null, 2, "mm Al"));
        Assert.Equal("≤ 0.05", TestFormat.Limits(null, 0.05, 2, null));
    }
}

public class TestSessionStorageTests
{
    [Fact]
    public void Sessions_save_reload_update_the_unit_and_delete()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var draft = TestingTestData.CompleteSession(unit, new DateTime(2026, 1, 10), status: TestSession.Draft);
        Assert.Null(EquipmentManager.GetUnit(unit.id!.Value)!.LastTested);        // drafts don't count
        Assert.Empty(TestManager.GetResults(new[] { unit.id!.Value }));

        var complete = TestingTestData.CompleteSession(unit, new DateTime(2026, 2, 20));
        var reloaded = TestManager.GetSession(complete.Id!.Value)!;
        Assert.Equal(complete.Results.Count, reloaded.Results.Count);
        Assert.Equal(TestStatus.Pass, reloaded.OverallResult);
        Assert.Equal(complete.Results[0].Inputs.OrderBy(kv => kv.Key), reloaded.Results[0].Inputs.OrderBy(kv => kv.Key));
        Assert.Equal(new DateTime(2026, 2, 20), reloaded.TestDate);

        var stored = EquipmentManager.GetUnit(unit.id!.Value)!;
        Assert.Equal(new DateTime(2026, 2, 20), stored.LastTested);
        Assert.Equal(TestStatus.Pass, stored.CurrentStatus);
        Assert.Equal(2, TestManager.GetSessions(unit.id!.Value).Count);
        Assert.Equal(complete.Results.Count, TestManager.GetResults(new[] { unit.id!.Value }).Count);

        // Editing replaces the results.
        reloaded.Results.RemoveAt(0);
        TestManager.SaveSession(reloaded);
        Assert.Equal(complete.Results.Count - 1, TestManager.GetSession(complete.Id!.Value)!.Results.Count);

        TestManager.DeleteSession(complete.Id!.Value);
        Assert.Null(EquipmentManager.GetUnit(unit.id!.Value)!.LastTested);
        TestManager.DeleteSession(draft.Id!.Value);
        Assert.Empty(TestManager.GetSessions(unit.id!.Value));

        // Deleting a unit deletes its tests.
        TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
        EquipmentManager.DeleteUnit(unit.id);
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT (SELECT COUNT(*) FROM TestSessions) + (SELECT COUNT(*) FROM TestResults)";
        Assert.Equal(0L, (long)cmd.ExecuteScalar()!);
    }

    [Fact]
    public void Older_databases_gain_the_reference_model_link_and_units_are_linked_by_make_and_model()
    {
        var path = Path.Combine(TestEnvironment.Root, $"old_{Guid.NewGuid():N}.db");
        var previous = GlobalConfig.dbLocation_test;
        GlobalConfig.currentUser = null;
        GlobalConfig.dbLocation_test = path;
        try
        {
            using (var c = new SqliteConnection(GlobalConfig.ConnectionString))
            {
                c.Open();
                using var cmd = c.CreateCommand();
                cmd.CommandText = """
                                  CREATE TABLE Units (ID INTEGER PRIMARY KEY AUTOINCREMENT, SiteID TEXT NOT NULL, Modality TEXT NOT NULL,
                                      Make TEXT NOT NULL, Model TEXT NOT NULL, SerialNumber TEXT NOT NULL, ModelNumber TEXT, LocalID TEXT,
                                      Department TEXT, Photopath TEXT, Room TEXT, LastTested DATETIME, CurrentStatus TEXT, Notes TEXT, Owner TEXT);
                                  CREATE TABLE ReferenceUnitModels (ID INTEGER PRIMARY KEY AUTOINCREMENT, Modality TEXT NOT NULL, Make TEXT NOT NULL,
                                      Model TEXT NOT NULL, UnitType TEXT, Data TEXT, Notes TEXT, CreatedDate TEXT, ModifiedDate TEXT);
                                  INSERT INTO ReferenceUnitModels (Modality, Make, Model) VALUES ('CT', 'GE', 'Revolution');
                                  INSERT INTO Units (SiteID, Modality, Make, Model, SerialNumber) VALUES ('1', 'CT', ' ge ', 'REVOLUTION', 'A');
                                  INSERT INTO Units (SiteID, Modality, Make, Model, SerialNumber) VALUES ('1', 'CT', 'Canon', 'Aquilion', 'B');
                                  """;
                cmd.ExecuteNonQuery();
            }

            DatabaseSchema.EnsureCreated();
            var units = EquipmentManager.GetUnits();
            Assert.Equal(1, units.Single(u => u.SerialNumber == "A").ReferenceModelID);
            Assert.Null(units.Single(u => u.SerialNumber == "B").ReferenceModelID);
            DatabaseSchema.EnsureCreated();                                          // safe to run again
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            GlobalConfig.dbLocation_test = previous;
        }
    }

    [Fact]
    public void Reference_models_in_use_cannot_be_deleted_and_renames_reach_their_units()
    {
        using var db = TestDatabase.Create();
        var site = TestingTestData.AddSite("Link Site");
        var id = TestingTestData.AddReferenceModel(ModalityGroup.CT, Modalities.CT, "GE", "Revolution");
        var unit = TestingTestData.AddUnit(site, Modalities.CT, "GE", "Revolution", "CT-L1", id);
        Assert.Equal(1, ReferenceDataManager.CountLinkedUnits(id));
        Assert.Throws<InvalidOperationException>(() => ReferenceDataManager.DeleteReferenceModel(id));

        var model = ReferenceDataManager.GetReferenceModel(id)!;
        model.Model = "Revolution EVO";
        ReferenceDataManager.UpdateReferenceModel(model);
        Assert.Equal("Revolution EVO", EquipmentManager.GetUnit(unit.id!.Value)!.Model);

        EquipmentManager.DeleteUnit(unit.id);
        ReferenceDataManager.DeleteReferenceModel(id);
        Assert.Null(ReferenceDataManager.GetReferenceModel(id));
    }
}

public class TestStatisticsTests
{
    [Fact]
    public void Z_scores_compare_a_unit_with_its_fleet()
    {
        var fleet = TestStatistics.Summarize(new[]
        {
            new ResultPoint(1, 1, new DateTime(2026, 1, 1), "x", "X", null, "value", 10, null, 1, TestStatus.Pass, null, null),
            new ResultPoint(2, 2, new DateTime(2026, 1, 1), "x", "X", null, "value", 12, null, 1, TestStatus.Pass, null, null),
            new ResultPoint(3, 3, new DateTime(2026, 1, 1), "x", "X", null, "value", 14, null, 1, TestStatus.Pass, null, null)
        }).Single();
        Assert.Equal(12, fleet.Mean);
        Assert.Equal(2, fleet.StandardDeviation!.Value, 6);
        Assert.Equal(1, TestStatistics.ZScore(14, fleet)!.Value, 6);
        Assert.Null(TestStatistics.ZScore(null, fleet));
        Assert.Equal(3, fleet.Units);
        Assert.Equal("14.0", fleet.LatestText);
    }
}

public class TestingViewModelTests
{
    [AvaloniaFact]
    public void The_unit_editor_offers_only_reference_models_of_the_chosen_modality()
    {
        using var db = TestDatabase.Create();
        var siteId = TestingTestData.AddSite("Editor Site");
        var site = EquipmentManager.GetSite(siteId)!;
        var ysio = TestingTestData.AddReferenceModel(ModalityGroup.XRay, Modalities.XRayRoom, "Siemens", "Ysio Max");
        TestingTestData.AddReferenceModel(ModalityGroup.XRay, Modalities.XRayPortable, "Siemens", "Mobilette Elara Max");
        TestingTestData.AddReferenceModel(ModalityGroup.XRay, Modalities.XRayPortable, "GE", "AMX Navigate");
        TestingTestData.AddReferenceModel(ModalityGroup.CT, Modalities.CT, "GE", "Revolution");

        var editor = new UnitEditorViewModel(new DialogManager(), site);
        Assert.Empty(editor.MakeOptions);
        Assert.Contains("Choose a modality", editor.ReferenceHint);

        editor.Modality = Modalities.XRayPortable;
        Assert.Equal(new[] { "GE", "Siemens" }, editor.MakeOptions);
        editor.Make = "siemens";                                           // matched to the listed spelling
        Assert.Equal("Siemens", editor.Make);
        Assert.Equal(new[] { "Mobilette Elara Max" }, editor.ModelOptions);

        editor.Modality = Modalities.XRayRoom;
        Assert.Equal(new[] { "Siemens" }, editor.MakeOptions);
        Assert.Equal(new[] { "Ysio Max" }, editor.ModelOptions);
        editor.Modality = Modalities.MRI;
        Assert.Null(editor.Make);                                          // no MRI models
        Assert.Contains("No MRI reference models", editor.ReferenceHint);

        editor.Modality = Modalities.XRayRoom;
        editor.Make = "Siemens";
        editor.Model = "Ysio Max";
        editor.SerialNumber = "SN-NEW";
        editor.SaveCommand.Execute(null);
        Assert.False(editor.HasValidationMessage, editor.ValidationMessage);
        var saved = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-NEW");
        Assert.Equal(ysio, saved.ReferenceModelID);

        var duplicate = new UnitEditorViewModel(new DialogManager(), site)
        {
            Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio Max", SerialNumber = "SN-NEW"
        };
        duplicate.SaveCommand.Execute(null);
        Assert.Contains("already exists", duplicate.ValidationMessage);

        // An older unit whose make and model aren't in Resources keeps them when edited.
        var legacy = TestingTestData.AddUnit(siteId, Modalities.XRayRoom, "Philips", "DigitalDiagnost", "SN-OLD", null);
        var edit = new UnitEditorViewModel(new DialogManager(), site, legacy);
        Assert.Equal("Philips", edit.Make);
        Assert.Contains("aren't in the Resources", edit.ReferenceHint);
        edit.Room = "7";
        edit.SaveCommand.Execute(null);
        Assert.False(edit.HasValidationMessage, edit.ValidationMessage);
        Assert.Equal("7", EquipmentManager.GetUnit(legacy.id!.Value)!.Room);
    }

    [AvaloniaFact]
    public async Task The_test_dialog_works_out_results_as_readings_are_entered_and_saves_them()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        TestEnvironment.UseInvariantNumbers();
        var (site, unit) = db.AddSiteAndUnit();
        var (assignment, resolved) = TestingTestData.Resolve(unit);
        var dialog = new DialogManager();
        var editor = new TestSessionEditorViewModel(dialog, site, unit, resolved, TestingTestData.NewSession(unit, assignment));
        Assert.Equal(resolved.TestList.Count, editor.Tests.Count);
        Assert.Equal(resolved.TestList.Count, editor.Summary.IncompleteCount);
        Assert.True(editor.Tests[0].IsFirstInSection);

        var hvl = editor.Tests.Single(t => t.Definition.Id == "hvl");
        hvl.Inputs[0].Value = "2.5";
        Assert.Equal(TestStatus.Fail, hvl.Status);
        hvl.Inputs[0].Value = "3.3";
        Assert.Equal(TestStatus.Pass, hvl.Status);
        Assert.Equal("3.30 mm Al", hvl.ResultText);
        hvl.Inputs[0].Value = "abc";
        Assert.True(hvl.Inputs[0].IsInvalid);
        hvl.Inputs[0].Value = "3.3";

        var kvp = editor.Tests.Single(t => t.Definition.Id == "kvpAccuracy");
        Assert.Equal("60", kvp.Inputs[0].Target);                     // pre-filled from the protocol
        foreach (var input in kvp.Inputs) input.Value = input.Target;
        Assert.Equal(TestStatus.Pass, kvp.Status);

        var checklist = editor.Tests.First(t => t.IsChecklist);
        foreach (var input in checklist.Inputs) input.Value = TestStatus.ItemPass;
        Assert.Equal(TestStatus.Pass, checklist.Status);
        editor.Tests.Single(t => t.Definition.Id == "timerAccuracy").NotPerformed = true;
        Assert.Equal(3, editor.Summary.PassCount);
        Assert.Equal(1, editor.Summary.NotPerformedCount);

        // The walkthrough link jumps to the test's walkthrough.
        (int Tab, int Index)? scrolled = null;
        editor.ScrollRequested += (tab, index) => scrolled = (tab, index);
        hvl.ShowWalkthroughCommand.Execute(null);
        Assert.Equal(TestSessionEditorViewModel.WalkthroughTab, editor.SelectedTabIndex);
        Assert.Equal((TestSessionEditorViewModel.WalkthroughTab, hvl.Index), scrolled);
        editor.Walkthrough[hvl.Index].BackToTestCommand.Execute(null);
        Assert.Equal(TestSessionEditorViewModel.TestsTab, editor.SelectedTabIndex);

        // The date picker cleared: the save says the date is required. Picked again, it is stored as yyyy-MM-dd.
        editor.TestDate = null;
        editor.SaveDraftCommand.Execute(null);
        Assert.Equal("Required: Test date", editor.ValidationMessage);
        editor.TestDate = new DateTime(2026, 4, 2);
        Assert.Equal("2026-04-02", editor.TestDateText);
        editor.SaveDraftCommand.Execute(null);
        Assert.False(editor.HasValidationMessage, editor.ValidationMessage);
        var saved = TestManager.GetSession(editor.Result!.Id!.Value)!;
        Assert.Equal(TestSession.Draft, saved.Status);
        Assert.Equal(new DateTime(2026, 4, 2), saved.TestDate);
        Assert.Equal("3.3", saved.Results.Single(r => r.TestId == "hvl").Inputs["hvl"]);
        Assert.Equal(TestStatus.NotPerformed, saved.Results.Single(r => r.TestId == "timerAccuracy").Status);
        Assert.DoesNotContain(saved.Results.Single(r => r.TestId == "kvpAccuracy").Inputs.Keys, k => k.EndsWith(":target"));

        // Reopened, the readings are back.
        var stamped = ReleaseManager.AssignmentFor(saved)!;
        var reopened = new TestSessionEditorViewModel(dialog, site, unit, stamped.Resolved!, saved);
        Assert.Equal("3.3", reopened.Tests.Single(t => t.Definition.Id == "hvl").Inputs[0].Value);
        Assert.True(reopened.Tests.Single(t => t.Definition.Id == "timerAccuracy").NotPerformed);
        Assert.False(reopened.IsNew);

        var pdf = await TestReportService.GeneratePdfAsync(site, unit, reopened.BuildSession(TestSession.Complete), new Olympus_2.Services.Reporting.RenderOptions(), CancellationToken.None);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
    }

    [AvaloniaFact]
    public void Walkthrough_notes_for_the_units_make_are_picked_out()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();                       // Siemens
        var (assignment, resolved) = TestingTestData.Resolve(unit);
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, resolved, TestingTestData.NewSession(unit, assignment));
        var kvp = editor.Walkthrough.Single(w => w.Test.Definition.Id == "kvpAccuracy");
        Assert.Empty(kvp.UnitNotes);                                  // the Siemens note is for the Ysio Max only
        Assert.NotEmpty(kvp.OtherNotes);

        unit.Model = "Ysio Max";
        (assignment, resolved) = TestingTestData.Resolve(unit);
        editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, resolved, TestingTestData.NewSession(unit, assignment));
        Assert.Single(editor.Walkthrough.Single(w => w.Test.Definition.Id == "kvpAccuracy").UnitNotes);
        Assert.Equal(1, editor.Walkthrough[0].Steps[0].Number);
        Assert.True(editor.Walkthrough[0].Steps[0].HasText);
    }

    [AvaloniaFact]
    public void Clients_get_a_read_only_dialog()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        var (assignment, resolved) = TestingTestData.Resolve(unit);
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, resolved, TestingTestData.NewSession(unit, assignment),
            readOnly: true);
        Assert.True(editor.IsReadOnly);
        editor.CompleteCommand.Execute(null);
        Assert.Null(editor.Result);
        Assert.Empty(TestManager.GetSessions(unit.id!.Value));
    }

    [AvaloniaFact]
    public void Unit_tabs_show_sessions_performance_and_the_comparison_with_its_model()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var siteA =TestingTestData.AddSite("Site A");
        var siteB = TestingTestData.AddSite("Site B");
        var model = TestingTestData.AddReferenceModel(ModalityGroup.CT, Modalities.CT, "GE", "Revolution");
        var unit = TestingTestData.AddUnit(siteA, Modalities.CT, "GE", "Revolution", "CT-A", model);
        var other = TestingTestData.AddUnit(siteB, Modalities.CT, "GE", "Revolution", "CT-B", model);
        TestingTestData.CompleteSession(unit, new DateTime(2025, 6, 1), scale: 1.05);
        TestingTestData.CompleteSession(unit, new DateTime(2026, 6, 1), scale: 1.05);
        TestingTestData.CompleteSession(other, new DateTime(2026, 6, 1), scale: 0.95);

        string? message = null;
        var testing = new UnitTestingViewModel(new DialogManager(), readOnly: false, (_, m, _) => message = m);
        testing.Load(unit, EquipmentManager.GetSite(siteA));
        Assert.True(testing.CanAddTest);
        Assert.Equal(2, testing.SessionCount);
        Assert.Empty(testing.PerformanceTests);                       // worked out when the tab opens

        testing.ActiveTab = UnitTestingViewModel.PerformanceTab;
        Assert.NotEmpty(testing.PerformanceTests);
        Assert.Equal("2", testing.PerformanceTiles[0].Value);
        Assert.NotNull(testing.SelectedChartTest);
        Assert.NotEmpty(testing.HistorySeries);

        testing.ActiveTab = UnitTestingViewModel.ComparisonTab;
        Assert.False(testing.ShowComparisonMessage, testing.ComparisonMessage);
        Assert.NotEmpty(testing.ComparisonRows);
        Assert.Contains("2 units", testing.ComparisonSummary);
        Assert.Contains("2 sites", testing.ComparisonSummary);
        var noise = testing.ComparisonRows.Single(r => r.TestId == "noise");
        Assert.True(noise.Unit.Mean > noise.Fleet.Mean);
        Assert.NotEmpty(testing.DeviationSeries);
        Assert.NotEmpty(testing.TrendSeries);

        // An unlinked unit is told why there is no comparison.
        var loose = TestingTestData.AddUnit(siteA, Modalities.CT, "Canon", "Aquilion", "CT-C", null);
        testing.Load(loose, EquipmentManager.GetSite(siteA));
        Assert.Contains("isn't linked", testing.ComparisonMessage);

        // Clients see completed sessions only and can't start one.
        TestingTestData.CompleteSession(unit, new DateTime(2026, 9, 1), status: TestSession.Draft);
        var client = new UnitTestingViewModel(new DialogManager(), readOnly: true, (_, _, _) => { });
        client.Load(unit, EquipmentManager.GetSite(siteA));
        Assert.False(client.CanAddTest);
        Assert.Equal(2, client.SessionCount);
        Assert.Null(message);
    }

    [AvaloniaFact]
    public void The_site_summary_compares_every_unit_of_a_modality()
    {
        using var db = TestDatabase.Create();
        var siteId = TestingTestData.AddSite("Summary Site");
        var a = TestingTestData.AddUnit(siteId, Modalities.XRayRoom, "Siemens", "Ysio Max", "XR-A", null);
        var b = TestingTestData.AddUnit(siteId, Modalities.XRayRoom, "Carestream", "DRX", "XR-B", null);
        TestingTestData.AddUnit(siteId, Modalities.CT, "GE", "Revolution", "CT-X", null);
        TestingTestData.CompleteSession(a, new DateTime(2026, 1, 1));
        TestingTestData.CompleteSession(b, new DateTime(2026, 2, 1), scale: 0.8);

        var site = EquipmentManager.GetSite(siteId)!;
        var summary = new SiteSummaryViewModel(new DialogManager(), site, EquipmentManager.GetUnits());
        Assert.Equal(new[] { Modalities.XRayRoom, Modalities.CT }, summary.ModalityOptions);
        Assert.Equal(Modalities.XRayRoom, summary.SelectedModality);
        Assert.True(summary.HasResults);
        Assert.Equal("2", summary.Tiles[0].Value);
        Assert.Equal(4 + 2, summary.TableSource!.Columns.Count);       // test, limits, site, within limits + one per unit
        Assert.NotEmpty(summary.TestSeries);
        Assert.Single(summary.PassRateSeries);

        summary.SelectedModality = Modalities.CT;
        Assert.False(summary.HasResults);
        Assert.True(summary.ShowNoResults);
    }

    [Fact]
    public void Demonstration_data_is_added_once_and_removed_cleanly()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var real = TestingTestData.AddSite("Real Hospital");
        var mine = TestingTestData.AddUnit(real, Modalities.CT, "GE HealthCare", "Revolution EVO", "REAL-1", null);
        // A reference model someone already has: the demonstration uses it and fills only its blank capability fields.
        var ysio = ReferenceDataManager.AddReferenceModel(new ReferenceModel
            { Modality = ModalityGroup.XRay, Make = "Siemens Healthineers", Model = "Ysio Max", UnitType = Modalities.XRayRoom, ["maxKvp"] = "150" });

        var added = DemoDataService.Add(new DateTime(2026, 11, 6), includeImages: false);
        Assert.True(added.Units >= 15, added.Message);
        Assert.True(added.Sessions > added.Units * 2, added.Message);
        Assert.Equal(2, added.Extras!.Facilities);   // the facilities of the original 17 units (the whole fleet: DemoDataFleetTests)
        Assert.True(DemoDataService.IsInstalled());
        Assert.NotNull(EquipmentManager.GetUnit(mine.id!.Value)!.ReferenceModelID);   // linked to the demo model
        var model = ReferenceDataManager.GetReferenceModel(ysio)!;
        Assert.Equal("Yes", model["aecWall"]);
        Assert.Equal("150", model["maxKvp"]);
        var demoUnits = EquipmentManager.GetUnits().Where(u => u.SerialNumber!.StartsWith("DEMO-")).ToList();
        Assert.All(demoUnits, u => Assert.NotNull(GlobalConfig.ResolveAssetFileIn(u.PhotoPath, GlobalConfig.assetsRoot)));
        Assert.Contains(demoUnits, u => u.ReferenceModelID == ysio);
        Assert.Equal(3, EquipmentManager.GetSites().Count);
        Assert.Equal(0, DemoDataService.Add(new DateTime(2026, 11, 6), includeImages: false).Units);   // already there
        Assert.Equal(3, EquipmentManager.GetSites().Count);

        var ct = EquipmentManager.GetUnits().First(u => u.SerialNumber == "DEMO-CT-401");
        var results = TestManager.GetResults(new[] { ct.id!.Value });
        Assert.Contains(results, r => r.TestId == "waterHu" && r.Value is not null);
        Assert.Contains(results, r => r.Status == TestStatus.Pass);

        Assert.Equal(0, added.ImageSeries);

        var photos = demoUnits.Select(u => GlobalConfig.ResolveAssetFileIn(u.PhotoPath, GlobalConfig.assetsRoot)!).Distinct().ToList();
        var removed = DemoDataService.Remove();
        Assert.Equal(added.Units, removed.Units);
        Assert.False(DemoDataService.IsInstalled());
        var models = ReferenceDataManager.GetReferenceModels();
        Assert.Equal(ysio, Assert.Single(models).Id);                                       // kept, with only its own value
        Assert.Null(models[0]["aecWall"]);
        Assert.Equal("150", models[0]["maxKvp"]);
        Assert.Equal("Real Hospital", Assert.Single(EquipmentManager.GetSites()).Name);    // the facilities went, the real site stayed
        Assert.All(photos, p => Assert.False(File.Exists(p)));
        var survivor = EquipmentManager.GetUnit(mine.id!.Value)!;
        Assert.Null(survivor.ReferenceModelID);                                             // other units are kept, unlinked
        Assert.Equal("Revolution EVO", survivor.Model);
    }

    [AvaloniaFact]
    public void The_general_resources_tab_has_its_own_kinds_and_no_reference_models()
    {
        using var db = TestDatabase.Create();
        ReferenceDataManager.AddResource(new ResourceItem
        {
            Modality = ModalityGroup.General, SubType = "Shielding", Title = "NCRP Report No. 147", Url = "https://ncrponline.org"
        });
        var general = new ResourceViewModel().Tabs.Single(t => t.IsGeneral);
        Assert.Equal(new[] { ResourceViewModel.ResourcesView }, general.ViewOptions);
        Assert.True(general.IsResourcesView);
        Assert.False(general.HasViewChoice);
        Assert.Equal(1, general.ResourceCount);
        Assert.Contains("Company Document", general.SubTypeFilterOptions);
        general.SelectedView = ResourceViewModel.ModelsView;              // ignored: General has no models
        Assert.True(general.IsResourcesView);
        Assert.Contains("Dosimetry", new ResourceEditorViewModel(new DialogManager(), ModalityGroup.General, null).SubTypeOptions);
        Assert.Throws<ArgumentException>(() => ReferenceDataManager.AddReferenceModel(
            new ReferenceModel { Modality = ModalityGroup.General, Make = "A", Model = "B" }));
    }

    [AvaloniaFact]
    public void The_testing_views_render()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        TestingTestData.CompleteSession(unit, new DateTime(2025, 6, 1));
        TestingTestData.CompleteSession(unit, new DateTime(2026, 6, 1));
        var (assignment, resolved) = TestingTestData.Resolve(unit);

        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, resolved, TestingTestData.NewSession(unit, assignment));
        var window = new Window { Width = 1400, Height = 1100, Content = new TestSessionEditorView { DataContext = editor } };
        window.Show();
        for (var tab = 0; tab < 3; tab++)
        {
            editor.SelectedTabIndex = tab;
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(window.CaptureRenderedFrame());
        }

        editor.Tests[^1].ShowWalkthroughCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(window.CaptureRenderedFrame());
        window.Close();

        var summary = new SiteSummaryViewModel(new DialogManager(), site, new[] { unit });
        var summaryWindow = new Window { Width = 1400, Height = 1100, Content = new SiteSummaryView { DataContext = summary } };
        summaryWindow.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(summaryWindow.CaptureRenderedFrame());
        summaryWindow.Close();

        var manager = new EquipmentManagerViewModel();
        var managerWindow = new Window { Width = 1600, Height = 1000, Content = new EquipmentManagerView { DataContext = manager } };
        managerWindow.Show();
        manager.SelectSite(GroupedRows.Items(manager.SiteGroups).First().SiteID);
        manager.OpenSelectedSiteCommand.Execute(null);   // leave the site picker for the unit tabs
        manager.SelectUnit(GroupedRows.Items(manager.UnitGroups).First().id);
        for (var tab = 0; tab < 5; tab++)
        {
            manager.SelectedUnitTabIndex = tab;
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(managerWindow.CaptureRenderedFrame());
        }

        Assert.True(manager.Testing.HasPerformance);
        managerWindow.Close();

        var unitEditor = new UnitEditorViewModel(new DialogManager(), site, unit);
        var editorWindow = new Window { Width = 1200, Height = 900, Content = new UnitEditorView { DataContext = unitEditor } };
        editorWindow.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(editorWindow.CaptureRenderedFrame());
        editorWindow.Close();
    }
}
