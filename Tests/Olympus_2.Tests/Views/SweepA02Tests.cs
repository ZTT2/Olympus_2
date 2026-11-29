using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.SuiteFormulas;
using Olympus_2.Tests.TestSupport;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>WP-50 slice A02 (controls): each fix of the sweep, shown red on the old code before the change.</summary>
public class SweepA02Tests
{
    // ---------------------------------------------------------------- A02-34

    [Fact]
    public void A02_34_the_gantry_ticks_end_for_a_huge_scan_plane_z()
    {
        // Past about 4e17 mm "t + 20 == t", so a loop that adds the step never reached its end.
        Assert.True(GantrySchematic.TickPositions(1e20).Take(10_000).Count() < 10_000);
        Assert.Equal(new[] { -120.0, -100, -80, -60, -40, -20, 0, 20, 40, 60, 80 }, GantrySchematic.TickPositions(-20).ToArray()[..11]);
    }

    // ---------------------------------------------------------------- A02-10 (closed: pinned)

    [AvaloniaFact]
    public void A02_10_ctrl_s_and_leaving_the_box_read_the_same_text_the_same_way()
    {
        var field = new DateField();
        var other = new TextBox();
        var window = TestWindows.Show(new StackPanel { Children = { field, other } }, 400, 300);
        try
        {
            var box = field.GetVisualDescendants().OfType<TextBox>().First(b => b.Name == "PART_TextBox");
            box.Focus();
            box.Text = "03/04/2026";
            var committed = field.CommitPending();
            var viaCommit = field.SelectedDate;
            field.SelectedDate = null;
            box.Text = "03/04/2026";
            other.Focus();                       // leaving the box makes the picker read the text
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(viaCommit, field.SelectedDate);
            Assert.Equal(committed, field.SelectedDate is not null);
        }
        finally { window.Close(); }
    }

    // ---------------------------------------------------------------- A02-20

    [Fact]
    public void A02_20_new_barrier_names_skip_a_number_a_deletion_left_taken()
    {
        var walls = new List<FloorplanWall>
        {
            new() { Name = "Barrier 1" }, new() { Name = "Barrier 3" },
        };
        Assert.Equal("Barrier 4", WallKinds.DefaultName(WallKinds.Wall, walls));          // was "Barrier 3" again
        Assert.Equal("Door 1", WallKinds.DefaultName(WallKinds.Door, walls));
        Assert.Equal("Area 2", TextTools.NextNumbered("Area", new[] { "Area 1" }, 2));
        Assert.Equal("Area 3", TextTools.NextNumbered("Area", new[] { "Area 1", "area 2" }, 2));
    }

    [AvaloniaFact]
    public void A02_20_the_zone_and_source_tools_do_not_repeat_a_name()
    {
        var model = new FloorplanModel();
        model.Zones.Add(new FloorplanZone { Name = "Area 1" });
        model.Zones.Add(new FloorplanZone { Name = "Area 3" });                   // Area 2 was deleted
        model.Sources.Add(new FloorplanSource { Label = "Source" });
        model.Sources.Add(new FloorplanSource { Label = "Source 3" });            // "Source 2" was deleted
        var canvas = new FloorplanCanvas { Model = model, Tool = FloorplanTool.Zone };
        var window = TestWindows.Show(canvas, 800, 600);
        try
        {
            window.MouseDown(new Point(300, 300), MouseButton.Left);
            window.MouseMove(new Point(380, 360), RawInputModifiers.LeftMouseButton);
            window.MouseUp(new Point(380, 360), MouseButton.Left);
            Assert.Equal(model.Zones.Select(z => z.Name).Distinct().Count(), model.Zones.Count);

            canvas.Tool = FloorplanTool.Source;
            window.MouseDown(new Point(500, 400), MouseButton.Left);
            window.MouseUp(new Point(500, 400), MouseButton.Left);
            Assert.Equal(model.Sources.Select(s => s.Label).Distinct().Count(), model.Sources.Count);
        }
        finally { window.Close(); }
    }

    // ---------------------------------------------------------------- A02-21

    [AvaloniaFact]
    public void A02_21_escape_on_the_select_tool_goes_on_to_the_dialog()
    {
        var canvas = new FloorplanCanvas { Model = new FloorplanModel(), Tool = FloorplanTool.Select, Focusable = true };
        var window = TestWindows.Show(canvas, 800, 600);
        var reached = false;
        window.AddHandler(InputElement.KeyDownEvent, (_, e) => { if (e.Key == Key.Escape) reached = true; });
        try
        {
            canvas.Focus();
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.True(reached);

            reached = false;
            canvas.Tool = FloorplanTool.Wall;
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.False(reached);                                                // the first Escape cancels the tool
            Assert.Equal(FloorplanTool.Select, canvas.Tool);
        }
        finally { window.Close(); }
    }

    // ---------------------------------------------------------------- A02-23

    [AvaloniaFact]
    public void A02_23_an_image_missing_once_shows_when_the_file_appears()
    {
        // Stored images load only from inside Assets (WP-67), so the fixture lives there.
        Directory.CreateDirectory(Olympus_2.Data.GlobalConfig.assetPath_Shielding);
        var path = Path.Combine(Olympus_2.Data.GlobalConfig.assetPath_Shielding, $"late-{Guid.NewGuid():N}.png");
        try
        {
            Assert.Null(FloorplanItemRenderer.LoadImage(path));
            File.WriteAllBytes(path, Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg=="));
            Assert.NotNull(FloorplanItemRenderer.LoadImage(path));
        }
        finally { File.Delete(path); }
    }

    // ---------------------------------------------------------------- A02-06

    [AvaloniaFact]
    public void A02_06_the_basic_colour_swatches_can_be_chosen_from_the_keyboard()
    {
        var picker = new ColorPickerButton();
        var flyout = (Flyout)((Button)picker.Content!).Flyout!;
        var swatches = ((StackPanel)flyout.Content!).Children.OfType<Avalonia.Controls.Primitives.UniformGrid>().Single().Children.OfType<Border>().ToList();
        Assert.Equal(18, swatches.Count);
        Assert.All(swatches, s => Assert.True(s.Focusable));
        Assert.All(swatches, s => Assert.False(string.IsNullOrWhiteSpace(Avalonia.Automation.AutomationProperties.GetName(s))));
        var teal = swatches[6];
        teal.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter, Source = teal });
        Assert.Equal("#12A594", picker.Color);
        picker.Color = null;
        teal.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Space, Source = teal });
        Assert.Equal("#12A594", picker.Color);
    }

    // ---------------------------------------------------------------- A02-29

    [AvaloniaFact]
    public void A02_29_a_tap_on_the_completion_list_but_not_on_an_entry_inserts_nothing()
    {
        var editor = new FormulaEditor { Context = FormulaEditorModelTests.Context(), Text = "2 * " };
        var window = TestWindows.Show(editor, 800, 300);
        try
        {
            var input = editor.GetVisualDescendants().OfType<TextBox>().First(b => b.Name == "PART_Input");
            input.Focus();
            Assert.True(editor.HandleKey(Key.Space, KeyModifiers.Control));
            Assert.True(editor.IsCompletionOpen);
            var popup = editor.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.Popup>().First(p => p.Name == "PART_Completions");
            var list = ((Visual)popup.Child!).GetSelfAndVisualDescendants().OfType<ListBox>().First();
            Tap(list, list);                                                      // on the list itself, not an entry
            Assert.Equal("2 * ", editor.Text);
        }
        finally { window.Close(); }
    }

    private static void Tap(Control target, object source)
    {
        var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
        var released = new PointerReleasedEventArgs(target, pointer, (Visual)TopLevel.GetTopLevel(target)!, new Point(1, 1), 0,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left);
        target.RaiseEvent(new TappedEventArgs(InputElement.TappedEvent, released) { Source = source });
    }

    // ---------------------------------------------------------------- A02-33

    [AvaloniaFact]
    public void A02_33_the_formula_editor_and_maths_follow_a_theme_change_that_keeps_the_variant()
    {
        var app = Application.Current!;
        var oldInput = app.Resources.TryGetValue("FormulaInputColor", out var a) ? a : null;
        var oldFore = app.Resources.TryGetValue("ForegroundColor", out var f) ? f : null;
        var mode = UiScaleService.Settings.Theme;
        var colours = UiScaleService.Settings.Colours;
        ThemeService.Apply("Dark");
        var red = new SolidColorBrush(Colors.Red);
        var blue = new SolidColorBrush(Colors.Blue);
        app.Resources["FormulaInputColor"] = red;
        app.Resources["ForegroundColor"] = red;
        var editor = new FormulaEditor { Context = FormulaEditorModelTests.Context(), Text = "{kvp80}" };
        var math = new MathBlock { Formula = "8 + 8 + 8", UseColors = true, FontSize = 40 };
        var window = TestWindows.Show(new StackPanel { Children = { editor, math } }, 800, 400);
        try
        {
            var highlight = editor.GetVisualDescendants().OfType<TextBlock>().First(b => b.Name == "PART_Highlight");
            Assert.Equal(Colors.Red, ((ISolidColorBrush)highlight.Inlines!.OfType<Run>().First().Foreground!).Color);
            Assert.True(Count(window, math.Bounds, c => c.R > 200 && c.G < 60 && c.B < 60) > 20);

            app.Resources["FormulaInputColor"] = blue;
            app.Resources["ForegroundColor"] = blue;
            ThemeService.Apply("Nord Dark");                                      // the variant stays Dark
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(Colors.Blue, ((ISolidColorBrush)highlight.Inlines!.OfType<Run>().First().Foreground!).Color);
            Assert.True(Count(window, math.Bounds, c => c.B > 200 && c.R < 60 && c.G < 60) > 20);
        }
        finally
        {
            window.Close();
            if (oldInput is null) app.Resources.Remove("FormulaInputColor"); else app.Resources["FormulaInputColor"] = oldInput;
            if (oldFore is null) app.Resources.Remove("ForegroundColor"); else app.Resources["ForegroundColor"] = oldFore;
            ThemeService.Apply(mode, colours);
        }
    }

    private static int Count(Window window, Rect area, Func<Color, bool> match)
    {
        using var frame = window.CaptureRenderedFrame()!;
        using var fb = frame.Lock();
        var n = 0;
        var (r, b) = fb.Format == Avalonia.Platform.PixelFormat.Rgba8888 ? (0, 2) : (2, 0);
        var row = new byte[fb.Size.Width * 4];
        for (var y = (int)area.Top; y < Math.Min(fb.Size.Height, (int)Math.Ceiling(area.Bottom)); y++)
        {
            System.Runtime.InteropServices.Marshal.Copy(fb.Address + y * fb.RowBytes, row, 0, row.Length);
            for (var x = (int)area.Left; x < Math.Min(fb.Size.Width, (int)Math.Ceiling(area.Right)); x++)
                if (match(Color.FromRgb(row[x * 4 + r], row[x * 4 + 1], row[x * 4 + b]))) n++;
        }
        return n;
    }
}
