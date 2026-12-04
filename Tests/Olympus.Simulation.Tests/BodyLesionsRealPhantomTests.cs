using System.Diagnostics;
using System.Globalization;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Liver injuries and free blood painted into the real RATIC body phantom (explicit: needs the downloaded phantom and its labels,
/// OLYMPUS_BODY_OVOX and OLYMPUS_BODY_LABELS, default the data folder's RealAnatomy/phantoms). Writes painted axial and coronal slices
/// (int16 HU, raw) and the measures under OLYMPUS_MONTAGE_DIR for a montage beside RATIC's real injuries.
/// </summary>
public class BodyLesionsRealPhantomTests
{
    [Fact(Explicit = true)]
    public void Liver_injuries_painted_into_the_real_body()
    {
        string phantoms = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Olympus", "Olympus2", "RealAnatomy", "phantoms");
        string ovox = Environment.GetEnvironmentVariable("OLYMPUS_BODY_OVOX") ?? Path.Combine(phantoms, "ratic-12358-body-1.ovox");
        string labelsPath = Environment.GetEnvironmentVariable("OLYMPUS_BODY_LABELS") ?? Path.Combine(Path.GetDirectoryName(ovox)!, "ratic-12358-body-1.labels15.nii.gz");
        string dir = Environment.GetEnvironmentVariable("OLYMPUS_MONTAGE_DIR") ?? Path.Combine(Path.GetTempPath(), "olympus-body-injuries");
        // "tag|L<grade>[s<seed>],H<mL>;…"
        string spec = Environment.GetEnvironmentVariable("OLYMPUS_BODY_INJURIES") ?? "plain|;g1|L1;g2|L2;g3|L3;g4|L4;g5|L5;hp200|H200;hp1000|H1000;hp2500|H2500";
        CtVoxelVolume body;
        using (FileStream f = File.OpenRead(ovox)) body = OvoxFormat.Read(f).Volume;
        BodyLabels labels = BodyLabels.Load(labelsPath);
        Directory.CreateDirectory(dir);
        int[] axial = Slices("OLYMPUS_BODY_AXIAL", () => LiverSlices(body, labels));
        int[] coronal = Slices("OLYMPUS_BODY_CORONAL", () => [CentroidRow(body, labels, "kidney_right"), CentroidRow(body, labels, "liver")]);
        File.WriteAllText(Path.Combine(dir, "dims.txt"), string.Create(CultureInfo.InvariantCulture,
            $"{body.Nx} {body.Ny} {body.Nz} {body.DxMm} {body.DyMm} {body.DzMm}\naxial {string.Join(',', axial)}\ncoronal {string.Join(',', coronal)}\n"));
        var lines = new List<string>();
        foreach (string entry in spec.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = entry.Split('|');
            var injuries = parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Parse).ToList();
            var clock = Stopwatch.StartNew();
            PaintedBody painted = BodyLesions.Paint(body, labels, injuries);
            double seconds = clock.Elapsed.TotalSeconds;
            CtVoxelVolume v = painted.Volume;
            // also the axial slice through the first injury's bleeding point
            int[] site = painted.Measures.FirstOrDefault()?.SiteMm is { } s ? [(int)Math.Clamp(Math.Round(s.Z / v.DzMm), 0, v.Nz - 1)] : [];
            foreach (int k in axial.Concat(site))
            {
                var raw = new byte[v.Nx * v.Ny * 2];
                Buffer.BlockCopy(v.Hu, (int)((long)k * v.Nx * v.Ny * 2), raw, 0, raw.Length);
                File.WriteAllBytes(Path.Combine(dir, $"{parts[0]}_ax{k}.i16"), raw);
            }
            foreach (int j in coronal)
            {
                var plane = new short[v.Nx * v.Nz];
                for (int k = 0; k < v.Nz; k++) Array.Copy(v.Hu, ((long)k * v.Ny + j) * v.Nx, plane, (long)k * v.Nx, v.Nx);
                var raw = new byte[plane.Length * 2];
                Buffer.BlockCopy(plane, 0, raw, 0, raw.Length);
                File.WriteAllBytes(Path.Combine(dir, $"{parts[0]}_cor{j}.i16"), raw);
            }
            lines.AddRange(painted.Measures.Select((m, n) => string.Create(CultureInfo.InvariantCulture,
                $"{parts[0]} {injuries[n]}: {m.VolumeMl:F0} mL, depth {m.DepthMm:F1} mm, length {m.LengthMm:F0} mm, subcapsular {m.SubcapsularSurfacePercent:F0} %, disrupted {m.DisruptedLobePercent:F0} %, blush {m.ActiveBleedingMl:F1} mL, clot {m.ClotMl:F0} mL, site k {(m.SiteMm is { } p ? Math.Round(p.Z / v.DzMm) : -1)}; {seconds:F1} s")));
            Assert.All(painted.Measures, m => Assert.True(m.VolumeMl > 0.1));
        }
        File.WriteAllLines(Path.Combine(dir, "measures.txt"), lines);
    }

    private static BodyInjury Parse(string s)
    {
        string[] p = s.Split('s');
        int seed = p.Length > 1 ? int.Parse(p[1], CultureInfo.InvariantCulture) : 1;
        return s[0] == 'L' ? new LiverLaceration(int.Parse(p[0][1..], CultureInfo.InvariantCulture), seed)
            : new Haemoperitoneum(double.Parse(p[0][1..], CultureInfo.InvariantCulture), seed);
    }

    private static int[] Slices(string variable, Func<int[]> fallback) =>
        Environment.GetEnvironmentVariable(variable) is { Length: > 0 } list ? [.. list.Split(',').Select(s => int.Parse(s, CultureInfo.InvariantCulture))] : fallback();

    /// <summary>Axial slices at 30, 50 and 70 % of the liver's height and through the bladder.</summary>
    private static int[] LiverSlices(CtVoxelVolume body, BodyLabels labels)
    {
        int liver = labels.IdOf("liver"), bladder = labels.IdOf("urinary_bladder"), lo = int.MaxValue, hi = -1;
        double bz = 0;
        long bn = 0;
        for (int c = 0; c < labels.Nz; c++)
            for (int n = 0; n < labels.Nx * labels.Ny; n++)
            {
                byte id = labels.Ids[(long)c * labels.Nx * labels.Ny + n];
                if (id == liver) { lo = Math.Min(lo, c); hi = Math.Max(hi, c); }
                if (id == bladder) { bz += c; bn++; }
            }
        int K(double c) => (int)Math.Round(c * labels.DzMm / body.DzMm);
        var ks = new List<int> { K(lo + 0.3 * (hi - lo)), K(lo + 0.5 * (hi - lo)), K(lo + 0.7 * (hi - lo)) };
        if (bn > 0) ks.Add(K(bz / bn));
        return [.. ks];
    }

    /// <summary>The body row (j) through the centroid of class <paramref name="name"/>.</summary>
    private static int CentroidRow(CtVoxelVolume body, BodyLabels labels, string name)
    {
        int id = labels.IdOf(name);
        double sum = 0;
        long n = 0;
        for (long m = 0; m < labels.Ids.LongLength; m++)
            if (labels.Ids[m] == id) { sum += m / labels.Nx % labels.Ny; n++; }
        return n == 0 ? body.Ny / 2 : (int)Math.Round(sum / n * labels.DyMm / body.DyMm);
    }
}
