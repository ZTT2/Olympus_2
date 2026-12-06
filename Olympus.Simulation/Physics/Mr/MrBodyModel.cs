using Olympus.Simulation.Phantoms.Voxel;
using Olympus.Simulation.Physics.Transport;

namespace Olympus.Simulation.Physics.Mr;

/// <summary>
/// A voxel body (<see cref="CtVoxelVolume"/>, ideally without its contrast) and its organ labels (<see cref="BodyLabels"/>, TotalSegmentator
/// classes) as an MR model (<see cref="MrHeadModel"/>: per-tissue volume fractions on a cubic LPS grid) for the MR engine (D253). A labelled
/// voxel takes its class's tissue of the tissue library (<see cref="TissueOf"/>): organs, blood in the heart and the large vessels, the
/// lungs, the labelled muscles, the spinal cord and the brain (half grey, half white matter: the CT does not tell them apart). Gas in a
/// labelled organ (below <see cref="GasHu"/>) is air. A labelled bone is cortical bone and marrow mixed by CT number as D218's map mixes
/// soft tissue and bone (<see cref="VoxelTissueMap.SoftHu"/> to <see cref="VoxelTissueMap.CorticalBoneHu"/>): red marrow in the axial
/// skeleton (spine, ribs, sternum, pelvis, shoulder girdle, skull), yellow in the femora and humeri (a simplification: an adult's femoral
/// and humeral heads keep some red marrow), yellow wherever the bone's CT number is fat's. Every other voxel (skin, the unlabelled muscles and fat, the classes with no
/// complete MR values yet: adrenals, thyroid, costal cartilage) is mapped by CT number with D218's thresholds: air below
/// <see cref="VoxelTissueMap.AirHu"/>, adipose and air to <see cref="VoxelTissueMap.FatHu"/>, adipose and skeletal muscle mixed to
/// <see cref="VoxelTissueMap.SoftHu"/>, muscle to <see cref="VoxelTissueMap.BoneStartHu"/>, then muscle and cortical bone. Each model voxel
/// averages 2 × 2 × 2 points (nearest CT voxel and label each), so organ edges are partial volumes. The volume's phantom frame (+y anterior)
/// becomes LPS (+y posterior) by reversing y, as the radiograph does.
/// </summary>
public static class MrBodyModel
{
    /// <summary>Version of the mapping, for cache keys.</summary>
    public const string Version = "mr-body-1";

    /// <summary>Below this CT number a labelled organ's voxel is gas (bowel or stomach gas, the trachea's air): generic, between air and fat.</summary>
    public const double GasHu = -500.0;

    /// <summary>The tissue keys a model can hold, in map order.</summary>
    public static IReadOnlyList<string> TissueKeys { get; } =
    [
        "adipose", "muscle-skeletal", "bone-cortical", "marrow-red", "marrow-yellow", "lung", "liver", "spleen", "pancreas", "kidney-cortex",
        "gallbladder-bile", "stomach-wall", "small-intestine-wall", "colon-wall", "oesophagus", "urine", "blood-arterial", "blood-venous",
        "brain-grey", "brain-white", "spinal-cord", MrLesions.ClotCore,
    ];

    private enum Rule : byte { ByCtNumber, Organ, Lung, RedMarrowBone, YellowMarrowBone, Brain, Air }

    private static readonly int Adipose = Index("adipose"), Muscle = Index("muscle-skeletal"), Cortical = Index("bone-cortical"),
        RedMarrow = Index("marrow-red"), Clot = Index(MrLesions.ClotCore), YellowMarrow = Index("marrow-yellow"), Lung = Index("lung"), Grey = Index("brain-grey"), White = Index("brain-white");

    private static int Index(string key) => TissueKeys.ToList().IndexOf(key);

    /// <summary>
    /// The tissue library key of TotalSegmentator class <paramref name="labelName"/>, or null when it is mapped by CT number. Bones give
    /// their marrow ("marrow-red" or "marrow-yellow"; cortical bone comes from the CT number), the brain "brain-grey" (with white matter),
    /// the trachea "air".
    /// </summary>
    public static string? TissueOf(string labelName)
    {
        ArgumentNullException.ThrowIfNull(labelName);
        (Rule rule, int tissue) = RuleOf(labelName);
        return rule switch
        {
            Rule.ByCtNumber => null,
            Rule.Air => "air",
            Rule.Brain => "brain-grey",
            _ => TissueKeys[tissue],
        };
    }

    private static (Rule Rule, int Tissue) RuleOf(string labelName)
    {
        string n = labelName.ToLowerInvariant();
        static bool Starts(string s, params string[] prefixes) => prefixes.Any(p => s.StartsWith(p, StringComparison.Ordinal));
        if (Starts(n, "lung_")) return (Rule.Lung, Lung);
        if (Starts(n, "femur_", "humerus_")) return (Rule.YellowMarrowBone, YellowMarrow);
        if (Starts(n, "vertebrae_", "rib_", "hip_", "scapula_", "clavicula_") || n is "sacrum" or "sternum" or "skull") return (Rule.RedMarrowBone, RedMarrow);
        if (n == "brain") return (Rule.Brain, Grey);
        if (n == "trachea") return (Rule.Air, -1);
        if (Starts(n, "gluteus_", "autochthon_", "iliopsoas_")) return (Rule.Organ, Muscle);
        string? key = n switch
        {
            "liver" => "liver",
            "spleen" => "spleen",
            "pancreas" => "pancreas",
            "kidney_left" or "kidney_right" => "kidney-cortex",
            "gallbladder" => "gallbladder-bile",
            "stomach" => "stomach-wall",
            "duodenum" or "small_bowel" => "small-intestine-wall",
            "colon" => "colon-wall",
            "esophagus" => "oesophagus",
            "urinary_bladder" => "urine",
            "spinal_cord" => "spinal-cord",
            "heart" or "aorta" or "brachiocephalic_trunk" or "atrial_appendage_left" or "pulmonary_artery" => "blood-arterial",
            "superior_vena_cava" or "inferior_vena_cava" or "portal_vein_and_splenic_vein" or "pulmonary_vein" => "blood-venous",
            _ when Starts(n, "subclavian_artery", "common_carotid_artery", "iliac_artery") => "blood-arterial",
            _ when Starts(n, "brachiocephalic_vein", "iliac_vena") => "blood-venous",
            _ => null,
        };
        return key is null ? (Rule.ByCtNumber, -1) : (Rule.Organ, Index(key));
    }

    /// <summary>
    /// The MR model of <paramref name="volume"/> between <paramref name="zMinMm"/> and <paramref name="zMaxMm"/> (phantom z, mm) on cubic voxels
    /// of <paramref name="spacingMm"/>, cropped across to the body (CT number above <see cref="GasHu"/>). Only the tissues present get a map.
    /// </summary>
    /// <remarks>
    /// <paramref name="blood"/> (D264): the share of each CT voxel that is painted blood (<see cref="PaintedBody.Blood"/>, the volume's
    /// layout), or null. That share of a voxel is <see cref="MrLesions.ClotCore"/> (hyperacute blood: give the study
    /// <see cref="MrLesions.HyperacuteClot"/>'s overrides), the rest is mapped as usual. <paramref name="chestLesions"/> (D275): the volume has
    /// <see cref="VoxelChestLesions"/> painted in, whose haemothorax is lung-labelled voxels at exactly <see cref="BodyLesions.HaematomaHu"/>.
    /// </remarks>
    public static MrHeadModel FromCt(CtVoxelVolume volume, BodyLabels labels, double spacingMm, double zMinMm, double zMaxMm,
        int maxDegreeOfParallelism = -1, CancellationToken cancellationToken = default, byte[]? blood = null, bool chestLesions = false)
    {
        ArgumentNullException.ThrowIfNull(volume);
        ArgumentNullException.ThrowIfNull(labels);
        if (!(spacingMm > 0)) throw new ArgumentOutOfRangeException(nameof(spacingMm), spacingMm, "The spacing must be positive.");
        if (blood is not null && blood.LongLength != volume.Hu.LongLength) throw new ArgumentException("The blood shares must match the volume.", nameof(blood));
        zMinMm = Math.Max(zMinMm, volume.OriginMm.Z);
        zMaxMm = Math.Min(zMaxMm, volume.OriginMm.Z + (volume.Nz - 1) * volume.DzMm);
        if (!(zMaxMm > zMinMm)) throw new ArgumentException("The z range does not overlap the volume.", nameof(zMinMm));

        // The body's box across (phantom x and y) in the range.
        int k0 = Math.Max(0, (int)Math.Floor((zMinMm - volume.OriginMm.Z) / volume.DzMm));
        int k1 = Math.Min(volume.Nz - 1, (int)Math.Ceiling((zMaxMm - volume.OriginMm.Z) / volume.DzMm));
        int iMin = volume.Nx, iMax = -1, jMin = volume.Ny, jMax = -1;
        object gate = new();
        var options = new ParallelOptions { MaxDegreeOfParallelism = maxDegreeOfParallelism, CancellationToken = cancellationToken };
        Parallel.For(k0, k1 + 1, options, k =>
        {
            int a = volume.Nx, b = -1, c = volume.Ny, d = -1;
            for (int j = 0; j < volume.Ny; j++)
                for (int i = 0; i < volume.Nx; i++)
                    if (volume.Hu[((long)k * volume.Ny + j) * volume.Nx + i] > GasHu) { a = Math.Min(a, i); b = Math.Max(b, i); c = Math.Min(c, j); d = Math.Max(d, j); }
            if (b < 0) return;
            lock (gate) { iMin = Math.Min(iMin, a); iMax = Math.Max(iMax, b); jMin = Math.Min(jMin, c); jMax = Math.Max(jMax, d); }
        });
        if (iMax < 0) throw new ArgumentException("No body in the z range.", nameof(zMinMm));
        double margin = 2 * spacingMm;
        double x0 = volume.OriginMm.X + iMin * volume.DxMm - margin, x1 = volume.OriginMm.X + iMax * volume.DxMm + margin;
        double yA0 = volume.OriginMm.Y + jMin * volume.DyMm - margin, yA1 = volume.OriginMm.Y + jMax * volume.DyMm + margin; // phantom y (anterior +)
        int nx = (int)Math.Ceiling((x1 - x0) / spacingMm) + 1, ny = (int)Math.Ceiling((yA1 - yA0) / spacingMm) + 1, nz = (int)Math.Ceiling((zMaxMm - zMinMm) / spacingMm) + 1;
        var origin = (X: x0, Y: -yA1, Z: zMinMm); // LPS: y = -(phantom y), so the most anterior row comes first

        var rules = new (Rule Rule, int Tissue)[256];
        foreach ((int id, string name) in labels.Classes)
            if (id is > 0 and < 256) rules[id] = RuleOf(name);

        int tissues = TissueKeys.Count;
        long n = (long)nx * ny * nz;
        var maps = new byte[tissues][];
        var mapGate = new object();
        double h = spacingMm / 4;
        Parallel.For(0, nz, options, () => new double[tissues], (z, _, acc) =>
        {
            for (int y = 0; y < ny; y++)
                for (int x = 0; x < nx; x++)
                {
                    Array.Clear(acc);
                    double cx = origin.X + x * spacingMm, cy = origin.Y + y * spacingMm, cz = origin.Z + z * spacingMm;
                    for (int s = 0; s < 8; s++)
                    {
                        double px = cx + ((s & 1) == 0 ? -h : h), py = -(cy + ((s & 2) == 0 ? -h : h)), pz = cz + ((s & 4) == 0 ? -h : h);
                        int i = (int)Math.Round((px - volume.OriginMm.X) / volume.DxMm), j = (int)Math.Round((py - volume.OriginMm.Y) / volume.DyMm),
                            k = (int)Math.Round((pz - volume.OriginMm.Z) / volume.DzMm);
                        short hu = volume.At(i, j, k);
                        if (hu <= VoxelTissueMap.AirHu) continue;
                        byte id = (uint)i < (uint)volume.Nx && (uint)j < (uint)volume.Ny && (uint)k < (uint)volume.Nz ? labels.AtBodyVoxel(volume, i, j, k) : (byte)0;
                        double share = blood is null || (uint)i >= (uint)volume.Nx || (uint)j >= (uint)volume.Ny || (uint)k >= (uint)volume.Nz
                            ? 0 : blood[((long)k * volume.Ny + j) * volume.Nx + i] / 255.0;
                        if (share > 0) acc[Clot] += share / 8;
                        Add(hu, rules[id], acc, (1 - share) / 8, chestLesions);
                    }
                    long index = ((long)z * ny + y) * nx + x;
                    for (int t = 0; t < tissues; t++)
                    {
                        if (acc[t] <= 0) continue;
                        byte value = (byte)Math.Clamp(Math.Round(acc[t] * 255), 0, 255);
                        if (value == 0) continue;
                        byte[]? map = Volatile.Read(ref maps[t]);
                        if (map is null) lock (mapGate) map = maps[t] ??= new byte[n];
                        map[index] = value;
                    }
                }
            return acc;
        }, _ => { });

        var keys = new List<string>();
        var present = new List<byte[]>();
        for (int t = 0; t < tissues; t++)
            if (maps[t] is { } map) { keys.Add(TissueKeys[t]); present.Add(map); }
        return new MrHeadModel(nx, ny, nz, spacingMm, origin, keys, present.ToArray());
    }

    private static void Add(double hu, (Rule Rule, int Tissue) rule, double[] acc, double w, bool chestLesions = false)
    {
        switch (rule.Rule)
        {
            case Rule.Air:
                return;
            case Rule.Lung:
                // D275: a lung voxel is inflated lung (the library's lung: its PD and susceptibility hold its air), except air in a
                // pneumothorax, airless lung (collapsed, or vessels and consolidation: soft tissue, muscle's values as a stand-in) and, where
                // the chest painter put it (VoxelChestLesions), haemothorax blood
                if (hu <= VoxelTissueMap.AirHu) return;
                if (chestLesions && hu == BodyLesions.HaematomaHu) { acc[Clot] += w; return; }
                acc[hu > VoxelTissueMap.FatHu ? Muscle : Lung] += w;
                return;
            case Rule.Organ:
                if (hu < GasHu) return;
                acc[rule.Tissue] += w;
                return;
            case Rule.Brain:
                acc[Grey] += w / 2;
                acc[White] += w / 2;
                return;
            case Rule.RedMarrowBone or Rule.YellowMarrowBone:
            {
                int marrow = hu < VoxelTissueMap.FatHu ? YellowMarrow : rule.Tissue;
                double bone = Math.Clamp((hu - VoxelTissueMap.SoftHu) / (VoxelTissueMap.CorticalBoneHu - VoxelTissueMap.SoftHu), 0, 1);
                acc[Cortical] += w * bone;
                acc[marrow] += w * (1 - bone);
                return;
            }
        }
        // By CT number (D218's thresholds).
        if (hu < VoxelTissueMap.FatHu)
        {
            acc[Adipose] += w * Math.Clamp((hu - VoxelTissueMap.AirHu) / (VoxelTissueMap.FatHu - VoxelTissueMap.AirHu), 0, 1);
            return;
        }
        if (hu < VoxelTissueMap.SoftHu)
        {
            double f = (hu - VoxelTissueMap.FatHu) / (VoxelTissueMap.SoftHu - VoxelTissueMap.FatHu);
            acc[Adipose] += w * (1 - f);
            acc[Muscle] += w * f;
            return;
        }
        if (hu < VoxelTissueMap.BoneStartHu)
        {
            acc[Muscle] += w;
            return;
        }
        double b = Math.Clamp((hu - VoxelTissueMap.SoftHu) / (VoxelTissueMap.CorticalBoneHu - VoxelTissueMap.SoftHu), 0, 1);
        acc[Muscle] += w * (1 - b);
        acc[Cortical] += w * b;
    }
}
