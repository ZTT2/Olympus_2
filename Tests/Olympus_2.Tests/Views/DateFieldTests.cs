using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Services;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
///     The one date field (<see cref="DateField" />): ShadUI's label on the inner date picker (which also names it), the
///     date both ways, yyyy-MM-dd shown and typed, and the error edge and line.
/// </summary>
public class DateFieldTests
{
    private static readonly DateTime Day = new(2026, 11, 13);

    private static Window Show(Control content)
    {
        var window = new Window { Width = 400, Height = 300, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static CalendarDatePicker Picker(DateField field) =>
        field.GetVisualDescendants().OfType<CalendarDatePicker>().Single();

    private static TextBox Box(DateField field) =>
        Picker(field).GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "PART_TextBox");

    private static TextBlock Part(Control owner, string name) =>
        owner.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == name);

    [AvaloniaFact]
    public void The_label_is_shown_above_the_picker_and_names_it()
    {
        AccessibleNames.Register();
        var field = new DateField { Label = "Exam date *" };
        var window = Show(field);
        try
        {
            var picker = Picker(field);
            Assert.Equal("Exam date *", picker.GetValue(ControlAssist.LabelProperty));
            var label = Part(picker, "PART_Label");
            Assert.Equal("Exam date *", label.Text);
            Assert.True(label.IsVisible);
            Assert.Equal("Exam date *", AutomationProperties.GetName(picker));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_date_goes_both_ways_and_shows_as_yyyy_MM_dd()
    {
        var field = new DateField { SelectedDate = Day };
        var window = Show(field);
        try
        {
            var picker = Picker(field);
            Assert.Equal(Day, picker.SelectedDate);
            Assert.Equal("2026-11-13", Box(field).Text);
            Assert.Equal("yyyy-mm-dd", field.PlaceholderText);

            picker.SetCurrentValue(CalendarDatePicker.SelectedDateProperty, Day.AddDays(1));   // picked in the calendar
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Day.AddDays(1), field.SelectedDate);

            field.SelectedDate = null;
            Dispatcher.UIThread.RunJobs();
            Assert.Null(picker.SelectedDate);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_error_gives_the_red_edge_and_the_line_under_the_box()
    {
        var field = new DateField();
        var window = Show(field);
        try
        {
            var picker = Picker(field);
            var line = Part(field, "PART_Error");
            Assert.False(line.IsVisible);
            Assert.DoesNotContain("Error", picker.Classes);

            field.Error = "Required: Exam date";
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("Error", picker.Classes);
            Assert.Equal("Required: Exam date", line.Text);
            Assert.True(line.IsVisible);

            field.Error = null;
            Dispatcher.UIThread.RunJobs();
            Assert.DoesNotContain("Error", picker.Classes);
            Assert.False(line.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    // The typed text is set on the picker's text box directly: no existing test drives keyboard text input.
    [AvaloniaFact]
    public void A_complete_typed_date_is_taken_at_once()
    {
        var field = new DateField();
        var window = Show(field);
        try
        {
            var box = Box(field);
            box.Text = "2026-11-1";              // still typing: not taken
            Dispatcher.UIThread.RunJobs();
            Assert.Null(field.SelectedDate);

            box.Text = "2026-11-13";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Day, field.SelectedDate);
            Assert.Equal("2026-11-13", box.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Text_that_is_not_a_date_is_dropped_and_the_field_says_so()
    {
        var field = new DateField();
        var other = new TextBox();
        var window = Show(new StackPanel { Children = { field, other } });
        try
        {
            var box = Box(field);
            box.Focus();
            box.Text = "13/45/2026";
            other.Focus();                       // leaving the box makes the picker read the text
            Dispatcher.UIThread.RunJobs();

            Assert.Null(field.SelectedDate);
            Assert.Equal(DateField.NotADateMessage, field.ShownError);
            Assert.Contains("Error", Picker(field).Classes);

            box.Focus();                         // back in the box: the message goes
            Dispatcher.UIThread.RunJobs();
            Assert.Null(field.ShownError);
        }
        finally
        {
            window.Close();
        }
    }

    [Theory]
    [InlineData("2026-11-13", true)]
    [InlineData(" 2026-11-13 ", true)]
    [InlineData("2026-11-1", false)]
    [InlineData("2026-13-01", false)]
    [InlineData("13/11/2026", false)]
    [InlineData("", false)]
    public void Only_a_complete_yyyy_MM_dd_date_is_taken_while_typing(string text, bool taken) =>
        Assert.Equal(taken ? Day : (DateTime?)null, DateField.ParseTyped(text));
}
