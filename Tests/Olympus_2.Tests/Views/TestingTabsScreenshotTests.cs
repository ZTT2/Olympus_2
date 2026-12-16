using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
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
/// The testing dialog shown as the app shows it: over a page's dialog host, beside a sidebar and under a header. It is sized to
/// the window (not only the page area). With OLYMPUS_UI_SHOTS set to a folder, the X-ray room practice suite (demo readings, the
/// radiographic report template's charts) is saved in both layouts (AGENTS §5).
/// </summary>
public sealed class TestingTabsScreenshotTests
{
    private const double SidebarWidth = 360;
    private const double HeaderHeight = 72;

    /// <summary>A window laid out like the app: a sidebar, a header, and the page area with its dialog host.</summary>
    private static (Window Window, DialogHost Host) Shell(DialogManager dialog, double width, double height)
    {
        dialog.Register<TestSessionEditorView, TestSessionEditorViewModel>();
        var host = new DialogHost { Manager = dialog };
        var page = new Grid { Margin = new Thickness(28) };
        page.Children.Add(new Border());
        page.Children.Add(host);
        var body = new Grid { RowDefinitions = new RowDefinitions($"{HeaderHeight},*") };
        body.Children.Add(new Border());
        Grid.SetRow(page, 1);
        body.Children.Add(page);
        var shell = new Grid { ColumnDefinitions = new ColumnDefinitions($"{SidebarWidth},*") };
        shell.Children.Add(new Border { Name = "Sidebar" });
        Grid.SetColumn(body, 1);
        shell.Children.Add(body);
        var window = new Window { Width = width, Height = height, Content = shell, RequestedThemeVariant = ThemeVariant.Dark };
        window.Show();
        return (window, host);
    }

    private static void Pump()
    {
        for (var i = 0; i < 6; i++) Dispatcher.UIThread.RunJobs();
    }

    private static TestSessionEditorViewModel XRaySession(DialogManager dialog, Sites site, Units unit, SessionMode mode = SessionMode.Trial)
    {
        var definition = PracticeHarness.ReadSuite("xray", "xray-room.olympus-suite.json");
        var layout = PracticeHarness.ReadTemplate("xray", "radiographic.olympus-template.json").Layout!;
        var resolved = SuiteResolver.Resolve(definition, unit.Make, unit.Model, UnitAttributeReader.ValuesFor(unit));
        var assignment = new SuiteAssignment(new SuiteVersion { Id = 0 }, null, "trial", resolved.Make, resolved.Model, null,
            SuiteManager.GetSuiteByModality(Modalities.XRayRoom), resolved, null);
        var session = TestSessionFactory.NewFromSuite(unit.id ?? 0, Modalities.XRayRoom, TestSession.TestTypes[0], DateTime.Today, null, assignment);
        TestSessionEditorViewModel.ChartLayoutSource = _ => layout;
        var editor = new TestSessionEditorViewModel(dialog, site, unit, resolved, session, false, mode);
        foreach (var page in editor.InputPages) page.Replace(PageDemoData.Fill(page.Definition));
        return editor;
    }

    /// <summary>Equal within a pixel (layout rounding under a UI scale left by another test moves edges by a fraction).</summary>
    private static void Near(double expected, double actual) =>
        Assert.True(Math.Abs(expected - actual) < 1.5, $"expected {expected}, actual {actual}");

    [AvaloniaFact]
    public void The_dialog_is_sized_to_the_window_and_covers_the_sidebar()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var dialog = new DialogManager();
        var (window, host) = Shell(dialog, 1600, 1000);
        var delay = TestSessionEditorView.RestoreDelay;
        TestSessionEditorView.RestoreDelay = TimeSpan.Zero;   // put back at once, not after the backdrop's fade
        try
        {
            Pump();
            var page = host.Bounds;   // the page area, before the dialog opens
            var (assignment, resolved) = Olympus_2.Tests.Integration.TestingTestData.Resolve(unit);
            var editor = new TestSessionEditorViewModel(dialog, site, unit, resolved, Olympus_2.Tests.Integration.TestingTestData.NewSession(unit, assignment));
            dialog.CreateDialog(editor).Show();
            Pump();
            var view = window.GetVisualDescendants().OfType<TestSessionEditorView>().Single();
            var card = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "EditorCard");
            var margin = (double)view.FindResource("EditorWindowMargin")!;
            var client = window.ClientSize;

            // Bigger than the page area (the window less the sidebar, the header and the page padding): the window less the
            // margin on each side, centred on the window.
            Assert.True(card.Bounds.Width > page.Width, $"card {card.Bounds} page {page}");
            Assert.True(card.Bounds.Height > page.Height, $"card {card.Bounds} page {page}");
            Near(client.Width - 2 * margin, card.Bounds.Width);
            Near(client.Height - 2 * margin, card.Bounds.Height);
            var topLeft = card.TranslatePoint(new Point(0, 0), window)!.Value;
            Near(margin, topLeft.X);
            Near(margin, topLeft.Y);

            // Over the sidebar the dialog takes the clicks.
            var hit = window.InputHitTest(new Point(SidebarWidth / 2, client.Height / 2)) as Visual;
            Assert.NotNull(hit);
            Assert.True(hit == card || hit!.GetVisualAncestors().Contains(card), $"hit {hit?.GetType().Name} {hit?.Bounds}");

            // Closed, the page's dialog host is back over the page area.
            editor.CancelCommand.Execute(null);
            Pump();
            Assert.Equal(default, host.Margin);
            Near(page.Width, host.Bounds.Width);
        }
        finally
        {
            TestSessionEditorView.RestoreDelay = delay;
            window.Close();
        }
    }

    /// <summary>
    /// The band under the Tests tab at common window widths, with every tool it can have: the Data Entry tab and each section's tab
    /// show whole (the tools once took the whole row, so the tabs had no width and left a blank band), no tool is cut off, and the
    /// tabs and the tools do not overlap. With OLYMPUS_UI_SHOTS set, a picture per width.
    /// </summary>
    [AvaloniaTheory]
    [InlineData(1280)]
    [InlineData(1600)]
    [InlineData(1920)]
    [InlineData(2240)]
    [InlineData(2560)]
    [InlineData(3000)]
    public void The_section_tabs_and_the_tools_all_show_at_every_width(double width)
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var dialog = new DialogManager();
        var (window, _) = Shell(dialog, width, 1200);
        try
        {
            var editor = XRaySession(dialog, site, unit, SessionMode.Normal);
            dialog.CreateDialog(editor).Show();
            Pump();
            var band = window.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "GroupBand");
            // As with a previous test on the unit: the widest tool of the band.
            band.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "CopyPreviousButton").IsVisible = true;
            Pump();
            if (Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS") is { Length: > 0 } folder)
            {
                Directory.CreateDirectory(folder);
                using var frame = window.CaptureRenderedFrame();
                frame!.Save(Path.Combine(folder, $"testing band {width}.png"), new PngBitmapEncoderOptions());
            }

            Rect In(Control control) => new(control.TranslatePoint(default, band)!.Value, control.Bounds.Size);
            WrapPanel Part(string name) => band.GetVisualDescendants().OfType<WrapPanel>().Single(p => p.Name == name);
            var strip = Part("TabStrip");
            var tabs = strip.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).ToList();
            Assert.Equal(editor.TestGroups.Count + 1, tabs.Count);   // Data Entry and each section
            var controls = band.GetVisualDescendants().OfType<Control>()
                .Where(c => c is Button or ComboBox && c.TemplatedParent is null && c.IsEffectivelyVisible).ToList();
            foreach (var control in controls)
            {
                var box = In(control);
                var name = $"{control.Name} {(control.DataContext as TestGroupViewModel)?.Name} {box} in {band.Bounds.Size}";
                Assert.True(box.Width > 20 && box.Width >= control.DesiredSize.Width - 1.5, "squeezed: " + name);
                Assert.True(box.X > -1.5 && box.Right < band.Bounds.Width + 1.5 && box.Bottom < band.Bounds.Height + 1.5, "cut off: " + name);
            }

            foreach (var tab in tabs)
            {
                // Not clipped by the strip or the list of section tabs around it.
                foreach (var parent in tab.GetVisualAncestors().OfType<Control>().TakeWhile(a => a != band))
                    Assert.True(In(tab).Right < In(parent).Right + 1.5, $"clipped by {parent.GetType().Name} {parent.Name}");
            }

            var tools = Part("BandTools");
            Assert.False(In(strip).Deflate(1).Intersects(In(tools).Deflate(1)), $"tabs {In(strip)} over tools {In(tools)}");
            Assert.True(band.Bounds.Height < 260, $"a blank band: {band.Bounds.Height}");
        }
        finally
        {
            TestSessionEditorViewModel.ChartLayoutSource = TestSessionEditorViewModel.DefaultChartLayout;
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Screenshots_of_the_testing_dialog_in_both_layouts()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        Directory.CreateDirectory(folder);
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var dialog = new DialogManager();
        var (window, _) = Shell(dialog, 1920, 1080);
        try
        {
            var editor = XRaySession(dialog, site, unit);
            dialog.CreateDialog(editor).Show();
            Pump();
            void Save(string file)
            {
                Pump();
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                frame!.Save(Path.Combine(folder, file), new PngBitmapEncoderOptions());
            }

            Save("testing tabs 1 data entry.png");
            // kVp Accuracy: its station chart, the typeset formula over the station cells, and the shots it reads.
            var charted = editor.Tests.Single(t => t.Definition.Id == "kvpAccuracy");
            Assert.True(charted.Charts.Single().HasData);
            editor.ShowTest(charted.Index);
            Save("testing tabs 2 section with chart.png");
            editor.IsSideBySide = true;
            Save("testing tabs 3 side by side.png");

            // The charted card on its own, so its chart is in view.
            var card = new TestEntryCard { DataContext = charted };
            var cardWindow = new Window { Width = 1400, Height = 1300, Content = new ScrollViewer { Content = card }, RequestedThemeVariant = ThemeVariant.Dark };
            cardWindow.Show();
            Pump();
            using (var cardFrame = cardWindow.CaptureRenderedFrame())
                cardFrame!.Save(Path.Combine(folder, "testing tabs 4 card with chart.png"), new PngBitmapEncoderOptions());
            cardWindow.Close();
        }
        finally
        {
            TestSessionEditorViewModel.ChartLayoutSource = TestSessionEditorViewModel.DefaultChartLayout;
            window.Close();
        }
    }
}
