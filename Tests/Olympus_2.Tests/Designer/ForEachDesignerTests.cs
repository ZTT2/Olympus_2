using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The For each picker of the test editor and the live preview's sample component.</summary>
public sealed class ForEachDesignerTests : IDisposable
{
    private readonly TestDatabase _db;

    public ForEachDesignerTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
    }

    public void Dispose() => _db.Dispose();

    private static TestEditorViewModel Editor(SuiteTest test, string modality) =>
        new(test, () => { }, context: new() { Definition = new SuiteDefinition { Tests = { test } }, Modality = modality });

    [AvaloniaTheory]
    [InlineData("Ultrasound", "Each transducer")]
    [InlineData("Nuclear Medicine (Gamma Camera)", "Each collimator")]
    public void The_picker_offers_None_and_the_modalitys_kind(string modality, string label)
    {
        using var vm = Editor(new SuiteTest { Id = "a", Formula = "1" }, modality);

        Assert.True(vm.HasForEachOptions);
        Assert.Equal(2, vm.ForEachOptions.Count);
        Assert.Contains(vm.ForEachOptions, o => o.Kind is null);
        Assert.Contains(vm.ForEachOptions, o => o.Label == label);
    }

    [AvaloniaFact]
    public void A_modality_with_no_kinds_has_no_picker()
    {
        using var vm = Editor(new SuiteTest { Id = "a", Formula = "1" }, "CT");

        Assert.False(vm.HasForEachOptions);
        Assert.Single(vm.ForEachOptions);
    }

    [AvaloniaFact]
    public void Choosing_Each_transducer_sets_ForEach_and_None_clears_it()
    {
        var test = new SuiteTest { Id = "a", Formula = "1" };
        using var vm = Editor(test, "Ultrasound");

        vm.SelectedForEach = vm.ForEachOptions.Single(o => o.Kind == "transducer");
        Assert.Equal("transducer", test.ForEach);
        Assert.Equal("ForEach", vm.LastEditedField);
        Assert.Equal("transducer", vm.FormulaContext.ForEach);

        vm.SelectedForEach = ForEachOption.None;
        Assert.Null(test.ForEach);
    }

    [AvaloniaFact]
    public void A_kind_the_modality_does_not_offer_stays_visible()
    {
        using var vm = Editor(new SuiteTest { Id = "a", Formula = "1", ForEach = "transducer" }, "CT");

        Assert.Contains(vm.ForEachOptions, o => o.Kind == "transducer" && o.Label.Contains("not for this modality"));
        Assert.Equal("transducer", vm.SelectedForEach.Kind);
    }

    [AvaloniaFact]
    public void The_live_preview_of_a_for_each_test_works_with_a_sample_component()
    {
        var test = new SuiteTest { Id = "out", Name = "Output", Kind = SuiteTest.Numeric, Formula = "{probe.freqMax} times 2", Decimals = 2, ForEach = "transducer" };
        var vm = new LivePreviewViewModel(test, new SuiteDefinition { Tests = { test } }, "Ultrasound");

        Assert.True(vm.HasComponentSamples);
        var row = vm.ComponentSamples.Single(r => r.Key == "freqMax");
        row.Value = "5";

        Assert.NotNull(vm.Card);
        Assert.Equal(10.0, vm.Card!.Evaluation.Value);
        Assert.Equal(ForEachKinds.InstanceId("out", ForEachExpander.SampleKey), vm.Card.SuiteTest!.Id);
    }

    [AvaloniaFact]
    public void Changing_the_kind_refreshes_the_sample_rows()
    {
        var test = new SuiteTest { Id = "out", Name = "Output", Kind = SuiteTest.Numeric, Formula = "1" };
        var vm = new LivePreviewViewModel(test, new SuiteDefinition { Tests = { test } }, "Ultrasound");
        Assert.False(vm.HasComponentSamples);

        test.ForEach = "transducer";
        vm.Refresh();

        Assert.True(vm.HasComponentSamples);
    }
}
