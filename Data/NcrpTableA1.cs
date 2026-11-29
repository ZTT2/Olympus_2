using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Data;

/// <summary>
/// NCRP Report No. 147, Table A.1: fits of transmission for broad primary x-ray beams to
/// Equation A.2 (the Archer equation), thickness x in millimetres.
///
///   B(x) = [(1 + β/α)·e^(αγx) − β/α]^(−1/γ)
///
/// Footnotes from the table:
///   a) Concrete fits assume standard-weight concrete.
///   b) 25–35 kVp data are for molybdenum-anode tubes; all other data are for tungsten-anode
///      tubes. Data of Archer et al. (1994), Legare et al. (1978) and Simpkin (1987a),
///      interpolated to 5 kVp intervals (Simpkin, 1995).
///
/// Table A.1 has no lead or gypsum-wallboard entries at 40 and 45 kVp, and only concrete at
/// those energies. Wood β is negative from 115 kVp upward, as published.
/// Transcribed from the published table and checked against independently quoted values.
/// </summary>
public static class NcrpTableA1
{
    public readonly record struct Fit(double Alpha, double Beta, double Gamma);

    /// <summary>(kVp, material) → α (mm⁻¹), β (mm⁻¹), γ.</summary>
    public static readonly IReadOnlyDictionary<(int Kvp, string Material), Fit> Fits =
        new Dictionary<(int, string), Fit>
        {
        [(25, "Lead")] = new(49.52, 194.0, 0.3037),
        [(25, "Concrete")] = new(0.3904, 1.645, 0.2757),
        [(25, "Gypsum Wallboard")] = new(0.1576, 0.7175, 0.3048),
        [(25, "Steel")] = new(9.364, 41.25, 0.3202),
        [(25, "Plate Glass")] = new(0.3804, 1.543, 0.2869),
        [(25, "Wood")] = new(0.0223, 0.0434, 0.1937),
        [(30, "Lead")] = new(38.8, 178.0, 0.3473),
        [(30, "Concrete")] = new(0.3173, 1.698, 0.3593),
        [(30, "Gypsum Wallboard")] = new(0.1208, 0.7043, 0.3613),
        [(30, "Steel")] = new(7.406, 41.93, 0.3959),
        [(30, "Plate Glass")] = new(0.3061, 1.599, 0.3693),
        [(30, "Wood")] = new(0.02166, 0.03966, 0.2843),
        [(35, "Lead")] = new(29.55, 164.7, 0.3948),
        [(35, "Concrete")] = new(0.2528, 1.807, 0.4648),
        [(35, "Gypsum Wallboard")] = new(0.08878, 0.6988, 0.4245),
        [(35, "Steel")] = new(5.716, 43.41, 0.4857),
        [(35, "Plate Glass")] = new(0.2396, 1.694, 0.4683),
        [(35, "Wood")] = new(0.01901, 0.03873, 0.3732),
        [(40, "Concrete")] = new(0.1297, 0.178, 0.2189),
        [(45, "Concrete")] = new(0.1095, 0.1741, 0.2269),
        [(50, "Lead")] = new(8.801, 27.28, 0.2957),
        [(50, "Concrete")] = new(0.09032, 0.1712, 0.2324),
        [(50, "Gypsum Wallboard")] = new(0.03883, 0.0873, 0.5105),
        [(50, "Steel")] = new(1.817, 4.84, 0.4021),
        [(50, "Plate Glass")] = new(0.09721, 0.1799, 0.4912),
        [(50, "Wood")] = new(0.01076, 0.001862, 1.17),
        [(55, "Lead")] = new(7.839, 25.92, 0.3499),
        [(55, "Concrete")] = new(0.07422, 0.1697, 0.2454),
        [(55, "Gypsum Wallboard")] = new(0.03419, 0.08315, 0.5606),
        [(55, "Steel")] = new(1.493, 4.515, 0.4293),
        [(55, "Plate Glass")] = new(0.08552, 0.1661, 0.5112),
        [(55, "Wood")] = new(0.01012, 0.001404, 1.269),
        [(60, "Lead")] = new(6.951, 24.89, 0.4198),
        [(60, "Concrete")] = new(0.06251, 0.1692, 0.2733),
        [(60, "Gypsum Wallboard")] = new(0.02985, 0.07961, 0.6169),
        [(60, "Steel")] = new(1.183, 4.219, 0.4571),
        [(60, "Plate Glass")] = new(0.07452, 0.1539, 0.5304),
        [(60, "Wood")] = new(0.009512, 0.0009672, 1.333),
        [(65, "Lead")] = new(6.13, 24.09, 0.5019),
        [(65, "Concrete")] = new(0.05528, 0.1696, 0.3217),
        [(65, "Gypsum Wallboard")] = new(0.02609, 0.07597, 0.6756),
        [(65, "Steel")] = new(0.9172, 3.982, 0.4922),
        [(65, "Plate Glass")] = new(0.06514, 0.1443, 0.5582),
        [(65, "Wood")] = new(0.00899, 0.000647, 1.353),
        [(70, "Lead")] = new(5.369, 23.49, 0.5881),
        [(70, "Concrete")] = new(0.05087, 0.1696, 0.3847),
        [(70, "Gypsum Wallboard")] = new(0.02302, 0.07163, 0.7299),
        [(70, "Steel")] = new(0.7149, 3.798, 0.5378),
        [(70, "Plate Glass")] = new(0.05791, 0.1357, 0.5967),
        [(70, "Wood")] = new(0.00855, 0.000539, 1.194),
        [(75, "Lead")] = new(4.666, 22.69, 0.6618),
        [(75, "Concrete")] = new(0.04797, 0.1663, 0.4492),
        [(75, "Gypsum Wallboard")] = new(0.02066, 0.06649, 0.775),
        [(75, "Steel")] = new(0.5793, 3.629, 0.5908),
        [(75, "Plate Glass")] = new(0.05291, 0.128, 0.6478),
        [(75, "Wood")] = new(0.008203, 0.0006421, 1.062),
        [(80, "Lead")] = new(4.04, 21.69, 0.7187),
        [(80, "Concrete")] = new(0.04583, 0.1549, 0.4926),
        [(80, "Gypsum Wallboard")] = new(0.01886, 0.06093, 0.8103),
        [(80, "Steel")] = new(0.4921, 3.428, 0.6427),
        [(80, "Plate Glass")] = new(0.04955, 0.1208, 0.7097),
        [(80, "Wood")] = new(0.007903, 0.000864, 0.9703),
        [(85, "Lead")] = new(3.504, 20.37, 0.755),
        [(85, "Concrete")] = new(0.04398, 0.1348, 0.4943),
        [(85, "Gypsum Wallboard")] = new(0.01746, 0.05558, 0.8392),
        [(85, "Steel")] = new(0.4355, 3.178, 0.6861),
        [(85, "Plate Glass")] = new(0.04721, 0.114, 0.7786),
        [(85, "Wood")] = new(0.007686, 0.001056, 1.015),
        [(90, "Lead")] = new(3.067, 18.83, 0.7726),
        [(90, "Concrete")] = new(0.04228, 0.1137, 0.469),
        [(90, "Gypsum Wallboard")] = new(0.01633, 0.05039, 0.8585),
        [(90, "Steel")] = new(0.3971, 2.913, 0.7204),
        [(90, "Plate Glass")] = new(0.0455, 0.1077, 0.8522),
        [(90, "Wood")] = new(0.007511, 0.001159, 1.081),
        [(95, "Lead")] = new(2.731, 17.07, 0.7714),
        [(95, "Concrete")] = new(0.04068, 0.09705, 0.4406),
        [(95, "Gypsum Wallboard")] = new(0.01543, 0.04571, 0.8763),
        [(95, "Steel")] = new(0.3681, 2.654, 0.7461),
        [(95, "Plate Glass")] = new(0.0441, 0.1013, 0.9222),
        [(95, "Wood")] = new(0.007345, 0.001133, 1.116),
        [(100, "Lead")] = new(2.5, 15.28, 0.7557),
        [(100, "Concrete")] = new(0.03925, 0.08567, 0.4273),
        [(100, "Gypsum Wallboard")] = new(0.01466, 0.04171, 0.8939),
        [(100, "Steel")] = new(0.3415, 2.42, 0.7645),
        [(100, "Plate Glass")] = new(0.04278, 0.09466, 0.9791),
        [(100, "Wood")] = new(0.00723, 0.0009343, 1.309),
        [(105, "Lead")] = new(2.364, 13.41, 0.7239),
        [(105, "Concrete")] = new(0.03808, 0.07862, 0.4394),
        [(105, "Gypsum Wallboard")] = new(0.01397, 0.03815, 0.908),
        [(105, "Steel")] = new(0.3135, 2.227, 0.7788),
        [(105, "Plate Glass")] = new(0.04143, 0.08751, 1.014),
        [(105, "Wood")] = new(0.00705, 0.0006199, 1.365),
        [(110, "Lead")] = new(2.296, 11.7, 0.6827),
        [(110, "Concrete")] = new(0.03715, 0.07436, 0.4752),
        [(110, "Gypsum Wallboard")] = new(0.01336, 0.03521, 0.9244),
        [(110, "Steel")] = new(0.2849, 2.061, 0.7897),
        [(110, "Plate Glass")] = new(0.04008, 0.08047, 1.03),
        [(110, "Wood")] = new(0.006921, 0.0001976, 3.309),
        [(115, "Lead")] = new(2.265, 10.21, 0.6363),
        [(115, "Concrete")] = new(0.03636, 0.07201, 0.5319),
        [(115, "Gypsum Wallboard")] = new(0.01283, 0.03271, 0.9423),
        [(115, "Steel")] = new(0.2579, 1.922, 0.8008),
        [(115, "Plate Glass")] = new(0.03878, 0.07394, 1.033),
        [(115, "Wood")] = new(0.006864, -0.0003908, 0.6469),
        [(120, "Lead")] = new(2.246, 8.95, 0.5873),
        [(120, "Concrete")] = new(0.03566, 0.07109, 0.6073),
        [(120, "Gypsum Wallboard")] = new(0.01235, 0.03047, 0.9566),
        [(120, "Steel")] = new(0.2336, 1.797, 0.8116),
        [(120, "Plate Glass")] = new(0.03758, 0.06808, 1.031),
        [(120, "Wood")] = new(0.006726, -0.0008308, 1.006),
        [(125, "Lead")] = new(2.219, 7.923, 0.5386),
        [(125, "Concrete")] = new(0.03502, 0.07113, 0.6974),
        [(125, "Gypsum Wallboard")] = new(0.01192, 0.02863, 0.9684),
        [(125, "Steel")] = new(0.213, 1.677, 0.8217),
        [(125, "Plate Glass")] = new(0.03652, 0.06304, 1.031),
        [(125, "Wood")] = new(0.006584, -0.001214, 1.192),
        [(130, "Lead")] = new(2.17, 7.094, 0.4909),
        [(130, "Concrete")] = new(0.03445, 0.0716, 0.7969),
        [(130, "Gypsum Wallboard")] = new(0.01155, 0.02702, 0.9802),
        [(130, "Steel")] = new(0.1969, 1.557, 0.8309),
        [(130, "Plate Glass")] = new(0.03561, 0.05874, 1.037),
        [(130, "Wood")] = new(0.006472, -0.001539, 1.285),
        [(135, "Lead")] = new(2.102, 6.45, 0.4469),
        [(135, "Concrete")] = new(0.03394, 0.07263, 0.9099),
        [(135, "Gypsum Wallboard")] = new(0.01122, 0.02561, 0.9901),
        [(135, "Steel")] = new(0.1838, 1.44, 0.8391),
        [(135, "Plate Glass")] = new(0.03481, 0.05519, 1.049),
        [(135, "Wood")] = new(0.006306, -0.001731, 1.465),
        [(140, "Lead")] = new(2.009, 5.916, 0.4018),
        [(140, "Concrete")] = new(0.03345, 0.07476, 1.047),
        [(140, "Gypsum Wallboard")] = new(0.01088, 0.02436, 0.9964),
        [(140, "Steel")] = new(0.1724, 1.328, 0.8458),
        [(140, "Plate Glass")] = new(0.03407, 0.05145, 1.057),
        [(140, "Wood")] = new(0.006191, -0.001849, 1.53),
        [(145, "Lead")] = new(1.895, 5.498, 0.358),
        [(145, "Concrete")] = new(0.03296, 0.07875, 1.224),
        [(145, "Gypsum Wallboard")] = new(0.01056, 0.02313, 0.9987),
        [(145, "Steel")] = new(0.1616, 1.225, 0.8519),
        [(145, "Plate Glass")] = new(0.03336, 0.04795, 1.063),
        [(145, "Wood")] = new(0.006115, -0.001869, 1.498),
        [(150, "Lead")] = new(1.757, 5.177, 0.3156),
        [(150, "Concrete")] = new(0.03243, 0.08599, 1.467),
        [(150, "Gypsum Wallboard")] = new(0.0103, 0.02198, 1.013),
        [(150, "Steel")] = new(0.1501, 1.132, 0.8566),
        [(150, "Plate Glass")] = new(0.03266, 0.04491, 1.073),
        [(150, "Wood")] = new(0.00602, -0.001752, 1.483),
        };

    /// <summary>kVp values available in the table (25–150 in 5 kVp steps).</summary>
    public static readonly int[] KvpValues = Fits.Keys.Select(k => k.Kvp).Distinct().OrderBy(k => k).ToArray();

    /// <summary>The fit for a kVp and material, matching the material by its exact spelling (<see cref="ShieldingMaterials"/>).</summary>
    public static Fit? Get(int kvp, string? material) =>
        ShieldingMaterials.IsListed(material) && Fits.TryGetValue((kvp, material!), out var fit) ? fit : null;

    /// <summary>True for the molybdenum-anode (mammography) part of the table.</summary>
    public static bool IsMolybdenumAnode(int kvp) => kvp <= 35;
}
