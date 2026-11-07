using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.Models;

/// <summary>
/// A placed symbol, text box or image on the floorplan. Annotations only: items do not take part in
/// the shielding calculation. Position is the centre in metres; Width/Height are the unrotated size
/// in metres; Rotation is clockwise in degrees.
/// </summary>
public partial class FloorplanItem : ObservableObject
{
    [ObservableProperty] private string _id = Guid.NewGuid().ToString("N");

    /// <summary>A <see cref="FloorplanSymbols"/> kind, e.g. "Door", "Text", "Image".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsText), nameof(IsImage), nameof(IsSymbol), nameof(DisplayName), nameof(CanMirror))]
    private string _kind = FloorplanSymbols.Desk;

    [ObservableProperty] private double _x;
    [ObservableProperty] private double _y;
    [ObservableProperty] private double _width = 1;
    [ObservableProperty] private double _height = 1;

    /// <summary>Clockwise rotation in degrees (0–360).</summary>
    [ObservableProperty] private double _rotation;

    /// <summary>Mirror left-right (e.g. which side a door is hinged on).</summary>
    [ObservableProperty] private bool _mirrored;

    /// <summary>Optional caption drawn under a symbol.</summary>
    [ObservableProperty] private string? _label;

    /// <summary>Line / text colour (hex); null = drawing default.</summary>
    [ObservableProperty] private string? _color;

    // ---- text boxes
    [ObservableProperty] private string? _text;

    /// <summary>Text height in metres, so text scales with the drawing (0.25 m reads well at room scale).</summary>
    [ObservableProperty] private double _fontSize = 0.25;

    [ObservableProperty] private bool _bold;

    /// <summary>Draw a frame and background behind the text.</summary>
    [ObservableProperty] private bool _boxed;

    // ---- images
    /// <summary>Portable asset path of an inserted image.</summary>
    [ObservableProperty] private string? _imagePath;

    [ObservableProperty] private double _opacity = 1;

    /// <summary>
    /// When true, a text box's height follows its content (wrapped at its width). Off while a saved
    /// floorplan is being loaded so stored positions are not disturbed; switched on by the editor.
    /// </summary>
    [JsonIgnore] public bool AutoFit { get; set; }

    /// <summary>Padding around text, as a fraction of the text height.</summary>
    public const double TextPadding = 0.3;

    partial void OnTextChanged(string? value) => FitText();
    partial void OnFontSizeChanged(double value) => FitText();
    partial void OnBoldChanged(bool value) => FitText();
    partial void OnWidthChanged(double value) => FitText();

    /// <summary>Sets a text box's height to fit its text, keeping its top edge in place.</summary>
    public void FitText()
    {
        if (!AutoFit || !IsText || FontSize <= 0 || Width <= 0) return;

        // Lay out at 100 px per metre; the result scales linearly with zoom.
        const double pxPerMetre = 100;
        var pad = TextPadding * FontSize;
        var t = new FormattedText(string.IsNullOrEmpty(Text) ? "Text" : Text!, CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, Bold ? FontWeight.SemiBold : FontWeight.Normal),
            FontSize * pxPerMetre, Brushes.Black)
        {
            MaxTextWidth = Math.Max(1, (Width - 2 * pad) * pxPerMetre)
        };
        // A little slack so the last line never touches the frame at small zooms.
        var needed = Math.Round(t.Height / pxPerMetre + 2 * pad + 0.1 * FontSize, 3);
        var dh = needed - Height;
        if (Math.Abs(dh) < 1e-3) return;

        // Grow/shrink downwards in the box's own frame.
        var a = Rotation * Math.PI / 180;
        X = Math.Round(X - Math.Sin(a) * dh / 2, 3);
        Y = Math.Round(Y + Math.Cos(a) * dh / 2, 3);
        Height = needed;
    }

    [JsonIgnore] public bool IsText => Kind == FloorplanSymbols.Text;
    [JsonIgnore] public bool IsImage => Kind == FloorplanSymbols.Image;
    [JsonIgnore] public bool IsSymbol => !IsText && !IsImage;
    [JsonIgnore] public bool CanMirror => IsSymbol;
    [JsonIgnore] public string DisplayName => FloorplanSymbols.Get(Kind)?.Name ?? Kind;
    [JsonIgnore] public Point Center => new(X, Y);

    /// <summary>World point → item-local coordinates (origin at the centre, unrotated, unmirrored).</summary>
    public Point ToLocal(Point world)
    {
        var a = -Rotation * Math.PI / 180;
        double dx = world.X - X, dy = world.Y - Y;
        var lx = dx * Math.Cos(a) - dy * Math.Sin(a);
        var ly = dx * Math.Sin(a) + dy * Math.Cos(a);
        return new Point(Mirrored ? -lx : lx, ly);
    }

    /// <summary>Item-local point → world.</summary>
    public Point ToWorld(Point local)
    {
        var a = Rotation * Math.PI / 180;
        var lx = Mirrored ? -local.X : local.X;
        return new Point(X + lx * Math.Cos(a) - local.Y * Math.Sin(a), Y + lx * Math.Sin(a) + local.Y * Math.Cos(a));
    }

    public bool Contains(Point world, double tolerance = 0)
    {
        var l = ToLocal(world);
        return Math.Abs(l.X) <= Width / 2 + tolerance && Math.Abs(l.Y) <= Height / 2 + tolerance;
    }

    /// <summary>World-space corners (for bounds and snapping).</summary>
    public Point[] Corners() => new[]
    {
        ToWorld(new Point(-Width / 2, -Height / 2)), ToWorld(new Point(Width / 2, -Height / 2)),
        ToWorld(new Point(Width / 2, Height / 2)), ToWorld(new Point(-Width / 2, Height / 2))
    };

    [JsonIgnore]
    public Rect Bounds
    {
        get
        {
            var c = Corners();
            double x0 = c.Min(p => p.X), y0 = c.Min(p => p.Y), x1 = c.Max(p => p.X), y1 = c.Max(p => p.Y);
            return new Rect(x0, y0, x1 - x0, y1 - y0);
        }
    }

    public FloorplanItem Clone() => new()
    {
        Kind = Kind, X = X, Y = Y, Width = Width, Height = Height, Rotation = Rotation, Mirrored = Mirrored,
        Label = Label, Color = Color, Text = Text, FontSize = FontSize, Bold = Bold, Boxed = Boxed,
        ImagePath = ImagePath, Opacity = Opacity, AutoFit = AutoFit
    };
}

/// <summary>Catalogue of insertable floorplan symbols with typical real-world sizes (metres).</summary>
public static class FloorplanSymbols
{
    public const string Door = "Door";
    public const string DoubleDoor = "DoubleDoor";
    public const string SlidingDoor = "SlidingDoor";
    public const string Window = "Window";
    public const string WallBucky = "WallBucky";
    public const string XrayTable = "XrayTable";
    public const string XrayTube = "XrayTube";
    public const string CtGantry = "CtGantry";
    public const string CtCouch = "CtCouch";
    public const string RfTable = "RfTable";
    public const string MobileCArm = "MobileCArm";
    public const string MiniCArm = "MiniCArm";
    public const string FixedCArm = "FixedCArm";
    public const string RollingShield = "RollingShield";
    public const string CeilingShield = "CeilingShield";
    public const string SpectCamera = "SpectCamera";
    public const string PetCtGantry = "PetCtGantry";
    public const string ImagingTable = "ImagingTable";
    public const string UptakeChair = "UptakeChair";
    public const string DoseCalibrator = "DoseCalibrator";
    public const string LBlock = "LBlock";
    public const string FumeHood = "FumeHood";
    public const string ShieldedWaste = "ShieldedWaste";
    public const string SourceSafe = "SourceSafe";
    public const string Monitor = "Monitor";
    public const string Desk = "Desk";
    public const string Cabinet = "Cabinet";
    public const string Keyboard = "Keyboard";
    public const string Chair = "Chair";
    public const string Person = "Person";
    public const string Text = "Text";
    public const string Image = "Image";

    /// <param name="Kind">Stored identifier.</param>
    /// <param name="Name">Menu / panel name.</param>
    /// <param name="Group">Menu section.</param>
    /// <param name="Width">Default width (m).</param>
    /// <param name="Height">Default depth (m).</param>
    /// <param name="Icon">Lucide icon name for the menu.</param>
    /// <param name="SourceKind">When set, the symbol offers "Use as source location" with this
    /// <see cref="FloorplanSourceKinds"/> value.</param>
    public sealed record Symbol(string Kind, string Name, string Group, double Width, double Height, string Icon,
        string? SourceKind = null);

    public static readonly IReadOnlyList<Symbol> All = new Symbol[]
    {
        new(Door, "Door", "Architecture", 0.9, 0.9, "DoorOpen"),
        new(DoubleDoor, "Double door", "Architecture", 1.6, 0.8, "DoorOpen"),
        new(SlidingDoor, "Sliding door", "Architecture", 1.0, 0.12, "DoorClosed"),
        new(Window, "Window", "Architecture", 1.2, 0.15, "AppWindow"),
        new(XrayTable, "X-ray table", "X-ray", 2.2, 0.8, "Bed"),
        new(XrayTube, "X-ray tube", "X-ray", 0.7, 0.45, "Radiation", FloorplanSourceKinds.XrayTube),
        new(WallBucky, "Wall bucky", "X-ray", 0.75, 0.45, "PanelTop"),
        new(CtGantry, "CT gantry", "CT", 2.1, 0.95, "ScanLine", FloorplanSourceKinds.CtIsocentre),
        new(CtCouch, "CT couch", "CT", 2.6, 0.6, "BedSingle"),
        new(RfTable, "R&F table", "Fluoroscopy", 2.4, 0.95, "BedSingle"),
        new(MobileCArm, "Mobile C-arm", "Fluoroscopy", 1.9, 0.85, "Orbit"),
        new(MiniCArm, "Mini C-arm", "Fluoroscopy", 1.0, 0.6, "Orbit"),
        new(FixedCArm, "Fixed C-arm", "Fluoroscopy", 1.2, 1.2, "Orbit"),
        new(RollingShield, "Rolling lead shield", "Fluoroscopy", 0.9, 0.25, "ShieldHalf"),
        new(CeilingShield, "Ceiling shield", "Fluoroscopy", 0.6, 0.08, "ShieldHalf"),
        new(SpectCamera, "SPECT gamma camera", "Nuclear medicine", 2.2, 1.6, "Donut", FloorplanSourceKinds.NmSourceLocation),
        new(PetCtGantry, "PET/CT gantry", "Nuclear medicine", 2.3, 1.9, "Donut", FloorplanSourceKinds.NmSourceLocation),
        new(ImagingTable, "Imaging table", "Nuclear medicine", 2.4, 0.55, "BedSingle", FloorplanSourceKinds.NmSourceLocation),
        new(UptakeChair, "Uptake chair", "Nuclear medicine", 0.85, 1.0, "Armchair", FloorplanSourceKinds.NmSourceLocation),
        new(DoseCalibrator, "Dose calibrator", "Nuclear medicine", 0.45, 0.45, "Cylinder", FloorplanSourceKinds.NmSourceLocation),
        new(LBlock, "L-block", "Nuclear medicine", 0.6, 0.45, "RectangleHorizontal"),
        new(FumeHood, "Fume hood / hot cell", "Nuclear medicine", 1.2, 0.8, "FlaskConical"),
        new(ShieldedWaste, "Shielded waste", "Nuclear medicine", 0.5, 0.5, "Cylinder"),
        new(SourceSafe, "Source safe", "Nuclear medicine", 0.6, 0.5, "Vault"),
        new(Monitor, "Monitor", "Furniture & IT", 0.6, 0.22, "Monitor"),
        new(Keyboard, "Keyboard", "Furniture & IT", 0.45, 0.16, "Keyboard"),
        new(Desk, "Desk", "Furniture & IT", 1.5, 0.75, "Table2"),
        new(Cabinet, "Cabinet", "Furniture & IT", 0.9, 0.5, "Archive"),
        new(Chair, "Chair", "Furniture & IT", 0.5, 0.5, "Armchair"),
        new(Person, "Person", "People", 0.55, 0.32, "User"),
        new(Text, "Text box", "Annotation", 2.0, 0.5, "Type"),
        new(Image, "Image", "Annotation", 2.0, 1.5, "Image"),
    };

    public static Symbol? Get(string? kind) => All.FirstOrDefault(s => s.Kind == kind);
}
