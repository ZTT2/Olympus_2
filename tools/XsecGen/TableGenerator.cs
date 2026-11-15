using System.Globalization;
using Olympus.Simulation.Reference;

namespace Olympus.Tools.XsecGen;

/// <summary>Options for one generator run. <see cref="GenerationDate"/> is an argument (yyyy-MM-dd) so the output never depends on the clock.</summary>
internal sealed record GeneratorOptions(
    string XcomDirectory,
    string? MuEnDirectory,
    string OutputFile,
    string GenerationDate,
    IReadOnlyList<int> AtomicNumbers);

/// <summary>Builds xcom.bin: per element, XCOM cross sections on a dense log grid (1-1000 keV) plus every XCOM node and both sides of each edge.</summary>
internal static class TableGenerator
{
    /// <summary>Lowest energy written (keV); XCOM's grid starts here.</summary>
    public const double MinKeV = 1.0;

    /// <summary>Highest energy written (keV); below the 1.022 MeV pair-production threshold, so pair production is zero throughout.</summary>
    public const double MaxKeV = 1000.0;

    /// <summary>Dense grid spacing: points per decade of energy (a step of about 2.3 %, far finer than log-log interpolation needs).</summary>
    public const int PointsPerDecade = 100;

    /// <summary>A dense-grid point closer than this relative distance to an XCOM node or edge is dropped (the node is kept instead).</summary>
    private const double MergeTolerance = 2e-3;

    /// <summary>Avogadro constant in XCOM's units (10^24 per mol, so barns/atom times this over A gives cm²/g); the value XCOM.f uses.</summary>
    private const double XcomAvogadro = 0.60221367;

    private const double EvPerKeV = 1000.0;

    /// <summary>Highest Z with a NISTIR 5632 element page.</summary>
    private const int MuEnMaxZ = 92;

    /// <summary>Runs the generator; returns the payload SHA-256 (hex). Writes the .sha256 file next to the output.</summary>
    public static string Run(GeneratorOptions o, TextWriter log)
    {
        if (!DateOnly.TryParseExact(o.GenerationDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            throw new ArgumentException($"Generation date '{o.GenerationDate}' is not yyyy-MM-dd.");
        double[] weights = AtomicWeights.Parse(File.ReadAllText(Path.Combine(o.XcomDirectory, "ATWTS.DAT")));
        var records = new List<ElementRecord>();
        foreach (int z in o.AtomicNumbers.Order())
        {
            string name = $"MDATX3.{z:000}";
            var file = XcomElementFile.Parse(File.ReadAllText(Path.Combine(o.XcomDirectory, name)), name);
            if (file.Z != z) throw new InvalidDataException($"{name} holds Z={file.Z}.");
            var record = BuildElement(file, weights[z - 1], ReadMuEn(o.MuEnDirectory, z));
            log.WriteLine($"Z={z,3}  A={record.AtomicWeight,10:F5}  points={record.EnergyKeV.Length,4}  edges={record.Edges.Count}  mu_en points={record.MuEn.Length}");
            records.Add(record);
        }
        string muEnTag = o.MuEnDirectory is null ? "" : Sources.MuEnSourceTag;
        byte[] sha;
        using (var stream = new MemoryStream())
        {
            sha = CrossSectionFormat.Write(stream, Sources.XcomSourceTag, muEnTag, o.GenerationDate, records);
            File.WriteAllBytes(o.OutputFile, stream.ToArray());
        }
        string hex = Convert.ToHexString(sha);
        File.WriteAllText(o.OutputFile + ".sha256", hex + "\n");
        log.WriteLine($"Wrote {records.Count} elements to {o.OutputFile} ({new FileInfo(o.OutputFile).Length} bytes); payload SHA-256 {hex}.");
        return hex;
    }

    private static (double[] EnergyKeV, double[] MuEn)? ReadMuEn(string? dir, int z)
    {
        if (dir is null || z > MuEnMaxZ) return null;
        string name = $"z{z:00}.html";
        return MuEnTable.Parse(File.ReadAllText(Path.Combine(dir, name)), name, MaxKeV);
    }

    /// <summary>Evaluates one element on the output grid and converts barns/atom to cm²/g.</summary>
    internal static ElementRecord BuildElement(XcomElementFile f, double atomicWeight, (double[] EnergyKeV, double[] MuEn)? muEn)
    {
        var xcom = new XcomEvaluator(f);
        double toMass = XcomAvogadro / atomicWeight;
        var edges = new List<AbsorptionEdge>();
        var rows = new List<(double KeV, double Coh, double Incoh, double Photo)>();
        // Edges, ascending: below-edge row then above-edge row, both from XCOM's own tabulated entries.
        for (int k = f.EdgeIndex.Length - 1; k >= 0; k--)
        {
            double kev = f.EdgeEnergyEv[k] / EvPerKeV;
            if (kev < MinKeV || kev > MaxKeV) continue;
            int above = f.EdgeIndex[k] - 1, below = above - 1;
            edges.Add(new AbsorptionEdge(f.EdgeShell[k], kev));
            rows.Add((kev, f.Coherent[above], f.Incoherent[above], f.Photoelectric[below]));
            rows.Add((kev, f.Coherent[above], f.Incoherent[above], f.Photoelectric[above]));
        }
        // Skip both edge entries of the grid by position (0-based: above = IDG - 1, below = IDG - 2); the edge rows above replace them.
        var edgeRows = new HashSet<int>(f.EdgeIndex.SelectMany(i => new[] { i - 1, i - 2 }));
        var nodes = new List<double>();
        for (int i = 0; i < f.EnergyEv.Length; i++)
        {
            double kev = f.EnergyEv[i] / EvPerKeV;
            if (edgeRows.Contains(i) || kev < MinKeV || kev > MaxKeV) continue;
            nodes.Add(kev);
            rows.Add((kev, f.Coherent[i], f.Incoherent[i], f.Photoelectric[i]));
        }
        var fixedPoints = nodes.Concat(edges.Select(e => e.EnergyKeV)).ToArray();
        int decades = (int)Math.Round(Math.Log10(MaxKeV / MinKeV));
        for (int k = 0; k <= decades * PointsPerDecade; k++)
        {
            double kev = MinKeV * Math.Pow(10.0, (double)k / PointsPerDecade);
            if (fixedPoints.Any(p => Math.Abs(kev / p - 1.0) < MergeTolerance)) continue;
            double ev = kev * EvPerKeV;
            rows.Add((kev, xcom.Coherent(ev), xcom.Incoherent(ev), xcom.Photoelectric(ev)));
        }
        // Stable sort keeps each edge's below row before its above row.
        var sorted = rows.Select((r, i) => (r, i)).OrderBy(t => t.r.KeV).ThenBy(t => t.i).Select(t => t.r).ToArray();
        return new ElementRecord(
            f.Z,
            atomicWeight,
            edges,
            sorted.Select(r => r.KeV).ToArray(),
            sorted.Select(r => (float)(r.Coh * toMass)).ToArray(),
            sorted.Select(r => (float)(r.Incoh * toMass)).ToArray(),
            sorted.Select(r => (float)(r.Photo * toMass)).ToArray(),
            muEn?.EnergyKeV ?? [],
            muEn?.MuEn.Select(v => (float)v).ToArray() ?? []);
    }
}
