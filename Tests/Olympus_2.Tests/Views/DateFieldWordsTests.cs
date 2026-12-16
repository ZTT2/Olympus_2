using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Views;

/// <summary>Q2: the date field takes words and offsets, and shows the date it understood before the box is left.</summary>
public class DateFieldWordsTests
{
    private static readonly DateTime Today = new(2026, 12, 16);   // a Wednesday

    private static TextBox Box(DateField field) =>
        field.GetVisualDescendants().OfType<CalendarDatePicker>().Single().GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "PART_TextBox");

    private static TextBlock Part(DateField field, string name) =>
        field.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == name);

    private static (Window, DateField, TextBox, TextBox) Make()
    {
        DateField.Today = () => Today;
        var field = new DateField();
        var other = new TextBox();
        var window = TestWindows.Show(new StackPanel { Children = { field, other } }, 400, 300);
        return (window, field, Box(field), other);
    }

    [AvaloniaFact]
    public void Words_show_the_date_understood_and_are_taken_when_the_box_is_left()
    {
        var (window, field, box, other) = Make();
        try
        {
            box.Focus();
            box.Text = "next fri";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("= " + new DateTime(2026, 12, 18).ToString("dddd d MMM yyyy", CultureInfo.CurrentCulture), field.Understood);
            Assert.True(Part(field, "PART_Understood").IsVisible);
            Assert.Null(field.SelectedDate);           // not taken yet

            other.Focus();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new DateTime(2026, 12, 18), field.SelectedDate);
            Assert.Equal("2026-12-18", box.Text);
            Assert.Null(field.Understood);
            Assert.Null(field.ShownError);
        }
        finally { window.Close(); DateField.Today = () => DateTime.Today; }
    }

    [AvaloniaFact]
    public void Enter_takes_an_offset_at_once()
    {
        var (window, field, box, _) = Make();
        try
        {
            box.Focus();
            box.Text = "+2w";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("= " + new DateTime(2026, 12, 30).ToString("dddd d MMM yyyy", CultureInfo.CurrentCulture), field.Understood);

            box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = box });
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new DateTime(2026, 12, 30), field.SelectedDate);
        }
        finally { window.Close(); DateField.Today = () => DateTime.Today; }
    }

    [AvaloniaFact]
    public void Text_that_is_no_date_shows_nothing_understood_and_still_errors()
    {
        var (window, field, box, other) = Make();
        try
        {
            box.Focus();
            box.Text = "banana";
            Dispatcher.UIThread.RunJobs();
            Assert.Null(field.Understood);
            other.Focus();
            Dispatcher.UIThread.RunJobs();
            Assert.Null(field.SelectedDate);
            Assert.Equal(DateField.NotADateMessage, field.ShownError);
        }
        finally { window.Close(); DateField.Today = () => DateTime.Today; }
    }

    [AvaloniaFact]
    public void Two_dates_set_one_after_the_other_end_on_the_second()
    {
        var (window, field, box, _) = Make();
        try
        {
            var changes = 0;
            field.PropertyChanged += (_, e) =>
            {
                // The old fault went round for ever: a read-only field takes nothing from its box, which ends it.
                if (e.Property == DateField.SelectedDateProperty && ++changes > 10) field.IsReadOnly = true;
            };
            field.SelectedDate = new DateTime(2026, 12, 1);
            field.SelectedDate = new DateTime(2026, 12, 2);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal((new DateTime(2026, 12, 2), "2026-12-02", 2), (field.SelectedDate, box.Text, changes));

            box.Text = "2026-12-24";   // typing is still taken at once
            Assert.Equal(new DateTime(2026, 12, 24), field.SelectedDate);
        }
        finally { window.Close(); DateField.Today = () => DateTime.Today; }
    }

    [AvaloniaFact]
    public void Ctrl_S_style_commit_reads_words_too()
    {
        var (window, field, box, _) = Make();
        try
        {
            box.Focus();
            box.Text = "eom";
            Dispatcher.UIThread.RunJobs();
            Assert.True(DateField.CommitPending(window));
            Assert.Equal(new DateTime(2026, 12, 31), field.SelectedDate);
        }
        finally { window.Close(); DateField.Today = () => DateTime.Today; }
    }
}
