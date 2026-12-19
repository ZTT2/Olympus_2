using System;
using System.Collections.Generic;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>
/// The reference model field lists (proposal reviewed 2026-11-17, workbook
/// reports/imaging-equipment-reference/reference-model-characteristics-review.xlsx). Common identity fields are shared
/// by every image-producing system; each field carries its tier, the unit modalities it applies to and why a physicist
/// needs it. Component catalogue fields (X-ray detectors, transducers, collimators) are at the end.
/// </summary>
public static partial class ReferenceModelSchema
{
    private static readonly ReferenceField[] CommonFields =
    {
        new("dicomManufacturer", "DICOM Manufacturer string", "Identity", ReferenceFieldKind.List, Hint: "every (0008,0070) value seen, e.g. SIEMENS; Siemens Healthineers; source: DICOM conformance statement") { Tier = ReferenceFieldTier.Core, Why = "Matches imported DICOM and RDSR to this model." },
        new("dicomModelNames", "DICOM model name strings", "Identity", ReferenceFieldKind.List, Hint: "machine match strings: every (0008,1090) value seen, e.g. SOMATOM go.Top; go.Top") { Tier = ReferenceFieldTier.Core, Why = "DICOM import matching; one model often reports several strings." },
        new("aliases", "Other names", "Identity", ReferenceFieldKind.List, Hint: "human names: renamed or regional, e.g. DigitalDiagnost C90") { Tier = ReferenceFieldTier.Recommended, Why = "Stops duplicate models when a product is renamed." },
        new(Money.CapitalPlan.SupportField, "End of support", "Identity", ReferenceFieldKind.Text, Hint: "the maker's date as YYYY-MM-DD or YYYY; leave it empty when it is not known") { Tier = ReferenceFieldTier.Optional, Why = "Capital planning report: the end of support and the replace-by year." },
        new("specSource", "Specification source", "Documents", ReferenceFieldKind.Text, Hint: "document, revision, page") { Tier = ReferenceFieldTier.Recommended, Why = "Traceability for every value on this page." },
    };

    private static readonly ReferenceField[] XRayFields =
    {
        new("mounting", "Mounting", "System", ReferenceFieldKind.Choice, Choices: new[] { "Ceiling", "Floor", "U-arm", "Mobile" }) { Tier = ReferenceFieldTier.Core, Why = "Test geometry; shielding layout." },
        new("receptors", "Image receptor positions", "System", ReferenceFieldKind.List, Choices: new[] { "Table", "Wall stand", "Free detector" }) { Tier = ReferenceFieldTier.Core, Why = "Collimation, AEC and centring are tested per receptor.", AppliesTo = new[] { Modalities.XRayRoom } },
        new("generatorType", "Generator type", "Generator", ReferenceFieldKind.Choice, Choices: new[] { "High frequency", "Constant potential", "Three-phase 12-pulse", "Three-phase 6-pulse", "Three-phase", "Single-phase", "Capacitor discharge" }) { Tier = ReferenceFieldTier.Core, Why = "Waveform decides kV and timer test method (battery is a power source, see below)." },
        new("powerSource", "Power source", "Generator", ReferenceFieldKind.Choice, Choices: new[] { "Line", "Battery", "Line + battery" }) { Tier = ReferenceFieldTier.Recommended, Why = "Battery state affects output reproducibility tests.", AppliesTo = new[] { Modalities.XRayPortable } },
        new("powerKw", "Max generator power", "Generator", ReferenceFieldKind.Number, Unit: "kW", Hint: "largest option") { Tier = ReferenceFieldTier.Recommended, Why = "Acceptance; shielding." },
        new("minKvp", "Min tube potential", "Generator", ReferenceFieldKind.Number, Unit: "kV") { Tier = ReferenceFieldTier.Core, Why = "kV accuracy test range." },
        new("maxKvp", "Max tube potential", "Generator", ReferenceFieldKind.Number, Unit: "kV") { Tier = ReferenceFieldTier.Core, Why = "kV accuracy test range; shielding." },
        new("maxMa", "Max tube current", "Generator", ReferenceFieldKind.Number, Unit: "mA", Hint: "for the largest generator option") { Tier = ReferenceFieldTier.Core, Why = "Linearity test range." },
        new("minExposureTime", "Shortest exposure time", "Generator", ReferenceFieldKind.Number, Unit: "ms") { Tier = ReferenceFieldTier.Core, Why = "Timer accuracy test range." },
        new("minMas", "Lowest mAs", "Generator", ReferenceFieldKind.Number, Unit: "mAs") { Tier = ReferenceFieldTier.Recommended, Why = "Low-mAs linearity and reproducibility points." },
        new("maStations", "mA stations", "Generator", ReferenceFieldKind.List, Unit: "mA", Hint: "older generators only; blank if continuous") { Tier = ReferenceFieldTier.Optional, Why = "Adjacent-station linearity test.", NumericItems = true },
        new("exposureMode", "Technique selection", "Generator", ReferenceFieldKind.Choice, Choices: new[] { "kV-mAs", "kV-mA-time", "Both" }) { Tier = ReferenceFieldTier.Recommended, Why = "How linearity and reproducibility tests are set up." },
        new("tubeModel", "Standard tube model", "X-ray tube", ReferenceFieldKind.Text) { Tier = ReferenceFieldTier.Optional, Why = "Tube replacement tracking." },
        new("focalSpotSmall", "Small focal spot (nominal)", "X-ray tube", ReferenceFieldKind.Number, Unit: "mm", Hint: "IEC 60336 nominal value") { Tier = ReferenceFieldTier.Core, Why = "Focal spot test tolerance depends on nominal size." },
        new("focalSpotLarge", "Large focal spot (nominal)", "X-ray tube", ReferenceFieldKind.Number, Unit: "mm") { Tier = ReferenceFieldTier.Core, Why = "As above." },
        new("anodeAngle", "Anode angle", "X-ray tube", ReferenceFieldKind.Number, Unit: "°") { Tier = ReferenceFieldTier.Optional, Why = "Heel effect; simulator spectra." },
        new("anodeHeat", "Anode heat capacity", "X-ray tube", ReferenceFieldKind.Number, Unit: "kHU") { Tier = ReferenceFieldTier.Optional, Why = "Test planning on heat-limited tubes." },
        new("totalFiltration", "Total permanent filtration", "X-ray tube", ReferenceFieldKind.Number, Unit: "mm Al eq", Hint: "tube + collimator, mm Al eq at the stated kV") { Tier = ReferenceFieldTier.Recommended, Why = "HVL interpretation and the 21 CFR 1020.30(m) minimum-HVL check." },
        new("addedFiltration", "Added filtration options", "X-ray tube", ReferenceFieldKind.List, Hint: "e.g. 1 mm Al + 0.1 mm Cu; 1 mm Al + 0.2 mm Cu") { Tier = ReferenceFieldTier.Recommended, Why = "HVL test conditions.", AppliesTo = new[] { Modalities.XRayRoom } },
        new("leakageFactors", "Leakage technique factors", "X-ray tube", ReferenceFieldKind.Text, Hint: "rated kV and mA from the housing label") { Tier = ReferenceFieldTier.Optional, Why = "Tube-housing leakage test (21 CFR 1020.30(k)) at acceptance and after a tube change." },
        new("pbl", "Automatic collimation (PBL)", "Collimator", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Recommended, Why = "PBL test applies where fitted (21 CFR 1020.31).", AppliesTo = new[] { Modalities.XRayRoom } },
        new("detectorType", "Detector type", "Detector", ReferenceFieldKind.Choice, Choices: new[] { "DR flat panel", "CR", "Screen-film" }) { Tier = ReferenceFieldTier.Core, Why = "Which image tests apply." },
        new("compatibleDetectors", "Compatible detectors", "Detector", ReferenceFieldKind.Link, Hint: "pick from the X-ray detector catalogue") { Tier = ReferenceFieldTier.Recommended, Why = "Links to detector specs; units record the fitted serials.", LinkTarget = ReferenceLinkTarget.XrayDetector, LinkMany = true },
        new("eiConvention", "Exposure index convention", "Detector", ReferenceFieldKind.Choice, Choices: new[] { "IEC 62494-1 EI with DI", "S value", "lgM", "REX", "EXI", "DEI", "Carestream EI", "Other" }) { Tier = ReferenceFieldTier.Core, Why = "EI accuracy test method; whether DI is shown. For retrofits record the detector console's convention." },
        new("aecChambers", "AEC chambers per receptor", "AEC", ReferenceFieldKind.Number) { Tier = ReferenceFieldTier.Core, Why = "AEC balance and reproducibility tests.", AppliesTo = new[] { Modalities.XRayRoom } },
        new("aecWall", "AEC on wall stand", "AEC", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Core, Why = "Wall AEC balance and reproducibility tests apply.", AppliesTo = new[] { Modalities.XRayRoom } },
        new("aecTable", "AEC on table", "AEC", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Core, Why = "Table AEC balance and reproducibility tests apply.", AppliesTo = new[] { Modalities.XRayRoom } },
        new("selectableTimer", "Selectable exposure time", "Generator", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Core, Why = "Timer accuracy applies only when the exposure time can be set." },
        new("selectableMas", "Selectable mAs", "Generator", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Core, Why = "Exposure linearity applies only when mAs can be stepped." },
        new("sidRange", "SID range", "Geometry", ReferenceFieldKind.Text, Unit: "cm", Hint: "e.g. 100–180") { Tier = ReferenceFieldTier.Recommended, Why = "SID indicator test." },
        new("grid", "Standard grid", "Geometry", ReferenceFieldKind.Text, Hint: "ratio / lines per cm / focus, e.g. 12:1 / 40 / 180") { Tier = ReferenceFieldTier.Recommended, Why = "Grid artifact and AEC tests." },
        new("kapMeter", "KAP (DAP) meter", "Dose", ReferenceFieldKind.Choice, Choices: new[] { "Built-in chamber", "Calculated", "Chamber optional", "None" }) { Tier = ReferenceFieldTier.Recommended, Why = "KAP accuracy test applies; method differs for measured vs calculated KAP." },
        new("rdsr", "Dose report (RDSR)", "Dose", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Recommended, Why = "Dosimetry import." },
        new("advancedApps", "Special applications", "Applications", ReferenceFieldKind.List, Choices: new[] { "Stitching", "Tomosynthesis", "Dual energy" }) { Tier = ReferenceFieldTier.Optional, Why = "Extra tests (stitch accuracy etc.)." },
        new("cabinetUse", "Cabinet use", "Cabinet system", ReferenceFieldKind.Choice, Choices: new[] { "Baggage / parcel inspection", "Specimen imaging", "Industrial inspection", "Other" }) { Tier = ReferenceFieldTier.Recommended, Why = "Decides which regulations and test conditions apply.", AppliesTo = new[] { Modalities.XRayCabinet } },
        new("conveyor", "Conveyor", "Cabinet system", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Core, Why = "Conveyor stop and shielding-curtain checks apply only to a conveyor system.", AppliesTo = new[] { Modalities.XRayCabinet } },
        new("interlocks", "Door or access interlocks", "Cabinet system", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Core, Why = "Interlock test applies where fitted (21 CFR 1020.40).", AppliesTo = new[] { Modalities.XRayCabinet } },
        new("tunnelSize", "Tunnel opening (W x H)", "Cabinet system", ReferenceFieldKind.Text, Unit: "cm", Hint: "e.g. 100 x 100") { Tier = ReferenceFieldTier.Optional, Why = "Leakage survey geometry at the tunnel openings.", AppliesTo = new[] { Modalities.XRayCabinet } },
        new("beamViews", "Beam views", "Cabinet system", ReferenceFieldKind.Choice, Choices: new[] { "Single view", "Dual view", "Multi view" }) { Tier = ReferenceFieldTier.Optional, Why = "Number of generators and beams to survey.", AppliesTo = new[] { Modalities.XRayCabinet } },
    };

    private static readonly ReferenceField[] XrayDetectorFields =
    {
        new("detectorType", "Detector type", "Detector", ReferenceFieldKind.Choice, Choices: new[] { "DR flat panel", "CR" }) { Tier = ReferenceFieldTier.Core, Why = "Which tests apply." },
        new("detectorMaterial", "Scintillator / conversion", "Detector", ReferenceFieldKind.Choice, Choices: new[] { "CsI", "GOS", "a-Se", "Storage phosphor" }) { Tier = ReferenceFieldTier.Recommended, Why = "Image quality expectations." },
        new("detectorSize", "Active area", "Detector", ReferenceFieldKind.Text, Unit: "cm", Hint: "e.g. 43 × 43; CR: the plate sizes the reader takes") { Tier = ReferenceFieldTier.Core, Why = "Field-size tests." },
        new("pixelPitch", "Pixel pitch", "Detector", ReferenceFieldKind.Number, Unit: "µm", Hint: "CR: the reader's sampling pitch") { Tier = ReferenceFieldTier.Core, Why = "Limiting resolution (Nyquist)." },
        new("wireless", "Wireless", "Detector", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Optional, Why = "Detector mix-up checks between rooms." },
    };

    private static readonly ReferenceField[] FluoroscopyFields =
    {
        new("configuration", "Configuration", "System", ReferenceFieldKind.Choice, Choices: new[] { "Under-table R/F", "Over-table R/F", "Mobile C-arm", "Mini C-arm", "Floor C-arm", "Ceiling C-arm", "Robotic" }) { Tier = ReferenceFieldTier.Core, Why = "Reference point, SSD limit, scatter layout." },
        new("planes", "Imaging planes", "System", ReferenceFieldKind.Number, Hint: "1 or 2") { Tier = ReferenceFieldTier.Core, Why = "Each plane is tested.", AppliesTo = new[] { Modalities.FluoroCathLab } },
        new("maxKvp", "Max tube potential", "Generator", ReferenceFieldKind.Number, Unit: "kV") { Tier = ReferenceFieldTier.Core, Why = "kV test range." },
        new("minKvp", "Min tube potential", "Generator", ReferenceFieldKind.Number, Unit: "kV") { Tier = ReferenceFieldTier.Recommended, Why = "kV accuracy test range." },
        new("maxMa", "Max tube current", "Generator", ReferenceFieldKind.Number, Unit: "mA") { Tier = ReferenceFieldTier.Recommended, Why = "Record-mode limits." },
        new("powerKw", "Generator power", "Generator", ReferenceFieldKind.Number, Unit: "kW") { Tier = ReferenceFieldTier.Optional, Why = "Acceptance." },
        new("focalSpotSmall", "Small focal spot (nominal)", "X-ray tube", ReferenceFieldKind.Number, Unit: "mm") { Tier = ReferenceFieldTier.Recommended, Why = "Resolution and focal spot tests." },
        new("focalSpotLarge", "Large focal spot (nominal)", "X-ray tube", ReferenceFieldKind.Number, Unit: "mm") { Tier = ReferenceFieldTier.Recommended, Why = "As above." },
        new("anodeHeat", "Anode heat capacity", "X-ray tube", ReferenceFieldKind.Number, Unit: "kHU") { Tier = ReferenceFieldTier.Optional, Why = "Test planning." },
        new("spectralFilters", "Spectral (Cu) filters", "X-ray tube", ReferenceFieldKind.List, Hint: "e.g. 0.1 Cu + 1 Al; 0.2 Cu + 1 Al; 0.9 Cu") { Tier = ReferenceFieldTier.Core, Why = "HVL and dose-rate test conditions." },
        new("totalFiltration", "Total permanent filtration", "X-ray tube", ReferenceFieldKind.Number, Unit: "mm Al eq", Hint: "tube + collimator, at the stated kV") { Tier = ReferenceFieldTier.Recommended, Why = "HVL interpretation (21 CFR 1020.30(m))." },
        new("detectorType", "Detector type", "Imaging", ReferenceFieldKind.Choice, Choices: new[] { "Flat panel", "Image intensifier" }) { Tier = ReferenceFieldTier.Core, Why = "Which image tests apply." },
        new("detectorSize", "Detector size", "Imaging", ReferenceFieldKind.Text, Unit: "cm", Hint: "flat panel, e.g. 30 × 38 (for an image intensifier the largest field size covers it)") { Tier = ReferenceFieldTier.Core, Why = "Field-size tests." },
        new("fieldSizes", "Field sizes / magnification modes", "Imaging", ReferenceFieldKind.List, Unit: "cm", Hint: "e.g. 48; 42; 32; 22") { Tier = ReferenceFieldTier.Core, Why = "AKR and resolution are measured per field size.", NumericItems = true },
        new("pixelPitch", "Pixel pitch", "Imaging", ReferenceFieldKind.Number, Unit: "µm", Hint: "flat panel only") { Tier = ReferenceFieldTier.Recommended, Why = "Resolution expectation." },
        new("pulseRates", "Pulse rates", "Imaging", ReferenceFieldKind.List, Unit: "pps", Hint: "e.g. 30; 15; 7.5; 3.75") { Tier = ReferenceFieldTier.Core, Why = "AKR test matrix.", NumericItems = true },
        new("doseModes", "Fluoro dose modes", "Imaging", ReferenceFieldKind.List, Hint: "vendor names, e.g. Low; Normal; High") { Tier = ReferenceFieldTier.Core, Why = "AKR test matrix." },
        new("acqFrameRates", "Acquisition frame rates", "Imaging", ReferenceFieldKind.List, Unit: "fps") { Tier = ReferenceFieldTier.Recommended, Why = "Cine/DSA dose tests.", NumericItems = true },
        new("cbct", "3D / cone-beam CT", "Imaging", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Recommended, Why = "CBCT dose test applies." },
        new("hlc", "High-level control", "Dose", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Core, Why = "HLC rate limit and audible signal test (21 CFR 1020.32(d))." },
        new("rateDisplay", "Displays dose rate", "Dose", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Core, Why = "Entrance skin exposure (dose rate accuracy) compares the displayed rate with the measured rate; N/A when the system shows none." },
        new("cine", "Cine / record mode", "Imaging", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Recommended, Why = "The Cine dose rate and its time to notification values are reported only where the unit has a cine mode." },
        new("referencePoint", "Ka,r display reference point", "Dose", ReferenceFieldKind.Choice, Choices: new[] { "IRP (15 cm toward the source from isocentre)", "Manufacturer-defined", "AKR compliance point (table systems)", "Not applicable" }) { Tier = ReferenceFieldTier.Core, Why = "Ka,r and AKR display accuracy are judged at this point (21 CFR 1020.32(k)); C-arms use the IRP or a manufacturer point, table systems use the 1020.32(d)(3) compliance point." },
        new("minSsd", "Minimum source–skin distance", "Dose", ReferenceFieldKind.Number, Unit: "cm") { Tier = ReferenceFieldTier.Core, Why = "SSD limit check (21 CFR 1020.32(g)); mini C-arm limits differ." },
        new("sidRange", "SID range", "Geometry", ReferenceFieldKind.Text, Unit: "cm", Hint: "fixed C-arms: one value") { Tier = ReferenceFieldTier.Recommended, Why = "AKR geometry." },
        new("kapMeter", "KAP meter", "Dose", ReferenceFieldKind.Choice, Choices: new[] { "Built-in chamber", "Calculated", "Chamber optional", "None" }) { Tier = ReferenceFieldTier.Core, Why = "KAP accuracy test; method differs for measured vs calculated KAP." },
        new("lastImageHold", "Last image hold", "Dose", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Optional, Why = "Regulatory feature check (21 CFR 1020.32(j))." },
        new("grid", "Grid", "Geometry", ReferenceFieldKind.Text, Hint: "ratio / lines / focus; removable?") { Tier = ReferenceFieldTier.Optional, Why = "Paediatric dose; artifacts." },
        new("tableAttenuation", "Tabletop + pad attenuation", "Geometry", ReferenceFieldKind.Number, Unit: "mm Al eq", Hint: "at the stated kV") { Tier = ReferenceFieldTier.Optional, Why = "Converting entrance AKR; table attenuation limit (21 CFR 1020.30(n)).", AppliesTo = new[] { Modalities.FluoroRoom } },
        new("rdsr", "Dose report (RDSR)", "Dose", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Recommended, Why = "Dosimetry import." },
    };

    private static readonly ReferenceField[] CtFields =
    {
        new("sources", "X-ray sources", "System", ReferenceFieldKind.Number, Hint: "1 or 2") { Tier = ReferenceFieldTier.Core, Why = "Dual-source: both tubes are tested." },
        new("kvSettings", "kV settings", "Generator", ReferenceFieldKind.List, Unit: "kV", Hint: "e.g. 70; 80; 100; 120; 140") { Tier = ReferenceFieldTier.Core, Why = "kV accuracy, CT number vs kV, CTDI per kV.", NumericItems = true },
        new("maxMa", "Max tube current", "Generator", ReferenceFieldKind.Number, Unit: "mA") { Tier = ReferenceFieldTier.Recommended, Why = "Linearity range." },
        new("powerKw", "Generator power", "Generator", ReferenceFieldKind.Number, Unit: "kW") { Tier = ReferenceFieldTier.Optional, Why = "Acceptance." },
        new("focalSpots", "Focal spots (nominal)", "X-ray tube", ReferenceFieldKind.List, Unit: "mm") { Tier = ReferenceFieldTier.Recommended, Why = "Resolution expectations.", NumericItems = true },
        new("anodeAngle", "Anode angle", "X-ray tube", ReferenceFieldKind.Number, Unit: "°") { Tier = ReferenceFieldTier.Optional, Why = "Simulator spectrum." },
        new("anodeHeat", "Anode heat capacity", "X-ray tube", ReferenceFieldKind.Number, Unit: "kHU", Hint: "e.g. 7.5 MHU = 7500; the physical anode value, not an \"MHU equivalent\"") { Tier = ReferenceFieldTier.Optional, Why = "Test planning on heat-limited tubes; tube replacement comparison." },
        new("beamFiltration", "Beam filtration before bowtie", "X-ray tube", ReferenceFieldKind.Text, Hint: "mm Al eq + mm Cu") { Tier = ReferenceFieldTier.Optional, Why = "HVL interpretation; simulator spectrum." },
        new("tubeModel", "Standard tube model", "X-ray tube", ReferenceFieldKind.Text) { Tier = ReferenceFieldTier.Optional, Why = "Tube replacement tracking." },
        new("detectorTech", "Detector technology", "Detector", ReferenceFieldKind.Choice, Choices: new[] { "Energy-integrating", "Photon-counting" }) { Tier = ReferenceFieldTier.Core, Why = "Which tests and spectral checks apply." },
        new("detectorRows", "Detector rows", "Detector", ReferenceFieldKind.Number, Hint: "physical rows, not slices") { Tier = ReferenceFieldTier.Core, Why = "Identifies configuration." },
        new("elementWidth", "Row width at isocentre", "Detector", ReferenceFieldKind.Number, Unit: "mm", Hint: "e.g. 0.6 / 0.625 / 0.5; on hybrid arrays rows × width ≠ coverage") { Tier = ReferenceFieldTier.Core, Why = "Beam-width test; collimation list." },
        new("coverage", "Detector coverage", "Detector", ReferenceFieldKind.Number, Unit: "mm") { Tier = ReferenceFieldTier.Core, Why = "Widest beam." },
        new("collimations", "Nominal beam collimations", "Detector", ReferenceFieldKind.List, Unit: "N × T mm", Hint: "e.g. 16 × 0.6; 32 × 1.2; 64 × 0.6 (nominal, not measured width)") { Tier = ReferenceFieldTier.Core, Why = "Radiation beam width test per collimation (ACR annual, AAPM acceptance)." },
        new("bore", "Gantry aperture", "Geometry", ReferenceFieldKind.Number, Unit: "cm") { Tier = ReferenceFieldTier.Core, Why = "Phantom setup; RT simulation." },
        new("scanFov", "Max scan field of view", "Geometry", ReferenceFieldKind.Number, Unit: "cm", Hint: "tube A on dual-source") { Tier = ReferenceFieldTier.Core, Why = "Phantom FOV choices." },
        new("scanFovB", "Scan field of view, tube B", "Geometry", ReferenceFieldKind.Number, Unit: "cm", Hint: "dual-source only") { Tier = ReferenceFieldTier.Optional, Why = "Tube B tests use the smaller FOV." },
        new("extendedFov", "Extended FOV", "Geometry", ReferenceFieldKind.Number, Unit: "cm") { Tier = ReferenceFieldTier.Optional, Why = "RT simulation." },
        new("sourceIso", "Source–isocentre distance", "Geometry", ReferenceFieldKind.Number, Unit: "mm") { Tier = ReferenceFieldTier.Optional, Why = "Dose geometry; simulator." },
        new("sourceDetector", "Source–detector distance", "Geometry", ReferenceFieldKind.Number, Unit: "mm") { Tier = ReferenceFieldTier.Optional, Why = "Simulator geometry." },
        new("fanAngle", "Fan angle", "Geometry", ReferenceFieldKind.Number, Unit: "°", Hint: "full fan") { Tier = ReferenceFieldTier.Optional, Why = "Simulator geometry (\"simulate a real unit\")." },
        new("channelsPerRow", "Detector channels per row", "Detector", ReferenceFieldKind.Number) { Tier = ReferenceFieldTier.Optional, Why = "Simulator geometry." },
        new("tableLimit", "Table weight limit", "Geometry", ReferenceFieldKind.Number, Unit: "kg") { Tier = ReferenceFieldTier.Optional, Why = "Safety." },
        new("minRotation", "Fastest rotation", "Acquisition", ReferenceFieldKind.Number, Unit: "s") { Tier = ReferenceFieldTier.Recommended, Why = "Protocol review." },
        new("bowties", "Bowtie filters", "Acquisition", ReferenceFieldKind.List, Hint: "e.g. head; body") { Tier = ReferenceFieldTier.Recommended, Why = "CTDI per phantom; simulator." },
        new("spectral", "Spectral method", "Acquisition", ReferenceFieldKind.Choice, Choices: new[] { "None", "Dual-source", "kV switching", "Dual-layer detector", "Split filter", "Sequential" }) { Tier = ReferenceFieldTier.Recommended, Why = "Spectral QC tests. Photon-counting detectors are spectral by design (see Detector technology)." },
        new("reconstruction", "Iterative / AI reconstruction options", "Reconstruction", ReferenceFieldKind.List, Hint: "e.g. SAFIRE; ADMIRE") { Tier = ReferenceFieldTier.Recommended, Why = "Protocol review; image-quality expectations. Installed options are on the unit." },
        new("kernels", "Reconstruction kernel families", "Reconstruction", ReferenceFieldKind.List, Hint: "e.g. Br; Hr; Qr") { Tier = ReferenceFieldTier.Optional, Why = "Protocol review; simulator kernels." },
        new("qaPhantom", "Manufacturer QA phantom", "QC", ReferenceFieldKind.Text) { Tier = ReferenceFieldTier.Recommended, Why = "Technologist daily QC setup." },
        new("doseModulation", "Tube current modulation", "Dose", ReferenceFieldKind.Text, Hint: "vendor name") { Tier = ReferenceFieldTier.Recommended, Why = "Protocol review; TCM test (AAPM TG-233)." },
        new("autoKv", "Automatic kV selection", "Dose", ReferenceFieldKind.Text, Hint: "vendor name, or none") { Tier = ReferenceFieldTier.Recommended, Why = "Protocol review." },
        new("xr29", "NEMA XR-29 available from software", "Dose", ReferenceFieldKind.Text, Hint: "e.g. VB20 or later; 'Not available'; installed status on the unit") { Tier = ReferenceFieldTier.Recommended, Why = "CMS outpatient CT payment check (XR-29 includes RDSR and Dose Check)." },
        new("ctdiHead", "CTDIw per 100 mAs, 16 cm head", "Dose", ReferenceFieldKind.Number, Unit: "mGy", Hint: "axial, 120 kV, head bowtie/FOV, at the vendor's reference collimation (note it in Specification source)") { Tier = ReferenceFieldTier.Core, Why = "Acceptance comparison with the manufacturer's stated CTDI (21 CFR 1020.33(c)); dose benchmarking." },
        new("ctdiBody", "CTDIw per 100 mAs, 32 cm body", "Dose", ReferenceFieldKind.Number, Unit: "mGy", Hint: "axial, 120 kV, body bowtie/FOV, at the vendor's reference collimation") { Tier = ReferenceFieldTier.Core, Why = "Acceptance comparison with the manufacturer's stated CTDI (21 CFR 1020.33(c)); dose benchmarking." },
        new("noiseSpec", "Noise specification", "Acceptance spec", ReferenceFieldKind.Text, Unit: "HU", Hint: "value and conditions (phantom, kV, mAs, slice)") { Tier = ReferenceFieldTier.Recommended, Why = "Acceptance pass/fail." },
        new("mtfSpec", "Spatial resolution specification", "Acceptance spec", ReferenceFieldKind.Text, Unit: "lp/cm", Hint: "MTF 50 % / 10 % and kernel") { Tier = ReferenceFieldTier.Recommended, Why = "Acceptance pass/fail." },
        new("lcdSpec", "Low-contrast specification", "Acceptance spec", ReferenceFieldKind.Text, Hint: "e.g. 5 mm at 0.3 % at x mGy") { Tier = ReferenceFieldTier.Optional, Why = "Acceptance pass/fail." },
        new("ctdiByKv", "CTDIw per 100 mAs by kV", "Dose", ReferenceFieldKind.Text, Unit: "mGy", Hint: "head and body for each kV, from the manual") { Tier = ReferenceFieldTier.Optional, Why = "Dosimetry at every kV." },
    };

    private static readonly ReferenceField[] MriFields =
    {
        new("fieldStrength", "Field strength", "Magnet", ReferenceFieldKind.Number, Unit: "T") { Tier = ReferenceFieldTier.Core, Why = "ACR limits, SAR, implant conditions." },
        new("magnetType", "Magnet type", "Magnet", ReferenceFieldKind.Choice, Choices: new[] { "Superconducting", "Permanent", "Resistive" }) { Tier = ReferenceFieldTier.Recommended, Why = "Quench and safety planning." },
        new("geometry", "Magnet geometry", "Magnet", ReferenceFieldKind.Choice, Choices: new[] { "Cylindrical", "Open", "Extremity", "Head-only" }) { Tier = ReferenceFieldTier.Core, Why = "Phantom size and test set." },
        new("bore", "Bore diameter", "Magnet", ReferenceFieldKind.Number, Unit: "cm") { Tier = ReferenceFieldTier.Core, Why = "Phantom fit." },
        new("cryogen", "Cryogen design", "Magnet", ReferenceFieldKind.Choice, Choices: new[] { "Conventional", "Zero boil-off", "Sealed low-helium", "None" }) { Tier = ReferenceFieldTier.Recommended, Why = "Quench safety." },
        new("heliumVolume", "Helium volume", "Magnet", ReferenceFieldKind.Number, Unit: "L") { Tier = ReferenceFieldTier.Recommended, Why = "Oxygen-depletion and quench-vent review." },
        new("homogeneity", "Homogeneity", "Magnet", ReferenceFieldKind.Text, Unit: "ppm", Hint: "value, statistic and DSV, e.g. 0.5 ppm Vrms over 40 cm") { Tier = ReferenceFieldTier.Optional, Why = "Geometric accuracy expectation." },
        new("fringeField", "Fringe-field line, radial", "Safety", ReferenceFieldKind.Number, Unit: "m", Hint: "from isocentre, standard shielding variant; contour below") { Tier = ReferenceFieldTier.Recommended, Why = "Zone planning; siting." },
        new("fringeAxial", "Fringe-field line, axial", "Safety", ReferenceFieldKind.Number, Unit: "m", Hint: "from isocentre") { Tier = ReferenceFieldTier.Recommended, Why = "Zone planning; siting." },
        new("fringeContour", "Fringe-field contour quoted", "Safety", ReferenceFieldKind.Choice, Choices: new[] { "0.5 mT (5 G)", "0.9 mT (9 G)" }) { Tier = ReferenceFieldTier.Recommended, Why = "IEC 60601-2-33 ed. 4 moved the threshold to 0.9 mT; newer siting guides quote 9 G." },
        new("fringeOtherLevel", "Second fringe-field line", "Safety", ReferenceFieldKind.Number, Unit: "mT", Hint: "another contour on the vendor's siting drawing, e.g. 3 mT; its extents below") { Tier = ReferenceFieldTier.Optional, Why = "Drawn on floor maps beside the 5 G line (B3.15): projectile and zone planning." },
        new("fringeOtherRadial", "Second fringe-field line, radial", "Safety", ReferenceFieldKind.Number, Unit: "m", Hint: "from isocentre, from the vendor's siting drawing") { Tier = ReferenceFieldTier.Optional, Why = "Drawn on floor maps (B3.15)." },
        new("fringeOtherAxial", "Second fringe-field line, axial", "Safety", ReferenceFieldKind.Number, Unit: "m", Hint: "from isocentre, from the vendor's siting drawing") { Tier = ReferenceFieldTier.Optional, Why = "Drawn on floor maps (B3.15)." },
        new("maxSfg", "Max spatial field gradient", "Safety", ReferenceFieldKind.Number, Unit: "T/m", Hint: "max |∇B| in the patient-accessible volume, from the vendor MR-safety document; 1 T/m = 100 G/cm") { Tier = ReferenceFieldTier.Recommended, Why = "MR Conditional implant screening." },
        new("gradientAmplitude", "Max gradient amplitude", "Gradients", ReferenceFieldKind.List, Unit: "mT/m", Hint: "peak per axis, one value per gradient option") { Tier = ReferenceFieldTier.Recommended, Why = "Acceptance; implant conditions.", NumericItems = true },
        new("slewRate", "Max slew rate", "Gradients", ReferenceFieldKind.List, Unit: "T/m/s", Hint: "peak per axis, one value per gradient option") { Tier = ReferenceFieldTier.Recommended, Why = "PNS; implant conditions (slew limits).", NumericItems = true },
        new("txChannels", "RF transmit channels", "RF", ReferenceFieldKind.Number) { Tier = ReferenceFieldTier.Optional, Why = "B1 uniformity expectations." },
        new("rxChannels", "RF receive channels", "RF", ReferenceFieldKind.List, Hint: "available options") { Tier = ReferenceFieldTier.Optional, Why = "Coil compatibility.", NumericItems = true },
        new("coils", "Coil options", "RF", ReferenceFieldKind.List, Hint: "coils offered for the model; coils on site go on the unit") { Tier = ReferenceFieldTier.Optional, Why = "Coil tests." },
        new("maxFov", "Max field of view", "Imaging", ReferenceFieldKind.Number, Unit: "cm", Hint: "largest axis") { Tier = ReferenceFieldTier.Optional, Why = "Phantom positioning." },
        new("acrPhantom", "ACR phantom", "QC", ReferenceFieldKind.Choice, Choices: new[] { "Large", "Medium", "Small" }) { Tier = ReferenceFieldTier.Core, Why = "Which ACR phantom tests apply." },
        new("qaPhantom", "Manufacturer QA phantom", "QC", ReferenceFieldKind.Text) { Tier = ReferenceFieldTier.Recommended, Why = "Daily QC setup." },
        new("phantomShimCheck", "Phantom Shim Check (Siemens)", "QC", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Recommended, Why = "Siemens units report homogeneity with the Phantom Shim Check (24 cm volume and the A10, A11 and B11 terms) instead of the spectral peak method.", AppliesTo = new[] { Modalities.MRI } },
        new("mrapNumber", "ACR MRAP number", "QC", ReferenceFieldKind.Text) { Tier = ReferenceFieldTier.Optional, Why = "Printed on the report summary (ACR MRI Accreditation Program number).", AppliesTo = new[] { Modalities.MRI } },
        new("phantomSerial", "ACR phantom serial number", "QC", ReferenceFieldKind.Text) { Tier = ReferenceFieldTier.Optional, Why = "Printed on the report summary.", AppliesTo = new[] { Modalities.MRI } },
        new("tableLimit", "Table weight limit", "Patient", ReferenceFieldKind.Number, Unit: "kg") { Tier = ReferenceFieldTier.Optional, Why = "Safety." },
    };

    private static readonly ReferenceField[] UltrasoundFields =
    {
        new("formFactor", "Form factor", "System", ReferenceFieldKind.Choice, Choices: new[] { "Cart", "Portable", "Handheld" }) { Tier = ReferenceFieldTier.Recommended, Why = "Test logistics." },
        new("application", "Main application", "System", ReferenceFieldKind.Choice, Choices: new[] { "General", "Cardiac", "Women's health", "Point of care", "Breast (automated)" }) { Tier = ReferenceFieldTier.Optional, Why = "Which probes and tests matter." },
        new("transducers", "Compatible transducers", "Transducers", ReferenceFieldKind.Link, Hint: "pick from the US transducer catalogue") { Tier = ReferenceFieldTier.Core, Why = "Per-probe tests; units record fitted probe serials.", LinkTarget = ReferenceLinkTarget.Transducer, LinkMany = true },
        new("modes", "Imaging modes", "Imaging", ReferenceFieldKind.List, Choices: new[] { "B", "M", "Colour", "Power", "PW", "CW" }) { Tier = ReferenceFieldTier.Core, Why = "Whether Doppler tests apply." },
        new("elastography", "Elastography", "Imaging", ReferenceFieldKind.List, Choices: new[] { "Strain", "Point shear wave", "2D shear wave" }) { Tier = ReferenceFieldTier.Recommended, Why = "Elastography phantom tests. Installed methods are on the unit." },
        new("contrast", "Contrast imaging", "Imaging", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Optional, Why = "CEUS QC." },
        new("usapNumber", "ACR USAP number", "Accreditation", ReferenceFieldKind.Text, Hint: "the system's ACR Ultrasound Accreditation Program number") { Tier = ReferenceFieldTier.Optional, Why = "Printed on the summary page of the ultrasound report." },
    };

    private static readonly ReferenceField[] TransducerFields =
    {
        new("arrayType", "Array geometry", "Geometry", ReferenceFieldKind.Choice, Choices: new[] { "Linear", "Curved", "Phased", "Matrix", "Mechanical 3D", "Single-element" }) { Tier = ReferenceFieldTier.Core, Why = "Which ACR tests apply and how." },
        new("route", "Use", "Geometry", ReferenceFieldKind.Choice, Choices: new[] { "Surface", "Endocavity", "TEE", "Intraoperative", "Non-imaging CW" }) { Tier = ReferenceFieldTier.Core, Why = "Phantom coupling and test method." },
        new("freqMin", "Lowest frequency", "Acoustic", ReferenceFieldKind.Number, Unit: "MHz") { Tier = ReferenceFieldTier.Core, Why = "Penetration expectation; phantom choice." },
        new("freqMax", "Highest frequency", "Acoustic", ReferenceFieldKind.Number, Unit: "MHz") { Tier = ReferenceFieldTier.Core, Why = "Resolution expectation; phantom choice." },
        new("aperture", "Aperture length", "Geometry", ReferenceFieldKind.Number, Unit: "mm", Hint: "linear and curved") { Tier = ReferenceFieldTier.Recommended, Why = "Uniformity and dropout test width." },
        new("fovAngle", "Sector / FOV angle", "Geometry", ReferenceFieldKind.Number, Unit: "°", Hint: "curved, phased, endocavity") { Tier = ReferenceFieldTier.Optional, Why = "Field-of-view check." },
        new("probeModes", "Supported modes", "Acoustic", ReferenceFieldKind.List, Choices: new[] { "B", "Colour", "PW", "CW", "Elastography", "3D" }) { Tier = ReferenceFieldTier.Recommended, Why = "Scopes per-probe Doppler and elastography tests." },
    };

    private static readonly ReferenceField[] MammographyFields =
    {
        new("systemType", "System type", "System", ReferenceFieldKind.Choice, Choices: new[] { "Upright mammography", "Prone biopsy table", "Upright biopsy add-on" }) { Tier = ReferenceFieldTier.Core, Why = "Which MQSA/ACR tests apply." },
        new("fdaModes", "FDA-approved/cleared modes", "System", ReferenceFieldKind.List, Choices: new[] { "2D", "DBT", "Synthesized 2D", "Contrast-enhanced" }) { Tier = ReferenceFieldTier.Core, Why = "MQSA: each mode needs FDA premarket authorisation (21 CFR 900.12(b)) and its own tests; DBT and CEM tests follow from this list. Installed modes are on the unit.", AppliesTo = new[] { Modalities.MammoRoom } },
        new("minKvp", "Min tube potential", "Generator", ReferenceFieldKind.Number, Unit: "kV") { Tier = ReferenceFieldTier.Core, Why = "kV test range." },
        new("maxKvp", "Max tube potential", "Generator", ReferenceFieldKind.Number, Unit: "kV") { Tier = ReferenceFieldTier.Core, Why = "kV test range." },
        new("targetFilter", "Target / filter combinations", "X-ray tube", ReferenceFieldKind.List, Hint: "e.g. W/Rh; W/Ag; per mode") { Tier = ReferenceFieldTier.Core, Why = "HVL and AEC test matrix." },
        new("focalSpotLarge", "Large (contact) focal spot", "X-ray tube", ReferenceFieldKind.Number, Unit: "mm", Hint: "e.g. 0.3") { Tier = ReferenceFieldTier.Core, Why = "Contact-mode resolution." },
        new("focalSpotSmall", "Small (magnification) focal spot", "X-ray tube", ReferenceFieldKind.Number, Unit: "mm", Hint: "e.g. 0.1") { Tier = ReferenceFieldTier.Core, Why = "Mag-mode resolution." },
        new("sid", "Source–image distance", "Geometry", ReferenceFieldKind.Number, Unit: "cm") { Tier = ReferenceFieldTier.Core, Why = "Dose and magnification calculations." },
        new("magFactors", "Magnification factors", "Geometry", ReferenceFieldKind.List, Hint: "e.g. 1.5; 1.8") { Tier = ReferenceFieldTier.Recommended, Why = "Mag-mode tests.", AppliesTo = new[] { Modalities.MammoRoom }, NumericItems = true },
        new("detectorType", "Detector type", "Detector", ReferenceFieldKind.Choice, Choices: new[] { "DR flat panel", "CR", "Screen-film" }) { Tier = ReferenceFieldTier.Core, Why = "Which tests apply." },
        new("detectorMaterial", "Detector conversion", "Detector", ReferenceFieldKind.Choice, Choices: new[] { "a-Se direct", "CsI indirect", "Photon-counting" }) { Tier = ReferenceFieldTier.Recommended, Why = "Artifact patterns." },
        new("detectorSize", "Detector size", "Detector", ReferenceFieldKind.Text, Unit: "cm", Hint: "e.g. 24 × 29") { Tier = ReferenceFieldTier.Core, Why = "Field coverage tests." },
        new("pixelPitch", "Pixel pitch", "Detector", ReferenceFieldKind.Number, Unit: "µm", Hint: "native 2D value; binned DBT pitch in Specification source") { Tier = ReferenceFieldTier.Core, Why = "Resolution expectation." },
        new("tomoAngle", "Tomosynthesis angular range", "DBT", ReferenceFieldKind.Number, Unit: "°") { Tier = ReferenceFieldTier.Recommended, Why = "DBT geometry (when DBT is in FDA modes).", AppliesTo = new[] { Modalities.MammoRoom } },
        new("dbt", "Digital breast tomosynthesis (DBT)", "DBT", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Core, Why = "Tomosynthesis tests (alignment, AEC, dose, phantom, kVp) apply.", AppliesTo = new[] { Modalities.MammoRoom } },
        new("cedm", "Contrast-enhanced mammography (CEDM / CESM)", "Contrast-enhanced", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Core, Why = "Contrast-enhanced dose and beam quality tests apply.", AppliesTo = new[] { Modalities.MammoRoom } },
        new("smartCurve", "SmartCurve paddles", "Compression", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Recommended, Why = "SmartCurve paddle alignment test applies.", AppliesTo = new[] { Modalities.MammoRoom } },
        new("magMode", "Magnification imaging", "Geometry", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Core, Why = "The magnification AEC exposure is part of the AEC performance test.", AppliesTo = new[] { Modalities.MammoRoom } },
        new("qcManual", "GE QC manual", "System", ReferenceFieldKind.Choice, Choices: new[] { "5845677-8EN Rev 5", "5762778-8EN Rev 6" }) { Tier = ReferenceFieldTier.Recommended, Why = "GE Pristina: the QC manual revision the unit is surveyed against (the IQST test, or the sub-system MTF and radiation output tests of the older manual).", AppliesTo = new[] { Modalities.MammoRoom } },
        new("filmPrinter", "DICOM / film printer", "Accessories", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Recommended, Why = "Printer QC test applies.", AppliesTo = new[] { Modalities.MammoRoom } },
        new("biopsy", "Biopsy attachment available", "Imaging", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Recommended, Why = "Stereotactic tests.", AppliesTo = new[] { Modalities.MammoRoom } },
        new("stereoAngle", "Stereo angle", "Biopsy", ReferenceFieldKind.Text, Unit: "°", Hint: "e.g. ±15") { Tier = ReferenceFieldTier.Core, Why = "Localisation accuracy test geometry.", AppliesTo = new[] { Modalities.MammoStereotactic } },
        new("stxDbt", "Tomosynthesis-guided biopsy", "Biopsy", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Recommended, Why = "Shows the tomosynthesis tests of the stereotactic suite.", AppliesTo = new[] { Modalities.MammoStereotactic } },
        new("stxCedm", "Contrast-enhanced (CEDM/CESM) biopsy", "Biopsy", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Recommended, Why = "Shows the CEDM tests of the stereotactic suite.", AppliesTo = new[] { Modalities.MammoStereotactic } },
        new("stxPrinter", "DICOM printer in use", "Biopsy", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Optional, Why = "Shows the hardcopy quality control task of the technologist QC review.", AppliesTo = new[] { Modalities.MammoStereotactic } },
        new("aecModes", "AEC modes", "AEC", ReferenceFieldKind.List, Hint: "e.g. AOP Dose; Std; Contrast") { Tier = ReferenceFieldTier.Core, Why = "AEC performance tests." },
        new("grid", "Grid", "AEC", ReferenceFieldKind.Text, Hint: "type and ratio, e.g. HTC cellular 3.8:1; DBT gridless?") { Tier = ReferenceFieldTier.Recommended, Why = "Grid artifacts; AEC behaviour per mode." },
        new("doseDisplay", "Displayed dose", "Dose", ReferenceFieldKind.Text, Hint: "AGD and/or ESAK; calculation method") { Tier = ReferenceFieldTier.Optional, Why = "Compare displayed AGD with the physicist's AGD." },
        new("maxCompression", "Initial power-drive compression force", "Compression", ReferenceFieldKind.Number, Unit: "N", Hint: "manufacturer max; MQSA requires 111–200 N (25–45 lb)") { Tier = ReferenceFieldTier.Core, Why = "Compression force test (21 CFR 900.12).", AppliesTo = new[] { Modalities.MammoRoom } },
        new("qcProgram", "Manufacturer QC program and phantom", "QC", ReferenceFieldKind.Text, Hint: "e.g. ACR DM phantom; QC manual revision") { Tier = ReferenceFieldTier.Core, Why = "MQSA: the manufacturer's QC applies; drives the test plan." },
    };

    private static readonly ReferenceField[] MammographyMonitorFields =
    {
        new("monitorResolution", "Native matrix", "Display", ReferenceFieldKind.Text, Unit: "pixels", Hint: "width × height, e.g. 2048 × 2560 (5 MP)") { Tier = ReferenceFieldTier.Core, Why = "ACR display tests." },
        new("displayPitch", "Pixel pitch", "Display", ReferenceFieldKind.Number, Unit: "mm") { Tier = ReferenceFieldTier.Recommended, Why = "Resolution test." },
        new("colour", "Colour or grayscale", "Display", ReferenceFieldKind.Choice, Choices: new[] { "Grayscale", "Colour" }) { Tier = ReferenceFieldTier.Core, Why = "Calibration target." },
        new("maxLuminance", "Max luminance (spec)", "Luminance", ReferenceFieldKind.Number, Unit: "cd/m²") { Tier = ReferenceFieldTier.Core, Why = "Lmax test headroom." },
        new("calLuminance", "Recommended calibrated luminance", "Luminance", ReferenceFieldKind.Number, Unit: "cd/m²", Hint: "manufacturer recommendation; the calibrated target set on site is a unit fact") { Tier = ReferenceFieldTier.Recommended, Why = "Lmax target." },
        new("contrastRatio", "Contrast ratio", "Luminance", ReferenceFieldKind.Number, Hint: "manufacturer value, e.g. 1500 for 1500:1 (not the measured luminance ratio)") { Tier = ReferenceFieldTier.Optional, Why = "Luminance ratio test." },
        new("frontSensor", "Built-in front sensor", "Calibration", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Recommended, Why = "Self-QC trust." },
        new("qaSoftware", "QA software", "Calibration", ReferenceFieldKind.Text, Hint: "e.g. QAWeb, RadiCS") { Tier = ReferenceFieldTier.Recommended, Why = "Which QC records to collect." },
        new("acrForm", "ACR workstation QC form", "Regulatory", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Recommended, Why = "Yes: the report includes the ACR \"Radiologist Workstation Monitor QC\" form (DM phantom, distance, test pattern, luminance matching, manufacturer tests)." },
        new("fdaMammo", "FDA clearance", "Regulatory", ReferenceFieldKind.Choice, Choices: new[] { "Mammography incl. DBT", "Mammography 2D", "Not cleared for mammography" }) { Tier = ReferenceFieldTier.Core, Why = "MQSA: devices used in mammography need FDA premarket authorisation (21 CFR 900.12(b)(2)(i), as amended 2023; displays under 21 CFR 892.2050). Applies to the display + controller system; 510(k) number in Specification source." },
    };

    private static readonly ReferenceField[] GammaCameraFields =
    {
        new("cameraType", "Camera type", "System", ReferenceFieldKind.Choice, Choices: new[] { "General purpose", "Cardiac", "Small-field", "Breast (MBI)", "Ring (multi-detector SPECT)" }) { Tier = ReferenceFieldTier.Core, Why = "Which tests apply." },
        new("heads", "Detector heads", "Detector", ReferenceFieldKind.Number) { Tier = ReferenceFieldTier.Core, Why = "Each head is tested." },
        new("headGeometry", "Head geometry", "Detector", ReferenceFieldKind.Choice, Choices: new[] { "Fixed 180°", "Variable 90–180°", "Fixed 90°", "Not applicable" }) { Tier = ReferenceFieldTier.Recommended, Why = "Multi-head registration and COR tests." },
        new("spect", "SPECT capable", "System", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Core, Why = "COR and SPECT phantom tests apply." },
        new("crystal", "Crystal", "Detector", ReferenceFieldKind.Choice, Choices: new[] { "NaI(Tl)", "CZT", "CsI(Tl)" }) { Tier = ReferenceFieldTier.Core, Why = "Energy resolution expectation." },
        new("crystalThickness", "Crystal thickness", "Detector", ReferenceFieldKind.List, Unit: "mm", Hint: "offered thicknesses, e.g. 9.5; 15.9") { Tier = ReferenceFieldTier.Recommended, Why = "High-energy sensitivity.", NumericItems = true },
        new("fov", "Useful field of view", "Detector", ReferenceFieldKind.Text, Unit: "cm", Hint: "e.g. 54 × 40") { Tier = ReferenceFieldTier.Core, Why = "Flood and bar phantom sizing." },
        new("energyRange", "Energy range", "Detector", ReferenceFieldKind.Text, Unit: "keV") { Tier = ReferenceFieldTier.Recommended, Why = "Which isotopes can be tested." },
        new("intrinsicResolution", "Intrinsic resolution (NU 1)", "Performance spec", ReferenceFieldKind.Number, Unit: "mm", Hint: "FWHM, UFOV; say if only a system value is given (CZT, ring, cardiac)") { Tier = ReferenceFieldTier.Core, Why = "Acceptance comparison." },
        new("uniformityUfov", "Integral uniformity, UFOV (NU 1)", "Performance spec", ReferenceFieldKind.Number, Unit: "%", Hint: "intrinsic; say if system") { Tier = ReferenceFieldTier.Core, Why = "Acceptance comparison." },
        new("uniformityCfov", "Integral uniformity, CFOV (NU 1)", "Performance spec", ReferenceFieldKind.Number, Unit: "%") { Tier = ReferenceFieldTier.Optional, Why = "Acceptance comparison." },
        new("diffUniformity", "Differential uniformity, UFOV (NU 1)", "Performance spec", ReferenceFieldKind.Number, Unit: "%") { Tier = ReferenceFieldTier.Optional, Why = "Acceptance comparison." },
        new("energyResolution", "Energy resolution (NU 1)", "Performance spec", ReferenceFieldKind.Number, Unit: "%", Hint: "at 140 keV") { Tier = ReferenceFieldTier.Core, Why = "Acceptance comparison." },
        new("countRate", "Count rate at 20 % loss", "Performance spec", ReferenceFieldKind.Number, Unit: "kcps") { Tier = ReferenceFieldTier.Optional, Why = "Acceptance comparison." },
        new("nemaEdition", "NEMA NU 1 edition", "Performance spec", ReferenceFieldKind.Text, Hint: "e.g. NU 1-2018; isotope and window") { Tier = ReferenceFieldTier.Recommended, Why = "Specs compare only under the same method." },
        new("collimators", "Collimators", "Imaging", ReferenceFieldKind.Link, Hint: "pick from the NM collimator catalogue") { Tier = ReferenceFieldTier.Core, Why = "Per-collimator sensitivity and resolution tests.", LinkTarget = ReferenceLinkTarget.Collimator, LinkMany = true },
        new("builtInSources", "Built-in sealed sources", "QC", ReferenceFieldKind.List, Hint: "e.g. Gd-153 line sources; none") { Tier = ReferenceFieldTier.Recommended, Why = "Source inventory and leak tests. Isotope and type only; activity, serial and leak tests on the unit." },
        new("ctOption", "CT option", "System", ReferenceFieldKind.Choice, Choices: new[] { "None", "Low-dose CT", "Diagnostic CT" }) { Tier = ReferenceFieldTier.Core, Why = "Which CT tests apply; low-dose and diagnostic CT have different test burdens." },
        new("hybridModel", "Hybrid CT reference model", "System", ReferenceFieldKind.Link, Hint: "pick the CT reference model") { Tier = ReferenceFieldTier.Recommended, Why = "CT tests and limits come from that page.", LinkTarget = ReferenceLinkTarget.Hybrid },
    };

    private static readonly ReferenceField[] CollimatorFields =
    {
        new("energyRating", "Energy rating", "Design", ReferenceFieldKind.Choice, Choices: new[] { "Low", "Medium", "High", "Ultra-high" }) { Tier = ReferenceFieldTier.Core, Why = "Which isotopes it is tested with." },
        new("holeGeometry", "Hole geometry", "Design", ReferenceFieldKind.Choice, Choices: new[] { "Parallel", "Fan beam", "Cone beam", "Pinhole", "Slant", "Multi-pinhole" }) { Tier = ReferenceFieldTier.Core, Why = "Test method." },
        new("sensitivity", "System sensitivity (NU 1)", "Performance spec", ReferenceFieldKind.Number, Unit: "cps/MBq", Hint: "isotope stated") { Tier = ReferenceFieldTier.Core, Why = "Annual sensitivity test is judged against it." },
        new("systemResolution", "System resolution at 10 cm (NU 1)", "Performance spec", ReferenceFieldKind.Number, Unit: "mm", Hint: "FWHM") { Tier = ReferenceFieldTier.Recommended, Why = "Acceptance comparison." },
    };

    private static readonly ReferenceField[] PetFields =
    {
        new("hybrid", "Hybrid", "System", ReferenceFieldKind.Choice, Choices: new[] { "PET/CT", "PET/MR", "PET only" }) { Tier = ReferenceFieldTier.Core, Why = "CT or MR tests apply too." },
        new("hybridModel", "Hybrid CT / MR reference model", "System", ReferenceFieldKind.Link, Hint: "pick the CT or MR reference model") { Tier = ReferenceFieldTier.Recommended, Why = "CT/MR tests come from that page.", LinkTarget = ReferenceLinkTarget.Hybrid },
        new("scintillator", "Scintillator", "Detector", ReferenceFieldKind.Choice, Choices: new[] { "LSO", "LYSO", "BGO", "GSO", "LBS" }) { Tier = ReferenceFieldTier.Recommended, Why = "Intrinsic Lu-176 background." },
        new("photodetector", "Photodetector", "Detector", ReferenceFieldKind.Choice, Choices: new[] { "PMT", "APD", "SiPM (digital)" }) { Tier = ReferenceFieldTier.Optional, Why = "Performance expectations." },
        new("axialFov", "Axial field of view", "Detector", ReferenceFieldKind.Number, Unit: "cm") { Tier = ReferenceFieldTier.Core, Why = "Phantom positioning." },
        new("transaxialFov", "Transaxial field of view", "Detector", ReferenceFieldKind.Number, Unit: "cm") { Tier = ReferenceFieldTier.Optional, Why = "NU 2 phantom placement." },
        new("bore", "Bore diameter", "Detector", ReferenceFieldKind.Number, Unit: "cm") { Tier = ReferenceFieldTier.Recommended, Why = "Phantom fit." },
        new("tof", "Time of flight", "Detector", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Recommended, Why = "TOF QC." },
        new("tofResolution", "TOF timing resolution", "Performance spec", ReferenceFieldKind.Number, Unit: "ps") { Tier = ReferenceFieldTier.Recommended, Why = "Acceptance." },
        new("spatialResolution", "Transverse resolution at 1 cm (NU 2)", "Performance spec", ReferenceFieldKind.Number, Unit: "mm", Hint: "FWHM") { Tier = ReferenceFieldTier.Core, Why = "Acceptance." },
        new("axialResolution", "Axial resolution at 1 cm (NU 2)", "Performance spec", ReferenceFieldKind.Number, Unit: "mm", Hint: "FWHM") { Tier = ReferenceFieldTier.Recommended, Why = "Acceptance." },
        new("resolution10", "Transverse resolution at 10 cm (NU 2)", "Performance spec", ReferenceFieldKind.Number, Unit: "mm", Hint: "FWHM") { Tier = ReferenceFieldTier.Optional, Why = "Acceptance." },
        new("petSensitivity", "Sensitivity (NU 2)", "Performance spec", ReferenceFieldKind.Number, Unit: "cps/kBq") { Tier = ReferenceFieldTier.Core, Why = "Acceptance." },
        new("peakNecr", "Peak NECR (NU 2)", "Performance spec", ReferenceFieldKind.Number, Unit: "kcps") { Tier = ReferenceFieldTier.Recommended, Why = "Acceptance." },
        new("necrConcentration", "Activity concentration at peak NECR", "Performance spec", ReferenceFieldKind.Number, Unit: "kBq/mL") { Tier = ReferenceFieldTier.Optional, Why = "NECR is meaningless without it." },
        new("scatterFraction", "Scatter fraction (NU 2)", "Performance spec", ReferenceFieldKind.Number, Unit: "%", Hint: "state the energy window") { Tier = ReferenceFieldTier.Recommended, Why = "Acceptance." },
        new("nemaEdition", "NEMA NU 2 edition", "Performance spec", ReferenceFieldKind.Text, Hint: "e.g. NU 2-2018; energy window") { Tier = ReferenceFieldTier.Recommended, Why = "Specs compare only under the same method." },
        new("qcSource", "QC sources", "QC", ReferenceFieldKind.List, Choices: new[] { "Ge-68 cylinder", "Ge-68 rods", "Na-22", "Cs-137 point", "Intrinsic Lu-176" }) { Tier = ReferenceFieldTier.Recommended, Why = "Source inventory and licensing. Activity, serial and leak tests are on the unit." },
    };

    private static readonly ReferenceField[] DentalFields =
    {
        new("receptorType", "Image receptor type", "Detector", ReferenceFieldKind.Choice, Choices: new[] { "Film", "PSP plate", "Digital sensor", "Flat panel" }) { Tier = ReferenceFieldTier.Core, Why = "Which image-quality and exposure tests apply." },
        new("handheld", "Handheld unit", "System", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Core, Why = "Handheld units have their own operator-protection and backscatter checks.", AppliesTo = new[] { Modalities.DentalIntraoral } },
        new("mounting", "Mounting", "System", ReferenceFieldKind.Choice, Choices: new[] { "Wall arm", "Ceiling", "Mobile stand", "Handheld", "Floor" }) { Tier = ReferenceFieldTier.Recommended, Why = "Test geometry; shielding layout." },
        new("generatorType", "Generator type", "Generator", ReferenceFieldKind.Choice, Choices: new[] { "High frequency", "Constant potential", "Self-rectified", "Other" }) { Tier = ReferenceFieldTier.Recommended, Why = "Waveform decides kV and timer test method." },
        new("kvpMode", "kVp setting", "Generator", ReferenceFieldKind.Choice, Choices: new[] { "Fixed", "Selectable" }) { Tier = ReferenceFieldTier.Core, Why = "kVp accuracy is tested at one point when fixed, several when selectable." },
        new("maMode", "mA setting", "Generator", ReferenceFieldKind.Choice, Choices: new[] { "Fixed", "Selectable" }) { Tier = ReferenceFieldTier.Core, Why = "Output linearity applies only when mA or mAs can be changed." },
        new("minKvp", "Min tube potential", "Generator", ReferenceFieldKind.Number, Unit: "kV") { Tier = ReferenceFieldTier.Core, Why = "kV accuracy test range." },
        new("maxKvp", "Max tube potential", "Generator", ReferenceFieldKind.Number, Unit: "kV") { Tier = ReferenceFieldTier.Core, Why = "kV accuracy test range; shielding." },
        new("maxMa", "Max tube current", "Generator", ReferenceFieldKind.Number, Unit: "mA") { Tier = ReferenceFieldTier.Core, Why = "Output linearity test range." },
        new("selectableTimer", "Selectable exposure time", "Generator", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Core, Why = "Timer accuracy applies only when the exposure time can be set." },
        new("selectableMas", "Selectable mAs", "Generator", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Core, Why = "Exposure linearity applies only when the mAs can be stepped (by mA or by exposure time)." },
        new("minExposureTime", "Shortest exposure time", "Generator", ReferenceFieldKind.Number, Unit: "ms") { Tier = ReferenceFieldTier.Recommended, Why = "Timer accuracy test range." },
        new("focalSpot", "Nominal focal spot", "X-ray tube", ReferenceFieldKind.Number, Unit: "mm") { Tier = ReferenceFieldTier.Recommended, Why = "Focal spot size limit (21 CFR 1020.31 / manufacturer)." },
        new("totalFiltration", "Total permanent filtration", "X-ray tube", ReferenceFieldKind.Number, Unit: "mm Al eq") { Tier = ReferenceFieldTier.Recommended, Why = "HVL interpretation and minimum-HVL check." },
        new("collimation", "Collimation", "Collimator", ReferenceFieldKind.Choice, Choices: new[] { "Round cone", "Rectangular", "Round and rectangular" }) { Tier = ReferenceFieldTier.Core, Why = "Field size test and limits depend on the collimator type.", AppliesTo = new[] { Modalities.DentalIntraoral } },
        new("sslRange", "Source-to-skin distance", "Geometry", ReferenceFieldKind.Number, Unit: "cm", Hint: "cone length; at least 18 cm at 50 kV or above, 10 cm below") { Tier = ReferenceFieldTier.Recommended, Why = "Minimum source-to-skin distance (21 CFR 1020.31(e)).", AppliesTo = new[] { Modalities.DentalIntraoral } },
        new("cephalometric", "Cephalometric option", "Applications", ReferenceFieldKind.YesNo) { Tier = ReferenceFieldTier.Recommended, Why = "Cephalometric arm adds its own geometry and exposure checks.", AppliesTo = new[] { Modalities.DentalPanoramic, Modalities.DentalCBCT } },
        new("panoModes", "Panoramic programs", "Applications", ReferenceFieldKind.List, Hint: "e.g. adult; child; sinus; TMJ; bitewing") { Tier = ReferenceFieldTier.Optional, Why = "Programs to check at the survey.", AppliesTo = new[] { Modalities.DentalPanoramic } },
        new("fovSizes", "Field of view sizes", "CBCT", ReferenceFieldKind.List, Unit: "cm", Hint: "diameter x height, e.g. 5 x 5; 8 x 8; 15 x 9") { Tier = ReferenceFieldTier.Core, Why = "Image quality and dose are tested per field of view.", AppliesTo = new[] { Modalities.DentalCBCT } },
        new("voxelSizes", "Voxel sizes", "CBCT", ReferenceFieldKind.List, Unit: "mm") { Tier = ReferenceFieldTier.Recommended, Why = "Spatial resolution test points.", AppliesTo = new[] { Modalities.DentalCBCT }, NumericItems = true },
        new("patientPosition", "Patient position", "CBCT", ReferenceFieldKind.Choice, Choices: new[] { "Standing", "Seated", "Standing or seated", "Supine" }) { Tier = ReferenceFieldTier.Optional, Why = "Phantom set-up.", AppliesTo = new[] { Modalities.DentalCBCT } },
        new("kapMeter", "KAP (DAP) meter", "Dose", ReferenceFieldKind.Choice, Choices: new[] { "Built-in chamber", "Calculated", "None" }) { Tier = ReferenceFieldTier.Recommended, Why = "KAP accuracy test applies; method differs for measured vs calculated KAP.", AppliesTo = new[] { Modalities.DentalPanoramic, Modalities.DentalCBCT } },
    };

    private static readonly ReferenceField[] BoneDensitometryFields =
    {
        new("scannerType", "Scanner type", "System", ReferenceFieldKind.Choice, Choices: new[] { "Pencil beam", "Narrow fan beam", "Wide fan beam", "Cone beam" }) { Tier = ReferenceFieldTier.Core, Why = "Scan geometry, dose and precision expectations." },
        new("technology", "Energy technology", "System", ReferenceFieldKind.Choice, Choices: new[] { "Dual-energy x-ray (DXA)", "Single-energy x-ray (SXA)" }) { Tier = ReferenceFieldTier.Recommended, Why = "Which phantom and calibration checks apply." },
        new("scanModes", "Scan modes", "System", ReferenceFieldKind.List, Choices: new[] { "Spine", "Femur", "Forearm", "Whole body", "Vertebral fracture assessment", "Lateral spine", "Body composition", "Pediatric" }) { Tier = ReferenceFieldTier.Core, Why = "Each installed mode is tested or has its precision recorded.", },
        new("generatorType", "Generator type", "Generator", ReferenceFieldKind.Choice, Choices: new[] { "Constant potential", "kV switching", "K-edge filter", "Other" }) { Tier = ReferenceFieldTier.Optional, Why = "How the two energies are produced." },
        new("maxKvp", "Max tube potential", "Generator", ReferenceFieldKind.Number, Unit: "kV") { Tier = ReferenceFieldTier.Recommended, Why = "Shielding and kV check." },
        new("maxMa", "Max tube current", "Generator", ReferenceFieldKind.Number, Unit: "mA") { Tier = ReferenceFieldTier.Recommended, Why = "Output check." },
        new("detectorType", "Detector type", "Detector", ReferenceFieldKind.Choice, Choices: new[] { "Single detector", "Detector array", "Flat panel", "Other" }) { Tier = ReferenceFieldTier.Optional, Why = "Uniformity and calibration checks." },
        new("qcPhantom", "Daily QC phantom", "QC", ReferenceFieldKind.Text, Hint: "e.g. spine phantom, calibration block") { Tier = ReferenceFieldTier.Recommended, Why = "Phantom values and limits the survey compares against." },
        new("referenceDatabase", "Reference database", "Software", ReferenceFieldKind.Text, Hint: "e.g. NHANES III; manufacturer") { Tier = ReferenceFieldTier.Optional, Why = "T-score and Z-score source." },
        new("tableLoad", "Maximum patient weight", "Geometry", ReferenceFieldKind.Number, Unit: "kg") { Tier = ReferenceFieldTier.Optional, Why = "Table limits." },
    };

    private const string DocumentsSection = "Documents";

    // Composed after the arrays above: static fields initialise in text order within this file.
    private static readonly IReadOnlyList<ReferenceField> XRayList = Compose(XRayFields);
    private static readonly IReadOnlyList<ReferenceField> FluoroscopyList = Compose(FluoroscopyFields);
    private static readonly IReadOnlyList<ReferenceField> CtList = Compose(CtFields);
    private static readonly IReadOnlyList<ReferenceField> MriList = Compose(MriFields);
    private static readonly IReadOnlyList<ReferenceField> UltrasoundList = Compose(UltrasoundFields);
    private static readonly IReadOnlyList<ReferenceField> MammographyList = Compose(MammographyFields);
    // A display makes no images, so no DICOM identity; Other names and Specification source apply to every list.
    private static readonly IReadOnlyList<ReferenceField> MammographyMonitorList = Compose(MammographyMonitorFields, dicomIdentity: false);
    private static readonly IReadOnlyList<ReferenceField> GammaCameraList = Compose(GammaCameraFields);
    private static readonly IReadOnlyList<ReferenceField> PetList = Compose(PetFields);
    private static readonly IReadOnlyList<ReferenceField> DentalList = Compose(DentalFields);
    private static readonly IReadOnlyList<ReferenceField> BoneDensitometryList = Compose(BoneDensitometryFields);

    /// <summary>The fields of a component catalogue entry (X-ray detector, transducer or collimator).</summary>
    public static IReadOnlyList<ReferenceField> ComponentFieldsFor(ReferenceLinkTarget kind) => kind switch
    {
        ReferenceLinkTarget.XrayDetector => XrayDetectorFields,
        ReferenceLinkTarget.Transducer => TransducerFields,
        ReferenceLinkTarget.Collimator => CollimatorFields,
        _ => Array.Empty<ReferenceField>()
    };
}
