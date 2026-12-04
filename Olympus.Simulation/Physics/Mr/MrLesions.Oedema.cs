using Olympus.Simulation.Materials.Tissues;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Physics.Mr;

/// <summary>
/// Perihaematomal oedema on an MR head (D205): the rim CT lays round an intraparenchymal clot (<see cref="CtLesions.OedemaRimMm"/>, CT's
/// age curve), its grey and white matter moved into <see cref="GreyOedema"/> / <see cref="WhiteOedema"/> in proportion to CT's fade, and
/// given the values of brain mixed with plasma-derived water (<see cref="PerihaematomalOedema"/>).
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
    /// The oedema's overrides at <paramref name="fieldTesla"/> for a bleed <paramref name="ageHours"/> old: grey and white matter each
    /// mixed (<see cref="MixWater"/>) with the water fraction Butcher's ADC asks of it (<see cref="OedemaWaterFraction"/>). The fluid is the
    /// library's CSF (stand-in for a plasma filtrate: protein-poor, so its T1 is likely too long).
    /// </summary>
    public static IReadOnlyDictionary<string, TissueOverride> PerihaematomalOedema(double fieldTesla, double ageHours)
    {
        MrTissue At(string key) => MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get(key), fieldTesla);
        MrTissue csf = At("csf");
        const string reason = "perihaematomal oedema: brain + plasma-derived water in fast exchange, ADC +29 % at 21 h (Butcher 2004), CSF as the fluid (stand-in)";
        TissueOverride Oedema(string key)
        {
            MrTissue t = At(key);
            return MixWater(t, csf, OedemaWaterFraction(t.AdcMm2PerS, csf.AdcMm2PerS, ageHours), reason);
        }
        return new Dictionary<string, TissueOverride> { [GreyOedema] = Oedema("brain-grey"), [WhiteOedema] = Oedema("brain-white") };
    }

    /// <summary>
    /// <paramref name="model"/> with the oedema round <paramref name="bleed"/>'s clot (intraparenchymal only; others: the model back): in
    /// CT's rim (<see cref="CtLesions.OedemaRimMm"/> of the clot's equivalent radius at its age) outside the clot, on the bleed's side of
    /// the falx, a share 1 − smoothstep(0, rim, distance) of each voxel's grey and white matter moves into the oedema maps, as CT fades its
    /// oedema. Call it on the model the clot was painted into (<see cref="WithBleed"/>), around the same <paramref name="headCentreMm"/>.
    /// </summary>
    public static MrHeadModel WithOedema(MrHeadModel model, (double X, double Y, double Z) headCentreMm, IntracranialBleed bleed)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(bleed);
        if (bleed.Kind != BleedKind.Intraparenchymal || !(bleed.ThicknessMm > 0) || !model.TissueKeys.Contains("brain-grey")) return model;
        var keys = model.TissueKeys.ToList();
        int bone = keys.IndexOf("bone-cortical");
        if (bone < 0) throw new ArgumentException("The model has no bone-cortical map: the inner table cannot be found.", nameof(model));
        float[] table = InnerTable(model, headCentreMm, bone);
        var (centre, radius) = IphClot(headCentreMm, bleed, table);
        double rim = CtLesions.OedemaRimMm(CtLesions.EquivalentDiameterMm(bleed.VolumeMl) / 2, bleed.AgeHours);
        double scale = Math.Cbrt(IphStretchX * IphStretchY * IphStretchZ), side = bleed.Side == BleedSide.Left ? 1.0 : -1.0;
        foreach (string key in new[] { GreyOedema, WhiteOedema })
            if (!keys.Contains(key)) keys.Add(key);
        int grey = keys.IndexOf("brain-grey"), white = keys.IndexOf("brain-white");
        int greyTo = keys.IndexOf(GreyOedema), whiteTo = keys.IndexOf(WhiteOedema);
        long voxels = (long)model.Nx * model.Ny * model.Nz;
        var maps = new byte[keys.Count][];
        for (int t = 0; t < keys.Count; t++)
            maps[t] = t >= model.TissueKeys.Count ? new byte[voxels]
                : t == grey || t == white || t == greyTo || t == whiteTo ? model.SharedFractions(t).ToArray()
                : model.SharedFractions(t);
        double reach = radius * IphStretchY + rim + model.SpacingMm;
        int I(double v, double o, int n) => Math.Clamp((int)Math.Floor((v - o) / model.SpacingMm), 0, n - 1);
        int i0 = I(centre.X - reach, model.OriginMm.X, model.Nx), i1 = I(centre.X + reach, model.OriginMm.X, model.Nx);
        int j0 = I(centre.Y - reach, model.OriginMm.Y, model.Ny), j1 = I(centre.Y + reach, model.OriginMm.Y, model.Ny);
        int k0 = I(centre.Z - reach, model.OriginMm.Z, model.Nz), k1 = I(centre.Z + reach, model.OriginMm.Z, model.Nz);
        Parallel.For(k0, k1 + 1, k =>
        {
            double z = model.OriginMm.Z + k * model.SpacingMm;
            for (int j = j0; j <= j1; j++)
            {
                double y = model.OriginMm.Y + j * model.SpacingMm;
                for (int i = i0; i <= i1; i++)
                {
                    double x = model.OriginMm.X + i * model.SpacingMm;
                    if (side * (x - headCentreMm.X) < 1.0) continue; // the falx
                    double ux = (x - centre.X) / IphStretchX, uy = (y - centre.Y) / IphStretchY, uz = (z - centre.Z) / IphStretchZ;
                    double dist = (Math.Sqrt(ux * ux + uy * uy + uz * uz) - radius) * scale; // ≈ mm outside the clot
                    if (dist < 0 || dist >= rim) continue;
                    double s = dist / rim, w = 1 - s * s * (3 - 2 * s);
                    long idx = model.Index(i, j, k);
                    Shift(maps[grey], maps[greyTo], idx, w);
                    if (white >= 0) Shift(maps[white], maps[whiteTo], idx, w);
                }
            }
        });
        return new MrHeadModel(model.Nx, model.Ny, model.Nz, model.SpacingMm, model.OriginMm, keys, maps);

        static void Shift(byte[] from, byte[] to, long idx, double w)
        {
            int moved = (int)Math.Round(from[idx] * w);
            if (moved <= 0) return;
            from[idx] -= (byte)moved;
            to[idx] = (byte)Math.Min(255, to[idx] + moved);
        }
    }
}
