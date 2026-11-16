namespace Olympus.Simulation.Physics.Ct.ReconKernels;

/// <summary>
/// A Siemens-style kernel's resolution index (the two digits of "Br40") as a 50 % MTF frequency ρ50 at the isocentre, lp/cm (plan
/// decision P15). <see cref="NominalRho50LpPerCm"/> is Siemens' published table ("to achieve 4 lp/cm use index 40"); measured scanners
/// sit below it, more so at high indices, so the <see cref="TargetRho50LpPerCm"/> Olympus aims at is η(index) × table, with vascular
/// kernels at <see cref="MeasuredRho50Factor.VascularTargetFactor"/> times that. Values come from <see cref="SiemensStyleTable"/>.
/// </summary>
public static class ResolutionIndex
{
    /// <summary>
    /// Siemens' nominal ρ50 (lp/cm) at <paramref name="index"/>: log ρ50 interpolated linearly between the table's entries, and outside them
    /// (below index 5, above 68) the fit ρ50 = 2^((index − offset)/per-doubling).
    /// </summary>
    public static double NominalRho50LpPerCm(int index, SiemensStyleTable? table = null)
    {
        ResolutionIndexTable t = (table ?? SiemensStyleTable.BuiltIn).ResolutionTable;
        IReadOnlyList<int> idx = t.Index;
        IReadOnlyList<double> rho = t.Rho50LpPerCm;
        if (index < idx[0] || index > idx[^1]) return Math.Pow(2.0, (index - t.FitIndexOffset) / t.FitIndexPerDoubling);
        for (int k = 0; k < idx.Count - 1; k++)
        {
            if (index > idx[k + 1]) continue;
            double w = (index - idx[k]) / (double)(idx[k + 1] - idx[k]);
            return Math.Exp((1.0 - w) * Math.Log(rho[k]) + w * Math.Log(rho[k + 1]));
        }
        return rho[^1];
    }

    /// <summary>
    /// The measured-scanner factor η at <paramref name="index"/>: min(1, η_ref − slope·(index − index_ref)), with the head slope for
    /// <see cref="SiemensKernelType.Head"/> kernels and the body slope for every other type.
    /// </summary>
    public static double MeasuredFactor(SiemensKernelType type, int index, SiemensStyleTable? table = null)
    {
        MeasuredRho50Factor m = (table ?? SiemensStyleTable.BuiltIn).MeasuredFactor;
        double slope = type == SiemensKernelType.Head ? m.HeadSlopePerIndex : m.BodySlopePerIndex;
        return Math.Min(1.0, m.AtReference - slope * (index - m.ReferenceIndex));
    }

    /// <summary>The ρ50 (lp/cm, at the isocentre) <paramref name="kernel"/> aims at: η × table, × the vascular factor for sub-type v.</summary>
    public static double TargetRho50LpPerCm(KernelName kernel, SiemensStyleTable? table = null)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        SiemensStyleTable t = table ?? SiemensStyleTable.BuiltIn;
        double target = MeasuredFactor(kernel.Type, kernel.Index, t) * NominalRho50LpPerCm(kernel.Index, t);
        return kernel.SubType == KernelName.VascularSubType ? target * t.MeasuredFactor.VascularTargetFactor : target;
    }
}
