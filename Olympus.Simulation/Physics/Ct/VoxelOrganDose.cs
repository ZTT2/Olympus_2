using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Reference;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>Settings of a voxel phantom's organ-dose run (<see cref="VoxelOrganDose"/>).</summary>
public sealed record VoxelDoseOptions
{
    /// <summary>Transport voxel edge, mm (organ doses are means over whole organs: 3 mm is ample).</summary>
    public double VoxelMm { get; init; } = 3.0;

    /// <summary>Batches per axial rotation (each of <see cref="DoseSimulationOptions.HistoriesPerBatch"/> histories).</summary>
    public int BatchesPerRotation { get; init; } = 16;

    /// <summary>Random seed.</summary>
    public ulong Seed { get; init; } = 1;

    /// <summary>Spectrum bins across the fan (bowtie hardening).</summary>
    public int SpectrumBins { get; init; } = 48;

    /// <summary>Transport settings (batch size, cut-off, threads).</summary>
    public DoseSimulationOptions Transport { get; init; } = new();

    /// <summary>The body's iodine (a contrast phase, D217); null = none (the CT numbers are then read as tissue alone).</summary>
    public IodineMap? Iodine { get; init; }
}

/// <summary>The mean absorbed dose of one organ (labels' classes) with its Monte Carlo standard error and masses.</summary>
/// <param name="Organ">The organ's name.</param>
/// <param name="DoseMGy">Mean absorbed dose, mGy (energy over <paramref name="DoseMassG"/>).</param>
/// <param name="StandardErrorMGy">Monte Carlo standard error of <paramref name="DoseMGy"/>.</param>
/// <param name="ImagedMassG">The organ's mass inside the phantom, g.</param>
/// <param name="DoseMassG">The mass the energy is divided by: the imaged mass, or a reference whole-organ mass for an organ the phantom cuts off.</param>
public sealed record VoxelOrganDoseValue(string Organ, double DoseMGy, double StandardErrorMGy, double ImagedMassG, double DoseMassG);

/// <summary>One ICRP 103 tissue of the effective dose: its weighting factor, dose and how the dose was found.</summary>
public sealed record VoxelTissueDose(string Tissue, double WeightingFactor, double DoseMGy, string Basis);

/// <summary>A voxel phantom scan's organ doses, effective dose and the CTDIvol/DLP of the same technique.</summary>
public sealed record VoxelDoseReport(IReadOnlyList<VoxelOrganDoseValue> Organs, IReadOnlyList<VoxelTissueDose> Tissues, double EffectiveDoseMSv,
    double CtdiVolMGy, double DlpMGyCm, double ScanLengthMm, int Rotations, long Histories)
{
    /// <summary>The organ named <paramref name="organ"/>.</summary>
    public VoxelOrganDoseValue this[string organ] => Organs.First(o => string.Equals(o.Organ, organ, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Organ doses of a CT scan of a labelled voxel body (D218): the body's transport grid (<see cref="TransportGrid.FromCtVoxels"/>, labels
/// telling organs from bone) irradiated by contiguous axial rotations of the unit's beam (<see cref="CtdiDose.Source"/>, full collimation
/// NT, pitch 1) over the scanned range, primary and scatter on <see cref="DoseSimulation"/>; the energy left in each organ's voxels (its
/// class at the voxel centre) over its mass, scaled to the mAs per rotation with the same normalisation as <see cref="CtdiDose"/>.
/// Red marrow: each marrow-bearing bone's dose times the soft-tissue to voxel μen/ρ ratio at <see cref="MarrowRatioKeV"/> (the
/// marrow is soft tissue inside the bone; a kerma-ratio approximation), weighted by the adult male red-marrow fractions of
/// <see cref="MarrowFractions"/> (bones outside the phantom count 0). Lungs, muscle and skin, which the body phantom cuts off, divide their
/// energy by the ICRP 89 reference male mass when the phantom holds less. Testes and breast are not labelled: their dose is that of the
/// soft tissue where they lie (<see cref="TestesHalfWidthMm"/>, <see cref="BreastDepthMm"/> and their neighbours), when the phantom reaches there. Effective dose:
/// ICRP 103 tissue weighting factors (Table 3), male remainder tissues present in the phantom. No electron transport.
/// </summary>
public static class VoxelOrganDose
{
    /// <summary>Source of the tissue weighting factors.</summary>
    public const string WeightsSource = "ICRP Publication 103 (2007), Table 3";

    /// <summary>Source of the red-marrow fractions.</summary>
    public const string MarrowSource = "UF/NCI 50th-percentile adult male hybrid phantom red bone marrow weight fractions, J Appl Clin Med Phys 2010;11(2):181-197";

    /// <summary>Energy of the marrow's soft-tissue to bone-voxel μen/ρ ratio, keV (about the mean energy of a 120 kV beam inside a body).</summary>
    public const double MarrowRatioKeV = 60.0;

    /// <summary>ICRP 89 reference adult male masses, g, of the organs the body phantom cuts off.</summary>
    public const double ReferenceLungMassG = 1200.0, ReferenceMuscleMassG = 29000.0, ReferenceSkinMassG = 3300.0;

    /// <summary>The labelled organs: name and the TotalSegmentator classes that make it.</summary>
    public static IReadOnlyList<(string Organ, string[] Classes)> LabelledOrgans { get; } =
    [
        ("Liver", ["liver"]), ("Spleen", ["spleen"]), ("Kidneys", ["kidney_left", "kidney_right", "kidney_cyst_left", "kidney_cyst_right"]),
        ("Stomach", ["stomach"]), ("Colon", ["colon"]), ("Bladder", ["urinary_bladder"]), ("Small intestine", ["small_bowel", "duodenum"]),
        ("Pancreas", ["pancreas"]), ("Gallbladder", ["gallbladder"]), ("Adrenals", ["adrenal_gland_left", "adrenal_gland_right"]),
        ("Prostate", ["prostate"]), ("Oesophagus", ["esophagus"]), ("Heart", ["heart"]), ("Thyroid", ["thyroid_gland"]),
        ("Lungs", ["lung_upper_lobe_left", "lung_lower_lobe_left", "lung_upper_lobe_right", "lung_middle_lobe_right", "lung_lower_lobe_right"]),
        ("Muscle", ["gluteus_maximus_left", "gluteus_maximus_right", "gluteus_medius_left", "gluteus_medius_right", "gluteus_minimus_left",
            "gluteus_minimus_right", "iliopsoas_left", "iliopsoas_right", "autochthon_left", "autochthon_right"]),
    ];

    /// <summary>The marrow-bearing bones: name, adult male red-marrow fraction (<see cref="MarrowSource"/>) and the class-name prefixes that make it.</summary>
    public static IReadOnlyList<(string Bone, double Fraction, string[] Prefixes)> MarrowFractions { get; } =
    [
        ("Cranium", 0.049, ["skull"]), ("Scapulae", 0.091, ["scapula_"]), ("Clavicles", 0.011, ["clavicula_"]), ("Sternum", 0.026, ["sternum"]),
        ("Ribs", 0.102, ["rib_"]), ("Cervical vertebrae", 0.032, ["vertebrae_C"]), ("Thoracic vertebrae", 0.130, ["vertebrae_T"]),
        ("Lumbar vertebrae", 0.130, ["vertebrae_L"]), ("Sacrum", 0.081, ["sacrum", "vertebrae_S"]), ("Os coxae", 0.265, ["hip_"]),
        ("Femora (proximal)", 0.045, ["femur_"]), ("Humeri (proximal)", 0.031, ["humerus_"]),
    ];

    /// <summary>
    /// Where the testes lie, relative to the pubic symphysis (the lowest, most anterior hip-bone voxels near the midline), phantom frame,
    /// mm: within 25 mm of the midline, 0-60 mm anterior of the symphysis, 25-85 mm below it (an adult male's scrotum).
    /// </summary>
    public const double TestesHalfWidthMm = 25.0, TestesAnteriorMm = 60.0, TestesBelowFromMm = 25.0, TestesBelowToMm = 85.0;

    /// <summary>
    /// Where breast tissue lies (a male's): soft tissue within 40 mm under the anterior skin, 30-130 mm either side of the midline, at the
    /// heights of the lungs' lower lobes' upper half (phantom frame).
    /// </summary>
    public const double BreastDepthMm = 40.0, BreastInnerMm = 30.0, BreastOuterMm = 130.0;

    /// <summary>mGy per keV/g.</summary>
    private const double MGyPerKeVPerGram = CtdiDose.MGyPerKeVPerGram;

    /// <summary>
    /// The organ doses of a scan of <paramref name="body"/> (placed by <paramref name="phantomToScanner"/>, labelled by
    /// <paramref name="labels"/>) from scanner z <paramref name="zStartMm"/> to <paramref name="zEndMm"/> with <paramref name="beam"/>,
    /// total collimation <paramref name="totalCollimationMm"/> and <paramref name="mAsPerRotation"/>; <paramref name="ctdiwMGyPerMas"/>
    /// (the unit's CTDIw,32 per mAs, <see cref="CtdiDose.Measure"/>) gives the CTDIvol and DLP of the same technique.
    /// </summary>
    public static VoxelDoseReport Run(CtVoxelVolume body, BodyLabels labels, Transform3 phantomToScanner, CtBeam beam, double totalCollimationMm,
        double mAsPerRotation, double zStartMm, double zEndMm, double ctdiwMGyPerMas, VoxelDoseOptions? options = null, IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(beam);
        if (!(totalCollimationMm > 0) || !(mAsPerRotation > 0) || !(zEndMm > zStartMm))
            throw new ArgumentOutOfRangeException(nameof(totalCollimationMm), "Collimation, mAs and the scan length must be positive.");
        VoxelDoseOptions o = options ?? new VoxelDoseOptions();
        TransportGrid grid = TransportGrid.FromCtVoxels(body, phantomToScanner, o.VoxelMm, new VoxelTissueOptions { Labels = labels, Iodine = o.Iodine },
            o.Transport.MaxDegreeOfParallelism, cancellationToken);
        Regions regions = Classify(grid, body, labels, phantomToScanner);
        int organs = regions.Names.Count;
        // the scan: contiguous rotations of NT centred on the range
        int rotations = Math.Max(1, (int)Math.Ceiling((zEndMm - zStartMm) / totalCollimationMm - 1e-9));
        double first = (zStartMm + zEndMm) / 2 - (rotations - 1) * totalCollimationMm / 2;
        double radius = new[] { grid.MinCornerMm, grid.MaxCornerMm }.SelectMany(a => new[] { grid.MinCornerMm, grid.MaxCornerMm }, (a, b) => Math.Sqrt(a.X * a.X + b.Y * b.Y)).Max();
        (ScatterSource source, double perSr) = CtdiDose.Source(beam, totalCollimationMm, radius, o.SpectrumBins);
        var energy = new double[organs];
        var variance = new double[organs];
        long histories = 0;
        for (int r = 0; r < rotations; r++)
        {
            TransportGrid placed = grid.ShiftedZ(-(first + r * totalCollimationMm));
            var run = new DoseSimulation(placed, source, o.Transport);
            var sum = new double[organs];
            var squares = new double[organs];
            long n = 0;
            int batches = Math.Max(2, o.BatchesPerRotation);
            run.Run(o.Seed, 100 + r, batches, () => new OrganTally(regions.VoxelOrgan, regions.Factor, organs), t =>
            {
                for (int k = 0; k < organs; k++)
                {
                    double perHistory = t.Energy[k] / t.Histories;
                    sum[k] += t.Energy[k];
                    squares[k] += perHistory * perHistory;
                }
                n += t.Histories;
            }, null, cancellationToken);
            for (int k = 0; k < organs; k++)
            {
                double mean = sum[k] / n, meanSq = squares[k] / batches;
                energy[k] += mean * perSr;
                variance[k] += Math.Max(0.0, meanSq - mean * mean) / (batches - 1) * perSr * perSr;
            }
            histories += n;
            progress?.Report((r + 1.0) / rotations);
        }
        // keV per mAs → mGy at the technique
        double Dose(int k, double massG) => massG > 0 ? energy[k] * mAsPerRotation * MGyPerKeVPerGram / massG : 0.0;
        double Se(int k, double massG) => massG > 0 ? Math.Sqrt(variance[k]) * mAsPerRotation * MGyPerKeVPerGram / massG : 0.0;
        var values = new List<VoxelOrganDoseValue>();
        for (int k = 0; k < organs; k++)
        {
            double doseMass = Math.Max(regions.Mass[k], regions.ReferenceMass[k]);
            values.Add(new VoxelOrganDoseValue(regions.Names[k], Dose(k, doseMass), Se(k, doseMass), regions.Mass[k], doseMass));
        }
        double scanMm = rotations * totalCollimationMm, ctdiVol = ctdiwMGyPerMas * mAsPerRotation;
        (IReadOnlyList<VoxelTissueDose> tissues, double effective) = Effective(values);
        return new VoxelDoseReport(values, tissues, effective, ctdiVol, Ctdi.Dlp(ctdiVol, scanMm), scanMm, rotations, histories);
    }

    /// <summary>The ICRP 103 tissues and effective dose from the organ doses (<see cref="Run"/>'s list).</summary>
    public static (IReadOnlyList<VoxelTissueDose> Tissues, double EffectiveMSv) Effective(IReadOnlyList<VoxelOrganDoseValue> organs)
    {
        ArgumentNullException.ThrowIfNull(organs);
        double D(string name) => organs.FirstOrDefault(o => o.Organ == name)?.DoseMGy ?? 0.0;
        bool Has(string name) => organs.Any(o => o.Organ == name && o.ImagedMassG > 0);
        double marrow = MarrowFractions.Sum(b => b.Fraction * D("Marrow: " + b.Bone)) / MarrowFractions.Sum(b => b.Fraction);
        var list = new List<VoxelTissueDose>
        {
            new("Red bone marrow", 0.12, marrow, "marrow fractions of the bones in the phantom (others 0); soft-tissue/bone μen ratio"),
            new("Colon", 0.12, D("Colon"), "labelled"),
            new("Lung", 0.12, D("Lungs"), "labelled, over the reference lung mass when cut off"),
            new("Stomach", 0.12, D("Stomach"), "labelled"),
            new("Breast", 0.12, D("Breast"), Has("Breast") ? "anterior chest soft tissue (male)" : "outside the phantom: 0"),
            new("Gonads", 0.08, D("Testes"), Has("Testes") ? "soft tissue below the symphysis (male)" : "outside the phantom: 0"),
            new("Bladder", 0.04, D("Bladder"), "labelled"),
            new("Oesophagus", 0.04, D("Oesophagus"), "labelled"),
            new("Liver", 0.04, D("Liver"), "labelled"),
            new("Thyroid", 0.04, D("Thyroid"), Has("Thyroid") ? "labelled" : "outside the phantom: 0"),
            new("Bone surface", 0.01, marrow, "as red marrow"),
            new("Brain", 0.01, 0.0, "outside the phantom: 0"),
            new("Salivary glands", 0.01, 0.0, "outside the phantom: 0"),
            new("Skin", 0.01, D("Skin"), "outer 3 mm of the phantom over the reference skin mass"),
        };
        string[] remainder = ["Adrenals", "Gallbladder", "Heart", "Kidneys", "Muscle", "Pancreas", "Prostate", "Small intestine", "Spleen"];
        string[] present = remainder.Where(Has).ToArray();
        double rest = present.Length > 0 ? present.Average(D) : 0.0;
        list.Add(new VoxelTissueDose($"Remainder ({present.Length} of 13 male tissues)", 0.12, rest, string.Join(", ", present)));
        return (list, list.Sum(t => t.WeightingFactor * t.DoseMGy));
    }

    /// <summary>The organ of every transport voxel (−1 none), the energy factor per voxel (null = 1), names, masses and reference masses.</summary>
    private sealed record Regions(int[] VoxelOrgan, float[] Factor, IReadOnlyList<string> Names, double[] Mass, double[] ReferenceMass);

    /// <summary>Assigns each voxel of <paramref name="grid"/> its organ by the label at its centre (and the testes, breast and skin regions).</summary>
    private static Regions Classify(TransportGrid grid, CtVoxelVolume body, BodyLabels labels, Transform3 phantomToScanner)
    {
        var names = new List<string>();
        var organOfId = new int[256];
        Array.Fill(organOfId, -1);
        foreach ((string organ, string[] classes) in LabelledOrgans)
        {
            names.Add(organ);
            foreach (string c in classes) if (labels.IdOf(c) is >= 0 and < 256 and var id) organOfId[id] = names.Count - 1;
        }
        var isMarrow = new bool[names.Count + MarrowFractions.Count + 3];
        foreach ((string bone, _, string[] prefixes) in MarrowFractions)
        {
            names.Add("Marrow: " + bone);
            isMarrow[names.Count - 1] = true;
            foreach (int id in labels.IdsStartingWith(prefixes)) if (id is >= 0 and < 256) organOfId[id] = names.Count - 1;
        }
        int testes = names.Count, breast = testes + 1, skin = testes + 2;
        names.AddRange(["Testes", "Breast", "Skin"]);
        Transform3 toPhantom = phantomToScanner.Inverse();
        int nx = grid.Nx, ny = grid.Ny, nz = grid.Nz;
        var voxelOrgan = new int[nx * ny * nz];
        var factor = new float[voxelOrgan.Length];
        (Func<Vec3, bool> inTestes, Func<Vec3, bool> inBreast) = SexRegions(body, labels);
        IReadOnlyList<PhantomMaterial> mats = VoxelTissueMap.Materials();
        CrossSectionTables tables = CrossSectionTables.Load();
        double[] muEn = mats.Select(m => MaterialMixing.MassEnergyAbsorption(m.MassFractions, MarrowRatioKeV, tables)).ToArray();
        double softMuEn = muEn[VoxelTissueMap.Soft];
        Parallel.For(0, nz, k =>
        {
            Span<int> pm = stackalloc int[TransportGrid.SlotsPerVoxel];
            Span<double> pd = stackalloc double[TransportGrid.SlotsPerVoxel];
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    int v = i + nx * (j + ny * k);
                    factor[v] = 1f;
                    voxelOrgan[v] = -1;
                    double rho = grid.VoxelDensity(v);
                    if (rho <= 0) continue;
                    Vec3 centre = grid.MinCornerMm + new Vec3((i + 0.5) * grid.VoxelMm, (j + 0.5) * grid.VoxelMm, (k + 0.5) * grid.VoxelMm);
                    Vec3 p = toPhantom.TransformPoint(centre);
                    int bi = (int)Math.Round((p.X - body.OriginMm.X) / body.DxMm), bj = (int)Math.Round((p.Y - body.OriginMm.Y) / body.DyMm),
                        bk = (int)Math.Round((p.Z - body.OriginMm.Z) / body.DzMm);
                    int organ = organOfId[labels.AtBodyVoxel(body, bi, bj, bk)];
                    if (organ >= 0 && isMarrow[organ])
                    {
                        int n = grid.VoxelPairs(v, pm, pd);
                        double mix = 0.0;
                        for (int s = 0; s < n; s++) mix += pd[s] * muEn[pm[s]];
                        factor[v] = (float)(softMuEn * rho / mix);
                    }
                    if (organ < 0 && IsSurface(grid, i, j, k)) organ = skin;
                    else if (organ < 0 && rho > 0.9 && inTestes(p)) organ = testes;
                    else if (organ < 0 && rho > 0.85 && inBreast(p)) organ = breast;
                    voxelOrgan[v] = organ;
                }
        });
        double cm3 = Math.Pow(grid.VoxelMm / 10.0, 3);
        var mass = new double[names.Count];
        for (int v = 0; v < voxelOrgan.Length; v++)
            if (voxelOrgan[v] >= 0) mass[voxelOrgan[v]] += grid.VoxelDensity(v) * cm3;
        var reference = new double[names.Count];
        reference[names.IndexOf("Lungs")] = ReferenceLungMassG;
        reference[names.IndexOf("Muscle")] = ReferenceMuscleMassG;
        reference[skin] = ReferenceSkinMassG;
        return new Regions(voxelOrgan, factor, names, mass, reference);
    }

    /// <summary>True when voxel (i, j, k) has density and a face neighbour without (the body's outer layer).</summary>
    private static bool IsSurface(TransportGrid g, int i, int j, int k)
    {
        bool Empty(int a, int b, int c) => (uint)a >= (uint)g.Nx || (uint)b >= (uint)g.Ny || (uint)c >= (uint)g.Nz || g.VoxelDensity(a + g.Nx * (b + g.Ny * c)) <= 0.2;
        return Empty(i - 1, j, k) || Empty(i + 1, j, k) || Empty(i, j - 1, k) || Empty(i, j + 1, k);
    }

    /// <summary>The testes and breast regions (phantom frame; see <see cref="TestesHalfWidthMm"/> and <see cref="BreastDepthMm"/>).</summary>
    private static (Func<Vec3, bool> Testes, Func<Vec3, bool> Breast) SexRegions(CtVoxelVolume body, BodyLabels labels)
    {
        Vec3 Centre(int a, int b, int c) => new(body.OriginMm.X + a * labels.DxMm, body.OriginMm.Y + b * labels.DyMm, body.OriginMm.Z + c * labels.DzMm);
        // midline: the sacrum's mean x; symphysis: the hip bones' most anterior voxels within 30 mm of the midline, their lowest z
        var hips = new HashSet<int>(labels.IdsStartingWith("hip_"));
        var sacrum = new HashSet<int>(labels.IdsStartingWith("sacrum", "vertebrae_L"));
        var lowerLung = new HashSet<int>(labels.IdsStartingWith("lung_lower_lobe"));
        double sx = 0;
        long sn = 0;
        double lungTop = double.MinValue, lungBottom = double.MaxValue;
        for (int c = 0; c < labels.Nz; c++)
            for (int b = 0; b < labels.Ny; b++)
                for (int a = 0; a < labels.Nx; a++)
                {
                    byte id = labels.At(a, b, c);
                    if (sacrum.Contains(id)) { sx += Centre(a, b, c).X; sn++; }
                    if (lowerLung.Contains(id)) { double z = Centre(a, b, c).Z; lungTop = Math.Max(lungTop, z); lungBottom = Math.Min(lungBottom, z); }
                }
        double mid = sn > 0 ? sx / sn : body.OriginMm.X + (body.Nx - 1) * body.DxMm / 2;
        double front = double.MinValue, symZ = double.NaN;
        for (int c = 0; c < labels.Nz; c++)
            for (int b = 0; b < labels.Ny; b++)
                for (int a = 0; a < labels.Nx; a++)
                    if (hips.Contains(labels.At(a, b, c)))
                    {
                        Vec3 p = Centre(a, b, c);
                        if (Math.Abs(p.X - mid) > 30) continue;
                        if (p.Y > front + 1e-9 || (Math.Abs(p.Y - front) < 1e-9 && p.Z < symZ)) { front = p.Y; symZ = p.Z; }
                    }
        Func<Vec3, bool> testes = double.IsNaN(symZ) ? _ => false
            : p => Math.Abs(p.X - mid) <= TestesHalfWidthMm && p.Y >= front && p.Y <= front + TestesAnteriorMm
                && p.Z <= symZ - TestesBelowFromMm && p.Z >= symZ - TestesBelowToMm;
        // breast: anterior chest within BreastDepthMm of the skin at the lower lobes' upper half
        double anterior = double.MinValue;
        if (lungTop > lungBottom)
        {
            for (int k = 0; k < body.Nz; k++)
            {
                double z = body.OriginMm.Z + k * body.DzMm;
                if (z < (lungTop + lungBottom) / 2 || z > lungTop) continue;
                for (int j = 0; j < body.Ny; j++)
                    if (body.At((int)Math.Round((mid - body.OriginMm.X) / body.DxMm), j, k) > -300) anterior = Math.Max(anterior, body.OriginMm.Y + j * body.DyMm);
            }
        }
        Func<Vec3, bool> breast = anterior == double.MinValue ? _ => false
            : p => p.Z >= (lungTop + lungBottom) / 2 && p.Z <= lungTop && Math.Abs(p.X - mid) >= BreastInnerMm && Math.Abs(p.X - mid) <= BreastOuterMm
                && p.Y >= anterior - BreastDepthMm;
        return (testes, breast);
    }

    /// <summary>The dose tally of <see cref="Run"/>: energy per organ (voxel energy times the voxel's factor).</summary>
    private sealed class OrganTally(int[] voxelOrgan, float[] factor, int organs) : IDoseTally
    {
        public double[] Energy { get; } = new double[organs];

        public long Histories { get; set; }

        public void Flight(Vec3 from, Vec3 u, double lengthMm, double keV, double weight) { }

        public void Deposit(int voxel, double keVTimesWeight)
        {
            if (voxel < 0) return;
            int organ = voxelOrgan[voxel];
            if (organ >= 0) Energy[organ] += keVTimesWeight * factor[voxel];
        }

        public void Escape(Vec3 p, Vec3 u, double keV, double weight, bool scattered) { }
    }
}
