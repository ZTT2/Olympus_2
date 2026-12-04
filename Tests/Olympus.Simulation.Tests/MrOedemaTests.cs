using Olympus.Simulation.Materials.Tissues;
using Olympus.Simulation.Physics.Mr;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Perihaematomal oedema on an MR head (D205): brain mixed with plasma-derived water in fast exchange, sized by Butcher's ADC, in CT's
/// rim round the clot.
/// </summary>
public class MrOedemaTests(ITestOutputHelper output)
{
    private static MrTissue At(string key, double field) => MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get(key), field);

    [Fact]
    public void The_water_mixing_model_predicts_vasogenic_oedemas_pd_and_r1_from_its_r2()
    {
        // Blystad et al. 2017 (3 T, Table 2): contralateral white matter R1 1.30 s⁻¹, R2 12.5 s⁻¹, PD 66 %; peritumoral oedema R1 0.69,
        // R2 6.5, PD 84 %. The water fraction that turns the white matter's R2 into the oedema's must then give the oedema's PD and R1.
        MrTissue csf = At("csf", 3.0);
        var wm = new MrTissue("brain-white", 3.0, 0.66, 1000 / 1.30, 1000 / 12.5, 1000 / 14.0, 0.0007, -9.0, 0);
        double f = (12.5 - 6.5) / (12.5 - 1000 / csf.T2Ms);

        TissueOverride mixed = MrLesions.MixWater(wm, csf, f, "test");

        output.WriteLine($"Blystad check: f {f:F3}, PD {mixed.ProtonDensity:F3} (0.84), R1 {1000 / mixed.T1Ms!.Value:F3} s^-1 (0.69)");
        Assert.InRange(mixed.ProtonDensity!.Value, 0.79, 0.89);           // measured 0.84 ± 0.05
        Assert.InRange(1000 / mixed.T1Ms!.Value, 0.69 * 0.85, 0.69 * 1.15); // measured 0.69 ± 0.13 s⁻¹
        Assert.Equal(6.5, 1000 / mixed.T2Ms!.Value, 6);
    }

    [Fact]
    public void At_butchers_median_age_the_oedema_adc_is_29_percent_up_and_less_before()
    {
        MrTissue grey = At("brain-grey", 1.5), csf = At("csf", 1.5);
        double Ratio(double hours) =>
            MrLesions.MixWater(grey, csf, MrLesions.OedemaWaterFraction(grey.AdcMm2PerS, csf.AdcMm2PerS, hours), "test").AdcMm2PerS!.Value / grey.AdcMm2PerS;

        Assert.Equal(1.29, Ratio(MrLesions.PerihaematomalAdcAgeHours), 9);
        Assert.Equal(1.0, Ratio(0), 9);
        Assert.True(Ratio(6) < Ratio(12) && Ratio(12) < 1.29 && Ratio(72) > 1.29);
    }

    [Theory]
    [InlineData(1.5)]
    [InlineData(3.0)]
    public void Oedema_is_wetter_than_the_brain_it_is_in(double field)
    {
        IReadOnlyDictionary<string, TissueOverride> o = MrLesions.PerihaematomalOedema(field, 12.0);

        foreach (var (map, key) in new[] { (MrLesions.GreyOedema, "brain-grey"), (MrLesions.WhiteOedema, "brain-white") })
        {
            MrTissue normal = At(key, field), oedema = normal.With(o[map]);
            output.WriteLine($"{field} T {key} at 12 h: PD {normal.ProtonDensity:F3}->{oedema.ProtonDensity:F3}, T1 {normal.T1Ms:F0}->{oedema.T1Ms:F0}, T2 {normal.T2Ms:F1}->{oedema.T2Ms:F1}, ADC {normal.AdcMm2PerS * 1e6:F0}->{oedema.AdcMm2PerS * 1e6:F0}");
            Assert.Equal(key, o[map].TissueKey);
            Assert.True(oedema.T2Ms > normal.T2Ms && oedema.T1Ms > normal.T1Ms, $"{map}: relaxation not longer");
            Assert.True(oedema.ProtonDensity > normal.ProtonDensity && oedema.AdcMm2PerS > normal.AdcMm2PerS, $"{map}: not wetter");
            Assert.True(oedema.T2StarMs <= oedema.T2Ms);
        }
    }

    private const int N = 100;
    private const double Spacing = 2.0, TableMm = 80.0;
    private static readonly string[] Keys = ["brain-grey", "brain-white", "csf", "bone-cortical"];

    /// <summary>White matter to 40 mm, grey to 78 mm, CSF to 80 mm, skull to 86 mm.</summary>
    private static MrHeadModel Ball()
    {
        var maps = Keys.Select(_ => new byte[N * N * N]).ToArray();
        double o = -(N - 1) * Spacing / 2;
        for (int z = 0; z < N; z++)
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    double r = Math.Sqrt(Math.Pow(o + x * Spacing, 2) + Math.Pow(o + y * Spacing, 2) + Math.Pow(o + z * Spacing, 2));
                    int key = r switch { < 40 => 1, < 78 => 0, < TableMm => 2, < 86 => 3, _ => -1 };
                    if (key >= 0) maps[key][(z * N + y) * N + x] = 255;
                }
        return new MrHeadModel(N, N, N, Spacing, (o, o, o), Keys, maps);
    }

    [Fact]
    public void The_oedema_is_cts_rim_round_the_clot_on_its_side()
    {
        MrHeadModel head = Ball();
        var bleed = IntracranialBleed.Intraparenchymal(BleedSide.Left, 30.0, ParenchymalSite.Lobar, ageHours: 12.0);

        MrHeadModel withOedema = MrLesions.WithOedema(head, (0, 0, 0), bleed);

        var keys = withOedema.TissueKeys.ToList();
        int grey = keys.IndexOf(MrLesions.GreyOedema), white = keys.IndexOf(MrLesions.WhiteOedema);
        double radius = CtLesions.EquivalentDiameterMm(30.0) / 2, rim = CtLesions.OedemaRimMm(radius, 12.0);
        // the clot's centre: lobar, 27 mm under the table, azimuth 40°, elevation 20°, on the left (+x), anterior (−y)
        double d = TableMm - 27, az = 40 * Math.PI / 180, el = 20 * Math.PI / 180;
        var c = (X: d * Math.Sin(az) * Math.Cos(el), Y: -d * Math.Cos(az) * Math.Cos(el), Z: d * Math.Sin(el));
        double Oedema(double r, double sign) => withOedema.FractionAt(grey, c.X, c.Y, c.Z + sign * r) + withOedema.FractionAt(white, c.X, c.Y, c.Z + sign * r);
        Assert.True(Oedema(radius * 0.95 + 1.0, +1) > 0.5, "no oedema just outside the clot");
        Assert.True(Oedema(radius * 0.95 + rim + 2.0, +1) < 0.01, "oedema beyond CT's rim");
        Assert.True(Oedema(radius * 0.5, +1) < 0.01, "oedema inside the clot");
        double across = 0;
        for (int i = 0; i < N * N * N; i++)
        {
            int x = i % N;
            if (-(N - 1) * Spacing / 2 + x * Spacing < 0) across += withOedema.Fractions(grey)[i] + withOedema.Fractions(white)[i];
        }
        Assert.Equal(0, across); // the falx
        Assert.Same(head, MrLesions.WithOedema(head, (0, 0, 0), new IntracranialBleed(BleedKind.AcuteSubdural, BleedSide.Left, 10.0)));
    }
}
