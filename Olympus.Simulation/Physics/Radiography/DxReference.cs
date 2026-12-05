namespace Olympus.Simulation.Physics.Radiography;

/// <summary>A number with where it came from: the source, the place in it and the basis (as the tissue library's values, D159).</summary>
/// <param name="Value">The value, in the unit its name says.</param>
/// <param name="Source">Short source reference (author year, document or web page).</param>
/// <param name="Where">Table, page, section or field in the source.</param>
/// <param name="Basis">"measured", "specification" (a manufacturer's stated value), "reference" (a standard or guideline),
/// "proxy" (a related quantity stands in, the note says which) or "generic" (no source found yet; the note says why).</param>
/// <param name="Note">Anything a physicist checking the number should know.</param>
public sealed record CitedValue(double Value, string Source, string Where, string Basis, string? Note = null);

/// <summary>
/// The cited constants of the simulated radiography rooms (Sim Rad DX). Two systems are modelled: a mobile unit with a wireless CsI
/// panel for the portable AP chest and a room with a table bucky for the AP pelvis, both from published manufacturer data, with
/// techniques, target exposure index and reference levels from the guidelines named on each value.
/// </summary>
public static class DxReference
{
    private const string RevolutionPlusSpec = "Carestream, DRX-Revolution Plus Technical Specifications AJ9643 rev H (2022-07-28)";
    private const string EvolutionPlusSpec = "Carestream, DRX-Evolution Plus System technical data sheet (EXAMION, v1)";
    private const string Drx3543CStore = "Carestream web store, DRX Plus 3543C Detector product page";
    private const string Drx3543CLabel = "Carestream Health Japan, DRX Plus package insert Y281020-01KDPLS (2016-10, 1st ed.)";
    private const string Hoerner2022 = "Hoerner M, Grizzard K, Moroz J. Method of determining technique from weight and height to achieve targeted detector exposures in portable chest and abdominal digital radiography. J Appl Clin Med Phys 2022 (PMID 35262265, PMC9278666)";

    // ---- Mobile unit (portable AP chest) ----

    /// <summary>Anode (target) angle of the mobile unit's tube, degrees.</summary>
    public static CitedValue MobileAnodeAngleDeg { get; } = new(14, RevolutionPlusSpec, "X-ray tube: target angle 14 degrees", "specification");

    /// <summary>The mobile tube's large focal spot, mm (nominal; the larger of its two, used for the torso views' tube loads, D250).</summary>
    public static CitedValue MobileFocalSpotMm { get; } = new(1.2, "Carestream, DRX-Revolution Plus Technical Specifications (EXAMION, 2022-07-28)",
        "X-ray tube Canon XRR-3336X: nominal focal spots 0.6 and 1.2 mm", "specification", "The large focus is taken: a torso film's mAs is the large focus's job.");

    /// <summary>Inherent filtration of the mobile tube assembly, mm Al.</summary>
    public static CitedValue MobileTubeInherentAlMm { get; } = new(0.9, RevolutionPlusSpec, "Tube assembly inherent filtration 0.9 mm Al at 70 kV (IEC 60522:1999)", "specification");

    /// <summary>Inherent filtration of the mobile collimator, mm Al.</summary>
    public static CitedValue MobileCollimatorAlMm { get; } = new(2.0, RevolutionPlusSpec, "Collimator inherent filtration 2.0 mm Al at 75 kV", "specification");

    // ---- Room (AP pelvis on the table) ----

    /// <summary>Anode angle of the room's tube, degrees.</summary>
    public static CitedValue RoomAnodeAngleDeg { get; } = new(12, EvolutionPlusSpec, "X-ray tube 1 (and 2, 3): target angle 12 degrees", "specification");

    /// <summary>The room tube's large focal spot, mm (nominal, D250).</summary>
    public static CitedValue RoomFocalSpotMm { get; } = new(1.2, EvolutionPlusSpec, "X-ray tubes (Varian RAD-60, RAD-92, Canon XRR-4631G): nominal focal spots 0.6 and 1.2 mm",
        "specification", "The large focus is taken, as for the mobile unit.");

    /// <summary>Inherent filtration of the room's tube, mm Al.</summary>
    public static CitedValue RoomTubeInherentAlMm { get; } = new(0.7, EvolutionPlusSpec, "X-ray tube 1: inherent filtration 0.7 mm Al at 75 kV", "specification");

    /// <summary>Inherent filtration of the room's collimator, mm Al.</summary>
    public static CitedValue RoomCollimatorAlMm { get; } = new(2.0, EvolutionPlusSpec, "Collimators 1 and 2: inherent filtration 2 mm Al at 75 kV", "specification");

    /// <summary>Table top attenuation, mm Al equivalent (at 100 kVp).</summary>
    public static CitedValue TableTopAlMm { get; } = new(0.7, EvolutionPlusSpec, "Tables: radio-opacity 0.7 mm aluminium equivalent at 100 kVp", "specification");

    /// <summary>Table grid ratio (height : interspace).</summary>
    public static CitedValue TableGridRatio { get; } = new(12, EvolutionPlusSpec, "Table grids, standard: 12:1, 40 lines/cm, 110 cm focus, aluminium or fiber interspace", "specification");

    /// <summary>Table grid line rate, lines per cm.</summary>
    public static CitedValue TableGridLinesPerCm { get; } = new(40, EvolutionPlusSpec, "Table grids, standard: 40 lines/cm (103 lines/inch)", "specification");

    /// <summary>Table grid focal distance, mm.</summary>
    public static CitedValue TableGridFocusMm { get; } = new(1100, EvolutionPlusSpec, "Table grids, standard: 110 cm (43 in) focus", "specification");

    /// <summary>Lead strip thickness of the table grid, mm.</summary>
    public static CitedValue TableGridStripMm { get; } = new(0.050, "US Patent 5,581,592, Anti-scatter X-ray grid device for medical diagnostic radiography",
        "Background: about 0.050 mm lead thickness is a practical lower limit of manufacture", "proxy",
        "The data sheet does not give the strip thickness; the practical lower limit of laminated lead foil stands in.");

    /// <summary>Wall-stand grid ratio for 72 in work (the "Far" grid).</summary>
    public static CitedValue WallGridRatio { get; } = new(12, EvolutionPlusSpec, "Wall stand grids (standard), Far & LLI: 12:1 ratio, 40 lines/cm, 180 cm (71 in) center focus, aluminum interspace", "specification");

    /// <summary>Wall-stand grid line rate, lines per cm.</summary>
    public static CitedValue WallGridLinesPerCm { get; } = new(40, EvolutionPlusSpec, "Wall stand grids (standard), Far & LLI: 40 lines/cm", "specification");

    /// <summary>Wall-stand grid focal distance, mm.</summary>
    public static CitedValue WallGridFocusMm { get; } = new(1800, EvolutionPlusSpec, "Wall stand grids (standard), Far & LLI: 180 cm (71 in) center focus", "specification");

    /// <summary>Number of AEC fields of the wall stand with a DRX panel.</summary>
    public static CitedValue WallAecFields { get; } = new(5, EvolutionPlusSpec, "AEC: wall stand with DRX or DRX Plus detector, 5-cell ion chamber", "specification");

    /// <summary>Number of AEC fields of the table.</summary>
    public static CitedValue TableAecFields { get; } = new(3, EvolutionPlusSpec, "AEC: fixed elevating tables, 3-cell ion chamber", "specification");

    /// <summary>Tube voltage of the PA and lateral chest at the wall stand, kV.</summary>
    public static CitedValue WallChestKvp { get; } = new(120, "AAPM Report 150 (TG 150), Acceptance Testing and Quality Control of Digital Radiographic Imaging Systems",
        "4.4.5 Density selector, step 4: a clinically representative kV, e.g. 80 kV for a table bucky and 120 kV for a wall bucky", "reference");

    // ---- Detector (both rooms: DRX Plus 3543C, CsI) ----

    /// <summary>Pixel pitch of the CsI panel, mm.</summary>
    public static CitedValue PanelPitchMm { get; } = new(0.139, Drx3543CStore, "Pixel Pitch: 0.139 mm; Image size: 35.0 x 42.3 cm; scintillator CsI", "specification");

    /// <summary>Image width of the panel (short side), mm.</summary>
    public static CitedValue PanelWidthMm { get; } = new(350.0, Drx3543CStore, "Image size: 35.0 x 42.3 cm", "specification");

    /// <summary>Image height of the panel (long side), mm.</summary>
    public static CitedValue PanelHeightMm { get; } = new(423.0, Drx3543CStore, "Image size: 35.0 x 42.3 cm", "specification");

    /// <summary>Presampled MTF of the panel at 1 cycle/mm (the specified minimum).</summary>
    public static CitedValue PanelMtfAt1PerMm { get; } = new(0.60, Drx3543CLabel, "Performance: 3543C sharpness (MTF) 60 % or more at 1 lp/mm", "specification",
        "A guaranteed minimum, used as the value; the scintillator blur is fitted to it after the pixel aperture.");

    /// <summary>CsI layer thickness, mm.</summary>
    public static CitedValue CsiThicknessMm { get; } = new(0.5, "AAPM continuing-education lecture slides on flat-panel detectors (aapm.org/meetings/amos2/pdf/26-5957-59342-727.pdf)",
        "Slide 'Photon absorption vs thickness': CsI(Tl) 500 µm, ~85 % RQA5 absorption", "proxy",
        "The 3543C's layer thickness is not published; the typical clinical CsI layer of the slide stands in.");

    /// <summary>Effective (packed) density of the columnar CsI layer, g/cm³.</summary>
    public static CitedValue CsiDensity { get; } = new(3.61, "AAPM continuing-education lecture slides on flat-panel detectors (aapm.org/meetings/amos2/pdf/26-5957-59342-727.pdf)", "Slide 'Photon absorption vs thickness': CsI(Tl) (3.61 g/cm3)", "reference");

    /// <summary>Swank factor of columnar CsI below the Cs/I K-edges.</summary>
    public static CitedValue CsiSwank { get; } = new(0.91, "Zhao W, Ristic G, Rowlands JA. Med Phys 2004;31(9):2594-2605", "Abstract: Swank factor below K-edge 0.91 (HR) and 0.93 (HL)", "measured",
        "The high-resolution (HR) type, as clinical panels favour resolution.");

    // ---- Techniques and targets ----

    /// <summary>Source-to-image distance of the portable AP chest, mm.</summary>
    public static CitedValue ChestSidMm { get; } = new(1828.8, "The user's practice (instruction 2026-12-02: chest SID 72 in); ACR-SPR-STR Practice Parameter for Portable (Mobile Unit) Chest Radiography (rev. 2022)",
        "Practice parameter IV.C: source-image distance of 40 to 72 inches; 72 in = 182.88 cm, the upper end", "reference",
        "Hoerner 2022 used 127 cm at its institution; the user's 72 in is used instead.");

    /// <summary>Tube voltage of the portable AP chest, kV.</summary>
    public static CitedValue ChestKvp { get; } = new(90, Hoerner2022, "Methods: AP chest 70-95 kVp, raised with tissue thickness", "measured",
        "The upper part of the range, for an adult torso; within the ACR-SPR-STR portable chest practice parameter IV.E.1 (70-100 kVp without a grid).");

    /// <summary>Tube voltage of the AP pelvis, kV.</summary>
    public static CitedValue PelvisKvp { get; } = new(80, "AAPM Report 150 (TG 150), Acceptance Testing and Quality Control of Digital Radiographic Imaging Systems",
        "4.4.5 Density selector, step 4: a clinically representative kV, e.g. 80 kV for a table bucky", "reference",
        "Within Hoerner 2022's 75-85 kVp for the AP abdomen.");

    /// <summary>Source-to-image distance of the AP pelvis, mm (the table grid's focus).</summary>
    public static CitedValue PelvisSidMm { get; } = new(1016, "The user's practice (instruction 2026-12-02: abdomen and extremities typically 40 in, some extremities 24 in)",
        "40 in = 101.6 cm", "reference",
        "The room's table grid is focused at 110 cm (43 in); at 40 in the grid works slightly below its focus, which the grid model includes (off-focus loss towards the edges).");

    /// <summary>Target exposure index for the torso (IEC 62494-1 EI_T).</summary>
    public static CitedValue TorsoTargetEi { get; } = new(300, Hoerner2022, "Methods: the target EI for portables of the torso at our institution is 300", "measured",
        "Used for the table pelvis too.");

    // ---- Reference levels ----

    /// <summary>DRL for an adult PA chest, incident air kerma free-in-air (mGy), at 23 cm from the patient support.</summary>
    public static CitedValue ChestDrlMGy { get; } = new(0.15, "NCRP Report 172 (2012)", "Table 6.1: adult PA chest (with grid) DRL 0.15 mGy; text 6.1.1.3: free-in-air at 23 cm from the patient support", "reference",
        "PA chest stands in for the AP portable chest.");

    /// <summary>DRL for an adult AP abdomen, incident air kerma free-in-air (mGy), at 23 cm from the patient support.</summary>
    public static CitedValue AbdomenDrlMGy { get; } = new(3.4, "NCRP Report 172 (2012)", "Table 6.2: AP abdomen DRL 3.4 mGy (achievable 2.4); free-in-air at 23 cm from the patient support", "reference",
        "AP abdomen stands in for the AP pelvis.");

    /// <summary>Distance of the NCRP 172 incident-air-kerma reference point above the patient support, mm.</summary>
    public static CitedValue NcrpReferenceHeightMm { get; } = new(230, "NCRP Report 172 (2012)", "6.1.1.3 and 6.1.2.3: incident air kerma specified free-in-air at 23 cm from the patient support surface", "reference");

    /// <summary>UK national DRL for a chest AP radiograph, dose-area product (Gy·cm²).</summary>
    public static CitedValue ChestApDapGyCm2 { get; } = new(0.092, "UKHSA, National Diagnostic Reference Levels (NDRLs) from 8 July 2025", "Table 4: Chest AP 0.092 Gy cm2 per radiograph", "reference");

    /// <summary>UK national DRL for a pelvis AP radiograph, dose-area product (Gy·cm²).</summary>
    public static CitedValue PelvisApDapGyCm2 { get; } = new(1.6, "UKHSA, National Diagnostic Reference Levels (NDRLs) from 8 July 2025", "Table 4: Pelvis AP 1.6 Gy cm2 per radiograph", "reference");

    /// <summary>Exposure index per µGy of incident air kerma at the receptor under RQA5 (IEC 62494-1: EI = 100 · K in µGy).</summary>
    public static CitedValue EiPerMicroGray { get; } = new(100, "From the use of exposure index in quality control testing to the use of exposure index for quality control of clinical images (PMC9647429), quoting IEC 62494-1 Ed.1 2008-08",
        "Eq. 1: EI = c0 · g(V), c0 = 100 µGy^-1; DI = 10 log10(EI/EI_T)", "reference");

    /// <summary>RQA5 calibration beam: tube voltage (kV).</summary>
    public static CitedValue Rqa5Kv { get; } = new(70, "AAPM Report 150 (TG 150), Acceptance Testing and Quality Control of Digital Radiographic Imaging Systems", "Test conditions: RQA5 (IEC 61267-2) is a 70 kV beam with an HVL of 6.8 mm Al, about 21 mm Al added", "reference");

    /// <summary>RQA5 calibration beam: added aluminium (mm).</summary>
    public static CitedValue Rqa5AddedAlMm { get; } = new(21, "AAPM Report 150 (TG 150), Acceptance Testing and Quality Control of Digital Radiographic Imaging Systems", "RQA5: approximately 21 mm of aluminium added at 70 kV (HVL 6.8 mm Al)", "reference");

    /// <summary>Every value above, for listing and checks.</summary>
    public static IReadOnlyList<(string Name, CitedValue Value)> All { get; } =
        typeof(DxReference).GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(CitedValue))
            .Select(p => (p.Name, (CitedValue)p.GetValue(null)!))
            .ToArray();
}
