using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Suites.Practice;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
/// Focus mode's step layouts in the testing dialog (glossary: Focus mode): the steps cover the dialog, Enter moves the keyboard to
/// the next box, Esc goes back to the dialog with the values. With OLYMPUS_UI_SHOTS set, every layout is saved at the laptop size.
/// </summary>
public sealed class FocusModeStepsViewTests
{
    private static void Pump()
    {
        for (var i = 0; i < 8; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
    }

    private static (Window Window, TestSessionEditorViewModel Editor) Open(Sites site, Units unit, double width = 2133, double height = 1200,
        ThemeVariant? theme = null)
    {
        var dialog = new DialogManager();
        dialog.Register<TestSessionEditorView, TestSessionEditorViewModel>();
        var host = new DialogHost { Manager = dialog };
        var window = new Window { Width = width, Height = height, Content = host, RequestedThemeVariant = theme ?? ThemeVariant.Dark };
        window.Show();
        var definition = PracticeHarness.ReadSuite("xray", "xray-room.olympus-suite.json");
        var resolved = SuiteResolver.Resolve(definition, unit.Make, unit.Model, UnitAttributeReader.ValuesFor(unit));
        var assignment = new SuiteAssignment(new SuiteVersion { Id = 0 }, null, "trial", resolved.Make, resolved.Model, null,
            SuiteManager.GetSuiteByModality(Modalities.XRayRoom), resolved, null);
        var session = TestSessionFactory.NewFromSuite(unit.id ?? 0, Modalities.XRayRoom, TestSession.TestTypes[0], DateTime.Today, null, assignment);
        var editor = new TestSessionEditorViewModel(dialog, site, unit, resolved, session, false, SessionMode.Trial);
        dialog.CreateDialog(editor).Show();
        Pump();
        return (window, editor);
    }

    [AvaloniaFact]
    public void The_steps_cover_the_dialog_enter_moves_the_keyboard_and_esc_goes_back_with_the_values()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var (window, editor) = Open(site, unit);
        try
        {
            editor.FocusModePanel.IsTablePages = true;
            editor.IsFocusMode = true;
            Pump();
            var steps = Assert.IsType<FocusModeViewModel>(editor.FocusSteps);
            var view = window.GetVisualDescendants().OfType<FocusModeView>().Single();
            Assert.True(view.IsEffectivelyVisible);
            var first = steps.CurrentField!;
            var box = Assert.IsType<TextBox>(view.BoxOf(first));
            Assert.True(box.IsFocused);

            box.Text = "81";
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Pump();
            Assert.NotSame(first, steps.CurrentField);
            Assert.True(view.BoxOf(steps.CurrentField!)!.IsFocused);

            // Esc as the dialog gets it (FocusModeTests does the same): it leaves Focus mode.
            var editorView = window.GetVisualDescendants().OfType<TestSessionEditorView>().Single();
            editorView.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = view.BoxOf(steps.CurrentField!) });
            Pump();
            Assert.False(editor.IsFocusMode);
            Assert.Null(editor.FocusSteps);
            Assert.Equal("81", first.Text);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// Focus mode's boxes use larger text than a page cell (Row by row: FontSizeTitle; One reading at a time: FontSizeDisplay).
    /// The page cell's fixed height (PageCellHeight) once stayed on them, so a 60 px reading showed in a 34 px box, cut in half.
    /// Every box that shows must be tall enough for one line of its own text.
    /// </summary>
    [AvaloniaFact]
    public void Every_focus_mode_box_is_tall_enough_for_its_text()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var (window, editor) = Open(site, unit, width: 1280, height: 800);
        try
        {
            var panel = editor.FocusModePanel;
            panel.IsTablePages = true;
            editor.IsFocusMode = true;
            Pump();
            AssertBoxesFit(window, "Table pages");
            panel.IsRowByRow = true;
            Pump();
            AssertBoxesFit(window, "Row by row");
            panel.IsOneReading = true;
            Pump();
            var view = window.GetVisualDescendants().OfType<FocusModeView>().Single();
            var big = Assert.IsType<TextBox>(view.BoxOf(editor.FocusSteps!.CurrentField!));
            big.Text = "60";
            Pump();
            Assert.True(big.FontSize >= 40, $"One reading at a time: the box should use display-size text, not {big.FontSize}");
            AssertBoxesFit(window, "One reading at a time");
        }
        finally
        {
            window.Close();
        }
    }

    private static void AssertBoxesFit(Window window, string layout)
    {
        var view = window.GetVisualDescendants().OfType<FocusModeView>().Single();
        var boxes = view.GetVisualDescendants().OfType<TextBox>().Where(b => b.IsEffectivelyVisible && b.Bounds.Height > 0).ToList();
        Assert.NotEmpty(boxes);
        foreach (var box in boxes)
        {
            // One line of text (about 1.2 x the font size) plus the padding and border must fit in the box.
            var needed = box.FontSize * 1.2 + box.Padding.Top + box.Padding.Bottom + box.BorderThickness.Top + box.BorderThickness.Bottom;
            Assert.True(box.Bounds.Height + 0.5 >= needed,
                $"{layout}: a box with {box.FontSize} px text is {box.Bounds.Height:0.#} px high; it needs {needed:0.#} px");
        }
    }

    [AvaloniaFact]
    public void Screenshots_of_every_focus_mode_layout()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        Directory.CreateDirectory(folder);
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            var (window, editor) = Open(site, unit, theme: theme);
            try
            {
                foreach (var page in editor.InputPages.Take(1)) page.Replace(PageDemoData.Fill(page.Definition));
                void Save(string name)
                {
                    Pump();
                    using var frame = window.CaptureRenderedFrame();
                    frame!.Save(Path.Combine(folder, $"focus-mode-{name}-{theme.ToString().ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
                }

                var panel = editor.FocusModePanel;
                panel.IsTablePages = true;
                panel.LiveResult = true;
                panel.KeyboardRhythm = true;
                editor.IsFocusMode = true;
                Save("1-table-pages");
                panel.Walkthrough = true;
                panel.LiveResult = false;
                editor.FocusSteps!.GoToStep(3);
                Save("2-walkthrough");
                panel.Walkthrough = false;
                panel.IsRowByRow = true;
                panel.SkipQueue = true;
                Save("3-row-by-row");
                panel.IsOneReading = true;
                panel.ToleranceGauge = true;
                Save("4-one-reading");
                editor.FocusSteps!.GoToStep(editor.FocusSteps.Steps.Count - 1);
                Save("5-review");
                editor.IsFocusMode = false;
                panel.IsWholePage = true;
            }
            finally
            {
                window.Close();
            }
        }
    }
}
