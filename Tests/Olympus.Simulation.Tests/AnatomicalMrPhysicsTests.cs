using System.IO.Compression;
using System.Text;
using Olympus.Simulation.Physics.Mr;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

/// <summary>
/// The stroke protocol on a BrainWeb head (Aubert-Broche et al., 20 normal anatomical models, 0.5 mm fuzzy tissue maps) with a
/// demo hyperacute left-MCA infarct. Explicit: it reads the models from the data folder (OLYMPUS_BRAINWEB_DIR, default
/// D:\Olympus\Olympus2_DataResources\RealAnatomy\brain) and takes about a minute. Writes every series as float32 slices to
/// OLYMPUS_MR_OUT (default %TEMP%\olympus-mr) for review.
/// </summary>
public class AnatomicalMrPhysicsTests(ITestOutputHelper output)
{
    // BrainWeb fuzzy classes → tissue-library keys (classes sharing a key are summed).
    private static readonly (string File, string Key)[] Classes =
    [
        ("csf", "csf"), ("gry", "brain-grey"), ("wht", "brain-white"), ("fat", "adipose"), ("fat2", "adipose"),
        ("mus", "muscle-skeletal"), ("m-s", "muscle-skeletal"), ("skl", "bone-cortical"), ("ves", "blood-venous"),
        ("dura", "tendon"), ("mrw", "marrow-yellow"),
    ];

    private const int Bx = 362, By = 434, Bz = 362; // BrainWeb 20-subject grid, x fastest, 0.5 mm, RAS (ICBM)
    private const double Spacing = 0.5;

    internal static MrHeadModel LoadBrainWeb(string folder, string subject)
    {
        string[] keys = Classes.Select(c => c.Key).Distinct().Concat(["brain-grey#infarct", "brain-white#infarct"]).ToArray();
        var maps = keys.Select(_ => new byte[(long)Bx * By * Bz]).ToArray();
        Parallel.ForEach(Classes.GroupBy(c => c.Key), group =>
        {
            byte[] dst = maps[Array.IndexOf(keys, group.Key)];
            var sum = new int[dst.Length];
            foreach (var (file, _) in group)
            {
                using var gz = new GZipStream(File.OpenRead(Path.Combine(folder, $"subject{subject}_{file}.rawb.gz")), CompressionMode.Decompress);
                var raw = new byte[(long)Bx * By * Bz * 2];
                gz.ReadExactly(raw);
                // RAS → LPS: flip x and y; z (inferior → superior) is kept.
                for (int z = 0; z < Bz; z++)
                    for (int y = 0; y < By; y++)
                        for (int x = 0; x < Bx; x++)
                        {
                            long src = ((long)z * By + y) * Bx + x;
                            long lps = ((long)z * By + (By - 1 - y)) * Bx + (Bx - 1 - x);
                            sum[lps] += raw[2 * src] | (raw[2 * src + 1] << 8); // little-endian 12-bit (0–4095)
                        }
            }
            for (long i = 0; i < dst.LongLength; i++) dst[i] = (byte)Math.Min(255, (sum[i] * 255 + 2047) / 4095);
        });
        var origin = (-(Bx - 1) * Spacing / 2, -(By - 1) * Spacing / 2, -(Bz - 1) * Spacing / 2);
        return new MrHeadModel(Bx, By, Bz, Spacing, origin, keys, maps);
    }

    /// <summary>
    /// Moves grey and white matter inside an ellipsoid into the infarct maps: a demo lesion in the left MCA territory
    /// (lateral frontal-parietal cortex and corona radiata, patient left = +x).
    /// </summary>
    internal static (double X, double Y, double Z) AddInfarct(MrHeadModel model, (double X, double Y, double Z) brainCentre)
    {
        var centre = (X: brainCentre.X + 42, Y: brainCentre.Y - 5, Z: brainCentre.Z + 12);
        var radii = (X: 18.0, Y: 28.0, Z: 22.0);
        int grey = IndexOf(model, "brain-grey"), white = IndexOf(model, "brain-white");
        int greyInfarct = IndexOf(model, "brain-grey#infarct"), whiteInfarct = IndexOf(model, "brain-white#infarct");
        var maps = (byte[][])typeof(MrHeadModel).GetField("_fractions", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(model)!;
        for (int z = 0; z < model.Nz; z++)
            for (int y = 0; y < model.Ny; y++)
                for (int x = 0; x < model.Nx; x++)
                {
                    double px = model.OriginMm.X + x * model.SpacingMm - centre.X, py = model.OriginMm.Y + y * model.SpacingMm - centre.Y, pz = model.OriginMm.Z + z * model.SpacingMm - centre.Z;
                    if (px * px / (radii.X * radii.X) + py * py / (radii.Y * radii.Y) + pz * pz / (radii.Z * radii.Z) > 1) continue;
                    long i = model.Index(x, y, z);
                    maps[greyInfarct][i] = maps[grey][i]; maps[grey][i] = 0;
                    maps[whiteInfarct][i] = maps[white][i]; maps[white][i] = 0;
                }
        return centre;
    }

    private static int IndexOf(MrHeadModel model, string key) => model.TissueKeys.ToList().IndexOf(key);

    [Fact(Explicit = true)]
    public void Stroke_protocol_on_brainweb_with_a_hyperacute_infarct()
    {
        string folder = Environment.GetEnvironmentVariable("OLYMPUS_BRAINWEB_DIR") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\brain";
        string outDir = Environment.GetEnvironmentVariable("OLYMPUS_MR_OUT") ?? Path.Combine(Path.GetTempPath(), "olympus-mr");
        Directory.CreateDirectory(outDir);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        MrHeadModel model = LoadBrainWeb(folder, "04");
        output.WriteLine($"loaded {clock.Elapsed.TotalSeconds:F1} s");

        // The brain centroid, then the lesion; slices are centred on the brain as the pipeline would.
        var probe = MrStudyPipeline.Run(new MrStudyRequest(model, [MrProtocols.Stroke1p5T.Series[4] with { Slices = 1, ReadoutMatrix = 32, PhaseMatrix = 32 }]) { Noise = false }, TestContext.Current.CancellationToken);
        var lesion = AddInfarct(model, probe.CentreMm);
        output.WriteLine($"brain centre {probe.CentreMm}, infarct centre {lesion}");

        // Hyperacute: ADC 0.59 of normal (Srivastava et al., J Med Phys 2008;33:162-170, Table 1: rADC 0.59 ± 0.11, 1.5 T, < 12 h),
        // T2 and FLAIR still normal (Petkova et al., Radiology 2010;257:782-792: FLAIR change ~4 % in the first 3 h).
        const double RelativeAdc = 0.59;
        var overrides = new Dictionary<string, TissueOverride>
        {
            ["brain-grey#infarct"] = new("brain-grey", "demo hyperacute infarct") { AdcMm2PerS = RelativeAdc * 0.00089 },
            ["brain-white#infarct"] = new("brain-white", "demo hyperacute infarct") { AdcMm2PerS = RelativeAdc * 0.00070 },
        };
        var series = MrProtocols.Stroke1p5T.Series.Append(MrProtocols.Swi3T).ToList();
        var steps = new StringBuilder();
        MrStudyResult study = MrStudyPipeline.Run(new MrStudyRequest(model, series) { Overrides = overrides, CentreMm = probe.CentreMm, StepDone = n => steps.AppendLine(n) },
            TestContext.Current.CancellationToken);
        output.WriteLine(steps.ToString());
        output.WriteLine($"study {study.Seconds:F1} s");

        var manifest = new StringBuilder();
        foreach (MrSeriesResult s in study.Series)
        {
            string name = new string(s.Description.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
            using (var file = File.Create(Path.Combine(outDir, name + ".f32")))
                foreach (MrImage image in s.Images)
                    file.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(image.Pixels.AsSpan()));
            MrImage first = s.Images[0];
            manifest.AppendLine($"{name}\t{s.Images.Count}\t{first.Rows}\t{first.Columns}\t{first.RowSpacingMm}\t{first.ColumnSpacingMm}\t{s.NoiseSigma}\t{string.Join(",", s.Images.Select(i => i.CentreMm.Z.ToString("F1")))}");
        }
        manifest.AppendLine($"infarct\t{lesion.X:F1}\t{lesion.Y:F1}\t{lesion.Z:F1}\tcentre\t{probe.CentreMm.X:F1}\t{probe.CentreMm.Y:F1}\t{probe.CentreMm.Z:F1}");
        File.WriteAllText(Path.Combine(outDir, "manifest.tsv"), manifest.ToString());

        Assert.True(study.Seconds < 180, $"MR study took {study.Seconds:F0} s (target 3 min)");
    }
}
