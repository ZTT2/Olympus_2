using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Undo and Redo in the testing dialog (item 28): <see cref="TestEditHistory"/> and the dialog's tracked values.</summary>
public partial class TestEditHistoryTests
{
    private sealed partial class Box : ObservableObject
    {
        [ObservableProperty] private string? _value;
    }

    [Fact]
    public void Typing_in_one_field_is_one_step_and_redo_is_cleared_by_a_new_change()
    {
        var now = new DateTime(2026, 12, 11, 9, 0, 0);
        var history = new TestEditHistory { Clock = () => now };
        var box = new Box();
        history.Track(box, nameof(Box.Value));

        box.Value = "1"; now += TimeSpan.FromMilliseconds(200);
        box.Value = "12"; now += TimeSpan.FromMilliseconds(200);
        box.Value = "123"; now += TimeSpan.FromSeconds(5);
        box.Value = "9";

        Assert.True(history.Undo());
        Assert.Equal("123", box.Value);
        Assert.True(history.Undo());
        Assert.Null(box.Value);
        Assert.False(history.Undo());

        Assert.True(history.Redo());
        Assert.Equal("123", box.Value);
        box.Value = "5";   // a new change: the undone step is gone
        Assert.False(history.CanRedo);
        Assert.True(history.Undo());
        Assert.Equal("123", box.Value);
    }

    [Fact]
    public void Typing_back_to_the_start_leaves_no_step()
    {
        var history = new TestEditHistory();
        var box = new Box { Value = "a" };
        history.Track(box, nameof(Box.Value));
        box.Value = "ab";
        box.Value = "a";
        Assert.False(history.CanUndo);
    }

    [AvaloniaFact]
    public void The_testing_dialog_undoes_and_redoes_readings_and_page_cells()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site.SiteID!.Value, unit.id);
            page.StartTestCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            var editor = Assert.IsType<TestSessionEditorViewModel>(page.HostedEditor);
            Assert.False(editor.UndoCommand.CanExecute(null));   // what it opened with is not a step

            var reading = editor.Tests.SelectMany(t => t.Inputs).SelectMany(i => i.Readings).First();
            reading.Value = "5";
            Assert.True(editor.UndoCommand.CanExecute(null));
            editor.UndoCommand.Execute(null);
            Assert.True(string.IsNullOrEmpty(reading.Value));
            editor.RedoCommand.Execute(null);
            Assert.Equal("5", reading.Value);

            if (editor.InputPages.SelectMany(p => p.Tables).SelectMany(t => t.Rows).SelectMany(r => r.Cells).FirstOrDefault(c => c.CanEdit && c.IsReading) is { } cell)
            {
                cell.Text = "7";
                cell.Leave();
                Assert.Equal("7", cell.Text);
                editor.UndoCommand.Execute(null);
                Assert.True(string.IsNullOrEmpty(cell.Text));
                Assert.Equal("5", reading.Value);   // the page's step came after the reading's
            }
        }
    }
}
