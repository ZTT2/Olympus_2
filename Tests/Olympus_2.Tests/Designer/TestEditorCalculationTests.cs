using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Designer;

/// <summary>The test editor's Calculation, Limits and Problems groups: quick-fill, edit tracking, the delayed Problems strip and the rendered pane.</summary>
public sealed class TestEditorCalculationTests
{
    private sealed class FakeTimer : IDraftTimer
    {
        public event Action? Tick;
        public bool Running;
        public TimeSpan? Interval;

        public void Start(TimeSpan interval)
        {
            Running = true;
            Interval = interval;
        }

        public void Stop() => Running = false;

        public void Fire() => Tick?.Invoke();
    }

    private static SuiteTest NumericTest(string formula = "{x} * 2") => new()
    {
        Id = "t1",
        Name = "Test one",
        Formula = formula,
        Decimals = 2,
        Inputs = { new SuiteInput { Id = "x", Label = "X", Nominal = 80 }, new SuiteInput { Id = "y", Label = "Y" } },
        Limits = new SuiteLimits { Min = "1", Max = "2", Pass = "{x} > 1" }
    };

    private static TestEditorViewModel FormOf(SuiteTest test, FakeTimer? timer = null, Action? changed = null) =>
        new(test, changed ?? (() => { }), null, new TestEditorContext
        {
            Definition = new SuiteDefinition { Tests = { test } },
            Modality = "CT",
            ProblemsTimer = timer
        });

    private static bool HasFormulaError(TestEditorViewModel form) =>
        form.Problems.Any(p => p.IsError && p.Code.StartsWith("F", StringComparison.Ordinal) && p.Code != "F212");

    [Fact]
    public void Quick_fill_writes_the_percent_limits_on_the_chosen_input_and_clears_pass()
    {
        var test = NumericTest();
        var edits = 0;
        var form = FormOf(test, changed: () => edits++);
        Assert.Equal("5", form.QuickFillPercent);
        Assert.Same(form.Inputs[0], form.QuickFillInput);
        Assert.True(form.QuickFillCommand.CanExecute(null));

        form.QuickFillCommand.Execute(null);

        Assert.Equal("-0.05 times {x.target}", test.Limits!.Min);
        Assert.Equal("0.05 times {x.target}", test.Limits.Max);
        Assert.Null(test.Limits.Pass);
        Assert.Equal("-0.05 times {x.target}", form.LimitMin);
        Assert.Equal(string.Empty, form.LimitPass);
        Assert.Equal(1, edits);
    }

    [Fact]
    public void Quick_fill_uses_the_selected_input_and_percent()
    {
        var test = NumericTest();
        var form = FormOf(test);
        form.QuickFillInput = form.Inputs[1];
        form.QuickFillPercent = "12.5";

        form.QuickFillCommand.Execute(null);

        Assert.Equal("-0.125 times {y.target}", test.Limits!.Min);
        Assert.Equal("0.125 times {y.target}", test.Limits.Max);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-5")]
    public void Quick_fill_with_a_bad_percent_changes_nothing(string percent)
    {
        var test = NumericTest();
        var edits = 0;
        var form = FormOf(test, changed: () => edits++);
        form.QuickFillPercent = percent;

        Assert.False(form.QuickFillCommand.CanExecute(null));
        form.QuickFillCommand.Execute(null);

        Assert.Equal("1", test.Limits!.Min);
        Assert.Equal("2", test.Limits.Max);
        Assert.Equal("{x} > 1", test.Limits.Pass);
        Assert.Equal(0, edits);
    }

    [Fact]
    public void Quick_fill_needs_an_input()
    {
        var test = NumericTest();
        test.Inputs.Clear();
        var form = FormOf(test);

        Assert.Null(form.QuickFillInput);
        Assert.False(form.QuickFillCommand.CanExecute(null));
    }

    [Fact]
    public void The_last_edited_field_is_the_property_name()
    {
        var form = FormOf(NumericTest());
        Assert.Null(form.LastEditedField);

        form.Formula = "{x} * 3";
        Assert.Equal("Formula", form.LastEditedField);

        form.LimitMin = "5";
        Assert.Equal("LimitMin", form.LastEditedField);

        form.Inputs[0].Label = "Changed";
        Assert.Equal("Inputs", form.LastEditedField);
    }

    [Fact]
    public void The_problems_strip_waits_for_the_timer_and_then_lists_the_error()
    {
        var timer = new FakeTimer();
        var form = FormOf(NumericTest(), timer);
        Assert.False(HasFormulaError(form));

        form.Formula = "{nosuch} + 1";

        Assert.True(timer.Running);
        Assert.Equal(TimeSpan.FromMilliseconds(300), timer.Interval);
        Assert.False(HasFormulaError(form));
        Assert.False(form.HasProblems && HasFormulaError(form));

        timer.Fire();

        Assert.False(timer.Running);
        Assert.True(HasFormulaError(form));
        Assert.True(form.HasProblems);
        Assert.True(form.Problems[0].IsError);
    }

    [Fact]
    public void Without_a_timer_the_problems_strip_refreshes_at_once()
    {
        var form = FormOf(NumericTest("{nosuch} + 1"));
        Assert.True(HasFormulaError(form));

        form.Formula = "{x} * 2";

        Assert.False(HasFormulaError(form));
    }

    [AvaloniaFact]
    public void The_pane_draws_its_groups_with_the_formula_editor_and_the_typeset_preview()
    {
        var form = FormOf(NumericTest());
        var pane = new TestEditorPane { DataContext = form };
        var window = new Window { Width = 1200, Height = 800, Content = pane };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.NotEmpty(pane.GetVisualDescendants().OfType<FormulaEditor>());
            Assert.NotEmpty(pane.GetVisualDescendants().OfType<MathBlock>());
            Assert.True(pane.Bounds.Width > 0 && pane.Bounds.Height > 0, $"pane bounds {pane.Bounds}");

            var groups = pane.GetVisualDescendants().OfType<Expander>()
                .Where(e => e.Name != null && e.Name.EndsWith("Group", StringComparison.Ordinal)).ToList();
            Assert.Equal(6, groups.Count);
            foreach (var group in groups) Assert.True(group.Bounds.Height > 0, $"{group.Name} height {group.Bounds.Height}");
            Assert.False(groups.Single(g => g.Name == "LivePreviewGroup").IsExpanded);
            Assert.All(groups.Where(g => g.Name != "LivePreviewGroup"), g => Assert.True(g.IsExpanded));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_pane_does_not_crash_without_a_view_model()
    {
        var pane = new TestEditorPane { DataContext = null };
        var window = new Window { Width = 1200, Height = 800, Content = pane };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.True(pane.Bounds.Width > 0);
        }
        finally
        {
            window.Close();
        }
    }
}
