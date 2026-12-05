using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Olympus.Simulation.Geometry.Scanner;
using Olympus_2.ViewModels.Scanner;

namespace Olympus_2.Controls;

/// <summary>
/// Draws the CT room for the scanner console (D258): the isometric room, the view down the bore, or the side and top alignment views,
/// with the gantry, table, patient outline and lasers. Pure drawing from the console's state; a scene with its own fixed palette (like
/// the image canvases), so it reads the same in both themes.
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

    private static readonly IBrush Background = new SolidColorBrush(Color.FromRgb(0x0C, 0x13, 0x17));
    private static readonly IBrush Floor = new SolidColorBrush(Color.FromRgb(0x14, 0x1D, 0x22));
    private static readonly IBrush GantryFront = new SolidColorBrush(Color.FromRgb(0x3D, 0x50, 0x5C));
    private static readonly IBrush GantrySide = new SolidColorBrush(Color.FromRgb(0x2C, 0x3C, 0x47));
    private static readonly IBrush GantryTop = new SolidColorBrush(Color.FromRgb(0x4A, 0x5F, 0x6B));
    private static readonly IBrush TableTop = new SolidColorBrush(Color.FromRgb(0x56, 0x70, 0x7E));
    private static readonly IBrush TableSide = new SolidColorBrush(Color.FromRgb(0x3B, 0x4D, 0x58));
    private static readonly IBrush Skin = new SolidColorBrush(Color.FromRgb(0xB5, 0x9A, 0x86));
    private static readonly IBrush SkinDark = new SolidColorBrush(Color.FromRgb(0x8E, 0x76, 0x66));
    private static readonly IBrush Label = new SolidColorBrush(Color.FromRgb(0x9F, 0xB3, 0xBD));
    private static readonly IBrush DisplayText = new SolidColorBrush(Color.FromRgb(0x7F, 0xE0, 0xEC));
    private static readonly Pen Edge = new(new SolidColorBrush(Color.FromRgb(0x5D, 0x6F, 0x78)), 1);
    private static readonly Pen RedLaser = new(new SolidColorBrush(Color.FromRgb(0xFF, 0x4D, 0x42)), 1.6);
    private static readonly Pen GreenLaser = new(new SolidColorBrush(Color.FromRgb(0x46, 0xD3, 0x6A)), 1.6);
    private static readonly Pen Iso = new(new SolidColorBrush(Color.FromRgb(0x7F, 0xE0, 0xEC)), 1) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) };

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

    private void OnConsoleChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => InvalidateVisual();

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Background, bounds);
        if (Console is not { } c || bounds.Width < 10 || bounds.Height < 10) return;
        switch (Mode)
        {
            case ScannerRoomMode.Bore: DrawBore(context, c, bounds); break;
            case ScannerRoomMode.Side: DrawSide(context, c, bounds); break;
            case ScannerRoomMode.Top: DrawTop(context, c, bounds); break;
            default: DrawRoom(context, c, bounds); break;
        }
    }

    // ------------------------------------------------------------------ isometric room

    private readonly struct IsoFrame(double scale, double cx, double cy)
    {
        // Seen from the foot of the table, above and to the left: the table comes toward the viewer (−x), the gantry's front faces them.
        public Point P(double x, double y, double z) => new(cx + (-x - y) * 0.866 * scale, cy + (-x + y) * 0.5 * scale - z * scale);
    }

    private static void Poly(DrawingContext g, IBrush? fill, Pen? pen, params Point[] pts)
    {
        var geo = new StreamGeometry();
        using (var s = geo.Open())
        {
            s.BeginFigure(pts[0], fill is not null);
            for (var i = 1; i < pts.Length; i++) s.LineTo(pts[i]);
            s.EndFigure(true);
        }
        g.DrawGeometry(fill, pen, geo);
    }

    private static void Box(DrawingContext g, IsoFrame f, double x0, double x1, double y0, double y1, double z0, double z1, IBrush top, IBrush side)
    {
        Poly(g, side, Edge, f.P(x0, y1, z0), f.P(x1, y1, z0), f.P(x1, y1, z1), f.P(x0, y1, z1));
        Poly(g, side, Edge, f.P(x0, y0, z0), f.P(x0, y1, z0), f.P(x0, y1, z1), f.P(x0, y0, z1));
        Poly(g, top, Edge, f.P(x0, y1, z1), f.P(x1, y1, z1), f.P(x1, y0, z1), f.P(x0, y0, z1));
    }

    private static void DrawRoom(DrawingContext g, ScannerConsoleViewModel c, Rect b)
    {
        var spec = c.Spec;
        var iso = spec.IsocentreHeightMm;
        // The scene spans room z −2400…1600, across ±900 and up to the gantry top: fit it, centred.
        var scale = Math.Min(b.Width / 5100, b.Height / 4900);
        var f = new IsoFrame(scale, b.Width / 2 - 400 * 0.866 * scale, b.Height / 2 + 750 * scale);
        // Room x runs along the table (+ into the gantry) and y across it, so x here is the room's z.
        for (var x = -2400; x <= 1600; x += 400) g.DrawLine(new Pen(Floor, 1), f.P(x, -900, 0), f.P(x, 900, 0));
        Poly(g, Floor, null, f.P(-2400, -900, 0), f.P(1600, -900, 0), f.P(1600, 900, 0), f.P(-2400, 900, 0));
        const double half = 350, r = 900;
        var bore = spec.BoreRadiusMm;
        // Gantry back face and tunnel.
        Poly(g, GantrySide, Edge, f.P(half, -r, 0), f.P(half, r, 0), f.P(half, r, iso + r), f.P(half, -r, iso + r));
        g.DrawGeometry(Background, Edge, Ring(f, half, bore, iso));
        var s = c.State;
        // Pedestal and table top.
        Box(g, f, -1900, -900, -180, 180, 0, s.HeightMm - 60, TableSide, TableSide);
        Box(g, f, s.HeadMm - 2050, s.HeadMm + 50, -260, 260, s.HeightMm - 60, s.HeightMm, TableTop, TableSide);
        // Patient: cross-section arcs along the body.
        var p = c.Profile;
        for (var d = 0.0; d <= p.HeightMm; d += 25)
        {
            var (w, t) = p.At(d);
            if (w <= 0) continue;
            var x = c.ZOf(d);
            var geo = new StreamGeometry();
            using (var sg = geo.Open())
            {
                for (var k = 0; k <= 12; k++)
                {
                    var a = Math.PI * k / 12;
                    var pt = f.P(x, Math.Cos(a) * w, s.HeightMm + t + Math.Sin(a) * t);
                    if (k == 0) sg.BeginFigure(pt, false); else sg.LineTo(pt);
                }
                sg.EndFigure(false);
            }
            g.DrawGeometry(null, new Pen(Skin, 1.2), geo);
        }
        if (s.LasersOn)
        {
            foreach (var (z, pen) in new[] { (-spec.ExternalLaserOffsetMm, RedLaser), (0.0, GreenLaser) })
            {
                var d = c.FromVertexAt(z);
                var (w, t) = p.At(d);
                if (w > 0)
                {
                    var geo = new StreamGeometry();
                    using (var sg = geo.Open())
                    {
                        for (var k = 0; k <= 20; k++)
                        {
                            var a = Math.PI * k / 20;
                            var pt = f.P(z, Math.Cos(a) * w * 1.02, s.HeightMm + t + Math.Sin(a) * t * 1.02);
                            if (k == 0) sg.BeginFigure(pt, false); else sg.LineTo(pt);
                        }
                        sg.EndFigure(false);
                    }
                    g.DrawGeometry(null, pen, geo);
                }
                g.DrawLine(new Pen(pen.Brush, 0.8), f.P(z, -260, s.HeightMm + 1), f.P(z, 260, s.HeightMm + 1));
            }
        }
        // Gantry front with its opening, then sides and top.
        var front = new StreamGeometry();
        using (var sg = front.Open())
        {
            sg.SetFillRule(FillRule.EvenOdd);
            sg.BeginFigure(f.P(-half, -r, 0), true);
            sg.LineTo(f.P(-half, r, 0)); sg.LineTo(f.P(-half, r, iso + r)); sg.LineTo(f.P(-half, -r, iso + r));
            sg.EndFigure(true);
            for (var k = 0; k <= 48; k++)
            {
                var a = 2 * Math.PI * k / 48;
                var pt = f.P(-half, Math.Cos(a) * bore, iso + Math.Sin(a) * bore);
                if (k == 0) sg.BeginFigure(pt, true); else sg.LineTo(pt);
            }
            sg.EndFigure(true);
        }
        g.DrawGeometry(new SolidColorBrush(Color.FromArgb(0xEE, 0x3D, 0x50, 0x5C)), Edge, front);
        Poly(g, GantrySide, Edge, f.P(-half, r, 0), f.P(half, r, 0), f.P(half, r, iso + r), f.P(-half, r, iso + r));
        Poly(g, GantryTop, Edge, f.P(-half, -r, iso + r), f.P(half, -r, iso + r), f.P(half, r, iso + r), f.P(-half, r, iso + r));
        // The gantry's own display: the landmark readout.
        var disp = f.P(-half, -560, iso + 560);
        g.FillRectangle(Brushes.Black, new Rect(disp.X - 4, disp.Y - 16, 70, 22));
        g.DrawText(Text(c.GantryDisplay, 13, DisplayText), new Point(disp.X, disp.Y - 14));
        g.DrawText(Text("external laser", 11, Label), f.P(-spec.ExternalLaserOffsetMm, -420, iso + 430));
        g.DrawText(Text("scan plane", 11, Label), f.P(0, 430, iso + 400));
    }

    private static StreamGeometry Ring(IsoFrame f, double x, double radius, double centre)
    {
        var geo = new StreamGeometry();
        using var sg = geo.Open();
        for (var k = 0; k <= 48; k++)
        {
            var a = 2 * Math.PI * k / 48;
            var pt = f.P(x, Math.Cos(a) * radius, centre + Math.Sin(a) * radius);
            if (k == 0) sg.BeginFigure(pt, true); else sg.LineTo(pt);
        }
        sg.EndFigure(true);
        return geo;
    }

    // ------------------------------------------------------------------ down the bore

    private static void DrawBore(DrawingContext g, ScannerConsoleViewModel c, Rect b)
    {
        var spec = c.Spec;
        var s = Math.Min(b.Width, b.Height) / (spec.BoreRadiusMm * 2.6);
        var cx = b.Width / 2; var cy = b.Height / 2;
        g.DrawEllipse(Brushes.Transparent, new Pen(Edge.Brush, 3), new Point(cx, cy), spec.BoreRadiusMm * s, spec.BoreRadiusMm * s);
        var tableY = cy - (c.State.HeightMm - spec.IsocentreHeightMm) * s;
        g.FillRectangle(TableSide, new Rect(cx - 260 * s, tableY, 520 * s, 50 * s));
        var inside = CtTable.IsInGantry(spec, c.State.HeadMm);
        var (w, t) = c.Profile.At(c.FromVertexAt(0));
        if (inside && w > 0)
            g.DrawEllipse(Skin, null, new Point(cx, tableY - t * s), w * s, t * s);
        if (c.State.LasersOn)
        {
            g.DrawLine(GreenLaser, new Point(cx, cy - spec.BoreRadiusMm * s), new Point(cx, cy + spec.BoreRadiusMm * s));
            g.DrawLine(GreenLaser, new Point(cx - spec.BoreRadiusMm * s, cy), new Point(cx + spec.BoreRadiusMm * s, cy));
        }
        g.DrawEllipse(null, Iso, new Point(cx, cy), 4, 4);
        g.DrawText(Text("Down the bore, at the scan plane", 12, Label), new Point(12, 10));
        if (!(inside && w > 0)) g.DrawText(Text("The patient is not in the scan plane yet.", 12, Label), new Point(12, b.Height - 26));
    }

    // ------------------------------------------------------------------ side and top alignment views

    private static void DrawSide(DrawingContext g, ScannerConsoleViewModel c, Rect b) => DrawFlat(g, c, b, side: true);

    private static void DrawTop(DrawingContext g, ScannerConsoleViewModel c, Rect b) => DrawFlat(g, c, b, side: false);

    private static void DrawFlat(DrawingContext g, ScannerConsoleViewModel c, Rect b, bool side)
    {
        var spec = c.Spec;
        var st = c.State;
        // Room z from −2300 to +1000 across the width; heights (side) or the table's width (top) up the view.
        var s = Math.Min(b.Width / 3300, b.Height / (side ? 1500 : 1100));
        double X(double z) => (z + 2300) * s;
        double Y(double v) => side ? b.Height - 60 - v * s : b.Height / 2 - v * s;
        // Gantry.
        if (side)
        {
            g.FillRectangle(GantryFront, new Rect(X(-350), Y(spec.IsocentreHeightMm + 900), 700 * s, 900 * s - spec.BoreRadiusMm * s));
            g.FillRectangle(GantryFront, new Rect(X(-350), Y(spec.IsocentreHeightMm - spec.BoreRadiusMm), 700 * s, (spec.IsocentreHeightMm - spec.BoreRadiusMm) * s));
            g.DrawLine(Iso, new Point(0, Y(spec.IsocentreHeightMm)), new Point(b.Width, Y(spec.IsocentreHeightMm)));
            g.FillRectangle(TableTop, new Rect(X(st.HeadMm - 2050), Y(st.HeightMm), 2100 * s, 40 * s));
        }
        else
        {
            g.FillRectangle(GantryFront, new Rect(X(-350), Y(900), 700 * s, 1800 * s));
            g.FillRectangle(Background, new Rect(X(-350), Y(spec.BoreRadiusMm), 700 * s, spec.BoreRadiusMm * 2 * s));
            g.FillRectangle(TableTop, new Rect(X(st.HeadMm - 2050), Y(260), 2100 * s, 520 * s));
        }
        // Patient outline: thickness above the table (side) or width (top).
        var p = c.Profile;
        var upper = new List<Point>();
        var lower = new List<Point>();
        for (var d = 0.0; d <= p.HeightMm; d += 20)
        {
            var (w, t) = p.At(d);
            var z = c.ZOf(d);
            if (side) { upper.Add(new Point(X(z), Y(st.HeightMm + 2 * t))); lower.Add(new Point(X(z), Y(st.HeightMm))); }
            else { upper.Add(new Point(X(z), Y(w))); lower.Add(new Point(X(z), Y(-w))); }
        }
        lower.Reverse();
        upper.AddRange(lower);
        Poly(g, Skin, new Pen(SkinDark, 1), upper.ToArray());
        if (st.LasersOn)
        {
            g.DrawLine(RedLaser, new Point(X(-spec.ExternalLaserOffsetMm), 0), new Point(X(-spec.ExternalLaserOffsetMm), b.Height));
            g.DrawLine(GreenLaser, new Point(X(0), 0), new Point(X(0), b.Height));
            if (!side) g.DrawLine(new Pen(RedLaser.Brush, 1), new Point(0, Y(0)), new Point(b.Width, Y(0)));
        }
        g.DrawText(Text(side ? "Side view (sagittal alignment)" : "Top view (coronal alignment)", 12, Label), new Point(12, 10));
    }

    private static FormattedText Text(string s, double size, IBrush brush) =>
        new(s, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Inter"), size, brush);
}
