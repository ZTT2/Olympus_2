using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Physics.Transport;

/// <summary>
/// How a voxel phantom's CT numbers become transport materials (<see cref="VoxelTissueMap"/>): the organ labels that tell enhanced
/// organs and vessels from bone, and the iodine of a contrast phase (D217's <see cref="IodineMap"/>).
/// </summary>
public sealed record VoxelTissueOptions
{
    /// <summary>The body's organ labels (D209); null maps by CT number alone (an enhanced organ above 100 HU then reads as a little bone).</summary>
    public BodyLabels? Labels { get; init; }

    /// <summary>
    /// The phantom's iodine (D217, <see cref="ContrastPhases"/>); null = none. Each voxel's iodine share of its CT number
    /// (<see cref="IodineMap.SourceHuPerMgPerMl"/> per mg/mL) is taken off before its tissue is mapped, and the iodine is transported as
    /// <see cref="VoxelTissueMap.IodineMaterial"/> at c/1000 g/cm³.
    /// </summary>
    public IodineMap? Iodine { get; init; }

    /// <summary>The settings that change a grid, for cache keys (the labels and the iodine by their own content hashes).</summary>
    public string KeyText => FormattableString.Invariant(
        $"{VoxelTissueMap.Version};labels={(Labels is null ? "none" : VoxelTissueMap.LabelsHash(Labels))};iodine={Iodine?.ContentHash ?? "none"}");
}
/// <summary>
/// CT number (and organ label) to transport tissue, after Schneider, Bortfeld and Schlegel 2000 (Phys. Med. Biol. 45:459, CT number
/// segments to ICRU tissues with density scaled linearly in each): below −950 HU vacuum (the transport's air); lung (ICRU-44) to −400 HU
/// (always for a lung label below −100 HU) at density 1.05·(HU + 1000)/1040; adipose (ICRU-44) to −100 HU at 0.95·(HU + 1000)/900;
/// adipose and soft tissue (blood for a vessel or heart label) mixed by volume from −100 to +40 HU; soft tissue at 1.06·(HU + 1000)/1040
/// to +100 HU; above, soft tissue and cortical bone (ICRU-44, 1.92 g/cm³) mixed by volume up to <see cref="CorticalBoneHu"/>, and bone
/// alone above. An organ or vessel label that is not bone keeps soft tissue (or blood) above 100 HU, density scaled and capped at
/// <see cref="MaxSoftDensity"/>, because a contrast scan's enhanced organs are not bone. Result: partial densities (g/cm³) per
/// <see cref="Materials"/> slot.
/// </summary>
public static class VoxelTissueMap
{
    /// <summary>Version of the mapping (part of every scatter key of a voxel run).</summary>
    public const string Version = "voxel-tissue-1";

    /// <summary>Material slots of the map.</summary>
    public const int Lung = 0, Adipose = 1, Soft = 2, Blood = 3, Bone = 4, Iodine = 5, Count = 6;

    /// <summary>Below this CT number a voxel is vacuum (air).</summary>
    public const double AirHu = -950.0;

    /// <summary>Upper end of plain lung, HU.</summary>
    public const double LungHu = -400.0;

    /// <summary>Adipose's CT number, HU (the lower end of the fat/soft mixture).</summary>
    public const double FatHu = -100.0;

    /// <summary>Soft tissue's CT number, HU (the upper end of the fat/soft mixture).</summary>
    public const double SoftHu = 40.0;

    /// <summary>Above this CT number an unlabelled voxel holds bone.</summary>
    public const double BoneStartHu = 100.0;

    /// <summary>Cortical bone's CT number at 120 kV, HU (bone alone above).</summary>
    public const double CorticalBoneHu = 1500.0;

    /// <summary>Highest density of an enhanced organ's soft tissue, g/cm³.</summary>
    public const double MaxSoftDensity = 1.25;

    /// <summary>Pure iodine (Z 53, NIST XCOM via <see cref="Physics.Ct.VoxelIodine"/>): the iodine slot; its density is carried by the concentration.</summary>
    public static PhantomMaterial IodineMaterial { get; } = new("voxel-iodine", "Iodine", "elemental (contrast medium)", Physics.Ct.VoxelIodine.MassFractions,
        Physics.Ct.VoxelIodine.Source, new Sourced<double>(4.93, Physics.Ct.VoxelIodine.Source));

    /// <summary>The materials of the slots.</summary>
    public static IReadOnlyList<PhantomMaterial> Materials() =>
        [BuiltInMaterials.Lung, BuiltInMaterials.Adipose, BuiltInMaterials.SoftTissue, BuiltInMaterials.Blood, BuiltInMaterials.CorticalBone,
         IodineMaterial];

    /// <summary>What a label class is to the map.</summary>
    public enum LabelKind : byte
    {
        /// <summary>No label, or a class the map does not use.</summary>
        None,

        /// <summary>A lung lobe.</summary>
        Lung,

        /// <summary>A bone (vertebra, rib, hip, femur …).</summary>
        Bone,

        /// <summary>A vessel or the heart (blood).</summary>
        Blood,

        /// <summary>Any other organ (soft tissue, enhanced or not).</summary>
        Organ,
    }

    /// <summary>The kind of each label id of <paramref name="labels"/> (index = id).</summary>
    public static LabelKind[] Kinds(BodyLabels labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        var kinds = new LabelKind[256];
        foreach ((int id, string name) in labels.Classes)
            if (id is > 0 and < 256) kinds[id] = KindOf(name);
        return kinds;
    }

    /// <summary>The kind of the TotalSegmentator class <paramref name="name"/>.</summary>
    public static LabelKind KindOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        string n = name.ToLowerInvariant();
        if (n.StartsWith("lung_", StringComparison.Ordinal)) return LabelKind.Lung;
        if (n.StartsWith("vertebrae_", StringComparison.Ordinal) || n.StartsWith("rib_", StringComparison.Ordinal) || n is "sacrum" or "sternum" or "skull"
            || n.StartsWith("hip_", StringComparison.Ordinal) || n.StartsWith("femur_", StringComparison.Ordinal) || n.StartsWith("humerus_", StringComparison.Ordinal)
            || n.StartsWith("scapula_", StringComparison.Ordinal) || n.StartsWith("clavicula_", StringComparison.Ordinal) || n == "costal_cartilages")
            return LabelKind.Bone;
        if (n is "heart" or "aorta" or "pulmonary_vein" or "brachiocephalic_trunk" or "superior_vena_cava" or "inferior_vena_cava" or "portal_vein_and_splenic_vein"
            or "atrial_appendage_left" || n.StartsWith("subclavian_artery", StringComparison.Ordinal) || n.StartsWith("common_carotid_artery", StringComparison.Ordinal)
            || n.StartsWith("brachiocephalic_vein", StringComparison.Ordinal) || n.StartsWith("iliac_", StringComparison.Ordinal))
            return LabelKind.Blood;
        return n is "trachea" ? LabelKind.None : LabelKind.Organ;
    }

    /// <summary>
    /// Adds the partial densities (g/cm³) of a voxel of <paramref name="hu"/> with label kind <paramref name="kind"/> and
    /// <paramref name="iodineMgPerMl"/> of iodine to <paramref name="into"/> (length <see cref="Count"/>), times <paramref name="weight"/>.
    /// </summary>
    public static void Add(double hu, LabelKind kind, double iodineMgPerMl, double iodineHuPerMgPerMl, Span<double> into, double weight = 1.0)
    {
        if (iodineMgPerMl > 0)
        {
            into[Iodine] += weight * iodineMgPerMl / 1000.0;
            hu -= iodineMgPerMl * iodineHuPerMgPerMl;
        }
        if (hu < AirHu) return;
        int soft = kind == LabelKind.Blood ? Blood : Soft;
        double softRho = (soft == Blood ? BuiltInMaterials.Blood : BuiltInMaterials.SoftTissue).DensityGPerCm3.Value;
        if (hu < LungHu || (kind == LabelKind.Lung && hu < FatHu))
        {
            into[Lung] += weight * BuiltInMaterials.Lung.DensityGPerCm3.Value * (hu + 1000.0) / (1000.0 + SoftHu);
            return;
        }
        double fatRho = BuiltInMaterials.Adipose.DensityGPerCm3.Value;
        if (hu < FatHu)
        {
            into[Adipose] += weight * fatRho * (hu + 1000.0) / (1000.0 + FatHu);
            return;
        }
        if (hu < SoftHu)
        {
            double f = (hu - FatHu) / (SoftHu - FatHu);
            into[Adipose] += weight * fatRho * (1.0 - f);
            into[soft] += weight * softRho * f;
            return;
        }
        if (hu < BoneStartHu || kind is LabelKind.Organ or LabelKind.Blood or LabelKind.Lung)
        {
            into[soft] += weight * Math.Min(MaxSoftDensity, softRho * (hu + 1000.0) / (1000.0 + SoftHu));
            return;
        }
        double boneRho = BuiltInMaterials.CorticalBone.DensityGPerCm3.Value;
        if (hu < CorticalBoneHu)
        {
            double b = (hu - SoftHu) / (CorticalBoneHu - SoftHu);
            into[Soft] += weight * softRho * (1.0 - b);
            into[Bone] += weight * boneRho * b;
            return;
        }
        into[Bone] += weight * boneRho * Math.Min(1.3, (hu + 1000.0) / (CorticalBoneHu + 1000.0));
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BodyLabels, string> Hashes = new();

    /// <summary>SHA-256 (hex) of <paramref name="labels"/>' grid, ids and class names, computed once per instance.</summary>
    public static string LabelsHash(BodyLabels labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        return Hashes.GetValue(labels, l =>
        {
            using var sha = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
            sha.AppendData(System.Text.Encoding.UTF8.GetBytes(FormattableString.Invariant(
                $"{l.Nx},{l.Ny},{l.Nz};{l.DxMm:R},{l.DyMm:R},{l.DzMm:R};{string.Join(",", l.Classes.OrderBy(c => c.Key).Select(c => c.Key + "=" + c.Value))};")));
            sha.AppendData(l.Ids);
            return Convert.ToHexStringLower(sha.GetHashAndReset());
        });
    }
}
