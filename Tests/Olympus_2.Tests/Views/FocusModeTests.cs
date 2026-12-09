using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
/// The testing dialog's focus mode: the window goes full screen and the card loses its margin; leaving it (Esc, F11, the chip, or
/// closing the dialog) puts the window back in the state it had. Remembered per account; not offered in the survey.
/// </summary>
public sealed class FocusModeTests
{
    private static void Pump()
    {
        for (var i = 0; i < 6; i++) Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaTheory]
    [InlineData(WindowState.Maximized)]
    [InlineData(WindowState.Normal)]
    [InlineData(WindowState.FullScreen)]
    public void Entering_makes_the_window_full_screen_and_exiting_puts_its_state_back(WindowState before)
    {
        var window = new Window { Width = 800, Height = 600 };
        window.Show();
        window.WindowState = before;
        try
        {
            var focus = new FocusModeWindow();
            focus.Exit(); // not entered: nothing changes
            Assert.Equal(before, window.WindowState);
            focus.Enter(window);
            Assert.True(focus.IsEntered);
            Assert.Equal(WindowState.FullScreen, window.WindowState);
            focus.Enter(window); // a second Enter keeps the first state
            Assert.Equal(before, focus.Previous);
            focus.Exit();
            Assert.False(focus.IsEntered);
            Assert.Equal(before, window.WindowState);
        }
        finally
        {
            window.Close();
        }
    }

    private static TestSessionEditorViewModel Open(DialogManager dialog, Sites site, Units unit)
    {
        var (assignment, resolved) = TestingTestData.Resolve(unit);
        return new TestSessionEditorViewModel(dialog, site, unit, resolved, TestingTestData.NewSession(unit, assignment));
    }

    [AvaloniaFact]
    public void Focus_mode_is_remembered_per_account_and_not_offered_in_the_survey()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = new User { UserId = 9201, Username = "phys", FirstName = "Test", AccessLevel = AccessLevels.Physicist };
        try
        {
            var editor = Open(new DialogManager(), site, unit);
            Assert.True(editor.CanUseFocusMode);
            Assert.False(editor.IsFocusMode);
            editor.ToggleFocusModeCommand.Execute(null);
            Assert.True(editor.IsFocusMode);
            Assert.True(Open(new DialogManager(), site, unit).IsFocusMode);

            // In the survey it is off and not offered, and the account's choice stays.
            var inSurvey = Open(new DialogManager(), site, unit);
            inSurvey.ShowInSurvey(_ => { }, () => { });
            Assert.False(inSurvey.IsFocusMode);
            Assert.False(inSurvey.CanUseFocusMode);
            inSurvey.ToggleFocusModeCommand.Execute(null);
            Assert.False(inSurvey.IsFocusMode);
            Assert.True(Open(new DialogManager(), site, unit).IsFocusMode);

            // Another account keeps its own choice; switching off is remembered too.
            GlobalConfig.currentUser = new User { UserId = 9202, Username = "other", FirstName = "Other", AccessLevel = AccessLevels.Physicist };
            Assert.False(Open(new DialogManager(), site, unit).IsFocusMode);
            GlobalConfig.currentUser = new User { UserId = 9201, Username = "phys", FirstName = "Test", AccessLevel = AccessLevels.Physicist };
            Open(new DialogManager(), site, unit).IsFocusMode = false;
            Assert.False(Open(new DialogManager(), site, unit).IsFocusMode);
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void A_dialog_that_opens_in_focus_mode_covers_the_sidebar_and_header_once_and_fills_the_window()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = new User { UserId = 9203, Username = "phys", FirstName = "Test", AccessLevel = AccessLevels.Physicist };
        TestingLayoutStore.SaveFocusMode(true);
        var delay = TestSessionEditorView.RestoreDelay;
        TestSessionEditorView.RestoreDelay = TimeSpan.Zero;
        var dialog = new DialogManager();
        dialog.Register<TestSessionEditorView, TestSessionEditorViewModel>();
        // The page's dialog host in the page cell (a sidebar at the left, a header above), as in the app.
        var host = new DialogHost { Manager = dialog };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("300,*"), RowDefinitions = new RowDefinitions("60,*") };
        Grid.SetRow(host, 1);
        Grid.SetColumn(host, 1);
        grid.Children.Add(host);
        var window = new Window { Width = 1400, Height = 900, Content = grid };
        window.Show();
        try
        {
            Pump();
            var editor = Open(dialog, site, unit);
            Assert.True(editor.IsFocusMode);
            dialog.CreateDialog(editor).Show();
            Pump();
            Assert.Equal(WindowState.FullScreen, window.WindowState);
            var card = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "EditorCard");
            Assert.Equal(new Point(0, 0), host.TranslatePoint(new Point(0, 0), window));
            Assert.Equal(window.ClientSize.Width, host.Bounds.Width, 1);
            Assert.Equal(window.ClientSize.Height, host.Bounds.Height, 1);
            Assert.Equal(host.Bounds.Width, card.Width, 1);
            Assert.Equal(host.Bounds.Height, card.Height, 1);
            editor.CancelCommand.Execute(null);
            Pump();
            Assert.NotEqual(WindowState.FullScreen, window.WindowState);
        }
        finally
        {
            TestSessionEditorView.RestoreDelay = delay;
            GlobalConfig.currentUser = null;
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_dialog_fills_the_full_screen_window_and_esc_f11_and_close_put_the_window_back()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var delay = TestSessionEditorView.RestoreDelay;
        TestSessionEditorView.RestoreDelay = TimeSpan.Zero;
        var dialog = new DialogManager();
        dialog.Register<TestSessionEditorView, TestSessionEditorViewModel>();
        var host = new DialogHost { Manager = dialog };
        var window = new Window { Width = 1400, Height = 900, Content = host };
        window.Show();
        window.WindowState = WindowState.Maximized;
        try
        {
            Pump();
            var editor = Open(dialog, site, unit);
            dialog.CreateDialog(editor).Show();
            Pump();
            var view = window.GetVisualDescendants().OfType<TestSessionEditorView>().Single();
            var card = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "EditorCard");
            var margin = (double)view.FindResource("EditorWindowMargin")!;
            Assert.Equal(host.Bounds.Width - 2 * margin, card.Width, 1);

            void Press(Key key) => view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = view });

            // F11: full screen, and the card fills the whole area (no margin).
            Press(Key.F11);
            Pump();
            Assert.True(editor.IsFocusMode);
            Assert.Equal(WindowState.FullScreen, window.WindowState);
            Assert.Equal(host.Bounds.Width, card.Width, 1);
            Assert.Equal(host.Bounds.Height, card.Height, 1);

            // Esc leaves focus mode (the dialog stays open), and the window is maximized again with the card's margin back.
            Press(Key.Escape);
            Pump();
            Assert.False(editor.IsFocusMode);
            Assert.False(editor.IsClosed);
            Assert.Equal(WindowState.Maximized, window.WindowState);
            Assert.Equal(host.Bounds.Width - 2 * margin, card.Width, 1);

            // F11 twice: on, then back.
            Press(Key.F11);
            Pump();
            Assert.Equal(WindowState.FullScreen, window.WindowState);
            Press(Key.F11);
            Pump();
            Assert.Equal(WindowState.Maximized, window.WindowState);

            // Closing the dialog in focus mode puts the window back too.
            editor.IsFocusMode = true;
            Pump();
            Assert.Equal(WindowState.FullScreen, window.WindowState);
            editor.CancelCommand.Execute(null);
            Pump();
            Assert.True(editor.IsClosed);
            Assert.Equal(WindowState.Maximized, window.WindowState);
        }
        finally
        {
            TestSessionEditorView.RestoreDelay = delay;
            window.Close();
        }
    }
}
