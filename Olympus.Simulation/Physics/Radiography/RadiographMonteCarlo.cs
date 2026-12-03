using System.Diagnostics;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Physics.Transport;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Physics.Radiography;

/// <summary>The collimated x-ray field at the panel, centred on it: width along U and height along V (mm).</summary>
public sealed record CollimatedField(double WidthMm, double HeightMm);

/// <summary>The scatter part of a radiograph per mAs: energy left in the receptor per pixel (keV), and how it was made.</summary>
/// <param name="EnergyKeVPerMas">Per pixel (row-major, the projection geometry's size), keV per mAs, smoothed and resampled from the bins.</param>
/// <param name="BinMm">Edge of the Monte Carlo detector bins, mm.</param>
/// <param name="Histories">Histories run.</param>
/// <param name="Seconds">Wall time of the transport.</param>
public sealed record ScatterImage(float[] EnergyKeVPerMas, double BinMm, long Histories, double Seconds);

/// <summary>A dose run's result: energy per voxel class per mAs (keV), air kerma in the cavity per mAs (µGy), histories and wall time.</summary>
public sealed record ClassDoseResult(double[] ClassKeVPerMas, double CavityMicroGrayPerMas, long Histories, double Seconds);

/// <summary>
/// A dose tally that sums the energy left per voxel class (a few dozen numbers, not a voxel array) and the track-length air kerma in one
/// optional cavity, in the run's weight units (<see cref="IDoseTally"/>).
/// </summary>
internal sealed class ClassEnergyTally(int[] voxelClass, int classes, AirCavity? cavity) : IDoseTally
{
    private const double Mm2PerCm2 = 100.0;
    private readonly double[] _cavityBins = new double[cavity?.Bins ?? 0];

    public double[] Energy { get; } = new double[classes];
    public double CavityKerma => _cavityBins.Length == 0 ? 0.0 : _cavityBins.Average();
    public long Histories { get; set; }

    public void Flight(Vec3 from, Vec3 u, double lengthMm, double keV, double weight)
    {
        if (cavity is null) return;
        cavity.AddTrackLength(from, u, lengthMm, weight * AirKermaFactors.At(keV) * Mm2PerCm2 / cavity.BinVolumeMm3, _cavityBins);
    }

    public void Deposit(int voxel, double keVTimesWeight)
    {
        if (voxel < 0) return;
        int c = voxelClass[voxel];
        if (c >= 0) Energy[c] += keVTimesWeight;
    }

    public void Escape(Vec3 p, Vec3 u, double keV, double weight, bool scattered) { }

    public void Add(ClassEnergyTally other)
    {
        for (int i = 0; i < Energy.Length; i++) Energy[i] += other.Energy[i];
        for (int i = 0; i < _cavityBins.Length; i++) _cavityBins[i] += other._cavityBins[i];
        Histories += other.Histories;
    }
}

/// <summary>
/// Monte Carlo for planar radiographs (Sim Rad DX, D12-D13), on the shared photon transport (<see cref="MonteCarloScatter"/>,
/// <see cref="DoseSimulation"/>): a point source collimated to the panel, forced detection onto a flat detector of coarse bins, the
/// receptor's energy response and, when present, a focused grid's angular acceptance. Tallies are per emitted photon per steradian; the
/// beam's photons per steradian per mAs (1 m fluence × 10⁶ mm²) turn them into keV per mAs. The transport grid holds the patient only
/// (vacuum around it), so the air between tube and patient is not in the scatter (the primary includes it: a percent-level difference).
/// </summary>
public static class RadiographMonteCarlo
{
    /// <summary>σ of the smoothing of the scatter image, mm (generic: well below the several-cm width of scatter point-spread functions).</summary>
    public const double ScatterSmoothingMm = 12.0;

    /// <summary>mm² per steradian at 1 m.</summary>
    private const double Mm2PerSrAt1m = 1.0e6;

    /// <summary>The scatter source collimated to <paramref name="field"/> on the panel of <paramref name="g"/> (null: the whole panel).</summary>
    public static ScatterSource SourceFor(ProjectionGeometry g, XraySpectrum perMasAt1m, CollimatedField? field = null)
    {
        ArgumentNullException.ThrowIfNull(g);
        (double w, double h) = field is null ? g.PanelSizeMm : (field.WidthMm, field.HeightMm);
        return new ScatterSource(g.Source, g.Normal, g.U, g.V, g.SourceToImageMm, w / 2, h / 2, ScatterSpectrum.Uniform(perMasAt1m));
    }

    /// <summary>Photons per steradian per mAs on the axis of the beam.</summary>
    public static double PhotonsPerSteradianPerMas(XraySpectrum perMasAt1m) => perMasAt1m.TotalFluence * Mm2PerSrAt1m;

    /// <summary>
    /// The scatter image of <paramref name="histories"/> histories (rounded up to whole batches) through <paramref name="grid"/>, scored on bins
    /// of about <paramref name="binMm"/>, smoothed (binomial 3 × 3) and resampled bilinearly to the pixels of <paramref name="g"/>.
    /// <paramref name="antiScatter"/> applies its acceptance at the mean energy of the incident beam (the acceptance does not see energy).
    /// The batches run on <paramref name="transport"/> (<see cref="IPhotonTransport.Planar"/>: the GPU twin when the operator set has one),
    /// or directly on the CPU when it is null.
    /// </summary>
    public static ScatterImage Scatter(TransportGrid grid, ProjectionGeometry g, XraySpectrum perMasAt1m, CsiReceptor receptor, FocusedLinearGrid? antiScatter,
        double binMm, long histories, ulong seed, int maxDegreeOfParallelism = 0, CancellationToken cancellationToken = default, CollimatedField? field = null,
        IPhotonTransport? transport = null)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(receptor);
        (double w, double h) = g.PanelSizeMm;
        int n1 = Math.Max(2, (int)Math.Round(w / binMm)), n2 = Math.Max(2, (int)Math.Round(h / binMm));
        double p1 = w / n1, p2 = h / n2;
        var detector = new PlanarScatterDetector(g.PanelCentre, -g.Normal, g.U, g.V, p1, p2, n1, n2);
        FocusedGridAcceptance? gridAcceptance = antiScatter is null ? null : new FocusedGridAcceptance(antiScatter, detector, g, perMasAt1m.MeanEnergyKeV);
        // 8 forced-detection bins per collision (the transport's default is 16): half the cost per history for a smooth, low-frequency image.
        var options = new MonteCarloScatterOptions { MaxDegreeOfParallelism = maxDegreeOfParallelism, ForcedDetectionBins = 8 };
        var mc = new MonteCarloScatter(grid, SourceFor(g, perMasAt1m, field), detector, receptor.AbsorbedKeV, options,
            gridAcceptance is null ? null : gridAcceptance.At);
        int batches = (int)Math.Max(1, (histories + options.HistoriesPerBatch - 1) / options.HistoriesPerBatch);
        var sw = Stopwatch.StartNew();
        ScatterTally tally = transport is null
            ? mc.Run(seed, 0, batches, cancellationToken)
            : transport.Planar(new PlanarScatterRequest(mc, seed, batches) { AcceptanceGrid = gridAcceptance }, cancellationToken);
        sw.Stop();

        double scale = PhotonsPerSteradianPerMas(perMasAt1m) * g.PitchMm * g.PitchMm; // per mm² → per pixel
        double[] mean = tally.MeanScatter();
        // Scatter is a broad, low-frequency signal: a Gaussian of ScatterSmoothingMm removes the Monte Carlo's bin-to-bin noise without
        // touching its shape (scatter point-spread functions are several centimetres wide).
        float[] smoothed = RadiographProcessing.GaussianBlur(mean.Select(x => (float)x).ToArray(), n1, n2, ScatterSmoothingMm / Math.Sqrt(p1 * p2),
            Compute.ParallelLimits.Options(maxDegreeOfParallelism, cancellationToken));
        double[] smooth = smoothed.Select(x => (double)x).ToArray();
        var pixels = new float[g.PixelCount];
        for (int row = 0; row < g.Rows; row++)
            for (int col = 0; col < g.Columns; col++)
            {
                Vec3 r = g.PixelCentre(col, row) - g.PanelCentre;
                double fu = r.Dot(g.U) / p1 + n1 / 2.0 - 0.5, fv = r.Dot(g.V) / p2 + n2 / 2.0 - 0.5;
                pixels[row * g.Columns + col] = (float)(Bilinear(smooth, n1, n2, fu, fv) * scale);
            }
        return new ScatterImage(pixels, Math.Sqrt(p1 * p2), tally.Histories, sw.Elapsed.TotalSeconds);
    }

    /// <summary>
    /// A dose run of <paramref name="histories"/> histories (rounded up to whole batches): the energy left per mAs (keV) in each class of
    /// voxel (<paramref name="voxelClass"/>: per transport-grid voxel, its class index or −1), and, when <paramref name="cavity"/> is given,
    /// the air kerma there per mAs (µGy) by track length. Per-batch tallies hold only the class sums, so a 1 mm grid costs no memory per batch.
    /// </summary>
    public static ClassDoseResult Dose(TransportGrid grid, ProjectionGeometry g, XraySpectrum perMasAt1m, int[] voxelClass, int classes, AirCavity? cavity,
        long histories, ulong seed, int maxDegreeOfParallelism = 0, CancellationToken cancellationToken = default, CollimatedField? field = null)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(voxelClass);
        if (voxelClass.Length != grid.Nx * grid.Ny * grid.Nz) throw new ArgumentException("One class per transport voxel.", nameof(voxelClass));
        var options = new DoseSimulationOptions { FullRotation = false, MaxDegreeOfParallelism = maxDegreeOfParallelism };
        var sim = new DoseSimulation(grid, SourceFor(g, perMasAt1m, field), options);
        int batches = (int)Math.Max(1, (histories + options.HistoriesPerBatch - 1) / options.HistoriesPerBatch);
        var sum = new ClassEnergyTally(voxelClass, classes, cavity);
        var sw = Stopwatch.StartNew();
        sim.Run(seed, 0, batches, () => new ClassEnergyTally(voxelClass, classes, cavity), sum.Add, cancellationToken: cancellationToken);
        sw.Stop();
        double perHistory = PhotonsPerSteradianPerMas(perMasAt1m) / sum.Histories;
        double[] energy = sum.Energy.Select(e => e * perHistory).ToArray();
        const double MicroGrayPerKeVPerG = 1.602176634e-16 * 1000.0 * 1e6;
        double cavityKerma = cavity is null ? 0.0 : sum.CavityKerma * perHistory * MicroGrayPerKeVPerG;
        return new ClassDoseResult(energy, cavityKerma, sum.Histories, sw.Elapsed.TotalSeconds);
    }

    /// <summary>Binomial 3 × 3 smoothing with edge replication.</summary>
    internal static double[] Smooth(double[] a, int n1, int n2)
    {
        var o = new double[a.Length];
        for (int j = 0; j < n2; j++)
            for (int i = 0; i < n1; i++)
            {
                double s = 0.0;
                for (int dj = -1; dj <= 1; dj++)
                    for (int di = -1; di <= 1; di++)
                    {
                        int ii = Math.Clamp(i + di, 0, n1 - 1), jj = Math.Clamp(j + dj, 0, n2 - 1);
                        s += a[jj * n1 + ii] * (di == 0 ? 2 : 1) * (dj == 0 ? 2 : 1);
                    }
                o[j * n1 + i] = s / 16.0;
            }
        return o;
    }

    private static double Bilinear(double[] a, int n1, int n2, double x, double y)
    {
        x = Math.Clamp(x, 0, n1 - 1); y = Math.Clamp(y, 0, n2 - 1);
        int i0 = Math.Min((int)x, n1 - 2), j0 = Math.Min((int)y, n2 - 2);
        double fx = x - i0, fy = y - j0;
        return (1 - fy) * ((1 - fx) * a[j0 * n1 + i0] + fx * a[j0 * n1 + i0 + 1]) + fy * ((1 - fx) * a[(j0 + 1) * n1 + i0] + fx * a[(j0 + 1) * n1 + i0 + 1]);
    }
}
