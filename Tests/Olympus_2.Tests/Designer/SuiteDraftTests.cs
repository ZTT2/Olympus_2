using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The draft editor: tests list (add, remove, move), test form, live problems and saving through the manager.</summary>
public sealed class SuiteDraftTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly SuiteManager _manager = new();

    public SuiteDraftTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private SuiteDraftViewModel NewEditor(out SuiteVersion draft)
    {
        var suite = _manager.GetSuiteByModality("CT")!;
        draft = _manager.CreateDraft(suite.Id, null);
        return new SuiteDraftViewModel(_manager, draft.Id, SuiteDefinition.FromJson(draft.Definition));
    }

    [AvaloniaFact]
    public void Add_remove_and_move_change_the_test_order()
    {
        var vm = NewEditor(out _);
        var count = vm.Tests.Count;
        vm.AddTestCommand.Execute(null);
        vm.AddTestCommand.Execute(null);
        Assert.Equal(count + 2, vm.Tests.Count);
        Assert.Equal(vm.Tests.Select(t => t.Id), vm.Definition.Tests.Select(t => t.Id));

        var added = vm.SelectedTest!;
        var index = vm.Tests.IndexOf(added);
        vm.MoveTestUpCommand.Execute(null);
        Assert.Equal(index - 1, vm.Tests.IndexOf(added));
        Assert.Equal(vm.Tests.Select(t => t.Id), vm.Definition.Tests.Select(t => t.Id));
        vm.MoveTestDownCommand.Execute(null);
        Assert.Equal(index, vm.Tests.IndexOf(added));

        vm.RemoveTestCommand.Execute(null);
        Assert.Equal(count + 1, vm.Tests.Count);
        Assert.DoesNotContain(added, vm.Definition.Tests);
        Assert.NotNull(vm.SelectedTest);
    }

    [AvaloniaFact]
    public void Edits_are_saved_to_the_draft_through_the_manager()
    {
        var vm = NewEditor(out var draft);
        vm.AddTestCommand.Execute(null);
        var editor = vm.Editor!;
        editor.Id = "linear";
        editor.Formula = "mean(a, b)";
        editor.LimitMin = "1";
        editor.AddInputCommand.Execute(null);
        editor.Inputs[0].Id = "a";
        editor.Inputs[0].Nominal = "5.5";
        Assert.True(vm.IsDirty);
        Assert.True(vm.SaveCommand.CanExecute(null));

        vm.SaveCommand.Execute(null);

        Assert.False(vm.IsDirty);
        var saved = SuiteDefinition.FromJson(_manager.GetVersion(draft.Id)!.Definition).Find("linear")!;
        Assert.Equal("mean(a, b)", saved.Formula);
        Assert.Equal("1", saved.Limits!.Min);
        Assert.Equal(5.5, saved.Inputs[0].Nominal);
    }

    [AvaloniaFact]
    public void Problems_follow_the_edits()
    {
        var vm = NewEditor(out _);
        vm.AddTestCommand.Execute(null);
        vm.Editor!.Formula = "{nosuchvariable} + 1";
        Assert.True(vm.ErrorCount > 0);
        Assert.Contains(vm.Problems, p => p.IsError && p.Code.StartsWith("F2"));
        vm.Editor!.Formula = "1 + 1";
        Assert.DoesNotContain(vm.Problems, p => p.Code.StartsWith("F2"));
    }

    [AvaloniaFact]
    public void A_saved_draft_that_is_no_longer_a_draft_shows_the_refusal()
    {
        var vm = NewEditor(out var draft);
        vm.AddTestCommand.Execute(null);
        _manager.DeleteDraft(draft.Id);
        vm.SaveCommand.Execute(null);
        Assert.NotEmpty(vm.SaveError);
        Assert.True(vm.IsDirty);
    }

    [AvaloniaFact]
    public void Save_is_refused_for_a_user_who_is_not_an_administrator()
    {
        var vm = NewEditor(out _);
        vm.AddTestCommand.Execute(null);
        GlobalConfig.currentUser = new User { Username = "tech", AccessLevel = AccessLevels.Administrator + 1 };
        vm.SaveCommand.Execute(null);
        Assert.NotEmpty(vm.SaveError);
        Assert.True(vm.IsDirty);
    }

    [AvaloniaFact]
    public void The_form_shows_base_values_and_marks_changed_fields()
    {
        var baseTest = new SuiteTest { Id = "t", Name = "T", Formula = "a", Limits = new SuiteLimits { Min = "1" } };
        var copy = SuiteDefinition.FromJson(new SuiteDefinition { Tests = { baseTest } }.ToJson()).Tests[0];
        var edits = 0;
        var form = new TestEditorViewModel(copy, () => edits++, baseTest);

        Assert.True(form.ShowBase);
        Assert.False(form.IsChanged);
        form.Formula = "a * 2";
        Assert.True(form.IsFormulaChanged);
        Assert.True(form.IsChanged);
        Assert.Equal("a", form.BaseFormula);
        Assert.Equal("1", form.BaseLimitMin);
        Assert.False(form.IsLimitsChanged);
        Assert.Equal(1, edits);
        Assert.Equal("a", baseTest.Formula);
    }
}
