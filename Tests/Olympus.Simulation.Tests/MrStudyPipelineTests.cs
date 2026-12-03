using Olympus.Simulation.Physics.Mr;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

public class MrStudyPipelineTests
{
    // A 1 mm head: fat scalp, skull, CSF, grey-matter shell, white-matter core with CSF ventricles and a white-matter infarct
    // (its own fraction map, restricted diffusion) on the patient's left.
    private static readonly string[] Keys = ["adipose", "bone-cortical", "csf", "brain-grey", "brain-white", "brain-white#infarct"];
    private const int Nx = 128, Ny = 128, Nz = 24;
    private static readonly (double X, double Y, double Z) InfarctCentre = (25, 0, 0);
    private static readonly (double X, double Y, double Z) VentricleCentre = (-8, -10, 0);

    private static MrHeadModel Head()
    {
        var maps = Keys.Select(_ => new byte[Nx * Ny * Nz]).ToArray();
        for (int z = 0; z < Nz; z++)
            for (int y = 0; y < Ny; y++)
                for (int x = 0; x < Nx; x++)
                {
                    double px = x - Nx / 2, py = y - Ny / 2, pz = z - Nz / 2;
                    double r = Math.Sqrt(px * px / 1.0 + py * py / 1.3 + pz * pz);
                    int key = r switch { < 38 => 4, < 42 => 3, < 46 => 2, < 50 => 1, < 54 => 0, _ => -1 };
                    double dv = Math.Sqrt(Math.Pow(px - VentricleCentre.X, 2) + Math.Pow(py - VentricleCentre.Y, 2) + pz * pz);
                    double di = Math.Sqrt(Math.Pow(px - InfarctCentre.X, 2) + Math.Pow(py - InfarctCentre.Y, 2) + pz * pz);
                    if (key == 4 && dv < 7) key = 2;
                    if (key == 4 && di < 8) key = 5;
                    if (key >= 0) maps[key][(z * Ny + y) * Nx + x] = 255;
                }
        return new MrHeadModel(Nx, Ny, Nz, 1.0, (-Nx / 2, -Ny / 2, -Nz / 2), Keys, maps);
    }

    private static readonly Dictionary<string, TissueOverride> Infarct = new()
    {
        ["brain-white#infarct"] = new TissueOverride("brain-white", "hyperacute infarct: restricted diffusion") { AdcMm2PerS = 0.00035 },
    };

    // Reduced matrices so the test stays fast; times and contrast are the protocol's.
    private static IReadOnlyList<MrSeries> Small() => MrProtocols.Stroke1p5T.Series
        .Select(s => s with { ReadoutMatrix = 64, PhaseMatrix = 64, ReadoutFovMm = 128, PhaseFovMm = 128, Slices = 3 })
        .ToList();

    private static double Roi(MrImage image, (double X, double Y) at, int half = 2)
    {
        double sum = 0;
        int count = 0;
        int col0 = (int)Math.Round(at.X / image.ColumnSpacingMm + image.Columns / 2.0), row0 = (int)Math.Round(at.Y / image.RowSpacingMm + image.Rows / 2.0);
        for (int r = row0 - half; r <= row0 + half; r++)
            for (int c = col0 - half; c <= col0 + half; c++) { sum += image.Pixels[r * image.Columns + c]; count++; }
        return sum / count;
    }

    private static MrStudyResult Run(bool noise) => MrStudyPipeline.Run(
        new MrStudyRequest(Head(), Small()) { Overrides = Infarct, Noise = noise, CentreMm = (0, 0, 0) },
        TestContext.Current.CancellationToken);

    [Fact]
    public void The_stroke_series_show_the_textbook_contrasts_and_the_infarct()
    {
        MrStudyResult study = Run(noise: false);
        MrImage Mid(string description) => study.Series.Single(s => s.Description == description).Images[1];
        (double, double) wm = (-20, 15), gm = (0, 40), csf = VentricleCentre is var v ? (v.X, v.Y) : default, infarct = (InfarctCentre.X, InfarctCentre.Y);

        Assert.Equal(["DWI b=0", "DWI b=1000", "DWI ADC", "FLAIR", "T2 TSE", "T2* GRE", "T1 SE"], study.Series.Select(s => s.Description));
        Assert.All(study.Series, s => Assert.Equal(3, s.Images.Count));

        MrImage t1 = Mid("T1 SE"), t2 = Mid("T2 TSE"), flair = Mid("FLAIR");
        Assert.True(Roi(t1, wm) > Roi(t1, gm) && Roi(t1, gm) > Roi(t1, csf), $"T1 WM {Roi(t1, wm)} GM {Roi(t1, gm)} CSF {Roi(t1, csf)}");
        Assert.True(Roi(t2, csf) > Roi(t2, gm) && Roi(t2, gm) > Roi(t2, wm), $"T2 CSF {Roi(t2, csf)} GM {Roi(t2, gm)} WM {Roi(t2, wm)}");
        Assert.True(Roi(flair, csf) < 0.3 * Roi(flair, gm), $"FLAIR CSF {Roi(flair, csf)} GM {Roi(flair, gm)}");

        MrImage b1000 = Mid("DWI b=1000"), adc = Mid("DWI ADC");
        Assert.True(Roi(b1000, infarct) > 1.3 * Roi(b1000, wm), $"b1000 infarct {Roi(b1000, infarct)} WM {Roi(b1000, wm)}");
        Assert.InRange(Roi(adc, infarct, 1), 290, 410);
        Assert.InRange(Roi(adc, wm, 1), 620, 780);
        Assert.True(Roi(adc, csf, 1) > 2000);
    }

    [Fact]
    public void Noise_follows_the_reference_snr_and_images_have_the_series_geometry()
    {
        MrStudyResult clean = Run(noise: false), noisy = Run(noise: true);
        MrSeriesResult flair = noisy.Series.Single(s => s.Description == "FLAIR");
        Assert.True(flair.NoiseSigma > 0);
        MrImage image = flair.Images[1];
        Assert.Equal(64, image.Rows);
        Assert.Equal(64, image.Columns);
        Assert.Equal(2.0, image.RowSpacingMm, 9);
        // Background: Rayleigh noise of the series' sigma.
        double background = Roi(image, (-60, -60), 1);
        Assert.InRange(background, 0.2 * flair.NoiseSigma, 4 * flair.NoiseSigma);
        // Without noise the background holds only Gibbs ringing from the scalp.
        Assert.InRange(Roi(clean.Series.Single(s => s.Description == "FLAIR").Images[1], (-60, -60), 1), 0, 0.02);
    }
}
