using System;
using System.Collections.Generic;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Olympus.Simulation.Geometry.Scanner;
using Olympus.Simulation.Geometry.Scanner.Room;
using Olympus_2.ViewModels.Scanner;
using Point = Avalonia.Point;
using Vector = Avalonia.Vector;

namespace Olympus_2.Controls;

/// <summary>
/// The CT room for the scanner console (D258, drawn in 3D since D274): the room (drag to turn it, wheel to zoom, double-click to reset),
/// the view down the bore, and the side and top alignment views with the gantry cut open. A depth-buffered render of
/// <see cref="CtRoomScene"/> from the console's state, so the table and patient go into the bore and lasers land on the patient. A scene
/// with its own fixed palette (like the image canvases), so it reads the same in both themes.
/// </summary>
public sealed class ScannerRoomView : Control
{
    public static readonly StyledProperty<ScannerConsoleViewModel?> ConsoleProperty =
        AvaloniaProperty.Register<ScannerRoomView, ScannerConsoleViewModel?>(nameof(Console));

    public static readonly StyledProperty<ScannerRoomMode> ModeProperty =
        AvaloniaProperty.Register<ScannerRoomView, ScannerRoomMode>(nameof(Mode));

    static ScannerRoomView() => AffectsRender<ScannerRoomView>(ConsoleProperty, ModeProperty);

    public ScannerConsoleViewModel? Console
    {
        get => GetValue(ConsoleProperty);
        set => SetValue(ConsoleProperty, value);
    }

    public ScannerRoomMode Mode
    {
        get => GetValue(ModeProperty);
        set => SetValue(ModeProperty, value);
    }

    /// <summary>The room camera's default turn and tilt (degrees) and distance (mm): from the foot of the table, to the left, above.</summary>
    public const float DefaultYaw = -38, DefaultPitch = 22, DefaultDistance = 6200;

    private static readonly IBrush Label = new SolidColorBrush(Color.FromRgb(0xC9, 0xD5, 0xDB));
    private static readonly IBrush LabelBack = new SolidColorBrush(Color.FromArgb(0xB0, 0x0C, 0x13, 0x17));
    private static readonly IBrush DisplayText = new SolidColorBrush(Color.FromRgb(0x7F, 0xE0, 0xEC));
    private static readonly IBrush Red = new SolidColorBrush(Color.FromRgb(0xFF, 0x4D, 0x42));
    private static readonly IBrush Green = new SolidColorBrush(Color.FromRgb(0x46, 0xD3, 0x6A));
    private static readonly Pen Iso = new(new SolidColorBrush(Color.FromRgb(0x7F, 0xE0, 0xEC)), 1) { DashStyle = new DashStyle(new double[] { 5, 4 }, 0) };

    private float _yaw = DefaultYaw, _pitch = DefaultPitch, _distance = DefaultDistance;
    private Point? _dragFrom;
    private WriteableBitmap? _bitmap;
    private DateTime _lastChange = DateTime.MinValue;
    private readonly DispatcherTimer _settle;

    public ScannerRoomView()
    {
        // While the table moves the room draws at the screen's resolution; once it settles, once more with 2× supersampling.
        _settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
        _settle.Tick += (_, _) =>
        {
            _settle.Stop();
            InvalidateVisual();
        };
    }

    /// <summary>The console redraws when its state changes.</summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ConsoleProperty)
        {
            if (change.OldValue is ScannerConsoleViewModel old) old.PropertyChanged -= OnConsoleChanged;
            if (change.NewValue is ScannerConsoleViewModel now) now.PropertyChanged += OnConsoleChanged;
        }
    }

    private void OnConsoleChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Changed();

    private void Changed()
    {
        _lastChange = DateTime.UtcNow;
        _settle.Stop();
        _settle.Start();
        InvalidateVisual();
    }

    // ------------------------------------------------------------------ orbit (room view)

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Mode != ScannerRoomMode.Room) return;
        if (e.ClickCount == 2)
        {
            (_yaw, _pitch, _distance) = (DefaultYaw, DefaultPitch, DefaultDistance);
            Changed();
            return;
        }
        _dragFrom = e.GetPosition(this);
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragFrom is not { } from) return;
        var at = e.GetPosition(this);
        _yaw = Math.Clamp(_yaw - (float)(at.X - from.X) * 0.3f, -175, 175);
        _pitch = Math.Clamp(_pitch + (float)(at.Y - from.Y) * 0.25f, 2, 80);
        _dragFrom = at;
        Changed();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragFrom = null;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Mode != ScannerRoomMode.Room) return;
        _distance = Math.Clamp(_distance * (e.Delta.Y > 0 ? 0.9f : 1.1f), 2500, 11000);
        Changed();
        e.Handled = true;
    }

    // ------------------------------------------------------------------ cameras

    /// <summary>The camera, cut-aways and caption for <paramref name="mode"/>, for a picture <paramref name="aspect"/> wide per unit high.</summary>
    public static (RoomCamera Camera, IReadOnlyList<RoomClip> Clips, string Caption) ViewFor(ScannerRoomMode mode, CtTableSpec spec, float aspect,
        float yaw = DefaultYaw, float pitch = DefaultPitch, float distance = DefaultDistance)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var iso = (float)spec.IsocentreHeightMm;
        switch (mode)
        {
            case ScannerRoomMode.Bore:
                return (new RoomCamera(new Vector3(0, iso + 40, CtRoomScene.GantryBack + 1500), new Vector3(0, iso - 60, -800), Vector3.UnitY, 38),
                    [], "Down the bore, from behind the gantry");
            case ScannerRoomMode.Side:
            {
                // From the patient's right, the gantry cut open down the middle; the table runs left to right into the gantry.
                var half = Math.Max(1150, 3700 / aspect / 2);
                return (new RoomCamera(new Vector3(-6000, 1000, -1100), new Vector3(0, 1000, -1100), Vector3.UnitY, 0, half),
                    [new RoomClip(RoomPart.Gantry, new Vector4(-1, 0, 0, 0))], "Side view (sagittal alignment), gantry cut open");
            }
            case ScannerRoomMode.Top:
            {
                var half = Math.Max(950, 3700 / aspect / 2);
                return (new RoomCamera(new Vector3(0, 6000, -1100), new Vector3(0, 0, -1100), Vector3.UnitX, 0, half),
                    [new RoomClip(RoomPart.Gantry, new Vector4(0, 1, 0, -iso))], "Top view (coronal alignment), gantry cut open");
            }
            default:
            {
                var target = new Vector3(0, 820, -950);
                var (y, p) = (yaw * MathF.PI / 180, pitch * MathF.PI / 180);
                var eye = target + new Vector3(MathF.Sin(y) * MathF.Cos(p), MathF.Sin(p), -MathF.Cos(y) * MathF.Cos(p)) * distance;
                return (new RoomCamera(eye, target, Vector3.UnitY, 32), [], "Room · drag to turn, wheel to zoom, double-click to reset");
            }
        }
    }

    /// <summary>The scene input for the console's state now.</summary>
    public static CtRoomInput InputFor(ScannerConsoleViewModel c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return new CtRoomInput(c.Spec, c.State, c.Profile, c.GantryPosition, c.ZOf(0),
            ArmsUp: c.Exam.Region is not (BodyRegion.Head or BodyRegion.Neck));
    }

    /// <summary>The floor's contact shadows: under the gantry and the couch.</summary>
    private static IReadOnlyList<(Vector2 Min, Vector2 Max)> Shadows(CtTableSpec spec)
    {
        var front = -(float)spec.GantryFrontMm;
        return
        [
            (new Vector2(-CtRoomScene.GantryHalfWidth + 120, front + 60), new Vector2(CtRoomScene.GantryHalfWidth - 120, CtRoomScene.GantryBack - 60)),
            (new Vector2(-300, front - 260 - 1600), new Vector2(300, front - 260)),
        ];
    }

    // ------------------------------------------------------------------ drawing

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Brushes.Black, bounds);
        if (Console is not { } c || bounds.Width < 10 || bounds.Height < 10) return;
        var scaling = Math.Min(1.5, TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
        int w = Math.Max(1, (int)(bounds.Width * scaling)), h = Math.Max(1, (int)(bounds.Height * scaling));
        var spec = c.Spec;
        var (camera, clips, caption) = ViewFor(Mode, spec, w / (float)h, _yaw, _pitch, _distance);
        var scene = CtRoomScene.Build(InputFor(c));
        var settled = (DateTime.UtcNow - _lastChange).TotalMilliseconds > 220;
        var image = RoomRenderer.Render(scene.Meshes, camera, w, h,
            new RoomRenderOptions(CtRoomScene.Lasers(spec, c.State), clips, Shadows(spec)), settled ? 2 : 1);
        if (_bitmap is null || _bitmap.PixelSize.Width != w || _bitmap.PixelSize.Height != h)
        {
            _bitmap?.Dispose();
            _bitmap = new WriteableBitmap(new PixelSize(w, h), new Vector(96 * scaling, 96 * scaling), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        }
        using (var fb = _bitmap.Lock())
        {
            var row = new int[w];
            for (var y = 0; y < h; y++)
            {
                Buffer.BlockCopy(image.Pixels, y * w * 4, row, 0, w * 4);
                System.Runtime.InteropServices.Marshal.Copy(row, 0, fb.Address + y * fb.RowBytes, w);
            }
        }
        context.DrawImage(_bitmap, new Rect(0, 0, w, h), bounds);
        Overlays(context, c, camera, scene, w, h, bounds, caption, scaling);
    }

    private void Overlays(DrawingContext g, ScannerConsoleViewModel c, RoomCamera camera, CtRoomScene scene, int w, int h, Rect b, string caption, double scaling)
    {
        var spec = c.Spec;
        Point? Screen(Vector3 p) => RoomRenderer.ToScreen(camera, w, h, p) is { } s ? new Point(s.X / scaling, s.Y / scaling) : null;

        // The gantry's display: the landmark readout, on the panel above the bore when it faces the camera.
        if (Mode is ScannerRoomMode.Room or ScannerRoomMode.Bore
            && Vector3.Dot(scene.GantryDisplayNormal, camera.Eye - scene.GantryDisplayCentre) > 0
            && Screen(scene.GantryDisplayCentre) is { } d && Screen(scene.GantryDisplayCentre + new Vector3(0, 80, 0)) is { } up)
        {
            var size = Math.Clamp(Math.Abs(d.Y - up.Y) * 0.95, 7, 26);
            var text = Text(c.GantryDisplay.Trim(), size, DisplayText, mono: true);
            g.DrawText(text, new Point(d.X - text.Width / 2, d.Y - text.Height / 2));
        }
        if (Mode is ScannerRoomMode.Side or ScannerRoomMode.Top)
            AlignmentLines(g, c, Screen, b);
        Caption(g, caption, new Point(10, 8));
        if (Mode == ScannerRoomMode.Bore && !(CtTable.IsInGantry(spec, c.State.HeadMm) && c.Profile.At(c.FromVertexAt(0)).HalfWidthMm > 0))
            Caption(g, "The patient is not in the scan plane yet.", new Point(10, b.Height - 30));
        if (c.State.LasersOn && Mode is ScannerRoomMode.Room or ScannerRoomMode.Bore)
        {
            var y = b.Height - (Mode == ScannerRoomMode.Bore ? 56 : 30);
            var red = Text("■ external laser", 12, Red);
            var green = Text("■ scan plane", 12, Green);
            g.FillRectangle(LabelBack, new Rect(b.Width - red.Width - green.Width - 34, y - 3, red.Width + green.Width + 24, red.Height + 6), 4);
            g.DrawText(red, new Point(b.Width - red.Width - green.Width - 24, y));
            g.DrawText(green, new Point(b.Width - green.Width - 14, y));
        }
    }

    private static readonly Pen RedLine = new(new SolidColorBrush(Color.FromArgb(0xE6, 0xFF, 0x4D, 0x42)), 2);
    private static readonly Pen GreenLine = new(new SolidColorBrush(Color.FromArgb(0xE6, 0x46, 0xD3, 0x6A)), 2);

    /// <summary>
    /// The alignment lines of the side and top views, each labelled: the external laser and the scan plane (across the table), and the
    /// lateral laser at isocentre height (side) or the midline laser (top). With the lasers off, only the isocentre or midline, dashed.
    /// </summary>
    private void AlignmentLines(DrawingContext g, ScannerConsoleViewModel c, Func<Vector3, Point?> screen, Rect b)
    {
        var spec = c.Spec;
        var side = Mode == ScannerRoomMode.Side;
        var y0 = side ? (float)spec.IsocentreHeightMm : 1000f;
        if (screen(new Vector3(0, side ? y0 : 1000, -1100)) is not { } along
            || screen(new Vector3(0, y0, -(float)spec.ExternalLaserOffsetMm)) is not { } ext
            || screen(new Vector3(0, y0, 0)) is not { } plane
            || screen(new Vector3(0, y0, -(float)spec.GantryFrontMm)) is not { } front)
            return;
        var y = along.Y;
        if (!c.State.LasersOn)
        {
            g.DrawLine(Iso, new Point(0, y), new Point(b.Width, y));
            Caption(g, side ? "isocentre" : "midline", new Point(10, y - 22));
            return;
        }
        // Lateral (side) or midline (top) laser: from the gantry's front out over the table; dashed on through the gantry.
        g.DrawLine(RedLine, new Point(0, y), new Point(front.X, y));
        g.DrawLine(Iso, new Point(front.X, y), new Point(b.Width, y));
        LineLabel(g, side ? "lateral laser · isocentre height" : "midline laser", Red, new Point(10, y - 24), centred: false);
        g.DrawLine(RedLine, new Point(ext.X, 0), new Point(ext.X, b.Height));
        g.DrawLine(GreenLine, new Point(plane.X, 0), new Point(plane.X, b.Height));
        LineLabel(g, "external laser", Red, new Point(ext.X, 36), centred: true);
        LineLabel(g, "scan plane", Green, new Point(plane.X, 36), centred: true);
    }

    private static void LineLabel(DrawingContext g, string s, IBrush brush, Point at, bool centred)
    {
        var t = Text(s, 12, brush);
        var x = centred ? at.X - t.Width / 2 : at.X;
        g.FillRectangle(LabelBack, new Rect(x - 5, at.Y - 2, t.Width + 10, t.Height + 4), 4);
        g.DrawText(t, new Point(x, at.Y));
    }

    private static void Caption(DrawingContext g, string s, Point at)
    {
        var t = Text(s, 12, Label);
        g.FillRectangle(LabelBack, new Rect(at.X - 4, at.Y - 2, t.Width + 8, t.Height + 4), 4);
        g.DrawText(t, at);
    }

    private static FormattedText Text(string s, double size, IBrush brush, bool mono = false) =>
        new(s, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(mono ? "Consolas, Menlo, monospace" : "Inter"), size, brush);

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _settle.Stop();
        _bitmap?.Dispose();
        _bitmap = null;
    }
}
