using System.Reflection;

namespace Olympus.Simulation.Reference;

/// <summary>
/// Bound-electron scattering factors per element (Z 1-100): the atomic form factor F(x, Z) for Rayleigh scattering and the incoherent
/// scattering function S(x, Z) for Compton scattering, with x = sin(θ/2)/λ in 1/Å (Hubbell et al. 1975, as distributed in xraylib;
/// <see cref="SourceId.Hubbell1975Xraylib"/>). Read from the embedded resource scattering-factors.bin that tools/FormFactorGen
/// generates; values between nodes are interpolated linearly, beyond the last node the last value is held (F → 0, S → Z).
/// </summary>
public sealed class ScatteringFactorTables
{
    /// <summary>Logical name of the embedded resource (fixed in Olympus.Simulation.csproj).</summary>
    public const string ResourceName = "Olympus.Simulation.Resources.scattering-factors.bin";

    /// <summary>h·c in keV·Å (CODATA 2018: 12.398 419 843 keV·Å, rounded), converting a photon energy to 1/λ.</summary>
    public const double HcKeVAngstrom = 12.39841984;

    private static readonly Lazy<ScatteringFactorTables> Shared = new(LoadEmbedded, LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly ScatteringFactorRecord?[] _byZ;

    private ScatteringFactorTables(ScatteringFactorHeader header, IReadOnlyList<ScatteringFactorRecord> records)
    {
        SourceTag = header.SourceTag;
        GenerationDate = header.GenerationDate;
        PayloadSha256 = Convert.ToHexString(header.PayloadSha256);
        int maxZ = records.Count == 0 ? 0 : records.Max(r => r.Z);
        _byZ = new ScatteringFactorRecord?[maxZ + 1];
        foreach (ScatteringFactorRecord r in records)
        {
            if (r.Z < 1 || _byZ[r.Z] is not null) throw new InvalidDataException($"Scattering-factor tables list Z={r.Z} twice or with an invalid atomic number.");
            Check(r.FormFactorX, r.FormFactor, r.Z, "form factor");
            Check(r.IncoherentX, r.Incoherent, r.Z, "incoherent scattering function");
            _byZ[r.Z] = r;
        }
        AtomicNumbers = records.Select(r => r.Z).Order().ToArray();
    }

    /// <summary>Source of every value in these tables.</summary>
    public SourceId Source => SourceId.Hubbell1975Xraylib;

    /// <summary>Source tag recorded in the file header by the generator.</summary>
    public string SourceTag { get; }

    /// <summary>Generation date recorded in the file header (yyyy-MM-dd; a generator argument, not the clock).</summary>
    public string GenerationDate { get; }

    /// <summary>SHA-256 (hex) of the uncompressed payload, verified on load.</summary>
    public string PayloadSha256 { get; }

    /// <summary>Atomic numbers present, ascending.</summary>
    public IReadOnlyList<int> AtomicNumbers { get; }

    /// <summary>The shipped tables (embedded resource), loaded and checksum-verified once on first use.</summary>
    public static ScatteringFactorTables Load() => Shared.Value;

    /// <summary>Reads tables from a stream in the scattering-factors.bin format.</summary>
    public static ScatteringFactorTables Read(Stream input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var (header, records) = ScatteringFactorFormat.Read(input);
        return new ScatteringFactorTables(header, records);
    }

    /// <summary>Momentum-transfer variable x = sin(θ/2)·E/(h·c) in 1/Å for a photon of <paramref name="keV"/> scattered by cos θ = <paramref name="cosTheta"/>.</summary>
    public static double MomentumTransfer(double keV, double cosTheta) => keV / HcKeVAngstrom * Math.Sqrt(Math.Max(0.0, 0.5 * (1.0 - cosTheta)));

    /// <summary>Atomic form factor F(x, Z) (electrons; F(0) = Z).</summary>
    public double FormFactor(int z, double x)
    {
        ScatteringFactorRecord r = Record(z);
        return Interpolate(r.FormFactorX, r.FormFactor, x);
    }

    /// <summary>Incoherent scattering function S(x, Z) (0 at x = 0, tending to Z).</summary>
    public double IncoherentFunction(int z, double x)
    {
        ScatteringFactorRecord r = Record(z);
        return Interpolate(r.IncoherentX, r.Incoherent, x);
    }

    private ScatteringFactorRecord Record(int z) =>
        z >= 1 && z < _byZ.Length && _byZ[z] is { } r ? r
            : throw new ArgumentOutOfRangeException(nameof(z), z, "No scattering-factor table for this atomic number.");

    private static double Interpolate(double[] xs, double[] ys, double x)
    {
        if (x <= xs[0]) return ys[0];
        if (x >= xs[^1]) return ys[^1];
        int i = Array.BinarySearch(xs, x);
        if (i >= 0) return ys[i];
        int hi = ~i, lo = hi - 1;
        return ys[lo] + (ys[hi] - ys[lo]) * (x - xs[lo]) / (xs[hi] - xs[lo]);
    }

    private static void Check(double[] x, double[] y, int z, string what)
    {
        if (x.Length < 2 || x.Length != y.Length) throw new InvalidDataException($"Z={z}: {what} table needs at least two nodes.");
        for (int i = 1; i < x.Length; i++)
            if (!(x[i] > x[i - 1])) throw new InvalidDataException($"Z={z}: {what} nodes are not strictly ascending in x.");
    }

    private static ScatteringFactorTables LoadEmbedded()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
                              ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing from Olympus.Simulation.");
        return Read(stream);
    }
}
