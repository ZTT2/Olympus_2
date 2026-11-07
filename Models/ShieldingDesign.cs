using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>
/// A shielding design for one radiographic imaging unit (one room). A unit can have several
/// designs, e.g. the original plan, a renovation revision and a verification survey.
/// </summary>
public class ShieldingDesign
{
    public int? DesignID { get; set; }
    public int? UnitID { get; set; }
    public string? Name { get; set; }
    public int? Revision { get; set; }

    /// <summary>New Installation, Renovation, Equipment Replacement, Verification Survey.</summary>
    public string? DesignType { get; set; }

    /// <summary>Draft, In Review, Approved, Archived.</summary>
    public string? Status { get; set; }

    /// <summary>How required thicknesses are worked out (see <see cref="ShieldingOptions.CalculationMethods"/>); null = radiographic.</summary>
    public string? CalculationMethod { get; set; }

    /// <summary>The calculation method in use; older designs with none stored are radiographic.</summary>
    public string EffectiveCalculationMethod => ShieldingOptions.EffectiveCalculationMethod(CalculationMethod);

    public string? Designer { get; set; }

    /// <summary>NCRP Report No. 147 workload distribution the design is based on.</summary>
    public string? WorkloadDistribution { get; set; }

    public double? PatientsPerWeek { get; set; }

    /// <summary>Total workload per patient, mA·min/patient.</summary>
    public double? WorkloadPerPatient { get; set; }

    /// <summary>Beam kVp for NCRP 147 Table A.1 transmission fits; null = use the workload-distribution fits.</summary>
    public int? BeamKvp { get; set; }

    /// <summary>Measured tube output at 1 m, mGy/mA·min; gives the primary kerma K¹ = output × W.</summary>
    public double? TubeOutput { get; set; }

    // ---- CT designs (NCRP 147 DLP method)
    public double? HeadProceduresPerWeek { get; set; }
    public double? BodyProceduresPerWeek { get; set; }

    /// <summary>Dose-length product per head procedure, mGy·cm (NCRP 147 Table 5.2: 1200).</summary>
    public double? HeadDlp { get; set; }

    /// <summary>Dose-length product per body procedure, mGy·cm (NCRP 147 Table 5.2: 550).</summary>
    public double? BodyDlp { get; set; }

    /// <summary>CT tube voltage for the CT-scatter transmission fits: 120 or 140 kVp.</summary>
    public int? CtKvp { get; set; }

    /// <summary>Percentage of procedures scanned with and without contrast (NCRP 147 example: 40 %, × 1.4).</summary>
    public double? CtContrastRepeatPercent { get; set; }

    /// <summary>The design uses the NCRP 147 CT (DLP) method.</summary>
    public bool IsCt => EffectiveCalculationMethod == ShieldingOptions.MethodCt;

    /// <summary>Nuclear medicine designs: also hold uncontrolled areas to 0.02 mSv in any hour; null = on.</summary>
    public bool? NmHourlyCheck { get; set; }

    /// <summary>The design uses the nuclear medicine (TG-108) method.</summary>
    public bool IsNm => EffectiveCalculationMethod == ShieldingOptions.MethodNuclearMedicine;

    // ---- Outside designs (no calculation): the design was done by someone else and is recorded here.
    /// <summary>Who produced an outside design, e.g. "J. Smith, DABR".</summary>
    public string? OutsideDesigner { get; set; }

    /// <summary>The outside designer's company or practice.</summary>
    public string? OutsideCompany { get; set; }

    /// <summary>The outside design report: title, number and/or date.</summary>
    public string? OutsideReportReference { get; set; }

    /// <summary>The design records an outside designer's specification and is not calculated.</summary>
    public bool IsOutside => EffectiveCalculationMethod == ShieldingOptions.MethodOutside;

    public string? Notes { get; set; }

    /// <summary>Portable path (under the Assets folder) of the floorplan image shown on the design.</summary>
    public string? FloorplanImagePath { get; set; }

    /// <summary>JSON of the CAD floorplan (walls, zones, source); see <see cref="FloorplanModel"/>.</summary>
    public string? FloorplanData { get; set; }

    public DateTime? CreatedDate { get; set; }
    public DateTime? ModifiedDate { get; set; }

    public List<ShieldingBarrier> Barriers { get; set; } = new();

    /// <summary>Total weekly workload in mA·min/week (patients × workload per patient).</summary>
    public double? TotalWorkload =>
        PatientsPerWeek is { } n && WorkloadPerPatient is { } w ? n * w : null;

    // Display helpers for grids and summaries
    public string RevisionDisplay => Revision is { } r ? $"Rev {r}" : "—";
    public string ModifiedDisplay =>
        (ModifiedDate ?? CreatedDate)?.ToLocalTime().ToString("d", CultureInfo.CurrentCulture) ?? "—";
}

/// <summary>One wall, floor, ceiling, door or window of the room being shielded.</summary>
public class ShieldingBarrier
{
    public int? BarrierID { get; set; }
    public int? DesignID { get; set; }

    /// <summary>Id of the floorplan wall this barrier was generated from (null = entered by hand).</summary>
    public string? WallId { get; set; }

    /// <summary>Barrier label, e.g. "North wall", "Control booth window".</summary>
    public string? Name { get; set; }

    /// <summary>Primary or Secondary.</summary>
    public string? BarrierType { get; set; }

    /// <summary>What is on the other side, e.g. "Corridor", "Office", "Exam room 2".</summary>
    public string? AdjacentArea { get; set; }

    /// <summary>Lead, Concrete, Gypsum Wallboard, Steel, Plate Glass, Wood, Other.</summary>
    public string? Material { get; set; }

    /// <summary>Source-to-occupied-point distance in metres.</summary>
    public double? Distance { get; set; }

    /// <summary>Occupancy factor T (0–1).</summary>
    public double? OccupancyFactor { get; set; }

    /// <summary>Use factor U (0–1), primary barriers only.</summary>
    public double? UseFactor { get; set; }

    /// <summary>Shielding design goal P, mGy/week air kerma.</summary>
    public double? DesignGoal { get; set; }

    /// <summary>Existing or specified shielding, free text (e.g. "1/16 in Pb", "6 in concrete").</summary>
    public string? Thickness { get; set; }

    /// <summary>Preshielding option (primary barriers): None, an NCRP 147 Table 4.6 entry, or Custom.</summary>
    public string? Preshielding { get; set; }

    /// <summary>x_pre in mm of the barrier material when <see cref="Preshielding"/> is Custom.</summary>
    public double? PreshieldingCustom { get; set; }

    /// <summary>Secondary barriers: which NCRP 147 Table 4.7 K_sec¹ component is used (see NcrpTable47.Components).</summary>
    public string? SecondaryKerma { get; set; }

    /// <summary>Shielding the design specifies to install, free text (e.g. "1/16 in Pb"); recorded for outside designs.</summary>
    public string? SpecifiedThickness { get; set; }

    /// <summary>Outside designs: the required shielding as the outside designer gave it, free text.</summary>
    public string? RequiredByDesigner { get; set; }

    /// <summary>Calculated required thickness (mm of the barrier material), stored for reports.</summary>
    public double? RequiredThickness { get; set; }

    /// <summary>Calculated lead-equivalent requirement (mm Pb), when lead parameters are available.</summary>
    public double? RequiredLeadEquivalent { get; set; }

    public string? Notes { get; set; }

    /// <summary>One-line description used in the design summary panel.</summary>
    public string SummaryLine
    {
        get
        {
            var c = CultureInfo.CurrentCulture;
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(AdjacentArea)) parts.Add(AdjacentArea!);
            if (Distance is { } d) parts.Add("d = " + d.ToString("0.##", c) + " m");
            if (OccupancyFactor is { } t) parts.Add("T = " + t.ToString("0.###", c));
            if (BarrierType == "Primary" && UseFactor is { } u) parts.Add("U = " + u.ToString("0.###", c));
            if (DesignGoal is { } p) parts.Add("P = " + p.ToString("0.###", c) + " mGy/wk");
            var shielding = string.Join(" ", new[] { Thickness, Material }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (shielding.Length > 0) parts.Add(shielding);
            if (RequiredThickness is { } req)
                parts.Add(req <= 0
                    ? "No shielding required"
                    : "Required " + req.ToString("0.##", c) + " mm " + Material +
                      (Material != "Lead" && RequiredLeadEquivalent is { } pb ? " (" + pb.ToString("0.##", c) + " mm Pb)" : ""));
            if (RequiredThickness is > 0 &&
                Services.ThicknessParser.AdditionalNeeded(Thickness, RequiredThickness, RequiredLeadEquivalent, Material) is { } add)
                parts.Add(add.Millimetres <= 0
                    ? "Existing is sufficient"
                    : "Add " + add.Millimetres.ToString("0.##", c) + " mm " + (add.InLead ? "Pb" : Material));
            return parts.Count == 0 ? "No parameters entered" : string.Join("  ·  ", parts);
        }
    }
}
