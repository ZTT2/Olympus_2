using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using DialogManager = ShadUI.DialogManager;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Designer;

/// <summary>The Suggest From Pattern dialog: the eight patterns, the fields each one uses, the preview, and Create Test.</summary>
public class NewTestPatternTests
{
    private static NewTestPatternViewModel NewDialog(List<SuiteTest>? created = null, IEnumerable<string>? existingIds = null) =>
        new(new DialogManager(), new[] { "General", "Geometry" }, existingIds ?? Array.Empty<string>(), t => created?.Add(t));

    [AvaloniaFact]
    public void All_eight_patterns_are_listed_with_their_names_and_descriptions()
    {
        var vm = NewDialog();

        Assert.Equal(8, vm.Patterns.Count);
        Assert.Equal(TestPatternInfo.All, vm.Patterns.Select(p => p.Pattern));
        foreach (var choice in vm.Patterns)
        {
            Assert.Equal(TestPatternInfo.DisplayName(choice.Pattern), choice.Name);
            Assert.Equal(TestPatternInfo.Description(choice.Pattern), choice.Description);
        }
        Assert.Equal("Suggest From Pattern", vm.Title);
        Assert.Equal(TestPattern.PercentErrorVsTarget, vm.SelectedPattern);
    }

    [AvaloniaFact]
    public void Each_pattern_shows_only_the_fields_it_uses()
    {
        var vm = NewDialog();
        // pattern, input, target, percent, limit, second input, result unit and decimals
        var expected = new (TestPattern Pattern, bool Input, bool Target, bool Percent, bool Limit, bool Second, bool Result)[]
        {
            (TestPattern.PercentErrorVsTarget, true, true, true, false, false, true),
            (TestPattern.CoefficientOfVariation, true, false, false, true, false, true),
            (TestPattern.DeviationVsTarget, true, true, false, true, false, true),
            (TestPattern.WithinPercentOfTarget, true, true, true, false, false, true),
            (TestPattern.Linearity, true, false, false, false, true, true),
            (TestPattern.InterpolatedHalfValue, false, false, false, false, true, true),
            (TestPattern.Checklist, false, false, false, false, false, false),
            (TestPattern.Informational, true, false, false, false, false, true)
        };

        foreach (var e in expected)
        {
            vm.SelectedPattern = e.Pattern;
            Assert.Equal(e.Input, vm.ShowInputId);
            Assert.Equal(e.Input, vm.ShowInputLabel);
            Assert.Equal(e.Input, vm.ShowUnit);
            Assert.Equal(e.Target, vm.ShowTarget);
            Assert.Equal(e.Percent, vm.ShowPercent);
            Assert.Equal(e.Limit, vm.ShowLimit);
            Assert.Equal(e.Second, vm.ShowSecondInput);
            Assert.Equal(e.Result, vm.ShowResultUnit);
            Assert.Equal(e.Result, vm.ShowDecimals);
        }
    }

    [AvaloniaFact]
    public void A_second_input_cannot_reuse_the_id_of_the_first()
    {
        var vm = NewDialog();
        vm.Name = "Output linearity";
        vm.SelectedPattern = TestPattern.Linearity;
        vm.InputId = "output";
        vm.SecondInputId = "Output";
        Assert.False(vm.CanCreate);
        Assert.Contains("differ", vm.ValidationMessage);
        vm.SecondInputId = "setting";
        Assert.True(vm.CanCreate);

        // Half-value always writes its first input as "thickness".
        vm.SelectedPattern = TestPattern.InterpolatedHalfValue;
        vm.SecondInputId = "thickness";
        Assert.False(vm.CanCreate);
        vm.SecondInputId = "reading";
        Assert.True(vm.CanCreate);
    }

    [AvaloniaFact]
    public void The_second_input_starts_with_the_names_the_model_uses()
    {
        var vm = NewDialog();
        vm.SelectedPattern = TestPattern.Linearity;
        Assert.Equal("setting", vm.SecondInputId);
        vm.SelectedPattern = TestPattern.InterpolatedHalfValue;
        Assert.Equal("reading", vm.SecondInputId);
    }

    [AvaloniaFact]
    public void The_preview_shows_the_formula_and_limits_of_a_percent_error()
    {
        var vm = NewDialog();
        vm.Name = "kVp accuracy";
        vm.Percent = "5";

        Assert.Contains("percenterror({x}, {x.target})", vm.Preview);
        Assert.Contains("Minimum: -5", vm.Preview);
        Assert.Contains("Maximum: 5", vm.Preview);

        vm.Percent = "2";
        Assert.Contains("Minimum: -2", vm.Preview);
    }

    [AvaloniaFact]
    public void The_preview_follows_the_chosen_pattern()
    {
        var vm = NewDialog();
        vm.Name = "Noise";
        vm.SelectedPattern = TestPattern.Informational;
        Assert.Contains("{x.average}", vm.Preview);
        Assert.Contains("Recorded", vm.Preview);

        vm.SelectedPattern = TestPattern.Checklist;
        Assert.Contains("3 placeholder items", vm.Preview);

        vm.SelectedPattern = TestPattern.WithinPercentOfTarget;
        vm.Percent = "5";
        Assert.Contains("0.05 times {x.target}", vm.Preview);
    }

    [AvaloniaFact]
    public void The_id_follows_the_name_until_it_is_edited_and_is_unique_against_existing_ids()
    {
        var vm = NewDialog(existingIds: new[] { "percentError", "percentError2" });
        vm.Name = "Percent error";
        Assert.Equal("percentError3", vm.TestId);

        vm.TestId = "myOwnId";
        vm.Name = "Something else";
        Assert.Equal("myOwnId", vm.TestId);

        vm.TestId = string.Empty;   // cleared: follows the name again
        Assert.Equal("somethingElse", vm.TestId);
    }

    [AvaloniaFact]
    public void Create_calls_back_with_a_test_whose_id_is_unique_and_closes()
    {
        var created = new List<SuiteTest>();
        var vm = NewDialog(created, new[] { "percentError", "percentError2" });
        vm.Name = "Percent error";
        vm.Section = "Geometry";
        vm.InputId = "kvp";
        vm.Unit = "kV";
        vm.Target = "120";
        vm.Percent = "5";

        Assert.True(vm.CreateCommand.CanExecute(null));
        vm.CreateCommand.Execute(null);

        var test = Assert.Single(created);
        Assert.Equal("percentError3", test.Id);
        Assert.Equal("Percent error", test.Name);
        Assert.Equal("Geometry", test.Section);
        Assert.Equal("percenterror({kvp}, {kvp.target})", test.Formula);
        var input = Assert.Single(test.Inputs);
        Assert.Equal("kV", input.Unit);
        Assert.Equal(120, input.Nominal);
    }

    [AvaloniaFact]
    public void A_manually_typed_id_that_collides_is_made_unique_too()
    {
        var created = new List<SuiteTest>();
        var vm = NewDialog(created, new[] { "noise" });
        vm.Name = "Noise";
        vm.TestId = "noise";
        vm.CreateCommand.Execute(null);

        Assert.Equal("noise2", Assert.Single(created).Id);
    }

    [AvaloniaFact]
    public void Create_is_disabled_without_a_name_and_with_a_number_that_does_not_parse()
    {
        var created = new List<SuiteTest>();
        var vm = NewDialog(created);

        Assert.False(vm.CanCreate);
        Assert.False(vm.CreateCommand.CanExecute(null));
        Assert.NotEmpty(vm.ValidationMessage);
        vm.CreateCommand.Execute(null);
        Assert.Empty(created);

        vm.Name = "Accuracy";
        Assert.True(vm.CreateCommand.CanExecute(null));
        Assert.Empty(vm.ValidationMessage);

        vm.Percent = "five";
        Assert.False(vm.CreateCommand.CanExecute(null));
        Assert.Empty(vm.Preview);
        vm.Percent = "5";

        vm.Target = "abc";
        Assert.False(vm.CreateCommand.CanExecute(null));
        vm.Target = string.Empty;
        Assert.True(vm.CreateCommand.CanExecute(null));

        vm.Decimals = "x";
        Assert.False(vm.CreateCommand.CanExecute(null));
        vm.Decimals = "3";
        Assert.True(vm.CreateCommand.CanExecute(null));

        vm.SelectedPattern = TestPattern.CoefficientOfVariation;
        vm.Limit = "-1";
        Assert.False(vm.CreateCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void A_number_that_the_chosen_pattern_does_not_use_does_not_block_Create()
    {
        var vm = NewDialog();
        vm.Name = "Check";
        vm.Percent = "garbage";
        vm.SelectedPattern = TestPattern.Checklist;

        Assert.True(vm.CreateCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void A_comma_decimal_culture_reads_1_comma_5_as_1_point_5()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var created = new List<SuiteTest>();
            var vm = NewDialog(created);
            vm.Name = "Deviation";
            vm.SelectedPattern = TestPattern.DeviationVsTarget;
            vm.Target = "1,5";
            vm.Limit = "0,5";

            Assert.True(vm.CreateCommand.CanExecute(null));
            vm.CreateCommand.Execute(null);

            var test = Assert.Single(created);
            Assert.Equal(1.5, test.Inputs[0].Nominal);
            Assert.Equal("-0.5", test.Limits!.Min);   // stored with a point, as always
            Assert.Equal("0.5", test.Limits.Max);

            vm.SelectedPattern = TestPattern.PercentErrorVsTarget;
            vm.Percent = "2,5";
            Assert.Contains("Maximum: 2.5", vm.Preview);
            vm.Percent = "2.5";   // a point is accepted as well
            Assert.True(vm.CanCreate);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [AvaloniaFact]
    public void Cancel_does_not_call_back()
    {
        var created = new List<SuiteTest>();
        var vm = NewDialog(created);
        vm.Name = "Whatever";
        vm.CancelCommand.Execute(null);

        Assert.Empty(created);
    }

    [AvaloniaFact]
    public void The_dialog_draws_its_pattern_list_fields_and_buttons()
    {
        var vm = NewDialog();
        var window = new Window { Width = 1000, Height = 760, Content = new NewTestPatternView { DataContext = vm } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var view = window.GetVisualDescendants().OfType<NewTestPatternView>().Single();
        Assert.True(view.Bounds.Width > 0 && view.Bounds.Height > 0, $"view bounds {view.Bounds}");

        var list = view.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "PatternList");
        Assert.Equal(8, list.ItemCount);
        var items = list.GetVisualDescendants().OfType<ListBoxItem>().ToList();
        Assert.NotEmpty(items);
        Assert.All(items, i => Assert.True(i.Bounds.Width > 0 && i.Bounds.Height > 0, $"item bounds {i.Bounds}"));
        Assert.Equal(vm.Patterns[0], list.SelectedItem);

        Assert.NotNull(Find<TextBox>(view, "NameBox"));
        Assert.NotNull(Find<AutoCompleteBox>(view, "SectionBox"));
        Assert.True(Find<TextBox>(view, "InputIdBox").IsEffectivelyVisible);
        Assert.True(Find<TextBox>(view, "PercentBox").IsEffectivelyVisible);
        Assert.False(Find<TextBox>(view, "LimitBox").IsEffectivelyVisible);
        Assert.False(Find<TextBox>(view, "SecondInputBox").IsEffectivelyVisible);

        var footer = view.GetVisualDescendants().OfType<DialogFooter>().Single();
        Assert.Equal("Create Test", footer.PrimaryText);
        var create = footer.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_PrimaryButton");
        Assert.Contains(footer.GetVisualDescendants().OfType<Button>(), b => b.Name == "PART_CancelButton");
        Assert.False(create.IsEffectivelyEnabled);

        // Typing a name enables Create Test and shows the preview.
        Find<TextBox>(view, "NameBox").Text = "kVp accuracy";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("kVp accuracy", vm.Name);
        Assert.True(create.IsEffectivelyEnabled);
        Assert.Contains("percenterror({x}, {x.target})", Find<SelectableTextBlock>(view, "PreviewText").Text);
        Assert.Equal("kvpAccuracy", vm.TestId);
        Assert.Equal("kvpAccuracy", Find<TextBox>(view, "TestIdBox").Text);

        // Choosing Linearity swaps the fields.
        list.SelectedItem = vm.Patterns.Single(p => p.Pattern == TestPattern.Linearity);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Find<TextBox>(view, "SecondInputBox").IsEffectivelyVisible);
        Assert.False(Find<TextBox>(view, "PercentBox").IsEffectivelyVisible);
        Assert.Contains("linearity({x}, {setting})", Find<SelectableTextBlock>(view, "PreviewText").Text);

        // A bad number disables the button and shows why.
        list.SelectedItem = vm.Patterns[0];
        Dispatcher.UIThread.RunJobs();
        Find<TextBox>(view, "PercentBox").Text = "abc";
        Dispatcher.UIThread.RunJobs();
        Assert.False(create.IsEffectivelyEnabled);
        Assert.True(Find<TextBlock>(view, "ValidationText").IsEffectivelyVisible);
        window.Close();
    }

    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
}
