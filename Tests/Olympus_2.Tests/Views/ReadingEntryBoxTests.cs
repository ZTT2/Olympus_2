using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Olympus_2.Controls;
using Olympus_2.Services;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Views;

/// <summary>Q1 / Q7: a reading box converts typed sums and units when it is left, and keeps what was typed in its tooltip.</summary>
public class ReadingEntryBoxTests
{
    private sealed class Source(string? unit, double? previous) : IReadingEntrySource
    {
        public string? EntryUnit => unit;
        public double? EntryPrevious => previous;
    }

    private static (Window Window, TextBox Box) Make(string? unit, double? previous = null)
    {
        var box = new TextBox { DataContext = new Source(unit, previous) };
        box.Classes.Add("Reading");
        ToolTip.SetTip(box, "Type the reading");
        ReadingEntryBox.SetEnabled(box, true);
        var panel = new StackPanel { Children = { box, new TextBox { Name = "Other" } } };
        return (TestWindows.Show(panel, 300, 100), box);
    }

    private static void Leave(TextBox box)
    {
        box.Focus();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        ((StackPanel)box.Parent!).Children.OfType<TextBox>().Single(t => t.Name == "Other").Focus();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void A_sum_becomes_its_answer_and_the_typed_text_stays_in_the_tooltip()
    {
        var (window, box) = Make("mGy");
        try
        {
            box.Text = "=12.4*1.013";
            Leave(box);

            Assert.Equal("12.5612", box.Text);
            var tip = Assert.IsType<string>(ToolTip.GetTip(box));
            Assert.Contains("= 12.5612", tip);
            Assert.Contains("Typed: =12.4*1.013", tip);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_unit_is_converted_and_editing_the_text_puts_the_old_tooltip_back()
    {
        var (window, box) = Make("mGy");
        try
        {
            box.Text = "850 mR";
            Leave(box);
            Assert.Equal("7.446", box.Text);
            Assert.Contains("850 mR → 7.446 mGy", (string)ToolTip.GetTip(box)!);
            Assert.NotNull(ReadingEntryBox.NoteOf(box));

            box.Text = "7.5";
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Equal("Type the reading", ToolTip.GetTip(box));
            Assert.Null(ReadingEntryBox.NoteOf(box));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_plain_number_a_date_and_a_word_are_left_alone()
    {
        var (window, box) = Make("mGy");
        try
        {
            foreach (var text in new[] { "-5", "1e-3", "3/1", "5-10", "pass" })
            {
                box.Text = text;
                Leave(box);
                Assert.Equal(text, box.Text);
            }

            Assert.Equal("Type the reading", ToolTip.GetTip(box));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_unit_that_cannot_be_converted_leaves_the_text_as_typed()
    {
        var (window, box) = Make("kV");
        try
        {
            box.Text = "850 mR";
            Leave(box);
            Assert.Equal("850 mR", box.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_value_that_looks_like_the_wrong_unit_is_never_changed_by_itself()
    {
        var (window, box) = Make("mGy", previous: 12);
        try
        {
            box.Text = "12000";
            Leave(box);
            Assert.Equal("12000", box.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_read_only_box_is_not_touched()
    {
        var (window, box) = Make("mGy");
        try
        {
            box.IsReadOnly = true;
            box.Text = "=1+1";
            Leave(box);
            Assert.Equal("=1+1", box.Text);
        }
        finally { window.Close(); }
    }

}
