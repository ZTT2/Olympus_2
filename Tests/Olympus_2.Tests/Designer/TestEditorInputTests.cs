using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>Add Input and Remove Input in Edit Test (ADD-008).</summary>
public sealed class TestEditorInputTests
{
    private static TestEditorViewModel FormOf(SuiteTest test) =>
        new(test, () => { }, null, new TestEditorContext
        {
            Definition = new SuiteDefinition { Tests = { test } },
            Modality = "CT",
            IsPublished = _ => false,
            CountResults = _ => (0, 0)
        });

    private static SuiteTest TwoInputs(string formula) => new()
    {
        Id = "kvp", Name = "kVp", Formula = formula,
        Inputs = { new SuiteInput { Id = "a", Label = "A" }, new SuiteInput { Id = "b", Label = "B" } }
    };

    [AvaloniaFact]
    public void Add_input_takes_the_first_free_id()
    {
        var test = TwoInputs("a");
        test.Inputs[1].Id = "input3";
        var form = FormOf(test);

        form.AddInputCommand.Execute(null);

        Assert.Equal(new[] { "a", "input3", "input4" }, test.Inputs.Select(i => i.Id));
        Assert.Same(form.Inputs[^1], form.SelectedInput);
        Assert.Equal("Inputs", form.LastEditedField);
    }

    [AvaloniaFact]
    public void Remove_input_removes_the_given_row_not_the_selected_one()
    {
        var test = TwoInputs("a");
        var form = FormOf(test);
        form.SelectedInput = form.Inputs[0];

        form.RemoveInputCommand.Execute(form.Inputs[1]);

        Assert.Equal(new[] { "a" }, test.Inputs.Select(i => i.Id));
        Assert.Single(form.Inputs);
        Assert.Equal(string.Empty, form.RemoveInputMessage);
        Assert.Equal("Inputs", form.LastEditedField);
    }

    [AvaloniaFact]
    public void Remove_input_without_a_row_removes_the_selected_one()
    {
        var test = TwoInputs("a");
        var form = FormOf(test);
        form.SelectedInput = form.Inputs[1];

        form.RemoveInputCommand.Execute(null);

        Assert.Equal(new[] { "a" }, test.Inputs.Select(i => i.Id));
    }

    [AvaloniaFact]
    public void Remove_input_is_refused_while_the_formula_reads_it()
    {
        var test = TwoInputs("{a} * 2");
        var form = FormOf(test);

        form.RemoveInputCommand.Execute(form.Inputs[0]);

        Assert.Equal(2, test.Inputs.Count);
        Assert.Contains("The formula reads a", form.RemoveInputMessage);

        form.RemoveInputCommand.Execute(form.Inputs[1]);

        Assert.Equal(new[] { "a" }, test.Inputs.Select(i => i.Id));
        Assert.Equal(string.Empty, form.RemoveInputMessage);
    }

    [AvaloniaTheory]
    [InlineData("limit")]
    [InlineData("when")]
    [InlineData("applies")]
    public void Remove_input_is_refused_while_a_limit_condition_or_applies_reads_it(string field)
    {
        var test = TwoInputs("{a} * 2");
        test.Limits = new SuiteLimits();
        if (field == "limit") test.Limits.Min = "-0.05 times {b.target}";
        else if (field == "when") test.When = "{b} > 1";
        else test.Applies = "{b} > 1";
        var form = FormOf(test);

        form.RemoveInputCommand.Execute(form.Inputs[1]);

        Assert.Equal(2, test.Inputs.Count);
        Assert.Contains("reads b", form.RemoveInputMessage);
    }

    [AvaloniaFact]
    public void Any_input_edit_clears_the_refusal_message()
    {
        var test = TwoInputs("{a} * 2");
        var form = FormOf(test);
        form.RemoveInputCommand.Execute(form.Inputs[0]);
        Assert.NotEqual(string.Empty, form.RemoveInputMessage);

        form.AddInputCommand.Execute(null);
        Assert.Equal(string.Empty, form.RemoveInputMessage);

        form.RemoveInputCommand.Execute(form.Inputs[0]);
        form.Inputs[1].Label = "B2";
        Assert.Equal(string.Empty, form.RemoveInputMessage);
    }

    [AvaloniaFact]
    public void Edited_inputs_survive_a_save_round_trip()
    {
        var test = TwoInputs("a");
        var form = FormOf(test);
        var row = form.Inputs[1];
        row.Label = "Measured kVp";
        row.Unit = " kV ";
        row.Nominal = "80.5";
        row.Readings = "3";

        var reloaded = SuiteDefinition.FromJson(new SuiteDefinition { Tests = { test } }.ToJson()).Tests[0].Inputs[1];

        Assert.Equal("Measured kVp", reloaded.Label);
        Assert.Equal("kV", reloaded.Unit);
        Assert.Equal(80.5, reloaded.Nominal);
        Assert.Equal("3", reloaded.Readings);
    }
}
