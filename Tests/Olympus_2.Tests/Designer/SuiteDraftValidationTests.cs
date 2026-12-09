using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>
/// WP-22a: the draft validates after a short pause (the validation timer), not on every keystroke; <see cref="SuiteDraftViewModel.EnsureValidated"/>
/// gives fresh problems at once; the edit count and the cheap "edits since the baseline" flag.
/// </summary>
public sealed class SuiteDraftValidationTests : AdminDatabaseTests
{
    private readonly List<FakeTimer> _timers = new();

    public override void Dispose()
    {
        SuiteDraftViewModel.ValidationTimerFactory = null;
        SuiteDraftViewModel.TimerFactory = null;
        base.Dispose();
    }

    private static SuiteTest Valid(string id) => new()
    {
        Id = id, Name = "Valid " + id, Section = "Group", Formula = "{x.mean}", Decimals = 1,
        Inputs = { new SuiteInput { Id = "x", Label = "Reading", Readings = "n" } }
    };

    private SuiteDraftViewModel NewDraft(FakeTimer? timer)
    {
        var suite = SuiteManager.GetSuiteByModality("CT")!;
        var draft = SuiteManager.CreateDraft(suite.Id, null);
        var definition = SuiteDefinition.FromJson(draft.Definition);
        definition.Tests.Add(Valid("v1"));
        return new SuiteDraftViewModel(draft.Id, definition, validationTimer: timer);
    }

    private static bool HasBrokenFormula(SuiteDraftViewModel vm) => vm.Problems.Any(p => p.IsError && p.Code.StartsWith("F2") && p.TestId == "v1");

    private static void Break(SuiteDraftViewModel vm)
    {
        vm.SelectedTest = vm.Definition.Find("v1");
        vm.Editor!.Formula = "{nosuchvariable} + 1";
    }

    [AvaloniaFact]
    public void An_edit_leaves_the_problems_as_they_were_until_the_pause_ends()
    {
        var timer = new FakeTimer();
        var vm = NewDraft(timer);
        Break(vm);
        Assert.False(HasBrokenFormula(vm));
        Assert.True(timer.Running);
        Assert.Equal(SuiteDraftViewModel.ValidationDelay, timer.Interval);

        timer.Fire();

        Assert.True(HasBrokenFormula(vm));
        Assert.False(timer.Running);
    }

    [AvaloniaFact]
    public void EnsureValidated_after_an_edit_gives_the_fresh_problems_at_once()
    {
        var timer = new FakeTimer();
        var vm = NewDraft(timer);
        Break(vm);

        vm.EnsureValidated();

        Assert.True(HasBrokenFormula(vm));
        Assert.True(vm.HasErrors);
        Assert.False(timer.Running);
    }

    [AvaloniaFact]
    public void Without_a_timer_an_edit_validates_at_once()
    {
        var vm = NewDraft(null);
        Break(vm);
        Assert.True(HasBrokenFormula(vm));
    }

    [AvaloniaFact]
    public void Stop_stops_the_validation_timer_and_a_late_tick_does_nothing()
    {
        var timer = new FakeTimer();
        var vm = NewDraft(timer);
        Break(vm);

        vm.Stop();

        Assert.False(timer.Running);
        timer.Fire();
        Assert.False(HasBrokenFormula(vm));
    }

    [AvaloniaFact]
    public void Undo_replaces_the_definition_validates_at_once_and_stops_the_timer()
    {
        var timer = new FakeTimer();
        var vm = NewDraft(timer);
        Break(vm);
        vm.Editor!.Name = "Renamed";   // a second field, so Undo takes back only the name
        Assert.True(timer.Running);

        vm.UndoCommand.Execute(null);

        Assert.False(timer.Running);
        Assert.True(HasBrokenFormula(vm));
    }

    [AvaloniaFact]
    public void The_edit_count_grows_on_every_edit_and_on_undo()
    {
        var vm = NewDraft(new FakeTimer());
        var start = vm.EditCount;
        Break(vm);
        Assert.Equal(start + 1, vm.EditCount);
        vm.UndoCommand.Execute(null);
        Assert.Equal(start + 2, vm.EditCount);
    }

    [AvaloniaFact]
    public void The_edits_since_baseline_flag_is_cheap_and_the_leave_check_compares_the_definition()
    {
        var vm = NewDraft(new FakeTimer());
        vm.MarkEditBaseline();
        Assert.False(vm.HasEditsSinceBaseline);
        Assert.False(vm.HasPendingEdits);

        vm.SelectedTest = vm.Definition.Find("v1");
        vm.Editor!.Name = "Changed";
        Assert.True(vm.HasEditsSinceBaseline);
        Assert.True(vm.HasPendingEdits);

        vm.UndoCommand.Execute(null);
        Assert.True(vm.HasEditsSinceBaseline);   // edited since the baseline, but back where it was
        Assert.False(vm.HasPendingEdits);

        vm.MarkEditBaseline();
        Assert.False(vm.HasEditsSinceBaseline);
    }

    [AvaloniaFact]
    public void A_test_form_edit_runs_one_validation_per_pause_and_the_form_lists_the_drafts_problems()
    {
        var formTimers = new List<FakeTimer>();
        SuiteDraftViewModel.TimerFactory = () => { var t = new FakeTimer(); formTimers.Add(t); return t; };
        var timer = new FakeTimer();
        var vm = NewDraft(timer);
        var before = SuiteValidator.ValidateCount;
        Break(vm);
        Assert.Equal(0, SuiteValidator.ValidateCount - before);

        foreach (var t in formTimers.Where(t => t.Running).ToList()) t.Fire();   // the form's tick first: it reads the draft's problems
        Assert.Equal(0, SuiteValidator.ValidateCount - before);
        timer.Fire();                                                             // the draft checks the edited test and hands the form its problems

        Assert.Equal(0, SuiteValidator.ValidateCount - before);                  // TST-05: only the edited test and its readers
        Assert.Contains(vm.Editor!.Problems, p => p.IsError && p.Code.StartsWith("F2"));
        Assert.True(HasBrokenFormula(vm));
        Assert.True(vm.IsValidationStale);                                        // the whole suite still waits for the next screen change

        vm.EnsureValidated();
        Assert.Equal(1, SuiteValidator.ValidateCount - before);
        Assert.True(HasBrokenFormula(vm));
    }

    [AvaloniaFact]
    public void A_test_form_edit_checks_only_that_test_and_its_readers_and_a_structure_edit_the_whole_suite()
    {
        var timer = new FakeTimer();
        var vm = NewDraft(timer);
        var before = SuiteValidator.ValidateCount;
        Break(vm);
        timer.Fire();
        Assert.Equal(0, SuiteValidator.ValidateCount - before);
        Assert.InRange(vm.LastPartialValidationSize, 1, vm.Definition.Tests.Count);

        vm.AddTestCommand.Execute(null);                                          // structure: the pause validates everything
        timer.Fire();
        Assert.Equal(1, SuiteValidator.ValidateCount - before);
        Assert.False(vm.IsValidationStale);
    }

    [AvaloniaFact]
    public void Stop_closes_the_test_form_so_its_timers_stop()
    {
        SuiteDraftViewModel.TimerFactory = () => new FakeTimer();
        var vm = NewDraft(new FakeTimer());
        vm.SelectedTest = vm.Definition.Find("v1");
        var form = vm.Editor!;

        vm.Stop();

        Assert.Null(vm.Editor);
        Assert.True(form.IsDisposed);
    }
}
