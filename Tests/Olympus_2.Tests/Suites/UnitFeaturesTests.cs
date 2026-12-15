using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Suites;

/// <summary>Unit features (Q11): what a unit lacks makes its tests Not applicable, with the reason and no note.</summary>
public class UnitFeaturesTests
{
    private static SuiteTest Test(string id, string name, string? when = null, string? applies = null) => new()
    {
        Id = id, Name = name, Section = "Section", Formula = "{x}", When = when, Applies = applies,
        Limits = new SuiteLimits { Min = "0", Max = "100" }, Inputs = { new SuiteInput { Id = "x", Label = "Reading" } }
    };

    private static SuiteDefinition Suite(params SuiteTest[] tests) => new() { Tests = tests.ToList() };

    private static readonly SuiteDefinition Room = Suite(
        Test("kvp", "kVp Accuracy"), Test("wall", "Wall AEC Balance", applies: "{unit.aecWall}"), Test("table", "Table AEC Balance", when: "{unit.aecTable}"),
        Test("large", "Large Focal Spot Resolution"), Test("dap", "DAP Accuracy", applies: "{unit.kapMeter} != \"None\""));

    private static Units RoomUnit(string? features) => new() { Modality = Modalities.XRayRoom, Make = "GE", Model = "A", Features = features };

    private static IReadOnlyDictionary<string, string> Reasons(string? features, SuiteDefinition? suite = null)
    {
        var unit = RoomUnit(features);
        return UnitFeatures.Reasons(UnitFeatures.Overlay(UnitAttributeReader.ValuesFor(unit, null), unit), unit, suite ?? Room);
    }

    [Fact]
    public void A_unit_with_no_answers_changes_nothing() => Assert.Empty(Reasons(null));

    [Fact]
    public void Each_missing_feature_gives_its_tests_the_reason()
    {
        var reasons = Reasons("aecTable=no;aecWall=yes;dapMeter=no;dualFocus=no");
        Assert.Equal(new[] { "dap", "large", "table" }, reasons.Keys.Order());
        Assert.Equal("no dual focal spot", reasons["large"]);
        Assert.Equal("no DAP meter", reasons["dap"]);
        Assert.Equal("no AEC on the table", reasons["table"]);
    }

    [Fact]
    public void With_no_AEC_anywhere_a_general_AEC_test_does_not_apply()
    {
        var suite = Suite(Test("aec", "AEC Reproducibility"));
        Assert.Empty(Reasons("aecTable=no;aecWall=yes", suite));
        Assert.Equal("no AEC", Assert.Single(Reasons("aecTable=no;aecWall=no", suite)).Value);
    }

    [Theory]
    [InlineData("tomosynthesis", "AEC Function Performance (Tomosynthesis)", true)]
    [InlineData("spect", "SPECT Tomographic Uniformity", true)]
    [InlineData("tomosynthesis", "SPECT Tomographic Uniformity", false)]
    [InlineData("magnification", "AEC Function Performance (Contact and Magnification)", false)]
    [InlineData("aecTable", "Setup and Table Position Accuracy", false)]
    public void A_name_is_matched_only_when_it_is_about_the_feature(string key, string name, bool expected) =>
        Assert.Equal(expected, Modalities.All.SelectMany(m => UnitFeatures.For(m, null)).First(f => f.Key == key).NamesTest(name));

    [Fact]
    public void A_condition_field_with_no_known_feature_becomes_a_tick_of_its_own()
    {
        var feature = UnitFeatures.For(Modalities.XRayRoom, new[] { Test("t", "Timer", applies: "{unit.selectableTimer}") }).Last();
        Assert.Equal(("selectableTimer", "Selectable exposure time", "no selectable exposure time"), (feature.Key, feature.Label, feature.Missing));
    }

    [Fact]
    public void The_snapshot_keeps_the_reasons_whatever_happens_to_the_unit_later()
    {
        var unit = RoomUnit("aecTable=no;dualFocus=no");
        var attributes = UnitFeatures.Apply(UnitFeatures.Overlay(UnitAttributeReader.ValuesFor(unit, null), unit), unit, Room);
        var snapshot = UnitAttributeReader.ToSnapshot(attributes, UnitAttributeReader.UsedKeys(Room));
        var stored = UnitAttributeReader.FromSnapshot(snapshot, unit.Modality);

        var resolved = SuiteResolver.Resolve(Room, "GE", "A", stored);
        var results = SuiteTestEvaluator.EvaluateSuite(resolved.TestList, resolved.Constants,
            new Dictionary<string, IReadOnlyDictionary<string, string?>>(), unit: stored, leftOut: resolved.LeftOutIds.ToList()).ToDictionary(r => r.TestId);
        Assert.Contains(resolved.TestList, t => t.Id == "table");   // its condition is false, but it stays listed with the reason
        Assert.Equal("no AEC on the table", results["table"].MissingFeature);
        Assert.Equal(TestStatus.NotPerformed, results["large"].Evaluation.Status);
        Assert.Null(results["kvp"].MissingFeature);
    }

    [Fact]
    public void An_untouched_tick_is_not_stored_and_a_changed_one_is()
    {
        var row = new UnitFeatureRow(UnitFeatures.For(Modalities.XRayRoom, null)[0], null, null, new[] { "Wall AEC Balance" });
        Assert.True(row.Has);
        Assert.Null(row.Answer);
        row.Has = false;
        Assert.False(row.Answer);
        Assert.Equal("Not applicable: Wall AEC Balance", row.Effect);
    }

    [AvaloniaFact]
    public void The_testing_dialog_hides_them_says_why_and_stores_them_without_a_note()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            unit.Features = "dualFocus=no";
            Assert.True(EquipmentManager.EditUnit(unit));
            var editor = Open(site, EquipmentManager.GetUnit(unit.id!.Value)!, Suite(Test("a", "CT Number"), Test("b", "Large Focal Spot Resolution")));
            var missing = editor.Tests[1];

            Assert.False(missing.IsShownInReview);
            Assert.Equal("1 test doesn't apply to this unit: no dual focal spot. No note is needed.", editor.MissingFeatureSummary);
            editor.ShowMissingFeatureTests = true;
            Assert.True(missing.IsShownInReview);
            Assert.Equal("N/A · no dual focal spot", missing.MissingFeatureText);

            editor.Tests[0].Inputs[0].Value = "1";
            editor.CompleteCommand.Execute(null);
            var saved = TestManager.GetSession(TestManager.GetSessions(unit.id.Value).Single().Id!.Value)!;
            var row = saved.Results.Single(r => r.TestId == "b");
            Assert.Equal(("no dual focal spot", TestStatus.NotPerformed), (row.MissingFeature, row.Status));
            Assert.DoesNotContain(row.Inputs.Keys, k => k.StartsWith(':'));
            Assert.Empty(SignCheck.Find(saved, null));
        }
    }

    [AvaloniaFact]
    public void A_test_with_readings_that_becomes_not_applicable_stays_in_view_is_named_and_needs_a_note()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            unit.Features = "dualFocus=no";   // unticked while the draft held a reading (200 fails)
            var editor = Open(site, unit, Suite(Test("a", "CT Number"), Test("b", "Large Focal Spot Resolution")), s => s.Results[1].Inputs["x"] = "200");
            editor.Tests[0].Inputs[0].Value = "1";
            var entry = editor.Tests[1];
            Assert.Equal("no dual focal spot", entry.MissingFeature);
            Assert.True(entry.IsShownInReview);          // what was entered is never hidden
            Assert.EndsWith("Large Focal Spot Resolution has readings: add a note that says why they don't count.", editor.MissingFeatureSummary);

            editor.CompleteCommand.Execute(null);
            var saved = TestManager.GetSession(TestManager.GetSessions(unit.id!.Value).Single().Id!.Value)!;
            var item = Assert.Single(SignCheck.Find(saved, null));
            Assert.Equal(("b", SignCheck.UnusedReadingsText), (item.TestId, item.ProblemText));

            saved.Results.Single(r => r.TestId == "b").Notes = "Entered on the wrong unit";
            Assert.Empty(SignCheck.Find(saved, null));
            entry.Notes = "Entered on the wrong unit";
            Assert.EndsWith("No note is needed.", editor.MissingFeatureSummary);
        }
    }

    /// <summary>A reading typed on an input page counts like one typed on the card: a failure there is not hidden by an unticked feature.</summary>
    [AvaloniaFact]
    public void Readings_on_an_input_page_the_test_reads_need_the_note_too()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            unit.Features = "dualFocus=no";
            var large = Test("b", "Large Focal Spot Resolution");
            large.Inputs.Clear();
            large.Formula = "{data.spot.width}";
            var suite = Suite(Test("a", "CT Number"), large);
            suite.Pages.Add(new SuitePage { Id = "spot", Name = "Focal spot", Cells = { new() { Id = "width", Label = "Width" }, new() { Id = "other", Label = "Not read by the test" } } });
            var editor = Open(site, unit, suite);
            editor.Tests[0].Inputs[0].Value = "1";
            var page = Assert.Single(editor.InputPages);
            page.Cells[1].Text = "5";
            Assert.EndsWith("No note is needed.", editor.MissingFeatureSummary);

            page.Cells[0].Text = "200";
            var entry = editor.Tests[1];
            Assert.Equal("no dual focal spot", entry.MissingFeature);
            Assert.True(entry.IsShownInReview);
            Assert.EndsWith("Large Focal Spot Resolution has readings: add a note that says why they don't count.", editor.MissingFeatureSummary);

            editor.CompleteCommand.Execute(null);
            var saved = TestManager.GetSession(TestManager.GetSessions(unit.id!.Value).Single().Id!.Value)!;
            Assert.Equal(("b", SignCheck.UnusedReadingsText), Assert.Single(SignCheck.Find(saved, null).Select(i => (i.TestId, i.ProblemText))));
            entry.Notes = "Measured on the wrong unit";
            Assert.EndsWith("No note is needed.", editor.MissingFeatureSummary);
        }
    }

    [AvaloniaFact]
    public void The_unit_features_dialog_warns_before_a_change_hides_a_test_with_readings()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            var dialog = new UnitFeaturesDialogViewModel(new DialogManager(), unit, Suite(Test("b", "Large Focal Spot Resolution")), new HashSet<string> { "b" });
            var row = dialog.Features.Rows.Single(r => r.Feature.Key == "dualFocus");
            Assert.Equal("", row.Warning);
            row.Has = false;
            Assert.Equal("Large Focal Spot Resolution has readings in the open test. They stay, but no longer count, and the test needs a note before signing.", row.Warning);

            // Read in full: a narrow list wraps the line, it does not cut it off.
            var window = new Avalonia.Controls.Window { Width = 500, Height = 900, Content = new Olympus_2.Views.UnitFeaturesList { DataContext = dialog.Features } };
            window.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var line = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Avalonia.Controls.TextBlock>().Single(t => t.Text == row.Warning);
            Assert.True(line.TextLayout.TextLines.Count > 1);
            Assert.True(line.Bounds.Width <= 500);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Start_from_last_brings_no_readings_into_a_test_that_does_not_apply()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            var definition = Suite(Test("a", "CT Number"), Test("b", "Large Focal Spot Resolution"));
            var first = TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", DateTime.Today.AddYears(-1), "Physicist", Assigned(unit, definition));
            foreach (var row in first.Results) (row.Status, row.Inputs["x"]) = (TestStatus.Pass, "5");
            first.Status = TestSession.Complete;
            TestManager.SaveSession(first);
            unit.Features = "dualFocus=no";
            var next = TestSessionFactory.StartFromLast(unit.id.Value, DateTime.Today, "Physicist", Assigned(unit, definition))!;
            Assert.Equal("5", next.Results[0].Inputs["x"]);
            Assert.Equal("no dual focal spot", next.Results[1].MissingFeature);
            Assert.Empty(next.Results[1].Inputs);
        }
    }

    [AvaloniaFact]
    public void The_dialog_of_an_open_test_names_the_tests_of_its_own_suite_version()
    {
        var (db, _, unit) = Setup();
        using (db)
        {
            var dialog = new UnitFeaturesDialogViewModel(new DialogManager(), unit, Suite(Test("b", "Large Focal Spot Resolution")));
            Assert.Equal("1 test needs it: Large Focal Spot Resolution", dialog.Features.Rows.Single(r => r.Feature.Key == "dualFocus").Effect);
        }
    }

    [AvaloniaFact]
    public void Test_it_anyway_lets_this_test_be_entered_and_leaves_the_unit_alone()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            unit.Features = "dualFocus=no";
            EquipmentManager.EditUnit(unit);
            var editor = Open(site, unit, Suite(Test("b", "Large Focal Spot Resolution")));
            Assert.Equal("N/A", Assert.Single(editor.TestGroups).ProgressText);
            editor.Tests[0].TestAnywayCommand.Execute(null);

            Assert.False(editor.Tests[0].IsFeatureMissing);
            Assert.True(editor.Tests[0].IsShownInReview);
            editor.Tests[0].Inputs[0].Value = "2";
            Assert.Equal(TestStatus.Pass, editor.Tests[0].Status);
            Assert.Equal("dualFocus=no", EquipmentManager.GetUnit(unit.id!.Value)!.Features);
        }
    }

    private static TestSessionEditorViewModel Open(Sites site, Units unit, SuiteDefinition definition, Action<TestSession>? before = null)
    {
        var assignment = Assigned(unit, definition);
        var session = TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", DateTime.Today, "Physicist", assignment);
        before?.Invoke(session);
        return new TestSessionEditorViewModel(new DialogManager(), site, unit, assignment.Resolved!, session);
    }

    private static SuiteAssignment Assigned(Units unit, SuiteDefinition definition)
    {
        var attributes = UnitFeatures.Apply(UnitAttributeReader.ValuesFor(unit), unit, definition);
        var resolved = SuiteResolver.Resolve(definition, null, null, attributes);
        return new SuiteAssignment(new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" }, AssignmentSources.Default, null, null, null,
            new TestSuite { Name = "CT annual survey" }, resolved, UnitAttributeReader.ToSnapshot(attributes, UnitAttributeReader.UsedKeys(definition)));
    }
}
