// Builds the CT suite (one suite, vendor override layers) from the practice's CT Excel templates
// (Siemens V3 May 2026, GE V3 May 2026, Canon V1 Aug 2026, Philips V1 Jun 2026, Fuji V1 Jun 2026).
// Run: node build-suites.mjs   Writes ct.olympus-suite.json next to this file.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reading, calc, choice, textCol, fixed, constants, writeSuite } from "../common/suite-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const ref = (p, t, c, n) => `{data.${p}.${t}.${c}${n != null ? "." + n : ""}}`;
const times = (n, v) => Array.from({ length: n }, () => v);
const PF = ["Pass", "Fail", "N/A"], YN = ["Yes", "No"];

// ---------------------------------------------------------------- constants
const K = constants([
  ["waterMin", -7, "HU", "ACR water CT number, minimum"], ["waterMax", 7, "HU", "ACR water CT number, maximum"],
  ["polyMin", -107, "HU", "Polyethylene, minimum"], ["polyMax", -84, "HU", "Polyethylene, maximum"],
  ["acrylicMin", 110, "HU", "Acrylic, minimum"], ["acrylicMax", 135, "HU", "Acrylic, maximum"],
  ["teflonMin", 850, "HU", "Teflon (bone), minimum"], ["teflonMax", 970, "HU", "Teflon (bone), maximum"],
  ["airMin", -1005, "HU", "Air, minimum"], ["airMax", -970, "HU", "Air, maximum"],
  ["thicknessTol", 1.5, "mm", "Image thickness tolerance"], ["uniformityTol", 5, "HU", "Uniformity: periphery vs centre"],
  ["distanceTol", 1.5, "mm", "Distance measurement tolerance"], ["beamAbs", 3, "mm", "Beam width: absolute tolerance"],
  ["beamRel", 0.3, "", "Beam width: relative tolerance"], ["dosimetryTol", 20, "%", "Measured vs displayed CTDIvol"],
  ["cnrAdultHead", 1, "", "Low contrast CNR, adult head"], ["cnrAdultAbd", 1, "", "Low contrast CNR, adult abdomen"],
  ["cnrPedHead", 0.7, "", "Low contrast CNR, pediatric head"], ["cnrPedAbd", 0.4, "", "Low contrast CNR, pediatric abdomen"],
  ["resAbdomen", 6, "lp/cm", "Spatial resolution, adult abdomen"], ["resChest", 8, "lp/cm", "Spatial resolution, high resolution chest"],
  ["lMax", 100, "cd/m2", "Display maximum luminance, at least"], ["lMin", 1.2, "cd/m2", "Display minimum luminance, at most"],
  ["lumUniformity", 15, "%", "Display luminance uniformity"],
  ["ctdiK", 0.87, "", "Exposure to CTDI conversion (as the Excel)"],
  ["dlpAdultHead", 17.5, "cm", "Scan length, adult head"], ["dlpAdultAbd", 25, "cm", "Scan length, adult abdomen"],
  ["dlpPedHead", 12, "cm", "Scan length, pediatric head"], ["dlpPedAbd", 15, "cm", "Scan length, pediatric abdomen"],
  ["effAdultHead", 0.0021, "mSv/mGy·cm", "Effective dose factor, adult head"], ["effAdultAbd", 0.015, "mSv/mGy·cm", "Effective dose factor, adult abdomen"],
  ["effPedHead", 0.0067, "mSv/mGy·cm", "Effective dose factor, pediatric head"], ["effPedAbd", 0.015, "mSv/mGy·cm", "Effective dose factor, pediatric abdomen"],
  ["ssdeA32", 3.704369, "", "SSDE fit, 32 cm phantom: a"], ["ssdeB32", 0.03671937, "1/cm", "SSDE fit, 32 cm phantom: b"],
  ["ssdeA16", 1.874799, "", "SSDE fit, 16 cm phantom: a"], ["ssdeB16", 0.03871313, "1/cm", "SSDE fit, 16 cm phantom: b"],
  ["ssdeAdult", 35, "cm", "Adult abdomen water-equivalent diameter"], ["ssdePed", 18.5, "cm", "Pediatric abdomen water-equivalent diameter"],
  ["refAdultHead", 75, "mGy", "ACR reference level, adult head"], ["refAdultAbd", 25, "mGy", "ACR reference level, adult abdomen"],
  ["refPedHead", 35, "mGy", "ACR reference level, pediatric head"], ["refPedAbd32", 7.5, "mGy", "ACR reference level, pediatric abdomen (32 cm phantom)"],
  ["refPedAbd16", 15, "mGy", "ACR reference level, pediatric abdomen (16 cm phantom)"],
  ["limAdultHead", 80, "mGy", "ACR pass/fail limit, adult head"], ["limAdultAbd", 30, "mGy", "ACR pass/fail limit, adult abdomen"],
  ["limPedHead", 40, "mGy", "ACR pass/fail limit, pediatric head"], ["limPedAbd32", 10, "mGy", "ACR pass/fail limit, pediatric abdomen (32 cm phantom)"],
  ["limPedAbd16", 20, "mGy", "ACR pass/fail limit, pediatric abdomen (16 cm phantom)"],
  ["helicalK", 0.00869, "mGy/mR", "Helical CTDI measurement: exposure to dose factor (as the Excel's Canon sheets)"],
  // Spectral CT (B4.01): no consensus limits are published; practice limits, editable, set from the vendor's specification or acceptance values.
  ["vmiTol", 15, "HU", "Spectral: VMI CT number vs the insert's stated value (practice limit; no consensus limit published)"],
  ["iodineAbsTol", 0.5, "mg/mL", "Spectral: iodine error allowed, absolute (practice limit; multi-vendor phantom studies report errors of this order, e.g. Jacobsen et al., Radiology 2018)"],
  ["iodineRelTol", 10, "%", "Spectral: iodine error allowed, relative to the stated value (whichever is larger)"],
  ["zeffTol", 0.5, "", "Spectral: effective Z vs the insert's stated value (practice limit; cf. Goodsitt et al., Med Phys 2011)"],
]);

// ---------------------------------------------------------------- pages
const slots = ["Adult Head (Cerebrum)", "Adult Abdomen (Mid-Liver)", "Pediatric Head", "Pediatric Abdomen", "Protocol 5", "Protocol 6"];

const protocols = { id: "protocols", name: "Protocol Review", tables: [
  { id: "acq", label: "Acquisition", rowLabel: "Protocol", rows: fixed(slots), columns: [
    textCol("name", "Displayed Protocol Name"),
    choice("scan", "Scan Type", ["Helical", "Axial"], times(6, "Helical")),
    reading("kvp", "kVp", "kV"), reading("ma", "mA", "mA"), calc("effMas", "Effective mAs", "{ma} times {rot} / {pitch}", "mAs", 0),
    reading("rot", "Rotation Time", "s"), reading("chan", "Channels (N)"), reading("t", "Channel Width (T)", "mm"),
    calc("incr", "Table Increment or Speed", "{pitch} times {chan} times {t}", "mm", 2),
    calc("beam", "Beam Width", "{chan} times {t}", "mm", 1), reading("pitch", "Pitch")] },
  { id: "recon", label: "Reconstruction and dose", rowLabel: "Protocol", rows: fixed(slots), columns: [
    reading("dfov", "DFOV", "cm"), reading("sfov", "SFOV", "cm"),
    reading("recoW", "Reconstructed Width", "mm"), reading("recoI", "Reconstructed Interval", "mm"),
    reading("ctdi", "Displayed CTDIvol", "mGy"), textCol("doseRed", "Dose Reduction Techniques"),
    textCol("ref1", "Quality Reference mAs"), textCol("ref2", "Reference kV"), textCol("ref3", "SAFIRE Strength Setting"),
    textCol("algo", "Reconstruction Algorithm")] },
] };

const acrdata = { id: "acrdata", name: "ACR Data Sheet", tables: [
  { id: "equipment", label: "ACR data sheet", rowLabel: "", rows: fixed(["Scanner"]), columns: [
    textCol("ctap", "CTAP No."), textCol("phantomSn", "Phantom Serial No."), textCol("geometry", "Geometry"),
    choice("spiral", "Spiral Helical Capability", YN, ["Yes"]), choice("multislice", "Multi Slice Capability", YN, ["Yes"]),
    reading("nmax", "Nmax"), reading("minRotation", "Minimum Tube Rotation Time", "s"), textCol("kvList", "Available Beam Energies (kVp)"),
    textCol("doseOptions", "Dose Reduction Options Available")] },
] };

const unifRows = ["Center of Field", "3 o'clock", "6 o'clock", "9 o'clock", "12 o'clock"];
const techniques = ["Adult Head", "Adult Abdomen", "Pediatric Head", "Pediatric Abdomen"];
const mats = [["water", "Water", "water"], ["poly", "Polyethylene", "poly"], ["acrylic", "Acrylic", "acrylic"], ["teflon", "Teflon", "teflon"], ["air", "Air", "air"]];
// A section's Comments box: a one-row table with a text column, printed by the report's "notes" block (page item <page>.<id>.text).
const commentsTable = (id) => ({ id, label: "Comments", rowLabel: "", rows: fixed(["Comments"]), columns: [textCol("text", "Comments")] });
// A per-row verdict printed as text (the numeric columns beside it are what the tests read).
const verdict = (cond, id = "ok", label = "Pass / Fail") => calc(id, label, `cases("Pass" "if" ${cond}, "Fail" "otherwise")`, "", 0);
const inRange = (c, k) => `{${c}} >= {const.${k}Min} and {${c}} <= {const.${k}Max}`;

// The ACR acceptable CT numbers, printed under the accuracy table; not editable (they come from the constants the test uses).
const ctLimitCells = mats.flatMap(([id, label, k]) => [calc(id + "Min", label + " minimum", `{const.${k}Min}`, "HU", 0), calc(id + "Max", label + " maximum", `{const.${k}Max}`, "HU", 0)]);
const phantom = { id: "phantom", name: "Phantom Tests", cells: ctLimitCells, tables: [
  { id: "thickness", label: "Image thickness", rowLabel: "Slice", rows: fixed(["Slice 1", "Slice 2", "Slice 3"]), columns: [
    reading("sel", "Selected Scan Width", "mm", [2.5, 5, 7.5]), reading("meas", "Measured Scan Width", "mm"),
    calc("err", "Error", "abs({meas} - {sel})", "mm", 2), verdict("{err} <= {const.thicknessTol}")] },
  { id: "uniformity", label: "CT number uniformity", rowLabel: "Position", rows: fixed(unifRows), columns: [
    reading("avg", "Mean CT Number", "HU"),
    calc("var", "Variance", `cases(abs({avg} - ${ref("phantom", "uniformity", "avg", 1)}) "if" {row.n} > 1, 0 "otherwise")`, "HU", 2),
    calc("ok", "Within 5 HU", 'cases("N/A" "if" {row.n} = 1, "Pass" "if" {var} <= {const.uniformityTol}, "Fail" "otherwise")', "", 0)] },
  { id: "contrast", label: "Low contrast performance", rowLabel: "Technique", rows: fixed(techniques), columns: [
    reading("obj", "25 mm Object Mean CT No.", "HU"), reading("bkg", "Background Mean CT No.", "HU"), reading("bsd", "Background Standard Deviation", "HU"),
    calc("crit", "Pass Criteria", 'cases({const.cnrAdultHead} "if" {row.n} = 1, {const.cnrAdultAbd} "if" {row.n} = 2, {const.cnrPedHead} "if" {row.n} = 3, {const.cnrPedAbd} "otherwise")', "", 1),
    calc("cnr", "Measured CNR", "abs({obj} - {bkg}) / {bsd}", "", 2), calc("margin", "Margin", "{cnr} - {crit}", "", 2), verdict("{margin} >= 0")] },
  { id: "resolution", label: "High contrast (spatial) resolution", rowLabel: "Technique", rows: fixed(["Adult Abdomen", "High Resolution Chest"]), columns: [
    reading("lp", "Measured Resolution", "lp/cm"), calc("crit", "Pass Criteria", 'cases({const.resAbdomen} "if" {row.n} = 1, {const.resChest} "otherwise")', "lp/cm", 0),
    calc("margin", "Margin", "{lp} - {crit}", "lp/cm", 1), verdict("{margin} >= 0")] },
  { id: "ctNumbers", label: "CT number accuracy (calibration)", rowLabel: "Technique", rows: fixed(techniques), columns: [
    ...mats.map(([id, label]) => reading(id, label, "HU")),
    calc("bad", "Failed (1 = yes)", `cases(0 "if" ${inRange("water", "water")} and ${inRange("air", "air")} and ({row.n} != 2 or (${["poly", "acrylic", "teflon"].map((k) => inRange(k, k)).join(" and ")})), 1 "otherwise")`, "", 0),
    verdict("{bad} = 0", "ok", "Within ACR values")] },
  { id: "ctKvp", label: "CT number dependency on kVp", rowLabel: "Measurement", rows: fixed(["1", "2", "3", "4", "5"]), columns: [
    reading("kvp", "kVp", "kV"), textCol("technique", "Technique"), reading("water", "Water CT Number", "HU"),
    calc("bad", "Failed (1 = yes)", 'cases(0 "if" {water} >= {const.waterMin} and {water} <= {const.waterMax}, 1 "otherwise")', "", 0),
    verdict("{bad} = 0", "ok", "Within ACR values")] },
  { id: "distance", label: "Distance measurement accuracy", rowLabel: "", rows: fixed(["Pins"]), columns: [
    reading("actual", "Actual Distance", "mm", [100]), reading("meas", "Measured Distance", "mm"),
    calc("err", "Measurement Error", "{meas} - {actual}", "mm", 2), calc("pct", "Percent Variance", "(1 - {actual} / {meas}) times 100", "%", 2),
    verdict("abs({err}) <= {const.distanceTol}")] },
  { id: "beam", label: "Radiation beam width", rowLabel: "Configuration", rows: fixed(["1", "2", "3", "4"]), columns: [
    reading("chan", "Channels (N)"), reading("t", "Channel Width (T)", "mm"), calc("nominal", "Nominal Beam Width (N x T)", "{chan} times {t}", "mm", 1),
    reading("meas", "Measured Width", "mm"), calc("diff", "Difference", "{meas} - {nominal}", "mm", 1), calc("pct", "Percent Error", "{diff} / {nominal} times 100", "%", 1),
    calc("margin", "Within Limit By", 'cases({const.beamRel} times {nominal} "if" {const.beamRel} times {nominal} > {const.beamAbs}, {const.beamAbs} "otherwise") - abs({diff})', "mm", 1), verdict("{margin} >= 0")] },
] };

// Dosimetry: head phantom (adult, pediatric) and body phantom (adult, pediatric): a setup table (how each protocol was measured; the
// suite allows 20 columns per table) and a readings-and-results table with the same rows. A row is measured Axial (CTDI from the
// chamber length over N x T, CTDIvol = CTDIw / pitch) or Helical (CTDI = reading x helicalK x correction, CTDIvol = CTDIw), as the
// Excel's Canon sheets are done. The body setup also asks which phantom the scanner reports CTDIvol on (Excel: Ped Abd!Y4).
const dosimetryTables = (id, label, rows, slotOf, keys, body) => {
  const pair = (a) => `cases(${a[0]} "if" {row.n} = 1, ${a[1]} "otherwise")`;
  const protocol = (tbl, col) => pair(slotOf.map((s) => ref("protocols", tbl, col, s)));
  const setup = (col) => pair([1, 2].map((r) => ref("dosimetry", id + "Setup", col, r)));
  const k = (prefix) => pair(keys.map((key) => `{const.${prefix}${key}}`));
  // A choice cell is compared where it is read (a cases expression over choices is text, which cannot be compared).
  const picked = (col, text) => `(({row.n} = 1 and ${ref("dosimetry", id + "Setup", col, 1)} = "${text}") or ({row.n} = 2 and ${ref("dosimetry", id + "Setup", col, 2)} = "${text}"))`;
  // Row 1 is the adult protocol, row 2 the pediatric one, whose limit and reference level follow the phantom for the body table.
  const byPhantom = (prefix) => body
    ? `cases({const.${prefix}AdultAbd} "if" {row.n} = 1, {const.${prefix}PedAbd16} "if" ${picked("phantom", "16 cm")}, {const.${prefix}PedAbd32} "otherwise")`
    : pair([`{const.${prefix}AdultHead}`, `{const.${prefix}PedHead}`]);
  const axial = (c) => `{const.ctdiK} times ${setup("cf")} times ${setup("len")} times mean(${c}) / (${setup("nCh")} times ${setup("tCol")}) / 100`;
  const ctdi = (c) => `cases({const.helicalK} times ${setup("cf")} times mean(${c}) "if" ${picked("meas", "Helical")}, ${axial(c)} "otherwise")`;
  const setupTable = { id: id + "Setup", label: label + ": setup", rowLabel: "Protocol", rows: fixed(rows), columns: [
    choice("meas", "Measurement", ["Axial", "Helical"], times(rows.length, "Axial")),
    ...(body ? [choice("phantom", "Phantom CTDIvol is reported on", ["32 cm", "16 cm"], times(rows.length, "32 cm"))] : []),
    reading("nCh", "No. data channels used (N)"), reading("tCol", "Z-axis collimation (T)", "mm"),
    reading("len", "Active Chamber Length", "mm", times(rows.length, 100)), reading("cf", "Chamber Correction Factor", "", times(rows.length, 1)),
    reading("notif", "Dose Notification Value", "mGy")] };
  const readings = { id, label, rowLabel: "Protocol", rows: fixed(rows), columns: [
    reading("c1", "Center 1", "mR"), reading("c2", "Center 2", "mR"), reading("c3", "Center 3", "mR"),
    reading("p1", "12 o'clock 1", "mR"), reading("p2", "12 o'clock 2", "mR"), reading("p3", "12 o'clock 3", "mR"),
    calc("cCtdi", "CTDI at isocenter", ctdi("{c1}, {c2}, {c3}"), "mGy", 2),
    calc("pCtdi", "CTDI at 12 o'clock", ctdi("{p1}, {p2}, {p3}"), "mGy", 2),
    calc("ctdiw", "CTDIw", "2 / 3 times {pCtdi} + 1 / 3 times {cCtdi}", "mGy", 2),
    calc("vol", "CTDIvol", `cases({ctdiw} "if" ${picked("meas", "Helical")}, {ctdiw} / ${protocol("acq", "pitch")} "otherwise")`, "mGy", 2),
    calc("diff", "Difference from displayed", `abs({vol} - ${protocol("recon", "ctdi")}) / ${protocol("recon", "ctdi")} times 100`, "%", 1),
    calc("dlp", "DLP", `{vol} times ${k("dlp")}`, "mGy·cm", 1),
    ...(body ? [calc("ssde", "SSDE", `cases({vol} times {const.ssdeA32} times exp(-{const.ssdeB32} times {const.ssdeAdult}) "if" {row.n} = 1, {vol} times {const.ssdeA16} times exp(-{const.ssdeB16} times {const.ssdePed}) "if" ${picked("phantom", "16 cm")}, {vol} times {const.ssdeA32} times exp(-{const.ssdeB32} times {const.ssdePed}) "otherwise")`, "mGy", 2)] : []),
    calc("eff", "Effective Dose", `{dlp} times ${k("eff")}`, "mSv", 2),
    calc("lim", "ACR pass/fail limit", byPhantom("lim"), "mGy", 0),
    calc("pctLim", "CTDIvol of ACR pass/fail limit", `{vol} / ${byPhantom("lim")} times 100`, "%", 0),
    calc("pctRef", "CTDIvol of ACR reference level", `{vol} / ${byPhantom("ref")} times 100`, "%", 0),
  ] };
  return [setupTable, readings];
};
const dosimetry = { id: "dosimetry", name: "CT Dosimetry", tables: [
  ...dosimetryTables("head", "CTDI head phantom (16 cm diameter PMMA phantom)", ["Adult Head", "Pediatric Head"], [1, 3], ["AdultHead", "PedHead"], false),
  ...dosimetryTables("body", "CTDI body phantom (32 cm diameter PMMA phantom; the 16 cm phantom for a pediatric abdomen reported on it)", ["Adult Abdomen", "Pediatric Abdomen"], [2, 4], ["AdultAbd", "PedAbd"], true),
] };

const smpteLum = ref("monitor", "smpte", "lum"), unifLum = ref("monitor", "uniformity", "lum");
const monitor = { id: "monitor", name: "Video Display", cells: [
  calc("lmax", "Max. Luminance", `max(${smpteLum})`, "cd/m2", 1), calc("lmin", "Min. Luminance", `min(${smpteLum})`, "cd/m2", 2),
  calc("ulmax", "Lmax", `max(${unifLum})`, "cd/m2", 1), calc("ulmin", "Lmin", `min(${unifLum})`, "cd/m2", 1),
  calc("dev", "% Deviation", `200 times (max(${unifLum}) - min(${unifLum})) / (max(${unifLum}) + min(${unifLum}))`, "%", 1)], tables: [
  { id: "smpte", label: "SMPTE steps", rowLabel: "SMPTE Step", rows: fixed(["0", "10", "20", "30", "40", "50", "60", "70", "80", "90", "100"]),
    columns: [reading("step", "Step", "%", [0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100]), reading("lum", "Measured Luminance", "cd/m2")] },
  { id: "uniformity", label: "Luminance uniformity", rowLabel: "Pattern", rows: fixed(["Upper Left", "Upper Right", "Lower Left", "Lower Right", "Center"]),
    columns: [reading("lum", "Measured Luminance", "cd/m2")] },
  commentsTable("comments"),
] };

const shielding = { id: "shielding", name: "Shielding and Scatter", tables: [
  { id: "technique", label: "Technique", rowLabel: "", rows: fixed(["Scan"]), columns: [
    reading("kvp", "kVp", "kV"), reading("mas", "mAs", "mAs"), reading("collimation", "Collimation", "mm"), choice("phantom", "Phantom", ["32 cm", "16 cm", "None"], ["32 cm"]), textCol("probe", "Detection Equipment")] },
  { id: "locations", label: "Scatter measurements", rows: { mode: "open", start: 6, maxRows: 16 }, columns: [
    textCol("location", "Location"), choice("status", "Shielding Status", ["Shielded", "Unshielded"]), reading("rate", "Rate", "mR/hr"), reading("exposure", "Exposure per Scan", "µR")] },
  commentsTable("comments"),
] };
// The comments of the phantom-test and checklist sections: one row, a text column per section (a page holds at most 10 tables).
const sectionComments = { id: "comments", name: "Section Comments", tables: [
  { id: "sections", label: "Section comments", rowLabel: "", rows: fixed(["Comments"]), columns: [
    textCol("alignment", "Scout and alignment light"), textCol("thickness", "Image thickness"), textCol("tableTravel", "Table travel"),
    textCol("uniformity", "CT number uniformity"), textCol("contrast", "Low contrast performance"), textCol("resolution", "Spatial resolution"),
    textCol("artifacts", "Artifacts"), textCol("ctNumbers", "CT number accuracy"), textCol("distance", "Distance accuracy"), textCol("beam", "Beam width"),
    textCol("qc", "Technologist QC"), textCol("compliance", "Regulatory compliance")] },
] };

const examNames = ["Head and Brain WO Contrast", "Neck With Contrast", "C Spine WO Contrast", "Chest WO Contrast", "Chest W Contrast", "Abdomen & Pelvis WO Contrast", "Abdomen & Pelvis W Contrast", "CAP W Contrast"];
const benchmark = { id: "benchmark", name: "Dose Benchmarking", tables: [
  { id: "exams", label: "Displayed radiation dosimetry benchmarking", rowLabel: "Exam", rows: fixed(examNames), columns: [
    reading("ctdi", "This Scanner", "mGy"),
    reading("ad", "Achievable Dose", "mGy", [49, 15, null, 9, 10, 13, 12, 12]), reading("drl", "Diagnostic Reference Level", "mGy", [56, 19, null, 12, 13, 16, 15, 15]),
    reading("dirMean", "ACR DIR Mean", "mGy", [48.6, 13.1, 20.3, 8.2, 9.6, 12.6, 11.9, 12.5]), reading("dir75", "ACR DIR 75th Percentile", "mGy", [55.3, 16.7, 27.7, 10.9, 12.1, 15.3, 14.8, 15.6])] },
  { id: "phantoms", label: "Measured radiation dosimetry benchmarking", rowLabel: "Protocol", rows: fixed(techniques), columns: [
    reading("ad", "Achievable Dose", "mGy", [49, 13, null, 5.4]), reading("drl", "Diagnostic Reference Level", "mGy", [56, 16, null, 7.1]),
    reading("dirMean", "ACR DIR Mean", "mGy", [48.6, 13, 26, 3]), reading("dir75", "ACR DIR 75th Percentile", "mGy", [55.3, 17, 33, 4])] },
] };

// Spectral CT (dual-energy and photon-counting, B4.01): one row per insert of a multi-energy phantom, numbered clockwise from 12
// o'clock (inner ring first) as the spectral insert analysis numbers them; the physicist enters each insert's material and stated value.
const insertRows = fixed(Array.from({ length: 12 }, (_, i) => `Insert ${i + 1}`));
const spectralMaps = ["Virtual monoenergetic images", "Iodine map", "Effective-Z map"];
const spectral = { id: "spectral", name: "Spectral CT", tables: [
  { id: "tested", label: "Spectral images tested (dual-energy and photon-counting scanners)", rowLabel: "Image", rows: fixed(spectralMaps), columns: [
    choice("performed", "Tested", YN, times(spectralMaps.length, "No"))] },
  { id: "vmi", label: "Virtual monoenergetic CT number accuracy", rowLabel: "Insert", rows: insertRows, columns: [
    textCol("material", "Insert"), reading("kev", "Energy", "keV"), reading("nominal", "Stated CT Number", "HU"), reading("meas", "Measured CT Number", "HU"),
    calc("diff", "Difference", "{meas} - {nominal}", "HU", 1), calc("margin", "Within Limit By", "{const.vmiTol} - abs({diff})", "HU", 1), verdict("{margin} >= 0")] },
  { id: "iodine", label: "Iodine concentration accuracy", rowLabel: "Insert", rows: insertRows, columns: [
    textCol("material", "Insert"), reading("nominal", "Stated Iodine", "mg/mL"), reading("meas", "Measured Iodine", "mg/mL"),
    calc("diff", "Difference", "{meas} - {nominal}", "mg/mL", 2),
    calc("margin", "Within Limit By", 'cases({const.iodineRelTol} / 100 times abs({nominal}) "if" {const.iodineRelTol} / 100 times abs({nominal}) > {const.iodineAbsTol}, {const.iodineAbsTol} "otherwise") - abs({diff})', "mg/mL", 2),
    verdict("{margin} >= 0")] },
  { id: "zeff", label: "Effective atomic number accuracy", rowLabel: "Insert", rows: insertRows, columns: [
    textCol("material", "Insert"), reading("nominal", "Stated Effective Z"), reading("meas", "Measured Effective Z"),
    calc("diff", "Difference", "{meas} - {nominal}", "", 2), calc("margin", "Within Limit By", "{const.zeffTol} - abs({diff})", "", 2), verdict("{margin} >= 0")] },
  commentsTable("comments"),
] };

const pages = [protocols, acrdata, phantom, dosimetry, monitor, shielding, benchmark, spectral, sectionComments];


// ---------------------------------------------------------------- tests
const test = (id, name, section, formula, o = {}) => {
  const t = { id, name, section, inputs: [], formula };
  if (o.unit) t.resultUnit = o.unit;
  t.decimals = o.decimals ?? 2;
  const limits = {};
  if (o.min != null) limits.min = String(o.min);
  if (o.max != null) limits.max = String(o.max);
  if (Object.keys(limits).length) t.limits = limits;
  for (const k of ["applies", "criteria", "reference"]) if (o[k]) t[k] = o[k];
  return t;
};
// A judgement the Excel records as a typed Pass/Fail: a checklist test (Pass, Fail or N/A per item, Pass when none fails).
const checklist = (id, name, section, items, criteria, reference = ACR) =>
  ({ id, name, section, kind: "checklist", inputs: items.map(([i, label]) => ({ id: i, label })), criteria, reference });
const ACR = "ACR CT Quality Control Manual";
const protocolItems = slots.flatMap((slot, i) => [["acq", "Acquisition Parameters"], ["reco", "Reconstruction Parameters"], ["dose", "Dose Reduction Techniques"], ["ctdi", "CTDIvol Within Limits"]]
  .map(([k, label]) => [`p${i + 1}${k}`, `${slot}: ${label}`]));
const complianceItems = ["Is dose documented in a retrievable format for all exams?", "Are all required postings present and visible?",
  "Are staff dosimeters reviewed at least quarterly by RSO?", "Do system components function as designed?", "All audible and visual signals functioning correctly?",
  "Are Notification Values turned On?", "Are Alert Values turned On?",
  "Is there a visible signal that indicates when an exposure is occurring?", "Is there an emergency stop switch?",
  "Is there two-way communication between the operator and patient?", "Can the operator continuously observe the patient?", "Are protocols password protected?",
  "Have CT Operating Procedures been established and followed?", "Is the CTDIvol to phantoms within dose limits?", "Has a Quality Control program been established?",
  "Has a performance evaluation been done by a Medical Physicist in the last 14 months?"].map((q, i) => [`q${i + 1}`, q]);
const lum = ref("monitor", "smpte", "lum"), unif = ref("monitor", "uniformity", "lum");
const bad = (t) => `mean(${ref("phantom", t, "bad")}) times count(${ref("phantom", t, "bad")})`;

const tests = [
  checklist("protocolReview", "Review of CT Protocols", "CT Protocols", protocolItems, "Acquisition, reconstruction, dose reduction and CTDIvol acceptable for every protocol reviewed"),
  checklist("scoutAccuracy", "Scout Prescription Accuracy", "Alignment", [["scout", "Scout prescription accurate within ± 2 mm"]], "Scout prescription accurate within ± 2 mm"),
  checklist("alignmentLight", "Alignment Light Accuracy", "Alignment", [["lights", "Internal and external alignment light accurate within ± 2 mm"]], "Alignment lights accurate within ± 2 mm"),
  test("imageThickness", "Image Thickness", "Image Thickness", `max(${ref("phantom", "thickness", "err")})`, { unit: "mm", max: 1.5, criteria: "Measured image thickness within ± 1.5 mm of the selected width", reference: ACR }),
  checklist("tableTravel", "Table Travel Accuracy", "Table Travel", [["travel", "Table increments accurately to within ± 2 mm"]], "Table increments accurately to within ± 2 mm"),
  test("uniformity", "CT Number Uniformity", "CT Number Uniformity", `max(${ref("phantom", "uniformity", "var")})`, { unit: "HU", max: 5, criteria: "Each peripheral ROI within ± 5 HU of the centre ROI", reference: ACR }),
  test("lowContrast", "Low Contrast Performance", "Low Contrast", `min(${ref("phantom", "contrast", "margin")})`, { unit: "CNR above criterion", min: 0, criteria: "CNR at or above the criterion of each protocol (1.0, 1.0, 0.7, 0.4)", reference: ACR }),
  test("spatialResolution", "Spatial Resolution", "Spatial Resolution", `min(${ref("phantom", "resolution", "margin")})`, { unit: "lp/cm above criterion", decimals: 1, min: 0, criteria: "6 lp/cm in the adult abdomen protocol and 8 lp/cm in the high resolution chest protocol", reference: ACR }),
  checklist("artifacts", "Artifact Evaluation", "Artifacts", [["streak", "Streak Artifacts"], ["ring", "Ring Artifacts"], ["other", "Other Artifacts"]], "No streak, ring or other artifacts that affect images"),
  test("ctNumbers", "CT Number Accuracy", "CT Number Accuracy", `${bad("ctNumbers")} + ${bad("ctKvp")}`, { unit: "failed items", decimals: 0, max: 0, criteria: "Water and air within the ACR acceptable values (all five materials for the adult abdomen technique, 120 kVp); water within ± 7 HU at 80, 100 and 140 kVp", reference: ACR }),
  test("dosimetry", "Dosimetry", "Dosimetry", `max(${ref("dosimetry", "head", "diff")}, ${ref("dosimetry", "body", "diff")})`, { unit: "% difference", decimals: 1, max: 20, criteria: "Measured CTDIvol within 20 % of the displayed value", reference: "ACR CT QC Manual; AAPM Report 96" }),
  test("doseLimit", "CTDIvol Within ACR Dose Limits", "Dosimetry", `max(${ref("dosimetry", "head", "pctLim")}, ${ref("dosimetry", "body", "pctLim")})`,
    { unit: "% of ACR pass/fail limit", decimals: 1, max: 100, criteria: "Measured CTDIvol not above the ACR pass/fail limits: adult head 80, adult abdomen 30, pediatric head 40 mGy; pediatric abdomen 10 mGy (32 cm phantom) or 20 mGy (16 cm phantom)", reference: "ACR CT Accreditation Program Testing Instructions (Radiation Dosimetry)" }),
  test("distance", "Distance Measurement Accuracy", "Distance Accuracy", `abs(${ref("phantom", "distance", "err", 1)})`, { unit: "mm", max: 1.5, criteria: "Measured distance between pins within ± 1.5 mm", reference: ACR }),
  test("beamWidth", "Radiation Beam Width", "Beam Width", `min(${ref("phantom", "beam", "margin")})`, { unit: "mm within the limit", decimals: 1, min: 0, criteria: "Within 3 mm or 30 % of N x T, whichever is greater", reference: ACR }),
  test("display", "Acquisition Display Calibration", "Acquisition Display",
    `cases(1 "if" max(${lum}) < {const.lMax} or min(${lum}) > {const.lMin}, 0 "otherwise") + cases(1 "if" 200 times (max(${unif}) - min(${unif})) / (max(${unif}) + min(${unif})) > {const.lumUniformity}, 0 "otherwise")`,
    { unit: "failed checks", decimals: 0, max: 0, criteria: "Lmax ≥ 100 cd/m2, Lmin ≤ 1.2 cd/m2 and luminance non-uniformity ≤ 15 %", reference: ACR }),
  checklist("displayVisual", "Acquisition Display Visual Assessment", "Acquisition Display Visual",
    [["patch95", "95% Patch Visible"], ["patch5", "5% Patch Visible"], ["distortion", "Distortion Acceptable"], ["tearing", "Tearing or Blurring"], ["focus", "Focus Acceptable"]], "SMPTE pattern: both patches visible, no distortion, tearing or blur, focus acceptable"),
  checklist("qcWater", "Water CT Number and SD (Daily)", "Technologist QC", [["water", "Water Number"], ["sdAxial", "Standard Deviation (Axial)"], ["sdHelical", "Standard Deviation (Helical)"]], "Daily: water number ± 5 HU and standard deviation within the action limit"),
  checklist("qcArtifact", "Artifact Evaluation (Daily)", "Technologist QC", [["artifact", "Artifact Evaluation"]], "Daily artifact evaluation performed and clear"),
  checklist("qcWetLaser", "Wet Laser QC (Weekly)", "Technologist QC", [["wet", "Wet Laser QC"]], "Weekly wet laser QC performed (N/A without a wet laser)"),
  checklist("qcVisual", "Visual Checklist (Monthly)", "Technologist QC", [["visual", "Visual Checklist"]], "Monthly visual checklist completed"),
  checklist("qcDryLaser", "Dry Laser QC (Monthly)", "Technologist QC", [["dry", "Dry Laser QC"]], "Monthly dry laser QC performed (N/A without a dry laser)"),
  checklist("qcDisplay", "Acquisition Display QC (Monthly)", "Technologist QC", [["display", "Acquisition Display QC"]], "Monthly acquisition display QC performed"),
  checklist("compliance", "Regulatory Compliance", "Regulatory Compliance", complianceItems, "Every safety, dose and procedure item satisfied", "State regulations; ACR"),
  checklist("shielding", "Radiation Shielding Evaluation", "Shielding and Scatter", [["shielding", "Radiation shielding evaluation"]], "Barriers effective at the measured locations", "NCRP 147"),
  checklist("scatter", "Scatter Measurements", "Shielding and Scatter", [["scatter", "Scatter measurements"]], "Scatter exposure rates at the measured locations acceptable", "NCRP 147"),
  test("spectralVmi", "Virtual Monoenergetic CT Number Accuracy", "Spectral CT", `min(${ref("spectral", "vmi", "margin")})`,
    { unit: "HU within the limit", decimals: 1, min: 0, applies: `${ref("spectral", "tested", "performed", 1)} = "Yes"`,
      criteria: "Every insert's VMI CT number within the practice limit (constant vmiTol, 15 HU) of its stated value at the energy tested (N/A unless VMIs are marked tested)", reference: "Practice limit; vendor specification" }),
  test("spectralIodine", "Iodine Concentration Accuracy", "Spectral CT", `min(${ref("spectral", "iodine", "margin")})`,
    { unit: "mg/mL within the limit", decimals: 2, min: 0, applies: `${ref("spectral", "tested", "performed", 2)} = "Yes"`,
      criteria: "Every insert's measured iodine within 0.5 mg/mL or 10 % of its stated concentration, whichever is larger (constants iodineAbsTol, iodineRelTol; N/A unless the iodine map is marked tested)", reference: "Practice limit; Jacobsen et al., Radiology 2018" }),
  test("spectralZeff", "Effective Atomic Number Accuracy", "Spectral CT", `min(${ref("spectral", "zeff", "margin")})`,
    { unit: "within the limit", decimals: 2, min: 0, applies: `${ref("spectral", "tested", "performed", 3)} = "Yes"`,
      criteria: "Every insert's effective Z within 0.5 of its stated value, where the scanner gives an effective-Z map (constant zeffTol; N/A unless it is marked tested)", reference: "Practice limit; Goodsitt et al., Med Phys 2011" }),
  checklist("benchmarking", "Radiation Dose Benchmarking", "Dose Benchmarking", [["benchmark", "Dose benchmarking reviewed"]],
    "Measured and displayed CTDIvol reviewed against the ACR reference levels, achievable doses and diagnostic reference levels; a value above a reference level calls for review, not failure", "ACR CT Accreditation Program"),
];

// ---------------------------------------------------------------- walkthroughs (the practice's ACR 464 phantom routine)
const ACR464 = "Scan the ACR 464 (Gammex) phantom with the protocol named in the Protocol Review page.";
const walk = {
  protocolReview: ["Review the site's clinical protocols against ACR requirements.", ["Enter the six protocols on the Protocol Review page: acquisition, reconstruction, CTDIvol and dose reduction, as the console shows them.", "Mark each protocol's four review items Pass or Fail (N/A for a protocol that is not reviewed)."]],
  scoutAccuracy: ["Check the scout prescription lands where it was planned.", ["Scan the phantom with the scout, prescribe at a known position and compare the scan position.", "Mark Pass if within ± 2 mm."]],
  alignmentLight: ["Check the internal and external alignment lights.", ["Compare the light positions with the scan position of a prescribed slice.", "Mark Pass if within ± 2 mm."]],
  imageThickness: ["Check reconstructed image thickness against the selected width.", [ACR464, "Reconstruct axial images at the listed widths and measure each image thickness twice; enter the average beside the selected width."]],
  tableTravel: ["Check the table moves as indicated.", ["Index the table a known distance and compare the measured travel and return position.", "Mark Pass if within ± 2 mm."]],
  uniformity: ["Check CT number uniformity across the uniform module.", [ACR464, "Place a 200 mm² ROI at the centre and at 3, 6, 9 and 12 o'clock of the uniform module and enter each mean CT number."]],
  lowContrast: ["Check contrast-to-noise at 25 mm in the low contrast module.", [ACR464, "For each technique enter the 25 mm object mean, the background mean and the background standard deviation."]],
  spatialResolution: ["Check high contrast resolution with the line-pair module.", ["Scan the adult abdomen and high resolution chest protocols and enter the smallest group of line pairs resolved."]],
  artifacts: ["Look for streak, ring and other artifacts in the uniform module.", ["Review the uniform images at a narrow window, mark each artifact type Pass or Fail and describe any artifact in the test's notes."]],
  ctNumbers: ["Check CT number accuracy of the module materials and of water against kVp.", [ACR464, "Measure the five materials for each technique (adult head and abdomen, pediatric head and abdomen), then water at the other kVp settings."]],
  dosimetry: ["Measure CTDIvol in the head and body phantoms and compare it with the console.", ["Scan the protocols with a 100 mm pencil chamber at the centre and at 12 o'clock of the head and body phantoms, three exposures each.", "Choose Axial or Helical for each protocol, then enter N, T, chamber length and the readings; the pitch and displayed CTDIvol come from the Protocol Review page.", "For the pediatric abdomen, choose the phantom the scanner uses to report CTDIvol (32 cm or 16 cm)."]],
  doseLimit: ["Check the measured CTDIvol is within the ACR accreditation dose limits.", ["The measured CTDIvol of the head and body phantoms (CTDI Dosimetry page) is compared with the ACR pass/fail limit of each protocol.", "For the pediatric abdomen, choose the phantom (32 cm or 16 cm) the scanner reports CTDIvol on; its limit is 10 or 20 mGy."]],
  distance: ["Check distance measurement with the two pins 100 mm apart.", ["Measure the distance between the pins with the console caliper and enter it."]],
  beamWidth: ["Check the radiation beam width against N × T.", ["Expose film or a dosimeter strip at each collimation tested and enter N, T and the measured width."]],
  displayVisual: ["Answer the SMPTE visual checks.", ["Display the SMPTE pattern on the acquisition monitor and mark each visual check Pass or Fail."]],
  display: ["Check the acquisition display with the SMPTE pattern and a photometer.", ["Enter the luminance of every SMPTE step and of the five uniformity patches (the visual checks are the separate test above)."]],
  qcWater: ["Review the technologist's daily water number and noise records.", ["Mark water number and the axial and helical standard deviations Pass or Fail against the action limits."]],
  qcArtifact: ["Review the daily artifact evaluation.", ["Mark Pass if the daily artifact check is performed and clear."]],
  qcWetLaser: ["Review the weekly wet laser QC.", ["Mark Pass, Fail or N/A (no wet laser)."]],
  qcVisual: ["Review the monthly visual checklist.", ["Mark Pass if the checklist was completed for the review period."]],
  qcDryLaser: ["Review the monthly dry laser QC.", ["Mark Pass, Fail or N/A (no dry laser)."]],
  qcDisplay: ["Review the monthly acquisition display QC.", ["Mark Pass if completed for the review period."]],
  compliance: ["Complete the regulatory compliance assessment.", ["Answer the safety, dose evaluation and procedures questions; any No fails the assessment."]],
  shielding: ["Judge the shielding barriers from the scatter measurements.", ["Measure the rate in front of and behind each barrier with the scatter probe and list the locations.", "Mark the overall shielding evaluation Pass or Fail."]],
  scatter: ["Judge the scatter exposure rates.", ["Mark the scatter measurements Pass or Fail from the exposure per scan at each location."]],
  spectralVmi: ["Check the virtual monoenergetic CT numbers of a multi-energy phantom (dual-energy or photon-counting scanners only).", ["Scan the multi-energy phantom with the spectral protocol and reconstruct virtual monoenergetic images at the energy to test (for example 70 keV).", "Open the series in the DICOM viewer and run the multi-energy phantom analysis: it numbers the inserts clockwise from 12 o'clock, inner ring first, and Fill readings brings the measured values here.", "Enter each insert's material, the energy and its stated CT number from the phantom's data sheet; the images are marked tested on the Spectral CT page (Fill readings does it)."]],
  spectralIodine: ["Check iodine quantification on the iodine map.", ["Reconstruct the iodine (material) map of the same scan and run the multi-energy phantom analysis on it (set the value scale if the scanner stores the map scaled).", "Enter each iodine insert's stated concentration; inserts without iodine can be left empty."]],
  spectralZeff: ["Check the effective atomic number map, where the scanner offers one.", ["Reconstruct the effective-Z map and run the multi-energy phantom analysis on it.", "Enter each insert's stated effective Z from the phantom's data sheet."]],
  benchmarking: ["Compare the measured and displayed CTDIvol with the benchmarks.", ["The measured CTDIvol of the Dosimetry page is shown as a percent of the ACR reference level of each protocol; enter the displayed values of the common exams for the benchmarking table.", "Mark Pass when the review shows no concern. A value above a reference level calls for review, not failure; the ACR pass/fail limits are tested under Dosimetry."]],
};
for (const t of tests) { const [purpose, steps] = walk[t.id] ?? walk.displayVisual; t.walkthrough = { purpose, steps }; }

// ---------------------------------------------------------------- vendor layers (override layers by make)
// One patchPage per page per layer: tablePatches collects { page: { table: columnPatch } } and emits a single op per page.
const pageOps = (spec) => Object.entries(spec).map(([page, tables]) => ({ op: "patchPage", id: page, set: { tables: Object.fromEntries(Object.entries(tables).map(([t, p]) => [t, p])) } }));
const colPatch = (o) => ({ columns: Object.fromEntries(Object.entries(o).map(([c, p]) => [c, p])) });
const labels = (o) => colPatch(Object.fromEntries(Object.entries(o).map(([c, l]) => [c, { label: l }])));
const formulas = (o) => colPatch(Object.fromEntries(Object.entries(o).map(([c, f]) => [c, { formula: f }])));
const refLabels = (a, b, c) => ({ protocols: { recon: labels({ ref1: a, ref2: b, ref3: c }) } });
const overrides = [
  { make: "GE", note: "GE labels: Smart mA noise index and ASiR. The GE template hides the pediatric dosimetry and shielding sheets when they are not performed: leave those rows empty and their sections do not print.",
    ops: pageOps(refLabels("Noise Index", "mA Range", "ASiR Setting")) },
  { make: "Canon", note: "Canon labels: SURE Exposure. (The Canon template sample measured CTDI helically: choose Helical in the dosimetry tables.)",
    ops: pageOps(refLabels("SURE Exposure Control", "mA Range", "Noise Setting")) },
  { make: "Philips", note: "Philips template: internal alignment light only; noise index and mAs for average labels.",
    ops: [...pageOps(refLabels("Noise Index", "mAs for Average", "ASiR Setting")),
      { op: "patch", id: "alignmentLight", set: { criteria: "Internal alignment light accurate within ± 2 mm" } }] },
  { make: "Fujifilm", note: "Fujifilm labels: IntelliEC target SD, mA range, Intelli IPV.", ops: pageOps(refLabels("IntelliEC Target SD", "mA Range", "Intelli IPV")) },
];

writeSuite({ dir: here, file: "ct.olympus-suite.json", modality: "CT", name: "CT Annual Physics Evaluation (ACR)",
  description: "Annual CT performance evaluation to the ACR CT Accreditation Program testing instructions, with the practice's report layout",
  changeNote: "From the practice's CT templates (Siemens V3, GE V3, Canon V1, Philips V1, Fuji V1).",
  definition: {
    equipment: ["ACR 464 CT accreditation phantom (Gammex)", "CTDI head (16 cm) and body (32 cm) PMMA phantoms", "100 mm pencil ion chamber or Unfors X2 CT sensor", "Photometer", "Scatter probe"],
    generalNotes: ["Built from the practice's CT templates: Siemens V3 (May 2026), GE V3 (May 2026), Canon V1 (Aug 2026), Philips V1 (Jun 2026), Fuji V1 (Jun 2026)."],
    constants: K, pages, tests, overrides } });
