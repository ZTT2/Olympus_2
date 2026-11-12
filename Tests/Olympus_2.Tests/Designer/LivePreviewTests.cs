using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Designer;

/// <summary>The live preview of the test designer: the testing dialog's test card fed by sample readings, other results and unit attributes.</summary>
public sealed class LivePreviewTests : IDisposable
{
    private readonly TestDatabase _db;

    public LivePreviewTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
    }

    public void Dispose() => _db.Dispose();

    private static SuiteTest Numeric(string id, string formula, string? min = null, string? max = null, params SuiteInput[] inputs)
    {
        var test = new SuiteTest
        {
            Id = id, Name = id, Kind = SuiteTest.Numeric, Formula = formula, Decimals = 2,
            Limits = min is null && max is null ? null : new SuiteLimits { Min = min, Max = max }
        };
        test.Inputs.AddRange(inputs);
        return test;
    }

    private static SuiteInput Input(string id, double? nominal = null) => new() { Id = id, Label = id.ToUpperInvariant(), Nominal = nominal };

    private static SuiteDefinition Definition(params SuiteTest[] tests)
    {
        var definition = new SuiteDefinition();
        definition.Tests.AddRange(tests);
        return definition;
    }

    private static string Sample(double value) => value.ToString(CultureInfo.CurrentCulture);

    [AvaloniaFact]
    public void The_card_shows_the_result_and_Pass_for_the_default_readings_and_Fail_after_a_reading_changes()
    {
        var test = Numeric("out", "{x} times 2", "1", "10", Input("x"));
        var vm = new LivePreviewViewModel(test, Definition(test), "CT");

        Assert.NotNull(vm.Card);
        Assert.Equal("1", vm.Card!.Inputs[0].Value);
        Assert.Equal(2.0, vm.Card.Evaluation.Value);
        Assert.Equal(TestStatus.Pass, vm.Card.Status);
        Assert.Contains("Pass", vm.SummaryText);
        Assert.Contains(vm.Card.ResultText, vm.SummaryText);

        vm.Card.Inputs[0].Value = "20";

        Assert.Equal(40.0, vm.Card.Evaluation.Value);
        Assert.Equal(TestStatus.Fail, vm.Card.Status);
        Assert.Contains("Fail", vm.SummaryText);
    }

    [AvaloniaFact]
    public void A_sample_reading_starts_at_the_target_when_the_input_has_one_and_every_reading_of_a_multi_reading_input_gets_it()
    {
        var multi = new SuiteInput { Id = "m", Label = "M", Readings = "3" };
        var test = Numeric("out", "{x} times 2", null, null, Input("x", 4), multi);
        var vm = new LivePreviewViewModel(test, Definition(test), "CT");

        Assert.Equal(Sample(4), vm.Card!.Inputs[0].Value);
        Assert.Equal(3, vm.Card.Inputs[1].Readings.Count);
        Assert.All(vm.Card.Inputs[1].Readings, r => Assert.Equal("1", r.Value));
        Assert.Equal(8.0, vm.Card.Evaluation.Value);
    }

    [AvaloniaFact]
    public void A_formula_that_reads_another_test_gets_an_other_results_row_and_its_value_changes_the_result()
    {
        var other = Numeric("output", "{y}", null, null, Input("y"));
        other.Name = "Tube output";
        var test = Numeric("ratio", "{test.output.result} times {x}", "0", "100", Input("x"));
        var vm = new LivePreviewViewModel(test, Definition(other, test), "CT");

        var row = Assert.Single(vm.OtherResults);
        Assert.Equal("output", row.Id);
        Assert.Equal("Tube output", row.Name);
        Assert.Equal("1", row.Value);
        Assert.True(vm.HasOtherResults);
        Assert.Equal(1.0, vm.Card!.Evaluation.Value);

        row.Value = "5";

        Assert.Equal(5.0, vm.Card!.Evaluation.Value);
        Assert.Equal(TestStatus.Pass, vm.Card.Status);

        row.Value = "500";

        Assert.Equal(TestStatus.Fail, vm.Card!.Status);
    }

    [AvaloniaFact]
    public void A_test_that_reads_no_other_test_has_no_other_results_rows()
    {
        var test = Numeric("out", "{x} times 2", null, null, Input("x"));
        var vm = new LivePreviewViewModel(test, Definition(test), "CT");

        Assert.Empty(vm.OtherResults);
        Assert.False(vm.HasOtherResults);
    }

    [AvaloniaFact]
    public void A_formula_that_reads_a_unit_attribute_gets_unit_attribute_rows_and_their_value_changes_the_result()
    {
        var test = Numeric("out", "{x} times {unit.maxKvp}", null, null, Input("x"));
        var vm = new LivePreviewViewModel(test, Definition(test), Modalities.XRayRoom);

        var row = Assert.Single(vm.UnitSamples, r => r.Key == "maxKvp");
        Assert.True(row.IsUsed);
        Assert.Equal(UnitAttributeKind.Number, row.Kind);
        Assert.Contains(vm.UnitSamples, r => r.Key == "make" && !r.IsUsed);
        Assert.Null(vm.Card!.Evaluation.Value);
        Assert.Equal(TestStatus.Incomplete, vm.Card.Status);

        row.Value = "120";

        Assert.Equal(120.0, vm.Card!.Evaluation.Value);
        Assert.Contains("120", vm.SummaryText);
    }

    [AvaloniaFact]
    public void Choosing_a_unit_fills_the_unit_attribute_rows_from_that_unit()
    {
        _db.AddSiteAndUnit();
        var test = Numeric("out", "{x} times 2", null, null, Input("x"));
        var vm = new LivePreviewViewModel(test, Definition(test), Modalities.XRayRoom);

        var choice = Assert.Single(vm.UnitChoices);
        Assert.True(vm.HasUnitChoices);
        Assert.Contains("Siemens", choice.Label);

        vm.SelectedUnit = choice;

        Assert.Equal("Siemens", vm.UnitSamples.Single(r => r.Key == "make").Value);
        Assert.Equal("Ysio", vm.UnitSamples.Single(r => r.Key == "model").Value);
        Assert.NotNull(vm.Card);
    }

    [AvaloniaFact]
    public void Make_and_model_are_dropdowns_and_keep_the_value_of_a_picked_unit()
    {
        _db.AddSiteAndUnit();
        var test = Numeric("out", "{x} times 2", null, null, Input("x"));
        var vm = new LivePreviewViewModel(test, Definition(test), Modalities.XRayRoom);
        var make = vm.UnitSamples.Single(r => r.Key == "make");
        var model = vm.UnitSamples.Single(r => r.Key == "model");
        // The test database holds no reference models, so Make and Model stay text boxes (the fallback).
        Assert.False(make.IsChoice);
        Assert.False(model.IsChoice);
        Assert.True(make.IsText);

        vm.SelectedUnit = vm.UnitChoices.Single();
        Assert.Equal("Siemens", make.Value);

        // With choices, the row is a dropdown that lists the options and keeps a value that is not one of them.
        make.SetOptions(new[] { "GE", "Philips" });
        Assert.True(make.IsChoice);
        Assert.False(make.IsText);
        Assert.Equal(new[] { "Siemens", "GE", "Philips" }, make.Options);
        Assert.Equal("Siemens", make.SelectedOption);
    }

    [AvaloniaFact]
    public void Other_attributes_stay_text_boxes_and_a_dropdown_ignores_a_cleared_selection()
    {
        var test = Numeric("out", "{x} times 2", null, null, Input("x"));
        var vm = new LivePreviewViewModel(test, Definition(test), Modalities.XRayRoom);
        var serial = vm.UnitSamples.Single(r => r.Key == "serial");
        Assert.False(serial.IsChoice);
        Assert.True(serial.IsText);

        var make = vm.UnitSamples.Single(r => r.Key == "make");
        make.SetOptions(new[] { "Siemens" });
        make.Value = "Siemens";
        make.SelectedOption = null;
        Assert.Equal("Siemens", make.Value);
    }

    [AvaloniaFact]
    public void The_unit_picker_is_empty_when_no_unit_has_the_modality()
    {
        _db.AddSiteAndUnit();
        var test = Numeric("out", "{x} times 2", null, null, Input("x"));
        var vm = new LivePreviewViewModel(test, Definition(test), "CT");

        Assert.Empty(vm.UnitChoices);
        Assert.False(vm.HasUnitChoices);
    }

    [AvaloniaFact]
    public void A_checklist_test_builds_a_card()
    {
        var test = new SuiteTest { Id = "visual", Name = "Visual checks", Kind = SuiteTest.Checklist };
        test.Inputs.Add(new SuiteInput { Id = "a", Label = "Cables" });
        test.Inputs.Add(new SuiteInput { Id = "b", Label = "Labels" });
        var vm = new LivePreviewViewModel(test, Definition(test), "CT");

        Assert.NotNull(vm.Card);
        Assert.True(vm.Card!.IsChecklist);
        Assert.Equal(2, vm.Card.Inputs.Count);
        Assert.Equal(TestStatus.Pass, vm.Card.Status);

        vm.Card.Inputs[1].Value = TestStatus.ItemFail;

        Assert.Equal(TestStatus.Fail, vm.Card.Status);
    }

    [AvaloniaFact]
    public void An_informational_test_shows_Recorded()
    {
        var test = Numeric("kvp", "{x} times 2", null, null, Input("x"));
        test.Kind = SuiteTest.Informational;
        var vm = new LivePreviewViewModel(test, Definition(test), "CT");

        Assert.NotNull(vm.Card);
        Assert.True(vm.Card!.IsInformational);
        Assert.Equal(TestStatus.Recorded, vm.Card.Status);
        Assert.Equal(2.0, vm.Card.Evaluation.Value);
        Assert.Contains("Recorded", vm.SummaryText);
    }

    [AvaloniaFact]
    public void Refresh_after_adding_an_input_keeps_the_typed_readings_of_the_existing_inputs()
    {
        var test = Numeric("out", "{x} times 2", null, null, Input("x"));
        var vm = new LivePreviewViewModel(test, Definition(test), "CT");
        vm.Card!.Inputs[0].Value = "7";
        Assert.Equal(14.0, vm.Card.Evaluation.Value);

        test.Inputs.Add(Input("y", 3));
        vm.Refresh();

        Assert.Equal(2, vm.Card!.Inputs.Count);
        Assert.Equal("7", vm.Card.Inputs[0].Value);
        Assert.Equal(Sample(3), vm.Card.Inputs[1].Value);
        Assert.Equal(14.0, vm.Card.Evaluation.Value);

        // A reading that was not typed over follows the target when the target changes.
        test.Inputs[1].Nominal = 4;
        vm.Refresh();

        Assert.Equal("7", vm.Card!.Inputs[0].Value);
        Assert.Equal(Sample(4), vm.Card.Inputs[1].Value);
    }

    [AvaloniaTheory]
    [InlineData("{x} times (")]
    [InlineData("{nope} times 2")]
    [InlineData("")]
    public void A_broken_formula_gives_a_card_with_an_Incomplete_status(string formula)
    {
        var test = Numeric("out", formula, "1", "10", Input("x"));
        var vm = new LivePreviewViewModel(test, Definition(test), "CT");

        Assert.NotNull(vm.Card);
        Assert.Equal(TestStatus.Incomplete, vm.Card!.Status);
        Assert.Null(vm.Card.Evaluation.Value);
        Assert.Contains("Incomplete", vm.SummaryText);
    }

    [AvaloniaFact]
    public void The_pane_draws_the_test_card_in_a_window()
    {
        var test = Numeric("out", "{x} times 2", "1", "10", Input("x"));
        var vm = new LivePreviewViewModel(test, Definition(test), "CT");
        var window = new Window { Width = 1200, Height = 800, Content = new LivePreviewPane { DataContext = vm } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var card = window.GetVisualDescendants().OfType<TestEntryCard>().FirstOrDefault();
        Assert.NotNull(card);
        Assert.True(card!.Bounds.Height > 0, $"card bounds {card.Bounds}");
        window.Close();
    }

    [AvaloniaFact]
    public void The_pane_draws_nothing_and_does_not_throw_without_a_view_model()
    {
        var window = new Window { Width = 1200, Height = 800, Content = new LivePreviewPane() };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TestEntryCard>(), c => c.IsEffectivelyVisible);
        window.Close();
    }
}
