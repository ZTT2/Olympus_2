using Olympus.Simulation.Materials.Tissues;

namespace Olympus.Simulation.Physics.Mr;

/// <summary>
/// Lesions painted into an <see cref="MrHeadModel"/> (decision D23): the lesion's tissue moves into its own fraction map
/// (<c>brain-grey#infarct</c>) so a <see cref="TissueOverride"/> can change it alone. The model passed in is not changed; the maps the
/// lesion does not touch are shared with it.
/// </summary>
public static partial class MrLesions
{
    /// <summary>The infarct's fraction maps.</summary>
    public const string GreyInfarct = "brain-grey#infarct", WhiteInfarct = "brain-white#infarct";

    /// <summary>
    /// Ratio of infarct to normal ADC in the first hours: rADC 0.59 ± 0.11 at 1.5 T, under 12 h from onset (Srivastava et al.,
    /// J Med Phys 2008;33:162-170, Table 1).
    /// </summary>
    public const double HyperacuteRelativeAdc = 0.59;

    /// <summary>
    /// The left MCA infarct's ellipsoid, from the brain's centroid in LPS mm (+x is the patient's left): centre offset and semi-axes.
    /// An approximation of the territory's lateral frontal-parietal cortex and corona radiata, not an atlas territory.
    /// </summary>
    public static readonly (double X, double Y, double Z) LeftMcaOffsetMm = (42, -5, 12), LeftMcaRadiiMm = (18, 28, 22);

    /// <summary>
    /// <paramref name="model"/> with a left MCA infarct: grey and white matter inside the ellipsoid (<see cref="LeftMcaOffsetMm"/>,
    /// <see cref="LeftMcaRadiiMm"/> from <paramref name="brainCentreMm"/>) moved into <see cref="GreyInfarct"/> and
    /// <see cref="WhiteInfarct"/> (added when the model lacks them). Returns the new model and the infarct's centre.
    /// </summary>
    public static (MrHeadModel Model, (double X, double Y, double Z) CentreMm) WithLeftMcaInfarct(MrHeadModel model, (double X, double Y, double Z) brainCentreMm) =>
        WithMcaInfarct(model, brainCentreMm, patientLeft: true);

    /// <summary>
    /// <paramref name="model"/> with an MCA infarct on the patient's left (<paramref name="patientLeft"/>) or right: the left MCA ellipsoid
    /// (<see cref="WithLeftMcaInfarct"/>), mirrored across the brain's centroid for the right.
    /// </summary>
    public static (MrHeadModel Model, (double X, double Y, double Z) CentreMm) WithMcaInfarct(MrHeadModel model, (double X, double Y, double Z) brainCentreMm,
        bool patientLeft)
    {
        ArgumentNullException.ThrowIfNull(model);
        double dx = patientLeft ? LeftMcaOffsetMm.X : -LeftMcaOffsetMm.X; // LPS: +x is the patient's left
        var centre = (X: brainCentreMm.X + dx, Y: brainCentreMm.Y + LeftMcaOffsetMm.Y, Z: brainCentreMm.Z + LeftMcaOffsetMm.Z);
        var keys = model.TissueKeys.ToList();
        foreach (string key in new[] { GreyInfarct, WhiteInfarct })
            if (!keys.Contains(key)) keys.Add(key);
        long voxels = (long)model.Nx * model.Ny * model.Nz;
        var maps = new byte[keys.Count][];
        for (int t = 0; t < keys.Count; t++)
            maps[t] = t >= model.TissueKeys.Count ? new byte[voxels]
                : IsMoved(keys[t]) ? model.SharedFractions(t).ToArray()
                : model.SharedFractions(t);
        Move(model, maps, keys, "brain-grey", GreyInfarct, centre);
        Move(model, maps, keys, "brain-white", WhiteInfarct, centre);
        return (new MrHeadModel(model.Nx, model.Ny, model.Nz, model.SpacingMm, model.OriginMm, keys, maps), centre);
    }

    /// <summary>
    /// The hyperacute infarct's overrides for <paramref name="fieldTesla"/>: ADC at <see cref="HyperacuteRelativeAdc"/> of grey and white
    /// matter's library values; T2 and FLAIR left normal, as they are in the first hours (FLAIR change about 4 % in the first 3 h, below
    /// what readers see: Petkova et al., Radiology 2010;257:782-792).
    /// </summary>
    public static IReadOnlyDictionary<string, TissueOverride> HyperacuteInfarct(double fieldTesla)
    {
        double Adc(string key) => MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get(key), fieldTesla).AdcMm2PerS * HyperacuteRelativeAdc;
        const string reason = "hyperacute ischaemic infarct: rADC 0.59 (Srivastava 2008), T2/FLAIR normal (Petkova 2010)";
        return new Dictionary<string, TissueOverride>
        {
            [GreyInfarct] = new("brain-grey", reason) { AdcMm2PerS = Adc("brain-grey") },
            [WhiteInfarct] = new("brain-white", reason) { AdcMm2PerS = Adc("brain-white") },
        };
    }

    private static bool IsMoved(string key) => key is "brain-grey" or "brain-white" or GreyInfarct or WhiteInfarct;

    private static void Move(MrHeadModel model, byte[][] maps, List<string> keys, string from, string to, (double X, double Y, double Z) centre)
    {
        int src = keys.IndexOf(from), dst = keys.IndexOf(to);
        if (src < 0) return;
        byte[] a = maps[src], b = maps[dst];
        var r = LeftMcaRadiiMm;
        for (int z = 0; z < model.Nz; z++)
        {
            double pz = (model.OriginMm.Z + z * model.SpacingMm - centre.Z) / r.Z;
            if (pz * pz > 1) continue;
            for (int y = 0; y < model.Ny; y++)
            {
                double py = (model.OriginMm.Y + y * model.SpacingMm - centre.Y) / r.Y;
                if (pz * pz + py * py > 1) continue;
                for (int x = 0; x < model.Nx; x++)
                {
                    double px = (model.OriginMm.X + x * model.SpacingMm - centre.X) / r.X;
                    if (px * px + py * py + pz * pz > 1) continue;
                    long i = model.Index(x, y, z);
                    b[i] = (byte)Math.Min(255, a[i] + b[i]);
                    a[i] = 0;
                }
            }
        }
    }
}
