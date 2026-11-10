using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Tests.SuiteFormulas;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>The FormulaEditor control in a headless window: highlight layer, normalization and Errors.</summary>
public class FormulaEditorTests
{
    private static Window Show(Control content)
    {
        var window = new Window { Width = 800, Height = 600, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static T Part<T>(FormulaEditor editor, string name) where T : Control =>
        editor.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    [AvaloniaFact]
    public void Typing_updates_highlight_runs()
    {
        var editor = new FormulaEditor { Context = FormulaEditorModelTests.Context() };
        var window = Show(editor);
        try
        {
            var highlight = Part<TextBlock>(editor, "PART_Highlight");
            var input = Part<TextBox>(editor, "PART_Input");

            editor.Text = "sqrt({kvp80}) + 2";
            Dispatcher.UIThread.RunJobs();

            Assert.NotNull(highlight.Inlines);
            Assert.True(highlight.Inlines!.Count > 1, $"{highlight.Inlines.Count} inline(s)");
            Assert.Equal(editor.Text, string.Concat(highlight.Inlines.OfType<Run>().Select(r => r.Text)));
            Assert.Equal(editor.Text, input.Text);

            // Typing into the input layer flows back to Text.
            input.Text = "1 + 2";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("1 + 2", editor.Text);
            Assert.Equal("1 + 2", string.Concat(highlight.Inlines!.OfType<Run>().Select(r => r.Text)));

            // Characters the lexer reads in place (×, ≤, curly quotes) stay as typed, so positions match the screen.
            editor.Text = "2×3 // note";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("2×3 // note", editor.Text);
            Assert.Equal("2×3 // note", input.Text);
            Assert.Equal("2×3 // note", string.Concat(highlight.Inlines!.OfType<Run>().Select(r => r.Text)));

            Assert.NotNull(window.CaptureRenderedFrame());
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Errors_property_updates_for_unknown_input()
    {
        var editor = new FormulaEditor { Context = FormulaEditorModelTests.Context() };
        var window = Show(editor);
        try
        {

            editor.Text = "{kvp8} + 1";
            editor.ValidateNow();

            var error = Assert.Single(editor.Errors);
            Assert.Equal("Unknown variable {kvp8} — did you mean {kvp80}?", error.Message);
            Assert.Equal("{kvp80}", FormulaEditorModel.FixFor(editor.Text!, error));
            var highlight = Part<TextBlock>(editor, "PART_Highlight");
            Assert.Contains(highlight.Inlines!.OfType<Run>(), r => r.Text?.Contains("kvp8", StringComparison.Ordinal) == true && r.TextDecorations is not null);

            editor.Text = "{kvp80} + 1";
            editor.ValidateNow();
            Assert.Empty(editor.Errors);

            editor.Text = "";
            editor.ValidateNow();
            Assert.Empty(editor.Errors);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Without_a_context_only_parse_errors_are_shown()
    {
        var editor = new FormulaEditor();
        var window = Show(editor);
        try
        {
            editor.Text = "{kvp8} + 1";
            editor.ValidateNow();
            Assert.Empty(editor.Errors);

            editor.Text = "(1 +";
            editor.ValidateNow();
            Assert.NotEmpty(editor.Errors);

            // Setting a context re-validates.
            editor.Text = "{kvp8} + 1";
            editor.Context = FormulaEditorModelTests.Context();
            editor.ValidateNow();
            Assert.Single(editor.Errors);
        }
        finally
        {
            window.Close();
        }
    }

    // Keys go through FormulaEditor.HandleKey (internal), which runs the editor's tunnelling KeyDown
    // handler and reports whether it handled the key.

    [AvaloniaFact]
    public void Ctrl_Enter_raises_FormulaChanged_once()
    {
        var editor = new FormulaEditor { Context = FormulaEditorModelTests.Context(), Text = "1 + 2" };
        var window = Show(editor);
        try
        {
            var raised = 0;
            editor.FormulaChanged += (_, _) => raised++;

            Assert.True(editor.HandleKey(Key.Enter, KeyModifiers.Control));
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(1, raised);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Enter_with_completions_closed_is_left_to_the_text_box()
    {
        var editor = new FormulaEditor { Context = FormulaEditorModelTests.Context(), Text = "1 + 2" };
        var window = Show(editor);
        try
        {
            var raised = 0;
            editor.FormulaChanged += (_, _) => raised++;

            Assert.False(editor.IsCompletionOpen);
            Assert.False(editor.HandleKey(Key.Enter));
            Assert.Equal("1 + 2", editor.Text);
            Assert.Equal(0, raised);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Completion_list_accepts_with_Enter_and_closes_with_Escape()
    {
        var editor = new FormulaEditor { Context = FormulaEditorModelTests.Context() };
        var window = Show(editor);
        try
        {
            var input = Part<TextBox>(editor, "PART_Input");

            editor.Text = "2 * {";
            Dispatcher.UIThread.RunJobs();
            input.CaretIndex = 5;

            // Ctrl+Space opens the list with the first entry preselected; Enter accepts it.
            Assert.True(editor.HandleKey(Key.Space, KeyModifiers.Control));
            Assert.True(editor.IsCompletionOpen);
            Assert.Equal(0, editor.CompletionList!.SelectedIndex);
            Assert.True(editor.HandleKey(Key.Enter));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("2 * {kvp80}", editor.Text);
            Assert.Equal(11, input.CaretIndex);
            Assert.False(editor.IsCompletionOpen);

            // Escape closes the list without changing the text.
            editor.Text = "2 * {";
            Dispatcher.UIThread.RunJobs();
            input.CaretIndex = 5;
            Assert.True(editor.HandleKey(Key.Space, KeyModifiers.Control));
            Assert.True(editor.IsCompletionOpen);
            Assert.True(editor.HandleKey(Key.Escape));
            Assert.False(editor.IsCompletionOpen);
            Assert.Equal("2 * {", editor.Text);

            // With nothing selected, Enter closes the list and is not swallowed.
            Assert.True(editor.HandleKey(Key.Space, KeyModifiers.Control));
            editor.CompletionList!.SelectedIndex = -1;
            Assert.False(editor.HandleKey(Key.Enter));
            Assert.False(editor.IsCompletionOpen);
            Assert.Equal("2 * {", editor.Text);
        }
        finally
        {
            window.Close();
        }
    }
}
