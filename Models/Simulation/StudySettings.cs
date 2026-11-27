using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Olympus.Simulation.Phantoms;

namespace Olympus_2.Models.Simulation;

/// <summary>A simulated study's physics toggles (plan §3.4), the study's <c>PhysicsJson</c>; starts from the unit's physics defaults.</summary>
public sealed record StudyPhysics(ScatterModel Scatter, bool ScatterCorrection, bool BoneCorrection, bool Noise, bool AntiScatterGrid);

/// <summary>
/// The set-up of one simulated study (glossary: Study set-up): technique, geometry, detector, physics, quality and phantom
/// placement. Stored in three JSON columns of <c>SimulatedStudies</c>: <c>ParametersJson</c> (technique, geometry, detector),
/// <c>PhysicsJson</c> and <c>PlacementJson</c>, plus <c>Quality</c>. A value missing from the JSON (a new Draft stores "{}") is
/// the default of <see cref="Defaults"/>. Units: kV, mAs, s, mm, degrees, counts.
/// </summary>
public sealed record StudySettings
{
    /// <summary>Tube voltage, kV.</summary>
    public required double Kv { get; init; }

    /// <summary>Tube current-time product per rotation, mAs.</summary>
    public required double MAs { get; init; }

    /// <summary>Rotation time, s.</summary>
    public required double RotationTimeS { get; init; }

    /// <summary>The bowtie filter's name (one of the unit's).</summary>
    public required string Bowtie { get; init; }

    /// <summary>Detector rows used (the collimation is <see cref="Rows"/> × <see cref="RowWidthMm"/>).</summary>
    public required int Rows { get; init; }

    /// <summary>Width of one detector row at the isocentre, mm.</summary>
    public required double RowWidthMm { get; init; }

    /// <summary>Reconstructed slice thickness, mm.</summary>
    public required double SliceThicknessMm { get; init; }

    /// <summary>How many slices are reconstructed.</summary>
    public required int SliceCount { get; init; }

    /// <summary>Distance between slice centres, mm.</summary>
    public required double SliceSpacingMm { get; init; }

    /// <summary>The centre of the slice range, scanner z, mm.</summary>
    public required double SliceCentreZMm { get; init; }

    /// <summary>Reconstruction (display) field of view, mm.</summary>
    public required double FieldOfViewMm { get; init; }

    /// <summary>The reconstruction kernel's name: a generic kernel ("Standard") or a Siemens-style one ("Br40f"; resolved by the unit's <c>KernelCatalogue</c>).</summary>
    public required string Kernel { get; init; }

    /// <summary>
    /// How Acquire makes the default reconstruction (plan step 8.7): FBP, SAFIRE-style or ADMIRE-style (the iterative methods need a
    /// Siemens-style kernel, <see cref="IterativeMethods.Problem"/>). A study that stored none (made before 8.7) reconstructs with FBP.
    /// </summary>
    public Olympus.Simulation.Physics.Ct.ReconstructionMethod Method { get; init; } = Olympus.Simulation.Physics.Ct.ReconstructionMethod.Fbp;

    /// <summary>The IR strength 1–5 of SAFIRE-style and ADMIRE-style (3 by default; ignored by FBP).</summary>
    public int IrStrength { get; init; } = IterativeMethods.DefaultStrength;

    /// <summary>The detector's electronic noise σ, counts (0 = none).</summary>
    public required double ElectronicNoiseCounts { get; init; }

    public required StudyPhysics Physics { get; init; }

    public required SimulationQuality Quality { get; init; }

    public required PhantomPlacement Placement { get; init; }

    /// <summary>The most slices one series may have: what Set-up's Slices field allows, and what Reconstruct… and the request mapper check (M08-3).</summary>
    public const int MaxSlices = 64;

    /// <summary>Why a series can't have that many slices ({0} the number the settings make).</summary>
    public const string TooManySlicesMessage = "At most 64 slices; these settings make {0}.";

    /// <summary><see cref="TooManySlicesMessage"/> for <paramref name="count"/> slices over <see cref="MaxSlices"/>; null within the cap.</summary>
    public static string? SliceCountProblem(int count) =>
        count > MaxSlices ? string.Format(System.Globalization.CultureInfo.CurrentCulture, TooManySlicesMessage, count) : null;

    /// <summary>The distance from the first slice centre to the last, mm (0 for one slice).</summary>
    public double SliceRangeMm() => (Math.Max(1, SliceCount) - 1) * SliceSpacingMm;

    /// <summary>The slice centres, mm: <see cref="SliceCount"/> slices <see cref="SliceSpacingMm"/> apart around <see cref="SliceCentreZMm"/>.</summary>
    public IReadOnlyList<double> SliceCentresMm() =>
        Enumerable.Range(0, Math.Max(1, SliceCount)).Select(i => SliceCentreZMm + (i - (Math.Max(1, SliceCount) - 1) / 2.0) * SliceSpacingMm).ToList();

    /// <summary>
    /// What a study starts with on <paramref name="unit"/>: its technique defaults, default bowtie, all its rows, the physics defaults
    /// of the simulated unit (<paramref name="unitPhysics"/>, the grid from the unit), Realistic quality, centred head first, and our
    /// choice of 5 mm slices over a 250 mm field with the Standard kernel (the reference job's slice thickness, plan §2.8): one slice per
    /// module centre of <paramref name="phantom"/> (<see cref="WithModuleSlices"/>), or one slice at z = 0 without a phantom.
    /// </summary>
    public static StudySettings Defaults(SimulatedUnitDefinition unit, SimulatedUnitPhysics? unitPhysics = null, PhantomDefinition? phantom = null)
    {
        ArgumentNullException.ThrowIfNull(unit);
        var ct = unit.Ct ?? throw new ArgumentException($"Simulated unit '{unit.KeyAtVersion}' is not a CT unit.", nameof(unit));
        var physics = unitPhysics ?? SimulatedUnitPhysics.Default;
        var defaults = new StudySettings
        {
            Kv = ct.Technique.KvDefault, MAs = ct.Technique.MAs, RotationTimeS = ct.Technique.RotationTimeS, Bowtie = ct.DefaultBowtie,
            Rows = ct.Detector.Rows, RowWidthMm = ct.Detector.RowWidthAtIsocentreMm, SliceThicknessMm = DefaultSliceThicknessMm, SliceCount = 1,
            SliceSpacingMm = DefaultSliceThicknessMm, SliceCentreZMm = 0, FieldOfViewMm = DefaultFieldOfViewMm, Kernel = DefaultKernel,
            ElectronicNoiseCounts = Olympus.Simulation.Physics.Ct.EnergyIntegratingDetector.GenericElectronicNoiseCounts,
            Physics = new StudyPhysics(physics.Scatter, physics.ScatterCorrection, physics.BoneCorrection, physics.Noise, ct.AntiScatterGrid),
            Quality = SimulationQuality.Realistic, Placement = PhantomPlacement.Default,
        };
        return phantom is null ? defaults : defaults.WithModuleSlices(phantom);
    }

    /// <summary>
    /// One slice at the centre of each of <paramref name="phantom"/>'s modules (scanner z under this placement), at this slice thickness:
    /// for the ACR CT phantom the four module centres 40 mm apart, so every ACR-style metric has its slice. The slices are evenly spaced
    /// (count, spacing and centre of the range); a phantom whose modules are not evenly spaced gets the even spacing between its first and
    /// last module centres. A spacing beyond <see cref="MaxModuleSpacingMm"/> keeps the settings as they are.
    /// </summary>
    public StudySettings WithModuleSlices(PhantomDefinition phantom)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        var centres = ModuleCentresZMm(phantom, Placement);
        if (centres.Count == 0) return this;
        var spacing = centres.Count > 1 ? (centres[^1] - centres[0]) / (centres.Count - 1) : SliceThicknessMm;
        if (spacing > MaxModuleSpacingMm || spacing <= 0) return this;
        return this with { SliceCount = centres.Count, SliceSpacingMm = spacing, SliceCentreZMm = (centres[0] + centres[^1]) / 2 };
    }

    /// <summary>The widest slice spacing the set-up accepts, mm (the Geometry section's range).</summary>
    public const double MaxModuleSpacingMm = 40.0;

    /// <summary>The scanner z of each module's centre (the middle of its regions' extent along z), lowest first, mm.</summary>
    public static IReadOnlyList<double> ModuleCentresZMm(PhantomDefinition phantom, PhantomPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(phantom);
        ArgumentNullException.ThrowIfNull(placement);
        var toScanner = placement.ToTransform();
        var centres = new List<double>();
        foreach (var module in phantom.Modules)
        {
            var bounds = module.Regions.Select(r => r.Solid.Build().Bounds).Aggregate(Olympus.Simulation.Geometry.Box3.Empty, (a, b) => a.Union(b));
            if (bounds.IsEmpty) continue;
            var z = (bounds.Min.Z + bounds.Max.Z) / 2;
            centres.Add(toScanner.TransformPoint(new Olympus.Simulation.Geometry.Vec3(0, 0, z)).Z);
        }
        centres.Sort();
        return centres;
    }

    /// <summary>A new study's slice thickness, mm (the reference job's 5 mm reconstructions, plan §2.8).</summary>
    public const double DefaultSliceThicknessMm = 5.0;

    /// <summary>A new study's field of view, mm (the library's default display field, inside the plan's 21–25 cm for the phantom).</summary>
    public const double DefaultFieldOfViewMm = Olympus.Simulation.Physics.Ct.Fbp.DefaultFieldOfViewMm;

    /// <summary>
    /// A new study's reconstruction kernel: the Adult Abdomen preset's Siemens-style Br40f (step 5.7e2), so a new study's defaults are that
    /// preset's values. The generic kernels (Standard, Bone, …) stay offered (lead's decision L1).
    /// </summary>
    public const string DefaultKernel = "Br40f";

    // ------------------------------------------------------------------ JSON

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    /// <summary>The technique, geometry and detector values, as <c>ParametersJson</c>.</summary>
    public string ParametersJson() => JsonSerializer.Serialize(new ParametersDto
    {
        Kv = Kv, MAs = MAs, RotationTimeS = RotationTimeS, Bowtie = Bowtie, Rows = Rows, RowWidthMm = RowWidthMm,
        SliceThicknessMm = SliceThicknessMm, SliceCount = SliceCount, SliceSpacingMm = SliceSpacingMm, SliceCentreZMm = SliceCentreZMm,
        FieldOfViewMm = FieldOfViewMm, Kernel = Kernel, ElectronicNoiseCounts = ElectronicNoiseCounts,
        // FBP (the default) stores nothing, so a study made before step 8.7 and an FBP study store the same JSON
        Method = IterativeMethods.IsIterative(Method) ? Method : null, IrStrength = IterativeMethods.IsIterative(Method) ? IrStrength : null,
    }, Options);

    /// <summary>The physics toggles, as <c>PhysicsJson</c>.</summary>
    public string PhysicsJson() => JsonSerializer.Serialize(new PhysicsDto
    {
        Scatter = Physics.Scatter, ScatterCorrection = Physics.ScatterCorrection, BoneCorrection = Physics.BoneCorrection, Noise = Physics.Noise,
        AntiScatterGrid = Physics.AntiScatterGrid,
    }, Options);

    /// <summary>The phantom placement, as <c>PlacementJson</c>.</summary>
    public string PlacementJson() => JsonSerializer.Serialize(new PlacementDto
    {
        OffsetXMm = Placement.OffsetXMm, OffsetYMm = Placement.OffsetYMm, OffsetZMm = Placement.OffsetZMm, RotationZDeg = Placement.RotationZDeg,
        Orientation = Placement.Orientation,
    }, Options);

    /// <summary>
    /// The settings stored in the three JSON columns and <paramref name="quality"/>; each value missing from them, or a column that can't
    /// be read, comes from <paramref name="defaults"/>.
    /// </summary>
    public static StudySettings Read(string? parametersJson, string? physicsJson, string? placementJson, SimulationQuality quality, StudySettings defaults)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        var p = Parse<ParametersDto>(parametersJson) ?? new ParametersDto();
        var f = Parse<PhysicsDto>(physicsJson) ?? new PhysicsDto();
        var l = Parse<PlacementDto>(placementJson) ?? new PlacementDto();
        var d = defaults.Physics;
        var dp = defaults.Placement;
        return defaults with
        {
            Kv = p.Kv ?? defaults.Kv, MAs = p.MAs ?? defaults.MAs, RotationTimeS = p.RotationTimeS ?? defaults.RotationTimeS,
            Bowtie = string.IsNullOrWhiteSpace(p.Bowtie) ? defaults.Bowtie : p.Bowtie, Rows = p.Rows ?? defaults.Rows, RowWidthMm = p.RowWidthMm ?? defaults.RowWidthMm,
            SliceThicknessMm = p.SliceThicknessMm ?? defaults.SliceThicknessMm, SliceCount = p.SliceCount ?? defaults.SliceCount,
            SliceSpacingMm = p.SliceSpacingMm ?? defaults.SliceSpacingMm, SliceCentreZMm = p.SliceCentreZMm ?? defaults.SliceCentreZMm,
            FieldOfViewMm = p.FieldOfViewMm ?? defaults.FieldOfViewMm, Kernel = string.IsNullOrWhiteSpace(p.Kernel) ? defaults.Kernel : p.Kernel,
            ElectronicNoiseCounts = p.ElectronicNoiseCounts ?? defaults.ElectronicNoiseCounts,
            Method = p.Method ?? defaults.Method,
            IrStrength = p.IrStrength is >= Olympus.Simulation.Physics.Ct.SiemensStyleIrSettings.MinStrength and <= Olympus.Simulation.Physics.Ct.SiemensStyleIrSettings.MaxStrength
                ? p.IrStrength.Value : defaults.IrStrength,
            Physics = new StudyPhysics(f.Scatter ?? d.Scatter, f.ScatterCorrection ?? d.ScatterCorrection, f.BoneCorrection ?? d.BoneCorrection,
                f.Noise ?? d.Noise, f.AntiScatterGrid ?? d.AntiScatterGrid),
            Quality = quality,
            Placement = new PhantomPlacement(l.OffsetXMm ?? dp.OffsetXMm, l.OffsetYMm ?? dp.OffsetYMm, l.OffsetZMm ?? dp.OffsetZMm,
                l.RotationZDeg ?? dp.RotationZDeg, l.Orientation ?? dp.Orientation),
        };
    }

    private static T? Parse<T>(string? json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed class ParametersDto
    {
        public double? Kv { get; set; }
        public double? MAs { get; set; }
        public double? RotationTimeS { get; set; }
        public string? Bowtie { get; set; }
        public int? Rows { get; set; }
        public double? RowWidthMm { get; set; }
        public double? SliceThicknessMm { get; set; }
        public int? SliceCount { get; set; }
        public double? SliceSpacingMm { get; set; }
        public double? SliceCentreZMm { get; set; }
        public double? FieldOfViewMm { get; set; }
        public string? Kernel { get; set; }
        public double? ElectronicNoiseCounts { get; set; }
        public Olympus.Simulation.Physics.Ct.ReconstructionMethod? Method { get; set; }
        public int? IrStrength { get; set; }
    }

    private sealed class PhysicsDto
    {
        public ScatterModel? Scatter { get; set; }
        public bool? ScatterCorrection { get; set; }
        public bool? BoneCorrection { get; set; }
        public bool? Noise { get; set; }
        public bool? AntiScatterGrid { get; set; }
    }

    private sealed class PlacementDto
    {
        public double? OffsetXMm { get; set; }
        public double? OffsetYMm { get; set; }
        public double? OffsetZMm { get; set; }
        public double? RotationZDeg { get; set; }
        public PatientOrientation? Orientation { get; set; }
    }
}

/// <summary>
/// A scan preset (plan §2.8: editable examples; the ACR sets no kV or mAs, sites use their own protocols): it sets kV, mAs, the
/// bowtie, the kernel, the slice thickness, the field of view and the default reconstruction's method and strength. The values are our
/// examples, not any protocol's; the mAs of the paediatric presets is lower than the adult ones as the plan asks, at values we chose. The
/// kernels, <see cref="Method"/> and <see cref="Strength"/> follow the user's go.Top protocols (Siemens-kernels addendum §1, row §2.8: tags
/// read from their images; lead's decision L3: app-side presets, no unit-file presets): they reconstruct SAFIRE-style at the protocol's
/// tagged strength (plan step 8.7b), the method assumed (Q-K2: not sure → SAFIRE-style; L9).
/// </summary>
public sealed record ScanPreset(string Name, double Kv, double MAs, string Bowtie, string Kernel, double SliceThicknessMm, double FieldOfViewMm,
    Olympus.Simulation.Physics.Ct.ReconstructionMethod Method = Olympus.Simulation.Physics.Ct.ReconstructionMethod.Fbp, int? Strength = null)
{
    /// <summary>The preset tooltip's note on the assumed method (lead's decision L9).</summary>
    public const string AssumedMethodNote = "Method assumed SAFIRE-style; check your protocol.";

    private const Olympus.Simulation.Physics.Ct.ReconstructionMethod Safire = Olympus.Simulation.Physics.Ct.ReconstructionMethod.SafireStyle;

    /// <summary>The presets, in menu order (plan §2.8; mockup 2's values where it gives them; kernels, methods and strengths from the go.Top protocols).</summary>
    public static IReadOnlyList<ScanPreset> All { get; } =
    [
        new("Adult Head 120 kV", 120, 300, "head", "Hr40f", 5, 220, Safire, 2),
        new("Adult Head 120 kV, 3 mm Hr56", 120, 300, "head", "Hr56f", 3, 220, Safire, 2),
        new("Adult Abdomen 120 kV", 120, 200, "body", "Br40f", 5, 250, Safire, 3),
        new("Pediatric Head 120 kV", 120, 200, "head", "Hr40f", 5, 220, Safire, 3),
        new("Pediatric Head 120 kV, 3 mm Hr60", 120, 200, "head", "Hr60f", 3, 220, Safire, 3),
        new("Pediatric Abdomen 120 kV", 120, 100, "body", "Br40f", 5, 250, Safire, 3),
        new("High-Resolution Chest 140 kV", 140, 150, "body", "Bl60f", 1, 250, Safire, 3),
    ];

    /// <summary>The strength the preset reconstructs at (its protocol's tag; 3 when it names none).</summary>
    public int IrStrength => Strength ?? IterativeMethods.DefaultStrength;

    /// <summary>The protocol's method and strength, e.g. "SAFIRE-style, strength 3" (just "FBP" for an FBP preset).</summary>
    public string ProtocolMethodText => IterativeMethods.IsIterative(Method)
        ? $"{IterativeMethods.Label(Method)}, strength {IrStrength}"
        : IterativeMethods.Label(Method);

    /// <summary>What the preset reconstructs with: "SAFIRE-style 3" (or "FBP").</summary>
    public string MethodText => IterativeMethods.Summary(Method, IrStrength);

    /// <summary>The preset's tooltip: its kernel and slice, its method and strength, and the note that the method is assumed.</summary>
    public string Tip => string.Create(System.Globalization.CultureInfo.CurrentCulture,
        $"{Kernel} · {SliceThicknessMm:0.#} mm · {Kv:0} kV · {MAs:0} mAs · {ProtocolMethodText}.")
        + (Method == Safire ? " " + AssumedMethodNote : string.Empty);

    /// <summary>
    /// The settings with this preset's values (a bowtie the unit doesn't have keeps the current one); the slices are one per module centre
    /// of <paramref name="phantom"/> as a new study's are (<see cref="StudySettings.WithModuleSlices"/>), or contiguous without one.
    /// </summary>
    public StudySettings ApplyTo(StudySettings settings, IReadOnlyCollection<string> bowties, PhantomDefinition? phantom = null)
    {
        var applied = settings with
        {
            Kv = Kv, MAs = MAs, Bowtie = bowties.Contains(Bowtie) ? Bowtie : settings.Bowtie, Kernel = Kernel, SliceThicknessMm = SliceThicknessMm,
            SliceSpacingMm = SliceThicknessMm, FieldOfViewMm = FieldOfViewMm, Method = Method, IrStrength = IrStrength,
        };
        return phantom is null ? applied : applied.WithModuleSlices(phantom);
    }

    /// <summary>
    /// True when <paramref name="settings"/> has this preset's technique, kernel, slice thickness and field (the method and strength are the
    /// default reconstruction's choice: changing them keeps the preset's name, and Set-up says the protocol's method beside it).
    /// </summary>
    public bool Matches(StudySettings settings) =>
        settings.Kv.Equals(Kv) && settings.MAs.Equals(MAs) && settings.Bowtie == Bowtie && string.Equals(settings.Kernel, Kernel, StringComparison.OrdinalIgnoreCase)
        && settings.SliceThicknessMm.Equals(SliceThicknessMm) && settings.FieldOfViewMm.Equals(FieldOfViewMm);

    /// <summary>The preset <paramref name="settings"/> match, or null ("Custom technique").</summary>
    public static ScanPreset? Matching(StudySettings settings) => All.FirstOrDefault(p => p.Matches(settings));
}
