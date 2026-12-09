using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Views;

/// <summary>Pages and dialogs load their XAML, bind to their view models and render.</summary>
public class PageViewModelTests
{
    [AvaloniaFact]
    public void Dashboard_counts_sites_and_units()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Site 1", "SN-1");
        db.AddSiteAndUnit("Site 2", "SN-2");
        var vm = new DashboardViewModel();
        Assert.Equal(2, vm.SiteCount);
        Assert.Equal(2, vm.UnitCount);
        Assert.True(vm.HasUnits);
        Assert.Contains(vm.ModalityMarks, m => m.Name == Modalities.XRayRoom && m.Parts.Sum(p => p.Value) == 2);
    }

    [AvaloniaFact]
    public void Equipment_manager_lists_sites()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Listed Site", "SN-L");
        var vm = new EquipmentManagerViewModel();
        Assert.Contains(vm.SiteList, s => s.Name == "Listed Site");
    }

    [AvaloniaFact]
    public void Shielding_page_lists_sites_with_radiographic_units()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Shielding Site", "SN-S");
        var vm = new ShieldingViewModel();
        Assert.Contains(vm.SiteList, s => s.Name == "Shielding Site");
        Assert.Equal("No site selected", vm.SiteName);
        Assert.False(vm.DesignSelected);
    }

    [AvaloniaFact]
    public void Login_parameters_follow_the_fields()
    {
        // No remembered username: another test of this process may have signed in and saved one (SHL sign-in skeleton).
        var was = Olympus_2.Services.LastSignIn.FilePath;
        Olympus_2.Services.LastSignIn.FilePath = () => null;
        try
        {
            var vm = new LoginViewModel { UsernameText = "Admin", PasswordText = "pw" };
            Assert.Equal(new[] { "Admin", "pw" }, vm.LoginParameters);
            Assert.Equal(string.Empty, new LoginViewModel().UsernameText);
        }
        finally
        {
            Olympus_2.Services.LastSignIn.FilePath = was;
        }
    }
}

public class ViewTests
{
    private static Window Show(Control content, double width = 1000, double height = 700)
    {
        var window = new Window { Width = width, Height = height, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    [AvaloniaFact]
    public void Main_pages_load_and_render()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit();
        foreach (var (view, vm) in new (Control, object)[]
                 {
                     (new DashboardView(), new DashboardViewModel()),
                     (new EquipmentManagerView(), new EquipmentManagerViewModel()),
                     (new ShieldingView(), new ShieldingViewModel()),
                     (new LoginView(), new LoginViewModel())
                 })
        {
            view.DataContext = vm;
            var window = Show(view);
            try
            {
                Assert.NotNull(window.CaptureRenderedFrame());
                Assert.True(view.Bounds.Width > 0, view.GetType().Name);
            }
            finally
            {
                window.Close();
            }
        }
    }

    [AvaloniaFact]
    public void Shielding_design_dialog_loads_both_tabs()
    {
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, new Sites { Name = "S" },
            new Units { id = 1, Modality = Modalities.XRayRoom }, null, new DialogManager());
        var view = new ShieldingDesignEditorView { DataContext = vm };
        var window = Show(view, 1200, 800);
        try
        {
            Assert.NotNull(window.CaptureRenderedFrame());   // the Floorplan tab, where the editor opens

            vm.SelectedTabIndex = ShieldingDesignEditorViewModel.DetailsTab;
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(window.CaptureRenderedFrame());

            vm.SelectedTabIndex = ShieldingDesignEditorViewModel.FloorplanTab;
            Dispatcher.UIThread.RunJobs();
            var canvas = view.GetVisualDescendants().OfType<FloorplanCanvas>().Single();
            Assert.Same(vm.Floorplan, canvas.Model);
            Assert.NotNull(window.CaptureRenderedFrame());
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Colour_picker_shows_its_value()
    {
        var picker = new ColorPickerButton { Color = "#E5484D", DefaultLabel = "By type" };
        var window = Show(picker);
        try
        {
            Assert.Contains(picker.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "#E5484D");

            picker.Color = null;
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(picker.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "By type");

            picker.Color = "rgb(48, 164, 108)"; // stored text that is not hex is still shown as hex
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(picker.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "#30A46C");
        }
        finally
        {
            window.Close();
        }
    }
}

/// <summary>The floorplan editor driven with the mouse, as a user would.</summary>
public class FloorplanCanvasInteractionTests
{
    private sealed class Harness
    {
        public required ShieldingDesignEditorViewModel Vm { get; init; }
        public required FloorplanCanvas Canvas { get; init; }
        public required Window Window { get; init; }

        /// <summary>Canvas coordinates → window coordinates for the headless mouse.</summary>
        /// Pending jobs and layout are applied first so the point matches what the input system hit-tests against.
        public Point At(double x, double y)
        {
            Dispatcher.UIThread.RunJobs();
            Window.UpdateLayout();
            return Canvas.TranslatePoint(new Point(x, y), Window)!.Value;
        }

        // Layout can change after each event (selecting a wall swaps the properties panel), so translate
        // each point against the current layout; At() settles pending jobs before it does.
        public void Drag(Point from, Point to)
        {
            Window.MouseDown(At(from.X, from.Y), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Window.MouseMove(At((from.X + to.X) / 2, (from.Y + to.Y) / 2), RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            Window.MouseMove(At(to.X, to.Y), RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
            Window.MouseUp(At(to.X, to.Y), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }

        public void Click(Point p)
        {
            Window.MouseDown(At(p.X, p.Y), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Window.MouseUp(At(p.X, p.Y), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }

        public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None) =>
            Canvas.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers });
    }

    private static Harness Open()
    {
        TestEnvironment.UseInvariantNumbers();
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, new Sites { Name = "S" },
            new Units { id = 1, Modality = Modalities.XRayRoom }, null, new DialogManager());
        vm.SnapToGrid = false; // exact positions for the assertions
        var view = new ShieldingDesignEditorView { DataContext = vm };
        var window = new Window { Width = 1600, Height = 1400, Content = view };
        window.Show();
        vm.SelectedTabIndex = ShieldingDesignEditorViewModel.FloorplanTab;
        Dispatcher.UIThread.RunJobs();
        var canvas = view.GetVisualDescendants().OfType<FloorplanCanvas>().Single();
        try
        {
            Assert.True(canvas.Bounds.Width > 550 && canvas.Bounds.Height > 350, $"canvas is {canvas.Bounds.Size}");
        }
        catch
        {
            window.Close();
            throw;
        }

        return new Harness { Vm = vm, Canvas = canvas, Window = window };
    }

    [AvaloniaFact]
    public void Wall_door_and_window_tools_draw_barriers_and_zooming_allows_finer_placement()
    {
        var h = Open();
        try
        {
            h.Vm.SetToolCommand.Execute("Wall");
            h.Click(new Point(150, 150));                 // a click without dragging
            Assert.Empty(h.Vm.Floorplan.Walls);

            h.Drag(new Point(100, 100), new Point(300, 100));
            var wall = Assert.Single(h.Vm.Floorplan.Walls);
            Assert.True(wall.Length > 1);
            Assert.Equal(wall.Y1, wall.Y2, 6);           // horizontal
            Assert.Same(wall, h.Vm.SelectedFloorplanItem);
            Assert.Single(h.Vm.Barriers);

            h.Vm.SetToolCommand.Execute("Door");
            h.Drag(new Point(100, 200), new Point(200, 200));
            h.Vm.SetToolCommand.Execute("Window");
            h.Drag(new Point(100, 250), new Point(250, 250));

            Assert.Equal(3, h.Vm.Floorplan.Walls.Count);
            Assert.Equal(WallKinds.Door, h.Vm.Floorplan.Walls[1].Kind);
            Assert.Equal("Door 1", h.Vm.Floorplan.Walls[1].Name);
            Assert.Equal(WallKinds.Window, h.Vm.Floorplan.Walls[2].Kind);
            Assert.Equal("Window 1", h.Vm.Floorplan.Walls[2].Name);
            Assert.Equal(3, h.Vm.Barriers.Count); // calculated like any other barrier
            Assert.Contains(h.Vm.Barriers, b => b.Name == "Door 1");

            var before = h.Canvas.Scale;
            h.Canvas.ZoomBy(10);
            Assert.Equal(before * 10, h.Canvas.Scale, 6);
            Assert.True(h.Canvas.Scale > 400, "should zoom well past the old 400 px/m limit");

            // A 100 px drag is now only a few centimetres.
            h.Vm.SetToolCommand.Execute("Wall");
            h.Drag(new Point(100, 100), new Point(200, 100));
            Assert.Equal(4, h.Vm.Floorplan.Walls.Count);
            var fine = h.Vm.Floorplan.Walls[3];
            Assert.True(fine.Length < 0.2, $"wall is {fine.Length} m");
        }
        finally
        {
            h.Window.Close();
        }
    }

    [AvaloniaFact]
    public void Area_source_and_set_scale_tools_work_on_the_canvas()
    {
        var h = Open();
        try
        {
            h.Vm.SetToolCommand.Execute("Zone");
            h.Drag(new Point(100, 100), new Point(250, 200));
            var zone = Assert.Single(h.Vm.Floorplan.Zones);
            Assert.True(zone.Width > 0 && zone.Height > 0);

            h.Vm.SetToolCommand.Execute("Source");
            h.Click(new Point(400, 300));
            Assert.Single(h.Vm.Floorplan.Sources);
            h.Click(new Point(500, 300));
            Assert.Equal(2, h.Vm.Floorplan.Sources.Count);
            Assert.Equal("X-ray tube 2", h.Vm.Floorplan.Sources[1].Label);

            var first = h.Vm.Floorplan.Sources[0];
            var x = first.X;
            h.Drag(new Point(400, 300), new Point(460, 300));   // dragging an existing source moves it
            Assert.Equal(2, h.Vm.Floorplan.Sources.Count);
            Assert.True(first.X > x);

            h.Vm.SetToolCommand.Execute("SetScale");
            h.Click(new Point(100, 200));
            Assert.Null(h.Vm.DrawingImport.MeasuredScaleLength);
            h.Click(new Point(400, 200));
            var measured = h.Vm.DrawingImport.MeasuredScaleLength!.Value;
            Assert.True(measured > 0);
            Assert.Equal(300 / h.Canvas.Scale, measured, 3);

            h.Click(new Point(150, 250));                 // a third click starts a new line
            Assert.Null(h.Vm.DrawingImport.MeasuredScaleLength);
            h.Vm.SetToolCommand.Execute("Select");
            Assert.Null(h.Vm.DrawingImport.MeasuredScaleLength);
        }
        finally
        {
            h.Window.Close();
        }
    }

    [AvaloniaFact]
    public void Symbols_text_boxes_and_delete_work_on_the_canvas()
    {
        var h = Open();
        try
        {
            h.Vm.InsertSymbolCommand.Execute(FloorplanSymbols.XrayTable);
            h.Click(new Point(300, 300));
            h.Click(new Point(500, 300)); // the tool stays armed for repeated stamping
            Assert.Equal(2, h.Vm.Floorplan.Items.Count);
            Assert.All(h.Vm.Floorplan.Items, i => Assert.Equal(FloorplanSymbols.XrayTable, i.Kind));

            h.Vm.SetToolCommand.Execute("Select");
            var item = h.Vm.Floorplan.Items[0];
            var before = item.X;
            h.Drag(new Point(300, 300), new Point(360, 300));
            Assert.True(item.X > before);

            h.Vm.InsertSymbolCommand.Execute(FloorplanSymbols.Text);
            h.Click(new Point(200, 200));
            Assert.Equal(3, h.Vm.Floorplan.Items.Count);
            var box = h.Vm.Floorplan.Items[2];
            Assert.True(box.IsText);
            Assert.True(box.AutoFit);
            Assert.Equal(FloorplanTool.Select, h.Vm.Tool);

            h.Vm.InsertSymbolCommand.Execute(FloorplanSymbols.Chair);
            h.Click(new Point(200, 400));
            h.Vm.SetToolCommand.Execute("Select");
            h.Click(new Point(200, 400));
            var chair = h.Vm.Floorplan.Items[3];
            Assert.IsType<FloorplanItem>(h.Vm.SelectedFloorplanItem);
            Assert.Same(chair, h.Vm.SelectedFloorplanItem);

            h.Press(Key.Delete);
            Assert.DoesNotContain(chair, h.Vm.Floorplan.Items);
            Assert.Equal(3, h.Vm.Floorplan.Items.Count);
        }
        finally
        {
            h.Window.Close();
        }
    }

    [AvaloniaFact]
    public void A_barrier_label_stays_automatic_on_a_click_and_moves_alone_on_a_drag()
    {
        var h = Open();
        try
        {
            h.Vm.SetToolCommand.Execute("Wall");
            h.Drag(new Point(100, 100), new Point(400, 100));
            var wall = h.Vm.Floorplan.Walls.Single();
            var (x1, y1, x2, y2) = (wall.X1, wall.Y1, wall.X2, wall.Y2);
            h.Vm.SetToolCommand.Execute("Select");

            // The default label sits just below a horizontal wall drawn left to right (12 px + half the wall).
            h.Click(new Point(250, 117));
            Assert.Same(wall, h.Vm.SelectedFloorplanItem);
            Assert.False(wall.HasCustomLabelPosition);

            h.Drag(new Point(250, 117), new Point(320, 190));

            Assert.True(wall.HasCustomLabelPosition);
            Assert.True(wall.LabelOffsetX > 0);
            Assert.True(wall.LabelOffsetY > 0);
            Assert.Equal((x1, y1, x2, y2), (wall.X1, wall.Y1, wall.X2, wall.Y2)); // the wall itself did not move
            Assert.Same(wall, h.Vm.SelectedFloorplanItem);
        }
        finally
        {
            h.Window.Close();
        }
    }

    [AvaloniaFact]
    public void The_mouse_wheel_zooms_the_floorplan_inside_the_editor_page()
    {
        // In the app the editor is a page of the Shielding page, under the page's DialogHost (which spans the page and
        // can claim wheel events before they reach the canvas); zooming must still work there.
        TestEnvironment.UseInvariantNumbers();
        var dialogs = new DialogManager();
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, new Sites { Name = "S" },
            new Units { id = 1, Modality = Modalities.XRayRoom }, null, dialogs);
        var window = new Window
        {
            Width = 1600, Height = 1100,
            Content = new Grid { Children = { new ShieldingDesignEditorView { DataContext = vm }, new DialogHost { Manager = dialogs } } }
        };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            vm.SelectedTabIndex = ShieldingDesignEditorViewModel.FloorplanTab;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var canvas = window.GetVisualDescendants().OfType<FloorplanCanvas>().Single();
            var centre = canvas.TranslatePoint(new Point(canvas.Bounds.Width / 2, canvas.Bounds.Height / 2), window)!.Value;
            var before = canvas.Scale;

            window.MouseMove(centre);
            window.MouseWheel(centre, new Vector(0, 3));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(before * Math.Pow(1.15, 3), canvas.Scale, 6);   // zoomed in once, not twice

            window.MouseWheel(centre, new Vector(0, -3));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(before, canvas.Scale, 6);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Escape_in_a_text_box_cancels_the_insert_tool()
    {
        var h = Open();
        try
        {
            h.Vm.InsertSymbolCommand.Execute(FloorplanSymbols.Desk);
            Assert.Equal(FloorplanTool.Insert, h.Vm.Tool);

            var box = h.Window.GetVisualDescendants().OfType<TextBox>().First(b => b.IsEffectivelyVisible && b.IsEnabled);
            box.Focus();
            Dispatcher.UIThread.RunJobs();
            Assert.False(h.Canvas.IsFocused);
            h.Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            h.Window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(FloorplanTool.Select, h.Vm.Tool);

            h.Vm.SetToolCommand.Execute("Wall");                              // the drawing tools too
            box.Focus();
            h.Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            h.Window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(FloorplanTool.Select, h.Vm.Tool);
        }
        finally
        {
            h.Window.Close();
        }
    }
}

/// <summary>The canvas's own editing commands, keys and read-only mode, on a bare canvas.</summary>
public class FloorplanCanvasEditingTests
{
    private static (FloorplanCanvas Canvas, Window Window) Show(FloorplanModel model)
    {
        var canvas = new FloorplanCanvas { Model = model };
        var window = TestWindows.Show(canvas, 800, 600);
        return (canvas, window);
    }

    private static void Press(Control target, Key key, KeyModifiers modifiers = KeyModifiers.None) =>
        target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers });

    private static void Click(FloorplanCanvas canvas, Window window, Point screen)
    {
        var p = canvas.TranslatePoint(screen, window)!.Value;
        window.MouseDown(p, MouseButton.Left);
        window.MouseUp(p, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static FloorplanItem Desk() =>
        new() { Kind = FloorplanSymbols.Desk, X = 1, Y = 2, Width = 1.5, Height = 0.75 };

    [AvaloniaFact]
    public void Duplicate_copies_an_item_half_a_metre_away_and_Ctrl_D_selects_the_copy()
    {
        var model = new FloorplanModel();
        var desk = Desk();
        model.Items.Add(desk);
        var (canvas, window) = Show(model);
        try
        {
            var copy = canvas.Duplicate(desk)!;
            Assert.Equal(2, model.Items.Count);
            Assert.NotEqual(desk.Id, copy.Id);
            Assert.Equal((1.5, 2.5), (copy.X, copy.Y));
            Assert.Equal((desk.Kind, desk.Width, desk.Height), (copy.Kind, copy.Width, copy.Height));

            canvas.SelectedItem = desk;
            Press(canvas, Key.D, KeyModifiers.Control);
            Assert.Equal(3, model.Items.Count);
            Assert.NotSame(desk, Assert.IsType<FloorplanItem>(canvas.SelectedItem));

            Assert.Null(new FloorplanCanvas().Duplicate(desk));   // no model, nothing to copy into
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Deleting_a_source_a_zone_and_a_wall_removes_them_and_clears_what_pointed_at_them()
    {
        var model = new FloorplanModel();
        var zone = new FloorplanZone { X = 0, Y = -3, Width = 4, Height = 3 };
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 0, AdjacentZoneId = zone.Id };
        var source = new FloorplanSource { X = 2, Y = 2 };
        model.Zones.Add(zone);
        model.Walls.Add(wall);
        model.Sources.Add(source);
        var (canvas, window) = Show(model);
        try
        {
            canvas.SelectedItem = source;
            canvas.DeleteSelected();
            Assert.Empty(model.Sources);
            Assert.Null(canvas.SelectedItem);

            canvas.SelectedItem = zone;
            canvas.DeleteSelected();
            Assert.Empty(model.Zones);
            Assert.Null(wall.AdjacentZoneId);
            Assert.Null(canvas.SelectedItem);

            canvas.SelectedItem = wall;
            Press(canvas, Key.Delete);
            Assert.Empty(model.Walls);
            Assert.Null(canvas.SelectedItem);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_read_only_canvas_ignores_delete_rotate_and_duplicate()
    {
        var model = new FloorplanModel();
        var desk = Desk();
        model.Items.Add(desk);
        var (canvas, window) = Show(model);
        try
        {
            canvas.IsReadOnly = true;
            canvas.SelectedItem = desk;

            canvas.DeleteSelected();
            Press(canvas, Key.Delete);
            Press(canvas, Key.R);
            Press(canvas, Key.D, KeyModifiers.Control);

            Assert.Single(model.Items);
            Assert.Equal(0, desk.Rotation);
            Assert.Same(desk, canvas.SelectedItem);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Keys_rotate_the_selected_item_and_zoom_the_view()
    {
        var model = new FloorplanModel();
        var desk = Desk();
        model.Items.Add(desk);
        var (canvas, window) = Show(model);
        try
        {
            canvas.SelectedItem = desk;
            Press(canvas, Key.R);
            Assert.Equal(90, desk.Rotation, 9);
            Press(canvas, Key.R);
            Assert.Equal(180, desk.Rotation, 9);
            Press(canvas, Key.R, KeyModifiers.Shift);
            Assert.Equal(90, desk.Rotation, 9);

            var start = canvas.Scale;
            Press(canvas, Key.OemPlus);
            Assert.Equal(start * 1.5, canvas.Scale, 6);
            Press(canvas, Key.OemMinus);
            Assert.Equal(start, canvas.Scale, 6);

            canvas.ZoomToFit();
            var fit = canvas.Scale;
            canvas.ZoomBy(8);
            Press(canvas, Key.D0, KeyModifiers.Control);
            Assert.Equal(fit, canvas.Scale, 6);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_read_only_canvas_selects_markers_and_reports_the_wall_under_a_click()
    {
        var model = new FloorplanModel();
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 0 };
        model.Walls.Add(wall);
        var (canvas, window) = Show(model);
        try
        {
            var picks = new List<FloorplanPick>();
            canvas.IsReadOnly = true;
            canvas.Markers = new[] { new FloorplanMarker(2, 1, "1", FloorplanMarkerState.Pass, "tag-1") };
            canvas.PickCommand = new RelayCommand<FloorplanPick>(p => picks.Add(p!));

            Click(canvas, window, canvas.WorldToScreen(new Point(2, 1)));
            Assert.Equal("tag-1", canvas.SelectedMarkerTag);
            Assert.Empty(picks);                                  // a marker takes the click

            Click(canvas, window, canvas.WorldToScreen(new Point(1, 0)));
            var onWall = Assert.Single(picks);
            Assert.Same(wall, onWall.Wall);
            Assert.Equal(1, onWall.World.X, 6);
            Assert.Same(wall, canvas.SelectedItem);

            Click(canvas, window, new Point(790, 590));
            Assert.Equal(2, picks.Count);
            Assert.Null(picks[1].Wall);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_image_insert_tool_needs_a_path_and_is_used_once()
    {
        var model = new FloorplanModel();
        var (canvas, window) = Show(model);
        try
        {
            canvas.Tool = FloorplanTool.Insert;
            canvas.InsertKind = FloorplanSymbols.Image;
            Click(canvas, window, new Point(300, 300));
            Assert.Empty(model.Items);                            // no image chosen yet

            canvas.InsertImagePath = "Shielding/missing.png";
            Click(canvas, window, new Point(300, 300));
            var image = Assert.Single(model.Items);
            Assert.Equal(FloorplanSymbols.Image, image.Kind);
            Assert.Equal("Shielding/missing.png", image.ImagePath);
            Assert.Equal(FloorplanTool.Select, canvas.Tool);
            Assert.Same(image, canvas.SelectedItem);
        }
        finally
        {
            window.Close();
        }
    }
}
