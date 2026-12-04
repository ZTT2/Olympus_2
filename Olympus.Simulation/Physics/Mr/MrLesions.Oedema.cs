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
    /// The oedema's overrides at <paramref name="fieldTesla"/> for a bleed <paramref name="ageHours"/> old: grey and white matter each
    /// mixed (<see cref="MixWater"/>) with the water fraction Butcher's ADC asks of it (<see cref="OedemaWaterFraction"/>). The fluid is
    /// plasma: its T1 is <see cref="PlasmaT1Ms"/>; its PD, T2, T2* and ADC are the library CSF's (stand-ins: no cited plasma values).
    /// </summary>
    public static IReadOnlyDictionary<string, TissueOverride> PerihaematomalOedema(double fieldTesla, double ageHours)
    {
        MrTissue At(string key) => MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get(key), fieldTesla);
        MrTissue plasma = At("csf") with { T1Ms = PlasmaT1Ms(fieldTesla) };
        const string reason = "perihaematomal oedema: brain + plasma-derived water in fast exchange, ADC +29 % at 21 h (Butcher 2004), plasma T1 (Hales 2016), other fluid values CSF's (stand-in)";
        TissueOverride Oedema(string key)
        {
            MrTissue t = At(key);
            return MixWater(t, plasma, OedemaWaterFraction(t.AdcMm2PerS, plasma.AdcMm2PerS, ageHours), reason);
        }
        return new Dictionary<string, TissueOverride> { [GreyOedema] = Oedema("brain-grey"), [WhiteOedema] = Oedema("brain-white") };
    }
}
