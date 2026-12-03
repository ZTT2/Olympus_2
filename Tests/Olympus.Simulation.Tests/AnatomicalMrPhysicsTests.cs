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
    [Fact(Explicit = true)]
    public void Stroke_protocol_on_brainweb_with_a_hyperacute_infarct()
    {
        string folder = Environment.GetEnvironmentVariable("OLYMPUS_BRAINWEB_DIR") ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\brain";
        string outDir = Environment.GetEnvironmentVariable("OLYMPUS_MR_OUT") ?? Path.Combine(Path.GetTempPath(), "olympus-mr");
        Directory.CreateDirectory(outDir);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        MrHeadModel normal = BrainWebModel.Load(folder, "04", cancellationToken: TestContext.Current.CancellationToken);
        output.WriteLine($"loaded {clock.Elapsed.TotalSeconds:F1} s");

        // The library's left MCA infarct, hyperacute (MrLesions: rADC 0.59, Srivastava 2008; T2 and FLAIR normal, Petkova 2010), slices centred
        // on the brain as without it.
        var centre = MrStudyPipeline.BrainCentroid(normal);
        var (model, lesion) = MrLesions.WithLeftMcaInfarct(normal, centre);
        output.WriteLine($"brain centre {centre}, infarct centre {lesion}");
        var overrides = MrLesions.HyperacuteInfarct(MrProtocols.Stroke1p5T.FieldTesla);
        var series = MrProtocols.Stroke1p5T.Series.Append(MrProtocols.Swi3T).ToList();
        var steps = new StringBuilder();
        MrStudyResult study = MrStudyPipeline.Run(new MrStudyRequest(model, series) { Overrides = overrides, CentreMm = centre, StepDone = n => steps.AppendLine(n) },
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
        manifest.AppendLine($"infarct\t{lesion.X:F1}\t{lesion.Y:F1}\t{lesion.Z:F1}\tcentre\t{centre.X:F1}\t{centre.Y:F1}\t{centre.Z:F1}");
        File.WriteAllText(Path.Combine(outDir, "manifest.tsv"), manifest.ToString());

        Assert.True(study.Seconds < 180, $"MR study took {study.Seconds:F0} s (target 3 min)");

        // The infarct against the same place without it (same seed, so only the lesion differs), over brain-only pixels within 8 mm of its
        // centre (CSF partial volume would pull the ADC towards CSF's): ADC at the cited ratio (0.59; blur and noise allow 0.50-0.70),
        // bright on DWI b 1000, FLAIR and T2 unchanged within 3 %.
        MrStudyResult reference = MrStudyPipeline.Run(new MrStudyRequest(normal, MrProtocols.Stroke1p5T.Series) { CentreMm = centre },
            TestContext.Current.CancellationToken);
        int csf = normal.TissueKeys.ToList().IndexOf("csf");
        bool Parenchyma(double x, double y, double z) =>
            Enumerable.Range(-2, 5).All(dz => normal.FractionAt(csf, x, y, z + dz) < 0.05);
        double Ratio(Func<MrSeriesResult, bool> pick) =>
            Roi(study.Series.First(pick), lesion, Parenchyma) / Roi(reference.Series.First(pick), lesion, Parenchyma);
        double adc = Ratio(s => s.IsDerived && s.Series.Kind == MrSequenceKind.DiffusionEpi);
        double dwi = Ratio(s => s.BValue == 1000 && !s.IsDerived);
        double flair = Ratio(s => s.Series.Name == "FLAIR"), t2 = Ratio(s => s.Series.Name == "T2 TSE");
        output.WriteLine($"infarct / same place without it: ADC {adc:F2}, DWI b1000 {dwi:F2}, FLAIR {flair:F2}, T2 {t2:F2}");
        Assert.InRange(adc, 0.50, 0.70);
        Assert.True(dwi > 1.3, $"DWI b1000 ratio {dwi:F2}");
        Assert.InRange(flair, 0.97, 1.03);
        Assert.InRange(t2, 0.97, 1.03);
    }

    /// <summary>Mean over the slice nearest <paramref name="p"/> (LPS mm) of the pixels within 8 mm of it, in-plane, that <paramref name="keep"/> accepts.</summary>
    private static double Roi(MrSeriesResult s, (double X, double Y, double Z) p, Func<double, double, double, bool> keep)
    {
        MrImage image = s.Images.MinBy(i => Math.Abs(i.CentreMm.Z - p.Z))!;
        double sum = 0;
        int n = 0;
        for (int r = 0; r < image.Rows; r++)
            for (int c = 0; c < image.Columns; c++)
            {
                double x = image.CentreMm.X + (c - image.Columns / 2) * image.ColumnSpacingMm;
                double y = image.CentreMm.Y + (r - image.Rows / 2) * image.RowSpacingMm;
                if ((x - p.X) * (x - p.X) + (y - p.Y) * (y - p.Y) > 64 || !keep(x, y, image.CentreMm.Z)) continue;
                sum += image.Pixels[r * image.Columns + c];
                n++;
            }
        Assert.True(n > 20, $"only {n} brain pixels near the infarct centre");
        return sum / n;
    }
}