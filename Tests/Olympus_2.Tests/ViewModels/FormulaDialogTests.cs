using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Edit Formula dialog (LAY-002, task 1.5). The five formula boxes of the test form open it through
/// <see cref="TestEditorViewModel.ExpandFormulaCommand"/>; the dialog is shown in a real <see cref="DialogHost"/> so the
/// test can reach the view model the dialog is showing. Apply writes the text back, Cancel leaves the box alone, the dialog
/// checks its working copy, and its view draws.
/// </summary>
public sealed class FormulaDialogTests
{
    private const string Edited = "1+2";

    private static SuiteTest NewTest() => new()
    {
        Id = "t1",
        Name = "Output",
        When = "{x} > 0",
        Formula = "1+1",
        Limits = new SuiteLimits { Min = "0.5", Max = "2", Pass = "{x} > 0" }
    };

    private static DialogManager Registered()
    {
        var dialog = new DialogManager();
        dialog.Register<FormulaDialogView, FormulaDialogViewModel>();
        return dialog;
    }

    private static TestEditorViewModel NewEditor(SuiteTest test, DialogManager dialog) =>
        new(test, () => { }, null, new TestEditorContext { DialogProvider = () => dialog });

    private static string Box(TestEditorViewModel vm, string which) => which switch
    {
        "Condition" => vm.Condition,
        "Formula" => vm.Formula,
        "LimitMin" => vm.LimitMin,
        "LimitMax" => vm.LimitMax,
        _ => vm.LimitPass
    };

    private static (Window Window, DialogHost Host) ShowHost(DialogManager dialog)
    {
        var host = new DialogHost { Manager = dialog };
        var window = new Window { Width = 1200, Height = 900, Content = new Grid { Children = { host } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, host);
    }

    /// <summary>The view model of the dialog the host is showing.</summary>
    private static FormulaDialogViewModel ShownDialog(DialogHost host)
    {
        Dispatcher.UIThread.RunJobs();
        return host.GetVisualDescendants().OfType<Control>().Select(c => c.DataContext).OfType<FormulaDialogViewModel>().Distinct().Single();
    }

    [AvaloniaTheory]
    [InlineData("Condition")]
    [InlineData("Formula")]
    [InlineData("LimitMin")]
    [InlineData("LimitMax")]
    [InlineData("LimitPass")]
    public void Apply_hands_the_edited_text_back_to_its_box(string which)
    {
        var dialog = Registered();
        var test = NewTest();
        var editor = NewEditor(test, dialog);
        var (window, host) = ShowHost(dialog);
        try
        {
            var before = Box(editor, which);
            editor.ExpandFormulaCommand.Execute(which);

            var shown = ShownDialog(host);
            Assert.Equal(before, shown.Text);
            shown.Text = Edited;
            shown.ApplyCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(Edited, Box(editor, which));
            Assert.NotEqual(before, Box(editor, which));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("Condition")]
    [InlineData("Formula")]
    [InlineData("LimitMin")]
    [InlineData("LimitMax")]
    [InlineData("LimitPass")]
    public void Cancel_leaves_its_box_unchanged(string which)
    {
        var dialog = Registered();
        var test = NewTest();
        var editor = NewEditor(test, dialog);
        var (window, host) = ShowHost(dialog);
        try
        {
            var before = Box(editor, which);
            editor.ExpandFormulaCommand.Execute(which);

            var shown = ShownDialog(host);
            shown.Text = Edited;
            shown.CancelCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(before, Box(editor, which));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("Condition", FormulaPart.When)]
    [InlineData("Formula", FormulaPart.Formula)]
    [InlineData("LimitMin", FormulaPart.Min)]
    [InlineData("LimitMax", FormulaPart.Min)]
    [InlineData("LimitPass", FormulaPart.Pass)]
    public void The_dialog_checks_each_box_against_its_own_context(string which, FormulaPart part)
    {
        var dialog = Registered();
        var test = NewTest();
        var editor = NewEditor(test, dialog);
        var (window, host) = ShowHost(dialog);
        try
        {
            editor.ExpandFormulaCommand.Execute(which);

            var shown = ShownDialog(host);
            Assert.NotNull(shown.Context);
            Assert.Equal(part, shown.Context!.Part);
            Assert.Equal("t1", shown.Context.TestId);
            shown.CancelCommand.Execute(null);
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void Errors_list_the_problems_of_the_working_copy_and_clear_when_it_is_valid()
    {
        var vm = new FormulaDialogViewModel(new DialogManager(), "Edit formula", "1+1", null, _ => { });
        Assert.Empty(vm.Errors);

        vm.Text = "1 +";
        Assert.NotEmpty(vm.Errors);
        Assert.All(vm.Errors, e =>
        {
            Assert.False(string.IsNullOrEmpty(e.Code));
            Assert.False(string.IsNullOrEmpty(e.Message));
        });

        vm.Text = "1+1";
        Assert.Empty(vm.Errors);
    }

    [AvaloniaFact]
    public void The_dialog_view_constructs_with_its_view_model_and_draws_in_a_window()
    {
        var vm = new FormulaDialogViewModel(new DialogManager(), "Edit formula", "1+1", null, _ => { });
        var view = new FormulaDialogView { DataContext = vm };
        var window = new Window { Width = 900, Height = 700, Content = view };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.Same(vm, view.DataContext);
            Assert.True(view.IsEffectivelyVisible);
        }
        finally
        {
            window.Close();
        }
    }
}
