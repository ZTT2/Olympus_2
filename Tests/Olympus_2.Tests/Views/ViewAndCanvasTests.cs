using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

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
        Assert.Contains(vm.ModalityBreakdown, s => s.Name == Modalities.XRayRoom && s.Count == 2);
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
        var vm = new LoginViewModel { UsernameText = "Admin", PasswordText = "pw" };
        Assert.Equal(new[] { "Admin", "pw" }, vm.LoginParameters);
        Assert.Equal(string.Empty, new LoginViewModel().UsernameText);
    }
}

public class ViewTests
{
    private static Window Show(Control content)
    {
        var window = new Window { Width = 1600, Height = 1000, Content = content };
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
            Assert.NotNull(window.CaptureRenderedFrame());
            Assert.True(view.Bounds.Width > 0, view.GetType().Name);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Shielding_design_dialog_loads_both_tabs()
    {
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, new Sites { Name = "S" },
            new Units { id = 1, Modality = Modalities.XRayRoom }, null, new DialogManager());
        var view = new ShieldingDesignEditorView { DataContext = vm };
        var window = Show(view);
        Assert.NotNull(window.CaptureRenderedFrame());

        vm.SelectedTabIndex = 1;
        Dispatcher.UIThread.RunJobs();
        var canvas = view.GetVisualDescendants().OfType<FloorplanCanvas>().Single();
        Assert.Same(vm.Floorplan, canvas.Model);
        Assert.NotNull(window.CaptureRenderedFrame());
        window.Close();
    }

    [AvaloniaFact]
    public void Colour_picker_shows_its_value()
    {
        var picker = new ColorPickerButton { Color = "#E5484D", DefaultLabel = "By type" };
        var window = Show(picker);
        Assert.Contains(picker.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "#E5484D");

        picker.Color = null;
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(picker.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "By type");

        picker.Color = "rgb(48, 164, 108)"; // stored text that is not hex is still shown as hex
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(picker.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "#30A46C");
        window.Close();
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
        /// Any pending layout is applied first so the point matches what the input system hit-tests against.
        public Point At(double x, double y)
        {
            Dispatcher.UIThread.RunJobs();
            Window.UpdateLayout();
            return Canvas.TranslatePoint(new Point(x, y), Window)!.Value;
        }

        // Layout can change after each event (selecting a wall swaps the properties panel), so let it
        // settle and translate the next point against the current layout.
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
        vm.SelectedTabIndex = 1;
        Dispatcher.UIThread.RunJobs();
        var canvas = view.GetVisualDescendants().OfType<FloorplanCanvas>().Single();
        Assert.True(canvas.Bounds.Width > 300 && canvas.Bounds.Height > 300);
        return new Harness { Vm = vm, Canvas = canvas, Window = window };
    }

    [AvaloniaFact]
    public void Set_scale_reports_the_length_between_two_clicks()
    {
        var h = Open();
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
        h.Window.Close();
    }

    [AvaloniaFact]
    public void The_source_tool_adds_sources_and_picks_up_existing_ones()
    {
        var h = Open();
        h.Vm.SetToolCommand.Execute("Source");
        h.Click(new Point(200, 200));
        h.Click(new Point(500, 300));
        Assert.Equal(2, h.Vm.Floorplan.Sources.Count);
        Assert.Equal("X-ray tube 2", h.Vm.Floorplan.Sources[1].Label);

        var first = h.Vm.Floorplan.Sources[0];
        var x = first.X;
        h.Drag(new Point(200, 200), new Point(260, 200));   // dragging an existing source moves it
        Assert.Equal(2, h.Vm.Floorplan.Sources.Count);
        Assert.True(first.X > x);
        h.Window.Close();
    }

    [AvaloniaFact]
    public void Drawing_a_wall_creates_a_barrier_row()
    {
        var h = Open();
        h.Vm.SetToolCommand.Execute("Wall");
        h.Drag(new Point(100, 100), new Point(300, 100));

        var wall = Assert.Single(h.Vm.Floorplan.Walls);
        Assert.True(wall.Length > 1);
        Assert.Equal(wall.Y1, wall.Y2, 6);           // horizontal
        Assert.Same(wall, h.Vm.SelectedFloorplanItem);
        Assert.Single(h.Vm.Barriers);
        h.Window.Close();
    }

    [AvaloniaFact]
    public void Door_and_window_tools_draw_barriers_of_those_kinds()
    {
        var h = Open();
        h.Vm.SetToolCommand.Execute("Door");
        h.Drag(new Point(100, 100), new Point(200, 100));
        h.Vm.SetToolCommand.Execute("Window");
        h.Drag(new Point(100, 250), new Point(250, 250));

        Assert.Equal(2, h.Vm.Floorplan.Walls.Count);
        Assert.Equal(WallKinds.Door, h.Vm.Floorplan.Walls[0].Kind);
        Assert.Equal("Door 1", h.Vm.Floorplan.Walls[0].Name);
        Assert.Equal(WallKinds.Window, h.Vm.Floorplan.Walls[1].Kind);
        Assert.Equal("Window 1", h.Vm.Floorplan.Walls[1].Name);
        Assert.Equal(2, h.Vm.Barriers.Count); // calculated like any other barrier
        Assert.Contains(h.Vm.Barriers, b => b.Name == "Door 1");
        h.Window.Close();
    }

    [AvaloniaFact]
    public void Zooming_in_allows_finer_placement()
    {
        var h = Open();
        var before = h.Canvas.Scale;
        h.Canvas.ZoomBy(10);
        Assert.Equal(before * 10, h.Canvas.Scale, 6);
        Assert.True(h.Canvas.Scale > 400, "should zoom well past the old 400 px/m limit");

        // A 100 px drag is now only a few centimetres.
        h.Vm.SetToolCommand.Execute("Wall");
        h.Drag(new Point(100, 100), new Point(200, 100));
        var wall = Assert.Single(h.Vm.Floorplan.Walls);
        Assert.True(wall.Length < 0.2, $"wall is {wall.Length} m");
        h.Window.Close();
    }

    [AvaloniaFact]
    public void The_mouse_wheel_zooms_the_floorplan_inside_the_editor_dialog()
    {
        // In the app the editor is shown by a DialogHost, which can claim wheel events before
        // they reach the canvas; zooming must still work there.
        TestEnvironment.UseInvariantNumbers();
        var dialogs = new DialogManager();
        dialogs.Register<ShieldingDesignEditorView, ShieldingDesignEditorViewModel>();
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, new Sites { Name = "S" },
            new Units { id = 1, Modality = Modalities.XRayRoom }, null, dialogs);
        var window = new Window
        {
            Width = 2200, Height = 1500,
            Content = new Grid { Children = { new DialogHost { Manager = dialogs } } }
        };
        window.Show();
        dialogs.CreateDialog(vm).Show();
        Dispatcher.UIThread.RunJobs();
        vm.SelectedTabIndex = 1;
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
        window.Close();
    }

    [AvaloniaFact]
    public void A_click_without_dragging_does_not_create_a_wall()
    {
        var h = Open();
        h.Vm.SetToolCommand.Execute("Wall");
        h.Click(new Point(150, 150));
        Assert.Empty(h.Vm.Floorplan.Walls);
        h.Window.Close();
    }

    [AvaloniaFact]
    public void Drawing_an_area_and_placing_the_source()
    {
        var h = Open();
        h.Vm.SetToolCommand.Execute("Zone");
        h.Drag(new Point(100, 100), new Point(250, 200));
        var zone = Assert.Single(h.Vm.Floorplan.Zones);
        Assert.True(zone.Width > 0 && zone.Height > 0);

        h.Vm.SetToolCommand.Execute("Source");
        h.Click(new Point(400, 300));
        Assert.Single(h.Vm.Floorplan.Sources);
        h.Window.Close();
    }

    [AvaloniaFact]
    public void Symbols_are_placed_with_the_insert_tool_and_can_be_moved()
    {
        var h = Open();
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
        h.Window.Close();
    }

    [AvaloniaFact]
    public void Text_boxes_are_placed_once_then_the_select_tool_returns()
    {
        var h = Open();
        h.Vm.InsertSymbolCommand.Execute(FloorplanSymbols.Text);
        h.Click(new Point(200, 200));
        var box = Assert.Single(h.Vm.Floorplan.Items);
        Assert.True(box.IsText);
        Assert.True(box.AutoFit);
        Assert.Equal(FloorplanTool.Select, h.Vm.Tool);
        h.Window.Close();
    }

    [AvaloniaFact]
    public void Dragging_a_barrier_label_moves_only_the_label()
    {
        var h = Open();
        h.Vm.SetToolCommand.Execute("Wall");
        h.Drag(new Point(100, 100), new Point(400, 100));
        var wall = h.Vm.Floorplan.Walls.Single();
        var (x1, y1, x2, y2) = (wall.X1, wall.Y1, wall.X2, wall.Y2);
        h.Vm.SetToolCommand.Execute("Select");

        // The default label sits just below a horizontal wall drawn left to right (12 px + half the wall).
        h.Drag(new Point(250, 117), new Point(320, 190));

        Assert.True(wall.HasCustomLabelPosition);
        Assert.True(wall.LabelOffsetX > 0);
        Assert.True(wall.LabelOffsetY > 0);
        Assert.Equal((x1, y1, x2, y2), (wall.X1, wall.Y1, wall.X2, wall.Y2)); // the wall itself did not move
        Assert.Same(wall, h.Vm.SelectedFloorplanItem);
        h.Window.Close();
    }

    [AvaloniaFact]
    public void Clicking_a_label_without_dragging_keeps_it_automatic()
    {
        var h = Open();
        h.Vm.SetToolCommand.Execute("Wall");
        h.Drag(new Point(100, 100), new Point(400, 100));
        var wall = h.Vm.Floorplan.Walls.Single();
        h.Vm.SetToolCommand.Execute("Select");

        h.Click(new Point(250, 117));
        Assert.Same(wall, h.Vm.SelectedFloorplanItem);
        Assert.False(wall.HasCustomLabelPosition);
        h.Window.Close();
    }

    [AvaloniaFact]
    public void Delete_removes_the_selected_item()
    {
        var h = Open();
        h.Vm.InsertSymbolCommand.Execute(FloorplanSymbols.Chair);
        h.Click(new Point(300, 300));
        h.Vm.SetToolCommand.Execute("Select");
        h.Click(new Point(300, 300));
        Assert.IsType<FloorplanItem>(h.Vm.SelectedFloorplanItem);

        h.Canvas.DeleteSelected();
        Assert.Empty(h.Vm.Floorplan.Items);
        h.Window.Close();
    }

    [AvaloniaFact]
    public void Escape_in_a_text_box_cancels_the_insert_tool()
    {
        var h = Open();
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
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(FloorplanTool.Select, h.Vm.Tool);
        h.Window.Close();
    }
}
