// Builds the MRI suite from the practice's MRI templates: "MRI Template Siemens V4 Jun 2026", "MRI Template GE V3 Jun 2026"
// and "MRI Template Siemens 0.55T V1 Jun 2026" (ACR MRI Accreditation Program tests). Run: node build-suites.mjs
// Writes mri.olympus-suite.json next to this file: one suite, a GE layer and a Siemens 0.55T layer.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reading, calc, choice, fixed, writeSuite } from "../common/suite-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const B0 = "{unit.fieldStrength}";
const text = (id, label, defaults) => ({ id, label, kind: "text", ...(defaults && { defaults }) });
const open = (start, maxRows) => ({ mode: "open", start, maxRows });
const PF = ["Pass", "Fail"];
const PFN = ["Pass", "Fail", "N/A"];
const comments = (id = "comments") => ({ id, label: "Comments", rowLabel: "", rows: fixed(["Comments"]), columns: [text("text", "Comments")] });
const passFail = (cond) => `cases("Pass" "if" ${cond}, "Fail" "otherwise")`;

// ---- pages ---------------------------------------------------------------------------------------------------------
const pages = [];

pages.push({ id: "protocols", name: "Review of MRI Protocols", tables: [
  { id: "review", label: "Protocols", rowLabel: "Protocol Name", rows: fixed(["Sagittal Localizer", "ACR Axial T1", "ACR Axial T2", "Site T1", "Site T2"]),
    columns: [text("sequence", "Pulse Sequence"), reading("tr", "TR", "ms"), text("te", "TE"), reading("fov", "FOV", "cm"), reading("slices", "Number of Slices"),
      reading("thickness", "Slice Thickness", "mm"), reading("gap", "Slice Gap", "mm"), reading("nex", "NEX"), text("matrix", "Matrix"), text("bandwidth", "Receive Bandwidth"),
      text("scanTime", "Scan Time")] },
  comments(),
] });

pages.push({ id: "setup", name: "Setup, Frequency and Gain", tables: [
  { id: "position", label: "Setup and table position accuracy", rowLabel: "Check", rows: fixed(["Laser and table positioning systems are accurate within ± 5 mm"]),
    columns: [reading("offset", "Measured Offset", "mm"), choice("result", "Pass / Fail", PF)] },
  { id: "drift", label: "Center frequency and transmitter gain", rowLabel: "Parameter", rows: fixed(["Transmit Gain or Attenuation (%)", "Center Frequency (Hz)"]),
    columns: [reading("weekly", "Weekly QC"), reading("physics", "Physics Evaluation"),
      calc("change", "Change", 'cases(abs({physics} - {weekly}) / {physics} times 100 "if" {row.n} = 1, abs({physics} - {weekly}) "otherwise")', null, 2),
      calc("limit", "Limit", 'cases({const.tgLimit} "if" {row.n} = 1, {const.cfHzPerTesla} times {unit.fieldStrength} "otherwise")', null, 1),
      calc("result", "Pass / Fail", passFail("{change} <= {limit}"), null, 0)] },
] });

pages.push({ id: "geometry", name: "Geometric Accuracy", tables: [
  { id: "measurements", label: "Geometric accuracy measurements", rowLabel: "Measurement",
    rows: fixed(["Sag. Localizer - Vertical", "Slice 1 - Vertical", "Slice 1 - Horizontal", "Slice 5 - Vertical", "Slice 5 - Horizontal", "Slice 5 - UL to LR", "Slice 5 - UR to LL"]),
    columns: [reading("measured", "Measured", "mm"),
      calc("expected", "Actual", 'cases({const.sagLength} "if" {row.n} = 1, {const.phantomDiameter} "otherwise")', "mm", 0),
      calc("error", "Error", "{measured} - {expected}", "mm", 2),
      calc("limit", "Limit", "{const.geometryTolerance}", "mm", 1),
      calc("result", "Pass / Fail", passFail("abs({error}) <= {const.geometryTolerance}"), null, 0)] },
] });

pages.push({ id: "resolution", name: "High Contrast Spatial Resolution", tables: [
  { id: "holes", label: "High contrast spatial resolution", rowLabel: "Protocol", rows: fixed(["ACR T1", "ACR T1", "ACR T2", "ACR T2"]),
    columns: [text("array", "Hole Array", ["Upper Left", "Lower Right", "Upper Left", "Lower Right"]),
      text("direction", "Direction", ["Horizontal", "Vertical", "Horizontal", "Vertical"]),
      reading("resolution", "Resolution", "mm"),
      calc("limit", "Limit", "{const.resolutionLimit}", "mm", 1),
      calc("result", "Pass / Fail", passFail("{resolution} <= {const.resolutionLimit}"), null, 0)] },
] });

// ACR Large and Medium Phantom Test Guidance (10.19.2022) table 5: below 1.5 T both ACR series 7 spokes; 1.5 T to below 3 T 30 for T1 and 25 for T2; 3 T 37.
// The rows are ACR T1, ACR T2, Site T1, Site T2. (The Siemens V4 template uses 30 for T2; the GE V3 template and the practice's completed Sola 2025 report use 25.)
const crit = 'cases(7 "if" {unit.fieldStrength} < 1.5, 37 "if" {unit.fieldStrength} >= 3, 25 "if" ({row.n} = 2 or {row.n} = 4), 30 "otherwise")';
pages.push({ id: "lowContrast", name: "Low Contrast Detectability", tables: [
  { id: "spokes", label: "Low contrast detectability", rowLabel: "Protocol", rows: fixed(["ACR T1", "ACR T2", "Site T1", "Site T2"]),
    columns: [calc("field", "Field", B0, "T", 2), reading("s8", "Slice 8"), reading("s9", "Slice 9"), reading("s10", "Slice 10"), reading("s11", "Slice 11"),
      calc("total", "Total", "{s8} + {s9} + {s10} + {s11}", null, 0),
      calc("criteria", "Pass Criteria", crit, null, 0),
      calc("result", "Pass / Fail", passFail("{total} >= {criteria}"), null, 0)] },
] });

pages.push({ id: "artifacts", name: "Artifact Evaluation", tables: [
  { id: "checks", label: "Artifacts", rowLabel: "Artifacts",
    rows: fixed(["The phantom appears circular, not elliptical or otherwise distorted.", "There are no streaks or artifactual bright or dark spots in the images.", "There are no unusual or new features in the image."]),
    columns: [choice("result", "Pass / Fail", PF)] },
] });

const visualRows = [
  ["Patient Transport and Gantry", "Table position and other displays"], ["Patient Transport and Gantry", "Alignment lights"],
  ["Patient Transport and Gantry", "Horizontal smoothness of motion and stability"], ["Patient Transport and Gantry", "Vertical motion smoothness and stability"],
  ["Filming Viewing", "Laser camera"], ["Filming Viewing", "Light boxes"],
  ["RF Integrity and Control Room", "RF door contacts"], ["RF Integrity and Control Room", "RF window-screen integrity"],
  ["RF Integrity and Control Room", "Operator console switches/lights/meters"], ["RF Integrity and Control Room", "Patient monitor (if present)"],
  ["RF Integrity and Control Room", "Patient intercom"], ["RF Integrity and Control Room", "Room temperature/room humidity"],
  ["Facility Safety", "Emergency cart"], ["Facility Safety", "Safety warning signage"], ["Facility Safety", "Door indicator switch (if installed)"], ["Facility Safety", "Cryogen level indicator"]];
pages.push({ id: "visual", name: "Visual Checklist", tables: [
  { id: "items", label: "Visual checklist", rowLabel: "Checklist Item", rows: fixed(visualRows.map((r) => r[1])),
    columns: [text("category", "Category", visualRows.map((r) => r[0])),
      choice("result", "Pass / Fail", PFN, visualRows.map((r) => (r[1] === "Laser camera" || r[1] === "Light boxes" ? "N/A" : null)))] },
] });

pages.push({ id: "homogeneity", name: "Magnetic Field Homogeneity (Spectral Peak)", test: "homogeneity", tables: [
  { id: "peak", label: "Spectral peak method", rowLabel: "Method", rows: fixed(["Spectral Peak Method"]),
    columns: [text("volume", "Volume of Interest", ["24 cm x 24 cm"]), reading("hz", "Inhomogeneity", "Hz"),
      calc("ppm", "Inhomogeneity", "{hz} / ({const.hzPerTesla} times {unit.fieldStrength})", "ppm", 3),
      calc("spec", "Specification", "{const.homogeneityLimit}", "ppm", 1),
      calc("result", "Pass / Fail", passFail("{ppm} <= {spec}"), null, 0)] },
] });
pages.push({ id: "phantomShim", name: "Magnetic Field Homogeneity (Phantom Shim Check)", test: "phantomShim", tables: [
  { id: "terms", label: "Phantom shim check", rowLabel: "Method", rows: fixed(["Phantom Shim Check", "A10 (Z Gradient)", "A11 (X Gradient)", "B11 (Y Gradient)"]),
    columns: [text("volume", "Volume of Interest", ["24 cm x 24 cm", "", "", ""]), reading("value", "Result", "ppm"),
      calc("minimum", "Minimum", 'cases(0 "if" {row.n} = 1, 0 - {const.shimTermLimit} "otherwise")', "ppm", 1),
      calc("maximum", "Maximum", 'cases({const.homogeneityLimit} "if" {row.n} = 1, {const.shimTermLimit} "otherwise")', "ppm", 1),
      calc("excess", "Excess", "max({value} - {maximum}, {minimum} - {value})", "ppm", 3),
      calc("result", "Pass / Fail", passFail("{excess} <= 0"), null, 0)] },
] });
pages.push({ id: "lvShim", name: "Magnetic Field Homogeneity (LV Shim)", test: "lvShim", tables: [
  { id: "volumes", label: "LV shim test", rowLabel: "Volume of Interest", rows: fixed(["45 cm x 45 cm", "42 cm x 40 cm", "30 cm x 30 cm", "20 cm x 20 cm"]),
    columns: [reading("ppm", "Inhomogeneity", "ppm"),
      calc("hz", "Inhomogeneity", "{ppm} times {const.hzPerTesla} times {unit.fieldStrength}", "Hz", 1),
      calc("spec", "Specification", 'cases(3 "if" {row.n} <= 2, 0.5 "if" {row.n} = 3, 0.1 "otherwise")', "ppm", 1),
      calc("excess", "Excess", "{ppm} - {spec}", "ppm", 3),
      calc("result", "Pass / Fail", passFail("{ppm} <= {spec}"), null, 0)] },
] });

pages.push({ id: "slicePosition", name: "Slice Position Accuracy", tables: [
  { id: "bars", label: "Slice position accuracy", rowLabel: "Protocol", rows: fixed(["ACR T1", "ACR T1", "ACR T2", "ACR T2"]),
    columns: [text("slice", "Slice Position", ["1", "11", "1", "11"]), choice("longer", "Longer Bar", ["Left", "Right"], ["Right", "Left", "Right", "Left"]),
      reading("diff", "Length Difference", "mm"),
      calc("limit", "Limit", "{const.slicePositionLimit}", "mm", 1),
      // The bar length difference is twice the slice displacement (ACR); the ACR criterion is on the difference itself.
      calc("error", "Position Error", 'cases(-1 "if" {longer} = "Left", 1 "otherwise") times {diff} / 2', "mm", 2),
      calc("result", "Pass / Fail", passFail("abs({diff}) <= {const.slicePositionLimit}"), null, 0)] },
] });

pages.push({ id: "sliceThickness", name: "Slice Thickness Accuracy", tables: [
  { id: "protocols", label: "Slice thickness accuracy", rowLabel: "Protocol", rows: fixed(["ACR T1", "ACR T2"]),
    columns: [reading("top", "Top Mean"), reading("bottom", "Bottom Mean"),
      calc("window", "Window Level", "({top} + {bottom}) / 4", null, 1),
      reading("topLength", "Top Length", "mm"), reading("bottomLength", "Bottom Length", "mm"),
      calc("thickness", "Slice Thickness", "0.2 times ({topLength} times {bottomLength}) / ({topLength} + {bottomLength})", "mm", 2),
      calc("limit", "Criteria", "{const.thicknessTolerance}", "mm", 1),
      calc("result", "Pass / Fail", passFail("abs({thickness} - {const.nominalThickness}) <= {const.thicknessTolerance}"), null, 0)] },
] });

const techRows = ["Setup & Table Position Accuracy", "Center Frequency (Hz)", "Transmitter Gain (db)", "H/F Sagittal Localizer Length (mm)", "Vertical Geometric Accuracy (mm)",
  "Horizontal Geometric Accuracy (mm)", "Spatial Resolution Upper Left (mm)", "Spatial Resolution Lower Right (mm)", "Low Contrast Detectability (Slice 8)", "Artifact Evaluation"];
pages.push({ id: "technologist", name: "Technologist QC Evaluation", tables: [
  { id: "qc", label: "Technologist QC evaluation", rowLabel: "Test", rows: fixed(techRows),
    columns: [text("value", "Result"),
      text("limit", "Action Limit", ["± 5mm", "± 2 ppm", "± 10% from Baseline", "148 ± 2 mm", "190 ± 2 mm", "190 ± 2 mm", "≤ 1.0 mm", "≤ 1.0 mm", "≥ 6 (1.5 T) / 8", "Yes / No"]),
      choice("result", "Pass / Fail", PFN)] },
  { id: "review", label: "Review", rowLabel: "", rows: fixed(["Technologist QC"]),
    columns: [text("dates", "Review Dates"), text("missing", "Missing QC?", ["None"])] },
  comments(),
] });

pages.push({ id: "monitor", name: "Soft Copy (Monitor)", cells: [
    calc("lmax", "Max. Luminance", "max({data.monitor.luminance.lum})", "Cd/m2", 1), calc("lmin", "Min. Luminance", "min({data.monitor.luminance.lum})", "Cd/m2", 3),
    calc("luminanceResult", "Within Limit (1 = yes)", passFail("{data.monitor.lmax} >= {const.lmaxMinimum} and {data.monitor.lmin} <= {const.lminMaximum}"), null, 0),
    calc("umax", "Lmax", "max({data.monitor.uniformity.lum})", "Cd/m2", 1), calc("umin", "Lmin", "min({data.monitor.uniformity.lum})", "Cd/m2", 1),
    calc("deviation", "% Deviation", "2 times ({data.monitor.umax} - {data.monitor.umin}) / ({data.monitor.umax} + {data.monitor.umin}) times 100", "%", 2),
    calc("uniformityResult", "Within Limit (1 = yes)", passFail("{data.monitor.deviation} <= {const.uniformityLimit}"), null, 0)],
  tables: [
  { id: "luminance", label: "SMPTE luminance response", rowLabel: "SMPTE Step", rows: fixed(["0", "10", "20", "30", "40", "50", "60", "70", "80", "90", "100"]),
    columns: [calc("step", "SMPTE Step", "({row.n} - 1) times 10", "%", 0), reading("lum", "Measured Luminance", "Cd/m2")] },
  { id: "visual", label: "Visual assessment", rowLabel: "Visual Assessment",
    rows: fixed(["95% Patch Visible", "5% Patch Visible", "Distortion Acceptable", "Tearing or Blurring", "Focus Acceptable"]),
    columns: [choice("result", "Pass / Fail", PF)] },
  { id: "uniformity", label: "Luminance uniformity", rowLabel: "Pattern", rows: fixed(["Upper Left", "Upper Right", "Lower Left", "Lower Right", "Center"]),
    columns: [reading("lum", "Measured Luminance", "Cd/m2")] },
  comments(),
] });

// Siemens "Acceptance Checks" sheet: the scanner's System Status overview and the Siemens quality assurance checks (engineer-run checks are starred).
const sysRows = ["Startup: Status", "Environment: Helium Level", "Environment: Helium Trend", "Environment: Cooling", "Periphery: Control System", "Periphery: Cooling System",
  "Periphery: Magnet", "Periphery: Patient Table", "Periphery: Gradient System", "Periphery: Receive System", "Periphery: Transmit System", "Periphery: Miscellaneous", "Host Information: Disk Space"];
const qaRows = [["Feedback Loop Calibration Check", ""], ["RX Gain Calibration Check", ""], ["BC Tuning Check*", "Checks central resonance frequencies of the Body Coil resonator systems and their coupling"],
  ["Cable Length Check", ""], ["Gradient Regulator Check", ""], ["Phantom Shim Check", "Checks magnetic field homogeneity for spatial integrity"],
  ["BC Power Lossess Check*", "Checks Body Coil power loss & forward and reflected TX channel voltages"], ["Cross Term Compensation Check", ""],
  ["Eddy Current Compensation Check", "Checks eddy currents are compensated"], ["Gradient Delay Check", "Checks timing of gradient pulses"],
  ["Gradient Sensitivity Check", "Checks gradient strengths for spatial integrity"], ["Image Brightness Check", ""],
  ["Image Orientation Check", "Checks RF coils and gardients are properly oriented"], ["Gradient Risetime Check", ""], ["Spike Check", "Checks for spikes and RF interference"],
  ["RF Noise Check", ""], ["Dynamic Pulse Check", ""], ["Stability Check", "Checks magnetic field stability from external time-varying magnetic fields"],
  ["Synthesizer Check", "Checks frequency and phase quality for spatial integrity"]];
const OK = ["OK", "Not OK"];
const notOk = 'cases(1 "if" {state} = "Not OK", 0 "otherwise")';
pages.push({ id: "siemensChecks", name: "Siemens System Status and Quality Assurance Checks", tables: [
  { id: "status", label: "System status", rowLabel: "System Status", rows: fixed(sysRows), columns: [choice("state", "Result", OK), calc("bad", "Not OK", notOk, null, 0)] },
  { id: "qa", label: "Siemens quality assurance checks", rowLabel: "QA Check", rows: fixed(qaRows.map((r) => r[0])),
    columns: [text("description", "Description", qaRows.map((r) => r[1])), choice("state", "Result", OK), calc("bad", "Not OK", notOk, null, 0)] },
  comments(),
] });

// MR Safety Program Assessment (the templates' Safety Program sheet). The Excel defaults every item to Yes; here an unanswered item leaves the test Incomplete.
const policyRows = ["Designated MR medical director", "Site access restrictions (MR zones)", "Documented MR Safety education/training for all personnel",
  "Patient and non-MR personnel screening", "Pediatric patient", "Magnet quench", "Cryogen safety", "Acoustic noise", "Pregnant patients and staff",
  "Contrast agent safety", "Sedations", "Thermal burns", "Emergency code procedures", "Device and object screening",
  "Designation of MR safe/MR conditional status", "Reporting of MR safety incidents or adverse incidents", "Patient communication", "Infection control and medical waste"];
const complianceRows = ["Written policies are present and readily available to facility staff.", "Written policies are reviewed and updated on a regular basis.",
  "Facility has appropriate MR safety warning signage and methods of controlled access."];
const YNA = ["Yes", "No", "NA"];
pages.push({ id: "safety", name: "MR Safety Program Assessment", tables: [
  { id: "policies", label: "The site's written MRI safety policy addresses the following", rowLabel: "Policy", rows: fixed(policyRows),
    columns: [choice("result", "Yes / No / NA", YNA), text("comment", "Comments")] },
  { id: "compliance", label: "ACR criteria for compliance", rowLabel: "Criterion", rows: fixed(complianceRows),
    columns: [choice("result", "Yes / No / NA", YNA), text("comment", "Comments")] },
  comments(),
] });

// RF coils. Volume coils use the ACR method (four background ROIs); surface coils use signal over noise.
const lr = '({plane} = "Axial" and {freq} = "LR") or ({plane} = "Coronal" and {freq} = "LR") or ({plane} = "Sagittal" and {freq} = "AP")';
const planes = ["Axial", "Coronal", "Sagittal"], freqs = ["AP", "LR", "SI"];
const withDefaults = (cols) => cols;
pages.push({ id: "coils", name: "Radiofrequency Coil Checks", tables: [
  { id: "volume", label: "Volume coils (ACR method); rows 1 and 2 are the ACR T1 and ACR T2 head coil series", rows: open(2, 12),
    columns: [text("coil", "Coil"), choice("plane", "Image Plane", planes), choice("freq", "Frequency Direction", freqs),
      reading("sigMean", "Signal Mean"), reading("sigMax", "Signal Max"), reading("sigMin", "Signal Min"),
      reading("lMean", "Left Mean"), reading("lSd", "Left SD"), reading("rMean", "Right Mean"), reading("rSd", "Right SD"),
      reading("tMean", "Top Mean"), reading("tSd", "Top SD"), reading("bMean", "Bottom Mean"), reading("bSd", "Bottom SD"),
      reading("baseline", "Baseline SNR"),
      calc("snr", "SNR", `cases({sigMean} / sqrt(({lSd}^2 + {rSd}^2) / 2) "if" ${lr}, {sigMean} / sqrt(({tSd}^2 + {bSd}^2) / 2) "otherwise")`, null, 1),
      calc("change", "SNR Percent Change", 'cases(0 "if" {baseline} = 0, ({snr} - {baseline}) / {baseline} times 100 "otherwise")', "%", 1),
      calc("ghosting", "Percent Signal Ghosting", "abs(({lMean} + {rMean}) - ({tMean} + {bMean})) / (2 times {sigMean}) times 100", "%", 2),
      calc("piu", "Percent Image Uniformity", "(1 - ({sigMax} - {sigMin}) / ({sigMax} + {sigMin})) times 100", "%", 1),
      // The physicist's SNR judgement for the two ACR head coil rows (the Excel types Pass; there is no ACR limit on SNR itself).
      choice("snrResult", "SNR Pass / Fail", PF)] },
  { id: "surface", label: "Surface coils", rows: open(1, 20),
    columns: [...withDefaults([text("coil", "Coil"), text("description", "Coil Description"), text("selection", "Coil Selection"), text("protocol", "Imaging Protocol"),
        choice("plane", "Image Plane", planes), choice("freq", "Frequency Direction", freqs), reading("fov", "FOV", "cm"),
        text("phantom", "Phantom Description & Setup"), reading("txGain", "Transmit Gain")]),
      reading("signal", "Mean Signal"), reading("background", "Mean Background"), reading("noise", "Standard Deviation"),
      reading("baseline", "Baseline SNR"),
      calc("snr", "SNR", "{signal} / {noise}", null, 1),
      calc("change", "Percent Change", 'cases(0 "if" {baseline} = 0, ({snr} - {baseline}) / {baseline} times 100 "otherwise")', "%", 1),
      choice("check", "Pass / Fail", PF),
      calc("failed", "Failed", 'cases(1 "if" {check} = "Fail", 0 "otherwise")', null, 0)] },
  { id: "qa", label: "Vendor coil quality assurance checks", rows: open(1, 30),
    columns: [text("selection", "Coil Selection"), text("description", "Coil Description"), reading("channels", "Channels"), choice("type", "Coil Type", ["Surface", "Volume"]),
      choice("check", "Result", ["Pass", "Fail"]),
      calc("failed", "Failed", 'cases(1 "if" {check} = "Fail", 0 "otherwise")', null, 0)] },
  { id: "evaluated", label: "Coils evaluated", rowLabel: "Question", rows: fixed(["All clinically used coils evaluated?"]),
    columns: [choice("result", "Yes / No", ["Yes", "No"])] },
  comments("volumeComments"),
  comments("surfaceComments"),
] });

// MR Simulation (B4.05): geometric distortion of a 3D grid phantom for radiotherapy planning (AAPM TG-284). Only for a unit used as an
// MR simulator: the test applies once the grid phantom is marked scanned. The rows are the three DSVs of the distortion map analysis
// (DSV 1–3 in its options), which Fill readings brings here with the vendor's distortion correction. The limits are the practice's
// editable constants.
const YN = ["Yes", "No"];
pages.push({ id: "mrSim", name: "MR Simulation (Geometric Distortion)", tables: [
  { id: "tested", label: "3D grid phantom scanned (units used as an MR simulator for radiotherapy)", rowLabel: "Check", rows: fixed(["3D grid phantom scanned"]),
    columns: [choice("performed", "Scanned", YN, ["No"])] },
  { id: "acquisition", label: "Phantom and acquisition", rowLabel: "Series", rows: fixed(["Distortion series"]),
    columns: [text("phantom", "Phantom"), text("sequence", "Sequence"), reading("spacing", "Grid Spacing", "mm"),
      choice("correction", "Vendor Distortion Correction", ["3D", "2D", "Off", "Unknown"])] },
  { id: "dsv", label: "Geometric distortion by sphere diameter (DSV) about the isocentre", rowLabel: "Sphere", rows: fixed(["DSV 1", "DSV 2", "DSV 3"]),
    columns: [reading("diameter", "Diameter", "mm"), reading("points", "Grid Points"), reading("maxMm", "Max Distortion", "mm"), reading("meanMm", "Mean Distortion", "mm"),
      calc("limit", "Limit", 'cases({const.mrSimInnerLimit} "if" {diameter} <= {const.mrSimInnerDsv}, {const.mrSimOuterLimit} "otherwise")', "mm", 1),
      calc("margin", "Within Limit By", "{limit} - {maxMm}", "mm", 2),
      calc("result", "Pass / Fail", passFail("{margin} >= 0"), null, 0)] },
  comments("mrSimComments"),
] });

// ---- tests ---------------------------------------------------------------------------------------------------------
const failCount = (path, n) => Array.from({ length: n }, (_, i) => `cases(1 "if" {data.${path}.${i + 1}} = "Fail", 0 "otherwise")`).join(" + ");
const worstAbs = (l) => `max(max(${l}), -min(${l}))`;
const test = (id, name, section, formula, o = {}) => {
  const t = { id, name, section, inputs: [] };
  if (o.kind) t.kind = o.kind;
  t.formula = formula;
  if (o.unit) t.resultUnit = o.unit;
  t.decimals = o.decimals ?? 2;
  const limits = {};
  if (o.min != null) limits.min = String(o.min);
  if (o.max != null) limits.max = String(o.max);
  if (Object.keys(limits).length) t.limits = limits;
  for (const k of ["applies", "when", "criteria", "reference"]) if (o[k]) t[k] = o[k];
  return t;
};
const ACR = "ACR MRI Quality Control Manual";
const ACR_LARGE = "ACR Large and Medium Phantom Test Guidance (2022)";
const D = "data.";
const tests = [
  test("setupAccuracy", "Setup and Table Position Accuracy", "Setup", failCount("setup.position.result", 1), { unit: "failed", decimals: 0, max: 0, criteria: "Laser and table positioning accurate within ± 5 mm", reference: ACR }),
  test("transmitGain", "Transmitter Gain or Attenuation", "Frequency and gain", "{data.setup.drift.change.1}", { unit: "%", max: "{data.setup.drift.limit.1}", criteria: "Change from weekly QC ≤ 10 %", reference: ACR }),
  test("centerFrequency", "Center Frequency", "Frequency and gain", "{data.setup.drift.change.2}", { unit: "Hz", max: "{data.setup.drift.limit.2}", criteria: "Change from weekly QC ≤ 2 ppm (128 Hz at 1.5 T, 256 Hz at 3 T)", reference: ACR }),
  test("geometric", "Geometric Accuracy Measurements", "Geometric accuracy", worstAbs("{data.geometry.measurements.error}"), { unit: "mm", max: "{const.geometryTolerance}", criteria: "Every measurement within ± 3 mm", reference: ACR }),
  test("resolution", "High Contrast Spatial Resolution", "Spatial resolution", "max({data.resolution.holes.resolution})", { unit: "mm", max: "{const.resolutionLimit}", criteria: "Resolution ≤ 1.0 mm in both directions", reference: ACR }),
  test("lcd", "Low Contrast Detectability", "Low contrast", "min({data.lowContrast.spokes.total.1} - {data.lowContrast.spokes.criteria.1}, {data.lowContrast.spokes.total.2} - {data.lowContrast.spokes.criteria.2})",
    { unit: "spokes over criterion", decimals: 0, min: 0, criteria: "ACR T1 and ACR T2 totals reach the criterion: 7 below 1.5 T; 1.5 T to below 3 T 30 (T1) and 25 (T2); 37 at 3 T", reference: ACR_LARGE }),
  test("lcdSite", "Low Contrast Detectability (Site Protocols)", "Low contrast", "min({data.lowContrast.spokes.total.3} - {data.lowContrast.spokes.criteria.3}, {data.lowContrast.spokes.total.4} - {data.lowContrast.spokes.criteria.4})",
    { kind: "informational", unit: "spokes over criterion", decimals: 0, criteria: "Recorded, not judged: site T1 and T2 against the same criterion as the ACR series" }),
  test("artifacts", "Artifact Evaluation", "Artifacts", failCount("artifacts.checks.result", 3), { unit: "failed", decimals: 0, max: 0, criteria: "No artifact finding", reference: ACR }),
  test("visualChecklist", "Visual Checklist", "Visual checklist", failCount("visual.items.result", 16), { unit: "failed", decimals: 0, max: 0, criteria: "Every item passes or is not applicable", reference: ACR }),
  test("homogeneity", "Magnetic Field Homogeneity", "Magnetic field homogeneity", "{data.homogeneity.peak.ppm.1}",
    { unit: "ppm", decimals: 3, max: "{const.homogeneityLimit}", when: '{unit.brand} != "GE" and not {unit.phantomShimCheck}', criteria: "Spectral peak method, 24 cm x 24 cm ≤ 3 ppm", reference: ACR }),
  test("phantomShim", "Magnetic Field Homogeneity (Phantom Shim Check)", "Magnetic field homogeneity", "max({data.phantomShim.terms.excess})",
    { unit: "ppm over limit", decimals: 3, max: 0, when: '{unit.brand} = "Siemens" and {unit.phantomShimCheck}', criteria: "24 cm x 24 cm ≤ 3 ppm; A10, A11 and B11 within ± 0.7", reference: ACR }),
  test("lvShim", "Magnetic Field Homogeneity (LV Shim)", "Magnetic field homogeneity", "max({data.lvShim.volumes.excess})",
    { unit: "ppm over limit", decimals: 3, max: 0, when: '{unit.brand} = "GE"', criteria: "45 x 45 and 42 x 40 cm ≤ 3 ppm, 30 x 30 cm ≤ 0.5 ppm, 20 x 20 cm ≤ 0.1 ppm", reference: "GE LV shim test" }),
  test("slicePosition", "Slice Position Accuracy", "Slice position and thickness", worstAbs("{data.slicePosition.bars.diff}"), { unit: "mm", max: "{const.slicePositionLimit}", criteria: "Absolute bar length difference ≤ 7 mm (ACR: 5 mm or less, but up to 7 mm is acceptable; twice the slice displacement)", reference: ACR_LARGE }),
  test("sliceThickness", "Slice Thickness Accuracy", "Slice position and thickness", "max(max({data.sliceThickness.protocols.thickness}) - {const.nominalThickness}, {const.nominalThickness} - min({data.sliceThickness.protocols.thickness}))",
    { unit: "mm", max: "{const.thicknessTolerance}", criteria: "Slice thickness within 0.7 mm of the prescribed 5.0 mm", reference: ACR }),
  test("techQc", "Technologist QC Evaluation", "Technologist QC", failCount("technologist.qc.result", 10), { unit: "failed", decimals: 0, max: 0, criteria: "Physicist's review of the technologist's weekly QC", reference: ACR }),
  test("coilsEvaluated", "All Clinically Used Coils Evaluated", "Radiofrequency coil checks", failCount("coils.evaluated.result", 1).replace('"Fail"', '"No"'), { unit: "answered No", decimals: 0, max: 0, criteria: "Every clinically used coil was tested" }),
  test("coilQa", "Vendor Coil Quality Assurance Checks", "Radiofrequency coil checks", "max({data.coils.qa.failed})", { unit: "failed", decimals: 0, max: 0, criteria: "Every coil passes the vendor's QA check" }),
  test("snr", "SNR", "Radiofrequency coil checks", "cases(1 \"if\" {data.coils.volume.snrResult.1} = \"Fail\", 0 \"otherwise\") + cases(1 \"if\" {data.coils.volume.snrResult.2} = \"Fail\", 0 \"otherwise\")",
    { unit: "failed", decimals: 0, max: 0, criteria: "The physicist's pass or fail for the ACR T1 and T2 head coil SNR against its baseline (the change from baseline is printed with the readings)", reference: ACR }),
  test("snrChange", "SNR Change from Baseline (All Volume Coils)", "Radiofrequency coil checks", worstAbs("{data.coils.volume.change}"), { kind: "informational", unit: "% change", decimals: 1, criteria: "Recorded, not judged: the largest SNR change from baseline of any volume coil" }),
  test("piu", "Percent Image Uniformity", "Radiofrequency coil checks", "min({data.coils.volume.piu.1}, {data.coils.volume.piu.2})",
    { unit: "%", decimals: 1, min: 'cases({const.piuLimit055} "if" {unit.fieldStrength} < 1, {const.piuLimit} "if" {unit.fieldStrength} < 3, {const.piuLimit3T} "otherwise")', criteria: "ACR head coil series (rows 1 and 2): PIU at least 85 % from 1 T to below 3 T, 80 % at 3 T and, as the practice's template has it, at 0.55 T; other volume coils are recorded only", reference: ACR_LARGE }),
  test("psg", "Percent Signal Ghosting", "Radiofrequency coil checks", "max({data.coils.volume.ghosting.1}, {data.coils.volume.ghosting.2})",
    { unit: "%", decimals: 2, max: "{const.ghostingLimit}", criteria: "ACR head coil series (rows 1 and 2): PSG at most 3.0 %; other volume coils are recorded only", reference: ACR_LARGE }),
  test("surfaceCoils", "Surface Coil SNR Checks", "Radiofrequency coil checks", "max({data.coils.surface.failed})", { unit: "failed", decimals: 0, max: 0, criteria: "The physicist's pass or fail for each surface coil's SNR against its baseline" }),
  test("monitorQc", "Soft Copy (Monitor) Quality Control", "Soft copy monitor",
    `cases(1 "if" {data.monitor.lmax} < {const.lmaxMinimum} or {data.monitor.lmin} > {const.lminMaximum}, 0 "otherwise") + cases(1 "if" {data.monitor.deviation} > {const.uniformityLimit}, 0 "otherwise") + ${failCount("monitor.visual.result", 5)}`,
    { unit: "failed", decimals: 0, max: 0, criteria: "Lmax ≥ 90 Cd/m2, Lmin ≤ 1.2 Cd/m2, uniformity ≤ 30 %, visual items pass", reference: "AAPM TG18" }),
  test("siemensChecks", "Siemens System Status and QA Checks", "Siemens system checks",
    "mean({data.siemensChecks.status.bad}) times count({data.siemensChecks.status.bad}) + mean({data.siemensChecks.qa.bad}) times count({data.siemensChecks.qa.bad})",
    { kind: "informational", unit: "checks Not OK", decimals: 0, when: '{unit.brand} = "Siemens"', criteria: "Recorded, not judged: the System Status overview and the Siemens QA checks (run only Checks, never anything that adjusts the system; starred checks are performed by the service engineer)" }),
  test("mrSimDistortion", "MR Simulation Geometric Distortion", "MR simulation", "min({data.mrSim.dsv.margin})",
    { unit: "mm within the limit", decimals: 2, min: 0, applies: '{data.mrSim.tested.performed.1} = "Yes"',
      criteria: "Max distortion of the 3D grid phantom within each DSV: at most 1 mm within 200 mm, 2 mm beyond (the practice's editable limits; set them from AAPM TG-284 and the planning system's needs)",
      reference: "AAPM TG-284 (Glide-Hurst et al., Med Phys 2021)" }),
  test("safetyProgram", "MRI Safety Program Assessment", "MRI Safety Program",
    `${Array.from({ length: 18 }, (_, i) => `cases(1 "if" {data.safety.policies.result.${i + 1}} = "No", 0 "otherwise")`).join(" + ")} + ${Array.from({ length: 3 }, (_, i) => `cases(0 "if" {data.safety.compliance.result.${i + 1}} = "Yes", 1 "otherwise")`).join(" + ")}`,
    { unit: "items failing", decimals: 0, max: 0, criteria: "The MRI Safety Program contains all of the applicable MRI Safety Policies to ensure the safe operation of the MRI Department: no policy answered No and all three ACR criteria for compliance Yes", reference: "ACR Manual on MR Safety (2020); ACR Guidance Document for MR Safe Practices (2013)" }),
];

// ---- walkthroughs --------------------------------------------------------------------------------------------------
const wt = {
  setupAccuracy: ["Check the laser and table positioning against the ACR phantom.", ["Centre the ACR phantom with the alignment lights and table position display.", "Scan a localizer and confirm the phantom sits where the table position says.", "Answer Pass when the setup is accurate within 5 mm."]],
  transmitGain: ["Compare the transmitter gain of the physics evaluation with the weekly QC.", ["Run the ACR T1 head scan and read the transmit gain (attenuation) from the scan parameters.", "Enter the technologist's weekly value and this evaluation's value.", "The change must stay within 10 %."]],
  centerFrequency: ["Compare the center frequency of the physics evaluation with the weekly QC.", ["Read the center frequency of the ACR scan.", "Enter the technologist's weekly value and this evaluation's value in Hz.", "ACR allows 2 ppm: 128 Hz at 1.5 T and 256 Hz at 3 T (85.33 Hz per tesla)."]],
  geometric: ["Measure the phantom's dimensions on the sagittal localizer and the ACR T1 slices 1 and 5.", ["Measure the 148 mm length on the sagittal localizer.", "On slice 1 measure the vertical and horizontal diameters; on slice 5 vertical, horizontal and both diagonals (actual 190 mm).", "Enter each measured length; every error must be within 3 mm."]],
  resolution: ["Read the smallest resolved hole array on the ACR T1 and T2 slice 1 images.", ["Window the slice 1 image and view the upper left (horizontal) and lower right (vertical) hole arrays.", "Enter the size of the smallest resolved holes (1.1, 1.0, 0.9 mm) for each protocol.", "Resolution must be 1.0 mm or better."]],
  lcd: ["Count the complete spokes seen on slices 8 to 11.", ["Window each of slices 8, 9, 10 and 11 for the ACR T1 and T2 scans and the site T1 and T2 scans.", "Count the complete spokes per slice (up to 10).", "The ACR totals must reach the criterion for the unit's field strength: 7 below 1.5 T; from 1.5 T to below 3 T 30 for T1 and 25 for T2; 37 at 3 T."]],
  lcdSite: ["Record the same spoke count for the site protocols.", ["Count the spokes on the site T1 and site T2 scans as for the ACR scans.", "The result is recorded against the same criterion; it does not decide the summary."]],
  artifacts: ["Review the uniformity images for artifacts.", ["Check the phantom appears circular, that there are no streaks or bright or dark spots, and nothing unusual or new.", "Answer Pass or Fail for each statement."]],
  visualChecklist: ["Walk through the system's mechanical, RF room and safety items.", ["Check each item in the list; mark Not applicable for items the site does not have (laser camera, light boxes).", "Fail any item that is missing, unstable or not working."]],
  homogeneity: ["Measure field homogeneity over a 24 cm volume with the spectral peak method.", ["Run the spectral peak (water peak width) measurement on the ACR phantom.", "Enter the full width in Hz; the suite divides by 42.576 MHz per tesla times the field strength to give ppm.", "The result must be 3 ppm or better."]],
  phantomShim: ["Read the Siemens Phantom Shim Check report.", ["Run the Phantom Shim Check from the service checks (never the tuning items).", "Enter the 24 cm x 24 cm inhomogeneity and the A10, A11 and B11 terms in ppm.", "The volume must be within 3 ppm and each term within ± 0.7."]],
  lvShim: ["Read the GE LV shim test.", ["Run the LV shim test and note the date.", "Enter the inhomogeneity in ppm for the four volumes.", "Compare with the specification of each volume (3, 3, 0.5 and 0.1 ppm)."]],
  slicePosition: ["Measure the slice position error from the bars on slices 1 and 11.", ["On slice 1 and slice 11 of the ACR T1 and T2 scans find the longer bar and measure the length difference.", "Choose which bar is longer and enter the bar length difference.", "The absolute bar length difference must be 7 mm or less (ACR: 5 mm or less, but up to 7 mm is acceptable; it is twice the slice displacement)."]],
  sliceThickness: ["Measure the slice thickness with the signal ramps of slice 1.", ["Measure the mean signal of the top and bottom ramps; the window level is a quarter of their sum.", "Set that window level and measure the top and bottom ramp lengths.", "Thickness is 0.2 times the product of the lengths over their sum; it must be within 0.7 mm of 5.0 mm."]],
  techQc: ["Review the technologist's weekly QC records.", ["Enter the result of each item from the weekly QC and the dates reviewed.", "Answer Pass or Fail for each item; use Not applicable when no QC was available."]],
  coilsEvaluated: ["Confirm every clinically used coil was evaluated.", ["Compare the coils in clinical use with the coil lists in this report.", "Answer No if any is missing."]],
  coilQa: ["Record the vendor's coil quality assurance results.", ["Run the coil checks the vendor provides (Siemens Customer QA, GE coil QA).", "Add a row per coil with its channels and result."]],
  snrChange: ["Record the SNR change of every volume coil from its baseline.", ["Use the SNR worked out for each volume coil row and its baseline.", "The largest change is shown for information; it does not decide the summary."]],
  siemensChecks: ["Record the Siemens system status and quality assurance check results.", ["On the scanner open the System Status overview and note each item that is not OK.", "Run the Siemens QA checks listed (only Checks, never anything that adjusts the system; the starred ones are for the service engineer) and record each result.", "Not OK results are printed for information; add a comment on any that need service."]],
  mrSimDistortion: ["Measure the geometric distortion of an MR simulator with a 3D grid phantom.", ["Centre the grid phantom at the isocentre with the lasers and scan it with the 3D sequence used for radiotherapy planning (note whether the vendor's distortion correction is 2D, 3D or off).", "Open the series in the DICOM viewer and run the 3D grid phantom (MR distortion map) analysis: set the phantom's grid spacing, extent and the three sphere diameters, then Fill readings brings each DSV's maximum and mean distortion here.", "Mark the phantom scanned; each DSV's maximum must be within its limit."]],
  safetyProgram: ["Review the site's written MRI safety policy and the ACR criteria for compliance.", ["Answer Yes, No or NA for each policy the written policy should address.", "Answer the three ACR criteria for compliance (policies available, reviewed regularly, signage and controlled access).", "The program passes when no policy is answered No and all three ACR criteria are Yes."]],
  snr: ["Judge the SNR of the ACR head coil against its baseline.", ["Scan the ACR phantom with the coil; measure the signal ROI (200 cm2) and the four background ROIs (1 cm2).", "SNR uses the standard deviation of the two background ROIs along the frequency-encoding direction (free of ghosting), and the physicist then answers Pass or Fail for the ACR T1 and T2 head coil rows against their baselines."]],
  piu: ["Measure percent image uniformity with the large ROI.", ["Use the maximum and minimum of a 1 cm2 ROI search over the 200 cm2 signal region.", "PIU = 1 − (max − min) / (max + min); the ACR head coil rows (T1 and T2) must reach 85 % (80 % at 3 T and at 0.55 T). Other volume coils are recorded only."]],
  psg: ["Measure percent signal ghosting from the background ROIs.", ["Place the four 1 cm2 background ROIs outside the phantom.", "PSG = |(left + right) − (top + bottom)| / (2 × signal mean); the ACR head coil rows must not exceed 3.0 %. Other volume coils are recorded only."]],
  surfaceCoils: ["Check each surface coil's SNR against its baseline.", ["Scan the coil's phantom with the ACR T1 TR = 200 ms protocol.", "Enter mean signal, background and standard deviation; SNR is signal over standard deviation.", "Choose Pass or Fail for each coil from its change against baseline."]],
  monitorQc: ["Check the soft copy monitor with the SMPTE pattern.", ["Measure the luminance of each SMPTE step (0 to 100) with the photometer.", "Check the 95 % and 5 % patches, distortion, tearing and focus.", "Measure the five luminance uniformity patterns."]],
};
for (const t of tests) { const [purpose, steps] = wt[t.id]; t.walkthrough = { purpose, steps }; }

const constants = [
  ["tgLimit", 10, "%", "Transmitter gain change limit"], ["cfHzPerTesla", 85.3333, "Hz/T", "2 ppm center frequency change per tesla"],
  ["hzPerTesla", 42.576, "MHz/T", "Proton gyromagnetic ratio"],
  ["sagLength", 148, "mm", "Phantom length on the sagittal localizer"], ["phantomDiameter", 190, "mm", "ACR phantom diameter"], ["geometryTolerance", 3, "mm", "Geometric accuracy limit"],
  ["resolutionLimit", 1.0, "mm", "High contrast resolution limit"], ["homogeneityLimit", 3, "ppm", "Homogeneity limit, 24 cm volume"], ["shimTermLimit", 0.7, "ppm", "Phantom shim gradient term limit"],
  ["slicePositionLimit", 7, "mm", "Slice position limit on the absolute bar length difference (twice the displacement): ACR 5 mm, up to 7 mm acceptable"], ["nominalThickness", 5, "mm", "Prescribed slice thickness"], ["thicknessTolerance", 0.7, "mm", "Slice thickness limit"],
  ["ghostingLimit", 3, "%", "Percent signal ghosting limit"], ["piuLimit", 85, "%", "Percent image uniformity limit below 3 T"], ["piuLimit3T", 80, "%", "Percent image uniformity limit at 3 T"], ["piuLimit055", 80, "%", "Percent image uniformity limit at 0.55 T (the practice's limit)"], ["lmaxMinimum", 90, "Cd/m2", "Minimum of the maximum luminance"], ["lminMaximum", 1.2, "Cd/m2", "Maximum of the minimum luminance"],
  ["uniformityLimit", 30, "%", "Luminance uniformity limit"],
  ["mrSimInnerDsv", 200, "mm", "MR simulation: the largest DSV judged against the inner limit"], ["mrSimInnerLimit", 1, "mm", "MR simulation: distortion limit within the inner DSV"],
  ["mrSimOuterLimit", 2, "mm", "MR simulation: distortion limit over larger DSVs"],
].map(([id, value, unit, label]) => ({ id, value, unit, label }));

// ---- layers --------------------------------------------------------------------------------------------------------
const overrides = [
  { make: "Siemens", note: "Siemens: vendor coil QA reads Ok / Not OK",
    ops: [{ op: "patchPage", id: "coils", set: { tables: { qa: { columns: { check: { items: ["Ok", "Not OK"] },
      failed: { formula: 'cases(1 "if" {check} = "Not OK", 0 "otherwise")' } } } } } }] },
  ...["MAGNETOM Free.Max", "MAGNETOM Free.Star"].map((model) => ({ make: "Siemens", model, note: "0.55 T: spectral peak method only (no Phantom Shim Check, no System Status / QA checks sheet); criteria follow the unit's field strength",
    ops: [{ op: "remove", id: "phantomShim" }, { op: "remove", id: "siemensChecks" }] })),
];

writeSuite({ dir: here, file: "mri.olympus-suite.json", modality: "MRI", name: "MRI", description: "Annual MRI performance evaluation (ACR MRI Accreditation Program)",
  changeNote: "From the practice's MRI templates: Siemens V4, GE V3 and Siemens 0.55T V1 (Jun 2026).",
  definition: { equipment: ["ACR MRI phantom (large)", "3D grid distortion phantom (MR simulators)", "Coil phantoms (cylinders, wrist, foot/ankle)", "Photometer and SMPTE pattern"],
    generalNotes: ["Built from the practice's MRI templates (Jun 2026). The MR Safety Program Assessment is the templates\' Safety Program sheet."],
    constants, pages, tests, overrides } });
