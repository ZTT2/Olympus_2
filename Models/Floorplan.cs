using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.Models;

/// <summary>
/// 2D floorplan for a shielding design. All coordinates are in metres (x to the right, y down).
/// Stored as JSON in ShieldingDesigns.FloorplanData.
/// </summary>
public partial class FloorplanModel : ObservableObject
{
    public ObservableCollection<FloorplanWall> Walls { get; set; } = new();
    public ObservableCollection<FloorplanZone> Zones { get; set; } = new();

    /// <summary>Symbols (doors, equipment, furniture, people), text boxes and images. Annotation only.</summary>
    public ObservableCollection<FloorplanItem> Items { get; set; } = new();
    private FloorplanSource? _source;

    public FloorplanSource? Source
    {
        get => _source;
        set
        {
            if (ReferenceEquals(_source, value)) return;
            _source = value;
            OnPropertyChanged();
            SourceChanged?.Invoke();
        }
    }

    /// <summary>Raised when the source is placed, replaced or removed.</summary>
    public event Action? SourceChanged;

    /// <summary>Snap increment in metres.</summary>
    [ObservableProperty] private double _gridSize = 0.25;

    /// <summary>Opacity of the grid lines (0.05–1).</summary>
    [ObservableProperty] private double _gridOpacity = 1;

    /// <summary>
    /// Distance beyond the barrier to the occupied point. NCRP Report No. 147 assumes a person
    /// is no closer than 0.3 m to a wall, so d = (source-to-barrier distance) + 0.3 m.
    /// </summary>
    [ObservableProperty] private double _occupiedPointOffset = 0.3;

    /// <summary>Optional traced-over drawing (portable asset path) and its real-world width.</summary>
    [ObservableProperty] private string? _underlayPath;
    [ObservableProperty] private double _underlayWidth = 20;
    [ObservableProperty] private double _underlayOpacity = 0.45;

    [JsonIgnore]
    public bool IsEmpty => Walls.Count == 0 && Zones.Count == 0 && Items.Count == 0 && Source is null;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static FloorplanModel FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new FloorplanModel();
        try
        {
            return JsonSerializer.Deserialize<FloorplanModel>(json, Json) ?? new FloorplanModel();
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not read floorplan data: {e.Message}");
            return new FloorplanModel();
        }
    }

    // ------------------------------------------------------------ geometry

    /// <summary>Calculated source-to-occupied-point distance for a wall, in metres (null without a source).</summary>
    public double? DistanceFor(FloorplanWall wall)
    {
        if (Source is null) return null;
        var p = new Point(Source.X, Source.Y);
        return Geometry2D.DistanceToSegment(p, wall.Start, wall.End) + OccupiedPointOffset;
    }

    /// <summary>
    /// The zone on the far side of the wall from the source: either the one the user chose, or
    /// the zone containing a point just beyond the wall along the source-to-wall direction.
    /// </summary>
    public FloorplanZone? AdjacentZoneFor(FloorplanWall wall)
    {
        if (!string.IsNullOrEmpty(wall.AdjacentZoneId))
            return Zones.FirstOrDefault(z => z.Id == wall.AdjacentZoneId);

        if (Source is null)
            return null;

        var s = new Point(Source.X, Source.Y);
        var c = Geometry2D.ClosestPointOnSegment(s, wall.Start, wall.End);
        double dx = c.X - s.X, dy = c.Y - s.Y;
        var len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1e-6)
        {
            // Source sits on the wall: use the wall normal instead.
            dx = -(wall.Y2 - wall.Y1);
            dy = wall.X2 - wall.X1;
            len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-6) return null;
        }

        var step = Math.Max(OccupiedPointOffset, 0.05);
        var probe = new Point(c.X + dx / len * step, c.Y + dy / len * step);
        return Zones.LastOrDefault(z => z.Contains(probe));
    }
}

/// <summary>
/// Raises <see cref="Changed"/> whenever anything in a floorplan changes: walls/zones added or
/// removed, any property of any element edited, or the source moved/replaced.
/// </summary>
public sealed class FloorplanChangeTracker : IDisposable
{
    private readonly FloorplanModel _model;
    private FloorplanSource? _trackedSource;

    public FloorplanChangeTracker(FloorplanModel model)
    {
        _model = model;
        _model.Walls.CollectionChanged += OnCollectionChanged;
        _model.Zones.CollectionChanged += OnCollectionChanged;
        _model.Items.CollectionChanged += OnCollectionChanged;
        _model.SourceChanged += OnSourceChanged;
        _model.PropertyChanged += OnModelPropertyChanged;
        foreach (var w in _model.Walls) w.PropertyChanged += OnItemChanged;
        foreach (var z in _model.Zones) z.PropertyChanged += OnItemChanged;
        foreach (var i in _model.Items) i.PropertyChanged += OnItemChanged;
        TrackSource();
    }

    public event Action? Changed;

    public void Dispose()
    {
        _model.Walls.CollectionChanged -= OnCollectionChanged;
        _model.Zones.CollectionChanged -= OnCollectionChanged;
        _model.Items.CollectionChanged -= OnCollectionChanged;
        _model.SourceChanged -= OnSourceChanged;
        _model.PropertyChanged -= OnModelPropertyChanged;
        foreach (var w in _model.Walls) w.PropertyChanged -= OnItemChanged;
        foreach (var z in _model.Zones) z.PropertyChanged -= OnItemChanged;
        foreach (var i in _model.Items) i.PropertyChanged -= OnItemChanged;
        if (_trackedSource is not null) _trackedSource.PropertyChanged -= OnItemChanged;
    }

    private void OnCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (var o in e.OldItems.OfType<System.ComponentModel.INotifyPropertyChanged>())
                o.PropertyChanged -= OnItemChanged;
        if (e.NewItems is not null)
            foreach (var o in e.NewItems.OfType<System.ComponentModel.INotifyPropertyChanged>())
                o.PropertyChanged += OnItemChanged;
        Changed?.Invoke();
    }

    private void OnSourceChanged()
    {
        TrackSource();
        Changed?.Invoke();
    }

    private void TrackSource()
    {
        if (_trackedSource is not null) _trackedSource.PropertyChanged -= OnItemChanged;
        _trackedSource = _model.Source;
        if (_trackedSource is not null) _trackedSource.PropertyChanged += OnItemChanged;
    }

    private void OnItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Changed?.Invoke();

    // Source replacement is reported through SourceChanged; everything else (grid, offset, underlay) here.
    private void OnModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(FloorplanModel.Source))
            Changed?.Invoke();
    }
}

/// <summary>The kinds of barrier a floorplan wall can be drawn as.</summary>
public static class WallKinds
{
    public const string Wall = "Wall";
    public const string Door = "Door";
    public const string Window = "Window";

    public static readonly string[] All = { Wall, Door, Window };

    /// <summary>Unknown or missing values (older designs) are walls.</summary>
    public static string Normalize(string? kind) =>
        All.FirstOrDefault(k => string.Equals(k, kind, StringComparison.OrdinalIgnoreCase)) ?? Wall;

    /// <summary>Default name for a new barrier of this kind, numbered after the existing ones of the same kind.</summary>
    public static string DefaultName(string kind, System.Collections.Generic.IEnumerable<FloorplanWall> existing)
    {
        var label = kind == Wall ? "Barrier" : kind;
        return $"{label} {existing.Count(w => Normalize(w.Kind) == kind) + 1}";
    }
}

public partial class FloorplanWall : ObservableObject
{
    [ObservableProperty] private string _id = Guid.NewGuid().ToString("N");
    [ObservableProperty] private double _x1;
    [ObservableProperty] private double _y1;
    [ObservableProperty] private double _x2;
    [ObservableProperty] private double _y2;
    [ObservableProperty] private string? _name;

    /// <summary>
    /// What the barrier is drawn as: <see cref="WallKinds.Wall"/>, <see cref="WallKinds.Door"/> or
    /// <see cref="WallKinds.Window"/>. Doors and windows are calculated exactly like walls; they are only
    /// drawn thinner (a window hollow) so they stand out.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpening))]
    private string _kind = WallKinds.Wall;

    [JsonIgnore] public bool IsOpening => Kind is WallKinds.Door or WallKinds.Window;

    partial void OnKindChanged(string value)
    {
        var normal = WallKinds.Normalize(value);
        if (normal != value) Kind = normal;
    }

    [ObservableProperty] private string? _barrierType = "Secondary";
    [ObservableProperty] private string? _material = "Lead";
    [ObservableProperty] private string? _thickness;
    /// <summary>Use factor U (0–1); only used for primary barriers.</summary>
    [ObservableProperty] private double _useFactor = 1;

    /// <summary>Preshielding option for primary barriers (see ShieldingConstantsService).</summary>
    [ObservableProperty] private string? _preshielding = "None";

    /// <summary>Custom x_pre in mm of the wall material.</summary>
    [ObservableProperty] private double _preshieldingCustom;

    /// <summary>K_sec¹ component for secondary barriers (NCRP 147 Table 4.7; see NcrpTable47.Components).</summary>
    [ObservableProperty] private string? _secondaryKerma = Olympus_2.Data.NcrpTable47.DefaultComponent;

    /// <summary>Zone on the other side of the wall; null = detect automatically.</summary>
    [ObservableProperty] private string? _adjacentZoneId;

    [ObservableProperty] private string? _notes;

    /// <summary>Display colour (hex, e.g. "#E5484D"); null = default by barrier type.</summary>
    [ObservableProperty] private string? _color;

    /// <summary>
    /// Where the name label sits, as an offset in metres from the wall's midpoint (so it follows the
    /// wall when the wall moves). Null = automatic, just beside the wall.
    /// </summary>
    [ObservableProperty] private double? _labelOffsetX;
    [ObservableProperty] private double? _labelOffsetY;

    /// <summary>Label rotation in degrees, clockwise (0 = horizontal).</summary>
    [ObservableProperty] private double _labelRotation;

    [JsonIgnore] public bool HasCustomLabelPosition => LabelOffsetX is not null && LabelOffsetY is not null;

    [JsonIgnore] public Point Midpoint => new((X1 + X2) / 2, (Y1 + Y2) / 2);

    /// <summary>The wall's direction as a readable text angle in degrees (−90 &lt; a ≤ 90).</summary>
    [JsonIgnore]
    public double AlongWallAngle
    {
        get
        {
            var a = Math.Atan2(Y2 - Y1, X2 - X1) * 180 / Math.PI;
            if (a > 90) a -= 180;
            if (a <= -90) a += 180;
            return Math.Round(a, 1);
        }
    }

    /// <summary>Puts the label back beside the wall, horizontal.</summary>
    public void ResetLabel()
    {
        LabelOffsetX = null;
        LabelOffsetY = null;
        LabelRotation = 0;
    }

    [JsonIgnore] public Point Start => new(X1, Y1);
    [JsonIgnore] public Point End => new(X2, Y2);
    [JsonIgnore] public double Length => Geometry2D.Distance(Start, End);
}

public partial class FloorplanZone : ObservableObject
{
    [ObservableProperty] private string _id = Guid.NewGuid().ToString("N");
    [ObservableProperty] private double _x;
    [ObservableProperty] private double _y;
    [ObservableProperty] private double _width;
    [ObservableProperty] private double _height;
    [ObservableProperty] private string? _name;
    [ObservableProperty] private string? _description;

    /// <summary>Display colour (hex, e.g. "#3E63DD"); null = default grey.</summary>
    [ObservableProperty] private string? _color;

    /// <summary>Occupancy factor T (0–1).</summary>
    [ObservableProperty] private double _occupancy = 1;

    /// <summary>Controlled areas use P = 0.1 mGy/wk, uncontrolled areas P = 0.02 mGy/wk (NCRP 147).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DesignGoal), nameof(AreaType))]
    private bool _controlled;

    [JsonIgnore] public double DesignGoal => Controlled ? 0.1 : 0.02;

    [JsonIgnore]
    public string AreaType
    {
        get => Controlled ? "Controlled" : "Uncontrolled";
        set => Controlled = value == "Controlled";
    }

    [JsonIgnore] public Rect Bounds => new(X, Y, Width, Height);

    public bool Contains(Point p) => Bounds.Contains(p);
}

public partial class FloorplanSource : ObservableObject
{
    [ObservableProperty] private double _x;
    [ObservableProperty] private double _y;
    [ObservableProperty] private string? _label = "X-ray tube";
    /// <summary>Patients per week (0 = not set).</summary>
    [ObservableProperty] private double _patientsPerWeek;

    /// <summary>mA·min per patient (0 = not set).</summary>
    [ObservableProperty] private double _workloadPerPatient;
}

public static class Geometry2D
{
    public static double Distance(Point a, Point b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    public static Point ClosestPointOnSegment(Point p, Point a, Point b)
    {
        var abx = b.X - a.X;
        var aby = b.Y - a.Y;
        var len2 = abx * abx + aby * aby;
        if (len2 < 1e-12) return a;
        var t = ((p.X - a.X) * abx + (p.Y - a.Y) * aby) / len2;
        t = Math.Clamp(t, 0, 1);
        return new Point(a.X + t * abx, a.Y + t * aby);
    }

    public static double DistanceToSegment(Point p, Point a, Point b) =>
        Distance(p, ClosestPointOnSegment(p, a, b));
}
