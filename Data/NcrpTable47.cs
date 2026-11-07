using System;
using System.Collections.Generic;

namespace Olympus_2.Data;

/// <summary>
/// NCRP Report No. 147, Table 4.7 — unshielded leakage, scattered and total secondary air kermas
/// (mGy per patient) at d_S = d_L = 1 m, for the average patient workload W_norm of each
/// workload distribution (AAPM TG9 survey, Simpkin 1996a).
///
/// Footnotes carried into the calculation:
///   a  Backscatter (135°) values are used for both forward- and backscattered radiation (conservative).
///   b  "Leakage + side-scatter" is the total secondary kerma from leakage and side-scatter.
///   c  "Leakage + forward/backscatter" is the total secondary kerma from leakage and forward/backscatter.
///   f  For mammography, 3.6 × 10⁻² mGy/patient is a conservatively safe K_sec¹ for all barriers
///      (Section 5.5); the tabulated values are evaluated 1 m from the isocenter.
///   h  The Peripheral Angiography data also apply to Neuroangiography.
/// </summary>
public static class NcrpTable47
{
    public const string Leakage = "Leakage";
    public const string SideScatter = "Side-scatter";
    public const string LeakageSideScatter = "Leakage + side-scatter";
    public const string ForwardBackscatter = "Forward/backscatter";
    public const string LeakageForwardBackscatter = "Leakage + forward/backscatter";

    /// <summary>Default component: the total (leakage + forward/backscatter) K_sec¹, the most conservative.</summary>
    public const string DefaultComponent = LeakageForwardBackscatter;

    /// <summary>Selectable K_sec¹ components, most commonly used first.</summary>
    public static readonly string[] Components =
    {
        LeakageForwardBackscatter,
        LeakageSideScatter,
        ForwardBackscatter,
        SideScatter,
        Leakage
    };

    /// <param name="WorkloadPerPatient">W_norm, mA·min per patient.</param>
    /// <param name="FieldArea">Primary field size F, cm².</param>
    /// <param name="FieldDistance">d_F, m.</param>
    public sealed record Row(
        double WorkloadPerPatient,
        double FieldArea,
        double FieldDistance,
        double Leakage,
        double SideScatter,
        double LeakageSideScatter,
        double ForwardBackscatter,
        double LeakageForwardBackscatter)
    {
        public double? Kerma(string? component) => component switch
        {
            NcrpTable47.Leakage => Leakage,
            NcrpTable47.SideScatter => SideScatter,
            NcrpTable47.LeakageSideScatter => LeakageSideScatter,
            NcrpTable47.ForwardBackscatter => ForwardBackscatter,
            NcrpTable47.LeakageForwardBackscatter => LeakageForwardBackscatter,
            _ => null
        };
    }

    private static readonly Dictionary<string, Row> Rows = new(StringComparer.OrdinalIgnoreCase)
    {
        //                                              W_norm  F(cm²)  d_F    Leakage  Side     L+Side   Fwd/Back L+Fwd/Back
        ["Rad Room (all barriers)"] =            new(2.5,  1000, 1.00, 5.3e-4, 3.4e-2, 3.4e-2, 4.8e-2, 4.9e-2),
        ["Rad Room (chest bucky)"] =             new(0.60, 1535, 1.83, 3.9e-4, 4.9e-3, 5.3e-3, 6.9e-3, 7.3e-3),
        ["Rad Room (floor or other barriers)"] = new(1.9,  1000, 1.00, 1.4e-4, 2.3e-2, 2.3e-2, 3.3e-2, 3.3e-2),
        ["Fluoroscopy Tube (R&F room)"] =        new(13,   730,  0.80, 1.2e-2, 3.1e-1, 3.2e-1, 4.4e-1, 4.6e-1),
        ["Rad Tube (R&F room)"] =                new(1.5,  1000, 1.00, 9.4e-4, 2.8e-2, 2.9e-2, 3.9e-2, 4.0e-2),
        ["Chest Room"] =                         new(0.22, 1535, 2.00, 3.8e-4, 2.3e-3, 2.7e-3, 3.2e-3, 3.6e-3),
        ["Mammography Room"] =                   new(6.7,  720,  0.58, 1.1e-5, 1.1e-2, 1.1e-2, 4.9e-2, 4.9e-2),
        ["Cardiac Angiography"] =                new(160,  730,  0.90, 8.8e-2, 2.6,    2.7,    3.7,    3.8),
        ["Peripheral Angiography"] =             new(64,   730,  0.90, 3.4e-3, 6.6e-1, 6.6e-1, 9.5e-1, 9.5e-1),
    };

    /// <summary>Table 4.7 row for a workload distribution (Neuroangiography uses Peripheral Angiography).</summary>
    public static Row? Get(string? distribution)
    {
        if (string.IsNullOrWhiteSpace(distribution)) return null;
        if (string.Equals(distribution, "Neuroangiography", StringComparison.OrdinalIgnoreCase))
            distribution = "Peripheral Angiography";
        return Rows.TryGetValue(distribution, out var row) ? row : null;
    }

    public static string Normalize(string? component) =>
        component is not null && Array.IndexOf(Components, component) >= 0 ? component : DefaultComponent;
}
