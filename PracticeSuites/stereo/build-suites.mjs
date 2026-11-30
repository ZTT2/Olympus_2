// Builds the Mammography (Stereotactic) suite from the practice's Stereotactic Breast Biopsy Excel templates:
//   Stereo Template (Hologic Affirm Upright) V10 Jan 2026   - the base suite
//   Stereo Template (Hologic Affirm Prone Biopsy) V1 Feb 2025 - a model layer on the base
//   Stereo Template (GE Serena) V3 Jan 2026                  - a make layer on the base
// Run: node build-suites.mjs. Writes stereo.olympus-suite.json next to this file (one suite, two layers: see PracticeSuites/README.md).
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reading as kitReading, calc, choice, textCol, fixed, constants, writeSuite } from "../common/suite-kit.mjs";
import { DCF } from "./dcf-tables.mjs";

// A page reading column takes no decimals (what is typed is what is stored), so the trailing decimals argument of the rest of the file is dropped here.
const reading = (id, label, unit, defaults) => kitReading(id, label, unit, defaults);

const here = dirname(fileURLToPath(import.meta.url));
const findings = (n) => reading("findings", "Findings noted", "", Array(n).fill(0));
const ANSWERS = ["Pass", "Fail", "N/A"];
const GE = '{unit.make} = "GE HealthCare" or {unit.make} = "GE"';

// ---- Dose conversion factor tables ------------------------------------------------------------------------------
// The Excel's VBA BILINTERP(Table, kVp, HVL) looks the factor up in a table of HVL by kVp. The formula language has no table lookup and a
// formula holds 2000 characters at most, so each table is replaced by a cubic polynomial in (kVp, HVL) fitted to it by least squares
// (largest error against the table is logged below; the tables themselves are integers). Outside the table's kVp and HVL range the
// formula divides by zero, so the test is Incomplete (the Excel prints "kVp not within table extents").
const sig = (x) => Number(x.toPrecision(6));
const solve = (A, y) => { const n = A[0].length, M = Array.from({ length: n }, (_, i) => [...Array.from({ length: n }, (_, j) => A.reduce((s, r) => s + r[i] * r[j], 0)), A.reduce((s, r, q) => s + r[i] * y[q], 0)]);
  for (let i = 0; i < n; i++) { let p = i; for (let r = i + 1; r < n; r++) if (Math.abs(M[r][i]) > Math.abs(M[p][i])) p = r; [M[i], M[p]] = [M[p], M[i]];
    for (let r = 0; r < n; r++) if (r !== i) { const f = M[r][i] / M[i][i]; for (let c = i; c <= n; c++) M[r][c] -= f * M[i][c]; } }
  return M.map((r, i) => r[n] / r[i]); };
const polyFit = (name, t, deg = 3) => {
  const { kvp, hvl, v } = t;
  const kc = (kvp[0] + kvp.at(-1)) / 2, hc = (hvl[0] + hvl.at(-1)) / 2, ks = (kvp.at(-1) - kvp[0]) / 2, hs = (hvl.at(-1) - hvl[0]) / 2;
  const terms = []; for (let i = 0; i <= deg; i++) for (let j = 0; j <= deg - i; j++) terms.push([i, j]);
  const A = [], y = [];
  hvl.forEach((h, r) => kvp.forEach((k, c) => { A.push(terms.map(([i, j]) => ((k - kc) / ks) ** i * ((h - hc) / hs) ** j)); y.push(v[r][c]); }));
  const coef = solve(A, y).map((c, q) => sig(c / ks ** terms[q][0] / hs ** terms[q][1]));
  const f = (k, h) => terms.reduce((s, [i, j], q) => s + coef[q] * (k - kc) ** i * (h - hc) ** j, 0);
  let worst = 0; hvl.forEach((h, r) => kvp.forEach((k, c) => { worst = Math.max(worst, Math.abs(f(k, h) / v[r][c] - 1)); }));
  console.log(`dose conversion factor table ${name}: cubic fit, largest error ${(worst * 100).toFixed(2)}%`);
  return { kvp, hvl, kc: sig(kc), hc: sig(hc), terms, coef };
};
const poly = (p, k, h) => {
  const pw = (x, c, e) => e === 0 ? null : e === 1 ? `(${x} - ${c})` : `(${x} - ${c})^${e}`;
  let e = "";
  p.terms.forEach(([i, j], q) => { const c = p.coef[q]; if (!c) return;
    const f = [pw(k, p.kc, i), pw(h, p.hc, j)].filter(Boolean);
    e += `${e ? (c < 0 ? " - " : " + ") : (c < 0 ? "-" : "")}${Math.abs(c)}${f.length ? " times " + f.join(" times ") : ""}`; });
  const inRange = `${k} >= ${p.kvp[0]} and ${k} <= ${p.kvp.at(-1)} and ${h} >= ${p.hvl[0]} and ${h} <= ${p.hvl.at(-1)}`;
  return `(${e}) / cases(1 "if" ${inRange}, 0 "otherwise")`;
};
const FIT = Object.fromEntries(Object.entries(DCF).map(([n, t]) => [n, polyFit(n, t)]));
const bilinear = (name, k, h) => poly(FIT[name], k, h);

// ---- Checklists ----
const ASSEMBLY = [
  "Free-standing unit is mechanically stable.",
  "All moving parts move smoothly, without obstructions to motion.",
  "All locks and detents work properly.",
  "Image receptor holder assembly is free from vibrations.",
  "Image receptor is held securely by assembly in any orientation.",
  "Compressed breast thickness scale accurate to ± 5 mm, reproducible to ± 2 mm.",
  "Patient or operator is not exposed to sharp or rough edges, or other hazards.",
  "Operator technique control charts are posted.",
  "Operator protected during exposure by adequate radiation shielding.",
  "Needle holder and needle guides adequately support needle.",
  "Autodecompression can be overridden to maintain compression (and status displayed).",
  "Manual emergency compression release can be activated in the event of a power failure.",
];
const fails = (page, table, n, bad = "Fail", col = "answer") => Array.from({ length: n }, (_, i) =>
  `cases(1 "if" {data.${page}.${table}.${col}.${i + 1}} = "${bad}", 0 "otherwise")`).join(" + ");

// Hologic Affirm technologist QC tasks (the Tech QC sheet) and GE's thirteen.
const QC_HOLOGIC = [["qcLocalization", "Localization Accuracy Test (QAS Test)"], ["qcPhantom", "Phantom Image Quality Test"],
  ["qcHardcopy", "Hardcopy Output Quality Test"], ["qcVisual", "Visual Checklist"], ["qcCompression", "Compression"],
  ["qcRepeat", "Repeat Analysis"], ["qcGeometry", "Geometry Calibration"]];
const QC_GE = [["geQcPrinter", "DICOM Printer Quality Control"], ["geQcViewbox", "Viewboxes and Viewing Conditions"], ["geQcArtifact", "Artifact Evaluation"],
  ["geQcSnr", "Signal-To-Noise and Contrast-To-Noise Measurements"], ["geQcPhantom", "Phantom Image Quality Evaluation"],
  ["geQcFlatField", "Detector Flat-Field Calibration"], ["geQcThickness", "Compression Thickness Indicator"], ["geQcVisual", "Visual Checklist"],
  ["geQcRepeat", "Repeat/Reject Analysis"], ["geQcCompression", "Compression"], ["geQcGeometry", "Geometry Calibration (Tomosynthesis Option)"],
  ["geQcWorkstation", "Diagnostic Review Workstation QC"], ["geQcMobile", "Mobile Unit Quality Control"]];

// ---- Pages ----
const STATIONS = { labels: [25, 26, 28, 29, 32, 38, 45], tf: ["W/Rh", "W/Al", "W/Rh", "W/Al", "W/Rh", "W/Al", "W/Cu"], mas: [116, 58, 115.5, 58, 116, 58, 50] };
const TF = ["W/Rh", "W/Ag", "W/Al", "W/Cu", "Mo/Mo", "Rh/Ag", "Mo/Cu", "Rh/Cu"];
const m = (n) => `{m${n}}`;
const AVG = `cases(${m(1)} "if" {reps} = 1, mean(${m(1)}, ${m(2)}) "if" {reps} = 2, mean(${m(1)}, ${m(2)}, ${m(3)}) "if" {reps} = 3, mean(${m(1)}, ${m(2)}, ${m(3)}, ${m(4)}) "otherwise")`;
const COV = `cases(0 "if" {reps} < 2, sd(${m(1)}, ${m(2)}) / {avg} times 100 "if" {reps} = 2, sd(${m(1)}, ${m(2)}, ${m(3)}) / {avg} times 100 "if" {reps} = 3, `
  + `sd(${m(1)}, ${m(2)}, ${m(3)}, ${m(4)}) / {avg} times 100 "otherwise")`;
const geometry = ["Left", "Right", "Anterior", "Chest wall"];

const phantomCols = (dbt) => [textCol("date", "Date"), reading("kvp", "kVp", "kV"), reading("mas", "mAs", "mAs"), reading("agd", "AGD displayed", "mGy"),
  reading("step", "Exposure compensation step"), reading("ei", "Exposure index"), ...(dbt ? [reading("slice", "Image slice number")] : []),
  reading("zoom", "Zoom"), reading("ww", "Window width"), reading("wl", "Window level"),
  reading("fibers", "Fibers seen", "", null, 1), reading("specks", "Speck groups seen", "", null, 1), reading("masses", "Masses seen", "", null, 1), textCol("comments", "Comments")];

const setupCols = (tf) => [...(tf ? [choice("tf", "Target / filter", tf.items, [tf.def])] : []), reading("kvp", "kVp setting", "kV"), reading("manMas", "Manual mAs setting", "mAs"),
  reading("hvl", "HVL", "mm Al", null, 3), reading("expMr", "Manual exposure", "mR", null, 1), textCol("mode", "AEC mode and position")];
const expTable = (id, label) => ({ id, label, rowLabel: "Exposure", rows: fixed(["Exposure #1", "Exposure #2", "Exposure #3", "Exposure #4"]),
  columns: [reading("mas", "mAs", "mAs", null, 1), reading("agd", "AGD displayed", "mGy", null, 2)] });
const bee = (id, name, tf) => ({ id, name, tables: [
  { id: "setup", label: "System and manual settings", rowLabel: "", rows: fixed(["Setup"]), columns: setupCols(tf) },
  expTable("exposures", "Breast entrance exposure and AEC reproducibility")] });

const pages = () => [
  { id: "assembly", name: "Unit Assembly Evaluation", test: "assembly", tables: [
    { id: "items", label: "Assembly checks", rowLabel: "Check", rows: fixed(ASSEMBLY),
      columns: [choice("answer", "Pass / Fail", ANSWERS, ASSEMBLY.map(() => "Pass")), findings(ASSEMBLY.length)] }] },
  { id: "setup", name: "Equipment and Techniques", tables: [
    { id: "components", label: "Facility equipment", rowLabel: "Component", rows: fixed(["X-Ray Tube", "Detector", "Printer"]),
      columns: [textCol("make", "Manufacturer"), textCol("model", "Model"), textCol("serial", "Serial no."), reading("entered", "Entered", "", [0, 0, 0])] },
    ...["Fatty", "50% Fatty - 50% Dense", "Dense"].map((b, i) => ({ id: ["fatty", "mixed", "dense"][i], label: `Phototimer technique chart: ${b} breast`,
      rowLabel: "Compressed breast thickness", rows: fixed(["< 3 cm", "3 to 5 cm", "5 to 7 cm", "> 7 cm"]),
      columns: [textCol("target", "Target"), textCol("filter", "Filter"), reading("kvp", "kVp", "kV", [0, 0, 0, 0]), reading("density", "Density", "", [0, 0, 0, 0])] })),
  ] },
  { id: "collimation", name: "Collimation", tables: [
    { id: "light", label: "X-ray field to light field coincidence", rowLabel: "Edge", rows: fixed(geometry),
      columns: [reading("lf", "Physical measurement", "mm"), reading("fg", "f(geom)", "", [1.038, 1.038, 1.038, 1.038], 3), reading("sid", "SID", "cm", [70, 70, 70, 70]),
        calc("corr", "Corrected deviation", "{lf} times {fg}", "mm", 3)] },
    { id: "receptor", label: "X-ray field to image receptor alignment", rowLabel: "Edge", rows: fixed(geometry),
      columns: [reading("meas", "Measured deviation", "mm"), reading("fermf", "f(ERMF)", "", [1.035, 1.035, 1.035, 1.035], 3), calc("corr", "f(ERMF) corrected", "{meas} times {fermf}", "mm", 3)] },
    { id: "window", label: "Biopsy window", rowLabel: "", rows: fixed(["Biopsy window generally centered over digital image receptor"]),
      columns: [choice("answer", "Pass / Fail", ["Pass", "Fail"], ["Pass"]), findings(1)] },
  ] },
  { id: "resolution", name: "System Limiting Spatial Resolution", tables: [
    { id: "res", label: "Limiting resolution", rowLabel: "Mode", rows: fixed(["Flat field conventional", "Tomosynthesis"]),
      columns: [reading("fs", "Nominal focal spot", "mm", [0.3, 0.3]), choice("tf", "Filter", ["Rh", "Ag", "Al", "Mo", "Cu"], ["Rh", "Al"]),
        reading("kvp", "kVp", "kV"), reading("mas", "mAs", "mAs"),
        reading("par", "Bars parallel to AC axis", "lp/mm", null, 1), reading("perp", "Bars perpendicular to AC axis", "lp/mm", null, 1)] },
    { id: "prev", label: "Previous data", rowLabel: "Mode", rows: fixed(["Flat field conventional", "Tomosynthesis"]),
      columns: [reading("kvp", "kVp", "kV"), reading("mas", "mAs", "mAs"), reading("par", "Bars parallel to AC axis", "lp/mm", null, 1), reading("perp", "Bars perpendicular to AC axis", "lp/mm", null, 1)] },
  ] },
  { id: "kvp", name: "kVp Accuracy and Reproducibility", tables: [
    { id: "stations", label: "kVp accuracy and reproducibility", rowLabel: "Station", rows: fixed(STATIONS.labels.map((k) => `${k} kV`)),
      columns: [reading("nom", "Nominal kVp", "kV", STATIONS.labels), choice("tf", "Target / filter", TF, STATIONS.tf), reading("mas", "mAs", "mAs", STATIONS.mas),
        reading("reps", "Exposures", "", STATIONS.labels.map(() => 1), 0),
        reading("m1", "Measured kVp 1", "kV", null, 1), reading("m2", "Measured kVp 2", "kV", null, 1), reading("m3", "Measured kVp 3", "kV", null, 1), reading("m4", "Measured kVp 4", "kV", null, 1),
        calc("avg", "Mean kVp", AVG, "kV", 2), calc("err", "Error", "abs({avg} - {nom}) / {nom} times 100", "%", 2), calc("covp", "COV", COV, "%", 2)] }] },
  { id: "hvl", name: "Beam Quality (HVL)", test: "hvl", tables: [
    { id: "stations", label: "Half-value layer", rowLabel: "Mode", rows: fixed(["Flat field conventional", "Flat field conventional (second filter)", "Tomosynthesis", "CEDM"]),
      columns: [reading("nom", "kVp", "kV", [28, 32, 29, 45]), choice("tf", "Target / filter", TF, ["W/Rh", "W/Ag", "W/Al", "W/Cu"]), reading("mas", "mAs", "mAs", [130, 130, 60, 50]),
        choice("paddle", "Paddle in place?", ["Yes", "No"], ["Yes", "Yes", "Yes", "Yes"]), reading("hvl", "Measured HVL", "mm Al", null, 3),
        calc("req", "Minimum allowed", "{nom} / 100 + 0.03", "mm Al", 3), calc("margin", "Margin", "{hvl} - {req}", "mm Al", 3)] }] },
  { id: "aec", name: "AEC Function Performance", tables: [
    ...[["contact", "Contact imaging, LFS with grid", [0.91, 1, 1.32, 1.88]], ["dbt", "Tomosynthesis imaging, LFS with grid", [0.64, 0.91, 1.55, 2.78]]].map(([id, label, cnr]) => ({
      id, label, rowLabel: "Phantom thickness", rows: fixed(["2 cm", "4 cm", "6 cm", "8 cm"]),
      columns: [textCol("mode", "AEC mode"), reading("kvp", "kVp", "kV"), reading("mas", "mAs", "mAs", null, 1), textCol("filter", "Filter"), reading("step", "Exp. comp. step", "", [0, 0, 0, 0]),
        reading("ei", "Exposure index", "", null, 0), reading("cnr", "CNR correction factor", "", cnr, 2),
        calc("corr", "Corrected pixel value", "({ei} - {const.pixelOffset}) / {cnr}", "", 1)] }))] },
  { id: "uniformity", name: "Digital Receptor Uniformity", test: "uniformity", tables: [
    { id: "settings", label: "Settings", rowLabel: "", rows: fixed(["Setup"]),
      columns: [textCol("receptor", "Image receptor"), textCol("phantom", "Phantom used"), textCol("filter", "Target / filter"), reading("kvp", "kVp", "kV"), reading("mas", "mAs", "mAs", null, 1)] },
    { id: "roi", label: "ROI measurements", rowLabel: "ROI", rows: fixed(["Center", "Upper left", "Upper right", "Lower left", "Lower right"]),
      columns: [reading("mn", "Minimum"), reading("mx", "Maximum"), reading("avg", "Mean", "", null, 2), reading("dev", "SD", "", null, 2), calc("snr", "SNR", "{avg} / {dev}", "", 2)] }] },
  bee("bee", "BEE, AEC Reproducibility and AGD (Conventional)", { items: ["Rh", "Ag"], def: "Rh" }),
  bee("beeDbt", "BEE, AEC Reproducibility and AGD (Tomosynthesis)", null),
  { id: "beeCedm", name: "BEE, AEC Reproducibility and AGD (CEDM)", tables: [
    { id: "lowSetup", label: "Low energy system and manual settings", rowLabel: "", rows: fixed(["Setup"]), columns: setupCols(null) },
    expTable("low", "Low energy exposures"),
    { id: "highSetup", label: "High energy system and manual settings", rowLabel: "", rows: fixed(["Setup"]), columns: setupCols(null) },
    expTable("high", "High energy exposures")] },
  { id: "phantom", name: "Phantom Image Quality", tables: [
    { id: "info", label: "Equipment", rowLabel: "", rows: fixed(["Phantom"]),
      columns: [textCol("make", "Manufacturer"), textCol("model", "Model"), textCol("serial", "Serial no."), choice("type", "Phantom type", ["Mini", "Mammo"], ["Mini"]), findings(1)] },
    { id: "conv", label: "Flat field conventional", rowLabel: "Image", rows: fixed(["Previous image", "Current image"]), columns: phantomCols(false) },
    { id: "dbt", label: "Tomosynthesis option", rowLabel: "Image", rows: fixed(["Previous image", "Current image"]), columns: phantomCols(true) }] },
  { id: "artifact", name: "Artifact Evaluation and Localization Accuracy", tables: [
    { id: "images", label: "Acrylic phantom images", rowLabel: "Image", rows: fixed(["Tomosynthesis", "Conventional", "CEDM"]),
      columns: [textCol("size", "Image size"), textCol("technique", "Technique"), choice("visible", "Artifacts visible?", ["Yes", "No"], ["No", "No", "No"]),
        choice("answer", "Pass / Fail", ANSWERS, ["Pass", "Pass", "N/A"]), textCol("comments", "Comments"), findings(3)] },
    { id: "targets", label: "Object capture", rowLabel: "Target", rows: fixed(["Conventional (2D)", "Tomosynthesis (3D)", "Conventional left lateral", "Tomosynthesis left lateral", "Conventional right lateral", "Tomosynthesis right lateral"]),
      columns: [reading("x", "X", "mm", null, 1), reading("y", "Y", "mm", null, 1), reading("z", "Z", "mm", null, 1),
        reading("ex", "Expected X", "mm", [30, 30, -30, -30, 30, 30], 1), reading("ey", "Expected Y", "mm", [40, 40, 40, 40, 40, 40], 1), reading("ez", "Expected Z", "mm", [50, 50, 77, 77, 77, 77], 1),
        calc("dev", "Largest deviation", "max(abs({x} - {ex}), abs({y} - {ey}), abs({z} - {ez}))", "mm", 1)] }] },
  { id: "techQc", name: "Technologist QC Review", tables: [
    { id: "tasks", label: "Technologist QC tasks", rowLabel: "Task", rows: fixed(QC_HOLOGIC.map((q) => q[1])),
      columns: [choice("answer", "Pass / Fail", ANSWERS, QC_HOLOGIC.map(() => "Pass")), textCol("comments", "Comments"), findings(QC_HOLOGIC.length)] }] },
];

// ---- GE Pristina Serena pages ----
const flatTable = (id, label, filters, rows) => ({ id, label, rowLabel: "Test", rows: fixed(filters.flatMap((f) => rows.map((r) => `${f}: ${r[0]}`))),
  columns: [reading("val", "Result", "", null, 2), reading("limit", "Upper limit", "", filters.flatMap(() => rows.map((r) => r[1])), 2),
    calc("over", "Above limit", 'cases(1 "if" {val} > {limit}, 0 "otherwise")', "", 0)] });
const mapTable = (id, label, filters, rows) => ({ id, label, rowLabel: "Check", rows: fixed(filters.flatMap((f) => rows.map((r) => `${f}: ${r}`))),
  columns: [choice("answer", "Result", ["Passed", "Failed"], filters.flatMap(() => rows.map(() => "Passed"))), findings(filters.length * rows.length)] });
const R2D = [["Brightness non-uniformity", 10], ["High frequency modulation", 0.8], ["SNR non-uniformity", 50], ["Brightness non-uniformity +15°", 10], ["Brightness non-uniformity -15°", 10], ["Bad pixel", 90], ["Bad ROI", 0]];
const M2D = ["Bad pixel map check", "Secondary GainMap", "Secondary GainMap +15°", "Secondary GainMap -15°"];
const R3D = [["Brightness non-uniformity", 15], ["SNR non-uniformity", 50]];
const RCESM = R2D.slice(0, 5), MCESM = M2D.slice(1);
const FILT = ["Mo/Mo", "Rh/Ag"];
const ARTIFACT_ROWS = ["Artifacts visible?", "Flat field non-uniformity", "Equipment artifact", "Detector", "Grid", "Attenuator defect", "Other"];
const artifactTable = (id, label, filters) => ({ id, label, rowLabel: "Test", rows: fixed(filters.flatMap((f) => ARTIFACT_ROWS.map((r) => `${f}: ${r}`))),
  columns: [choice("answer", "Pass / Fail", ANSWERS, filters.flatMap(() => ARTIFACT_ROWS.map(() => "Pass"))), textCol("comments", "Comments"), findings(filters.length * ARTIFACT_ROWS.length)] });
const gePages = () => [
  { id: "geFlat", name: "Flat Field and Detector Calibration Update", tables: [
    flatTable("n2d", "2D contact mode: calibration update results", FILT, R2D), mapTable("m2d", "2D contact mode: calibration map checks", FILT, M2D),
    flatTable("n3d", "3D: calibration update results", FILT, R3D),
    flatTable("nCesm", "CESM: calibration update results", FILT, RCESM), mapTable("mCesm", "CESM: calibration map checks", FILT, MCESM)] },
  { id: "geArtifact", name: "Artifact Evaluation and Flat Field Uniformity", tables: [
    artifactTable("a2d", "2D contact mode", FILT), artifactTable("a3d", "3D", FILT), artifactTable("aCesm", "CESM", ["Mo/Cu", "Rh/Cu"])] },
  { id: "geAop", name: "AOP and SNR Check", tables: [
    { id: "snr", label: "AOP and SNR check", rowLabel: "Phantom thickness", rows: fixed(["Biopsy positioner 30 mm", "Biopsy positioner 30 mm (CESM)", "Biopsy positioner 50 mm", "Biopsy positioner 50 mm (CESM)"]),
      columns: [reading("snr", "SNR", "", null, 2), reading("snrMin", "SNR lower limit", "", [50, 165, 65, 173], 0), reading("mas", "mAs", "mAs", null, 2),
        reading("masMin", "mAs lower limit", "mAs", [20, 34, 18, 58], 0), reading("masMax", "mAs upper limit", "mAs", [60, 121, 51, 190], 0),
        choice("aop", "AOP correct?", ["Pass", "Fail"], ["Pass", "Pass", "Pass", "Pass"]),
        calc("snrMargin", "SNR margin", "{snr} - {snrMin}", "", 2), calc("masMargin", "mAs margin", "min({mas} - {masMin}, {masMax} - {mas})", "mAs", 2)] },
    { id: "dev", label: "SNR deviation from baseline", rowLabel: "Phantom thickness", rows: fixed(["Biopsy positioner 30 mm", "Biopsy positioner 50 mm"]),
      columns: [reading("dev", "SNR deviation", "", null, 4), reading("lo", "Lower limit", "", [-0.15, -0.15], 2), reading("hi", "Upper limit", "", [0.15, 0.15], 2),
        calc("margin", "Margin", "min({dev} - {lo}, {hi} - {dev})", "", 4)] }] },
  { id: "geBee", name: "BEE, AGD and Reproducibility", tables: [
    { id: "setup", label: "Phantom shot", rowLabel: "", rows: fixed(["Setup"]),
      columns: [reading("shotMas", "Phantom shot mAs", "mAs", null, 1), reading("eseSys", "Displayed ESE", "mGy", null, 2), reading("agdSys", "Displayed AGD", "mGy", null, 2),
        reading("hvl", "Measured HVL", "mm Al", null, 3), reading("gc", "g x c factor", "mGy/mGy", null, 3)] },
    { id: "exposures", label: "Breast entrance exposure and AEC reproducibility", rowLabel: "Exposure", rows: fixed(["Exposure #1", "Exposure #2", "Exposure #3"]),
      columns: [reading("kvp", "kVp", "kV", null, 1), reading("ese", "ESE measured", "mGy", null, 3), reading("mas", "mAs", "mAs", null, 1),
        reading("eseSys", "ESE system", "mGy", null, 2), reading("agdSys", "AGD system", "mGy", null, 2)] },
    { id: "setup3d", label: "3D mode", rowLabel: "", rows: fixed(["Setup"]),
      columns: [reading("totalMas", "Total mAs", "mAs", null, 1), reading("dispEse", "Displayed ESE", "mGy", null, 2), reading("dispAgd", "Displayed AGD", "mGy", null, 2),
        reading("manMas", "Manual mAs setting", "mAs", null, 1), reading("measEse", "Measured ESE", "mGy", null, 3), reading("hvl", "Measured HVL", "mm Al", null, 3), reading("gc", "g x c factor", "mGy/mGy", null, 3)] }] },
  { id: "geNeedle", name: "Needle Holder, Gantry Alert and Localization Accuracy", tables: [
    { id: "checks", label: "Checks", rowLabel: "Check", rows: fixed(["Needle holder accuracy - laser", "Gantry alert - signal tone"]),
      columns: [choice("answer", "Result", ["Yes", "No", "N/A"], ["Yes", "Yes"]), findings(2)] },
    { id: "targets", label: "Target successful?", rowLabel: "Approach", rows: fixed(["3D vertical approach", "2D vertical approach", "2D horizontal approach", "3D horizontal approach"]),
      columns: [choice("ok", "Target successful?", ["Yes", "No", "N/A"], ["Yes", "Yes", "Yes", "Yes"]), reading("dx", "ΔX", "mm", null, 1), reading("dy", "ΔY", "mm", null, 1), reading("dz", "ΔZ", "mm", null, 1)] }] },
  { id: "geTechQc", name: "Technologist QC Review (GE)", tables: [
    { id: "tasks", label: "Technologist QC tasks", rowLabel: "Task", rows: fixed(QC_GE.map((q) => q[1])),
      columns: [choice("answer", "Pass / Fail", ANSWERS, QC_GE.map(() => "Pass")), textCol("comments", "Comments"), findings(QC_GE.length)] }] },
];

// ---- Tests ----
const test = (id, name, section, formula, o = {}) => {
  const t = { id, name, section, inputs: [] };
  if (o.kind) t.kind = o.kind;
  if (formula) t.formula = formula;
  if (o.unit != null) t.resultUnit = o.unit;
  t.decimals = o.decimals ?? 2;
  const limits = {};
  if (o.min != null) limits.min = String(o.min);
  if (o.max != null) limits.max = String(o.max);
  if (Object.keys(limits).length) t.limits = limits;
  for (const k of ["applies", "when", "criteria", "reference"]) if (o[k]) t[k] = o[k];
  return t;
};
const ACR = "ACR Mammography QC Manual; Hologic Affirm QC Manual";
const SKIN = (p, setup, exps) => `{data.${p}.${setup}.expMr.1} times mean({data.${p}.${exps}.mas}) / {data.${p}.${setup}.manMas.1} / (({const.sbpd} - {const.brthk})^2 / {const.sdd}^2)`;
const covOf = (list, p, setup) => `sd(${list}) times {data.${p}.${setup}.expMr.1} / {data.${p}.${setup}.manMas.1} / (mean(${list}) times {data.${p}.${setup}.expMr.1} / {data.${p}.${setup}.manMas.1}) times 100`;
const geBeeMean = (col) => `mean({data.geBee.exposures.${col}})`;
const G2 = (c) => `{data.geBee.setup.${c}.1}`;

const tests = () => {
  const list = [];
  const add = (...a) => list.push(test(...a));
  add("assembly", "Unit Assembly Evaluation", "Assembly", fails("assembly", "items", ASSEMBLY.length),
    { unit: "failed items", decimals: 0, max: 0, criteria: "No assembly check marked Fail (N/A allowed)", reference: "ACR Stereotactic Breast Biopsy QC Manual; state regulations" });
  add("collimationLight", "Collimation: X-Ray Field to Light Field", "Collimation",
    `max(abs({data.collimation.light.corr.1}) + abs({data.collimation.light.corr.2}), abs({data.collimation.light.corr.3}) + abs({data.collimation.light.corr.4})) / ({data.collimation.light.sid.1} times 10) times 100`,
    { unit: "% of SID", max: 2, criteria: "Left + right and anterior + chest wall deviations each within 2% of SID", reference: ACR });
  add("collimationReceptor", "Collimation: X-Ray Field to Image Receptor", "Collimation",
    [1, 2, 3, 4].map((i) => `abs({data.collimation.receptor.corr.${i}} times {data.collimation.light.fg.${i}} - {data.collimation.light.lf.${i}}) / ({data.collimation.light.sid.${i}} times 10) times 100`)
      .reduce((a, b) => `max(${a}, ${b})`),
    { unit: "% of SID", max: 2, criteria: "Every edge within 2% of SID", reference: ACR });
  add("biopsyWindow", "Biopsy Window Centering", "Collimation", fails("collimation", "window", 1),
    { unit: "failed items", decimals: 0, max: 0, criteria: "Biopsy window generally centered over the digital image receptor" });
  add("resolution", "System Limiting Spatial Resolution (Conventional)", "Resolution", "{data.resolution.res.par.1}",
    { unit: "lp/mm", decimals: 1, min: 7.05, criteria: "Bars parallel to the AC axis > 7 lp/mm", reference: "Hologic Affirm QC Manual" });
  add("resolutionDbt", "System Limiting Spatial Resolution (Tomosynthesis)", "Resolution", "{data.resolution.res.par.2}",
    { unit: "lp/mm", decimals: 1, min: 3.05, applies: "{unit.stxDbt}", criteria: "Bars parallel to the AC axis > 3 lp/mm", reference: "Hologic Affirm QC Manual" });
  add("kvpAccuracy", "kVp Accuracy", "kVp", "max({data.kvp.stations.err})",
    { unit: "%", max: 5, criteria: "Mean kVp within 5% of nominal at every station", reference: "21 CFR 900.12(e); " + ACR });
  add("kvpRepro", "kVp Reproducibility", "kVp", "max({data.kvp.stations.covp})",
    { unit: "%", max: 2, criteria: "COV ≤ 0.02 at stations with repeat exposures", reference: ACR });
  add("hvl", "Half-Value Layer", "HVL", "min({data.hvl.stations.margin})",
    { unit: "mm Al", decimals: 3, min: 0, criteria: "HVL ≥ kVp/100 + 0.03 mm Al at every kVp measured", reference: "21 CFR 900.12(e)(5)" });
  const aec = (t) => `max(max({data.aec.${t}.corr}) - mean({data.aec.${t}.corr}), mean({data.aec.${t}.corr}) - min({data.aec.${t}.corr})) / mean({data.aec.${t}.corr}) times 100`;
  add("aecContact", "AEC Performance (Contact)", "AEC", aec("contact"),
    { unit: "%", decimals: 2, max: 10, criteria: "Corrected pixel values within 10% of their mean", reference: ACR });
  add("aecDbt", "AEC Performance (Tomosynthesis)", "AEC", aec("dbt"),
    { unit: "%", decimals: 2, max: 10, applies: "{unit.stxDbt}", criteria: "Corrected pixel values within 10% of their mean", reference: ACR });
  const ratio = (i) => `abs({data.uniformity.roi.snr.${i}} / {data.uniformity.roi.snr.1} - 1)`;
  add("uniformity", "Digital Receptor Uniformity", "Uniformity", `max(${ratio(2)}, ${ratio(3)}, ${ratio(4)}, ${ratio(5)}) times 100`,
    { unit: "%", decimals: 2, max: 15, criteria: "Each corner SNR within 15% of the center SNR (ratio 0.85 to 1.15)", reference: ACR });

  // BEE, AEC reproducibility and AGD
  const DCFU = "×10⁻⁵ mGy/mR";
  const dcfRef = "Dose conversion factors for a 4.2 cm 50/50 breast, interpolated in kVp and HVL";
  // conventional
  const T1 = "{data.bee.setup.tf.1}";
  add("dcf", "Dose Conversion Factor (Conventional)", "BEE and AGD (Conventional)",
    `cases(${bilinear("rh", "{data.bee.setup.kvp.1}", "{data.bee.setup.hvl.1}")} "if" ${T1} = "Rh", ${bilinear("ag", "{data.bee.setup.kvp.1}", "{data.bee.setup.hvl.1}")} "otherwise")`,
    { kind: "informational", unit: DCFU, decimals: 3, criteria: dcfRef + " (W/Rh or W/Ag table, by the filter chosen)", reference: "Hologic Affirm QC Manual" });
  add("agd", "Average Glandular Dose (Conventional)", "BEE and AGD (Conventional)", `${SKIN("bee", "setup", "exposures")} times {test.dcf.result} / 100000`,
    { unit: "mGy", decimals: 3, max: 3, criteria: "≤ 3 mGy", reference: "21 CFR 900.12(e)(5)(i)" });
  add("beeRepro", "BEE Reproducibility (Conventional)", "BEE and AGD (Conventional)", covOf("{data.bee.exposures.mas}", "bee", "setup"),
    { unit: "%", decimals: 2, max: 5, criteria: "Exposure COV ≤ 0.05", reference: ACR });
  add("aecRepro", "AEC Reproducibility (Conventional)", "BEE and AGD (Conventional)", "sd({data.bee.exposures.mas}) / mean({data.bee.exposures.mas}) times 100",
    { unit: "%", decimals: 2, max: 5, criteria: "mAs COV ≤ 0.05", reference: ACR });
  add("agdAccuracy", "Displayed AGD Accuracy (Conventional)", "BEE and AGD (Conventional)", "abs(mean({data.bee.exposures.agd}) - {test.agd.result}) / {test.agd.result} times 100",
    { unit: "%", decimals: 2, max: 25, criteria: "Displayed AGD within 25% of the computed AGD", reference: "Hologic Affirm QC Manual" });
  // tomosynthesis
  add("dcfDbt", "Dose Conversion Factor (Tomosynthesis)", "BEE and AGD (Tomosynthesis)", bilinear("al", "{data.beeDbt.setup.kvp.1}", "{data.beeDbt.setup.hvl.1}"),
    { kind: "informational", unit: DCFU, decimals: 3, applies: "{unit.stxDbt}", criteria: dcfRef + " (W/Al table)", reference: "Hologic Affirm QC Manual" });
  add("agdDbt", "Average Glandular Dose (Tomosynthesis)", "BEE and AGD (Tomosynthesis)", `${SKIN("beeDbt", "setup", "exposures")} times {test.dcfDbt.result} / 100000`,
    { unit: "mGy", decimals: 3, max: 3, applies: "{unit.stxDbt}", criteria: "≤ 3 mGy", reference: "21 CFR 900.12(e)(5)(i)" });
  add("beeReproDbt", "BEE Reproducibility (Tomosynthesis)", "BEE and AGD (Tomosynthesis)", covOf("{data.beeDbt.exposures.mas}", "beeDbt", "setup"),
    { unit: "%", decimals: 2, max: 5, applies: "{unit.stxDbt}", criteria: "Exposure COV ≤ 0.05", reference: ACR });
  add("aecReproDbt", "AEC Reproducibility (Tomosynthesis)", "BEE and AGD (Tomosynthesis)", "sd({data.beeDbt.exposures.mas}) / mean({data.beeDbt.exposures.mas}) times 100",
    { unit: "%", decimals: 2, max: 5, applies: "{unit.stxDbt}", criteria: "mAs COV ≤ 0.05", reference: ACR });
  add("agdAccuracyDbt", "Displayed AGD Accuracy (Tomosynthesis)", "BEE and AGD (Tomosynthesis)", "abs(mean({data.beeDbt.exposures.agd}) - {test.agdDbt.result}) / {test.agdDbt.result} times 100",
    { unit: "%", decimals: 2, max: 25, applies: "{unit.stxDbt}", criteria: "Displayed AGD within 25% of the computed AGD", reference: "Hologic Affirm QC Manual" });
  // CEDM
  const CE = "BEE and AGD (CEDM)";
  add("dcfCedmLow", "Dose Conversion Factor (CEDM, Low Energy)", CE, bilinear("rh", "{data.beeCedm.lowSetup.kvp.1}", "{data.beeCedm.lowSetup.hvl.1}"),
    { kind: "informational", unit: DCFU, decimals: 3, applies: "{unit.stxCedm}", criteria: dcfRef + " (W/Rh table)", reference: "Hologic Affirm QC Manual" });
  add("dcfCedmHigh", "Dose Conversion Factor (CEDM, High Energy)", CE, bilinear("cu", "{data.beeCedm.highSetup.kvp.1}", "{data.beeCedm.highSetup.hvl.1}"),
    { kind: "informational", unit: DCFU, decimals: 3, applies: "{unit.stxCedm}", criteria: dcfRef + " (W/Cu table)", reference: "Hologic Affirm QC Manual" });
  add("agdCedmLow", "Average Glandular Dose (CEDM, Low Energy)", CE, `${SKIN("beeCedm", "lowSetup", "low")} times {test.dcfCedmLow.result} / 100000`,
    { kind: "informational", unit: "mGy", decimals: 3, applies: "{unit.stxCedm}", criteria: "Informational: the total of both energies is tested" });
  add("agdCedmHigh", "Average Glandular Dose (CEDM, High Energy)", CE, `${SKIN("beeCedm", "highSetup", "high")} times {test.dcfCedmHigh.result} / 100000`,
    { kind: "informational", unit: "mGy", decimals: 3, applies: "{unit.stxCedm}", criteria: "Informational: the total of both energies is tested" });
  add("agdCedm", "Total Average Glandular Dose (CEDM)", CE, `${SKIN("beeCedm", "lowSetup", "low")} times {test.dcfCedmLow.result} / 100000 + ${SKIN("beeCedm", "highSetup", "high")} times {test.dcfCedmHigh.result} / 100000`,
    { unit: "mGy", decimals: 3, max: 3, applies: "{unit.stxCedm}", criteria: "Low + high energy AGD ≤ 3 mGy", reference: "21 CFR 900.12(e)(5)(i)" });
  add("beeReproCedm", "BEE Reproducibility (CEDM)", CE, `max(${covOf("{data.beeCedm.low.mas}", "beeCedm", "lowSetup")}, ${covOf("{data.beeCedm.high.mas}", "beeCedm", "highSetup")})`,
    { unit: "%", decimals: 2, max: 5, applies: "{unit.stxCedm}", criteria: "Exposure COV ≤ 0.05 at both energies", reference: ACR });
  add("aecReproCedm", "AEC Reproducibility (CEDM)", CE, "max(sd({data.beeCedm.low.mas}) / mean({data.beeCedm.low.mas}), sd({data.beeCedm.high.mas}) / mean({data.beeCedm.high.mas})) times 100",
    { unit: "%", decimals: 2, max: 5, applies: "{unit.stxCedm}", criteria: "mAs COV ≤ 0.05 at both energies", reference: ACR });
  add("agdAccuracyCedm", "Displayed AGD Accuracy (CEDM)", CE,
    "max(abs(mean({data.beeCedm.low.agd}) - {test.agdCedmLow.result}) / {test.agdCedmLow.result}, abs(mean({data.beeCedm.high.agd}) - {test.agdCedmHigh.result}) / {test.agdCedmHigh.result}) times 100",
    { unit: "%", decimals: 2, max: 25, applies: "{unit.stxCedm}", criteria: "Displayed AGD within 25% of the computed AGD at both energies", reference: "Hologic Affirm QC Manual" });

  // phantom image quality (ACR minimums, digital: Table 3 for the accreditation phantom, the Mini phantom values)
  const pq = (t) => { const t_ = `{data.phantom.info.type.1} = "Mini"`;
    return `min({data.phantom.${t}.fibers.2} - cases(3 "if" ${t_}, 5 "otherwise"), {data.phantom.${t}.specks.2} - cases(3 "if" ${t_}, 4 "otherwise"), {data.phantom.${t}.masses.2} - cases(2.5 "if" ${t_}, 3.5 "otherwise"))`; };
  add("phantomIq", "Phantom Image Quality (Conventional)", "Phantom Image Quality", pq("conv"),
    { unit: "", decimals: 1, min: 0, criteria: "Fibers, speck groups and masses at or above the minimums for the phantom (Mini 3 / 3 / 2.5; Mammo 5 / 4 / 3.5)", reference: ACR });
  add("phantomIqDbt", "Phantom Image Quality (Tomosynthesis)", "Phantom Image Quality", pq("dbt"),
    { unit: "", decimals: 1, min: 0, applies: "{unit.stxDbt}", criteria: "Fibers, speck groups and masses at or above the minimums for the phantom (Mini 3 / 3 / 2.5; Mammo 5 / 4 / 3.5)", reference: ACR });
  add("artifact", "Artifact Evaluation", "Artifact", fails("artifact", "images", 3),
    { unit: "failed images", decimals: 0, max: 0, criteria: "No acrylic phantom image marked Fail (N/A allowed)", reference: ACR });
  add("localization", "Localization Accuracy", "Localization",
    "max({data.artifact.targets.dev})",
    { unit: "mm", decimals: 1, max: 1, criteria: "Every captured target within ±1 mm of its expected X, Y and Z", reference: ACR });
  QC_HOLOGIC.forEach(([id, name], i) => add(id, name, "Technologist QC", `cases(1 "if" {data.techQc.tasks.answer.${i + 1}} = "Fail", 0 "otherwise")`,
    { unit: "", decimals: 0, max: 0, ...(id === "qcHardcopy" && { applies: "{unit.stxPrinter}" }), criteria: "Task marked Pass (N/A allowed)" }));

  // GE Pristina Serena (shown for GE units only)
  const geW = { when: GE };
  const flat = (id, name, num, maps, mapRows) => add(id, name, "Flat-field calibration",
    `mean({data.geFlat.${num}.over}) times count({data.geFlat.${num}.over})${mapRows ? ` + ${fails("geFlat", maps, mapRows, "Failed", "answer")}` : ""}`,
    { unit: "failed items", decimals: 0, max: 0, ...geW, criteria: "Every result at or below its upper limit; calibration map checks passed", reference: "GE Pristina Serena QC Manual" });
  flat("geFlat2d", "Flat Field and Detector Calibration Update (2D)", "n2d", "m2d", FILT.length * M2D.length);
  flat("geFlat3d", "Flat Field and Detector Calibration Update (3D)", "n3d", null, 0);
  flat("geFlatCesm", "Flat Field and Detector Calibration Update (CESM)", "nCesm", "mCesm", FILT.length * MCESM.length);
  const art = (id, name, table, n) => add(id, name, "Artifact", fails("geArtifact", table, n),
    { unit: "failed items", decimals: 0, max: 0, ...geW, criteria: "No artifact or uniformity item marked Fail (N/A allowed)", reference: "GE Pristina Serena QC Manual" });
  art("geArtifact2d", "Artifact Evaluation and Flat Field Uniformity (2D)", "a2d", 14);
  art("geArtifact3d", "Artifact Evaluation and Flat Field Uniformity (3D)", "a3d", 14);
  art("geArtifactCesm", "Artifact Evaluation and Flat Field Uniformity (CESM)", "aCesm", 14);
  add("geSnr", "AOP and SNR (SNR)", "AOP and SNR", "min({data.geAop.snr.snrMargin})",
    { unit: "", decimals: 2, min: 0, ...geW, criteria: "SNR at or above the lower limit for each phantom thickness", reference: "GE Pristina Serena QC Manual" });
  add("geAopMas", "AOP and SNR (mAs)", "AOP and SNR", "min({data.geAop.snr.masMargin})",
    { unit: "mAs", decimals: 2, min: 0, ...geW, criteria: "mAs within the lower and upper limits for each phantom thickness", reference: "GE Pristina Serena QC Manual" });
  add("geSnrDev", "AOP and SNR (SNR Deviation)", "AOP and SNR", "min({data.geAop.dev.margin})",
    { unit: "", decimals: 4, min: 0, ...geW, criteria: "SNR deviation from the baseline within ±0.15", reference: "GE Pristina Serena QC Manual" });
  add("geAop", "AOP and SNR (AOP Mode)", "AOP and SNR", fails("geAop", "snr", 4, "Fail", "aop"),
    { unit: "failed items", decimals: 0, max: 0, ...geW, criteria: "The expected AOP mode and technique were selected" });
  add("geAgd2d", "Average Glandular Dose (2D Contact)", "BEE and AGD (2D)", `${geBeeMean("ese")} times 1.087 times ${G2("gc")} times (${G2("shotMas")} / ${geBeeMean("mas")})`,
    { unit: "mGy", decimals: 3, max: 3, ...geW, criteria: "≤ 3 mGy", reference: "GE Pristina Serena QC Manual; 21 CFR 900.12(e)(5)(i)" });
  add("geBeeRepro", "BEE Reproducibility (2D Contact)", "BEE and AGD (2D)", "sd({data.geBee.exposures.ese}) / mean({data.geBee.exposures.ese}) times 100",
    { unit: "%", decimals: 2, max: 5, ...geW, criteria: "Air kerma COV ≤ 0.05", reference: "GE Pristina Serena QC Manual" });
  add("geEseDev", "Displayed ESE Accuracy (2D Contact)", "BEE and AGD (2D)",
    `(${G2("shotMas")} / ${geBeeMean("mas")}) times abs(${G2("eseSys")} - ${geBeeMean("ese")}) / ${geBeeMean("ese")} times 100`,
    { unit: "%", decimals: 2, max: 25, ...geW, criteria: "Displayed air kerma within 25% of the measured value", reference: "GE Pristina Serena QC Manual" });
  add("geAgdDev", "Displayed AGD Accuracy (2D Contact)", "BEE and AGD (2D)",
    `(${G2("shotMas")} / ${geBeeMean("mas")}) times abs({test.geAgd2d.result} - ${G2("agdSys")}) / {test.geAgd2d.result} times 100`,
    { unit: "%", decimals: 2, max: 25, ...geW, criteria: "Displayed AGD within 25% of the computed AGD", reference: "GE Pristina Serena QC Manual" });
  add("geAgd3d", "Average Glandular Dose (3D)", "BEE and AGD (3D)", "{data.geBee.setup3d.measEse.1} times 1.087 times {data.geBee.setup3d.gc.1} times ({data.geBee.setup3d.totalMas.1} / {data.geBee.setup3d.manMas.1})",
    { unit: "mGy", decimals: 3, max: 3, ...geW, criteria: "≤ 3 mGy", reference: "GE Pristina Serena QC Manual; 21 CFR 900.12(e)(5)(i)" });
  add("geNeedleGantry", "Needle Holder Accuracy and Gantry Alert", "Needle holder", fails("geNeedle", "checks", 2, "No"),
    { unit: "failed items", decimals: 0, max: 0, ...geW, criteria: "Laser and gantry alert signal tone both work", reference: "GE Pristina Serena QC Manual" });
  add("geLocalization", "Localization Accuracy (GE)", "Localization", fails("geNeedle", "targets", 4, "No", "ok"),
    { unit: "failed targets", decimals: 0, max: 0, ...geW, criteria: "Target successfully captured for every approach", reference: "GE Pristina Serena QC Manual" });
  QC_GE.forEach(([id, name], i) => add(id, name, "Technologist QC", `cases(1 "if" {data.geTechQc.tasks.answer.${i + 1}} = "Fail", 0 "otherwise")`,
    { unit: "", decimals: 0, max: 0, ...geW, ...(id === "geQcPrinter" && { applies: "{unit.stxPrinter}" }), criteria: "Task marked Pass (N/A allowed)" }));
  return list;
};

const WALK = {
  assembly: ["Check the mechanical and safety features of the biopsy unit.", ["Go through each of the twelve checks on the unit.", "Choose Pass, Fail or N/A for each one.", "Any Fail fails the test."]],
  collimationLight: ["Check that the x-ray field and the light field agree.", ["Measure, with the collimation test tool, how far each edge of the x-ray field falls from the light field (in mm).", "Enter the left, right, anterior and chest wall measurements. The geometry factor f(geom) and the SID are filled in for the unit; change them if yours differ.", "Left plus right and anterior plus chest wall are each compared with 2% of the SID."]],
  collimationReceptor: ["Check that the x-ray field falls within the image receptor.", ["Enter the measured deviation of each edge from the image receptor (mm). The f(ERMF) factor is filled in; change it if yours differs.", "The total deviation for each edge uses the light field measurement from the previous test, and is compared with 2% of the SID."]],
  biopsyWindow: ["Check that the biopsy window is centered over the image receptor.", ["Look at the image with the biopsy window open.", "Choose Pass or Fail."]],
  resolution: ["Measure the limiting spatial resolution of the conventional (2D) image.", ["Image the bar pattern placed on the receptor at the technique shown.", "Enter the highest group of line pairs per mm you can resolve with the bars parallel and perpendicular to the anode-cathode axis.", "The parallel value is tested."]],
  resolutionDbt: ["Measure the limiting spatial resolution of the tomosynthesis image.", ["Image the bar pattern in tomosynthesis mode at the technique shown, and use the plane where it is in focus.", "Enter the limiting resolution for both bar orientations on the Tomosynthesis row.", "The parallel value is tested."]],
  kvpAccuracy: ["Compare the measured kVp with the nominal kVp.", ["Place the Unfors X2 on the table in the beam.", "Expose each station in manual mode at the technique shown.", "Enter the number of exposures and the measured kVp of each. Leave a station empty if it is not tested (45 kVp is the CEDM station).", "The largest error from nominal is the result."]],
  kvpRepro: ["Check how repeatable the kVp is.", ["Make the repeat exposures at a station (four is typical) and enter how many on the Exposures column.", "The coefficient of variation of the repeats is the result. Stations with a single exposure are not counted."]],
  hvl: ["Measure the half-value layer and compare it with the minimum for the kVp.", ["Measure with the paddle in or out as shown on the row.", "Enter the HVL reported by the X2 on the rows you test (the CEDM row is the 45 kVp W/Cu technique).", "The minimum allowed is kVp/100 + 0.03 mm Al, and the smallest margin is the result."]],
  aecContact: ["Check that the AEC gives consistent image receptor signal across breast thicknesses.", ["Expose acrylic of 2, 4, 6 and 8 cm in AEC mode.", "Enter the technique the unit chose and the exposure index from the image. The CNR correction factors are filled in; change them if your QC table differs.", "Each exposure index is corrected for the pixel offset and the factor, and all four must be within 10% of their mean."]],
  aecDbt: ["Repeat the AEC check in tomosynthesis mode.", ["Expose acrylic of 2, 4, 6 and 8 cm with the tomosynthesis AEC.", "Enter the technique and the exposure index of each image.", "The corrected values must be within 10% of their mean."]],
  uniformity: ["Check the uniformity of the digital receptor.", ["Image the flat-field phantom and place ROIs at the center and the four corners.", "Enter the mean and SD of each ROI.", "The SNR of each corner is compared with the SNR of the center: all must be within 15%."]],
  dcf: ["Look up the dose conversion factor for the conventional technique.", ["Enter the kVp, the manual mAs, the HVL and the manual exposure on the BEE page, and choose Rh or Ag as the filter.", "The factor follows the template's W/Rh or W/Ag table in kVp and HVL."]],
  agd: ["Compute the average glandular dose for the conventional technique.", ["Make the manual exposure with the X2 at the entrance surface and enter its mAs and reading.", "Enter the mAs of the four AEC exposures.", "Exposure is scaled by the mAs, corrected to the breast surface, and multiplied by the dose conversion factor."]],
  beeRepro: ["Check how repeatable the entrance exposure is.", ["Enter the mAs of the AEC exposures (up to four).", "The exposure is proportional to the mAs, so the coefficient of variation is that of the exposures."]],
  aecRepro: ["Check how repeatable the AEC mAs is.", ["Enter the mAs of the AEC exposures (up to four).", "The coefficient of variation of the mAs is the result."]],
  agdAccuracy: ["Compare the dose the unit displays with the computed dose.", ["Enter the displayed AGD of each AEC exposure.", "The mean displayed AGD is compared with the computed AGD."]],
  dcfDbt: ["Look up the dose conversion factor for the tomosynthesis technique.", ["Enter the kVp, manual mAs, HVL and manual exposure on the tomosynthesis BEE page.", "The factor is interpolated in the W/Al table."]],
  agdDbt: ["Compute the average glandular dose for tomosynthesis.", ["Enter the manual exposure and the mAs of the AEC exposures.", "Exposure is scaled by mAs, corrected to the breast surface, and multiplied by the dose conversion factor."]],
  beeReproDbt: ["Check how repeatable the tomosynthesis entrance exposure is.", ["Enter the mAs of the tomosynthesis AEC exposures.", "The coefficient of variation of the exposures is the result."]],
  aecReproDbt: ["Check how repeatable the tomosynthesis AEC mAs is.", ["Enter the mAs of the exposures.", "The coefficient of variation of the mAs is the result."]],
  agdAccuracyDbt: ["Compare the displayed tomosynthesis dose with the computed dose.", ["Enter the displayed AGD of each exposure.", "The mean displayed AGD is compared with the computed AGD."]],
  dcfCedmLow: ["Look up the dose conversion factor for the CEDM low energy technique.", ["Enter the low energy kVp, manual mAs, HVL and manual exposure.", "The factor is interpolated in the W/Rh table."]],
  dcfCedmHigh: ["Look up the dose conversion factor for the CEDM high energy technique.", ["Enter the high energy kVp, manual mAs, HVL and manual exposure.", "The factor is interpolated in the W/Cu table."]],
  agdCedmLow: ["Compute the low energy average glandular dose.", ["Enter the low energy exposures' mAs.", "The dose follows from the exposure and the dose conversion factor."]],
  agdCedmHigh: ["Compute the high energy average glandular dose.", ["Enter the high energy exposures' mAs.", "The dose follows from the exposure and the dose conversion factor."]],
  agdCedm: ["Check the total dose of a CEDM exposure.", ["The low and high energy doses are added.", "The total must not exceed 3 mGy."]],
  beeReproCedm: ["Check how repeatable the CEDM entrance exposure is.", ["Enter the mAs of the low and the high energy exposures.", "The larger of the two coefficients of variation is the result."]],
  aecReproCedm: ["Check how repeatable the CEDM AEC mAs is.", ["Enter the mAs of the low and the high energy exposures.", "The larger of the two coefficients of variation is the result."]],
  agdAccuracyCedm: ["Compare the displayed CEDM doses with the computed doses.", ["Enter the displayed AGD of every exposure.", "The larger of the two differences is the result."]],
  phantomIq: ["Score the phantom image and compare it with the minimums.", ["Choose the phantom type (Mini or Mammo).", "Image the phantom with the technique shown and score the fibers, speck groups and masses seen. Enter the previous scores on the Previous row if you have them.", "Each count must reach the minimum for the phantom type."]],
  phantomIqDbt: ["Score the tomosynthesis phantom image.", ["Image the phantom in tomosynthesis mode and score the fibers, speck groups and masses in the best plane.", "Each count must reach the minimum for the phantom type."]],
  artifact: ["Look for artifacts on acrylic phantom images.", ["Image the acrylic phantom in each mode and look for artifacts.", "Choose whether artifacts are visible and mark each image Pass or Fail. Choose N/A for a mode the unit does not have."]],
  localization: ["Check that the unit finds the target where it should.", ["Image the localization target and read its position at the workstation.", "Enter the X, Y and Z for each capture (conventional and tomosynthesis). Leave the lateral approaches empty if not tested.", "The expected position is filled in; the largest deviation of any capture is the result."]],
  geSnr: ["Check the SNR of the AOP phantom images.", ["Image the biopsy positioner phantoms as the QC manual describes.", "Enter the SNR measured at the workstation for each thickness."]],
  geAopMas: ["Check the mAs of the AOP phantom images.", ["Enter the mAs of each AOP phantom exposure.", "Each must be within the limits shown."]],
  geSnrDev: ["Compare the SNR with the baseline.", ["Enter the SNR deviation from the baseline the workstation reports.", "Each must be within the limits shown."]],
  geAop: ["Check the AOP mode selected for each phantom.", ["Choose Pass if the expected target, filter and kVp were selected."]],
  geAgd2d: ["Compute the average glandular dose of the 2D contact mode.", ["Enter the measured exposures and the g x c factor for the HVL.", "Enter the phantom shot mAs and the displayed values."]],
  geBeeRepro: ["Check how repeatable the 2D air kerma is.", ["Enter the three exposures' measured ESE.", "The coefficient of variation is the result."]],
  geEseDev: ["Compare the displayed air kerma with the measured one.", ["Enter the displayed ESE of the phantom shot.", "The difference is scaled by the mAs ratio."]],
  geAgdDev: ["Compare the displayed AGD with the computed one.", ["Enter the displayed AGD of the phantom shot."]],
  geAgd3d: ["Compute the average glandular dose of the 3D mode.", ["Enter the total mAs, the manual mAs, the measured ESE and the g x c factor."]],
  geNeedleGantry: ["Check the needle holder laser and the gantry alert tone.", ["Choose Yes if each works, No if not, N/A if the unit has no such feature."]],
  geLocalization: ["Check the localization of the target for each approach.", ["Choose Yes if the target was successfully captured; enter the deviations."]],
  geFlat2d: ["Check the 2D flat field calibration update results.", ["Enter each result from the calibration report and compare it with its upper limit.", "Mark each map check Passed or Failed."]],
  geFlat3d: ["Check the 3D flat field calibration update results.", ["Enter each result from the calibration report and compare it with its upper limit."]],
  geFlatCesm: ["Check the CESM flat field calibration update results.", ["Enter each result from the calibration report and compare it with its upper limit.", "Mark each map check Passed or Failed."]],
  geArtifact2d: ["Evaluate the 2D flat field images for artifacts.", ["Mark each item Pass or Fail."]],
  geArtifact3d: ["Evaluate the 3D flat field images for artifacts.", ["Mark each item Pass or Fail."]],
  geArtifactCesm: ["Evaluate the CESM flat field images for artifacts.", ["Mark each item Pass or Fail."]],
};
const qcWalk = (name) => [`Record the technologist's QC review: ${name}.`, ["Review the technologist's QC records for this task.", "Choose Pass, Fail or N/A."]];

const mk = () => {
  const ts = tests();
  for (const t of ts) {
    const [purpose, steps] = WALK[t.id] ?? qcWalk(t.name);
    t.walkthrough = { purpose, steps };
  }
  return ts;
};

// ---- Layers ----
const col = (defaults, extra = {}) => ({ defaults, ...extra });
const prone = { make: "Hologic", model: "Affirm Prone Biopsy System", note: "Affirm prone biopsy table: its kVp stations, filters and techniques (V1 Feb 2025)", ops: [
  { op: "patchPage", id: "kvp", set: { tables: { stations: { rows: { labels: ["25 kV", "26 kV", "27 kV", "28 kV", "34 kV", "35 kV"] }, columns: {
    nom: col([25, 26, 27, 28, 34, 35]), tf: col(["W/Ag", "W/Al", "W/Al", "W/Ag", "W/Ag", "W/Al"]), mas: col([110, 100, 100, 110, 110, 100]), reps: col([1, 1, 1, 1, 1, 1]) } } } } },
  { op: "patchPage", id: "hvl", set: { tables: { stations: { columns: { tf: col(["W/Ag", "W/Ag", "W/Al", "W/Cu"]), paddle: col(["No", "No", "No", "No"]) } } } } },
  { op: "patchPage", id: "resolution", set: { tables: { res: { columns: { tf: col(["Ag", "Al"]) } } } } },
  { op: "patchPage", id: "bee", set: { tables: { setup: { columns: { tf: col(["Ag"]) } } } } },
  { op: "patchPage", id: "aec", set: { tables: {
    contact: { columns: { cnr: col([0.71, 0.94, 1.3, 1.71]) } }, dbt: { columns: { cnr: col([0.88, 0.94, 1.53, 2.32]) } } } } },
  { op: "patchPage", id: "artifact", set: { tables: { images: { columns: { answer: col(["Pass", "Pass", "N/A"]) } } } } },
] };

const GE_REMOVE = ["aecContact", "aecDbt", "dcf", "agd", "beeRepro", "aecRepro", "agdAccuracy", "dcfDbt", "agdDbt", "beeReproDbt", "aecReproDbt", "agdAccuracyDbt",
  "dcfCedmLow", "dcfCedmHigh", "agdCedmLow", "agdCedmHigh", "agdCedm", "beeReproCedm", "aecReproCedm", "agdAccuracyCedm", "artifact", "localization", ...QC_HOLOGIC.map((q) => q[0])];
const hologic = { make: "Hologic", note: "Hologic units leave out the GE-only tests and input pages", ops: [
  ...tests().filter((t) => t.when === GE).map((t) => ({ op: "remove", id: t.id })),
  ...["geFlat", "geArtifact", "geAop", "geBee", "geNeedle", "geTechQc"].map((id) => ({ op: "removePage", id }))] };
const ge = { make: "GE HealthCare", note: "GE Pristina Serena (V3 Jan 2026): flat-field calibration, AOP and SNR, GE dose method, needle holder, its own stations and technologist QC", ops: [
  ...GE_REMOVE.map((id) => ({ op: "remove", id })),
  ...["aec", "bee", "beeDbt", "beeCedm", "techQc", "artifact"].map((id) => ({ op: "removePage", id })),
  { op: "patchPage", id: "kvp", set: { tables: { stations: { rows: { labels: ["26 kV Mo/Mo", "34 kV Rh/Ag", "49 kV Mo/Cu", "49 kV Rh/Cu"] }, columns: {
    nom: col([26, 34, 49, 49]), tf: col(["Mo/Mo", "Rh/Ag", "Mo/Cu", "Rh/Cu"]), mas: col([50, 50, 50, 50]), reps: col([1, 1, 1, 1]) } } } } },
  { op: "patchPage", id: "hvl", set: { tables: { stations: { rows: { labels: ["2D contact Mo/Mo", "2D contact Rh/Ag", "CESM Mo/Cu", "CESM Rh/Cu"] }, columns: {
    nom: col([26, 34, 49, 49]), tf: col(["Mo/Mo", "Rh/Ag", "Mo/Cu", "Rh/Cu"]), mas: col([90, 90, 90, 90]), paddle: col(["No", "No", "No", "No"]),
    req: { formula: "{nom} / 100" } } } } } },
  { op: "patchPage", id: "resolution", set: { tables: {
    res: { rows: { labels: ["2D Mo/Mo", "2D Rh/Ag", "3D Mo/Mo", "3D Rh/Ag"] }, columns: { fs: col([0.3, 0.3, 0.3, 0.3]), tf: col(["Mo", "Rh", "Mo", "Rh"]) } },
    prev: { rows: { labels: ["2D Mo/Mo", "2D Rh/Ag", "3D Mo/Mo", "3D Rh/Ag"] } } } } },
  { op: "patch", id: "resolution", set: { name: "System Limiting Spatial Resolution (2D Contact)", formula: "min({data.resolution.res.par.1}, {data.resolution.res.par.2})",
    limits: { min: "6" }, criteria: "Bars parallel to the AC axis ≥ 6 lp/mm in each 2D filter mode", reference: "GE Pristina Serena QC Manual" } },
  { op: "patch", id: "resolutionDbt", set: { name: "System Limiting Spatial Resolution (3D)", formula: "min({data.resolution.res.par.3}, {data.resolution.res.par.4})",
    limits: { min: "5.05" }, criteria: "Bars parallel to the AC axis > 5 lp/mm in each 3D filter mode", reference: "GE Pristina Serena QC Manual" } },
  { op: "patchPage", id: "collimation", set: { tables: { light: { columns: { sid: col([66, 66, 66, 66]) } } } } },
] };

const equipment = ["Unfors RaySafe X2 (kVp, HVL, exposure)", "Mini or Accreditation (Mammo) phantom", "Acrylic blocks (4.2 cm BEE/AGD, 2 to 8 cm AEC)", "Flat-field (gain) phantom", "Resolution bar pattern", "Collimation test tool", "Localization test object"];

const definition = {
  equipment,
  generalNotes: ["Built from the practice's Stereo templates: Hologic Affirm Upright V10 (Jan 2026, the base), Hologic Affirm Prone Biopsy V1 (Feb 2025, a model layer) and GE Serena V3 (Jan 2026, a make layer).",
    "Tomosynthesis tests follow the unit's tomosynthesis capability, CEDM tests its CEDM capability, and the hardcopy QC task its DICOM printer (the Excel's yes/no switches)."],
  constants: constants([["pixelOffset", 50, "", "Pixel value offset subtracted from the exposure index (AEC)"], ["sbpd", 67.5, "cm", "Source to breast-support distance (BEE/AGD sheet)"],
    ["sdd", 63.3, "cm", "Source to detector-center distance used for the inverse-square correction"], ["brthk", 4.2, "cm", "Breast (acrylic) thickness for the BEE and AGD measurement"]]),
  pages: [...pages(), ...gePages()],
  tests: mk(),
  overrides: [hologic, prone, ge],
};
writeSuite({ dir: here, file: "stereo.olympus-suite.json", modality: "Mammography (Stereotactic)", name: "Stereotactic Breast Biopsy Annual Evaluation",
  description: "Annual medical physicist evaluation of a stereotactic breast biopsy unit (Hologic Affirm upright and prone, GE Pristina Serena)",
  changeNote: "From the practice's Stereo templates (Hologic Affirm Upright V10, Hologic Affirm Prone Biopsy V1, GE Serena V3).", definition });
