using System;
using System.Collections.Generic;
using System.Linq;
using Olympus.Simulation.Phantoms.Voxel;
using Olympus_2.Models.SimMed;

namespace Olympus_2.Services.SimRad;

/// <summary>One row of <see cref="SimRadContrastPhases.Table"/>: a Sim Med CT study, the contrast phase it is imaged in, and why.</summary>
public sealed record SimRadStudyPhase(string StudyKey, ContrastPhase Phase, string Why);

/// <summary>
/// The contrast phase of each Sim Med CT study (D219): the one table Sim Rad reads. The phase is applied only where the voxel body images
/// the order (<see cref="SimRadCt.UsesVoxelBody"/>); elsewhere (the head, the mesh) it only names what the study would be.
/// </summary>
public static class SimRadContrastPhases
{
    /// <summary>The study-to-phase table. No study asks for a delayed phase yet (a CT urogram or a delayed trauma pass would).</summary>
    public static IReadOnlyList<SimRadStudyPhase> Table { get; } =
    [
        // No contrast: the head is not on the voxel body; the abdomen is the RATIC body with its iodine taken out.
        new("ct-head", ContrastPhase.NonContrast, "CT head without contrast."),
        new("ct-abdomen-nc", ContrastPhase.NonContrast,
            "CT abdomen and pelvis without contrast (renal colic, retroperitoneal bleeding, contrast allergy or poor kidneys)."),
        // Routine contrast abdomen and pelvis: portal venous, ~70 s after injection (the RATIC source as acquired).
        new("ct-abdomen", ContrastPhase.PortalVenous, "CT abdomen and pelvis with contrast: the routine portal venous phase (~70 s)."),
        // Trauma: a single-pass whole-body CT; its chest, abdomen and pelvis are read in the portal venous phase (the solid organs and
        // active bleeding); a split-bolus or arterial pass is not modelled. Its head, neck and chest series is the mesh (no contrast shown).
        new("ct-trauma", ContrastPhase.PortalVenous,
            "CT trauma series: single pass, body in the portal venous phase (solid-organ injury and active bleeding)."),
        // Angiograms: arterial. The engine's arterial phase is aortic (aorta +317 HU, Taguchi 2018). A CTPA is timed to the pulmonary trunk
        // instead (trunk 250-400 HU, aorta lower); the body's labels have no pulmonary-artery class (it is in "heart" or unlabelled), so
        // a true pulmonary arterial phase would need its own row. Arterial is the nearest honest phase; neither angiogram reaches the
        // voxel body today (CTPA needs the chest above the source's coverage, the head and neck are outside it), so both stay on the mesh.
        new("ctpa", ContrastPhase.Arterial,
            "CT pulmonary angiogram: arterial (the engine's arterial phase is aortic; a pulmonary arterial phase would need its own row)."),
        new("cta-head-neck", ContrastPhase.Arterial, "CT angiogram of the head and neck: arterial."),
    ];

    /// <summary>
    /// The phase of <paramref name="study"/>: its row in <see cref="Table"/>, else portal venous with contrast and non-contrast without
    /// (a study added to the catalogue later images sensibly before it gets a row).
    /// </summary>
    public static ContrastPhase For(ImagingStudy study)
    {
        ArgumentNullException.ThrowIfNull(study);
        return Table.FirstOrDefault(r => r.StudyKey == study.Key)?.Phase
            ?? (study.WithContrast ? ContrastPhase.PortalVenous : ContrastPhase.NonContrast);
    }

    /// <summary>The phase in words, as the findings say it: "non-contrast", "arterial phase", "portal venous phase", "delayed phase".</summary>
    public static string Words(ContrastPhase phase) => phase switch
    {
        ContrastPhase.NonContrast => "non-contrast",
        ContrastPhase.Arterial => "arterial phase",
        ContrastPhase.Delayed => "delayed phase",
        _ => "portal venous phase",
    };
}
