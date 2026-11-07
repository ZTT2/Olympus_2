using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Data;

/// <summary>
/// NCRP Report No. 147, Table 4.5 — unshielded primary air kerma per patient K_P¹ (mGy/patient) for
/// the indicated workload W_norm (mA·min/patient) and workload distribution, normalised to a primary
/// beam distance d_P = 1 m.
///
/// Footnotes:
///   a  Workload distributions surveyed by AAPM TG9 (Simpkin 1996a), Table 4.2.
///   b  W_norm may be modified by the multiplier W_site / W_norm for different workloads per patient.
///   c  W_norm is the average workload per patient for the clinical installation.
///   d  K_P¹ ignores the attenuation of the radiographic table and image receptor (see preshielding).
///
/// The table gives no primary kerma for the other distributions (e.g. "Rad Room (all barriers)",
/// fluoroscopy, mammography and angiography), where NCRP 147 either uses one of these four rows or
/// treats the primary beam as fully intercepted by the image receptor.
/// </summary>
public static class NcrpTable45
{
    public sealed record Row(double WorkloadPerPatient, double PrimaryKerma);

    private static readonly Dictionary<string, Row> Rows = new(StringComparer.OrdinalIgnoreCase)
    {
        //                                          W_norm  K_P¹
        ["Rad Room (chest bucky)"] =             new(0.6,  2.3),
        ["Rad Room (floor or other barriers)"] = new(1.9,  5.2),
        ["Rad Tube (R&F room)"] =                new(1.5,  5.9),
        ["Chest Room"] =                         new(0.22, 1.2),
    };

    /// <summary>Distributions that have a Table 4.5 primary kerma.</summary>
    public static IReadOnlyCollection<string> Distributions => Rows.Keys;

    public static Row? Get(string? distribution) =>
        !string.IsNullOrWhiteSpace(distribution) && Rows.TryGetValue(distribution, out var row) ? row : null;
}
