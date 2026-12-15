using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Olympus_2.Controls;
using Olympus_2.Services;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>Q61: the text shortcut behaviour on a multi-line TextBox, driven by keyboard events.</summary>
public class TextShortcutsBehaviorTests
{
    private static (Window Window, TextBox Box) Open(bool multiLine = true, bool password = false)
    {
        TextShortcuts.Personal = () => new Dictionary<string, string>();
        TextShortcuts.Practice = () => new Dictionary<string, string>();
        var box = new TextBox { AcceptsReturn = multiLine, Width = 400, Height = 100 };
        if (password) box.PasswordChar = '*';
        TextShortcutsBehavior.SetIsEnabled(box, true);
        var window = new Window { Content = box, Width = 500, Height = 300 };
        window.Show();
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        return (window, box);
    }

    private static void Type(Window w, string text)
    {
        w.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Space_after_a_shortcut_expands_it_and_Ctrl_Z_brings_the_typed_word_back()
    {
        var (window, box) = Open();
        try
        {
            Type(window, ";nsf");
            Assert.Equal(";nsf", box.Text);
            Assert.True(TextShortcutsBehavior.ListIsOpen(box));
            Type(window, " ");
            Assert.False(TextShortcutsBehavior.ListIsOpen(box));
            Assert.Equal("No significant findings; all tests within limits. ", box.Text);
            window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(";nsf ", box.Text);
        }
        finally { window.Close(); TextShortcuts.ResetSources(); }
    }

    [AvaloniaFact]
    public void Tab_finishes_the_first_match_and_an_unknown_word_is_left_alone()
    {
        var (window, box) = Open();
        try
        {
            Type(window, ";rt");
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Retest after service.", box.Text);
            box.Text = "";
            Type(window, ";zzz ");
            Assert.Equal(";zzz ", box.Text);
        }
        finally { window.Close(); TextShortcuts.ResetSources(); }
    }

    [AvaloniaFact]
    public void Boxes_for_formulas_and_code_never_expand_even_when_they_take_several_lines()
    {
        var (window, box) = Open();
        try
        {
            box.Classes.Add("Formula");
            Type(window, ";nsf"); Type(window, " ");
            Assert.Equal(";nsf ", box.Text);
            box.Classes.Remove("Formula");
            box.Text = "";
            WritingAids.SetOff(box, true);
            Type(window, ";nsf"); Type(window, " ");
            Assert.Equal(";nsf ", box.Text);
        }
        finally { window.Close(); TextShortcuts.ResetSources(); }
    }

    [AvaloniaFact]
    public void An_expansion_leaves_the_boxs_own_undo_history_working()
    {
        var (window, box) = Open();
        try
        {
            Type(window, "Result: ");
            Type(window, ";nsf"); Type(window, " ");
            Assert.Equal("Result: No significant findings; all tests within limits. ", box.Text);
            box.Undo();                                  // the box's own undo steps back through the expansion, not to nothing
            Dispatcher.UIThread.RunJobs();
            Assert.NotEqual("Result: No significant findings; all tests within limits. ", box.Text);
            Assert.StartsWith("Result:", box.Text);
        }
        finally { window.Close(); TextShortcuts.ResetSources(); }
    }

    [AvaloniaFact]
    public void Single_line_and_password_boxes_never_expand()
    {
        var (w1, single) = Open(multiLine: false);
        try
        {
            Type(w1, ";nsf ");
            Assert.Equal(";nsf ", single.Text);
        }
        finally { w1.Close(); TextShortcuts.ResetSources(); }

        var (w2, secret) = Open(password: true);
        try
        {
            Type(w2, ";nsf ");
            Assert.Equal(";nsf ", secret.Text);
        }
        finally { w2.Close(); TextShortcuts.ResetSources(); }
    }
}
