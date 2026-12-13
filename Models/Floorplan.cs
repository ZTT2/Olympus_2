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

    /// <summary>
    /// Radiation source positions (x-ray tube, CT isocentre, nuclear medicine source locations). Every
    /// barrier combines all of them unless the wall singles some out (<see cref="FloorplanWall.SourceIds"/>).
    /// </summary>
    public ObservableCollection<FloorplanSource> Sources { get; set; } = new();

    /// <summary>
    /// Reads the single <c>"Source"</c> saved by designs made before the source list. Never written.
    /// </summary>
    [JsonPropertyName("Source")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public FloorplanSource? LegacySource
    {
        get => null;
        set
        {
            if (value is not null && Sources.All(s => s.Id != value.Id))
                Sources.Insert(0, value);
        }
    }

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

    /// <summary>
    /// True once Set Scale has been applied to this plan (SHD.06, the approval readiness check): a traced drawing whose scale was
    /// never set is a gap. Older plans read as false.
    /// </summary>
    [ObservableProperty]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    private bool _scaleSet;

    [JsonIgnore]
    public bool IsEmpty => Walls.Count == 0 && Zones.Count == 0 && Items.Count == 0 && Sources.Count == 0;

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
            Services.LogService.Error("Could not read floorplan data", e);
            return new FloorplanModel();
        }
    }

    // ------------------------------------------------------------ geometry

    /// <summary>
    /// The sources a wall's barrier calculation uses: all of them, or only those listed in
    /// <see cref="FloorplanWall.SourceIds"/> (ids that no longer exist are ignored; if none are left, all are used).
    /// </summary>
    public System.Collections.Generic.IReadOnlyList<FloorplanSource> IncludedSources(FloorplanWall wall)
    {
        if (wall.SourceIds is { Count: > 0 } ids)
        {
            var chosen = Sources.Where(s => ids.Contains(s.Id)).ToList();
            if (chosen.Count > 0) return chosen;
        }

        return Sources.ToList();
    }

    /// <summary>Source-to-occupied-point distance (m) from one source to a wall.</summary>
    public double DistanceFor(FloorplanWall wall, FloorplanSource source) =>
        Geometry2D.DistanceToSegment(new Point(source.X, source.Y), wall.Start, wall.End) + OccupiedPointOffset;

    /// <summary>The included source nearest the wall (null without a source).</summary>
    public FloorplanSource? NearestSource(FloorplanWall wall) =>
        IncludedSources(wall).OrderBy(s => DistanceFor(wall, s)).FirstOrDefault();

    /// <summary>Distance (m) from the nearest included source to the occupied point beyond a wall (null without a source).</summary>
    public double? DistanceFor(FloorplanWall wall) =>
        NearestSource(wall) is { } s ? DistanceFor(wall, s) : null;

    /// <summary>
    /// Each included source's share of a wall's barrier calculation. A source with its own patients per week
    /// uses it (and its own workload per patient when set); sources without one share the design's patients
    /// per week equally, so one source with no workload of its own reproduces the design-level calculation.
    /// Sources whose share would be zero are left out.
    /// </summary>
    public System.Collections.Generic.List<SourceContribution> ContributionsFor(
        FloorplanWall wall, double? designPatientsPerWeek, double? designWorkloadPerPatient)
    {
        if (Sources.Count == 1)
        {
            // One source carries the design's workload (the editor keeps the two in step).
            var only = Sources[0];
            return designPatientsPerWeek is > 0
                ? new() { new SourceContribution(SourceLabel(only), DistanceFor(wall, only), designPatientsPerWeek.Value, designWorkloadPerPatient) }
                : new();
        }

        var sharing = Sources.Count(s => s.PatientsPerWeek <= 0);
        var list = new System.Collections.Generic.List<SourceContribution>();
        foreach (var s in IncludedSources(wall))
        {
            double n = s.PatientsPerWeek > 0
                ? s.PatientsPerWeek
                : designPatientsPerWeek is > 0 && sharing > 0 ? designPatientsPerWeek.Value / sharing : 0;
            if (n <= 0) continue;
            double? w = s.WorkloadPerPatient > 0 ? s.WorkloadPerPatient : designWorkloadPerPatient;
            list.Add(new SourceContribution(SourceLabel(s), DistanceFor(wall, s), n, w));
        }

        return list;
    }

    /// <summary>
    /// The per-source inputs for a barrier calculation, or null when the barrier is calculated from its own
    /// distance: no wall, fewer than two sources, or no source with any workload.
    /// </summary>
    public System.Collections.Generic.List<SourceContribution>? CombinedSourcesFor(
        FloorplanWall? wall, double? designPatientsPerWeek, double? designWorkloadPerPatient)
    {
        if (wall is null || Sources.Count < 2) return null;
        var list = ContributionsFor(wall, designPatientsPerWeek, designWorkloadPerPatient);
        return list.Count == 0 ? null : list;
    }

    /// <summary>
    /// Set Scale: multiplies the imported drawing's width and every traced position by <paramref name="factor"/>,
    /// about the drawing's origin, so the drawing and what was traced over it stay aligned. Wall end points and
    /// zone sizes scale; symbols, text boxes and images move but keep their real-world size.
    /// </summary>
    public void Rescale(double factor)
    {
        if (!(factor > 0) || double.IsInfinity(factor))
            throw new ArgumentOutOfRangeException(nameof(factor), "The scale factor must be a positive number.");

        // Positions are rounded to 0.1 mm so the panels don't show long fractions after a rescale.
        static double R(double v) => Math.Round(v, 4);
        UnderlayWidth = R(UnderlayWidth * factor);
        ScaleSet = true;
        foreach (var w in Walls)
        {
            w.X1 = R(w.X1 * factor);
            w.Y1 = R(w.Y1 * factor);
            w.X2 = R(w.X2 * factor);
            w.Y2 = R(w.Y2 * factor);
        }

        foreach (var z in Zones)
        {
            z.X = R(z.X * factor);
            z.Y = R(z.Y * factor);
            z.Width = R(z.Width * factor);
            z.Height = R(z.Height * factor);
        }

        foreach (var s in Sources)
        {
            s.X = R(s.X * factor);
            s.Y = R(s.Y * factor);
        }

        foreach (var i in Items)
        {
            i.X = R(i.X * factor);
            i.Y = R(i.Y * factor);
        }
    }

    /// <summary>The source linked to an item ("Use as source location"), if any.</summary>
    public FloorplanSource? LinkedSourceFor(FloorplanItem item) =>
        Sources.FirstOrDefault(s => s.LinkedItemId == item.Id);

    /// <summary>
    /// Adds a source at the centre of a symbol that can be a source location (CT gantry, gamma camera,
    /// uptake chair…) and links it so it moves with the symbol. Returns the existing link if there is one,
    /// or null for a symbol that can't be a source location.
    /// </summary>
    public FloorplanSource? LinkSource(FloorplanItem item)
    {
        if (LinkedSourceFor(item) is { } existing) return existing;
        if (FloorplanSymbols.Get(item.Kind) is not { SourceKind: { } kind } symbol) return null;
        var source = new FloorplanSource
        {
            Kind = kind, X = item.X, Y = item.Y, LinkedItemId = item.Id,
            Label = string.IsNullOrWhiteSpace(item.Label) ? symbol.Name : item.Label
        };
        Sources.Add(source);
        return source;
    }

    /// <summary>
    /// Keeps linked sources on their symbols: each follows its symbol's centre, and a source whose symbol
    /// was deleted is removed with it. Returns true when anything changed.
    /// </summary>
    public bool SyncLinkedSources()
    {
        var changed = false;
        foreach (var s in Sources.Where(s => s.LinkedItemId is not null).ToList())
        {
            var item = Items.FirstOrDefault(i => i.Id == s.LinkedItemId);
            if (item is null)
            {
                RemoveSource(s);
                changed = true;
                continue;
            }

            if (Math.Abs(s.X - item.X) > 1e-9) { s.X = item.X; changed = true; }
            if (Math.Abs(s.Y - item.Y) > 1e-9) { s.Y = item.Y; changed = true; }
        }

        return changed;
    }

    /// <summary>
    /// CT designs: each included source's share of the design's head and body workload (every source in the
    /// plan takes an equal share, so singling one out keeps its share) and its distance to the wall's occupied
    /// point. Null without a wall or a source, so the barrier is calculated from its own distance.
    /// </summary>
    public System.Collections.Generic.List<SourceShare>? CtSharesFor(FloorplanWall? wall)
    {
        if (wall is null || Sources.Count == 0) return null;
        var fraction = 1.0 / Sources.Count;
        return IncludedSources(wall).Select(s => new SourceShare(SourceLabel(s), DistanceFor(wall, s), fraction)).ToList();
    }

    /// <summary>Nuclear medicine designs: the wall's included source locations with their distances; null without a wall or source.</summary>
    public System.Collections.Generic.List<NmSourceInput>? NmSourcesFor(FloorplanWall? wall)
    {
        if (wall is null || Sources.Count == 0) return null;
        return IncludedSources(wall).Select(s => new NmSourceInput(SourceLabel(s), s.Nuclide, s.ActivityMBq, s.PatientsPerWeek,
            s.DelayHours, s.HoursAtLocation, s.IsVial, s.BodyTransmission, s.VoidsBeforeArriving, DistanceFor(wall, s))).ToList();
    }

    /// <summary>
    /// Nuclear medicine barriers entered by hand (a floor or ceiling, not a drawn wall): every source location,
    /// all at the barrier's own distance.
    /// </summary>
    public System.Collections.Generic.List<NmSourceInput> NmSourcesAt(double distance) =>
        Sources.Select(s => new NmSourceInput(SourceLabel(s), s.Nuclide, s.ActivityMBq, s.PatientsPerWeek,
            s.DelayHours, s.HoursAtLocation, s.IsVial, s.BodyTransmission, s.VoidsBeforeArriving, distance)).ToList();

    /// <summary>Removes a source and drops it from every wall that singled it out.</summary>
    public void RemoveSource(FloorplanSource source)
    {
        if (!Sources.Remove(source)) return;
        foreach (var w in Walls.Where(w => w.SourceIds?.Contains(source.Id) == true))
        {
            var rest = w.SourceIds!.Where(id => id != source.Id).ToList();
            w.SourceIds = rest.Count == 0 ? null : rest;
        }
    }

    /// <summary>A source's label, or "Source n" when it has none.</summary>
    public string SourceLabel(FloorplanSource source) =>
        string.IsNullOrWhiteSpace(source.Label) ? $"Source {Sources.IndexOf(source) + 1}" : source.Label!;

    /// <summary>
    /// The zone on the far side of the wall from the nearest included source: either the one the user chose,
    /// or the zone containing a point just beyond the wall along the source-to-wall direction.
    /// </summary>
    public FloorplanZone? AdjacentZoneFor(FloorplanWall wall)
    {
        if (!string.IsNullOrEmpty(wall.AdjacentZoneId))
            return Zones.FirstOrDefault(z => z.Id == wall.AdjacentZoneId);

        if (NearestSource(wall) is not { } source)
            return null;

        var s = new Point(source.X, source.Y);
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

    public FloorplanChangeTracker(FloorplanModel model)
    {
        _model = model;
        _model.Walls.CollectionChanged += OnCollectionChanged;
        _model.Zones.CollectionChanged += OnCollectionChanged;
        _model.Items.CollectionChanged += OnCollectionChanged;
        _model.Sources.CollectionChanged += OnCollectionChanged;
        _model.PropertyChanged += OnModelPropertyChanged;
        WatchAll();
    }

    // The elements this tracker is subscribed to: a collection Reset (Clear) does not say which ones left.
    private readonly System.Collections.Generic.HashSet<System.ComponentModel.INotifyPropertyChanged> _watched = new(System.Collections.Generic.ReferenceEqualityComparer.Instance);

    private void Watch(System.ComponentModel.INotifyPropertyChanged item)
    {
        if (_watched.Add(item)) item.PropertyChanged += OnItemChanged;
    }

    private void Unwatch(System.ComponentModel.INotifyPropertyChanged item)
    {
        if (_watched.Remove(item)) item.PropertyChanged -= OnItemChanged;
    }

    private void UnwatchAll()
    {
        foreach (var item in _watched) item.PropertyChanged -= OnItemChanged;
        _watched.Clear();
    }

    private void WatchAll()
    {
        foreach (var w in _model.Walls) Watch(w);
        foreach (var z in _model.Zones) Watch(z);
        foreach (var i in _model.Items) Watch(i);
        foreach (var s in _model.Sources) Watch(s);
    }

    public event Action? Changed;

    public void Dispose()
    {
        _model.Walls.CollectionChanged -= OnCollectionChanged;
        _model.Zones.CollectionChanged -= OnCollectionChanged;
        _model.Items.CollectionChanged -= OnCollectionChanged;
        _model.Sources.CollectionChanged -= OnCollectionChanged;
        _model.PropertyChanged -= OnModelPropertyChanged;
        UnwatchAll();
    }

    private void OnCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset)
        {
            // Clear() reports no old items: start again from what the collections hold now.
            UnwatchAll();
            WatchAll();
        }
        else
        {
            if (e.OldItems is not null)
                foreach (var o in e.OldItems.OfType<System.ComponentModel.INotifyPropertyChanged>())
                    Unwatch(o);
            if (e.NewItems is not null)
                foreach (var o in e.NewItems.OfType<System.ComponentModel.INotifyPropertyChanged>())
                    Watch(o);
        }

        Changed?.Invoke();
    }

    private void OnItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Changed?.Invoke();

    // Grid, offset and underlay settings.
    private void OnModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Changed?.Invoke();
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
        var walls = existing.ToList();
        return TextTools.NextNumbered(label, walls.Select(w => w.Name), walls.Count(w => Normalize(w.Kind) == kind) + 1);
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
    [ObservableProperty] private string? _material = Olympus_2.Data.ShieldingMaterials.Lead;
    [ObservableProperty] private string? _thickness;

    /// <summary>
    /// The wall assembly applied to this barrier ("Std CT wall · 2 mm Lead + 2 × 16 mm Gypsum Wallboard", SHD.03); null when none.
    /// Cleared when the material or thickness is changed by hand. Written to the JSON only when set. Declared after the material and
    /// thickness so a saved plan reads them first.
    /// </summary>
    [ObservableProperty]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    private string? _assembly;

    private bool _applyingAssembly;

    /// <summary>Sets the material and thickness from an assembly's shielding layer and records the assembly.</summary>
    public void ApplyAssembly(string material, string thickness, string assembly)
    {
        _applyingAssembly = true;
        try
        {
            Material = material;
            Thickness = thickness;
        }
        finally
        {
            _applyingAssembly = false;
        }

        Assembly = assembly;
    }

    partial void OnMaterialChanged(string? value) => ForgetAssembly();
    partial void OnThicknessChanged(string? value) => ForgetAssembly();

    private void ForgetAssembly()
    {
        if (!_applyingAssembly) Assembly = null;
    }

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

    /// <summary>
    /// Sources this barrier is calculated for (<see cref="FloorplanSource.Id"/>s); null or empty = every source.
    /// Replace the list to change it, so the change is reported.
    /// </summary>
    [ObservableProperty] private System.Collections.Generic.List<string>? _sourceIds;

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

/// <summary>
/// One source's share of a barrier calculation: its source-to-occupied-point distance (m), patients per
/// week and workload per patient (mA·min; null = the design's).
/// </summary>
public sealed record SourceContribution(string Label, double Distance, double PatientsPerWeek, double? WorkloadPerPatient = null);

/// <summary>One nuclear medicine source location as a barrier calculation sees it (distance in m to the occupied point).</summary>
public sealed record NmSourceInput(
    string Label, string? Nuclide, double ActivityMBq, double PatientsPerWeek, double DelayHours, double HoursAtLocation,
    bool IsVial, double? BodyTransmission, bool VoidsBeforeArriving, double Distance);

/// <summary>One isocentre's share of a CT design's workload and its distance (m) to a barrier's occupied point.</summary>
public sealed record SourceShare(string Label, double Distance, double Fraction);

/// <summary>What a floorplan source stands for.</summary>
public static class FloorplanSourceKinds
{
    public const string XrayTube = "XrayTube";
    public const string CtIsocentre = "CtIsocentre";
    public const string NmSourceLocation = "NmSourceLocation";

    public static readonly string[] All = { XrayTube, CtIsocentre, NmSourceLocation };

    public static string DisplayName(string? kind) => kind switch
    {
        CtIsocentre => "CT isocentre",
        NmSourceLocation => "NM source location",
        _ => "X-ray tube"
    };
}

/// <summary>A radiation source position on a floorplan (see <see cref="FloorplanSourceKinds"/>).</summary>
public partial class FloorplanSource : ObservableObject
{
    [ObservableProperty] private string _id = Guid.NewGuid().ToString("N");
    [ObservableProperty] private string _kind = FloorplanSourceKinds.XrayTube;
    [ObservableProperty] private double _x;
    [ObservableProperty] private double _y;
    [ObservableProperty] private string? _label = "X-ray tube";

    /// <summary>The floorplan item this source sits on and moves with ("Use as source location"); null = free.</summary>
    [ObservableProperty] private string? _linkedItemId;

    // ---- Nuclear medicine source location (TG-108 method). PatientsPerWeek is the number of patients
    // (or vials) at this location a week.

    /// <summary>Radionuclide name (see RadionuclideDataService), e.g. "F-18".</summary>
    [ObservableProperty] private string? _nuclide;

    /// <summary>Activity administered per patient (or in the vial), MBq, at administration.</summary>
    [ObservableProperty] private double _activityMBq;

    /// <summary>Hours from administration to arriving at this location (decay before arrival).</summary>
    [ObservableProperty] private double _delayHours;

    /// <summary>Hours each patient spends at this location.</summary>
    [ObservableProperty] private double _hoursAtLocation;

    /// <summary>A vial or syringe rather than a patient: no body attenuation.</summary>
    [ObservableProperty] private bool _isVial;

    /// <summary>Fraction of the dose rate leaving the patient's body; null = the nuclide's default (0.64 for positron emitters).</summary>
    [ObservableProperty] private double? _bodyTransmission;

    /// <summary>The patient voids before arriving here (TG-108: activity × 0.85).</summary>
    [ObservableProperty] private bool _voidsBeforeArriving;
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
