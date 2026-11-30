// Builds the Gamma Camera suite from the practice's Nuclear Medicine templates: "Gamma Camera Template (Siemens and Philips) V6 May 2026" (base),
// "(GE) V3 May 2026", "(CardioMD or c.cam) V2 May 2026", "(Digirad CZT) V2 Dec 2025", "(GE Cardiac CZT) V2 Oct 2026", "(GE MBI) V1 Dec 2025" and
// "(DSPECT) V1 April 2023". Run: node build-suites.mjs
// Writes nm-gamma-camera.olympus-suite.json (this file); the PET suite is written by build-pet-suite.mjs, the templates by build-report.mjs and build-pet-report.mjs.
// Structure: one suite whose base is the Siemens / Philips planar and SPECT evaluation; the make and model layers below patch the
// criteria and inputs of the other templates, and the dedicated systems (cardiac CZT, Digirad, MBI, D-SPECT) add tests that the
// base leaves out by a `when` on the unit's make and model. See PracticeSuites/README.md.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reading, calc, choice, textCol, fixed, constants, writeSuite } from "../common/suite-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
export const PF = ["Pass", "Fail"], PFN = ["Pass", "Fail", "N/A"], VIS = ["Visualized", "Not Visualized", "N/A"];
export const same = (n, v) => Array(n).fill(v);
export const DET = ["Detector 1", "Detector 2", "Detector 3"];
export const failCount = (path, n) => Array.from({ length: n }, (_, i) => `cases(1 "if" {data.${path}.${i + 1}} = "Fail", 0 "otherwise")`).join(" + ");
export const text = (id, label, defaults) => ({ id, label, kind: "text", ...(defaults && { defaults }) });
// A table needs a reading column; the choice-only tables carry a count of findings noted (as in the fluoroscopy suite).
export const findings = (n) => reading("findings", "Findings noted", "", same(n, 0));
export const test = (id, name, section, formula, o = {}) => {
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
const T = (page, table, col) => `{data.${page}.${table}.${col}}`;
const REF = "AAPM Report 177; ACR Nuclear Medicine Accreditation Program";

// ---- unit conditions for the dedicated systems ---------------------------------------------------------------------
const anyModel = (list) => list.map((m) => `{unit.model} = "${m}"`).join(" or ");
export const CZT_MODELS = ["MyoSPECT", "MyoSPECT ES", "Discovery NM 530c", "Discovery NM/CT 570c", "Discovery NM 570c", "Alcyone"];
export const MBI_MODELS = ["Discovery NM 750b", "Discovery NM750b"];
export const IS_CZT = anyModel(CZT_MODELS), IS_MBI = anyModel(MBI_MODELS);
export const DSPECT_MODELS = ["D-SPECT"];
export const IS_DIGIRAD = '{unit.brand} = "Digirad"', IS_DSPECT = `{unit.brand} = "Spectrum Dynamics" and (${anyModel(DSPECT_MODELS)})`;
export const IS_DEDICATED = `${IS_CZT} or ${IS_MBI} or ${IS_DIGIRAD} or ${IS_DSPECT}`;

// ---- pages ---------------------------------------------------------------------------------------------------------
export const pages = [];
export const DIGIRAD_MODES = ["Daily QC Results", "High Count NEMA Results"];
const setupTable = (collimator, extra = []) => ({ id: "setup", label: "Acquisition parameters", rowLabel: "", rows: fixed(["Acquisition"]),
  columns: [text("matrix", "Matrix"), text("counts", "Counts"), text("isotope", "Isotope"), ...(collimator ? [text("collimator", "Collimator")] : []),
    reading("peak", "Peak", "keV"), reading("window", "Window", "%"), reading("activity", "Activity", "µCi"), reading("rate", "Count rate", "kcps"), reading("time", "Acq. time", "s"), ...extra] });
const artifactTable = { id: "check", label: "Artifacts", rowLabel: "Result", rows: fixed(["Images appear uniform and free of artifacts."]),
  columns: [choice("answer", "Pass / Fail", PF), findings(1)] };
const floodColumns = [reading("cfovInt", "CFOV Integral", "%"), reading("cfovX", "CFOV X-Diff", "%"), reading("cfovY", "CFOV Y-Diff", "%"),
  reading("ufovInt", "UFOV Integral", "%"), reading("ufovX", "UFOV X-Diff", "%"), reading("ufovY", "UFOV Y-Diff", "%"),
  reading("cfovDiff", "CFOV Differential", "%"), reading("ufovDiff", "UFOV Differential", "%")];
// "Within limits" per detector: every metric the make is judged on at or under its limit (yes / no). The base is the Siemens / Philips set; the layers patch it.
// (a page column may only be a plain comparison to show Yes / No, so the "and" of limits is wrapped as cases(1 if ..., 0 otherwise) = 1)
export const withinFormula = (pairs) => `cases(1 "if" ${pairs.map(([c, k]) => `{${c}} <= ${k.startsWith("cases(") ? k : `{const.${k}}`}`).join(" and ")}, 0 "otherwise") = 1`;
export const withinCol = (pairs) => calc("ok", "Within limits", withinFormula(pairs), null, 0);
const floodPage = (id, name, pairs) => ({ id, name, tables: [setupTable(id === "systemFlood", id === "systemFlood" ? [choice("mode", "Uniformity criteria (Digirad)", DIGIRAD_MODES)] : []),
  { id: "results", label: "Uniformity results", rowLabel: "Detector", rows: fixed(DET), columns: [...floodColumns, withinCol(pairs)] }, artifactTable] });
pages.push(floodPage("intrinsicFlood", "Intrinsic Uniformity & Artifact Evaluation", [["cfovInt", "ifCfovInt"], ["ufovInt", "ifUfovInt"], ["cfovDiff", "ifCfovDiff"], ["ufovDiff", "ifUfovDiff"]]));
pages.push(floodPage("systemFlood", "System Uniformity & Artifact Evaluation", [["cfovInt", "sfCfovInt"], ["cfovX", "sfCfovX"], ["cfovY", "sfCfovY"], ["ufovInt", "sfUfovInt"]]));

const BAR_SIZES = ["3.5 mm", "3 mm", "2.5 mm", "2 mm"];
export const GE_BAR_SIZES = ["4 mm", "3.5 mm", "3.18 mm", "2.5 mm"];
pages.push({ id: "intrinsicRes", name: "Intrinsic Spatial Resolution", tables: [
  setupTable(false),
  { id: "bars", label: "Bar phantom", rowLabel: "Bars", rows: fixed(BAR_SIZES),
    columns: [choice("d1", "Detector 1", VIS), choice("d2", "Detector 2", VIS), findings(4)] },
  { id: "linearity", label: "Spatial linearity", rowLabel: "Result", rows: fixed(["All visualized line pairs within the bar pattern appear linear."]),
    columns: [choice("answer", "Pass / Fail", PF), findings(1)] },
  { id: "fwhm", label: "FWHM from the bar pattern", rowLabel: "Detector", rows: fixed(DET.slice(0, 2)),
    columns: [reading("bar", "Bar size", "mm"), reading("profMean", "Mean"), reading("profSd", "Standard Dev."),
      calc("mtf", "MTF", "sqrt((({profSd})^2 - {profMean}) times 2) / {profMean}", null, 3),
      calc("fwhm", "FWHM", "1.058 times {bar} times sqrt(ln(1 / {mtf}))", "mm", 2)] },
] });

const RODS = ["12.7 mm", "11.1 mm", "9.5 mm", "7.9 mm", "6.4 mm", "4.8 mm"];
pages.push({ id: "extrinsicRes", name: "Extrinsic Spatial Resolution", tables: [
  setupTable(true),
  { id: "rods", label: "Planar Jaszczak rods", rowLabel: "Rods", rows: fixed(RODS),
    columns: [choice("d1", "Detector 1", VIS), choice("d2", "Detector 2", VIS), findings(6)] },
] });

pages.push({ id: "sensitivity", name: "Sensitivity",
  cells: [reading("drawTime", "Time of draw", "h"), reading("assay", "Initial assay activity", "µCi"), reading("residual", "Residual activity", "µCi"),
    calc("net", "Net activity", "{data.sensitivity.assay} - {data.sensitivity.residual}", "µCi", 1)],
  tables: [setupTable(true),
    { id: "det", label: "Sensitivity", rowLabel: "Detector", rows: fixed(DET), columns: [reading("acqTime", "Acquisition start", "h"), reading("counts", "Counts"),
      calc("elapsed", "Elapsed", 'cases({acqTime} - {data.sensitivity.drawTime} "if" {acqTime} >= {data.sensitivity.drawTime}, {acqTime} - {data.sensitivity.drawTime} + 24 "otherwise")', "h", 2),
      calc("sens", "Sensitivity", "{counts} / ({data.sensitivity.net} times exp(-0.693 / 6.01 times {elapsed}))", "cpm/µCi", 1)] },
    // GE workbooks of 2025: a second acquisition 10 cm in air.
    { id: "air", label: "Sensitivity, 10 cm in air", rowLabel: "Detector", rows: fixed(DET), columns: [reading("acqTime", "Acquisition start", "h"), reading("counts", "Counts"),
      calc("elapsed", "Elapsed", 'cases({acqTime} - {data.sensitivity.drawTime} "if" {acqTime} >= {data.sensitivity.drawTime}, {acqTime} - {data.sensitivity.drawTime} + 24 "otherwise")', "h", 2),
      calc("sens", "Sensitivity", "{counts} / ({data.sensitivity.net} times exp(-0.693 / 6.01 times {elapsed}))", "cpm/µCi", 1)] }] });

export const SPEC_LOW = [120.21, 126.82, 128.14, 130.78, 134.75, 137.39, 138.71, 140.03], SPEC_HIGH = [141.35, 142.67, 145.31, 147.96, 149.28, 150.6, 151.92, 153.24];
const specTable = (id, label, energies) => ({ id, label, rowLabel: "Energy", rows: fixed(energies.map((e) => `${e} keV`)),
  columns: [reading("kev", "Energy", "keV", energies), reading("d1", "Detector 1 counts", ""), reading("d2", "Detector 2 counts", "")] });
// Siemens and Philips (Excel Z86:AE88): the peak is the energy of the highest count, the FWHM the interpolated half-maximum crossings of the
// rising and falling edges, the energy resolution the FWHM over the entered peak (H69).
const spectrumCells = [1, 2].flatMap((n) => {
  const d = `d${n}`, at = (t, i, c) => `{data.energyRes.${t}.${c}.${i}}`, M = `{data.energyRes.cmax${n}}`;
  const half = `${M} / 2`;
  const peak = ["low", "high"].flatMap((t) => [1, 2, 3, 4, 5, 6, 7, 8].map((i) => `cases(${at(t, i, "kev")} "if" ${at(t, i, d)} = ${M}, 0 "otherwise")`)).join(", ");
  return [calc(`cmax${n}`, `Detector ${n} maximum counts`, `max(max({data.energyRes.low.${d}}), max({data.energyRes.high.${d}}))`, "", 0),
    calc(`peak${n}`, `Detector ${n} measured peak`, `max(${peak})`, "keV", 2),
    calc(`fwhm${n}`, `Detector ${n} FWHM`, `interpolate({data.energyRes.high.${d}}, {data.energyRes.high.kev}, ${half}) - interpolate({data.energyRes.low.${d}}, {data.energyRes.low.kev}, ${half})`, "keV", 2),
    calc(`er${n}`, `Detector ${n} energy resolution`, `{data.energyRes.fwhm${n}} / {data.energyRes.setup.peak.1} times 100`, "%", 2)];
});
pages.push({ id: "energyRes", name: "Energy Resolution", cells: spectrumCells, tables: [
  setupTable(true),
  { id: "results", label: "Energy resolution", rowLabel: "Detector", rows: fixed(DET),
    columns: [reading("peak", "Measured peak", "keV"), reading("er", "Energy resolution", "%"), calc("fwhm", "FWHM", "{peak} times {er} / 100", "keV", 1)] },
  // Siemens and Philips: the 16-point spectrum of the Excel (rising edge in the first eight points, falling edge in the last eight).
  specTable("low", "Spectrum, rising edge", SPEC_LOW), specTable("high", "Spectrum, falling edge", SPEC_HIGH),
] });

pages.push({ id: "countRate", name: "Count Rate Performance", tables: [
  { id: "setup", label: "Acquisition parameters", rowLabel: "", rows: fixed(["Acquisition"]), columns: [text("window", "Window"), reading("activity", "Activity", "mCi")] },
  { id: "rate", label: "Maximum count rate", rowLabel: "Detector", rows: fixed(DET), columns: [reading("peak", "Maximum count rate", "kcps")] },
  // GE workbooks of 2025: the count rate of each detector with 0 to 15 copper plates; the maximum is the result.
  { id: "series", label: "Count rate with copper attenuators", rowLabel: "Copper plates", rows: fixed(Array.from({ length: 16 }, (_, i) => String(i))),
    columns: [reading("d1", "Detector 1", "kcps"), reading("d2", "Detector 2", "kcps"), calc("plates", "Copper plates", "{row.n} - 1", null, 0)] },
] });

// Video display: the same SMPTE and luminance uniformity page as the MRI suite (Excel Monitor sheet).
pages.push({ id: "monitor", name: "Video Display", cells: [
    calc("lmax", "Max. Luminance", "max({data.monitor.luminance.lum})", "Cd/m2", 1), calc("lmin", "Min. Luminance", "min({data.monitor.luminance.lum})", "Cd/m2", 3),
    calc("umax", "Lmax", "max({data.monitor.uniformity.lum})", "Cd/m2", 1), calc("umin", "Lmin", "min({data.monitor.uniformity.lum})", "Cd/m2", 1),
    calc("deviation", "% Deviation", "2 times ({data.monitor.umax} - {data.monitor.umin}) / ({data.monitor.umax} + {data.monitor.umin}) times 100", "%", 2)],
  tables: [
    { id: "luminance", label: "SMPTE luminance response", rowLabel: "SMPTE Step", rows: fixed(["0", "10", "20", "30", "40", "50", "60", "70", "80", "90", "100"]),
      columns: [calc("step", "SMPTE Step", "({row.n} - 1) times 10", "%", 0), reading("lum", "Measured Luminance", "Cd/m2")] },
    { id: "visual", label: "Visual assessment", rowLabel: "Visual Assessment",
      rows: fixed(["95% Patch Visible", "5% Patch Visible", "Distortion Acceptable", "Tearing or Blurring", "Focus Acceptable"]),
      columns: [reading("score", "Score"), choice("result", "Pass / Fail", PF)] },
    { id: "uniformity", label: "Luminance uniformity", rowLabel: "Pattern", rows: fixed(["Upper Left", "Upper Right", "Lower Left", "Lower Right", "Center"]),
      columns: [reading("lum", "Measured Luminance", "Cd/m2")] },
  ] });

// A second display (the GE workbooks print "Video Display - Left" and "- Right"): the same page again.
const monitor2 = JSON.parse(JSON.stringify(pages.find((p) => p.id === "monitor"))); monitor2.id = "monitor2"; monitor2.name = "Video Display (Right)"; pages.push(monitor2);

const SPHERES = ["31.8 mm", "25.4 mm", "19.1 mm", "15.9 mm", "12.7 mm", "9.5 mm"];
pages.push({ id: "spect", name: "System Performance for SPECT Systems",
  cells: [reading("maxPixel", "Max pixel"), reading("minPixel", "Min pixel"), reading("sd", "Standard deviation"), reading("mean", "Mean pixel"),
    calc("integral", "Integral uniformity", "({data.spect.maxPixel} - {data.spect.minPixel}) / ({data.spect.maxPixel} + {data.spect.minPixel}) times 100", "%", 2),
    calc("rms", "Root mean square noise", "{data.spect.sd} / {data.spect.mean} times 100", "%", 2),
    reading("rods", "Smallest rods visible", "mm"), reading("spheresSeen", "Smallest spheres visible", "mm"), reading("bkg", "Sphere background mean pixel")],
  tables: [
    { id: "acq", label: "Acquisition parameters", rowLabel: "", rows: fixed(["Acquisition"]),
      columns: [text("matrix", "Matrix"), text("isotope", "Isotope"), reading("activity", "Activity", "mCi"), reading("peak", "Peak", "keV"), reading("window", "Window", "%"), reading("zoom", "Zoom"),
        text("orbit", "Acq. orbit"), reading("radius", "Radius of rotation", "cm"), text("technique", "Technique"), text("shape", "Orbit shape"), reading("projections", "Number of projections"),
        reading("rate", "Count rate", "kcps"), calc("tpp", "Time per projection", `cases(20000000 "if" (${IS_DIGIRAD} or ${IS_CZT}), 32000000 "otherwise") / ({projections} times {rate} times 1000)`, "s", 1),
        reading("total", "Total counts"), reading("proj1", "1st projection counts")] },
    { id: "recon", label: "Reconstruction techniques", rowLabel: "", rows: fixed(["Reconstruction"]),
      columns: [text("filter", "Filter"), reading("order", "Order (slope)"), reading("cutoff", "Cutoff"), reading("pixel", "Pixel size", "mm"),
        calc("thickness", "Slice thickness", "2 times {pixel}", "mm", 2), reading("atten", "Attenuation coefficient")] },
    { id: "spheres", label: "Tomographic contrast", rowLabel: "Sphere", rows: fixed(SPHERES),
      columns: [reading("size", "Sphere diameter", "mm", [31.8, 25.4, 19.1, 15.9, 12.7, 9.5]), reading("minPx", "Min pixel"),
        calc("seen", "Visualized", 'cases(1 "if" {size} >= {data.spect.spheresSeen}, 0 "otherwise") = 1', null, 0),
        calc("contrast", "% Contrast", "({data.spect.bkg} - {minPx}) / {data.spect.bkg} times 100", "%", 1)] },
    { id: "alignment", label: "Head alignment", rowLabel: "Alignment", rows: fixed(["Sinogram", "Linogram"]), columns: [choice("answer", "Pass / Fail", PFN), findings(2)] },
    { id: "artifact", label: "SPECT artifact evaluation", rowLabel: "Result", rows: fixed(["Tomographic slices are free of clinically significant artifacts"]),
      columns: [choice("answer", "Pass / Fail", PF), findings(1)] },
  ] });

const INTERLOCKS = [["Camera Housing", "Camera housing inspected for damage"], ["Camera Housing", "Camera housing intact and adequately secured"],
  ["Cables", "Cables inspected for damage"], ["Cables", "Cables secured and void of fraying or exposed wiring"],
  ["Switches", "All switches functioning correctly"], ["Switches", "No errors noted when powering the camera on/off"],
  ["Collimators", "Collimators visually inspected for damage"], ["Collimators", "Stored collimators do not present a hazard"], ["Collimators", "Collimators loaded without error"], ["Collimators", "Collimator interlocks working as designed"],
  ["Gantry Controls & Motions", "Gantry controls functioning as designed"], ["Gantry Controls & Motions", "Gantry motions performed as designed"],
  ["Angle Indicators", "Angle indicators were accurate"],
  ["Table", "Table is free of damage"], ["Table", "Table is capable of supporting patient loads"], ["Table", "Table motion is adequate for the system"],
  ["Emergency Stop", "All emergency stop switches are operable"], ["Emergency Stop", "Emergency stop switches functioning as designed"]];
const CATEGORIES = [...new Set(INTERLOCKS.map((p) => p[0]))];
pages.push({ id: "interlocks", name: "System Interlocks", tables: [
  { id: "items", label: "System interlocks", rowLabel: "Checklist item", rows: fixed(INTERLOCKS.map((p) => p[1])),
    columns: [choice("category", "Category", CATEGORIES, INTERLOCKS.map((p) => p[0])), choice("answer", "Pass / Fail", PFN), findings(INTERLOCKS.length)] },
] });

const countingTable = (id, label, rows) => ({ id, label, rowLabel: "Test", rows: fixed(rows),
  columns: [text("date", "Test Date"), choice("answer", "Pass / Fail", PFN), findings(rows.length)] });
pages.push({ id: "doseCal", name: "Dose Calibrator & Counting Systems", tables: [
  countingTable("calibrator", "Dose calibrator", ["Constancy", "Linearity", "Accuracy"]),
  countingTable("well", "Well counter", ["Energy Resolution", "Chi Square", "High Voltage"]),
  countingTable("uptake", "Thyroid uptake probe", ["Energy Resolution", "Chi Square", "High Voltage"]),
] });

const QC_ROWS = [["Uniformity", "Daily"], ["Spatial Resolution", "Weekly"], ["Center of Rotation", "Weekly"], ["High Count Uniformity Correction", "Biannually"], ["SPECT Performance", "Biannually"]];
pages.push({ id: "techQc", name: "Technologist QC Evaluation", tables: [
  { id: "qc", label: "Technologist QC evaluation", rowLabel: "Test", rows: fixed(QC_ROWS.map((r) => r[0])),
    columns: [text("frequency", "Test Frequency", QC_ROWS.map((r) => r[1])), text("lastDone", "Last Performed"), choice("answer", "Pass / Fail", PFN), findings(5)] },
  { id: "review", label: "Review", rowLabel: "", rows: fixed(["Technologist QC"]), columns: [text("dates", "Review Dates"), text("missing", "Missing QC?", ["None"]), reading("weeks", "Weeks reviewed")] },
] });

// ---- pages for the dedicated systems -------------------------------------------------------------------------------
const MODULES = [1, 3, 5, 7, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 21, 23, 25, 27].map(String);
const POINTS = ["0", "1", "2", "3", "4", "5", "6", "7", "8"];
// GE cardiac CZT (Discovery NM 530c / MyoSPECT / Alcyone): one row per detector module.
pages.push({ id: "cztFlood", name: "System Uniformity & Artifact Evaluation (CZT)",
  cells: [reading("clusters", "Detectors with clusters bigger than 7 bad pixels"), reading("noise", "Noise level")],
  tables: [
    { id: "modules", label: "Detector modules", rowLabel: "Detector", rows: fixed(MODULES),
      columns: [reading("uniformity", "Uniformity", "%"), reading("central", "Central bad pixels"), reading("primary", "Max cluster, primary area"), reading("secondary", "Max cluster, secondary area"),
        reading("floodPeak", "Peak (Co-57)", "keV"), reading("floodFwhm", "FWHM (Co-57)", "%"),
        calc("floodFail", "Fails a limit (1 = yes)", 'cases(1 "if" {uniformity} > {const.czUniformity} or {central} > {const.czCentral} or {primary} > {const.czPrimary} or {secondary} > {const.czSecondary} or abs({floodPeak} - 122) > {const.czPeak} or {floodFwhm} > {const.czFwhm}, 0 "otherwise")', null, 0),
        reading("ePeak", "Peak (Tc-99m)", "keV"), reading("eFwhm", "FWHM (Tc-99m)", "%"),
        calc("er", "Energy resolution", "{eFwhm} times ({ePeak} - {floodPeak}) / ({const.czTcPeak} - {const.czCoPeak})", "%", 2),
        calc("erFail", "Over limit (1 = yes)", 'cases(1 "if" {er} > {const.czEnergy}, 0 "otherwise")', null, 0)] },
    { id: "setup", label: "Acquisition parameters", rowLabel: "", rows: fixed(["Acquisition"]), columns: [text("matrix", "Matrix"), text("counts", "Counts"), text("isotope", "Isotope"), reading("activity", "Activity", "µCi")] },
    { id: "check", label: "Artifacts", rowLabel: "Result", rows: fixed(["Images appear uniform and free of artifacts."]), columns: [choice("answer", "Yes / No", ["Yes", "No"]), findings(1)] },
  ] });
const cztRatePage = { tables: [
  { id: "points", label: "Count rate series", rowLabel: "Acquisition", rows: fixed(POINTS),
    columns: [reading("activity", "Activity", "mCi"), reading("counts", "Total counts", "kcts"),
      calc("observed", "Observed count rate", "{counts} / {const.czTime}", "kcps", 2), calc("perMci", "Count rate per activity", "{observed} / {activity}", "kcps/mCi", 1)] }] };
const cztSensPage = { tables: [
  { id: "source", label: "System sensitivity", rowLabel: "Source", rows: fixed(["Source"]),
    columns: [reading("prep", "Source preparation time", "h"), reading("activity", "Activity at preparation", "mCi"), reading("start", "Acquisition start", "h"), reading("counts", "Total counts", "kcts"),
      calc("elapsed", "Elapsed", 'cases({start} - {prep} "if" {start} >= {prep}, {start} - {prep} + 24 "otherwise")', "h", 3),
      calc("decayed", "Activity at acquisition", "{activity} times 2^(-{elapsed} times 60 / 360)", "mCi", 3),
      calc("sens", "System sensitivity", "{counts} / ({const.czTime} times {decayed} times 37) times 1000", "cps/MBq", 1)] }] };

{ const flood = pages.find((p) => p.id === "cztFlood"); flood.tables.push(...cztRatePage.tables, ...cztSensPage.tables); }

// GE MBI (Discovery NM 750b): system uniformity by bad pixels, extrinsic bar phantom, extrinsic resolution and registration.
pages.push({ id: "mbiFlood", name: "System Uniformity & Artifact Evaluation (MBI)", tables: [
  setupTable(true),
  { id: "results", label: "Uniformity results", rowLabel: "Detector", rows: fixed(DET.slice(0, 2)),
    columns: [reading("clusters", "No. of BP clusters > 1 pxl"), reading("maxCluster", "Max cluster size of BP"), reading("bp", "No. of BP"), reading("uniformity", "Uniformity", "%")] },
  artifactTable] });
pages.push({ id: "mbiBars", name: "Extrinsic Bar Phantom Test", tables: [
  setupTable(true),
  { id: "bars", label: "Bar phantom", rowLabel: "Bars", rows: fixed(["4 mm", "3.5 mm", "3.18 mm", "2.5 mm"]),
    columns: [choice("d1", "Detector 1", VIS), choice("d2", "Detector 2", VIS), findings(4)] },
  { id: "linearity", label: "Spatial linearity", rowLabel: "Result", rows: fixed(["All visualized line pairs within the bar pattern appear linear."]), columns: [choice("answer", "Pass / Fail", PF), findings(1)] },
  { id: "fwhm", label: "FWHM from the bar pattern", rowLabel: "Detector", rows: fixed(DET.slice(0, 2)),
    columns: [reading("bar", "Bar size", "mm"), reading("profMean", "Mean"), reading("profSd", "Standard Dev."),
      calc("mtf", "MTF", "sqrt((({profSd})^2 - {profMean}) times 2) / {profMean}", null, 3), calc("fwhm", "FWHM", "1.058 times {bar} times sqrt(ln(1 / {mtf}))", "mm", 2)] }] });
pages.push({ id: "mbiRes", test: "mbiRegistration", name: "Extrinsic Spatial Resolution & Registration", tables: [
  { id: "setup", label: "Acquisition parameters", rowLabel: "", rows: fixed(["Acquisition"]), columns: [text("matrix", "Matrix"), text("isotope", "Isotope"), reading("peak", "Peak", "keV"), reading("window", "Window", "%"), reading("activity", "Activity", "µCi"),
      reading("time", "Acq. time", "s"), text("collimator", "Collimator")] },
  { id: "fwhm", label: "FWHM of a point source", rowLabel: "Measurement", rows: fixed(["FWHM 1", "FWHM 2", "FWHM 3", "FWHM 4", "FWHM 5"]),
    columns: [reading("d1", "Detector 1", "px"), reading("d2", "Detector 2", "px"), calc("avg", "Average", "(({d1} + {d2}) / 2) times {data.mbiRes.pixelSize}", "mm", 2)] }],
  cells: [reading("pixelSize", "Pixel size", "mm")] });

// D-SPECT: uniformity indices and the QC jig for sensitivity and energy resolution (the template has no numeric criteria: the physicist marks Pass / Fail).
pages.push({ id: "dsFlood", name: "Uniformity & Artifact Evaluation (D-SPECT)", tables: [
  { id: "setup", label: "Acquisition parameters", rowLabel: "", rows: fixed(["Acquisition"]), columns: [reading("counts", "Counts", "M"), text("isotope", "Isotope"), reading("activity", "Activity", "mCi"), reading("time", "Acq. time", "s")] },
  { id: "indices", label: "Homogeneity", rowLabel: "Index", rows: fixed(["Regional Homogeneity Index", "Global Homogeneity Index", "Effective FOV"]),
    columns: [reading("value", "Result"), choice("answer", "Pass / Fail", PF), findings(3)] },
  artifactTable] });
pages.push({ id: "dsJig", name: "Sensitivity and Energy Resolution (D-SPECT)", tables: [
  { id: "jig", label: "QC jig", rowLabel: "Test", rows: fixed(["Scan sensitivity", "Energy resolution"]),
    columns: [reading("value", "Result"), choice("answer", "Pass / Fail", PF), findings(2)] }] });

// ---- constants -----------------------------------------------------------------------------------------------------
const constantList = constants([
  // Siemens / Philips (V6)
  ["ifCfovInt", 5, "%", "Intrinsic CFOV integral uniformity"], ["ifUfovInt", 6, "%", "Intrinsic UFOV integral uniformity"],
  ["ifCfovDiff", 2.5, "%", "Intrinsic CFOV differential uniformity"], ["ifUfovDiff", 3, "%", "Intrinsic UFOV differential uniformity"],
  ["sfCfovInt", 5, "%", "System CFOV integral uniformity"], ["sfCfovX", 6, "%", "System CFOV X-differential uniformity"],
  ["sfCfovY", 3.5, "%", "System CFOV Y-differential uniformity"], ["sfUfovInt", 4, "%", "System UFOV integral uniformity"],
  // GE (V3): the same limits for the intrinsic and the system flood of every model
  ["geCfovInt", 3, "%", "GE CFOV integral uniformity"], ["geCfovX", 2.1, "%", "GE CFOV X-differential uniformity"], ["geCfovY", 2.1, "%", "GE CFOV Y-differential uniformity"],
  ["geUfovInt", 3.6, "%", "GE UFOV integral uniformity"], ["geUfovX", 2.3, "%", "GE UFOV X-differential uniformity"], ["geUfovY", 2.3, "%", "GE UFOV Y-differential uniformity"],
  // CardioMD and c.cam (V2)
  ["cmUfovInt", 5, "%", "Integral UFOV uniformity"],
  // Digirad: the criteria step with the Daily QC counts
  ["digiLowInt", 6, "%", "Integral uniformity, Daily QC Results (3000 K counts)"], ["digiLowDiff", 4, "%", "Differential uniformity, Daily QC Results"],
  ["digiHighInt", 2, "%", "Integral uniformity, High Count NEMA Results (6000 K counts)"], ["digiHighDiff", 1.5, "%", "Differential uniformity, High Count NEMA Results"],
  ["digiRate", 3.5, "Mcps", "Digirad maximum count rate"],
  // all planar systems
  ["erLimit", 11, "%", "Energy resolution at 140 keV"], ["rateMin", 150, "kcps", "Maximum count rate"], ["sensLimit", 5, "%", "Relative sensitivity between detectors"],
  ["fwhmLimit", 4, "mm", "Intrinsic FWHM from the bar pattern"], ["rodsLimit", 11.1, "mm", "Smallest SPECT rods visible"], ["spheresLimit", 25.4, "mm", "Smallest SPECT spheres visible"],
  ["lmaxMinimum", 90, "Cd/m2", "Minimum of the maximum luminance"], ["lminMaximum", 1.2, "Cd/m2", "Maximum of the minimum luminance"], ["uniformityLimit", 30, "%", "Luminance uniformity limit"],
  // GE cardiac CZT (V2)
  ["czUniformity", 9, "%", "Detector module uniformity"], ["czCentral", 50, "", "Central bad pixels per module"], ["czPrimary", 8, "px", "Max cluster size, primary area"],
  ["czSecondary", 16, "px", "Max cluster size, secondary area"], ["czPeak", 1.5, "keV", "PHA peak, difference from 122 keV"], ["czFwhm", 7.5, "%", "Co-57 FWHM"],
  ["czEnergy", 6.2, "%", "Energy resolution"], ["czCoPeak", 122.1, "keV", "Co-57 peak energy"], ["czTcPeak", 140.5, "keV", "Tc-99m peak energy"], ["czTime", 60, "s", "Acquisition time"],
  ["czRateMin", 370, "kcps", "Maximum count rate"], ["czSensMin", 400, "cps/MBq", "System sensitivity"], ["czClusters", 3, "", "Detectors with clusters bigger than 7 bad pixels"],
  // GE MBI (V1)
  ["mbiClusters", 24, "", "Bad pixel clusters larger than 1 pixel"], ["mbiMaxCluster", 3, "px", "Largest bad pixel cluster"], ["mbiBp", 100, "", "Number of bad pixels"],
  ["mbiUniformity", 5, "%", "Uniformity"], ["mbiFwhm", 5, "mm", "FWHM from the bar pattern"], ["mbiEr", 6.5, "%", "Energy resolution"], ["mbiRes", 5, "mm", "Extrinsic FWHM"],
]);

// ---- tests ---------------------------------------------------------------------------------------------------------
const IFR = "data.intrinsicFlood.results", SFR = "data.systemFlood.results";
const over = (r, c, k) => `max({${r}.${c}}) - {const.${k}}`;
const flood = (r, pairs) => `max(${pairs.map(([c, k]) => over(r, c, k)).join(", ")})`;
const visFail = (path, rows, dets = ["d1", "d2"]) => rows.map((r) => `cases(1 "if" ${dets.map((d) => `{data.${path}.${d}.${r}} = "Not Visualized"`).join(" or ")}, 0 "otherwise")`).join(" + ");
const IF_SIEMENS = flood(IFR, [["cfovInt", "ifCfovInt"], ["ufovInt", "ifUfovInt"], ["cfovDiff", "ifCfovDiff"], ["ufovDiff", "ifUfovDiff"]]);
const SF_SIEMENS = flood(SFR, [["cfovInt", "sfCfovInt"], ["cfovX", "sfCfovX"], ["cfovY", "sfCfovY"], ["ufovInt", "sfUfovInt"]]);
const IF_GE = flood(IFR, [["cfovInt", "geCfovInt"], ["cfovX", "geCfovX"], ["cfovY", "geCfovY"], ["ufovInt", "geUfovInt"], ["ufovX", "geUfovX"], ["ufovY", "geUfovY"]]);
const SF_GE = flood(SFR, [["cfovInt", "geCfovInt"], ["cfovX", "geCfovX"], ["cfovY", "geCfovY"], ["ufovInt", "geUfovInt"], ["ufovX", "geUfovX"], ["ufovY", "geUfovY"]]);
const CRIT_IF_SIEMENS = "CFOV integral ≤ 5 %, UFOV integral ≤ 6 %, CFOV differential ≤ 2.5 %, UFOV differential ≤ 3 % on every detector";
const CRIT_SF_SIEMENS = "CFOV integral ≤ 5 %, CFOV X-differential ≤ 6 %, CFOV Y-differential ≤ 3.5 %, UFOV integral ≤ 4 % on every detector";
const CRIT_GE = "CFOV integral ≤ 3 %, CFOV X and Y differential ≤ 2.1 %, UFOV integral ≤ 3.6 %, UFOV X and Y differential ≤ 2.3 % on every detector";
const NOT_DEDICATED = `not (${IS_DEDICATED})`;
const SPECT = { applies: "{unit.spect}" };

export const tests = [
  test("intrinsicUniformity", "Intrinsic Uniformity", "Intrinsic uniformity", IF_SIEMENS, { unit: "% over limit", max: 0, criteria: CRIT_IF_SIEMENS, reference: REF }),
  test("intrinsicArtifacts", "Intrinsic Uniformity Artifacts", "Intrinsic uniformity", failCount("intrinsicFlood.check.answer", 1), { unit: "failed", decimals: 0, max: 0, criteria: "Images appear uniform and free of artifacts", reference: REF }),
  test("systemUniformity", "System Uniformity", "System uniformity", SF_SIEMENS, { unit: "% over limit", max: 0, criteria: CRIT_SF_SIEMENS, reference: REF }),
  test("systemArtifacts", "System Uniformity Artifacts", "System uniformity", failCount("systemFlood.check.answer", 1), { unit: "failed", decimals: 0, max: 0, criteria: "Images appear uniform and free of artifacts", reference: REF }),
  test("intrinsicBars", "Intrinsic Spatial Resolution (Bar Phantom)", "Intrinsic spatial resolution",
    `${visFail("intrinsicRes.bars", [1, 2])} + ${failCount("intrinsicRes.linearity.answer", 1)}`,
    { unit: "failed", decimals: 0, max: 0, criteria: "The 3.5 mm and 3 mm bars are visualized on every detector and the line pairs appear linear", reference: REF }),
  test("intrinsicFwhm", "Intrinsic Spatial Resolution (FWHM)", "Intrinsic spatial resolution", "max({data.intrinsicRes.fwhm.fwhm})", { unit: "mm", max: "{const.fwhmLimit}", criteria: "FWHM < 4.0 mm on every detector", reference: REF }),
  test("extrinsicRes", "Extrinsic Spatial Resolution", "Extrinsic spatial resolution", visFail("extrinsicRes.rods", [1, 2, 3, 4]),
    { unit: "rods not visualized", decimals: 0, max: 0, criteria: "Planar Jaszczak rods of 7.9 mm and larger visualized on every detector", reference: REF }),
  test("sensitivity", "Sensitivity", "Sensitivity", "abs(1 - {data.sensitivity.det.sens.1} / {data.sensitivity.det.sens.2}) times 100",
    { unit: "%", max: "{const.sensLimit}", criteria: "Sensitivity of the two detectors within 5 % of each other", reference: REF }),
  test("energyRes", "Energy Resolution", "Energy resolution", "max({data.energyRes.results.er})", { unit: "%", max: "{const.erLimit}", criteria: "FWHM ≤ 11.0 % at 140 keV on every detector", reference: REF }),
  test("countRate", "Count Rate Performance", "Count rate performance", "min({data.countRate.rate.peak})", { unit: "kcps", decimals: 0, min: "{const.rateMin}", criteria: "Maximum count rate ≥ 150 kcps on every detector", reference: REF }),
  test("videoDisplay", "Video Display", "Video display",
    `cases(1 "if" {data.monitor.lmax} < {const.lmaxMinimum} or {data.monitor.lmin} > {const.lminMaximum}, 0 "otherwise") + cases(1 "if" {data.monitor.deviation} > {const.uniformityLimit}, 0 "otherwise") + ${failCount("monitor.visual.result", 5)}`,
    { unit: "failed", decimals: 0, max: 0, criteria: "Lmax ≥ 90 Cd/m2, Lmin ≤ 1.2 Cd/m2, uniformity ≤ 30 %, visual items pass", reference: "AAPM TG18" }),
  test("spectUniformity", "SPECT Tomographic Uniformity", "System performance for SPECT", "{data.spect.integral}", { kind: "informational", unit: "%", criteria: "Informational: integral uniformity of the Jaszczak uniform section", reference: REF, ...SPECT }),
  test("spectNoise", "SPECT Root Mean Square Noise", "System performance for SPECT", "{data.spect.rms}", { kind: "informational", unit: "%", criteria: "Informational: RMS noise of the Jaszczak uniform section", reference: REF, ...SPECT }),
  test("spectRods", "SPECT Tomographic Resolution", "System performance for SPECT", "{data.spect.rods}", { unit: "mm", decimals: 1, max: "{const.rodsLimit}", criteria: "Smallest rods visualized ≤ 11.1 mm", reference: REF, ...SPECT }),
  test("spectSpheres", "SPECT Tomographic Contrast", "System performance for SPECT", "{data.spect.spheresSeen}", { unit: "mm", decimals: 1, max: "{const.spheresLimit}", criteria: "Smallest spheres visualized ≤ 25.4 mm", reference: REF, ...SPECT }),
  test("spectArtifacts", "SPECT Artifact Evaluation", "SPECT artifacts", failCount("spect.artifact.answer", 1), { unit: "failed", decimals: 0, max: 0, criteria: "Tomographic slices free of clinically significant artifacts", reference: REF, ...SPECT }),
  test("headAlignment", "Head Alignment Verification", "Head alignment", failCount("spect.alignment.answer", 2), { unit: "failed", decimals: 0, max: 0, criteria: "Sinogram and linogram show adequate head alignment", reference: REF, ...SPECT }),
  test("interlocks", "System Interlocks", "System interlocks", failCount("interlocks.items.answer", INTERLOCKS.length), { unit: "failed", decimals: 0, max: 0, criteria: "Every item passes or is not applicable", reference: REF }),
  test("doseCal", "Dose Calibrator & Counting Systems", "Dose calibrator and counting systems",
    `${failCount("doseCal.calibrator.answer", 3)} + ${failCount("doseCal.well.answer", 3)} + ${failCount("doseCal.uptake.answer", 3)}`,
    { unit: "failed", decimals: 0, max: 0, criteria: "Dose calibrator, well counter and thyroid uptake probe records pass", reference: REF }),
  test("techQc", "Technologist QC Evaluation", "Technologist QC", failCount("techQc.qc.answer", 5), { unit: "failed", decimals: 0, max: 0, criteria: "Physicist's review of the technologist's routine QC", reference: REF }),
  // GE cardiac CZT
  test("czUniformity", "System Uniformity (Detector Modules)", "System uniformity", "mean({data.cztFlood.modules.floodFail}) times count({data.cztFlood.modules.floodFail})",
    { unit: "modules failing", decimals: 0, max: 0, when: IS_CZT, criteria: "Per module: uniformity ≤ 9 %, central bad pixels ≤ 50, clusters ≤ 8 (primary) and ≤ 16 (secondary), peak within 1.5 keV of 122 keV, FWHM ≤ 7.5 %", reference: "GE Discovery NM 530c QC" }),
  test("czArtifacts", "System Uniformity Artifacts", "System uniformity",
    `cases(1 "if" {data.cztFlood.clusters} > {const.czClusters}, 0 "otherwise") + cases(1 "if" {data.cztFlood.noise} > 0, 0 "otherwise") + cases(1 "if" {data.cztFlood.check.answer.1} = "No", 0 "otherwise")`,
    { unit: "failed", decimals: 0, max: 0, when: IS_CZT, criteria: "At most 3 detectors with clusters bigger than 7 bad pixels, noise level 0, images uniform", reference: "GE Discovery NM 530c QC" }),
  test("czEnergy", "Energy Resolution (Detector Modules)", "Energy resolution", "mean({data.cztFlood.modules.erFail}) times count({data.cztFlood.modules.erFail})",
    { unit: "modules over limit", decimals: 0, max: 0, when: IS_CZT, criteria: "Energy resolution ≤ 6.2 % on every module", reference: "GE Discovery NM 530c QC" }),
  test("czCountRate", "Count Rate Performance", "Count rate performance", "max({data.cztFlood.points.observed})",
    { unit: "kcps", decimals: 1, min: "{const.czRateMin}", when: IS_CZT, criteria: "Maximum observed count rate ≥ 370 kcps (20 % window)", reference: "GE Discovery NM 530c QC" }),
  test("czSensitivity", "Sensitivity", "Sensitivity", "{data.cztFlood.source.sens.1}",
    { unit: "cps/MBq", decimals: 1, min: "{const.czSensMin}", when: IS_CZT, criteria: "System sensitivity above 400 cps/MBq", reference: "GE Discovery NM 530c QC" }),
  // GE MBI
  test("mbiUniformity", "System Uniformity", "System uniformity",
    flood("data.mbiFlood.results", [["clusters", "mbiClusters"], ["maxCluster", "mbiMaxCluster"], ["bp", "mbiBp"], ["uniformity", "mbiUniformity"]]),
    { unit: "over limit", max: 0, when: IS_MBI, criteria: "Bad pixel clusters ≤ 24, largest cluster ≤ 3, bad pixels ≤ 100, uniformity ≤ 5 % on every detector", reference: "GE Discovery NM 750b acceptance" }),
  test("mbiArtifacts", "System Uniformity Artifacts", "System uniformity", failCount("mbiFlood.check.answer", 1), { unit: "failed", decimals: 0, max: 0, when: IS_MBI, criteria: "Images appear uniform and free of artifacts" }),
  test("mbiBars", "Extrinsic Spatial Resolution (Bar Phantom)", "Extrinsic spatial resolution",
    `${visFail("mbiBars.bars", [1, 2, 3])} + ${failCount("mbiBars.linearity.answer", 1)}`,
    { unit: "failed", decimals: 0, max: 0, when: IS_MBI, criteria: "The 4, 3.5 and 3.18 mm bars are visualized on both detectors and the line pairs appear linear" }),
  test("mbiFwhm", "Extrinsic Spatial Resolution (FWHM)", "Extrinsic spatial resolution", "max({data.mbiBars.fwhm.fwhm})", { unit: "mm", max: "{const.mbiFwhm}", when: IS_MBI, criteria: "FWHM < 5.0 mm on both detectors" }),
  test("mbiRegistration", "Extrinsic Spatial Resolution and Registration", "Extrinsic spatial resolution", "mean({data.mbiRes.fwhm.avg})", { unit: "mm", max: "{const.mbiRes}", when: IS_MBI, criteria: "Average point source FWHM < 5 mm" }),
  // D-SPECT
  test("dsUniformity", "Uniformity", "Uniformity", failCount("dsFlood.indices.answer", 3), { unit: "failed", decimals: 0, max: 0, when: IS_DSPECT, criteria: "Regional and global homogeneity indices and effective FOV marked Pass by the physicist" }),
  test("dsArtifacts", "Uniformity Artifacts", "Uniformity", failCount("dsFlood.check.answer", 1), { unit: "failed", decimals: 0, max: 0, when: IS_DSPECT, criteria: "Images appear uniform and free of artifacts" }),
  test("dsSensitivity", "Sensitivity (QC Jig)", "Sensitivity", failCount("dsJig.jig.answer", 1), { unit: "failed", decimals: 0, max: 0, when: IS_DSPECT, criteria: "Scan sensitivity marked Pass by the physicist against the manufacturer's value" }),
  test("dsEnergy", "Energy Resolution (QC Jig)", "Energy resolution", `cases(1 "if" {data.dsJig.jig.answer.2} = "Fail", 0 "otherwise")`, { unit: "failed", decimals: 0, max: 0, when: IS_DSPECT, criteria: "Energy resolution marked Pass by the physicist against the manufacturer's value" }),
];

// The 2025 GE workbooks' count rate series and 10 cm in air sensitivity, and a second display. Each is judged only when its table has readings.
const insertAfter = (id, t) => tests.splice(tests.findIndex((x) => x.id === id) + 1, 0, t);
insertAfter("countRate", test("countRateSeries", "Count Rate Performance (Copper Series)", "Count rate performance", "min(max({data.countRate.series.d1}), max({data.countRate.series.d2}))",
  { unit: "kcps", decimals: 0, min: "{const.rateMin}", criteria: "Maximum count rate over the copper series ≥ 150 kcps on every detector", reference: REF }));
insertAfter("sensitivity", test("sensitivityAir", "Sensitivity (10 cm in Air)", "Sensitivity", "abs(1 - {data.sensitivity.air.sens.1} / {data.sensitivity.air.sens.2}) times 100",
  { unit: "%", max: "{const.sensLimit}", criteria: "Sensitivity of the two detectors 10 cm in air within 5 % of each other", reference: REF }));
{ const vd = tests.find((t) => t.id === "videoDisplay");
  insertAfter("videoDisplay", { ...vd, id: "videoDisplayRight", name: "Video Display (Right)", formula: vd.formula.replaceAll("data.monitor.", "data.monitor2.") }); }

// The dedicated systems' tests sit next to their planar counterparts (the summary page lists the tests in this order).
{ const ORDER = ["intrinsicUniformity", "intrinsicArtifacts", "systemUniformity", "systemArtifacts", "czUniformity", "czArtifacts", "mbiUniformity", "mbiArtifacts", "dsUniformity", "dsArtifacts",
    "intrinsicBars", "intrinsicFwhm", "extrinsicRes", "mbiBars", "mbiFwhm", "mbiRegistration", "sensitivity", "sensitivityAir", "czSensitivity", "dsSensitivity",
    "energyRes", "czEnergy", "dsEnergy", "countRate", "countRateSeries", "czCountRate", "videoDisplay", "videoDisplayRight",
    "spectUniformity", "spectNoise", "spectRods", "spectSpheres", "spectArtifacts", "headAlignment", "interlocks", "doseCal", "techQc"];
  if (ORDER.length !== tests.length || tests.some((t) => !ORDER.includes(t.id))) throw new Error("test order out of step with the tests");
  tests.sort((a, b) => ORDER.indexOf(a.id) - ORDER.indexOf(b.id)); }

// Siemens and Philips energy resolution: the full width at half maximum of the 16-point spectrum, from the interpolated half-maximum
// crossings of the rising and falling edges, over the 140 keV reference peak (the Excel's SMALL / LARGE / SLOPE / INTERCEPT steps).
const SPECTRUM_ER = "max({data.energyRes.er1}, {data.energyRes.er2})";
const ER_DIRECT = tests.find((t) => t.id === "energyRes").formula;

// ---- walkthroughs ----------------------------------------------------------------------------------------------------
const FLOOD_STEPS = (src) => [`Acquire a ${src} flood of 10 million counts at 256 x 256 on each detector.`, "Run the camera's uniformity analysis for the CFOV and UFOV and enter the integral and differential values in percent.", "Review the flood image for artifacts and answer Pass or Fail."];
const wt = {
  intrinsicUniformity: ["Check the intrinsic integral and differential uniformity of every detector.", ["Remove the collimators and acquire a Tc-99m point source flood (10 million counts).", ...FLOOD_STEPS("Tc-99m").slice(1)]],
  intrinsicArtifacts: ["Look for artifacts in the intrinsic flood images.", ["Review each intrinsic flood image at a narrow window.", "Answer Fail if any non-uniformity, bands, hot or cold spots are visible."]],
  systemUniformity: ["Check the uniformity of each detector with its collimator on.", ["Mount the collimator and acquire a Co-57 sheet source flood (10 million counts).", ...FLOOD_STEPS("Co-57").slice(1)]],
  systemArtifacts: ["Look for artifacts in the system flood images.", ["Review each flood image for collimator damage or detector problems.", "Answer Pass or Fail."]],
  intrinsicBars: ["Image the 4 quadrant bar phantom on the intrinsic detector and judge the bars.", ["Place the bar phantom on the detector and acquire 5 million counts at 512 x 512.", "For each detector choose Visualized or Not Visualized for each bar size.", "Check the line pairs look straight and answer Pass or Fail for linearity."]],
  intrinsicFwhm: ["Measure the intrinsic resolution from the bar pattern.", ["Draw a profile through the bars of one size and read the mean and standard deviation.", "Enter the bar size, mean and standard deviation; MTF and FWHM are calculated."]],
  extrinsicRes: ["Image the planar Jaszczak rods with the collimator on.", ["Place the planar Jaszczak phantom on the collimator and acquire 600 K counts.", "For each detector choose which rod sizes are visualized."]],
  sensitivity: ["Compare the sensitivity of the detectors.", ["Draw a Tc-99m dose in a Petri dish, assay it, and acquire 60 s on each detector with the collimator on.", "Enter the time of draw, the assayed and residual activity in µCi, and each detector's start time (24 h clock, hours) and counts."]],
  energyRes: ["Measure the energy resolution at 140 keV.", ["Acquire a Tc-99m spectrum without the collimator, or use the camera's energy resolution tool.", "Enter the measured peak (keV) and the energy resolution (FWHM over peak) in percent for each detector."]],
  countRateSeries: ["Measure the count rate with copper attenuators.", ["Place 0 to 15 copper plates over the source and record each detector's count rate in kcps.", "The maximum of each series is the result."]],
  sensitivityAir: ["Compare the sensitivity of the detectors 10 cm in air.", ["Repeat the sensitivity acquisition with the source 10 cm in air; enter each detector's start time and counts."]],
  videoDisplayRight: ["Check the second display with the SMPTE pattern.", ["Measure the luminance of each SMPTE step and the five uniformity patches on the second monitor.", "Check the 95 % and 5 % patches, distortion, tearing and focus."]],
  countRate: ["Measure the maximum count rate.", ["Place the source and acquire with the fast Tc-99m window.", "Enter the maximum count rate of each detector in kcps."]],
  videoDisplay: ["Check the display with the SMPTE pattern.", ["Measure the luminance of each SMPTE step and the five uniformity patches with the photometer.", "Check the 95 % and 5 % patches, distortion, tearing and focus."]],
  spectUniformity: ["Record the tomographic uniformity of the Jaszczak phantom.", ["Reconstruct the uniform section (summed slices) and read the max, min, mean and standard deviation of the pixels.", "Integral uniformity and RMS noise are calculated."]],
  spectNoise: ["Record the tomographic noise.", ["The standard deviation and mean pixel entered for the uniform section give the RMS noise."]],
  spectRods: ["Find the smallest rods you can see in the Jaszczak rod section.", ["Sum the slices through the rods and enter the diameter (mm) of the smallest rods visualized."]],
  spectSpheres: ["Find the smallest spheres you can see in the Jaszczak sphere section.", ["Enter the diameter of the smallest sphere visualized and the min pixel of each sphere with the background mean to get the % contrast."]],
  spectArtifacts: ["Review the tomographic slices for artifacts.", ["Page through the slices, looking for ring artifacts in particular.", "Answer Pass or Fail."]],
  headAlignment: ["Check the mechanical head alignment.", ["Review the sinogram and linogram of the point source SPECT acquisition.", "Answer Pass or Fail (N/A for a single-head or static system)."]],
  interlocks: ["Check the system interlocks and mechanical safety items.", ["Walk through each item with the technologist.", "Choose Pass, Fail or N/A; any Fail fails the test."]],
  doseCal: ["Record the dose calibrator, well counter and uptake probe test results.", ["Enter the test date and result of each test from the facility's records (or from the evaluation).", "Any Fail fails the test."]],
  techQc: ["Review the technologist's QC records.", ["Enter the test frequency, the date last performed and Pass or Fail.", "Write the dates reviewed and any missing QC."]],
  czUniformity: ["Check each CZT detector module with the Co-57 flood and the QC results.", ["Take the module values from the technologist's daily QC or run the flood (10 million counts).", "Enter uniformity, central bad pixels, cluster sizes, peak and FWHM for every module."]],
  czArtifacts: ["Count the detectors with clusters and review the image.", ["Enter the number of detectors with clusters bigger than 7 bad pixels and the noise level.", "Answer whether the images appear uniform."]],
  czEnergy: ["Calculate the energy resolution of each module.", ["Enter the Tc-99m peak and FWHM of each module; the Co-57 peak corrects the gain."]],
  czCountRate: ["Measure the count rate with a decaying source.", ["Acquire 60 s with decreasing activity (weak source plus strong source).", "Enter the activity and total counts of each acquisition."]],
  czSensitivity: ["Measure the system sensitivity with a point source.", ["Place a 1 mCi Tc-99m source at the focal point and acquire 60 s.", "Enter the preparation time, the activity, the start time and the total counts."]],
  mbiUniformity: ["Check bad pixels and uniformity with the Co-57 flood.", ["Acquire the flood and enter the bad pixel counts and uniformity for each detector."]],
  mbiArtifacts: ["Review the MBI flood for artifacts.", ["Answer Pass or Fail."]],
  mbiBars: ["Image the bar phantom with Co-57 and judge the bars.", ["Choose Visualized or Not Visualized per detector and bar size.", "Enter the profile mean and standard deviation for the FWHM."]],
  mbiFwhm: ["Measure the resolution from the bar pattern.", ["Enter the bar size, mean and standard deviation of each detector."]],
  mbiRegistration: ["Measure the resolution and registration with a point source.", ["Acquire a capillary point source and measure five FWHM values in pixels on each detector.", "Enter the pixel size; the average FWHM is calculated in mm."]],
  dsUniformity: ["Record the D-SPECT uniformity analysis.", ["Enter the regional and global homogeneity indices and effective FOV from the flood analysis.", "Mark Pass or Fail against the manufacturer's values."]],
  dsArtifacts: ["Review the D-SPECT flood for artifacts.", ["Answer Pass or Fail."]],
  dsSensitivity: ["Record the scan sensitivity from the QC jig.", ["Enter the scan sensitivity and mark Pass or Fail against the manufacturer's value."]],
  dsEnergy: ["Record the energy resolution from the QC jig.", ["Enter the energy resolution and mark Pass or Fail against the manufacturer's value."]],
};
for (const t of tests) { const [purpose, steps] = wt[t.id]; t.walkthrough = { purpose, steps }; }

// ---- layers ----------------------------------------------------------------------------------------------------------
const PLANAR = ["sensitivityAir", "countRateSeries", "intrinsicUniformity", "intrinsicArtifacts", "systemUniformity", "systemArtifacts", "intrinsicBars", "intrinsicFwhm", "extrinsicRes", "sensitivity", "energyRes", "countRate"];
const PLANAR_PAGES = ["intrinsicFlood", "systemFlood", "intrinsicRes", "extrinsicRes", "sensitivity", "energyRes", "countRate"];
const SPECT_TESTS = ["spectUniformity", "spectNoise", "spectRods", "spectSpheres", "spectArtifacts"];
const rm = (ids) => ids.map((id) => ({ op: "remove", id }));
const rmPages = (ids) => ids.map((id) => ({ op: "removePage", id }));
const patch = (id, set) => ({ op: "patch", id, set });

const patchPage = (id, set) => ({ op: "patchPage", id, set });
const okPatch = (page, pairs) => patchPage(page, { tables: { results: { columns: { ok: { formula: withinFormula(pairs) } } } } });
const GE_PAIRS = (p) => [["cfovInt", "geCfovInt"], ["cfovX", "geCfovX"], ["cfovY", "geCfovY"], ["ufovInt", "geUfovInt"], ["ufovX", "geUfovX"], ["ufovY", "geUfovY"]];
const geLayer = { make: "GE", note: "GE (V3): six uniformity metrics per detector with GE's limits; the 4 / 3.5 / 3.18 / 2.5 mm bar phantom judged at 3 mm", ops: [
  patch("intrinsicUniformity", { formula: IF_GE, criteria: CRIT_GE }),
  patch("systemUniformity", { formula: SF_GE, criteria: CRIT_GE }),
  okPatch("intrinsicFlood", GE_PAIRS()), okPatch("systemFlood", GE_PAIRS()),
  patchPage("intrinsicRes", { tables: { bars: { rows: { labels: GE_BAR_SIZES } } } }),
  patch("intrinsicBars", { formula: `${visFail("intrinsicRes.bars", [1, 2, 3])} + ${failCount("intrinsicRes.linearity.answer", 1)}`,
    criteria: "The 4, 3.5 and 3.18 mm bars (3 mm and larger) are visualized on every detector and the line pairs appear linear" }),
] };
const cardioLayers = [["Philips", "CardioMD"], ["Siemens", "c.cam"]].map(([make, model]) => ({ make, model, note: "CardioMD / c.cam (V2): integral UFOV uniformity only, limit 5 %", ops: [
  patch("intrinsicUniformity", { formula: `max({${IFR}.ufovInt}) - {const.cmUfovInt}`, criteria: "UFOV integral ≤ 5 % on every detector" }),
  patch("systemUniformity", { formula: `max({${SFR}.ufovInt}) - {const.cmUfovInt}`, criteria: "UFOV integral ≤ 5 % on every detector" }),
  okPatch("intrinsicFlood", [["ufovInt", "cmUfovInt"]]), okPatch("systemFlood", [["ufovInt", "cmUfovInt"]]),
] }));

// Digirad (V2): a flood under the collimator with integral and differential uniformity whose limits depend on the Daily QC counts; three detectors.
const DQ = '{data.systemFlood.setup.mode.1} = "High Count NEMA Results"';
const digiLimit = (hi, lo) => `cases({const.${hi}} "if" ${DQ}, {const.${lo}} "otherwise")`;
const digiradLayer = { make: "Digirad", note: "Digirad CZT/Cardius (V2): three detectors, flood limits step with the Daily QC counts, energy resolution and count rate limits",
  ops: [...rm(["intrinsicUniformity", "intrinsicArtifacts", "intrinsicBars", "intrinsicFwhm", "extrinsicRes"]), ...rmPages(["intrinsicFlood", "intrinsicRes", "extrinsicRes"]),
    patch("systemUniformity", { formula: `max(max({${SFR}.ufovInt}) - ${digiLimit("digiHighInt", "digiLowInt")}, max({${SFR}.ufovDiff}) - ${digiLimit("digiHighDiff", "digiLowDiff")})`,
      criteria: "Integral and differential uniformity within the limits of the chosen criteria (Daily QC Results 6 % / 4 %, High Count NEMA Results 2 % / 1.5 %) on every detector" }),
    patch("sensitivity", { formula: "max(abs(1 - {data.sensitivity.det.sens.1} / {data.sensitivity.det.sens.2}), abs(1 - {data.sensitivity.det.sens.2} / {data.sensitivity.det.sens.3}), abs(1 - {data.sensitivity.det.sens.1} / {data.sensitivity.det.sens.3})) times 100",
      criteria: "Sensitivity of the three detectors within 5 % of each other" }),
    patch("countRate", { limits: { min: "{const.digiRate}" }, criteria: "Maximum count rate ≥ 3.5 on every detector", resultUnit: "Mcps", decimals: 2 }),
    okPatch("systemFlood", [["ufovInt", `cases({const.digiHighInt} "if" ${DQ}, {const.digiLowInt} "otherwise")`], ["ufovDiff", `cases({const.digiHighDiff} "if" ${DQ}, {const.digiLowDiff} "otherwise")`]]),
  ] };

// GE cardiac CZT (V2): module-based tests replace the planar ones.
const cztOps = [...rm([...PLANAR, "headAlignment"]), ...rmPages(PLANAR_PAGES)];
const cztLayers = CZT_MODELS.map((model) => ({ make: "GE", model, note: "GE cardiac CZT (V2): detector module uniformity, energy resolution, count rate and sensitivity", ops: cztOps }));
// GE MBI (V1): bad pixel uniformity, extrinsic bar phantom, extrinsic resolution and registration.
const mbiOps = [...rm(["intrinsicUniformity", "intrinsicArtifacts", "systemUniformity", "systemArtifacts", "intrinsicBars", "intrinsicFwhm", "extrinsicRes", "countRate", "countRateSeries", ...SPECT_TESTS, "headAlignment"]),
  ...rmPages(["intrinsicFlood", "systemFlood", "intrinsicRes", "extrinsicRes", "countRate", "spect"]),
  patch("energyRes", { limits: { max: "{const.mbiEr}" }, criteria: "FWHM ≤ 6.5 % at 140 keV on both detectors" })];
const mbiLayers = MBI_MODELS.map((model) => ({ make: "GE", model, note: "GE MBI (V1): breast-dedicated CZT camera", ops: mbiOps }));
// D-SPECT (V1): uniformity indices and QC jig tests.
const dspectLayers = DSPECT_MODELS.map((model) => ({ make: "Spectrum Dynamics", model, note: "D-SPECT (V1): no planar tests; uniformity indices and the QC jig",
  ops: [...rm([...PLANAR, "headAlignment"]), ...rmPages([...PLANAR_PAGES])] }));

const spectrumLayers = ["Siemens", "Philips"].map((make) => ({ make, note: "Siemens and Philips (V6): energy resolution from the 16-point spectrum, interpolated at half maximum", ops: [
  patch("energyRes", { formula: SPECTRUM_ER }),
] }));
// CardioMD and c.cam enter the peak and the energy resolution directly.
for (const l of cardioLayers) l.ops.push(patch("energyRes", { formula: ER_DIRECT }));

const overrides = [...spectrumLayers, geLayer, ...cardioLayers, digiradLayer, ...cztLayers, ...mbiLayers, ...dspectLayers];

writeSuite({ dir: here, file: "nm-gamma-camera.olympus-suite.json", modality: "Nuclear Medicine (Gamma Camera)", name: "Gamma Camera",
  description: "Annual gamma camera, SPECT and SPECT/CT physics evaluation (ACR Nuclear Medicine Accreditation Program, AAPM Report 177)",
  changeNote: "From the practice's Gamma Camera templates: Siemens and Philips V6 (base), GE V3, CardioMD or c.cam V2, Digirad CZT V2, GE Cardiac CZT V2, GE MBI V1 and DSPECT V1.",
  definition: { equipment: ["Co-57 sheet source and Tc-99m point source / syringe", "4 quadrant bar phantom", "Planar and flangeless Jaszczak phantoms", "Dose calibrator", "Photometer and SMPTE pattern"],
    generalNotes: ["Built from the practice's Gamma Camera templates (Siemens and Philips V6 is the base; other makes and models patch it)."],
    constants: constantList, pages, tests, overrides } });
