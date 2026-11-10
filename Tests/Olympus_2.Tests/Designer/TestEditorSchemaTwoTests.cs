using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The draft editor form for schema 2: Informational kind, condition, readings, symbols, Rename… and the remove warning.</summary>
public sealed class TestEditorSchemaTwoTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly SuiteManager _manager = new();

    public TestEditorSchemaTwoTests()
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

    private SuiteDraftViewModel NewDraft(out SuiteVersion draft)
    {
        var suite = _manager.GetSuiteByModality("CT")!;
        draft = _manager.CreateDraft(suite.Id, null);
        return new SuiteDraftViewModel(_manager, draft.Id, SuiteDefinition.FromJson(draft.Definition));
    }

    private static TestEditorViewModel FormOf(SuiteTest test, SuiteDefinition? definition = null, bool published = false,
        Func<IReadOnlyCollection<string>, (int, int)>? count = null) =>
        new(test, () => { }, null, new TestEditorContext
        {
            Definition = definition ?? new SuiteDefinition { Tests = { test } },
            Modality = "CT",
            IsPublished = _ => published,
            CountResults = count ?? (_ => (0, 0))
        });

    private static SuiteTest Numeric(string id) => new()
    {
        Id = id, Name = id, Formula = "a", Limits = new SuiteLimits { Min = "1", Max = "2" },
        Inputs = { new SuiteInput { Id = "a", Label = "A" } }
    };

    [AvaloniaFact]
    public void Kind_informational_hides_and_clears_the_limits_and_round_trips()
    {
        var test = Numeric("kvp");
        var form = FormOf(test);
        Assert.True(form.HasLimits);

        form.Kind = "Informational";

        Assert.Equal(SuiteTest.Informational, test.Kind);
        Assert.Null(test.Limits);
        Assert.False(form.HasLimits);
        Assert.True(form.IsInformational);
        Assert.Equal(string.Empty, form.LimitMin);

        var reloaded = SuiteDefinition.FromJson(new SuiteDefinition { Tests = { test } }.ToJson()).Tests[0];
        Assert.True(reloaded.IsInformational);
        Assert.Equal("Informational", FormOf(reloaded).Kind);
    }

    [AvaloniaFact]
    public void The_condition_is_saved_and_validated_with_the_unit_attributes()
    {
        var test = Numeric("kvp");
        var form = FormOf(test);

        form.Condition = "{unit.make} = \"Siemens\"";
        Assert.Equal("{unit.make} = \"Siemens\"", test.When);
        Assert.Equal(string.Empty, form.ConditionProblem);

        form.Condition = "{a} > 1";
        Assert.Equal("{a} > 1", test.When);
        Assert.StartsWith("F216", form.ConditionProblem);

        form.Condition = " ";
        Assert.Null(test.When);
        Assert.Equal(string.Empty, form.ConditionProblem);
    }

    [AvaloniaFact]
    public void The_draft_problems_list_reports_a_condition_that_reads_an_input()
    {
        var vm = NewDraft(out _);
        vm.AddTestCommand.Execute(null);
        vm.Editor!.AddInputCommand.Execute(null);
        vm.Editor.Condition = "{input1} > 1";
        Assert.Contains(vm.Problems, p => p.Code == "F216");
    }

    [AvaloniaFact]
    public void Readings_are_saved_and_one_is_stored_as_null()
    {
        var test = Numeric("kvp");
        var form = FormOf(test);
        var row = form.Inputs[0];

        row.Readings = "3";
        Assert.Equal("3", test.Inputs[0].Readings);
        Assert.Equal(string.Empty, row.ReadingsProblem);

        row.Readings = "n";
        Assert.Equal("n", test.Inputs[0].Readings);

        row.Readings = "1";
        Assert.Null(test.Inputs[0].Readings);
        Assert.Equal("1", row.Readings);

        row.Readings = "20";
        Assert.Equal("20", test.Inputs[0].Readings);
        row.Readings = "21";
        Assert.NotEqual(string.Empty, row.ReadingsProblem);
    }

    [AvaloniaFact]
    public void Symbols_are_saved_and_empty_ones_are_absent()
    {
        var test = Numeric("kvp");
        var form = FormOf(test);
        form.Inputs[0].Symbol = " x_1 ";
        Assert.Equal("x_1", test.Inputs[0].Symbol);
        form.Inputs[0].Symbol = "";
        Assert.Null(test.Inputs[0].Symbol);

        var vm = NewDraft(out _);
        vm.AddConstantCommand.Execute(null);
        var constant = vm.Constants[^1];
        constant.Symbol = "mu";
        Assert.Equal("mu", constant.Constant.Symbol);
        constant.Symbol = "  ";
        Assert.Null(constant.Constant.Symbol);
        Assert.True(vm.IsDirty);
    }

    [AvaloniaFact]
    public void Rename_appends_the_previous_id_and_reports_the_count()
    {
        var test = Numeric("kvp");
        var other = Numeric("mas");
        var definition = new SuiteDefinition { Tests = { test, other } };
        var asked = new List<string>();
        var form = FormOf(test, definition, published: true, count: ids =>
        {
            asked.AddRange(ids);
            return (214, 31);
        });
        Assert.True(form.CanRename);
        Assert.False(form.IsIdEditable);
        form.Id = "changed";
        Assert.Equal("kvp", test.Id);

        form.RenameCommand.Execute(null);
        Assert.True(form.IsRenaming);
        Assert.Equal("214 results across 31 units stay linked through the previous id", form.RenameCountText);
        Assert.Equal(new[] { "kvp" }, asked);

        form.NewId = "kvpAccuracy";
        form.ApplyRenameCommand.Execute(null);

        Assert.Equal("kvpAccuracy", test.Id);
        Assert.Equal(new[] { "kvp" }, test.PreviousIds);
        Assert.False(form.IsRenaming);
        Assert.Equal(string.Empty, form.RenameError);

        form.RenameCommand.Execute(null);
        Assert.Contains("kvp", asked.Skip(1));
        form.NewId = "kvpFinal";
        form.ApplyRenameCommand.Execute(null);
        Assert.Equal(new[] { "kvp", "kvpAccuracy" }, test.PreviousIds);
    }

    [AvaloniaFact]
    public void Rename_is_refused_for_a_bad_or_duplicate_id()
    {
        var test = Numeric("kvp");
        var other = Numeric("mas");
        other.PreviousIds = new List<string> { "oldMas" };
        var form = FormOf(test, new SuiteDefinition { Tests = { test, other } }, published: true);
        form.RenameCommand.Execute(null);

        foreach (var bad in new[] { "", "Bad id", "1abc", "MAS2", "mas", "MAS", "oldMas" })
        {
            form.NewId = bad;
            form.ApplyRenameCommand.Execute(null);
            Assert.NotEqual(string.Empty, form.RenameError);
            Assert.Equal("kvp", test.Id);
            Assert.Null(test.PreviousIds);
            Assert.True(form.IsRenaming);
        }
    }

    [AvaloniaFact]
    public void A_test_that_was_never_published_just_has_its_id_edited()
    {
        var test = Numeric("kvp");
        var form = FormOf(test, published: false);
        Assert.False(form.CanRename);
        Assert.True(form.IsIdEditable);
        form.Id = "kvp2";
        Assert.Equal("kvp2", test.Id);
        Assert.Null(test.PreviousIds);
    }

    [AvaloniaFact]
    public void Remove_asks_only_when_results_exist_with_the_exact_text()
    {
        var vm = NewDraft(out _);
        vm.AddTestCommand.Execute(null);
        var test = vm.SelectedTest!;
        var count = vm.Tests.Count;

        vm.CountResults = _ => (214, 31);
        vm.RemoveTestCommand.Execute(null);
        Assert.True(vm.IsConfirmingRemove);
        Assert.Equal("214 results across 31 units will be listed under 'No longer in suite'.", vm.RemoveConfirmText);
        Assert.Equal(count, vm.Tests.Count);

        vm.CancelRemoveCommand.Execute(null);
        Assert.False(vm.IsConfirmingRemove);
        Assert.Contains(test, vm.Tests);

        vm.RemoveTestCommand.Execute(null);
        vm.ConfirmRemoveCommand.Execute(null);
        Assert.DoesNotContain(test, vm.Tests);
        Assert.Equal(count - 1, vm.Tests.Count);

        vm.AddTestCommand.Execute(null);
        vm.CountResults = _ => (0, 0);
        var second = vm.SelectedTest!;
        vm.RemoveTestCommand.Execute(null);
        Assert.False(vm.IsConfirmingRemove);
        Assert.DoesNotContain(second, vm.Tests);
    }

    [Fact]
    public void Stored_results_are_counted_per_id_set()
    {
        var (_, unit) = _db.AddSiteAndUnit();
        TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
        TestingTestData.CompleteSession(unit, new DateTime(2026, 4, 1));
        var protocol = TestProtocolService.For(unit.Modality)!;
        var id = protocol.Tests[0].Id;

        var (results, units) = TestManager.CountStoredResults(new[] { id.ToUpperInvariant(), "noSuchTest" });
        Assert.Equal(2, results);
        Assert.Equal(1, units);
        Assert.Equal((0, 0), TestManager.CountStoredResults(new[] { "noSuchTest" }));
        Assert.Equal((0, 0), TestManager.CountStoredResults(Array.Empty<string>()));
    }

    [Fact]
    public void Stored_results_are_counted_only_for_the_suites_modality()
    {
        var (_, unit) = _db.AddSiteAndUnit();
        TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
        var protocol = TestProtocolService.For(unit.Modality)!;
        var ids = new[] { protocol.Tests[0].Id };
        var other = Olympus_2.Data.Modalities.Is(protocol.UnitType, Olympus_2.Data.Modalities.MRI) ? Olympus_2.Data.Modalities.CT : Olympus_2.Data.Modalities.MRI;

        Assert.Equal((1, 1), TestManager.CountStoredResults(ids, protocol.UnitType));
        Assert.Equal((0, 0), TestManager.CountStoredResults(ids, other));
        Assert.Equal((1, 1), TestManager.CountStoredResults(ids, null));
    }
}
