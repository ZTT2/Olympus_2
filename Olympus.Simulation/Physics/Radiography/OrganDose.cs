using Olympus.Simulation.Materials;
using Olympus.Simulation.Materials.Tissues;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Physics.Radiography;

/// <summary>The absorbed dose of one ICRP 103 tissue (mGy) and its tissue weighting factor.</summary>
public sealed record TissueDose(string Tissue, double WeightingFactor, double DoseMGy, double MassG);

/// <summary>Organ doses of an exposure and the effective dose they give.</summary>
public sealed record OrganDoseReport(IReadOnlyList<TissueDose> Tissues, double EffectiveDoseMSv, string Method);

/// <summary>
/// Organ doses from a Monte Carlo voxel energy tally (D13): each ICRP 103 tissue is the set of tissue classes (D159) that stand for it in
/// the anatomy, its dose the energy left in the voxels whose dominant label is one of them over their mass. Effective dose
/// E = Σ w_T · H_T with w_R = 1 for photons; the remainder is the mean of the remainder tissues the anatomy has (one sex: male).
/// Limits: red marrow and bone surface take the dose of trabecular bone (no marrow-cavity dosimetry); there is no electron transport
/// (energy is left where the photon interacts); voxels outside the transport grid (far from the field) count as zero dose.
/// </summary>
public static class OrganDose
{
    /// <summary>Source of the weighting factors.</summary>
    public const string WeightsSource = "ICRP Publication 103 (2007), Table 3: tissue weighting factors";

    /// <summary>The ICRP 103 tissues: weighting factor and the tissue classes that stand for each (remainder tissues apart).</summary>
    public static IReadOnlyList<(string Tissue, double W, string[] Classes)> Tissues { get; } =
    [
        ("Red bone marrow", 0.12, ["marrow-red", "bone-trabecular-axial"]),
        ("Colon", 0.12, ["colon-wall"]),
        ("Lung", 0.12, ["lung"]),
        ("Stomach", 0.12, ["stomach-wall"]),
        ("Breast", 0.12, ["breast-glandular"]),
        ("Gonads", 0.08, ["testis", "ovary"]),
        ("Bladder", 0.04, ["bladder-wall"]),
        ("Oesophagus", 0.04, ["oesophagus"]),
        ("Liver", 0.04, ["liver"]),
        ("Thyroid", 0.04, ["thyroid"]),
        ("Bone surface", 0.01, ["bone-cortical", "bone-trabecular-axial", "bone-trabecular-peripheral"]),
        ("Brain", 0.01, ["brain-grey", "brain-white", "cerebellum"]),
        ("Salivary glands", 0.01, ["salivary-gland"]),
        ("Skin", 0.01, ["skin"]),
    ];

    /// <summary>The remainder tissues (ICRP 103 Table 3 footnote, male list) by the tissue classes that stand for them; weight 0.12 in all.</summary>
    public static IReadOnlyList<(string Tissue, string[] Classes)> Remainder { get; } =
    [
        ("Adrenals", ["adrenal"]),
        ("Extrathoracic region", ["airway-wall", "mucosa"]),
        ("Heart", ["myocardium"]),
        ("Kidneys", ["kidney-cortex", "kidney-medulla"]),
        ("Lymphatic nodes", ["lymph-node"]),
        ("Muscle", ["muscle-skeletal"]),
        ("Pancreas", ["pancreas"]),
        ("Prostate", ["prostate"]),
        ("Small intestine", ["small-intestine-wall"]),
        ("Spleen", ["spleen"]),
        ("Thymus", ["thymus"]),
    ];

    /// <summary>Weighting factor of the remainder.</summary>
    public const double RemainderWeight = 0.12;

    /// <summary>
    /// The voxel classes of <paramref name="voxels"/> for a dose tally: per voxel the index of its dominant label's tissue class (−1 for
    /// the world and for materials that are not tissue classes), the class keys and each class's mass in the grid (g).
    /// </summary>
    public static (int[] VoxelClass, string[] ClassKeys, double[] ClassMassG) Classes(VoxelGrid voxels, PhantomMaterialLibrary materials)
    {
        ArgumentNullException.ThrowIfNull(voxels);
        ArgumentNullException.ThrowIfNull(materials);
        int labels = voxels.LabelTable.Count;
        var keys = new List<string>();
        var classOfLabel = new int[labels];
        var density = new double[labels];
        classOfLabel[0] = -1;
        for (int l = 1; l < labels; l++)
        {
            string key = voxels.LabelTable[l].MaterialKey;
            if (!key.StartsWith(TissueClass.MaterialKeyPrefix, StringComparison.Ordinal)) { classOfLabel[l] = -1; continue; }
            string t = key[TissueClass.MaterialKeyPrefix.Length..];
            int i = keys.IndexOf(t);
            if (i < 0) { keys.Add(t); i = keys.Count - 1; }
            classOfLabel[l] = i;
            density[l] = materials.Resolve(key).DensityGPerCm3.Value * voxels.LabelTable[l].DensityScale;
        }
        double voxelCm3 = voxels.Geometry.VoxelVolumeMm3 / 1000.0;
        var mass = new double[keys.Count];
        ReadOnlySpan<ushort> lab = voxels.Labels;
        var voxelClass = new int[lab.Length];
        for (int v = 0; v < lab.Length; v++)
        {
            int c = classOfLabel[lab[v]];
            voxelClass[v] = c;
            if (c >= 0) mass[c] += density[lab[v]] * voxelCm3;
        }
        return (voxelClass, keys.ToArray(), mass);
    }

    /// <summary>Organ doses and effective dose from the energy (keV, whole exposure) and mass (g) of each tissue class.</summary>
    public static OrganDoseReport Compute(IReadOnlyList<string> classKeys, IReadOnlyList<double> classKeV, IReadOnlyList<double> classMassG)
    {
        ArgumentNullException.ThrowIfNull(classKeys);
        var energy = new Dictionary<string, double>(StringComparer.Ordinal);
        var mass = new Dictionary<string, double>(StringComparer.Ordinal);
        for (int i = 0; i < classKeys.Count; i++) { energy[classKeys[i]] = classKeV[i]; mass[classKeys[i]] = classMassG[i]; }
        const double MGyPerKeVPerG = 1.602176634e-16 * 1000.0 * 1000.0; // keV/g → J/kg → mGy
        (double Dose, double Mass) Dose(string[] classes)
        {
            double e = classes.Sum(c => energy.GetValueOrDefault(c)), m = classes.Sum(c => mass.GetValueOrDefault(c));
            return (m > 0 ? e / m * MGyPerKeVPerG : 0.0, m);
        }
        var list = new List<TissueDose>();
        double effective = 0.0;
        foreach ((string name, double w, string[] classes) in Tissues)
        {
            (double d, double m) = Dose(classes);
            list.Add(new TissueDose(name, w, d, m));
            effective += w * d;
        }
        var remainder = Remainder.Select(r => (r.Tissue, Dose(r.Classes))).Where(r => r.Item2.Mass > 0).ToList();
        double remainderDose = remainder.Count > 0 ? remainder.Average(r => r.Item2.Dose) : 0.0;
        list.Add(new TissueDose($"Remainder ({remainder.Count} tissues)", RemainderWeight, remainderDose, remainder.Sum(r => r.Item2.Mass)));
        effective += RemainderWeight * remainderDose;
        return new OrganDoseReport(list, effective,
            "Monte Carlo photon transport (no electron transport), dominant voxel label; red marrow and bone surface from trabecular bone; " + WeightsSource);
    }
}
