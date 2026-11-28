using System.Linq;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>
/// WP-34d characterisation (finding A22-25, decision Q19 (b)): the four ways to add a test (ribbon button, Ctrl+N, Add To Suite, the scope's Add Test Here)
/// each keep their own placement; they share only how the id is chosen and how a new numbered test is built. These pin id, fields and insertion point of each path.
/// </summary>
public sealed class AddTestPathsTests : AdminDatabaseTests
{
    private static SuiteTest T(string id, string section) => new() { Id = id, Name = "Test " + id, Section = section };

    /// <summary>Flat order a1, b1, a2 (section A is not contiguous), plus a test called "test1" in B.</summary>
    private static SuiteDefinition Definition()
    {
        var d = new SuiteDefinition();
        d.Tests.Add(T("a1", "A"));
        d.Tests.Add(T("b1", "B"));
        d.Tests.Add(T("a2", "A"));
        d.Tests.Add(T("test1", "B"));
        return d;
    }

    private static string Order(SuiteDefinition d) => string.Join(",", d.Tests.Select(t => t.Id));

    private static string Shape(SuiteTest t) =>
        $"{t.Id}|{t.Name}|{t.Section}|{t.Kind}|{t.Formula}|{t.Inputs.Count}|{t.Limits == null}|{t.PreviousIds?.Count ?? 0}|{t.Decimals}|{t.ResultUnit}";

    private SuiteDraftViewModel NewDraft(SuiteDefinition d)
    {
        var draft = SuiteManager.CreateDraft(SuiteManager.GetSuiteByModality("CT")!.Id, null, true);
        return new SuiteDraftViewModel(draft.Id, d);
    }

    [AvaloniaFact]
    public void Ribbon_button_inserts_right_after_the_selected_test_in_the_flat_list()
    {
        var d = Definition();
        var vm = NewDraft(d);
        vm.SelectedTest = d.Find("a1");
        vm.AddTestCommand.Execute(null);

        Assert.Equal("a1,test2,b1,a2,test1", Order(d));
        Assert.Equal(d.Tests.Select(t => t.Id), vm.Tests.Select(t => t.Id));
        Assert.Equal(Shape(new SuiteTest { Id = "test2", Name = "New test 2", Section = "A" }), Shape(d.Find("test2")!));
        Assert.Same(d.Find("test2"), vm.SelectedTest);
        Assert.True(vm.IsDirty);
    }

    [AvaloniaFact]
    public void Ribbon_button_without_a_selection_goes_to_the_end_in_General()
    {
        var d = Definition();
        var vm = NewDraft(d);
        vm.SelectedTest = null;
        vm.AddTestCommand.Execute(null);

        Assert.Equal("a1,b1,a2,test1,test2", Order(d));
        Assert.Equal(Shape(new SuiteTest { Id = "test2", Name = "New test 2", Section = "General" }), Shape(d.Tests.Last()));
    }

    [AvaloniaFact]
    public void Ctrl_N_outline_add_goes_after_the_last_test_of_the_selected_section()
    {
        var d = Definition();
        var vm = NewDraft(d);
        vm.SelectedTest = d.Find("a1");
        vm.Outline.AddTestCommand.Execute(null);

        Assert.Equal("a1,b1,a2,test2,test1", Order(d));
        Assert.Equal(Shape(new SuiteTest { Id = "test2", Name = "New test 2", Section = "A" }), Shape(d.Find("test2")!));
        Assert.Same(d.Find("test2"), vm.Outline.SelectedTest);
    }

    [AvaloniaFact]
    public void Outline_add_clears_a_filter_that_would_hide_the_new_test_but_the_ribbon_button_does_not()
    {
        var d = Definition();
        var vm = NewDraft(d);
        vm.Outline.Filter = "a1";
        vm.Outline.AddTest();
        Assert.Equal(string.Empty, vm.Outline.Filter);

        var d2 = Definition();
        var vm2 = NewDraft(d2);
        vm2.Outline.Filter = "a1";
        vm2.SelectedTest = d2.Find("a1");
        vm2.AddTestCommand.Execute(null);
        Assert.Equal("a1", vm2.Outline.Filter);
    }

    [AvaloniaFact]
    public void Both_draft_paths_skip_a_taken_number_the_same_way()
    {
        var d = Definition();
        d.Tests.Add(T("test2", "B"));
        var vm = NewDraft(d);
        vm.SelectedTest = d.Find("a1");
        vm.AddTestCommand.Execute(null);
        Assert.Equal("test3", vm.SelectedTest!.Id);
        vm.Outline.AddTest("B");
        Assert.Equal("test4", vm.Outline.SelectedTest!.Id);
    }

    [AvaloniaFact]
    public void Add_to_suite_places_the_copy_after_the_last_test_of_its_section_with_a_free_id()
    {
        var lib = new LibraryViewModel();
        var entry = lib.SaveToLibrary(new SuiteTest { Id = "a1", Name = "Lib", Section = "A", Formula = "{x}", Inputs = { new SuiteInput { Id = "x", Label = "X" } } }, null)!;
        var d = Definition();
        var vm = NewDraft(d);
        var added = lib.AddToSuite(entry, vm)!;

        Assert.Equal("a12", added.Id);
        Assert.Equal("a1,b1,a2,a12,test1", Order(d));
        Assert.Equal("A", added.Section);
        Assert.Same(added, vm.Outline.SelectedTest);
        Assert.Contains(added, vm.Tests);
    }

    [AvaloniaFact]
    public void Add_test_here_in_a_scope_writes_an_add_op_after_the_selected_test_and_skips_ids_used_by_ops()
    {
        var d = Definition();
        d.Overrides.Add(new OverrideLayer { Make = "Siemens", Ops = { new OverrideOp { Op = OverrideOp.Add, Test = T("test2", "A"), After = "a1" } } });
        var scope = new ScopeViewModel(d, () => { });
        scope.SelectedLayer = scope.Layers[0];
        scope.SelectedTest = scope.Tests.First(t => t.Test.Id == "a2");
        scope.AddTestHereCommand.Execute(null);

        var op = d.Overrides[0].Ops.Single(o => o.Op == OverrideOp.Add && o.Test!.Id != "test2");
        Assert.Equal("a2", op.After);
        Assert.Equal(Shape(new SuiteTest { Id = "test3", Name = "New test 3", Section = "A" }), Shape(op.Test!));
        Assert.Equal(4, d.Tests.Count);
    }
}
