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
const passFail = (cond) => `cases(1 "if" ${cond}, 0 "otherwise")`;
const same = (n, v) => Array(n).fill(v);

// ---- pages ---------------------------------------------------------------------------------------------------------
const pages = [];

pages.push({ id: "protocols", name: "Review of MRI Protocols", tables: [
  { id: "review", label: "Protocols", rowLabel: "Protocol Name", rows: fixed(["Sagittal Localizer", "ACR Axial T1", "ACR Axial T2", "Site T1", "Site T2"]),
    columns: [text("sequence", "Pulse Sequence"), reading("tr", "TR", "ms"), text("te", "TE"), reading("fov", "FOV", "cm"), reading("slices", "Number of Slices"),
      reading("thickness", "Slice Thickness", "mm"), reading("gap", "Slice Gap", "mm"), reading("nex", "NEX"), text("matrix", "Matrix"), text("bandwidth", "Receive Bandwidth"),
      text("scanTime", "Scan Time")] },
] });

pages.push({ id: "setup", name: "Setup, Frequency and Gain", tables: [
  { id: "position", label: "Setup and table position accuracy", rowLabel: "Check", rows: fixed(["Laser and table positioning systems are accurate within ± 5 mm"]),
    columns: [reading("offset", "Measured Offset", "mm"), choice("result", "Pass / Fail", PF, ["Pass"])] },
  { id: "drift", label: "Center frequency and transmitter gain", rowLabel: "Parameter", rows: fixed(["Transmit Gain or Attenuation", "Center Frequency"]),
    columns: [reading("weekly", "Weekly QC"), reading("physics", "Physics Evaluation"),
      calc("change", "Change", 'cases(abs({physics} - {weekly}) / {physics} times 100 "if" {row.n} = 1, abs({physics} - {weekly}) "otherwise")', "% or Hz", 2),
      calc("limit", "Limit", 'cases({const.tgLimit} "if" {row.n} = 1, {const.cfHzPerTesla} times {unit.fieldStrength} "otherwise")', "% or Hz", 1),
      calc("result", "Within Limit (1 = yes)", passFail("{change} <= {limit}"), null, 0)] },
] });

pages.push({ id: "geometry", name: "Geometric Accuracy", tables: [
  { id: "measurements", label: "Geometric accuracy measurements", rowLabel: "Measurement",
    rows: fixed(["Sag. Localizer - Vertical", "Slice 1 - Vertical", "Slice 1 - Horizontal", "Slice 5 - Vertical", "Slice 5 - Horizontal", "Slice 5 - UL to LR", "Slice 5 - UR to LL"]),
    columns: [reading("measured", "Measured", "mm"),
      calc("expected", "Actual", 'cases({const.sagLength} "if" {row.n} = 1, {const.phantomDiameter} "otherwise")', "mm", 0),
      calc("error", "Error", "{measured} - {expected}", "mm", 2),
      calc("result", "Within Limit (1 = yes)", passFail("abs({error}) <= {const.geometryTolerance}"), null, 0)] },
] });

pages.push({ id: "resolution", name: "High Contrast Spatial Resolution", tables: [
  { id: "holes", label: "High contrast spatial resolution", rowLabel: "Protocol", rows: fixed(["ACR T1", "ACR T1", "ACR T2", "ACR T2"]),
    columns: [text("array", "Hole Array", ["Upper Left", "Lower Right", "Upper Left", "Lower Right"]),
      text("direction", "Direction", ["Horizontal", "Vertical", "Horizontal", "Vertical"]),
      reading("resolution", "Resolution", "mm"),
      calc("result", "Within Limit (1 = yes)", passFail("{resolution} <= {const.resolutionLimit}"), null, 0)] },
] });

const crit = 'cases(7 "if" {unit.fieldStrength} < 1.5, 30 "if" {unit.fieldStrength} < 3, 37 "otherwise")';
pages.push({ id: "lowContrast", name: "Low Contrast Detectability", tables: [
  { id: "spokes", label: "Low contrast detectability", rowLabel: "Protocol", rows: fixed(["ACR T1", "ACR T2", "Site T1", "Site T2"]),
    columns: [calc("field", "Field", B0, "T", 2), reading("s8", "Slice 8"), reading("s9", "Slice 9"), reading("s10", "Slice 10"), reading("s11", "Slice 11"),
      calc("total", "Total", "{s8} + {s9} + {s10} + {s11}", null, 0),
      calc("criteria", "Pass Criteria", crit, null, 0),
      calc("result", "Within Limit (1 = yes)", passFail("{total} >= {criteria}"), null, 0)] },
] });

pages.push({ id: "artifacts", name: "Artifact Evaluation", tables: [
  { id: "checks", label: "Artifacts", rowLabel: "Artifacts",
    rows: fixed(["The phantom appears circular, not elliptical or otherwise distorted.", "There are no streaks or artifactual bright or dark spots in the images.", "There are no unusual or new features in the image."]),
    columns: [reading("findings", "Findings"), choice("result", "Pass / Fail", PF, same(3, "Pass"))] },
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
    columns: [text("category", "Category", visualRows.map((r) => r[0])), reading("reading", "Reading"),
      choice("result", "Pass / Fail", PFN, visualRows.map((r) => (r[1] === "Laser camera" || r[1] === "Light boxes" ? "N/A" : "Pass")))] },
] });

pages.push({ id: "homogeneity", name: "Magnetic Field Homogeneity (Spectral Peak)", test: "homogeneity", tables: [
  { id: "peak", label: "Spectral peak method", rowLabel: "Method", rows: fixed(["Spectral Peak Method"]),
    columns: [text("volume", "Volume of Interest", ["24 cm x 24 cm"]), reading("hz", "Inhomogeneity", "Hz"),
      calc("ppm", "Inhomogeneity", "{hz} / ({const.hzPerTesla} times {unit.fieldStrength})", "ppm", 3),
      calc("spec", "Specification", "{const.homogeneityLimit}", "ppm", 1),
      calc("result", "Within Limit (1 = yes)", passFail("{ppm} <= {spec}"), null, 0)] },
] });
pages.push({ id: "phantomShim", name: "Magnetic Field Homogeneity (Phantom Shim Check)", test: "phantomShim", tables: [
  { id: "terms", label: "Phantom shim check", rowLabel: "Method", rows: fixed(["Phantom Shim Check", "A10 (Z Gradient)", "A11 (X Gradient)", "B11 (Y Gradient)"]),
    columns: [text("volume", "Volume of Interest", ["24 cm x 24 cm", "", "", ""]), reading("value", "Result", "ppm"),
      calc("minimum", "Minimum", 'cases(0 "if" {row.n} = 1, 0 - {const.shimTermLimit} "otherwise")', "ppm", 1),
      calc("maximum", "Maximum", 'cases({const.homogeneityLimit} "if" {row.n} = 1, {const.shimTermLimit} "otherwise")', "ppm", 1),
      calc("excess", "Excess", "max({value} - {maximum}, {minimum} - {value})", "ppm", 3),
      calc("result", "Within Limit (1 = yes)", passFail("{excess} <= 0"), null, 0)] },
] });
pages.push({ id: "lvShim", name: "Magnetic Field Homogeneity (LV Shim)", test: "lvShim", tables: [
  { id: "volumes", label: "LV shim test", rowLabel: "Volume of Interest", rows: fixed(["45 cm x 45 cm", "42 cm x 40 cm", "30 cm x 30 cm", "20 cm x 20 cm"]),
    columns: [reading("ppm", "Inhomogeneity", "ppm"),
      calc("hz", "Inhomogeneity", "{ppm} times {const.hzPerTesla} times {unit.fieldStrength}", "Hz", 1),
      calc("spec", "Specification", 'cases(3 "if" {row.n} <= 2, 0.5 "if" {row.n} = 3, 0.1 "otherwise")', "ppm", 1),
      calc("excess", "Excess", "{ppm} - {spec}", "ppm", 3),
      calc("result", "Within Limit (1 = yes)", passFail("{ppm} <= {spec}"), null, 0)] },
] });

pages.push({ id: "slicePosition", name: "Slice Position Accuracy", tables: [
  { id: "bars", label: "Slice position accuracy", rowLabel: "Protocol", rows: fixed(["ACR T1", "ACR T1", "ACR T2", "ACR T2"]),
    columns: [text("slice", "Slice Position", ["1", "11", "1", "11"]), choice("longer", "Longer Bar", ["Left", "Right"], ["Right", "Left", "Right", "Left"]),
      reading("diff", "Length Difference", "mm"),
      calc("error", "Position Error", 'cases(-1 "if" {longer} = "Left", 1 "otherwise") times {diff} / 2', "mm", 2),
      calc("result", "Within Limit (1 = yes)", passFail("abs({error}) <= {const.slicePositionTolerance}"), null, 0)] },
] });

pages.push({ id: "sliceThickness", name: "Slice Thickness Accuracy", tables: [
  { id: "protocols", label: "Slice thickness accuracy", rowLabel: "Protocol", rows: fixed(["ACR T1", "ACR T2"]),
    columns: [reading("top", "Top Mean"), reading("bottom", "Bottom Mean"),
      calc("window", "Window Level", "({top} + {bottom}) / 4", null, 1),
      reading("topLength", "Top Length", "mm"), reading("bottomLength", "Bottom Length", "mm"),
      calc("thickness", "Slice Thickness", "0.2 times ({topLength} times {bottomLength}) / ({topLength} + {bottomLength})", "mm", 2),
      calc("result", "Within Limit (1 = yes)", passFail("abs({thickness} - {const.nominalThickness}) <= {const.thicknessTolerance}"), null, 0)] },
] });

const techRows = ["Setup & Table Position Accuracy", "Center Frequency (Hz)", "Transmitter Gain (db)", "H/F Sagittal Localizer Length (mm)", "Vertical Geometric Accuracy (mm)",
  "Horizontal Geometric Accuracy (mm)", "Spatial Resolution Upper Left (mm)", "Spatial Resolution Lower Right (mm)", "Low Contrast Detectability (Slice 8)", "Artifact Evaluation"];
pages.push({ id: "technologist", name: "Technologist QC Evaluation", tables: [
  { id: "qc", label: "Technologist QC evaluation", rowLabel: "Test", rows: fixed(techRows),
    columns: [reading("measured", "Measured"), text("value", "Result"),
      text("limit", "Action Limit", ["± 5mm", "± 2 ppm", "± 10% from Baseline", "148 ± 2 mm", "190 ± 2 mm", "190 ± 2 mm", "≤ 1.0 mm", "≤ 1.0 mm", "≥ 6 (1.5 T) / 8", "Yes / No"]),
      choice("result", "Pass / Fail", PFN, same(10, "Pass"))] },
  { id: "review", label: "Review", rowLabel: "", rows: fixed(["Technologist QC"]),
    columns: [reading("weeks", "Weeks Reviewed"), text("dates", "Review Dates"), text("missing", "Missing QC?", ["None"])] },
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
    columns: [reading("score", "Score"), choice("result", "Pass / Fail", PF, same(5, "Pass"))] },
  { id: "uniformity", label: "Luminance uniformity", rowLabel: "Pattern", rows: fixed(["Upper Left", "Upper Right", "Lower Left", "Lower Right", "Center"]),
    columns: [reading("lum", "Measured Luminance", "Cd/m2")] },
] });

// RF coils. Volume coils use the ACR method (four background ROIs); surface coils use signal over noise.
const lr = '({plane} = "Axial" and {freq} = "LR") or ({plane} = "Coronal" and {freq} = "LR") or ({plane} = "Sagittal" and {freq} = "AP")';
const planes = ["Axial", "Coronal", "Sagittal"], freqs = ["AP", "LR", "SI"];
const withDefaults = (cols) => cols;
pages.push({ id: "coils", name: "Radiofrequency Coil Checks", tables: [
  { id: "volume", label: "Volume coils (ACR method)", rows: open(2, 12),
    columns: [text("coil", "Coil"), choice("plane", "Image Plane", planes), choice("freq", "Frequency Direction", freqs),
      reading("sigMean", "Signal Mean"), reading("sigMax", "Signal Max"), reading("sigMin", "Signal Min"),
      reading("lMean", "Left Mean"), reading("lSd", "Left SD"), reading("rMean", "Right Mean"), reading("rSd", "Right SD"),
      reading("tMean", "Top Mean"), reading("tSd", "Top SD"), reading("bMean", "Bottom Mean"), reading("bSd", "Bottom SD"),
      reading("baseline", "Baseline SNR"),
      calc("snr", "SNR", `cases({sigMean} / sqrt(({lSd}^2 + {rSd}^2) / 2) "if" ${lr}, {sigMean} / sqrt(({tSd}^2 + {bSd}^2) / 2) "otherwise")`, null, 1),
      calc("change", "SNR Percent Change", 'cases(0 "if" {baseline} = 0, ({snr} - {baseline}) / {baseline} times 100 "otherwise")', "%", 1),
      calc("ghosting", "Percent Signal Ghosting", "abs(({lMean} + {rMean}) - ({tMean} + {bMean})) / (2 times {sigMean}) times 100", "%", 2),
      calc("piu", "Percent Image Uniformity", "(1 - ({sigMax} - {sigMin}) / ({sigMax} + {sigMin})) times 100", "%", 1),
      calc("piuLimit", "PIU Acceptable Criteria", 'cases(85 "if" {unit.fieldStrength} < 3, 80 "otherwise")', "%", 1)] },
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
    columns: [reading("tested", "Coils Evaluated"), choice("result", "Yes / No", ["Yes", "No"], ["Yes"])] },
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
const D = "data.";
const tests = [
  test("setupAccuracy", "Setup and Table Position Accuracy", "Setup", failCount("setup.position.result", 1), { unit: "failed", decimals: 0, max: 0, criteria: "Laser and table positioning accurate within ± 5 mm", reference: ACR }),
  test("transmitGain", "Transmitter Gain or Attenuation", "Frequency and gain", "{data.setup.drift.change.1}", { unit: "%", max: "{data.setup.drift.limit.1}", criteria: "Change from weekly QC ≤ 10 %", reference: ACR }),
  test("centerFrequency", "Center Frequency", "Frequency and gain", "{data.setup.drift.change.2}", { unit: "Hz", max: "{data.setup.drift.limit.2}", criteria: "Change from weekly QC ≤ 2 ppm (128 Hz at 1.5 T, 256 Hz at 3 T)", reference: ACR }),
  test("geometric", "Geometric Accuracy Measurements", "Geometric accuracy", worstAbs("{data.geometry.measurements.error}"), { unit: "mm", max: "{const.geometryTolerance}", criteria: "Every measurement within ± 3 mm", reference: ACR }),
  test("resolution", "High Contrast Spatial Resolution", "Spatial resolution", "max({data.resolution.holes.resolution})", { unit: "mm", max: "{const.resolutionLimit}", criteria: "Resolution ≤ 1.0 mm in both directions", reference: ACR }),
  test("lcd", "Low Contrast Detectability", "Low contrast", "min({data.lowContrast.spokes.total.1} - {data.lowContrast.spokes.criteria.1}, {data.lowContrast.spokes.total.2} - {data.lowContrast.spokes.criteria.2})",
    { unit: "spokes over criterion", decimals: 0, min: 0, criteria: "ACR T1 and ACR T2 totals reach the criterion for the field strength (7 below 1.5 T, 30 below 3 T, 37 at 3 T)", reference: ACR }),
  test("lcdSite", "Low Contrast Detectability (Site Protocols)", "Low contrast", "min({data.lowContrast.spokes.total.3} - {data.lowContrast.spokes.criteria.3}, {data.lowContrast.spokes.total.4} - {data.lowContrast.spokes.criteria.4})",
    { kind: "informational", unit: "spokes over criterion", decimals: 0, criteria: "Informational: site T1 and T2 against the same criterion" }),
  test("artifacts", "Artifact Evaluation", "Artifacts", failCount("artifacts.checks.result", 3), { unit: "failed", decimals: 0, max: 0, criteria: "No artifact finding", reference: ACR }),
  test("visualChecklist", "Visual Checklist", "Visual checklist", failCount("visual.items.result", 16), { unit: "failed", decimals: 0, max: 0, criteria: "Every item passes or is not applicable", reference: ACR }),
  test("homogeneity", "Magnetic Field Homogeneity", "Magnetic field homogeneity", "{data.homogeneity.peak.ppm.1}",
    { unit: "ppm", decimals: 3, max: "{const.homogeneityLimit}", when: '{unit.brand} != "GE" and not {unit.phantomShimCheck}', criteria: "Spectral peak method, 24 cm x 24 cm ≤ 3 ppm", reference: ACR }),
  test("phantomShim", "Magnetic Field Homogeneity (Phantom Shim Check)", "Magnetic field homogeneity", "max({data.phantomShim.terms.excess})",
    { unit: "ppm over limit", decimals: 3, max: 0, when: '{unit.brand} = "Siemens" and {unit.phantomShimCheck}', criteria: "24 cm x 24 cm ≤ 3 ppm; A10, A11 and B11 within ± 0.7", reference: ACR }),
  test("lvShim", "Magnetic Field Homogeneity (LV Shim)", "Magnetic field homogeneity", "max({data.lvShim.volumes.excess})",
    { unit: "ppm over limit", decimals: 3, max: 0, when: '{unit.brand} = "GE"', criteria: "45 x 45 and 42 x 40 cm ≤ 3 ppm, 30 x 30 cm ≤ 0.5 ppm, 20 x 20 cm ≤ 0.1 ppm", reference: "GE LV shim test" }),
  test("slicePosition", "Slice Position Accuracy", "Slice position and thickness", worstAbs("{data.slicePosition.bars.error}"), { unit: "mm", max: "{const.slicePositionTolerance}", criteria: "Position error within ± 5 mm", reference: ACR }),
  test("sliceThickness", "Slice Thickness Accuracy", "Slice position and thickness", "max(max({data.sliceThickness.protocols.thickness}) - {const.nominalThickness}, {const.nominalThickness} - min({data.sliceThickness.protocols.thickness}))",
    { unit: "mm from 5.0 mm", max: "{const.thicknessTolerance}", criteria: "Slice thickness 5.0 mm ± 0.7 mm", reference: ACR }),
  test("techQc", "Technologist QC Evaluation", "Technologist QC", failCount("technologist.qc.result", 10), { unit: "failed", decimals: 0, max: 0, criteria: "Physicist's review of the technologist's weekly QC", reference: ACR }),
  test("coilsEvaluated", "All Clinically Used Coils Evaluated", "Radiofrequency coil checks", failCount("coils.evaluated.result", 1).replace('"Fail"', '"No"'), { unit: "answered No", decimals: 0, max: 0, criteria: "Every clinically used coil was tested" }),
  test("coilQa", "Vendor Coil Quality Assurance Checks", "Radiofrequency coil checks", "max({data.coils.qa.failed})", { unit: "failed", decimals: 0, max: 0, criteria: "Every coil passes the vendor's QA check" }),
  test("snr", "SNR", "Radiofrequency coil checks", worstAbs("{data.coils.volume.change}"), { kind: "informational", unit: "% change", decimals: 1, criteria: "Informational: SNR change from baseline (ACR volume coils)" }),
  test("piu", "Percent Image Uniformity", "Radiofrequency coil checks", "min({data.coils.volume.piu})", { unit: "%", decimals: 1, min: "{data.coils.volume.piuLimit.1}", criteria: "PIU above 85 % below 3 T, above 80 % at 3 T", reference: ACR }),
  test("psg", "Percent Signal Ghosting", "Radiofrequency coil checks", "max({data.coils.volume.ghosting})", { unit: "%", decimals: 2, max: "{const.ghostingLimit}", criteria: "PSG ≤ 2.5 % (ACR)", reference: ACR }),
  test("surfaceCoils", "Surface Coil SNR Checks", "Radiofrequency coil checks", "max({data.coils.surface.failed})", { unit: "failed", decimals: 0, max: 0, criteria: "The physicist's pass or fail for each surface coil's SNR against its baseline" }),
  test("monitorQc", "Soft Copy (Monitor) Quality Control", "Soft copy monitor",
    `cases(1 "if" {data.monitor.lmax} < {const.lmaxMinimum} or {data.monitor.lmin} > {const.lminMaximum}, 0 "otherwise") + cases(1 "if" {data.monitor.deviation} > {const.uniformityLimit}, 0 "otherwise") + ${failCount("monitor.visual.result", 5)}`,
    { unit: "failed", decimals: 0, max: 0, criteria: "Lmax ≥ 90 Cd/m2, Lmin ≤ 1.2 Cd/m2, uniformity ≤ 30 %, visual items pass", reference: "AAPM TG18" }),
];

// ---- walkthroughs --------------------------------------------------------------------------------------------------
const wt = {
  setupAccuracy: ["Check the laser and table positioning against the ACR phantom.", ["Centre the ACR phantom with the alignment lights and table position display.", "Scan a localizer and confirm the phantom sits where the table position says.", "Answer Pass when the setup is accurate within 5 mm."]],
  transmitGain: ["Compare the transmitter gain of the physics evaluation with the weekly QC.", ["Run the ACR T1 head scan and read the transmit gain (attenuation) from the scan parameters.", "Enter the technologist's weekly value and this evaluation's value.", "The change must stay within 10 %."]],
  centerFrequency: ["Compare the center frequency of the physics evaluation with the weekly QC.", ["Read the center frequency of the ACR scan.", "Enter the technologist's weekly value and this evaluation's value in Hz.", "ACR allows 2 ppm: 128 Hz at 1.5 T and 256 Hz at 3 T (85.33 Hz per tesla)."]],
  geometric: ["Measure the phantom's dimensions on the sagittal localizer and the ACR T1 slices 1 and 5.", ["Measure the 148 mm length on the sagittal localizer.", "On slice 1 measure the vertical and horizontal diameters; on slice 5 vertical, horizontal and both diagonals (actual 190 mm).", "Enter each measured length; every error must be within 3 mm."]],
  resolution: ["Read the smallest resolved hole array on the ACR T1 and T2 slice 1 images.", ["Window the slice 1 image and view the upper left (horizontal) and lower right (vertical) hole arrays.", "Enter the size of the smallest resolved holes (1.1, 1.0, 0.9 mm) for each protocol.", "Resolution must be 1.0 mm or better."]],
  lcd: ["Count the complete spokes seen on slices 8 to 11.", ["Window each of slices 8, 9, 10 and 11 for the ACR T1 and T2 scans and the site T1 and T2 scans.", "Count the complete spokes per slice (up to 10).", "The ACR totals must reach the criterion for the unit's field strength."]],
  lcdSite: ["Record the same spoke count for the site protocols.", ["Count the spokes on the site T1 and site T2 scans as for the ACR scans.", "The result is recorded against the same criterion; it does not decide the summary."]],
  artifacts: ["Review the uniformity images for artifacts.", ["Check the phantom appears circular, that there are no streaks or bright or dark spots, and nothing unusual or new.", "Answer Pass or Fail for each statement."]],
  visualChecklist: ["Walk through the system's mechanical, RF room and safety items.", ["Check each item in the list; mark Not applicable for items the site does not have (laser camera, light boxes).", "Fail any item that is missing, unstable or not working."]],
  homogeneity: ["Measure field homogeneity over a 24 cm volume with the spectral peak method.", ["Run the spectral peak (water peak width) measurement on the ACR phantom.", "Enter the full width in Hz; the suite divides by 42.576 MHz per tesla times the field strength to give ppm.", "The result must be 3 ppm or better."]],
  phantomShim: ["Read the Siemens Phantom Shim Check report.", ["Run the Phantom Shim Check from the service checks (never the tuning items).", "Enter the 24 cm x 24 cm inhomogeneity and the A10, A11 and B11 terms in ppm.", "The volume must be within 3 ppm and each term within ± 0.7."]],
  lvShim: ["Read the GE LV shim test.", ["Run the LV shim test and note the date.", "Enter the inhomogeneity in ppm for the four volumes.", "Compare with the specification of each volume (3, 3, 0.5 and 0.1 ppm)."]],
  slicePosition: ["Measure the slice position error from the bars on slices 1 and 11.", ["On slice 1 and slice 11 of the ACR T1 and T2 scans find the longer bar and measure the length difference.", "Choose which bar is longer; the position error is half the difference, negative when the left bar is longer."]],
  sliceThickness: ["Measure the slice thickness with the signal ramps of slice 1.", ["Measure the mean signal of the top and bottom ramps; the window level is a quarter of their sum.", "Set that window level and measure the top and bottom ramp lengths.", "Thickness is 0.2 times the product of the lengths over their sum; it must be 5.0 ± 0.7 mm."]],
  techQc: ["Review the technologist's weekly QC records.", ["Enter the result of each item from the weekly QC and the dates reviewed.", "Answer Pass or Fail for each item; use Not applicable when no QC was available."]],
  coilsEvaluated: ["Confirm every clinically used coil was evaluated.", ["Compare the coils in clinical use with the coil lists in this report.", "Answer No if any is missing."]],
  coilQa: ["Record the vendor's coil quality assurance results.", ["Run the coil checks the vendor provides (Siemens Customer QA, GE coil QA).", "Add a row per coil with its channels and result."]],
  snr: ["Record the SNR of each volume coil against its baseline.", ["Scan the ACR phantom with the coil; measure the signal ROI (200 cm2) and the four background ROIs (1 cm2).", "SNR uses the background pair that lies along the phase-encoding direction."]],
  piu: ["Measure percent image uniformity with the large ROI.", ["Use the maximum and minimum of a 1 cm2 ROI search over the 200 cm2 signal region.", "PIU = 1 − (max − min) / (max + min); it must exceed 85 % (80 % at 3 T)."]],
  psg: ["Measure percent signal ghosting from the background ROIs.", ["Place the four 1 cm2 background ROIs outside the phantom.", "PSG = |(left + right) − (top + bottom)| / (2 × signal mean)."]],
  surfaceCoils: ["Check each surface coil's SNR against its baseline.", ["Scan the coil's phantom with the ACR T1 TR = 200 ms protocol.", "Enter mean signal, background and standard deviation; SNR is signal over standard deviation.", "Choose Pass or Fail for each coil from its change against baseline."]],
  monitorQc: ["Check the soft copy monitor with the SMPTE pattern.", ["Measure the luminance of each SMPTE step (0 to 100) with the photometer.", "Check the 95 % and 5 % patches, distortion, tearing and focus.", "Measure the five luminance uniformity patterns."]],
};
for (const t of tests) { const [purpose, steps] = wt[t.id]; t.walkthrough = { purpose, steps }; }

const constants = [
  ["tgLimit", 10, "%", "Transmitter gain change limit"], ["cfHzPerTesla", 85.3333, "Hz/T", "2 ppm center frequency change per tesla"],
  ["hzPerTesla", 42.576, "MHz/T", "Proton gyromagnetic ratio"],
  ["sagLength", 148, "mm", "Phantom length on the sagittal localizer"], ["phantomDiameter", 190, "mm", "ACR phantom diameter"], ["geometryTolerance", 3, "mm", "Geometric accuracy limit"],
  ["resolutionLimit", 1.0, "mm", "High contrast resolution limit"], ["homogeneityLimit", 3, "ppm", "Homogeneity limit, 24 cm volume"], ["shimTermLimit", 0.7, "ppm", "Phantom shim gradient term limit"],
  ["slicePositionTolerance", 5, "mm", "Slice position limit"], ["nominalThickness", 5, "mm", "Prescribed slice thickness"], ["thicknessTolerance", 0.7, "mm", "Slice thickness limit"],
  ["ghostingLimit", 2.5, "%", "Percent signal ghosting limit"], ["lmaxMinimum", 90, "Cd/m2", "Minimum of the maximum luminance"], ["lminMaximum", 1.2, "Cd/m2", "Maximum of the minimum luminance"],
  ["uniformityLimit", 30, "%", "Luminance uniformity limit"],
].map(([id, value, unit, label]) => ({ id, value, unit, label }));

// ---- layers --------------------------------------------------------------------------------------------------------
const overrides = [
  { make: "GE", note: "GE: ACR T2 and site T2 low contrast criterion is 25 spokes at 1.5 T; vendor coil QA reads Pass / Fail",
    ops: [{ op: "patchPage", id: "lowContrast", set: { tables: { spokes: { columns: { criteria: { formula:
      'cases(7 "if" {unit.fieldStrength} < 1.5, 37 "if" {unit.fieldStrength} >= 3, 25 "if" ({row.n} = 2 or {row.n} = 4), 30 "otherwise")' } } } } } }] },
  { make: "Siemens", note: "Siemens: vendor coil QA reads Ok / Not OK",
    ops: [{ op: "patchPage", id: "coils", set: { tables: { qa: { columns: { check: { items: ["Ok", "Not OK"] },
      failed: { formula: 'cases(1 "if" {check} = "Not OK", 0 "otherwise")' } } } } } }] },
  ...["MAGNETOM Free.Max", "MAGNETOM Free.Star"].map((model) => ({ make: "Siemens", model, note: "0.55 T: spectral peak method only (no Phantom Shim Check); criteria follow the unit's field strength",
    ops: [{ op: "remove", id: "phantomShim" }] })),
];

writeSuite({ dir: here, file: "mri.olympus-suite.json", modality: "MRI", name: "MRI", description: "Annual MRI performance evaluation (ACR MRI Accreditation Program)",
  changeNote: "From the practice's MRI templates: Siemens V4, GE V3 and Siemens 0.55T V1 (Jun 2026).",
  definition: { equipment: ["ACR MRI phantom (large)", "Coil phantoms (cylinders, wrist, foot/ankle)", "Photometer and SMPTE pattern"],
    generalNotes: ["Built from the practice's MRI templates (Jun 2026). Safety program assessment is a separate audit and not part of this suite."],
    constants, pages, tests, overrides } });
