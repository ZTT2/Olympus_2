using Olympus.Simulation.Geometry;
using Olympus.Simulation.Materials.Tissues;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Physics.Mr;

/// <summary>
/// Subarachnoid and intraventricular blood on an MR head (D206): where CT puts it (<see cref="CtLesions.CsfBleedPaint"/> on the head's
/// stand-in CT: the convexity sulci, the basal cisterns and Sylvian fissures, or a layer in the ventricles), as bloody CSF. Blood
/// spilled into CSF mixes with it, so the bloody CSF is one fluid: CSF and hyperacute blood in fast exchange at the bleed's blood
/// fraction (CT's: thin subarachnoid layers diluted, intraventricular whole blood), which shortens the CSF's T1 so FLAIR no longer
/// nulls it (acute SAH is brighter than CSF and brain on FLAIR in every case: Noguchi et al., Radiology 1995;196:773-777).
/// </summary>
public static partial class MrLesions
{
    /// <summary>The bloody CSF's fraction map.</summary>
    public const string BloodyCsf = "csf#blood";

    /// <summary>
    /// <paramref name="model"/> with a CSF-space bleed (<see cref="CtLesions.IsCsfKind"/>; others: the model back, 0 mL): every voxel's
    /// CSF that CT fills with blood (the blood's share over the bleed's blood fraction) moves into <see cref="BloodyCsf"/>. Returns the
    /// new model and the blood's volume, mL. Maps other than CSF and the bloody CSF stay shared.
    /// </summary>
    public static (MrHeadModel Model, double VolumeMl) WithCsfBleed(MrHeadModel model, (double X, double Y, double Z) headCentreMm, IntracranialBleed bleed)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(bleed);
        int csf = IndexOf(model.TissueKeys, "csf");
        if (!CtLesions.IsCsfKind(bleed.Kind) || !(bleed.ThicknessMm > 0) || csf < 0) return (model, 0);
        CtVoxelVolume ct = StandInCt(model);
        var centre = new Vec3(headCentreMm.X, -headCentreMm.Y, headCentreMm.Z); // CT's frame: +y anterior
        if (CtLesions.CsfBleedPaint(ct, ct.Hu, bleed, centre, CtLesions.InnerTable(ct, centre)) is not { } painted) return (model, 0);
        var keys = model.TissueKeys.ToList();
        if (!keys.Contains(BloodyCsf)) keys.Add(BloodyCsf);
        int to = keys.IndexOf(BloodyCsf);
        long voxels = (long)model.Nx * model.Ny * model.Nz;
        var maps = new byte[keys.Count][];
        for (int t = 0; t < keys.Count; t++)
            maps[t] = t >= model.TissueKeys.Count ? new byte[voxels] : t == csf || t == to ? model.SharedFractions(t).ToArray() : model.SharedFractions(t);
        int nx = model.Nx, ny = model.Ny;
        double voxelMl = model.SpacingMm * model.SpacingMm * model.SpacingMm / 1000.0;
        var partial = new double[model.Nz];
        Parallel.For(0, model.Nz, k =>
        {
            double sum = 0;
            for (int jj = 0; jj < ny; jj++)
            {
                long from = ((long)k * ny + jj) * nx, row = ((long)k * ny + (ny - 1 - jj)) * nx; // CT's row j' is MR's Ny − 1 − j'
                for (int i = 0; i < nx; i++)
                {
                    float p = painted.Paint[from + i];
                    if (p <= 0) continue;
                    int move = Math.Min((int)Math.Round(p / painted.Fraction * 255), maps[csf][row + i]);
                    if (move <= 0) continue;
                    maps[csf][row + i] -= (byte)move;
                    maps[to][row + i] = (byte)Math.Min(255, maps[to][row + i] + move);
                    sum += move / 255.0 * painted.Fraction * voxelMl;
                }
            }
            partial[k] = sum;
        });
        return (new MrHeadModel(model.Nx, model.Ny, model.Nz, model.SpacingMm, model.OriginMm, keys, maps), partial.Sum());
    }

    /// <summary>
    /// The bloody CSF's override at <paramref name="fieldTesla"/> for <paramref name="bleed"/>: the library's CSF mixed (<see cref="MixWater"/>)
    /// with the hyperacute clot core's blood (oxygenated, <see cref="HyperacuteClotAdc"/>) at the bleed's blood fraction (CT's:
    /// max(<see cref="CtLesions.SubarachnoidMinBloodFraction"/>, layer / <see cref="CtLesions.SubarachnoidFullLayerMm"/>), whole blood
    /// in the ventricles).
    /// </summary>
    public static IReadOnlyDictionary<string, TissueOverride> BloodyCsfOverride(double fieldTesla, IntracranialBleed bleed)
    {
        ArgumentNullException.ThrowIfNull(bleed);
        double fraction = bleed.Kind == BleedKind.Intraventricular ? 1.0
            : Math.Clamp(bleed.ThicknessMm / CtLesions.SubarachnoidFullLayerMm, CtLesions.SubarachnoidMinBloodFraction, 1.0);
        MrTissue csf = MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get("csf"), fieldTesla);
        MrTissue blood = MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get("blood-arterial"), fieldTesla, HyperacuteClot(fieldTesla)[ClotCore]);
        string reason = $"blood in CSF (stand-in): CSF and hyperacute blood in fast exchange, blood fraction {fraction:0.##} (CT's); FLAIR-bright as Noguchi 1995";
        return new Dictionary<string, TissueOverride> { [BloodyCsf] = MixWater(csf, blood, fraction, reason) };
    }
}
