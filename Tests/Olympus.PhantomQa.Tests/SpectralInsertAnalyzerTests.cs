using Olympus.PhantomQa.Ct;

namespace Olympus.PhantomQa.Tests;

/// <summary>The spectral insert analysis (B4.01) on painted multi-energy phantoms whose insert values are known.</summary>
public class SpectralInsertAnalyzerTests
{
    private static readonly SpectralInsertAnalyzer Analyzer = new();
    private const int Size = 256;
    private const double Pixel = 0.9, RingMm = 60, InsertMm = 28.5;

    /// <summary>A water cylinder (radius 100 mm) in air with inserts at <paramref name="ringValues"/> (clockwise from 12 o'clock) and a centre insert.</summary>
    private static QaSeries Phantom(double[] ringValues, double centreValue, double background, double air, double noise, string description,
        int slices = 3, double ox = 7, double oy = -5)
    {
        double first = -(Size - 1) / 2.0 * Pixel;
        var random = new Random(3);
        var list = new List<QaSlice>();
        for (int s = 0; s < slices; s++)
        {
            var v = new float[Size * Size];
            for (int r = 0; r < Size; r++)
                for (int c = 0; c < Size; c++)
                {
                    double x = first + c * Pixel - ox, y = first + r * Pixel - oy, value = Math.Sqrt(x * x + y * y) <= 100 ? background : air;
                    if (Math.Sqrt(x * x + y * y) <= InsertMm / 2) value = centreValue;
                    for (int i = 0; i < ringValues.Length; i++)
                    {
                        double a = 2 * Math.PI * i / ringValues.Length, ix = RingMm * Math.Sin(a), iy = -RingMm * Math.Cos(a);
                        if (Math.Pow(x - ix, 2) + Math.Pow(y - iy, 2) <= InsertMm * InsertMm / 4) value = ringValues[i];
                    }
                    v[r * Size + c] = (float)(value + noise * Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble()));
                }
            list.Add(new QaSlice(v, Size, Size, Pixel, Pixel, [first, first, s * 2.0], [1, 0, 0, 0, 1, 0], s));
        }
        return new QaSeries("CT", "HU", list, new Dictionary<string, string> { [QaAttributes.SeriesDescription] = description });
    }

    private static PhantomAnalysisResult Analyse(QaSeries series, double scale = 1) =>
        Analyzer.Analyse(PhantomAnalysisInputs.Of(SpectralInsertAnalyzer.AxialRole, series),
            PhantomAnalysisSettings.For(SpectralInsertAnalyzer.Preset) with { Options = new Dictionary<string, double> { [SpectralInsertAnalyzer.ValueScale.Id] = scale } },
            TestContext.Current.CancellationToken);

    private static double Mean(PhantomAnalysisResult r, int i) => r.Readings[PhantomReadings.Mean(SpectralInsertAnalyzer.InsertRoi(i))];

    [Fact]
    public void A_VMI_gives_every_insert_in_clockwise_order_with_its_keV()
    {
        double[] ring = [250, -90, 120, 0, 600, 45, -50, 180];   // the 0 HU (solid water) insert can't be seen on water
        var result = Analyse(Phantom(ring, 400, 0, -1000, 12, "MonoE 70keV"));
        Assert.Equal(70, result.Readings[SpectralInsertAnalyzer.KevReading]);
        Assert.Equal((double)SpectralMapKind.Monoenergetic, result.Readings[SpectralInsertAnalyzer.KindReading]);
        double[] expected = [400, .. ring.Where(v => v != 0)];
        Assert.Equal(expected.Length, (int)result.Readings[SpectralInsertAnalyzer.CountReading]);
        for (int i = 0; i < expected.Length; i++) Assert.InRange(Mean(result, i + 1), expected[i] - 2, expected[i] + 2);
        Assert.Equal(expected.Length, result.Rois.Count);
        Assert.All(result.Rois, r => Assert.InRange(r.RadiusMm, 0.55 * InsertMm / 2, 0.65 * InsertMm / 2));
    }

    [Fact]
    public void An_iodine_map_finds_its_inserts_on_a_zero_background_and_applies_the_scale()
    {
        double[] ring = [2, 5, 10, 15];
        // stored as 100 × mg/mL, air and water both 0
        var result = Analyse(Phantom(ring.Select(v => v * 100).ToArray(), 0, 0, 0, 30, "Iodine (Water) map"), scale: 0.01);
        Assert.Equal((double)SpectralMapKind.Iodine, result.Readings[SpectralInsertAnalyzer.KindReading]);
        Assert.Equal(4, (int)result.Readings[SpectralInsertAnalyzer.CountReading]);
        for (int i = 0; i < 4; i++) Assert.InRange(Mean(result, i + 1), ring[i] - 0.05, ring[i] + 0.05);
    }

    [Fact]
    public void An_effective_Z_map_is_read_as_one()
    {
        double[] ring = [5.9, 8.6, 10.5, 12.4, 13.8, 6.4];
        var result = Analyse(Phantom(ring, 7.4, 7.4, 0, 0.05, "Zeff"));
        Assert.Equal((double)SpectralMapKind.EffectiveZ, result.Readings[SpectralInsertAnalyzer.KindReading]);
        Assert.Equal(6, (int)result.Readings[SpectralInsertAnalyzer.CountReading]);
        for (int i = 0; i < 6; i++) Assert.InRange(Mean(result, i + 1), ring[i] - 0.02, ring[i] + 0.02);
    }

    [Theory]
    [InlineData("MonoE 70 keV", SpectralMapKind.Monoenergetic, 70.0)]
    [InlineData("VMI 50keV DE", SpectralMapKind.Monoenergetic, 50.0)]
    [InlineData("IODINE NO WATER", SpectralMapKind.Iodine, null)]
    [InlineData("Z Effective", SpectralMapKind.EffectiveZ, null)]
    [InlineData("Effective Z", SpectralMapKind.EffectiveZ, null)]
    [InlineData("Abdomen 120 kV", SpectralMapKind.Monoenergetic, null)]
    public void The_map_kind_comes_from_the_description(string description, SpectralMapKind kind, double? kev)
    {
        var (k, e) = SpectralInsertAnalyzer.KindOf(description);
        Assert.Equal(kind, k);
        Assert.Equal(kev, e);
    }

    [Fact]
    public void Choose_picks_it_for_a_spectral_series_but_not_for_the_ACR_phantom()
    {
        Assert.Equal(SpectralInsertAnalyzer.AnalyzerId, PhantomAnalyzers.Choose("CT", "MECT phantom 70 keV")?.Id);
        Assert.Equal(AcrCt464Analyzer.AnalyzerId, PhantomAnalyzers.Choose("CT", "ACR 70 keV")?.Id);
        Assert.Equal(AcrCt464Analyzer.AnalyzerId, PhantomAnalyzers.Choose("CT", "Abdomen 120 kV")?.Id);
    }
}
