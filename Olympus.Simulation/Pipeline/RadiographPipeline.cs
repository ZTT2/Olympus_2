using System.Diagnostics;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Physics.Radiography;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Physics.Xray;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Pipeline;

/// <summary>The radiographic views Sim Rad makes (Sim Med's DX orders, D11, D25).</summary>
public enum RadiographView
{
    /// <summary>Portable AP chest, supine, panel under the patient, no grid, 72 in, manual technique by default.</summary>
    ChestApPortable,

    /// <summary>PA chest at the wall stand, erect, 12:1 far grid, 72 in, AEC on the lung cells by default.</summary>
    ChestPa,

    /// <summary>Left lateral chest at the wall stand, arms out of the beam, 12:1 far grid, 72 in, AEC on the centre cell by default.</summary>
    ChestLateral,

    /// <summary>AP pelvis on the table, 12:1 table grid, 40 in, AEC on the centre cell by default.</summary>
    PelvisAp,
}

/// <summary>
/// A labelled voxel grid as the anatomy (decision D27: a segmented real CT): which labels are the lungs and the hip bones (the
/// views' landmarks) and, optionally, the arms (removed for the lateral chest).
/// </summary>
public sealed record VoxelAnatomy(VoxelGrid Grid, IReadOnlySet<ushort> LungLabels, IReadOnlySet<ushort> HipBoneLabels)
{
    /// <summary>Labels of the arms, cleared for the lateral chest (empty: the arms stay in the beam).</summary>
    public IReadOnlySet<ushort> ArmLabels { get; init; } = new HashSet<ushort>();
}

/// <summary>
/// A real patient's CT as the anatomy (D27, D220): the CT numbers become D218's transport tissues (<see cref="VoxelTissueMap"/>) for the
/// primary and the Monte Carlo alike, and the organ <see cref="Labels"/> give the landmarks (lung lobes, hip bones) and keep enhanced organs
/// soft. No organ doses (the tally classes are the mesh phantom's) and no arm removal for the lateral chest.
/// </summary>
public sealed record CtVoxelAnatomy(Phantoms.Voxel.CtVoxelVolume Volume, Phantoms.Voxel.BodyLabels Labels);

/// <summary>What to image: the mesh <see cref="Anatomy"/>, a <see cref="Voxels"/> anatomy or a <see cref="CtVoxels"/> anatomy (exactly one).</summary>
public sealed record RadiographRequest(AnatomicalPhantom? Anatomy, RadiographView View)
{
    /// <summary>A labelled voxel-grid anatomy, used instead of <see cref="Anatomy"/>.</summary>
    public VoxelAnatomy? Voxels { get; init; }

    /// <summary>A real patient's CT, used instead of <see cref="Anatomy"/>.</summary>
    public CtVoxelAnatomy? CtVoxels { get; init; }

    /// <summary>Chest lesions painted over the mesh anatomy's lungs (D223; supine for the portable chest, erect otherwise); mesh only.</summary>
    public IReadOnlyList<ChestLesion> ChestLesions { get; init; } = [];

    /// <summary>Tubes and catheters in the patient (the anatomy's own LPS frame, D237): on the primary image only (<see cref="DeviceRadiographTracer"/>).</summary>
    public IReadOnlyList<RadiographDevice> Devices { get; init; } = [];

    /// <summary>
    /// The tube's heel effect and focal-spot blur on the primary image (D250, <see cref="TubeEffects"/>); off by default, so the validated
    /// numbers of the phases before it stay as they were. Sim Rad's films turn it on.
    /// </summary>
    public bool TubeEffects { get; init; }

    /// <summary>Flat layers on the patient (defibrillation pads, D247), the anatomy's own LPS frame; primary only.</summary>
    public IReadOnlyList<RadiographPlate> Plates { get; init; } = [];

    /// <summary>Exposure mode; null takes the view's default (portable chest manual, the rest AEC).</summary>
    public ExposureMode? Mode { get; init; }

    /// <summary>Monte Carlo histories for the scatter image (the dose run uses half as many).</summary>
    public long ScatterHistories { get; init; } = 600_000;

    /// <summary>Monte Carlo detector bin edge, mm.</summary>
    public double ScatterBinMm { get; init; } = 4.0;

    /// <summary>Seed of the Monte Carlo and the noise.</summary>
    public ulong Seed { get; init; } = 1;

    /// <summary>Quantum noise on (off gives the expected image, for tests).</summary>
    public bool Noise { get; init; } = true;

    /// <summary>Most threads (≤ 0 = all cores).</summary>
    public int MaxDegreeOfParallelism { get; init; }

    /// <summary>Stage cache for the voxelised anatomy (null = none).</summary>
    public IStageCache? Cache { get; init; }

    /// <summary>Called as each step finishes (name, seconds), for progress and timing reports.</summary>
    public Action<string, double>? StepDone { get; init; }
}

/// <summary>A finished radiograph with its technique and doses.</summary>
public sealed record RadiographResult
{
    public required RadiographView View { get; init; }
    public required ProjectionGeometry Geometry { get; init; }

    /// <summary>Stored image orientation: DICOM Patient Orientation (0020,0020) of the stored images (rows, columns as stored).</summary>
    public required string PatientOrientation { get; init; }

    public required TubeTechnique Technique { get; init; }
    public required ExposureMode Mode { get; init; }
    public required double Mas { get; init; }
    public required bool Grid { get; init; }
    public required int Columns { get; init; }

    /// <summary>Collimated field at the image receptor, mm (width along the stored columns, height along the rows).</summary>
    public required double FieldWidthMm { get; init; }
    public required double FieldHeightMm { get; init; }
    public required int Rows { get; init; }

    /// <summary>For-processing pixels (16-bit, 1 unit = 10 nGy RQA5 receptor kerma), stored orientation.</summary>
    public required ushort[] ForProcessing { get; init; }

    /// <summary>For-presentation pixels (12-bit, MONOCHROME2), stored orientation.</summary>
    public required ushort[] ForPresentation { get; init; }

    public required double ExposureIndex { get; init; }
    public required double TargetExposureIndex { get; init; }
    public required double DeviationIndex { get; init; }

    /// <summary>Incident air kerma free-in-air at the NCRP 172 reference point (23 cm above the patient support), mGy.</summary>
    public required double IncidentAirKermaMGy { get; init; }

    /// <summary>Entrance surface air kerma on the central axis with backscatter (Monte Carlo), mGy.</summary>
    public required double EntranceSurfaceAirKermaMGy { get; init; }

    /// <summary>Kerma-area product, Gy·cm².</summary>
    public required double DapGyCm2 { get; init; }

    /// <summary>Focal spot to the patient's entrance surface on the central axis, mm.</summary>
    public required double SourceToSkinMm { get; init; }

    public required OrganDoseReport OrganDoses { get; init; }

    /// <summary>Scatter-to-primary ratio at the exposure fields (before the detector blur).</summary>
    public required double ScatterToPrimary { get; init; }

    public required long Histories { get; init; }

    /// <summary>Step timings, seconds.</summary>
    public required IReadOnlyDictionary<string, double> Seconds { get; init; }
}

/// <summary>
/// Makes a radiograph of the anatomical phantom (Sim Rad DX): crop and place the anatomy for the view, trace the primary at the panel's
/// pitch, Monte Carlo scatter and dose on a 1 mm voxel grid of the beam's region, set the mAs (manual chart or AEC to the target EI),
/// read out the panel, process for presentation, and compute the dose quantities. Landmarks come from the anatomy: the lungs centre the
/// chest views, the hip bones the pelvis.
/// </summary>
public sealed partial class RadiographPipeline
{
    /// <summary>
    /// Patient surface to sensor for the portable chest, mm: half the DRX Plus 3543C's 1.47 cm thickness (Carestream store page:
    /// 38.35 x 45.95 x 1.47 cm); where the sensor sits inside the housing is not published (generic). The bed is not modelled.
    /// </summary>
    private const double PortableGapMm = 14.7 / 2;

    /// <summary>Wall stand and table: patient surface to sensor, mm (cover, grid and chamber; generic, not published).</summary>
    private const double BuckyGapMm = 60.0;

    /// <summary>Margin of the Monte Carlo grid around the beam's footprint in the patient, mm (generic).</summary>
    private const double ScatterMarginMm = 150.0;

    private readonly PhantomMaterialLibrary _materials;
    private readonly IPhotonTransport? _transport;

    /// <summary>
    /// A pipeline on <paramref name="materials"/> (the built-in library when null) whose Monte Carlo scatter runs on <paramref name="transport"/>
    /// (the operator set's photon transport, the GPU twin when there is one: <see cref="IPhotonTransport.Planar"/>; directly on the CPU when null).
    /// The dose run stays on the CPU.
    /// </summary>
    public RadiographPipeline(PhantomMaterialLibrary? materials = null, IPhotonTransport? transport = null)
    {
        _materials = materials ?? PhantomMaterialLibrary.BuiltIn;
        _transport = transport;
    }

    /// <summary>Default exposure mode of a view (D11, user 2026-12-02: portable chest manual, room views AEC).</summary>
    public static ExposureMode DefaultMode(RadiographView view) => view == RadiographView.ChestApPortable ? ExposureMode.Manual : ExposureMode.Aec;

    /// <summary>Makes the radiograph.</summary>
    public RadiographResult Run(RadiographRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var seconds = new Dictionary<string, double>();
        var sw = Stopwatch.StartNew();
        void Lap(string name) { seconds[name] = sw.Elapsed.TotalSeconds; request.StepDone?.Invoke(name, seconds[name]); sw.Restart(); }

        RadiographView view = request.View;
        ViewSetup setup = Setup(view);
        if ((request.Anatomy is null ? 0 : 1) + (request.Voxels is null ? 0 : 1) + (request.CtVoxels is null ? 0 : 1) != 1)
            throw new ArgumentException("Give exactly one of a mesh anatomy, a voxel anatomy and a CT anatomy.", nameof(request));
        if (request.ChestLesions.Count > 0 && request.Anatomy is null) throw new NotSupportedException("Chest lesions are painted on the mesh anatomy only.");
        Prepared prepared = request.Voxels is { } va ? PrepareVoxels(va, view)
            : request.CtVoxels is { } ca ? PrepareCtVoxels(ca, view, request.MaxDegreeOfParallelism, cancellationToken)
            : PrepareMesh(request.Anatomy!, setup, view, request.ChestLesions, request.Cache, request.MaxDegreeOfParallelism, cancellationToken);
        Lap("compile");
        (Box3 body, Box3 landmark, Box3 rightSide, Box3 leftSide) = (prepared.Body, prepared.Landmark, prepared.Right, prepared.Left);
        if (landmark.IsEmpty) throw new InvalidOperationException($"The anatomy has no landmark structures for {view}.");
        Vec3 centre = (landmark.Min + landmark.Max) * 0.5;
        Vec3 n = setup.BeamDirection;
        // The patient's exit surface along the beam (furthest extent of the body in the beam direction), then the panel behind it.
        double exit = Extent(body, n);
        double entrance = -Extent(body, -n);
        Vec3 onAxis = centre - n * centre.Dot(n);
        Vec3 panelCentre = onAxis + n * (exit + setup.GapMm);
        double sid = setup.Sid.Value;
        var v = new Vec3(0, 0, -1);
        Vec3 u = v.Cross(n);
        double pitch = DxReference.PanelPitchMm.Value;
        int cols = (int)Math.Round(setup.FieldWidthMm / pitch), rows = (int)Math.Round(setup.FieldHeightMm / pitch);
        var g0 = new ProjectionGeometry(panelCentre - n * sid, panelCentre, u, v, pitch, cols, rows);
        g0.Validate();
        // Collimate to the landmarks plus a margin, and centre the panel on the field (the radiographer centres the receptor to the beam).
        (double u0, double u1, double v0, double v1) = ShadowMm(g0, landmark);
        (double panelW, double panelH) = g0.PanelSizeMm;
        double fieldW = Math.Min(panelW, u1 - u0 + 2 * CollimationMarginMm), fieldH = Math.Min(panelH, v1 - v0 + 2 * CollimationMarginMm);
        Vec3 shift = u * ((u0 + u1) / 2) + v * ((v0 + v1) / 2);
        var g = new ProjectionGeometry(g0.Source + shift, g0.PanelCentre + shift, u, v, pitch, cols, rows);
        g.Validate();
        var field = new CollimatedField(fieldW, fieldH);
        IReadOnlyList<ExposureField> fields = setup.Fields;
        if (ReferenceEquals(setup.Fields, ExposureControl.LungFields) && !rightSide.IsEmpty && !leftSide.IsEmpty)
            fields = [Cell(g, rightSide, "Right lung"), Cell(g, leftSide, "Left lung")];

        var technique = new TubeTechnique(setup.Kvp.Value, setup.AnodeAngleDeg, setup.FiltrationAlMm);
        XraySpectrum beam = TubeBeam.PerMasAt1m(technique);
        var front = new List<(PhantomMaterial, double)>();
        if (setup.TableTopAlMm > 0) front.Add((FilterMaterials.Aluminium, setup.TableTopAlMm));
        CsiReceptor receptor = CsiReceptor.Reference(front);
        FocusedLinearGrid? grid = setup.Grid;
        int maxDop = request.MaxDegreeOfParallelism;

        Func<int, double, double>? gridAt = null;
        bool[] inField = FieldMask(g, field);
        if (grid is null) gridAt = (pixel, _) => inField[pixel] ? 1.0 : 0.0;
        else
        {
            // Primary through a focused grid depends on the column (the angle across the strips) and the energy only: tabulate per column and group.
            double[] groupKeV = PrimaryImage.Group(beam, 2.0).Energies;
            var groupOf = new Dictionary<double, int>();
            for (int k = 0; k < groupKeV.Length; k++) groupOf[groupKeV[k]] = k;
            var table = new double[cols * groupKeV.Length];
            Parallel.For(0, cols, c =>
            {
                Vec3 p = g.PixelCentre(c, rows / 2);
                double tan = grid.TanDelta((p - g.Source).Normalized(), (p - g.PanelCentre).Dot(g.U), g.U, g.Normal);
                for (int k = 0; k < groupKeV.Length; k++) table[c * groupKeV.Length + k] = grid.Transmission(tan, groupKeV[k]);
            });
            gridAt = (pixel, keV) => inField[pixel] ? table[(pixel % cols) * groupKeV.Length + groupOf[keV]] : 0.0;
        }
        IRadiographTracer tracer = request.Devices.Count == 0 && request.Plates.Count == 0 ? prepared.Tracer : new DeviceRadiographTracer(prepared.Tracer,
            request.Devices.Select(d => d with { Path = d.Path.Select(q => q + prepared.AnatomyToWorld).ToList() }).ToList(),
            request.Plates.Select(p => p.Moved(prepared.AnatomyToWorld)).ToList());
        Func<int, double, double>? transmission = gridAt;
        if (request.TubeEffects)
        {
            // D250: the heel effect per panel row and energy group, on top of the field (and grid)
            double[] groups = PrimaryImage.Group(beam, 2.0).Energies;
            var groupIndex = new Dictionary<double, int>();
            for (int k = 0; k < groups.Length; k++) groupIndex[groups[k]] = k;
            double[] heel = Physics.Radiography.TubeEffects.HeelTable(g, technique.Kvp, technique.AnodeAngleDeg, groups);
            Func<int, double, double> inner = gridAt ?? ((_, _) => 1.0);
            transmission = (pixel, keV) => inner(pixel, keV) * heel[pixel / cols * groups.Length + groupIndex[keV]];
        }
        PrimarySignal primary = PrimaryImage.Compute(tracer, _materials, g, beam, receptor, groupKeV: 2.0, transmissionAt: transmission,
            maxDegreeOfParallelism: maxDop, cancellationToken: cancellationToken);
        if (request.TubeEffects)
        {
            // D250: focal-spot blur for the patient's middle plane
            double focal = (view == RadiographView.ChestApPortable ? DxReference.MobileFocalSpotMm : DxReference.RoomFocalSpotMm).Value;
            double sourceAlongBeam = g.Source.Dot(n);
            double penumbra = Physics.Radiography.TubeEffects.PenumbraMm(focal, (entrance + exit) / 2 - sourceAlongBeam, sid);
            Physics.Radiography.TubeEffects.BoxBlur(primary.EnergyKeVPerMas, cols, rows, penumbra / pitch);
            Physics.Radiography.TubeEffects.BoxBlur(primary.EnergySquaredPerMas, cols, rows, penumbra / pitch);
        }
        Lap("primary");

        // The Monte Carlo grid: the body within the beam's footprint plus a margin.
        Box3 beamBox = BeamFootprint(g, field, entrance, exit);
        Box3 mcBox = Clip(body, Grow(beamBox, ScatterMarginMm));
        mcBox = new Box3(mcBox.Min - new Vec3(2, 2, 2), mcBox.Max + new Vec3(2, 2, 2));
        TransportGrid tg;
        (int[] VoxelClass, string[] ClassKeys, double[] ClassMass) classes;
        if (prepared.CtTransport is { } ctTransport)
        {
            tg = ctTransport();
            classes = (Enumerable.Repeat(-1, tg.Nx * tg.Ny * tg.Nz).ToArray(), [], []); // no organ classes on a CT anatomy
        }
        else
        {
            VoxelGridGeometry vg = VoxelGridGeometry.Covering(mcBox, 1.0);
            VoxelGrid voxels = prepared.TransportVoxels!(vg);
            tg = TransportGrid.FromVoxels(voxels, _materials);
            classes = OrganDose.Classes(voxels, _materials);
        }
        Lap("voxelise");

        ScatterImage scatter = RadiographMonteCarlo.Scatter(tg, g, beam, receptor, grid, request.ScatterBinMm, request.ScatterHistories, request.Seed,
            maxDop, cancellationToken, field, _transport);
        Lap("scatter");

        // Expected receptor kerma per mAs, then the mAs.
        var detector = FlatPanelDetector.Reference(receptor);
        double perPixel = detector.SignalPerMicroGray * pitch * pitch;
        var kermaPerMas = new float[g.PixelCount];
        var energy1 = new float[g.PixelCount];
        var energy2 = new float[g.PixelCount];
        double sumP = 0, sumS = 0;
        for (int i = 0; i < kermaPerMas.Length; i++)
        {
            double p = primary.EnergyKeVPerMas[i], s = scatter.EnergyKeVPerMas[i];
            kermaPerMas[i] = (float)((p + s) / perPixel);
        }
        ExposureMode mode = request.Mode ?? DefaultMode(view);
        double targetEi = DxReference.TorsoTargetEi.Value;
        double mas = ExposureControl.Mas(mode, kermaPerMas, g, fields, targetEi);
        {
            var pOnly = primary.EnergyKeVPerMas.Select(x => (float)x).ToArray();
            sumP = ExposureControl.MeanOver(pOnly, g, fields);
            sumS = ExposureControl.MeanOver(scatter.EnergyKeVPerMas, g, fields);
        }
        for (int i = 0; i < energy1.Length; i++)
        {
            double p = primary.EnergyKeVPerMas[i], s = scatter.EnergyKeVPerMas[i];
            energy1[i] = (float)((p + s) * mas);
            // Scatter's second moment from the local primary mean energy per unit signal (the scatter spectrum is softer: small underestimate).
            double ratio = p > 0 ? primary.EnergySquaredPerMas[i] / p : 0.0;
            energy2[i] = (float)((primary.EnergySquaredPerMas[i] + s * ratio) * mas);
        }
        float[] kerma = detector.Read(cols, rows, energy1, energy2, request.Noise, request.Seed, maxDop, cancellationToken);
        double ei = ExposureControl.ExposureIndex(kerma, g, fields);
        Lap("detector");

        // Dose: incident air kerma at the NCRP reference point, DAP, Monte Carlo organ doses and entrance surface air kerma.
        double kerma1m = TubeBeam.AirKermaMicroGray(beam) * mas; // µGy at 1 m, before air
        // The patient lies (or stands) against the support at the exit surface; NCRP 172's point is 23 cm above it, towards the tube.
        double sourceAlong = g.Source.Dot(n);
        double refDistance = exit - DxReference.NcrpReferenceHeightMm.Value - sourceAlong;
        double incident = AirKermaAt(beam, refDistance) * mas / 1000.0;
        double area1mCm2 = field.WidthMm * field.HeightMm * (1000.0 / sid) * (1000.0 / sid) / 100.0;
        double dap = kerma1m * 1e-6 * area1mCm2;
        double sourceToSkin = entrance - sourceAlong;
        (int[] voxelClass, string[] classKeys, double[] classMass) = classes;
        Vec3 skin = g.PanelCentre - n * (g.PanelCentre.Dot(n) - entrance + 3.0); // 3 mm in front of the entrance surface, on the central ray
        var cavity = new AirCavity("entrance", skin.X, skin.Y, 5.0, skin.Z - 5.0, skin.Z + 5.0); // scored by track length: orientation does not matter
        ClassDoseResult dose = RadiographMonteCarlo.Dose(tg, g, beam, voxelClass, classKeys.Length, cavity, Math.Max(1, request.ScatterHistories / 2),
            request.Seed + 1, maxDop, cancellationToken, field);
        OrganDoseReport organs = OrganDose.Compute(classKeys, dose.ClassKeVPerMas.Select(e => e * mas).ToArray(), classMass);
        double esak = dose.CavityMicroGrayPerMas * mas / 1000.0;
        Lap("dose");

        // Store in the conventional display orientation.
        bool mirror = setup.MirrorColumns;
        float[] stored = mirror ? Mirror(kerma, cols, rows) : kerma;
        bool[] anatomyMask = AnatomyMask(primary, cols, rows, mirror);
        bool[] storedField = mirror ? MirrorMask(inField, cols, rows) : inField;
        for (int i = 0; i < anatomyMask.Length; i++) anatomyMask[i] &= storedField[i];
        ushort[] presentation = RadiographProcessing.ForPresentation(stored, cols, rows, pitch, ProcessingSettings.Default, anatomyMask, maxDop, cancellationToken);
        for (int i = 0; i < presentation.Length; i++) if (!storedField[i]) presentation[i] = 0; // shuttered outside the collimated field
        Lap("processing");

        return new RadiographResult
        {
            View = view, Geometry = g, PatientOrientation = setup.PatientOrientation, Technique = technique, Mode = mode, Mas = mas, Grid = grid is not null,
            Columns = cols, Rows = rows, FieldWidthMm = field.WidthMm, FieldHeightMm = field.HeightMm, ForProcessing = RadiographProcessing.ForProcessing(stored), ForPresentation = presentation,
            ExposureIndex = ei, TargetExposureIndex = targetEi, DeviationIndex = ExposureControl.DeviationIndex(ei, targetEi),
            IncidentAirKermaMGy = incident, EntranceSurfaceAirKermaMGy = esak, DapGyCm2 = dap, SourceToSkinMm = sourceToSkin, OrganDoses = organs,
            ScatterToPrimary = sumP > 0 ? sumS / sumP : 0, Histories = scatter.Histories + dose.Histories, Seconds = seconds,
        };
    }

    /// <summary>
    /// The anatomy's extents, landmarks, primary tracer and Monte Carlo voxels, whichever form it came in: a grid of the beam's region
    /// (<see cref="TransportVoxels"/>) or, for a CT anatomy, the whole body's transport grid (<see cref="CtTransport"/>).
    /// </summary>
    private sealed record Prepared(Box3 Body, Box3 Landmark, Box3 Right, Box3 Left, IRadiographTracer Tracer, Func<VoxelGridGeometry, VoxelGrid>? TransportVoxels)
    {
        public Func<TransportGrid>? CtTransport { get; init; }

        /// <summary>What to add to an anatomy point (LPS) to put it in the radiograph's frame: the mesh crop's centre taken off; 0 for a CT anatomy.</summary>
        public Vec3 AnatomyToWorld { get; init; }
    }

    private static Prepared PrepareMesh(AnatomicalPhantom anatomy, ViewSetup setup, RadiographView view, IReadOnlyList<ChestLesion> lesions, IStageCache? cache,
        int maxDop, CancellationToken ct)
    {
        (double zLo, double zHi) = setup.AnatomyZRange(anatomy);
        PhantomDefinition crop = AnatomicalPhantoms.ToPhantomDefinition(anatomy, zLo, zHi);
        if (view == RadiographView.ChestLateral) crop = WithoutArms(crop, anatomy);
        if (lesions.Count > 0) crop = ChestLesions.Apply(crop, anatomy, lesions, supine: view == RadiographView.ChestApPortable);
        CompiledPhantom compiled = CompiledPhantom.Compile(crop, PhantomPlacement.Default);
        Box3 body = Box3.Empty, landmark = Box3.Empty, rightSide = Box3.Empty, leftSide = Box3.Empty;
        foreach (CompiledRegion r in compiled.ByPriority)
        {
            if (r.Bounds.IsEmpty) continue;
            body = body.Union(r.Bounds);
            string id = compiled.Labels[r.Label].RegionId;
            if (id.Length < 2 || id[0] != 's' || !int.TryParse(id.AsSpan(1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int index))
                continue; // a lesion region (D223), not a structure
            AnatomyStructure s = anatomy.Structures[index];
            if (!setup.IsLandmark(s)) continue;
            landmark = landmark.Union(r.Bounds);
            if (r.Bounds.Min.X + r.Bounds.Max.X < 0) rightSide = rightSide.Union(r.Bounds); // LPS: −x is the patient's right
            else leftSide = leftSide.Union(r.Bounds);
        }
        return new Prepared(body, landmark, rightSide, leftSide, new RadiographTracer(compiled), vg => Voxelise(compiled, crop, vg, cache, maxDop, ct))
        {
            AnatomyToWorld = Vec3.Zero - AnatomicalPhantoms.CropCentre(anatomy, zLo, zHi),
        };
    }

    /// <summary>
    /// A voxel anatomy: extents and landmarks from the label bounding boxes (each landmark label goes to the patient's right or left
    /// by its box centre), the primary traced through the grid itself, and the Monte Carlo grid resampled from it (nearest
    /// neighbour; transport takes each label's density, so a per-voxel density volume only reaches the primary).
    /// </summary>
    private static Prepared PrepareVoxels(VoxelAnatomy anatomy, RadiographView view)
    {
        VoxelGrid grid = view == RadiographView.ChestLateral && anatomy.ArmLabels.Count > 0 ? anatomy.Grid.WithLabelsCleared(anatomy.ArmLabels) : anatomy.Grid;
        IReadOnlySet<ushort> landmarkLabels = view == RadiographView.PelvisAp ? anatomy.HipBoneLabels : anatomy.LungLabels;
        VoxelGridGeometry g = grid.Geometry;
        int labelCount = grid.LabelTable.Count;
        var min = new (int I, int J, int K)[labelCount];
        var max = new (int I, int J, int K)[labelCount];
        var seen = new bool[labelCount];
        ReadOnlySpan<ushort> labels = grid.Labels;
        for (int k = 0; k < g.Nz; k++)
            for (int j = 0; j < g.Ny; j++)
                for (int i = 0; i < g.Nx; i++)
                {
                    ushort l = labels[g.Index(i, j, k)];
                    if (l == 0) continue;
                    if (!seen[l]) { seen[l] = true; min[l] = max[l] = (i, j, k); continue; }
                    min[l] = (Math.Min(min[l].I, i), Math.Min(min[l].J, j), Math.Min(min[l].K, k));
                    max[l] = (Math.Max(max[l].I, i), Math.Max(max[l].J, j), Math.Max(max[l].K, k));
                }
        Box3 BoxOf(int l)
        {
            Vec3 half = g.SpacingMm * 0.5;
            return new Box3(g.VoxelCentre(min[l].I, min[l].J, min[l].K) - half, g.VoxelCentre(max[l].I, max[l].J, max[l].K) + half);
        }
        Box3 body = Box3.Empty, landmark = Box3.Empty, rightSide = Box3.Empty, leftSide = Box3.Empty;
        for (int l = 1; l < labelCount; l++)
        {
            if (!seen[l]) continue;
            Box3 b = BoxOf(l);
            body = body.Union(b);
            if (!landmarkLabels.Contains((ushort)l)) continue;
            landmark = landmark.Union(b);
            if (b.Min.X + b.Max.X < 0) rightSide = rightSide.Union(b);
            else leftSide = leftSide.Union(b);
        }
        return new Prepared(body, landmark, rightSide, leftSide, new VoxelRadiographTracer(grid), vg => grid.Resampled(vg));
    }

    /// <summary>Free-in-air kerma (µGy per mAs) at <paramref name="distanceMm"/> from the focal spot, through the air on the way.</summary>
    private static double AirKermaAt(XraySpectrum perMasAt1m, double distanceMm) =>
        TubeBeam.AirKermaMicroGray(TubeBeam.ThroughAir(perMasAt1m, distanceMm)) * (1000.0 / distanceMm) * (1000.0 / distanceMm);

    private static VoxelGrid Voxelise(CompiledPhantom compiled, PhantomDefinition crop, VoxelGridGeometry vg, IStageCache? cache, int maxDop, CancellationToken ct)
    {
        string? key = null;
        if (cache is not null)
        {
            key = new StageKey("anatomy-voxels").Add("phantom", crop.Key).Add("version", crop.Version).Add("regions", crop.AllRegions.Count())
                .Add("origin", FormattableString.Invariant($"{vg.OriginMm.X:R},{vg.OriginMm.Y:R},{vg.OriginMm.Z:R}")).Add("spacing", vg.SpacingMm.X)
                .Add("size", $"{vg.Nx}x{vg.Ny}x{vg.Nz}").Add("sub", 2L).Hash();
            if (cache.TryGet(key, out object? hit) && hit is VoxelGrid cached) return cached;
        }
        VoxelGrid made = new AnatomyVoxeliser(compiled, vg).Build(maxDop, ct);
        if (cache is not null && key is not null) cache.Set(key, made);
        return made;
    }

    /// <summary>Pixels behind the patient (primary well below the open field), for the presentation window.</summary>
    private static bool[] AnatomyMask(PrimarySignal p, int cols, int rows, bool mirror)
    {
        float max = p.EnergyKeVPerMas.Max();
        var m = new bool[p.EnergyKeVPerMas.Length];
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
                m[r * cols + (mirror ? cols - 1 - c : c)] = p.EnergyKeVPerMas[r * cols + c] < 0.5f * max;
        return m;
    }

    private static bool[] MirrorMask(bool[] a, int cols, int rows)
    {
        var o = new bool[a.Length];
        for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++) o[r * cols + c] = a[r * cols + cols - 1 - c];
        return o;
    }

    private static float[] Mirror(float[] a, int cols, int rows)
    {
        var o = new float[a.Length];
        for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++) o[r * cols + c] = a[r * cols + cols - 1 - c];
        return o;
    }

    private static double Extent(Box3 b, Vec3 n) =>
        Math.Max(b.Min.X * n.X, b.Max.X * n.X) + Math.Max(b.Min.Y * n.Y, b.Max.Y * n.Y) + Math.Max(b.Min.Z * n.Z, b.Max.Z * n.Z);

    /// <summary>Collimation margin around the landmarks' shadow on the panel, mm (generic: "include the whole organ with a small border").</summary>
    private const double CollimationMarginMm = 30.0;

    /// <summary>The shadow of <paramref name="box"/> on the panel of <paramref name="g"/>: (u0, u1, v0, v1) in mm from the panel centre.</summary>
    private static (double, double, double, double) ShadowMm(ProjectionGeometry g, Box3 box)
    {
        double u0 = double.PositiveInfinity, u1 = double.NegativeInfinity, v0 = double.PositiveInfinity, v1 = double.NegativeInfinity;
        for (int k = 0; k < 8; k++)
        {
            var corner = new Vec3((k & 1) == 0 ? box.Min.X : box.Max.X, (k & 2) == 0 ? box.Min.Y : box.Max.Y, (k & 4) == 0 ? box.Min.Z : box.Max.Z);
            if (g.ProjectToPixels(corner) is not { } p) continue;
            double um = (p.Column - (g.Columns - 1) / 2.0) * g.PitchMm, vm = (p.Row - (g.Rows - 1) / 2.0) * g.PitchMm;
            u0 = Math.Min(u0, um); u1 = Math.Max(u1, um); v0 = Math.Min(v0, vm); v1 = Math.Max(v1, vm);
        }
        return (u0, u1, v0, v1);
    }

    /// <summary>A 60 × 60 mm AEC cell over the centre of the shadow of <paramref name="box"/> (generic size).</summary>
    private static ExposureField Cell(ProjectionGeometry g, Box3 box, string name)
    {
        (double u0, double u1, double v0, double v1) = ShadowMm(g, box);
        return new ExposureField(name, (u0 + u1) / 2, (v0 + v1) / 2, 60, 60);
    }

    /// <summary>Pixels inside the collimated field (centred on the panel).</summary>
    private static bool[] FieldMask(ProjectionGeometry g, CollimatedField f)
    {
        var m = new bool[g.PixelCount];
        for (int r = 0; r < g.Rows; r++)
            for (int c = 0; c < g.Columns; c++)
            {
                double um = (c - (g.Columns - 1) / 2.0) * g.PitchMm, vm = (r - (g.Rows - 1) / 2.0) * g.PitchMm;
                m[r * g.Columns + c] = Math.Abs(um) <= f.WidthMm / 2 && Math.Abs(vm) <= f.HeightMm / 2;
            }
        return m;
    }

    /// <summary>Bounding box of the beam (source → field corners) between the patient's entrance and exit planes along the beam.</summary>
    private static Box3 BeamFootprint(ProjectionGeometry g, CollimatedField f, double entrance, double exit)
    {
        Box3 b = Box3.Empty;
        Vec3 n = g.Normal;
        foreach ((double cu, double cv) in new[] { (-1.0, -1.0), (1.0, -1.0), (-1.0, 1.0), (1.0, 1.0) })
        {
            Vec3 corner = g.PanelCentre + g.U * (cu * f.WidthMm / 2) + g.V * (cv * f.HeightMm / 2), d = corner - g.Source;
            foreach (double plane in new[] { entrance, exit })
            {
                double t = (plane - g.Source.Dot(n)) / d.Dot(n);
                Vec3 p = g.Source + d * t;
                b = b.Union(new Box3(p, p));
            }
        }
        return b;
    }

    private static Box3 Grow(Box3 b, double mm) => new(b.Min - new Vec3(mm, mm, mm), b.Max + new Vec3(mm, mm, mm));

    private static Box3 Clip(Box3 a, Box3 b) => new(new Vec3(Math.Max(a.Min.X, b.Min.X), Math.Max(a.Min.Y, b.Min.Y), Math.Max(a.Min.Z, b.Min.Z)),
        new Vec3(Math.Min(a.Max.X, b.Max.X), Math.Min(a.Max.Y, b.Max.Y), Math.Min(a.Max.Z, b.Max.Z)));

    /// <summary>
    /// The crop with the arms cut away (lateral chest: the patient raises the arms, which the atlas cannot do): every region is intersected
    /// with a slab |x| ≤ the rib cage's half-width plus 35 mm of chest wall (generic margin), in the phantom frame.
    /// </summary>
    private static PhantomDefinition WithoutArms(PhantomDefinition crop, AnatomicalPhantom anatomy)
    {
        CompiledPhantom c = CompiledPhantom.Compile(crop, PhantomPlacement.Default);
        double half = 0;
        foreach (CompiledRegion r in c.ByPriority)
        {
            AnatomyStructure s = anatomy.Structures[int.Parse(c.Labels[r.Label].RegionId[1..], System.Globalization.CultureInfo.InvariantCulture)];
            if (s.Name.Contains("rib", StringComparison.OrdinalIgnoreCase) && !s.Name.Contains("cartilage", StringComparison.OrdinalIgnoreCase))
                half = Math.Max(half, Math.Max(Math.Abs(r.Bounds.Min.X), Math.Abs(r.Bounds.Max.X)));
        }
        if (half <= 0) return crop;
        half += 35.0;
        var slab = new BoxSpec(new Vec3(2 * half, 4000, 4000));
        var regions = crop.AllRegions.Select(r => r with { Solid = new IntersectionSpec(r.Solid, slab) }).ToList();
        return crop with { Key = crop.Key + "-noarms", Modules = [new PhantomModule("anatomy", regions)] };
    }

    // ---- Views ----

    private sealed record ViewSetup(
        Vec3 BeamDirection, CitedValue Sid, CitedValue Kvp, double AnodeAngleDeg, double FiltrationAlMm, double TableTopAlMm, FocusedLinearGrid? Grid,
        double GapMm, double FieldWidthMm, double FieldHeightMm, IReadOnlyList<ExposureField> Fields, string PatientOrientation, bool MirrorColumns,
        Func<AnatomyStructure, bool> IsLandmark, Func<AnatomicalPhantom, (double, double)> AnatomyZRange);

    private static bool IsLung(AnatomyStructure s) => s.TissueKey == "lung";

    private static bool IsHipBone(AnatomyStructure s) => s.Name.Contains("hip bone", StringComparison.OrdinalIgnoreCase)
                                                         || s.Name.Contains("coxal", StringComparison.OrdinalIgnoreCase);

    private static (double, double) AroundStructures(AnatomicalPhantom a, Func<AnatomyStructure, bool> pick, double marginMm)
    {
        double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
        foreach (AnatomyStructure s in a.Structures.Where(pick)) { lo = Math.Min(lo, s.Bounds.Min.Z); hi = Math.Max(hi, s.Bounds.Max.Z); }
        if (!double.IsFinite(lo)) throw new InvalidOperationException("The anatomy lacks the view's landmark structures.");
        return (lo - marginMm, hi + marginMm);
    }

    private static ViewSetup Setup(RadiographView view)
    {
        double mobileFilter = DxReference.MobileTubeInherentAlMm.Value + DxReference.MobileCollimatorAlMm.Value;
        double roomFilter = DxReference.RoomTubeInherentAlMm.Value + DxReference.RoomCollimatorAlMm.Value;
        double w = DxReference.PanelWidthMm.Value, h = DxReference.PanelHeightMm.Value;
        var wallGrid = new FocusedLinearGrid(DxReference.WallGridRatio.Value, DxReference.WallGridLinesPerCm.Value, DxReference.TableGridStripMm.Value,
            DxReference.WallGridFocusMm.Value);
        return view switch
        {
            RadiographView.ChestApPortable => new(new Vec3(0, 1, 0), DxReference.ChestSidMm, DxReference.ChestKvp, DxReference.MobileAnodeAngleDeg.Value,
                mobileFilter, 0, null, PortableGapMm, w, h, ExposureControl.LungFields, "L\\F", false, IsLung, a => AroundStructures(a, IsLung, 250)),
            RadiographView.ChestPa => new(new Vec3(0, -1, 0), DxReference.ChestSidMm, DxReference.WallChestKvp, DxReference.RoomAnodeAngleDeg.Value,
                roomFilter, 0, wallGrid, BuckyGapMm, w, h, ExposureControl.LungFields, "L\\F", true, IsLung, a => AroundStructures(a, IsLung, 250)),
            RadiographView.ChestLateral => new(new Vec3(1, 0, 0), DxReference.ChestSidMm, DxReference.WallChestKvp, DxReference.RoomAnodeAngleDeg.Value,
                roomFilter, 0, wallGrid, BuckyGapMm, w, h, ExposureControl.CentreField, "P\\F", true, IsLung, a => AroundStructures(a, IsLung, 250)),
            RadiographView.PelvisAp => new(new Vec3(0, 1, 0), DxReference.PelvisSidMm, DxReference.PelvisKvp, DxReference.RoomAnodeAngleDeg.Value,
                roomFilter, DxReference.TableTopAlMm.Value, FocusedLinearGrid.TableGrid, BuckyGapMm, h, w, ExposureControl.CentreField, "L\\F", false,
                IsHipBone, a => AroundStructures(a, IsHipBone, 250)),
            _ => throw new ArgumentOutOfRangeException(nameof(view), view, "Unknown view."),
        };
    }
}
