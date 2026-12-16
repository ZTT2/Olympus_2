using System.Net.Http;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Maps;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Maps;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>The Site Map in a real (headless) window: wheel, drag, clicks and keys on the map, placing mode, the window itself.</summary>
public sealed class SiteMapWindowTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly FakeMapTiles _tiles = new();
    private readonly FakeOsmServer _server = FakeOsmServer.Offline();
    private readonly List<Window> _windows = [];

    public SiteMapWindowTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        TestUsers.SignInAsAdmin(_db);
        CalendarTaskRepository.EnsureTables();
        UndoJournal.Shared.Clear();
        Motion.Override = true;   // every movement ends at once
    }

    public void Dispose()
    {
        SiteMapWindow.CloseAll();
        foreach (var window in _windows) window.Close();
        Motion.Override = null;
        UndoJournal.Shared.Clear();
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private static int AddSite(string name, double? latitude = null, double? longitude = null, string city = "Seattle", string state = "WA")
    {
        Assert.True(EquipmentManager.AddSite(new Sites
        {
            Name = name, FacilityName = name, Shortcode = "S" + name[^1], AddressLine1 = "1 Example St", City = city, State = state, ZIP = "98101",
            Latitude = latitude, Longitude = longitude
        }));
        return EquipmentManager.GetSites().Single(s => s.Name == name).SiteID!.Value;
    }

    /// <summary>
    /// Whether the page moves within a time. ShadUI scrolls it frame by frame, and Avalonia asks for the next frame with a timer, which
    /// comes only while the test waits asynchronously.
    /// </summary>
    private static async Task<bool> ScrollsWithin(ScrollViewer page, int milliseconds)
    {
        for (var end = Environment.TickCount64 + milliseconds; page.Offset.Y == 0 && Environment.TickCount64 < end; await Task.Delay(5)) Settle();
        return page.Offset.Y != 0;
    }

    private static void Settle()
    {
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    /// <summary>
    /// Runs the window until the map keeps its size and answers the pointer. Both lag behind a layout: what a pointer hits is
    /// looked up in the picture drawn last. A map that never answers fails here.
    /// </summary>
    private static void SettleMap(SiteMapCanvas canvas)
    {
        var window = TopLevel.GetTopLevel(canvas)!;
        var (size, same, hit) = (default(Size), 0, default(IInputElement));
        for (var i = 0; i < 300 && same < 5; i++)
        {
            Settle();
            Thread.Sleep(5);   // the drawn picture is handed over on another thread
            hit = window.InputHitTest(InWindow(canvas, canvas.Bounds.Width / 2, canvas.Bounds.Height / 2));
            same = canvas.Bounds.Size == size && ReferenceEquals(hit, canvas) ? same + 1 : 0;
            size = canvas.Bounds.Size;
        }
        Assert.True(same >= 5, $"the map does not answer the pointer: size {canvas.Bounds}, hit {hit}");
    }

    private (SiteMapWindow Window, SiteMapViewModel Map, SiteMapCanvas Canvas) Open(double width = 1200, double height = 800)
    {
        var map = new SiteMapViewModel(GlobalConfig.currentUser!, () => SiteMapViewModel.ReadInput(DateTime.Today), _tiles, new Geocoder(_server));
        var window = SiteMapWindow.Show(map);
        (window.Width, window.Height) = (width, height);
        Settle();
        var canvas = window.GetVisualDescendants().OfType<SiteMapCanvas>().Single();
        SettleMap(canvas);
        return (window, map, canvas);
    }

    /// <summary>The same content in a plain window, which has the layer tooltips and menus need without a desktop.</summary>
    private (Window Window, SiteMapViewModel Map, SiteMapCanvas Canvas) OpenPlain()
    {
        var map = new SiteMapViewModel(GlobalConfig.currentUser!, () => SiteMapViewModel.ReadInput(DateTime.Today), _tiles, new Geocoder(_server));
        var window = TestWindows.Show(new SiteMapView { DataContext = map }, 1200, 800);
        _windows.Add(window);
        Settle();
        var canvas = window.GetVisualDescendants().OfType<SiteMapCanvas>().Single();
        SettleMap(canvas);
        return (window, map, canvas);
    }

    /// <summary>Where a point of the map is in its window.</summary>
    private static Point InWindow(Visual canvas, double x, double y) =>
        canvas.TranslatePoint(new Point(x, y), (Visual)TopLevel.GetTopLevel(canvas)!)!.Value;

    private static Point OnMap(SiteMapCanvas canvas, double latitude, double longitude)
    {
        var (x, y) = canvas.Viewport!.ScreenOf(latitude, longitude, canvas.Bounds.Width, canvas.Bounds.Height);
        return InWindow(canvas, x, y);
    }

    private static void Click(Window window, Point at)
    {
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Settle();
    }

    /// <summary>Drags from a point of the map, by pixels of the map (the window may be scaled).</summary>
    private static void Drag(SiteMapCanvas canvas, Point from, Vector by)
    {
        var window = (Window)TopLevel.GetTopLevel(canvas)!;
        Point At(double part) => InWindow(canvas, from.X + by.X * part, from.Y + by.Y * part);
        window.MouseMove(At(0));
        window.MouseDown(At(0), MouseButton.Left);
        for (var i = 1; i <= 5; i++) window.MouseMove(At(i / 5.0));
        window.MouseUp(At(1), MouseButton.Left);
        Settle();
    }

    private static T Named<T>(Visual root, string name) where T : Control => root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    [AvaloniaFact]
    public void The_map_fills_the_window_and_the_list_of_sites_without_a_location_is_folded_with_its_number()
    {
        AddSite("Clinic 1", 47.6, -122.3);
        AddSite("Clinic 2");
        AddSite("Clinic 3");
        var (window, map, canvas) = Open();

        Assert.True(canvas.Bounds.Height > 800 * 0.75, $"{canvas.Bounds}");
        Assert.True(canvas.Bounds.Width > 1200 * 0.95);
        Assert.True(canvas.IsFocused);
        var list = Named<Expander>(window, "MissingSites");
        Assert.False(list.IsExpanded);
        Assert.Equal("Sites without a location (2)", list.Header);

        map.IsMissingOpen = true;
        Settle();
        Assert.Equal(2, list.GetVisualDescendants().OfType<Button>().Count(b => b.IsEffectivelyVisible && b.Command == map.StartAddLocationCommand));
        Assert.True(canvas.Bounds.Height > 300);
    }

    [AvaloniaFact]
    public void At_the_smallest_window_size_the_map_and_the_placing_banner_are_usable()
    {
        AddSite("Clinic 1", 47.6, -122.3);
        AddSite("Clinic 2");
        var (window, map, canvas) = Open(720, 480);
        Assert.Equal((720, 480), DicomViewerWindow.MinimumSize(null, 1, 1));
        Assert.True(canvas.Bounds.Height >= 250, $"{canvas.Bounds}");

        map.StartAddLocationCommand.Execute(map.Missing[0]);
        Settle();
        var banner = Named<Border>(window, "Placing");
        Assert.True(banner.IsEffectivelyVisible);
        Assert.True(banner.Bounds.Width <= canvas.Bounds.Width);
        Assert.True(canvas.Bounds.Height - banner.Bounds.Bottom >= 60, $"map {canvas.Bounds}, banner {banner.Bounds}");
        var save = banner.GetVisualDescendants().OfType<Button>().Single(b => b.Command == map.SaveLocationCommand);
        Assert.True(save.TranslatePoint(new Point(save.Bounds.Width, save.Bounds.Height), window)!.Value.X <= window.Width);
    }

    [AvaloniaFact]
    public void The_window_opens_at_nine_tenths_of_the_main_window_and_can_be_maximised()
    {
        Assert.Equal((1728d, 972d), DicomViewerWindow.InitialSize(new Size(1920, 1080), new PixelSize(3840, 2160), 1, 1, SiteMapWindow.OwnerShare));
        var (window, _, _) = Open();
        Assert.True(window.CanResize);
        Assert.True(window.CanMaximize);
        Assert.Same(window, SiteMapWindow.OpenNow);
        Assert.True(SiteMapWindow.TryActivate());   // asked for again: the same window
        Assert.Same(window, SiteMapWindow.OpenNow);
    }

    [AvaloniaFact]
    public async Task The_wheel_zooms_about_the_pointer_and_nothing_around_the_map_scrolls()
    {
        var viewport = new MapViewport(47, -122, 6);
        var pane = new SiteMapPane { Height = 400, Viewport = viewport, TileSource = _tiles };
        var scroller = new ScrollViewer { Content = new StackPanel { Children = { new Border { Height = 200 }, pane, new Border { Height = 2000 } } } };
        var window = TestWindows.Show(scroller, 800, 700);
        _windows.Add(window);
        Settle();
        var canvas = pane.GetVisualDescendants().OfType<SiteMapCanvas>().Single();
        SettleMap(canvas);
        var under = viewport.PlaceAt(600, 300, canvas.Bounds.Width, canvas.Bounds.Height);

        window.MouseWheel(InWindow(canvas, 600, 300), new Vector(0, 1));
        Settle();
        Assert.True(viewport.Zoom > 6, $"the wheel did nothing: page at {scroller.Offset}, map {canvas.Bounds}, hit {window.InputHitTest(InWindow(canvas, 600, 300))}");
        Assert.Equal(6 + SiteMapCanvas.StepsPerNotch, viewport.Zoom, 6);
        var after = viewport.ScreenOf(under.Latitude, under.Longitude, canvas.Bounds.Width, canvas.Bounds.Height);
        Assert.Equal((600, 300), (Math.Round(after.X, 3), Math.Round(after.Y, 3)));

        // A touchpad's small parts add up, over the zoom buttons too.
        var buttons = Named<Border>(pane, "ZoomButtons");
        for (var i = 0; i < 10; i++) window.MouseWheel(InWindow(buttons, 20, 20), new Vector(0, -0.1));
        Settle();
        Assert.Equal(6, viewport.Zoom, 6);

        // At the largest zoom the turn is still used up; beside the map the page scrolls.
        viewport.Show(new MapPosition(47, -122, WebMercator.MaxZoom));
        window.MouseWheel(InWindow(canvas, 600, 300), new Vector(0, 1));
        window.MouseWheel(InWindow(canvas, 600, 300), new Vector(1, 0));
        Assert.False(await ScrollsWithin(scroller, 400), $"the page scrolled to {scroller.Offset}");
        window.MouseWheel(new Point(400, 100), new Vector(0, -1));
        Assert.True(await ScrollsWithin(scroller, 5000), "the page does not scroll beside the map");
    }

    [AvaloniaFact]
    public async Task A_moving_zoom_asks_for_no_tiles_until_it_rests_and_then_only_for_those_in_view()
    {
        Motion.Override = false;
        AddSite("Clinic 1", 47.6, -122.3);
        var (window, map, canvas) = Open();
        await Rest();
        map.Viewport.Show(new MapPosition(47.6, -122.3, 6));
        await Rest();
        _tiles.Asked.Clear();

        var zooms = new HashSet<double>();
        for (var i = 0; i < 12; i++)
        {
            window.MouseWheel(InWindow(canvas, 500, 300), new Vector(0, 0.5));
            Settle();
            zooms.Add(map.Viewport.Zoom);
        }
        Assert.True(zooms.Count > 6, "the zoom goes in small steps");
        Assert.Empty(_tiles.Asked);

        var until = DateTime.UtcNow.AddSeconds(5);
        while (Math.Abs(map.Viewport.Zoom - 9.6) > 1e-6 && DateTime.UtcNow < until) Settle();
        Assert.Equal(9.6, map.Viewport.Zoom, 6);
        await Rest();
        var view = WebMercator.VisibleTiles(map.Viewport.Centre, map.Viewport.Zoom, canvas.Bounds.Width, canvas.Bounds.Height).Select(t => t.Tile).ToHashSet();
        Assert.NotEmpty(_tiles.Asked);
        Assert.Subset(view, _tiles.Asked.ToHashSet());
        Assert.Equal(_tiles.Asked.Count, _tiles.Asked.Distinct().Count());
        return;

        static async Task Rest()
        {
            await Task.Delay(SiteMapCanvas.ZoomRest + TimeSpan.FromMilliseconds(60));   // awaiting lets the timer run
            Settle();
        }
    }

    [AvaloniaFact]
    public void A_drag_pans_a_double_click_zooms_in_and_the_keys_and_buttons_work()
    {
        AddSite("Clinic 1", 47.6, -122.3);
        AddSite("Clinic 2", 61.2, -149.9, "Anchorage", "AK");
        var (window, map, canvas) = Open();
        var fitted = map.Viewport.Position;
        var before = map.Viewport.ScreenOf(47.6, -122.3, canvas.Bounds.Width, canvas.Bounds.Height);
        var size = canvas.Bounds.Size;

        Drag(canvas, new Point(300, 500), new Vector(120, -60));
        var after = map.Viewport.ScreenOf(47.6, -122.3, canvas.Bounds.Width, canvas.Bounds.Height);
        Assert.Equal((size, fitted.Zoom), (canvas.Bounds.Size, map.Viewport.Zoom));   // a drag changes neither
        Assert.Equal(before.X + 120, after.X, 3);
        Assert.Equal(before.Y - 60, after.Y, 3);

        var zoom = map.Viewport.Zoom;
        var at = InWindow(canvas, 300, 500);
        var under = map.Viewport.PlaceAt(300, 500, canvas.Bounds.Width, canvas.Bounds.Height);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Settle();
        Assert.Equal(zoom + 1, map.Viewport.Zoom, 6);
        Assert.Equal(300, map.Viewport.ScreenOf(under.Latitude, under.Longitude, canvas.Bounds.Width, canvas.Bounds.Height).X, 3);

        window.KeyPress(Key.Add, RawInputModifiers.None, PhysicalKey.NumPadAdd, "+");
        Assert.Equal(zoom + 2, map.Viewport.Zoom, 6);
        window.KeyPress(Key.Subtract, RawInputModifiers.None, PhysicalKey.NumPadSubtract, "-");
        Assert.Equal(zoom + 1, map.Viewport.Zoom, 6);
        var longitude = map.Viewport.Longitude;
        window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
        Assert.True(map.Viewport.Longitude > longitude);

        foreach (var name in new[] { "ZoomInButton", "ZoomOutButton", "FitAllButton" })
        {
            var button = Named<Button>(window, name);
            Assert.True(button.Bounds is { Width: >= 32, Height: >= 32 });
            Assert.False(string.IsNullOrEmpty(Avalonia.Automation.AutomationProperties.GetName(button)));
            Assert.NotNull(ToolTip.GetTip(button));
        }
        Click(window, InWindow(Named<Button>(window, "ZoomInButton"), 18, 18));
        Assert.Equal(zoom + 2, map.Viewport.Zoom, 6);
        Click(window, InWindow(Named<Button>(window, "FitAllButton"), 18, 18));
        Assert.Equal(fitted, map.Viewport.Position);
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void The_zoom_buttons_stand_on_a_solid_face_with_a_border(string theme)
    {
        var (mode, colours) = (UiScaleService.Settings.Theme, UiScaleService.Settings.Colours);
        try
        {
            ThemeService.Apply(theme, colours);
            AddSite("Clinic 1", 47.6, -122.3);
            var (window, _, _) = Open();
            var face = Named<Border>(window, "ZoomButtons");
            Assert.Equal(255, Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(face.Background).Color.A);
            Assert.Equal(255, Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(face.BorderBrush).Color.A);
        }
        finally
        {
            ThemeService.Apply(mode, colours);
        }
    }

    [AvaloniaFact]
    public void A_click_on_a_count_mark_zooms_to_its_sites_and_sites_at_one_place_are_spread_out()
    {
        AddSite("Clinic 1", 47.60, -122.33);
        AddSite("Clinic 2", 47.66, -122.28);
        AddSite("Clinic 3", 61.2, -149.9, "Anchorage", "AK");
        AddSite("Clinic 4", 25.76, -80.19, "Miami", "FL");
        AddSite("Clinic 5", 25.76, -80.19, "Miami", "FL");
        var (window, map, canvas) = OpenPlain();
        Assert.Equal(3, canvas.ShownNow().Count);

        Click(window, OnMap(canvas, 47.63, -122.305));
        Assert.Equal(["Clinic 1", "Clinic 2"], canvas.ShownNow().Select(s => s.Pin!.Name).Order());
        Assert.True(map.Viewport.Zoom > 10);

        map.Viewport.FitPoints(map.Pins.Select(p => (p.Latitude, p.Longitude)));
        Settle();
        var zoom = map.Viewport.Zoom;
        Click(window, OnMap(canvas, 25.76, -80.19));
        Assert.Equal(zoom, map.Viewport.Zoom);
        var spread = canvas.ShownNow().Where(s => s.Pin?.Name is "Clinic 4" or "Clinic 5").ToList();
        Assert.Equal(2, spread.Count);

        // A click on one of the two opens that one in Site Workspace, and the window closes.
        var opened = 0;
        map.CloseRequested += () => opened++;
        Click(window, InWindow(canvas, spread[0].Centre.X, spread[0].Centre.Y));
        Assert.Equal(1, opened);
    }

    [AvaloniaFact]
    public void Opening_a_site_from_its_pin_closes_the_window()
    {
        AddSite("Clinic 1", 47.6, -122.3);
        var (_, map, canvas) = Open();
        canvas.PinCommand!.Execute(map.Pins[0]);
        Settle();
        Assert.Null(SiteMapWindow.OpenNow);
        Assert.True(map.IsClosed);
    }

    [AvaloniaFact]
    public void A_pin_is_reached_with_the_keys_and_its_menu_has_Move_Pin_for_an_account_that_may_edit()
    {
        AddSite("Clinic 1", 47.6, -122.3);
        AddSite("Clinic 2", 61.2, -149.9, "Anchorage", "AK");
        var (window, map, canvas) = OpenPlain();
        window.KeyPress(Key.N, RawInputModifiers.None, PhysicalKey.N, "n");
        Assert.Contains("Clinic 2", (string)ToolTip.GetTip(canvas)!);   // the one most to the left
        window.KeyPress(Key.N, RawInputModifiers.None, PhysicalKey.N, "n");
        Assert.Contains("Clinic 1", (string)ToolTip.GetTip(canvas)!);
        Assert.EndsWith("Click to open in Site Workspace", (string)ToolTip.GetTip(canvas)!);

        var pin = map.Pins.Single(p => p.Name == "Clinic 1");
        var items = canvas.MenuFor(pin)!.Items.Cast<MenuItem>().ToList();
        Assert.Equal(["Open in Site Workspace", "Move Pin"], items.Select(i => i.Header));
        items[1].Command!.Execute(items[1].CommandParameter);
        Settle();
        Assert.True(canvas.IsPlacing);
        Assert.Equal(new GeoPoint(47.6, -122.3), canvas.Marker);

        canvas.MovePinCommand = null;
        Assert.Equal(["Open in Site Workspace"], canvas.MenuFor(pin)!.Items.Cast<MenuItem>().Select(i => i.Header));
    }

    [AvaloniaFact]
    public void Placing_a_site_click_drag_save_and_its_pin_is_there_and_the_list_is_shorter()
    {
        AddSite("Clinic 1", 47.6, -122.3);
        var second = AddSite("Clinic 2");
        AddSite("Clinic 3");
        var (window, map, canvas) = Open();
        map.IsMissingOpen = true;
        Settle();
        var add = window.GetVisualDescendants().OfType<Button>()
            .First(b => b.Command == map.StartAddLocationCommand && b.IsEffectivelyVisible);
        Click(window, InWindow(add, add.Bounds.Width / 2, add.Bounds.Height / 2));
        Assert.True(canvas.IsPlacing);
        Assert.True(canvas.IsFocused);
        Assert.Null(canvas.Marker);

        // The end of a drag sets nothing; a click does, also on a pin (which doesn't open).
        Drag(canvas, new Point(300, 450), new Vector(-80, 40));
        Assert.Null(canvas.Marker);
        Click(window, OnMap(canvas, 47.6, -122.3));
        Assert.NotNull(canvas.Marker);
        Assert.Same(window, SiteMapWindow.OpenNow);
        Assert.Equal(47.6, canvas.Marker!.Value.Latitude, 3);

        // The wheel still zooms, and a click on another place moves the marker there.
        var zoom = map.Viewport.Zoom;
        window.MouseWheel(InWindow(canvas, 300, 450), new Vector(0, 1));
        Settle();
        Assert.Equal(zoom + SiteMapCanvas.StepsPerNotch, map.Viewport.Zoom, 6);
        Click(window, InWindow(canvas, 420, 460));
        var clicked = canvas.Marker!.Value;
        var there = map.Viewport.PlaceAt(420, 460, canvas.Bounds.Width, canvas.Bounds.Height);
        Assert.Equal(there.Latitude, clicked.Latitude, 5);
        Assert.Equal(there.Longitude, clicked.Longitude, 5);
        Assert.Equal(SiteLocation.Text(clicked.Latitude), map.Location.LatitudeText);

        // The marker is dragged by its head: its tip goes as far as the pointer, and the map stays.
        var position = map.Viewport.Position;
        Drag(canvas, new Point(420, 440), new Vector(90, 50));
        Assert.Equal(position, map.Viewport.Position);
        var dropped = map.Viewport.ScreenOf(canvas.Marker!.Value.Latitude, canvas.Marker.Value.Longitude, canvas.Bounds.Width, canvas.Bounds.Height);
        Assert.Equal(510, dropped.X, 0);
        Assert.Equal(510, dropped.Y, 0);
        var marker = canvas.Marker.Value;
        Assert.Equal((Math.Round(marker.Latitude, 6), Math.Round(marker.Longitude, 6)), (marker.Latitude, marker.Longitude));

        window.KeyPress(Key.S, RawInputModifiers.Control, PhysicalKey.S, null);   // Save Location
        Settle();
        Assert.False(canvas.IsPlacing);
        Assert.Equal(new SiteCoordinates(marker.Latitude, marker.Longitude), SiteCoordinates.Of(EquipmentManager.GetSite(second)!));
        Assert.Equal("Sites without a location (1)", Named<Expander>(window, "MissingSites").Header);
        Assert.Contains(canvas.ShownNow().SelectMany(s => s.Mark.Pins), p => p.SiteId == second);
        Assert.Equal("Place the next one: Clinic 3", map.NextText);
        Assert.True(Named<Border>(window, "NextOffer").IsEffectivelyVisible);

        // Undo in the window's own toast.
        var undo = window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == MainViewModel.UndoLabel);
        undo.Command?.Execute(undo.CommandParameter);
        if (undo.Command is null) Click(window, InWindow(undo, undo.Bounds.Width / 2, undo.Bounds.Height / 2));
        Settle();
        Assert.Null(EquipmentManager.GetSite(second)!.Latitude);
        Assert.Equal(2, map.Missing.Count);
        Assert.Empty(_server.Requests);
    }

    [AvaloniaFact]
    public void Esc_steps_back_from_placing_then_closes_the_window()
    {
        AddSite("Clinic 1", 47.6, -122.3);
        var second = AddSite("Clinic 2");
        var (window, map, canvas) = Open();
        map.StartAddLocationCommand.Execute(map.Missing[0]);
        Settle();
        Click(window, InWindow(canvas, 400, 500));
        Assert.NotNull(map.PlacingMarker);

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Assert.False(map.IsPlacing);
        Assert.Same(window, SiteMapWindow.OpenNow);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Assert.Null(SiteMapWindow.OpenNow);
        Assert.True(map.IsClosed);
        Assert.Null(EquipmentManager.GetSite(second)!.Latitude);
    }

    [AvaloniaFact]
    public void A_long_site_name_in_the_route_list_ends_in_dots_shows_in_full_and_can_be_clicked()
    {
        const string name = "The Regional Medical Center and Outpatient Imaging Pavilion of the Northern Valley 1";
        AddSite(name, 47.6, -122.3);
        var (window, map, canvas) = Open();
        map.IsPlanningRoute = true;
        Settle();
        SettleMap(canvas);

        var choice = Assert.Single(map.RouteChoices);
        var shown = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == name && ReferenceEquals(t.DataContext, choice));
        Assert.True(shown.TextLayout.TextLines[0].HasCollapsed);
        Assert.Equal(name, ToolTip.GetTip(shown));
        Click(window, shown.TranslatePoint(new Point(20, shown.Bounds.Height / 2), window)!.Value);
        Assert.True(choice.IsPicked);
    }

    [AvaloniaFact]
    public void The_idle_lock_hides_the_window_and_after_unlocking_the_marker_that_was_not_saved_is_still_there()
    {
        AddSite("Clinic 1", 47.6, -122.3);
        var second = AddSite("Clinic 2");
        var main = TestWindows.Show(new Border(), 1400, 900);
        _windows.Add(main);
        var (window, map, canvas) = Open();
        map.StartAddLocationCommand.Execute(map.Missing[0]);
        Settle();
        Click(window, InWindow(canvas, 400, 500));
        var marker = map.PlacingMarker;
        Assert.NotNull(marker);
        var position = map.Viewport.Position;

        // What the main window does on a lock and after it (MainWindow.OnLockChanged).
        Assert.Contains(window, IdleLockInput.WindowsToCover([main, window], main));
        window.Hide();
        Settle();
        Assert.False(window.IsVisible);
        Assert.Null(EquipmentManager.GetSite(second)!.Latitude);   // the lock saves nothing
        window.Show();
        Settle();

        Assert.Same(window, SiteMapWindow.OpenNow);
        Assert.True(canvas.IsPlacing);
        Assert.Equal(marker, canvas.Marker);
        Assert.Equal(position, map.Viewport.Position);
        window.MouseWheel(InWindow(canvas, 400, 500), new Vector(0, 1));   // the map still answers
        Settle();
        Assert.Equal(position.Zoom + SiteMapCanvas.StepsPerNotch, map.Viewport.Zoom, 6);
        map.SaveLocationCommand.Execute(null);
        Assert.Equal(marker!.Value.Latitude, EquipmentManager.GetSite(second)!.Latitude);
    }

    [AvaloniaFact]
    public void A_map_taken_out_of_its_window_in_the_middle_of_a_zoom_zooms_again_when_it_comes_back()
    {
        Motion.Override = false;
        var viewport = new MapViewport(47, -122, 6);
        var pane = new SiteMapPane { Viewport = viewport, TileSource = _tiles };
        var window = TestWindows.Show(pane, 800, 600);
        _windows.Add(window);
        var canvas = pane.GetVisualDescendants().OfType<SiteMapCanvas>().Single();
        SettleMap(canvas);
        canvas.ZoomSmoothly(2, new Point(400, 300));   // asks for a frame that this window never draws
        window.Close();

        window.Content = null;
        var second = TestWindows.Show(pane, 800, 600);
        _windows.Add(second);
        SettleMap(canvas);
        var zoom = viewport.Zoom;
        canvas.ZoomSmoothly(1, new Point(400, 300));
        for (var i = 0; i < 400 && Math.Abs(viewport.Zoom - zoom - 1) > 1e-6; i++)
        {
            Settle();
            Thread.Sleep(2);
        }
        Assert.Equal(zoom + 1, viewport.Zoom, 6);
    }

    /// <summary>A server that never answers: a request ends only when it is cancelled.</summary>
    private sealed class SilentServer : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException();
        }
    }

    [AvaloniaFact]
    public async Task The_idle_lock_stops_Find_All_Missing_and_says_so()
    {
        AddSite("Clinic 1", 47.6, -122.3);
        var second = AddSite("Clinic 2");
        AddSite("Clinic 3");
        var server = new SilentServer();
        var map = new SiteMapViewModel(GlobalConfig.currentUser!, () => SiteMapViewModel.ReadInput(DateTime.Today), _tiles, new Geocoder(server));
        var window = SiteMapWindow.Show(map);
        Settle();
        var run = map.FindAllMissingCommand.ExecuteAsync(null);
        Assert.True(map.IsFindingAll);

        window.Hide();
        await run;

        Assert.False(map.IsFindingAll);
        Assert.Equal("Found 0 of 2 sites; stopped because Olympus locked.", map.FindAllProgress);
        Assert.Null(EquipmentManager.GetSite(second)!.Latitude);
        Assert.Equal(1, server.Requests);
        window.Show();
        Assert.True(map.FindAllMissingCommand.CanExecute(null));   // it can be started again
    }

    [AvaloniaFact]
    public void Signing_out_closes_the_window_and_drops_a_marker_that_was_not_saved()
    {
        AddSite("Clinic 1", 47.6, -122.3);
        var second = AddSite("Clinic 2");
        PageFactoryShell(out var main);
        main.LoginCommand.Execute(new[] { "Admin", "Admin" });
        Assert.NotNull(main.CurrentUser);
        var (_, map, _) = Open();
        map.StartAddLocationCommand.Execute(map.Missing[0]);
        map.PlacingMarker = new GeoPoint(1, 2);

        main.LogoutCommand.Execute(null);
        Settle();

        Assert.Null(main.CurrentUser);
        Assert.Null(SiteMapWindow.OpenNow);
        Assert.True(map.IsClosed);
        Assert.Null(EquipmentManager.GetSite(second)!.Latitude);
    }

    private static void PageFactoryShell(out MainViewModel main)
    {
        HomeViewModel? home = null;
        Factories.PageFactory? factory = null;
        factory = new Factories.PageFactory(name => name switch
        {
            ApplicationPageNames.Login => new LoginViewModel(),
            ApplicationPageNames.Home => home ??= new HomeViewModel(factory!),
            _ => new PageViewModel { PageName = name }
        });
        main = new MainViewModel(factory);
    }

    [AvaloniaFact]
    public async Task A_click_on_a_pin_of_the_Equipment_Managers_map_shows_that_sites_floor_maps()
    {
        // The pin was handed to a command that took a number: every click on a pin there threw.
        var (first, _) = _db.AddSiteAndUnit("Alpha Clinic", "SN-A");
        var (second, _) = _db.AddSiteAndUnit("Beta Clinic", "SN-B");
        EquipmentManager.SetSiteLocation(first.SiteID!.Value, new SiteCoordinates(47.6, -122.3));
        EquipmentManager.SetSiteLocation(second.SiteID!.Value, new SiteCoordinates(61.2, -149.9));
        var page = new EquipmentManagerViewModel();
        typeof(EquipmentManagerViewModel).GetField("_mapTiles", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(page, _tiles);
        var register = page.Register!;
        await register.ApplyFilters();
        register.Filters.ViewMode = EquipmentRegisterViewModel.MapMode;
        await register.ApplyFilters();
        var window = TestWindows.Show(new EquipmentRegisterView { DataContext = register }, 1500, 900);
        _windows.Add(window);
        Settle();
        var canvas = window.GetVisualDescendants().OfType<SiteMapCanvas>().Single();
        SettleMap(canvas);
        Assert.Equal(2, canvas.ShownNow().Count);
        Assert.Null(register.MapSite);

        Click(window, OnMap(canvas, 61.2, -149.9));

        Assert.EndsWith("Click to show Floor Maps", canvas.TooltipOf(canvas.ShownNow()[0]));
        Assert.Equal("Beta Clinic", register.MapSite?.Name);
        Assert.Equal(second.SiteID, register.FloorMaps?.SiteId);

        // The same wheel, buttons and menu as the Site Map, without Move Pin.
        var zoom = register.MapViewport.Zoom;
        window.MouseWheel(InWindow(canvas, 200, 200), new Vector(0, 1));
        Assert.Equal(zoom + SiteMapCanvas.StepsPerNotch, register.MapViewport.Zoom, 6);
        Assert.Equal(["Show Floor Maps"], canvas.MenuFor(register.MapPins[0])!.Items.Cast<MenuItem>().Select(i => i.Header));
    }
}
