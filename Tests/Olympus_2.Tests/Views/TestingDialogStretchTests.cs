using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
/// The testing dialog's host stretch: a page's dialog host in a smaller grid cell is stretched over the window's content area
/// (never over a title bar above the content) while the dialog is open, and put back, with its own margin and its ancestors'
/// clipping, when the dialog closes or is taken off the screen without closing.
/// </summary>
public sealed class TestingDialogStretchTests
{
    private const double TitleBar = 40;

    private static void Pump()
    {
        for (var i = 0; i < 6; i++) Dispatcher.UIThread.RunJobs();
    }

    private static void Near(double expected, double actual) =>
        Assert.True(Math.Abs(expected - actual) < 1.5, $"expected {expected}, actual {actual}");

    [AvaloniaFact]
    public void The_host_stretches_over_the_content_area_on_open_and_is_put_back_on_closing_and_on_detach()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var delay = TestSessionEditorView.RestoreDelay;
        TestSessionEditorView.RestoreDelay = TimeSpan.Zero;
        var dialog = new DialogManager();
        dialog.Register<TestSessionEditorView, TestSessionEditorViewModel>();
        // The host sits in the lower-right cell (a sidebar at the left, a header above), with a margin of its own, inside a
        // clipping border; the window's padding stands for a title bar drawn above the content.
        var host = new DialogHost { Manager = dialog, Margin = new Thickness(5) };
        var clip = new Border { ClipToBounds = true, Child = host };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("300,*"), RowDefinitions = new RowDefinitions("60,*") };
        Grid.SetRow(clip, 1);
        Grid.SetColumn(clip, 1);
        grid.Children.Add(clip);
        var window = new Window { Width = 1400, Height = 900, Padding = new Thickness(0, TitleBar, 0, 0), Content = grid };
        window.Show();
        try
        {
            Pump();
            var page = host.Bounds;
            TestSessionEditorViewModel Open()
            {
                var (assignment, resolved) = TestingTestData.Resolve(unit);
                var editor = new TestSessionEditorViewModel(dialog, site, unit, resolved, TestingTestData.NewSession(unit, assignment));
                dialog.CreateDialog(editor).Show();
                Pump();
                return editor;
            }

            void AssertStretched()
            {
                var topLeft = host.TranslatePoint(new Point(0, 0), window)!.Value;
                Near(0, topLeft.X);
                Near(TitleBar, topLeft.Y);   // below the title bar, not over it
                Near(window.ClientSize.Width, host.Bounds.Width);
                Near(window.ClientSize.Height - TitleBar, host.Bounds.Height);
                Assert.False(clip.ClipToBounds);
                var card = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "EditorCard");
                Assert.True(card.TranslatePoint(new Point(0, 0), window)!.Value.Y > TitleBar);
            }

            void AssertPutBack()
            {
                Assert.Equal(new Thickness(5), host.Margin);   // its own margin again
                Assert.True(clip.ClipToBounds);
                Near(page.Width, host.Bounds.Width);
                Near(page.Height, host.Bounds.Height);
            }

            // Closing (Close, Save, Complete …) puts the host back.
            var editor = Open();
            AssertStretched();
            editor.CancelCommand.Execute(null);
            Pump();
            AssertPutBack();

            // Taken off the screen without closing (ShadUI removes it after its 0.2 s fade): put back too, even with a delay set.
            TestSessionEditorView.RestoreDelay = TimeSpan.FromMinutes(1);
            var second = Open();
            AssertStretched();
            dialog.Close(second);
            var until = DateTime.UtcNow.AddSeconds(5);
            while (window.GetVisualDescendants().OfType<TestSessionEditorView>().Any() && DateTime.UtcNow < until)
            {
                Thread.Sleep(20);
                Pump();
            }

            Assert.Empty(window.GetVisualDescendants().OfType<TestSessionEditorView>());
            Assert.False(second.IsClosed);
            AssertPutBack();
        }
        finally
        {
            TestSessionEditorView.RestoreDelay = delay;
            window.Close();
        }
    }
}
