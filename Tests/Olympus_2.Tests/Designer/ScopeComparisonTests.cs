using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Designer;

/// <summary>Step B4.6: the layer scope's tinted outline, the side-by-side comparison with the base test and the toolbar commands.</summary>
public sealed class ScopeComparisonTests
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static string S(SuiteTest t) => JsonSerializer.Serialize(t, Json);

    private static SuiteTest T(string id, string name, string max = "5") => new()
    {
        Id = id, Name = name, Section = "General", Formula = "{x}", ResultUnit = "mm", Decimals = 2,
        Inputs = { new SuiteInput { Id = "x", Label = "X", Unit = "mm", Nominal = 10 } },
        Limits = new SuiteLimits { Min = "0", Max = max }
    };

    /// <summary>Base tests a and b; a make layer "Siemens" patching a's max limit to 9; a model layer "Siemens / Ysio" adding m1 after b.</summary>
    private static SuiteDefinition Definition()
    {
        var d = new SuiteDefinition();
        d.Tests.Add(T("a", "Alpha"));
        d.Tests.Add(T("b", "Beta"));
        d.Overrides.Add(new OverrideLayer
        {
            Make = "Siemens",
            Ops = { new OverrideOp { Op = OverrideOp.Patch, Id = "a", Set = new JsonObject { ["limits"] = new JsonObject { ["max"] = "9" } } } }
        });
        d.Overrides.Add(new OverrideLayer
        {
            Make = "Siemens", Model = "Ysio",
            Ops = { new OverrideOp { Op = OverrideOp.Add, Test = T("m1", "Model only"), After = "b" } }
        });
        return d;
    }

    private static ScopeViewModel New(SuiteDefinition d, int layer = 0)
    {
        var vm = new ScopeViewModel(d, () => { });
        vm.SelectedLayer = vm.Layers[layer];
        return vm;
    }

    [Fact]
    public void Compare_marks_exactly_the_changed_fields()
    {
        var b = T("a", "Alpha");
        var s = T("a", "Alpha");
        s.Limits!.Max = "9";
        var rows = TestComparisonViewModel.Compare(b, s);

        var changed = Assert.Single(rows, r => r.IsChanged);
        Assert.Equal("Limits max", changed.Field);
        Assert.Equal("5", changed.BaseText);
        Assert.Equal("9", changed.ScopeText);
        foreach (var field in new[] { "Name", "Section", "Kind", "Reference", "Criteria", "Condition", "Formula", "Result unit", "Decimals", "Limits min", "Limits pass", "Inputs", "Walkthrough" })
            Assert.Contains(rows, r => r.Field == field && !r.IsChanged);
        Assert.Equal(14, rows.Count);
    }

    [Fact]
    public void Compare_sees_a_changed_input_and_a_changed_walkthrough_even_when_the_summary_reads_the_same()
    {
        var b = T("a", "Alpha");
        var s = T("a", "Alpha");
        s.Inputs[0].Nominal = 11;
        s.Walkthrough.Steps.Add(new Olympus_2.Models.Testing.WalkthroughStep { Text = "Do it" });
        var changed = TestComparisonViewModel.Compare(b, s).Where(r => r.IsChanged).Select(r => r.Field).ToList();
        Assert.Equal(new[] { "Inputs", "Walkthrough" }, changed);
    }

    [Fact]
    public void A_test_only_in_the_layer_says_it_is_not_in_the_base_suite()
    {
        var vm = new TestComparisonViewModel(null, T("m1", "Model only"));
        Assert.Equal("Not in the base suite", vm.Notice);
        Assert.All(vm.Rows, r => Assert.Equal(TestComparisonViewModel.Dash, r.BaseText));
        Assert.Contains(vm.Rows, r => r.Field == "Name" && r.ScopeText == "Model only" && r.IsChanged);

        var scope = New(Definition(), 1);
        scope.SelectedTest = scope.Tests.First(t => t.Test.Id == "m1");
        Assert.Equal("Not in the base suite", scope.Comparison.Notice);
        scope.SelectedTest = scope.Tests.First(t => t.Test.Id == "a");
        Assert.Equal(string.Empty, scope.Comparison.Notice);
    }

    [Fact]
    public void Comparison_follows_the_selected_test_and_its_edits()
    {
        var scope = New(Definition());
        Assert.Empty(scope.Comparison.Rows);
        Assert.False(scope.HasComparison);

        scope.SelectedTest = scope.Tests[0];
        Assert.True(scope.HasComparison);
        var max = Assert.Single(scope.Comparison.Rows, r => r.Field == "Limits max");
        Assert.True(max.IsChanged);
        Assert.Equal("5", max.BaseText);
        Assert.Equal("9", max.ScopeText);
        Assert.Equal(1, scope.Comparison.ChangedCount);

        scope.Editor!.Name = "Renamed";
        Assert.Equal(2, scope.Comparison.ChangedCount);
        Assert.True(scope.Comparison.Rows.Single(r => r.Field == "Name").IsChanged);

        scope.Editor.LimitMax = "5";
        scope.Editor.Name = "Alpha";
        Assert.Equal(0, scope.Comparison.ChangedCount);
        Assert.Equal("No differences from the base.", scope.Comparison.Summary);
    }

    [Fact]
    public void Origin_is_base_for_an_untouched_test_make_for_a_patched_one_and_model_for_a_model_layer_add()
    {
        var make = New(Definition());
        Assert.Equal(ResolvedOrigin.Make, make.Tests.First(t => t.Test.Id == "a").Origin);
        Assert.Equal(ResolvedOrigin.Base, make.Tests.First(t => t.Test.Id == "b").Origin);

        var model = New(Definition(), 1);
        Assert.Equal(ResolvedOrigin.Model, model.Tests.First(t => t.Test.Id == "m1").Origin);
        Assert.Equal(ResolvedOrigin.Make, model.Tests.First(t => t.Test.Id == "a").Origin);
        Assert.Equal(ResolvedOrigin.Base, model.Tests.First(t => t.Test.Id == "b").Origin);

        var origins = model.OriginsById();
        Assert.Equal(ResolvedOrigin.Model, origins["m1"]);
        Assert.Equal("Model layer", ScopeViewModel.OriginLabel(ResolvedOrigin.Model));
        Assert.Equal("origin-make", ScopeViewModel.OriginClass(ResolvedOrigin.Make));
        Assert.Equal("origin-base", ScopeViewModel.OriginClass(ResolvedOrigin.Base));
    }

    [Fact]
    public void The_outline_view_model_reports_the_origin_it_was_given_and_base_otherwise()
    {
        var d = Definition();
        var outline = new OutlineViewModel(d, () => { });
        Assert.Equal(ResolvedOrigin.Base, outline.OriginOf("a"));
        outline.SetOrigins(new Dictionary<string, string> { ["a"] = ResolvedOrigin.Make });
        Assert.Equal(ResolvedOrigin.Make, outline.OriginOf("A"));
        Assert.Equal(ResolvedOrigin.Base, outline.OriginOf("b"));
        outline.SetOrigins(null);
        Assert.Equal(ResolvedOrigin.Base, outline.OriginOf("a"));
    }

    [Fact]
    public void AddTestHere_writes_an_add_op_after_the_selected_test_and_selects_the_new_test()
    {
        var d = Definition();
        var scope = New(d);
        scope.SelectedTest = scope.Tests.First(t => t.Test.Id == "a");
        scope.AddTestHereCommand.Execute(null);

        var layer = d.Overrides[0];
        var op = Assert.Single(layer.Ops, o => o.Op == OverrideOp.Add);
        Assert.Equal("a", op.After);
        Assert.Equal(SuiteTest.Numeric, op.Test!.Kind);
        Assert.Equal(op.Test.Id, scope.SelectedTest!.Test.Id);
        Assert.Equal(new[] { "a", op.Test.Id, "b" }, scope.Tests.Select(t => t.Test.Id).ToArray());
        Assert.Equal(ResolvedOrigin.Make, scope.SelectedTest.Origin);
        Assert.Equal(2, d.Tests.Count);

        scope.AddTestHereCommand.Execute(null);
        var ids = layer.Ops.Where(o => o.Op == OverrideOp.Add).Select(o => o.Test!.Id).ToList();
        Assert.Equal(2, ids.Distinct().Count());
    }

    [Fact]
    public void OverrideThisTest_keeps_an_unchanged_test_for_editing_and_the_first_edit_writes_the_patch()
    {
        var d = Definition();
        var scope = New(d);
        scope.SelectedTest = scope.Tests.First(t => t.Test.Id == "b");
        scope.OverrideThisTestCommand.Execute(null);

        Assert.Single(d.Overrides[0].Ops);
        Assert.NotNull(scope.Editor);
        Assert.NotEqual(string.Empty, scope.OverrideHint);

        scope.Editor!.Name = "Beta changed";
        var op = Assert.Single(d.Overrides[0].Ops, o => o.Id == "b");
        Assert.Equal(OverrideOp.Patch, op.Op);
        Assert.Equal(ResolvedOrigin.Make, scope.SelectedTest!.Origin);
    }

    [Fact]
    public void RemoveInThisScope_and_RevertToBase_write_and_drop_the_expected_ops()
    {
        var d = Definition();
        var scope = New(d);

        scope.SelectedTest = scope.Tests.First(t => t.Test.Id == "b");
        scope.RemoveInLayerCommand.Execute(null);
        var remove = Assert.Single(d.Overrides[0].Ops, o => o.Id == "b");
        Assert.Equal(OverrideOp.Remove, remove.Op);
        Assert.DoesNotContain(scope.Tests, t => t.Test.Id == "b");

        scope.SelectedTest = scope.Tests.First(t => t.Test.Id == "a");
        scope.RevertToBaseCommand.Execute(null);
        Assert.DoesNotContain(d.Overrides[0].Ops, o => o.Id == "a");
        Assert.Equal("5", scope.Tests.First(t => t.Test.Id == "a").Test.Limits!.Max);
        Assert.Equal(ResolvedOrigin.Base, scope.Tests.First(t => t.Test.Id == "a").Origin);
    }

    [Fact]
    public void Every_toolbar_command_is_disabled_until_a_test_is_selected()
    {
        var scope = New(Definition());
        Assert.Null(scope.SelectedTest);
        Assert.False(scope.AddTestHereCommand.CanExecute(null));
        Assert.False(scope.OverrideThisTestCommand.CanExecute(null));
        Assert.False(scope.RemoveInLayerCommand.CanExecute(null));
        Assert.False(scope.RevertToBaseCommand.CanExecute(null));

        scope.SelectedTest = scope.Tests[0];
        Assert.True(scope.AddTestHereCommand.CanExecute(null));
        Assert.True(scope.OverrideThisTestCommand.CanExecute(null));
        Assert.True(scope.RemoveInLayerCommand.CanExecute(null));
        Assert.True(scope.RevertToBaseCommand.CanExecute(null));
    }

    [Fact]
    public void A_user_who_may_not_edit_gets_no_toolbar()
    {
        Assert.False(new ScopeViewModel(Definition(), () => { }, canEdit: false).CanEdit);
        Assert.True(New(Definition()).CanEdit);
    }

    [Fact]
    public void Resolving_the_written_ops_gives_the_edited_test_after_every_edit()
    {
        var d = Definition();
        d.Overrides[0].Ops.Clear();
        var scope = New(d);
        scope.SelectedTest = scope.Tests.First(t => t.Test.Id == "a");

        void Check()
        {
            var resolved = SuiteResolver.ResolveLayers(d, d.Overrides[0], null).Tests.First(t => t.Test.Id == "a").Test;
            Assert.Equal(S(scope.SelectedTest!.Test), S(resolved));
        }

        var editor = scope.Editor!;
        editor.Name = "Renamed";
        Check();
        editor.LimitMax = "12";
        Check();
        editor.Decimals = 4;
        Check();
        editor.Criteria = "Within 12";
        Check();
        editor.Formula = "{x} * 2";
        Check();
        editor.Name = "Alpha";
        editor.LimitMax = "5";
        editor.Decimals = 2;
        editor.Criteria = string.Empty;
        editor.Formula = "{x}";
        Check();
        Assert.Empty(d.Overrides[0].Ops);
    }

    private static string? ButtonLabel(Button b) => b.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault()?.Text ?? b.Content as string;

    [AvaloniaFact]
    public void The_scope_pane_draws_the_comparison_the_tinted_rows_and_the_toolbar()
    {
        var d = Definition();
        var scope = New(d);
        var pane = new ScopePane { DataContext = scope };
        var window = new Window { Width = 1400, Height = 900, Content = pane };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.True(pane.Bounds.Width > 0 && pane.Bounds.Height > 0, $"pane bounds {pane.Bounds}");
        var buttons = pane.GetVisualDescendants().OfType<Button>().ToList();
        foreach (var label in new[] { "Add Test Here", "Override This Test", "Remove In This Scope", "Revert To Base" })
        {
            var button = Assert.Single(buttons, b => ButtonLabel(b) == label);
            Assert.True(button.IsEffectivelyVisible, label);
            Assert.False(button.IsEffectivelyEnabled, label + " without a selection");
        }
        Assert.DoesNotContain(pane.GetVisualDescendants().OfType<TestComparisonPane>(), c => c.IsEffectivelyVisible);

        var tinted = pane.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("origin-make")).ToList();
        Assert.Single(tinted);
        Assert.NotNull(tinted[0].Background);
        Assert.Contains(pane.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Make layer");
        Assert.Contains(pane.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Base");

        scope.SelectedTest = scope.Tests.First(t => t.Test.Id == "a");
        Dispatcher.UIThread.RunJobs();

        var comparison = pane.GetVisualDescendants().OfType<TestComparisonPane>().Single();
        Assert.True(comparison.IsEffectivelyVisible);
        Assert.True(comparison.Bounds.Width > 0 && comparison.Bounds.Height > 0, $"comparison bounds {comparison.Bounds}");
        var rows = comparison.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("cmp-row")).ToList();
        Assert.Equal(14, rows.Count);
        var maxRow = rows.Single(r => r.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Limits max"));
        var texts = maxRow.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("5", texts);
        Assert.Contains("9", texts);
        Assert.Contains("changed", maxRow.Classes);
        Assert.True(maxRow.Bounds.Height > 0);
        Assert.NotNull(maxRow.Background);
        var nameRow = rows.Single(r => r.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Name"));
        Assert.DoesNotContain("changed", nameRow.Classes);
        var heads = comparison.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("Base", heads);
        Assert.Contains("This scope", heads);

        foreach (var label in new[] { "Add Test Here", "Override This Test", "Remove In This Scope", "Revert To Base" })
            Assert.True(pane.GetVisualDescendants().OfType<Button>().Single(b => ButtonLabel(b) == label).IsEffectivelyEnabled, label);
        window.Close();
    }

    [AvaloniaFact]
    public void A_test_added_in_a_model_layer_shows_the_not_in_the_base_suite_notice_and_a_model_tint()
    {
        var scope = New(Definition(), 1);
        var pane = new ScopePane { DataContext = scope };
        var window = new Window { Width = 1400, Height = 900, Content = pane };
        window.Show();
        scope.SelectedTest = scope.Tests.First(t => t.Test.Id == "m1");
        Dispatcher.UIThread.RunJobs();

        Assert.Single(pane.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("origin-model"));
        Assert.Contains(pane.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Not in the base suite" && t.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void The_outline_pane_tints_the_rows_of_tests_set_by_a_layer()
    {
        var d = Definition();
        var outline = new OutlineViewModel(d, () => { });
        var pane = new OutlinePane { DataContext = outline };
        var window = new Window { Width = 1200, Height = 800, Content = pane };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(pane.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("origin-make") || b.Classes.Contains("origin-model"));

        outline.SetOrigins(new Dictionary<string, string> { ["a"] = ResolvedOrigin.Make, ["b"] = ResolvedOrigin.Model });
        Dispatcher.UIThread.RunJobs();
        Assert.Single(pane.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("origin-make"));
        Assert.Single(pane.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("origin-model"));
        Assert.True(pane.Bounds.Width > 0 && pane.Bounds.Height > 0);
        window.Close();
    }
}
