using Olympus.Simulation.Materials.Tissues;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Physics.Mr;

/// <summary>
/// Perihaematomal oedema on an MR head (D205): CT's oedema round a parenchymal clot, painted with it by <see cref="WithParenchymal"/>
/// (D211) into <see cref="GreyOedema"/> / <see cref="WhiteOedema"/>, valued as brain mixed with plasma-derived water
/// (<see cref="PerihaematomalOedema"/>).
/// </summary>
public static partial class MrLesions
{
    /// <summary>The oedema's fraction maps.</summary>
    public const string GreyOedema = "brain-grey#oedema", WhiteOedema = "brain-white#oedema";

    /// <summary>
    /// Perihaematomal ADC over the other side's: 1178 ± 213 × 10⁻⁶ mm²/s, 29 % above the contralateral homologous region, 21 patients,
    /// median 21 h from onset, oedema drawn on T2 (Butcher et al., Stroke 2004;35:1879-1885: the oedema is plasma derived).
    /// </summary>
    public const double PerihaematomalRelativeAdc = 1.29;

    /// <summary>Median time from onset to MR in <see cref="PerihaematomalRelativeAdc"/>'s study, h.</summary>
    public const double PerihaematomalAdcAgeHours = 21.0;

    /// <summary>
    /// The fraction of extra, free water in the oedema at <paramref name="ageHours"/> for a tissue of ADC <paramref name="tissueAdc"/>
    /// with the fluid's <paramref name="fluidAdc"/>: in fast exchange the ADC is the volume-weighted mean, so Butcher's +29 % at 21 h
    /// needs f = 0.29 · ADC / (ADC_fluid − ADC); other ages follow CT's oedema growth (<see cref="CtLesions.OedemaAge"/>, D197).
    /// </summary>
    public static double OedemaWaterFraction(double tissueAdc, double fluidAdc, double ageHours)
    {
        double atButcher = (PerihaematomalRelativeAdc - 1) * tissueAdc / (fluidAdc - tissueAdc);
        return Math.Clamp(atButcher * CtLesions.OedemaAge(ageHours) / CtLesions.OedemaAge(PerihaematomalAdcAgeHours), 0, 1);
    }

    /// <summary>
    /// <paramref name="tissue"/> with a fraction <paramref name="water"/> of <paramref name="fluid"/> mixed in, in fast exchange: proton
    /// density and ADC are volume-weighted means, and so are the relaxation rates 1/T1, 1/T2, 1/T2*. Checked against peritumoral
    /// vasogenic oedema (Blystad et al., PLoS ONE 2017;12:e0177135, 3 T): the water fraction that gives its R2 predicts its PD and R1.
    /// </summary>
    public static TissueOverride MixWater(MrTissue tissue, MrTissue fluid, double water, string reason)
    {
        ArgumentNullException.ThrowIfNull(tissue);
        ArgumentNullException.ThrowIfNull(fluid);
        double f = Math.Clamp(water, 0, 1), g = 1 - f;
        double Rate(double a, double b) => 1.0 / (g / a + f / b);
        return new TissueOverride(tissue.Key, reason)
        {
            ProtonDensity = g * tissue.ProtonDensity + f * fluid.ProtonDensity,
            T1Ms = Rate(tissue.T1Ms, fluid.T1Ms),
            T2Ms = Rate(tissue.T2Ms, fluid.T2Ms),
            T2StarMs = Math.Min(Rate(tissue.T2StarMs, fluid.T2StarMs), Rate(tissue.T2Ms, fluid.T2Ms)),
            AdcMm2PerS = g * tissue.AdcMm2PerS + f * fluid.AdcMm2PerS,
        };
    }

    /// <summary>
    /// T1 of blood plasma at <paramref name="fieldTesla"/>, ms: the plasma term of Hales, Kirkham &amp; Clark's blood model,
    /// R1 = 0.496 − 0.023·B0 s⁻¹ (J Cereb Blood Flow Metab 2016;36:370-374, Eq. 6-7; in vitro data at 37 °C, 1.5–7 T; the Hct = 0 limit,
    /// so an extrapolation): 2167 ms at 1.5 T, 2342 ms at 3 T.
    /// </summary>
    public static double PlasmaT1Ms(double fieldTesla) => 1000.0 / (0.496 - 0.023 * fieldTesla);

    /// <summary>
    /// R2 of saline at 37 °C, s⁻¹, the same at every field: Grgac, Li, Huang, Qin &amp; van Zijl, Magn Reson Imaging 2017;38:234-249
    /// (the bulk-water rate of their blood model; used again by Li &amp; van Zijl, NMR Biomed 2020;33:e4207).
    /// </summary>
    public const double SalineR2PerS = 0.36;

    /// <summary>
    /// How plasma's R2 grows with the field, s⁻¹ T⁻¹: the least-squares slope through <see cref="SalineR2PerS"/> of Grgac et al. 2017's
    /// measured plasma R2 at 37 °C (Table 5: 2.23, 5.18, 5.26, 7.29 and 11.2 s⁻¹ at 3, 7, 9.4, 11.7 and 16.4 T). Linear, as the
    /// albumin exchange term is in Li &amp; van Zijl 2020 (Eq. 31a); the line meets the 3 T measurement (2.23 s⁻¹) to 0.1 %.
    /// </summary>
    public const double PlasmaR2PerSPerTesla = 0.6234;

    /// <summary>
    /// T2 of blood plasma at <paramref name="fieldTesla"/>, ms: 1000 / (<see cref="SalineR2PerS"/> + <see cref="PlasmaR2PerSPerTesla"/>·B0).
    /// 448 ms at 3 T (measured: 1000 / 2.23); 772 ms at 1.5 T, below Grgac's lowest field, so an extrapolation along the line. The line is
    /// pinned to saline at 0 T; a free-intercept fit to the same data (intercept 0.08, slope 0.647 s⁻¹ T⁻¹) gives ~950 ms, so plasma's
    /// 1.5 T T2 is about 770-950 ms. Grgac's CPMG echo spacing is not a clinical TSE's, and exchange R2 depends on it a little.
    /// </summary>
    public static double PlasmaT2Ms(double fieldTesla) => 1000.0 / (SalineR2PerS + PlasmaR2PerSPerTesla * fieldTesla);

    /// <summary>
    /// Diffusion coefficient of water in plasma at 37 °C, mm²/s: Stanisz, Li, Wright &amp; Henkelman, Magn Reson Med 1998;39:223-233, as
    /// used for plasma by Funck, Laun &amp; Wetscherek, Magn Reson Med 2018;79:2752-2758 (Methods, "Dp = 2.75·10⁻³ mm²/s").
    /// </summary>
    public const double PlasmaAdcMm2PerS = 2.75e-3;

    /// <summary>
    /// Water's share of plasma's volume: 0.95, the albumin taking the other 5 % (Li &amp; van Zijl, NMR Biomed 2020;33:e4207, Methods,
    /// "bulk water volume fraction fV,water was 0.95"; the same 0.95 is Funck et al. 2018's free-water concentration in plasma).
    /// </summary>
    public const double PlasmaWaterFraction = 0.95;

    /// <summary>
    /// Blood plasma as an MR tissue at <paramref name="fieldTesla"/>: T1 <see cref="PlasmaT1Ms"/>, T2 <see cref="PlasmaT2Ms"/> and T2* the
    /// same (a free fluid with no mesoscopic dephasing, as the library's CSF), ADC <see cref="PlasmaAdcMm2PerS"/>, PD the library CSF's
    /// × <see cref="PlasmaWaterFraction"/> (CSF taken as free water). Susceptibility and fat are the CSF's.
    /// </summary>
    public static MrTissue Plasma(double fieldTesla)
    {
        MrTissue csf = MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get("csf"), fieldTesla);
        double t2 = PlasmaT2Ms(fieldTesla);
        return csf with
        {
            ProtonDensity = csf.ProtonDensity * PlasmaWaterFraction,
            T1Ms = PlasmaT1Ms(fieldTesla),
            T2Ms = t2,
            T2StarMs = t2,
            AdcMm2PerS = PlasmaAdcMm2PerS,
        };
    }

    /// <summary>
    /// The oedema's overrides at <paramref name="fieldTesla"/> for a bleed <paramref name="ageHours"/> old: grey and white matter each
    /// mixed (<see cref="MixWater"/>) with the water fraction Butcher's ADC asks of it (<see cref="OedemaWaterFraction"/>). The fluid is
    /// <see cref="Plasma"/> (every value cited; D225).
    /// </summary>
    public static IReadOnlyDictionary<string, TissueOverride> PerihaematomalOedema(double fieldTesla, double ageHours)
    {
        MrTissue At(string key) => MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get(key), fieldTesla);
        MrTissue plasma = Plasma(fieldTesla);
        const string reason = "perihaematomal oedema: brain + plasma-derived water in fast exchange, ADC +29 % at 21 h (Butcher 2004); plasma T1 (Hales 2016), T2 (Grgac 2017), ADC (Stanisz 1998), water 0.95 (Li 2020)";
        TissueOverride Oedema(string key)
        {
            MrTissue t = At(key);
            return MixWater(t, plasma, OedemaWaterFraction(t.AdcMm2PerS, plasma.AdcMm2PerS, ageHours), reason);
        }
        return new Dictionary<string, TissueOverride> { [GreyOedema] = Oedema("brain-grey"), [WhiteOedema] = Oedema("brain-white") };
    }
}
