using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Stage B step 5: each walkthrough entry of the testing dialog shows a Calculation block with the typeset formula and the limits; the Tests tab is unchanged.</summary>
public class WalkthroughCalculationTests
{
    private static TestSessionEditorViewModel OpenSeeded(Sites site, Units unit)
    {
        GlobalConfig.currentUser = null;
        var (assignment, resolved) = TestingTestData.Resolve(unit);
        return new TestSessionEditorViewModel(new DialogManager(), site, unit, resolved, TestingTestData.NewSession(unit, assignment));
    }

    private static SuiteAssignment Assignment(SuiteDefinition definition) => new(
        new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
        new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
        AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" },
        SuiteResolver.Resolve(definition, null, null));

    [AvaloniaFact]
    public void A_calculated_test_with_limits_shows_its_formula_and_the_limits_of_the_Tests_tab()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        var (site, unit) = db.AddSiteAndUnit();
        var editor = OpenSeeded(site, unit);

        var entry = editor.Walkthrough.Single(w => w.Test.Definition.Id == "hvl");

        Assert.True(entry.HasCalculation);
        Assert.False(string.IsNullOrWhiteSpace(entry.CalculationFormula));
        Assert.Equal(entry.Test.SuiteTest!.Formula, entry.CalculationFormula);
        Assert.NotNull(entry.CalculationSymbols);
        Assert.False(string.IsNullOrWhiteSpace(entry.Test.LimitText));
        Assert.True(entry.HasCalculationLimits);
        Assert.Equal("Limits: " + entry.Test.LimitText, entry.CalculationLimits);
        Assert.Equal("Result unit: " + entry.Test.Definition.ResultUnit, entry.CalculationResultUnit);
    }

    [AvaloniaFact]
    public void The_limits_line_follows_the_Tests_tab_when_a_reading_changes()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        var (site, unit) = db.AddSiteAndUnit();
        var editor = OpenSeeded(site, unit);
        var test = editor.Tests.Single(t => t.Definition.Id == "hvl");
        var entry = editor.Walkthrough.Single(w => w.Test == test);

        test.Inputs[0].Value = "3.3";

        Assert.Equal("Limits: " + test.LimitText, entry.CalculationLimits);
    }

    [AvaloniaFact]
    public void A_test_with_no_formula_has_no_Calculation_block()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = null;
        var (site, unit) = db.AddSiteAndUnit();
        var definition = new SuiteDefinition
        {
            Tests = new List<SuiteTest>
            {
                new()
                {
                    Id = "calc", Name = "Calculated", Formula = "{x} * 2", ResultUnit = "kV", Decimals = 2,
                    Inputs = { new SuiteInput { Id = "x", Label = "x", Symbol = "x_1" } },
                    Limits = new SuiteLimits { Min = "1", Max = "5" }
                },
                new()
                {
                    Id = "check", Name = "Checklist", Kind = SuiteTest.Checklist,
                    Inputs = { new SuiteInput { Id = "door", Label = "Door interlock" } }
                },
                new()
                {
                    Id = "plain", Name = "Pass or fail", Formula = null, ResultUnit = null,
                    Inputs = { new SuiteInput { Id = "y", Label = "y" } }
                },
                new()
                {
                    Id = "info", Name = "Recorded", Kind = SuiteTest.Informational, Formula = "{z}", ResultUnit = "mGy",
                    Inputs = { new SuiteInput { Id = "z", Label = "z" } }
                }
            }
        };
        var assignment = Assignment(definition);
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, assignment.Resolved!,
            TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", new DateTime(2026, 4, 2), "Tester", assignment));

        Assert.True(editor.Walkthrough.Single(w => w.Test.Definition.Id == "calc").HasCalculation);
        Assert.False(editor.Walkthrough.Single(w => w.Test.Definition.Id == "check").HasCalculation);
        var plain = editor.Walkthrough.Single(w => w.Test.Definition.Id == "plain");
        Assert.False(plain.HasCalculation);
        Assert.Equal(string.Empty, plain.CalculationFormula);

        // A Recorded test has a formula to show but no limits.
        var info = editor.Walkthrough.Single(w => w.Test.Definition.Id == "info");
        Assert.True(info.HasCalculation);
        Assert.False(info.HasCalculationLimits);
        Assert.Equal(string.Empty, info.CalculationLimits);
    }

    [AvaloniaFact]
    public void The_symbols_of_the_formula_come_from_the_inputs_and_suite_constants()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = null;
        var (site, unit) = db.AddSiteAndUnit();
        var definition = new SuiteDefinition
        {
            Constants = { new SuiteConstant { Id = "k", Value = 2.5, Symbol = "k_0" } },
            Tests = new List<SuiteTest>
            {
                new()
                {
                    Id = "calc", Name = "Calculated", Formula = "{x} * {const.k}", ResultUnit = "kV", Decimals = 2,
                    Inputs = { new SuiteInput { Id = "x", Label = "x", Symbol = "x_1" } },
                    Limits = new SuiteLimits { Min = "1", Max = "5" }
                }
            }
        };
        var assignment = Assignment(definition);
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, assignment.Resolved!,
            TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", new DateTime(2026, 4, 2), "Tester", assignment));
        var symbols = editor.Walkthrough.Single().CalculationSymbols;

        Assert.Equal("x_1", symbols.SymbolFor(new Olympus_2.Models.Testing.Suites.Formulas.ReferencePath(
            Olympus_2.Models.Testing.Suites.Formulas.VariableKind.Input, "x", null)));
        Assert.Equal("k_0", symbols.SymbolFor(new Olympus_2.Models.Testing.Suites.Formulas.ReferencePath(
            Olympus_2.Models.Testing.Suites.Formulas.VariableKind.Const, "k", null)));
    }

    [AvaloniaFact]
    public void The_Testing_Walkthrough_tab_draws_a_typeset_formula_for_each_calculated_test()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        var (site, unit) = db.AddSiteAndUnit();
        var editor = OpenSeeded(site, unit);
        var view = new TestSessionEditorView { DataContext = editor };
        var window = new Window { Width = 1200, Height = 800, Content = view };
        window.DataTemplates.Add(new ViewLocator());
        window.Show();
        Dispatcher.UIThread.RunJobs();

        editor.SelectedTabIndex = TestSessionEditorViewModel.WalkthroughTab;
        Dispatcher.UIThread.RunJobs();

        var list = view.GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "WalkthroughList");
        var blocks = list.GetVisualDescendants().OfType<MathBlock>().ToList();
        Assert.NotEmpty(blocks);
        Assert.Contains(blocks, b => b.Bounds.Width > 0 && b.Bounds.Height > 0 && !string.IsNullOrWhiteSpace(b.Formula));
        window.Close();
    }
}
