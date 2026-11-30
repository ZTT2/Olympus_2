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
  ["lMax", 90, "cd/m2", "Display maximum luminance, at least"], ["lMin", 1.2, "cd/m2", "Display minimum luminance, at most"],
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
  ["refPedHead", 35, "mGy", "ACR reference level, pediatric head"], ["refPedAbd", 7.5, "mGy", "ACR reference level, pediatric abdomen"],
  ["canonKHead", 0.00869, "mGy/mR", "Canon: exposure to dose, adult head and abdomen"],
  ["canonKPedHeadCentre", 0.00875, "mGy/mR", "Canon: pediatric head, centre"], ["canonKPedHeadPeriphery", 0.008675, "mGy/mR", "Canon: pediatric head, periphery"],
]);

// ---------------------------------------------------------------- pages
const slots = ["Adult Head (Cerebrum)", "Adult Abdomen (Mid-Liver)", "Pediatric Head", "Pediatric Abdomen", "High Resolution Chest", "Additional Protocol"];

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
const inRange = (c, k) => `{${c}} >= {const.${k}Min} and {${c}} <= {const.${k}Max}`;

const phantom = { id: "phantom", name: "Phantom Tests", tables: [
  { id: "thickness", label: "Image thickness", rowLabel: "Slice", rows: fixed(["Slice 1", "Slice 2", "Slice 3"]), columns: [
    reading("sel", "Selected Scan Width", "mm", [2.5, 5, 7.5]), reading("meas", "Measured Scan Width", "mm"),
    calc("err", "Error", "abs({meas} - {sel})", "mm", 2)] },
  { id: "uniformity", label: "CT number uniformity", rowLabel: "Position", rows: fixed(unifRows), columns: [
    reading("avg", "Mean CT Number", "HU"),
    calc("var", "Variance", `cases(abs({avg} - ${ref("phantom", "uniformity", "avg", 1)}) "if" {row.n} > 1, 0 "otherwise")`, "HU", 2)] },
  { id: "contrast", label: "Low contrast performance", rowLabel: "Technique", rows: fixed(techniques), columns: [
    reading("obj", "25 mm Object Mean CT No.", "HU"), reading("bkg", "Background Mean CT No.", "HU"), reading("bsd", "Background Standard Deviation", "HU"),
    calc("crit", "Pass Criteria", 'cases({const.cnrAdultHead} "if" {row.n} = 1, {const.cnrAdultAbd} "if" {row.n} = 2, {const.cnrPedHead} "if" {row.n} = 3, {const.cnrPedAbd} "otherwise")', "", 1),
    calc("cnr", "Measured CNR", "abs({obj} - {bkg}) / {bsd}", "", 2), calc("margin", "Margin", "{cnr} - {crit}", "", 2)] },
  { id: "resolution", label: "High contrast (spatial) resolution", rowLabel: "Technique", rows: fixed(["Adult Abdomen", "High Resolution Chest"]), columns: [
    reading("lp", "Measured Resolution", "lp/cm"), calc("crit", "Pass Criteria", 'cases({const.resAbdomen} "if" {row.n} = 1, {const.resChest} "otherwise")', "lp/cm", 0),
    calc("margin", "Margin", "{lp} - {crit}", "lp/cm", 1)] },
  { id: "ctNumbers", label: "CT number accuracy (calibration)", rowLabel: "Technique", rows: fixed(techniques), columns: [
    ...mats.map(([id, label]) => reading(id, label, "HU")),
    calc("bad", "Failed (1 = yes)", `cases(0 "if" ${inRange("water", "water")} and ${inRange("air", "air")}, 1 "otherwise")`, "", 0)] },
  { id: "ctLimits", label: "Acceptable values", rowLabel: "", rows: fixed(["Minimum", "Maximum"]), columns: [
    reading("water", "Water", "HU", [-7, 7]), reading("poly", "Polyethylene", "HU", [-107, -84]), reading("acrylic", "Acrylic", "HU", [110, 135]),
    reading("teflon", "Teflon", "HU", [850, 970]), reading("air", "Air", "HU", [-1005, -970])] },
  { id: "ctKvp", label: "CT number dependency on kVp", rowLabel: "kVp", rows: fixed(["80 kVp", "100 kVp", "140 kVp"]), columns: [
    textCol("technique", "Technique"), reading("water", "Water CT Number", "HU"),
    calc("bad", "Failed (1 = yes)", 'cases(0 "if" {water} > {const.waterMin} and {water} < {const.waterMax}, 1 "otherwise")', "", 0)] },
  { id: "distance", label: "Distance measurement accuracy", rowLabel: "", rows: fixed(["Pins"]), columns: [
    reading("actual", "Actual Distance", "mm", [100]), reading("meas", "Measured Distance", "mm"),
    calc("err", "Measurement Error", "{meas} - {actual}", "mm", 2), calc("pct", "Percent Variance", "(1 - {actual} / {meas}) times 100", "%", 2)] },
  { id: "beam", label: "Radiation beam width", rowLabel: "Configuration", rows: fixed(["1", "2", "3", "4"]), columns: [
    reading("chan", "Channels (N)"), reading("t", "Channel Width (T)", "mm"), calc("nominal", "Nominal Beam Width (N x T)", "{chan} times {t}", "mm", 1),
    reading("meas", "Measured Width", "mm"), calc("diff", "Difference", "{meas} - {nominal}", "mm", 1), calc("pct", "Percent Error", "{diff} / {nominal} times 100", "%", 1),
    calc("excess", "Beyond 3 mm or 30%", 'abs({diff}) - cases({const.beamRel} times {nominal} "if" {const.beamRel} times {nominal} > {const.beamAbs}, {const.beamAbs} "otherwise")', "mm", 1)] },
] };

// Dosimetry: head phantom (adult, pediatric) and body phantom (adult, pediatric) tables with the same columns.
// slotOf maps a table row to its Protocol Review row; keys name the per-phantom constants.
const dosimetryTable = (id, label, rows, slotOf, keys, body) => {
  const pair = (a) => `cases(${a[0]} "if" {row.n} = 1, ${a[1]} "otherwise")`;
  const protocol = (tbl, col) => pair(slotOf.map((s) => ref("protocols", tbl, col, s)));
  const k = (prefix) => pair(keys.map((key) => `{const.${prefix}${key}}`));
  const ctdi = (avg, c) => `{const.ctdiK} times {cf} times {len} times mean(${c}) / ({nCh} times {tCol}) / 100`;
  const cols = [
    reading("nCh", "No. data channels used (N)"), reading("tCol", "Z-axis collimation (T)", "mm"),
    reading("len", "Active Chamber Length", "mm", times(rows.length, 100)), reading("cf", "Chamber Correction Factor", "", times(rows.length, 1)),
    reading("c1", "Center 1", "mR"), reading("c2", "Center 2", "mR"), reading("c3", "Center 3", "mR"),
    reading("p1", "12 o'clock 1", "mR"), reading("p2", "12 o'clock 2", "mR"), reading("p3", "12 o'clock 3", "mR"),
    calc("cCtdi", "CTDI at isocenter", ctdi("c", "{c1}, {c2}, {c3}"), "mGy", 2),
    calc("pCtdi", "CTDI at 12 o'clock", ctdi("p", "{p1}, {p2}, {p3}"), "mGy", 2),
    calc("ctdiw", "CTDIw", "2 / 3 times {pCtdi} + 1 / 3 times {cCtdi}", "mGy", 2),
    calc("vol", "CTDIvol", `{ctdiw} / ${protocol("acq", "pitch")}`, "mGy", 2),
    calc("diff", "Difference from displayed", `abs({vol} - ${protocol("recon", "ctdi")}) / ${protocol("recon", "ctdi")} times 100`, "%", 1),
    calc("dlp", "DLP", `{vol} times ${k("dlp")}`, "mGy·cm", 1),
    ...(body ? [calc("ssde", "SSDE", `cases({vol} times {const.ssdeA32} times exp(-{const.ssdeB32} times {const.ssdeAdult}) "if" {row.n} = 1, {vol} times {const.ssdeA16} times exp(-{const.ssdeB16} times {const.ssdePed}) "if" {unit.smallBodyPhantom} = "16 cm", {vol} times {const.ssdeA32} times exp(-{const.ssdeB32} times {const.ssdePed}) "otherwise")`, "mGy", 2)] : []),
    calc("eff", "Effective Dose", `{dlp} times ${k("eff")}`, "mSv", 2),
    reading("notif", "Dose Notification Value", "mGy"),
    calc("pctRef", "CTDIvol of ACR reference level", `{vol} / ${k("ref")} times 100`, "%", 0),
  ];
  return { id, label, rowLabel: "Protocol", rows: fixed(rows), columns: cols };
};
const dosimetry = { id: "dosimetry", name: "CT Dosimetry", tables: [
  dosimetryTable("head", "CTDI head phantom (16 cm diameter PMMA phantom)", ["Adult Head", "Pediatric Head"], [1, 3], ["AdultHead", "PedHead"], false),
  dosimetryTable("body", "CTDI body phantom (32 cm diameter PMMA phantom)", ["Adult Abdomen", "Pediatric Abdomen"], [2, 4], ["AdultAbd", "PedAbd"], true),
] };

const monitor = { id: "monitor", name: "Video Display", tables: [
  { id: "smpte", label: "SMPTE steps", rowLabel: "SMPTE Step", rows: fixed(["0", "10", "20", "30", "40", "50", "60", "70", "80", "90", "100"]),
    columns: [reading("step", "Step", "%", [0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100]), reading("lum", "Measured Luminance", "cd/m2")] },
  { id: "uniformity", label: "Luminance uniformity", rowLabel: "Pattern", rows: fixed(["Upper Left", "Upper Right", "Lower Left", "Lower Right", "Center"]),
    columns: [reading("lum", "Measured Luminance", "cd/m2")] },
] };

const shielding = { id: "shielding", name: "Shielding and Scatter", tables: [
  { id: "technique", label: "Technique", rowLabel: "", rows: fixed(["Scan"]), columns: [
    reading("kvp", "kVp", "kV"), reading("mas", "mAs", "mAs"), reading("collimation", "Collimation", "mm"), choice("phantom", "Phantom", ["32 cm", "16 cm", "None"], ["32 cm"]), textCol("probe", "Detection Equipment")] },
  { id: "locations", label: "Scatter measurements", rows: { mode: "open", start: 6, maxRows: 16 }, columns: [
    textCol("location", "Location"), choice("status", "Shielding Status", ["Shielded", "Unshielded"]), reading("rate", "Rate", "mR/hr"), reading("exposure", "Exposure per Scan", "µR")] },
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

const pages = [protocols, acrdata, phantom, dosimetry, monitor, shielding, benchmark];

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
  test("ctNumbers", "CT Number Accuracy", "CT Number Accuracy", `${bad("ctNumbers")} + ${bad("ctKvp")}`, { unit: "failed items", decimals: 0, max: 0, criteria: "Water and air within the ACR acceptable values; water within ± 7 HU at 80, 100 and 140 kVp", reference: ACR }),
  test("dosimetry", "Dosimetry", "Dosimetry", `max(${ref("dosimetry", "head", "diff")}, ${ref("dosimetry", "body", "diff")})`, { unit: "% difference", decimals: 1, max: 20, criteria: "Measured CTDIvol within 20 % of the displayed value", reference: "ACR CT QC Manual; AAPM Report 96" }),
  test("distance", "Distance Measurement Accuracy", "Distance Accuracy", `abs(${ref("phantom", "distance", "err", 1)})`, { unit: "mm", max: 1.5, criteria: "Measured distance between pins within ± 1.5 mm", reference: ACR }),
  test("beamWidth", "Radiation Beam Width", "Beam Width", `max(${ref("phantom", "beam", "excess")})`, { unit: "mm over the limit", decimals: 1, max: 0, criteria: "Within 3 mm or 30 % of N x T, whichever is greater", reference: ACR }),
  test("display", "Acquisition Display Calibration", "Acquisition Display",
    `cases(1 "if" max(${lum}) < {const.lMax} or min(${lum}) > {const.lMin}, 0 "otherwise") + cases(1 "if" 200 times (max(${unif}) - min(${unif})) / (max(${unif}) + min(${unif})) > {const.lumUniformity}, 0 "otherwise")`,
    { unit: "failed checks", decimals: 0, max: 0, criteria: "Lmax ≥ 90 cd/m2, Lmin ≤ 1.2 cd/m2 and luminance non-uniformity ≤ 15 %", reference: ACR }),
  checklist("displayVisual", "Acquisition Display Visual Assessment", "Acquisition Display Visual",
    [["patch95", "95% Patch Visible"], ["patch5", "5% Patch Visible"], ["distortion", "Distortion Acceptable"], ["tearing", "Tearing or Blurring"], ["focus", "Focus Acceptable"]], "SMPTE pattern: both patches visible, no distortion, tearing or blur, focus acceptable"),
  checklist("qcWater", "Water CT Number and SD (Daily)", "Technologist QC", [["water", "Water Number"], ["sdAxial", "Standard Deviation (Axial)"], ["sdHelical", "Standard Deviation (Helical)"]], "Daily: water number ± 5 HU and standard deviation within the action limit"),
  checklist("qcArtifact", "Artifact Evaluation (Daily)", "Technologist QC", [["artifact", "Artifact Evaluation"]], "Daily artifact evaluation performed and clear"),
  checklist("qcWetLaser", "Wet Laser QC (Weekly)", "Technologist QC", [["wet", "Wet Laser QC"]], "Weekly wet laser QC performed (N/A without a wet laser)"),
  checklist("qcVisual", "Visual Checklist (Monthly)", "Technologist QC", [["visual", "Visual Checklist"]], "Monthly visual checklist completed"),
  checklist("qcDryLaser", "Dry Laser QC (Monthly)", "Technologist QC", [["dry", "Dry Laser QC"]], "Monthly dry laser QC performed (N/A without a dry laser)"),
  checklist("qcDisplay", "Acquisition Display QC (Monthly)", "Technologist QC", [["display", "Acquisition Display QC"]], "Monthly acquisition display QC performed"),
  checklist("compliance", "Regulatory Compliance", "Radiation Safety", complianceItems, "Every safety, dose and procedure item satisfied", "State regulations; ACR"),
  checklist("shielding", "Radiation Shielding Evaluation", "Radiation Safety", [["shielding", "Radiation shielding evaluation"]], "Barriers effective at the measured locations", "NCRP 147"),
  checklist("scatter", "Scatter Measurements", "Radiation Safety", [["scatter", "Scatter measurements"]], "Scatter exposure rates at the measured locations acceptable", "NCRP 147"),
  test("benchmarking", "Radiation Dose Benchmarking", "Radiation Safety", `max(${ref("dosimetry", "head", "pctRef")}, ${ref("dosimetry", "body", "pctRef")})`, { unit: "% of ACR reference level", decimals: 0, max: 100, criteria: "Measured CTDIvol not above the ACR reference level of each protocol", reference: "ACR CT Accreditation Program" }),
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
  artifacts: ["Look for streak, ring and other artifacts in the uniform module.", ["Review the uniform images at a narrow window, then mark each artifact type Present and Pass or Fail, describing any artifact."]],
  ctNumbers: ["Check CT number accuracy of the module materials and of water against kVp.", [ACR464, "Measure the five materials for each technique (adult head and abdomen, pediatric head and abdomen), then water at the other kVp settings."]],
  dosimetry: ["Measure CTDIvol in the head and body phantoms and compare it with the console.", ["Scan the protocols with a 100 mm pencil chamber at the centre and at 12 o'clock of the head and body phantoms, three exposures each.", "Enter N, T, chamber length and the readings; the pitch and displayed CTDIvol come from the Protocol Review page."]],
  distance: ["Check distance measurement with the two pins 100 mm apart.", ["Measure the distance between the pins with the console caliper and enter it."]],
  beamWidth: ["Check the radiation beam width against N × T.", ["Expose film or a dosimeter strip at each collimation tested and enter N, T and the measured width."]],
  displayVisual: ["Answer the SMPTE visual checks.", ["Display the SMPTE pattern on the acquisition monitor and mark each visual check Pass or Fail."]],
  display: ["Check the acquisition display with the SMPTE pattern and a photometer.", ["Enter the luminance of every SMPTE step, the five uniformity patches, and answer the five visual checks."]],
  qcWater: ["Review the technologist's daily water number and noise records.", ["Mark water number and the axial and helical standard deviations Pass or Fail against the action limits."]],
  qcArtifact: ["Review the daily artifact evaluation.", ["Mark Pass if the daily artifact check is performed and clear."]],
  qcWetLaser: ["Review the weekly wet laser QC.", ["Mark Pass, Fail or N/A (no wet laser)."]],
  qcVisual: ["Review the monthly visual checklist.", ["Mark Pass if the checklist was completed for the review period."]],
  qcDryLaser: ["Review the monthly dry laser QC.", ["Mark Pass, Fail or N/A (no dry laser)."]],
  qcDisplay: ["Review the monthly acquisition display QC.", ["Mark Pass if completed for the review period."]],
  compliance: ["Complete the regulatory compliance assessment.", ["Answer the safety, dose evaluation and procedures questions; any No fails the assessment."]],
  shielding: ["Judge the shielding barriers from the scatter measurements.", ["Measure the rate in front of and behind each barrier with the scatter probe and list the locations.", "Mark the overall shielding evaluation Pass or Fail."]],
  scatter: ["Judge the scatter exposure rates.", ["Mark the scatter measurements Pass or Fail from the exposure per scan at each location."]],
  benchmarking: ["Compare the measured CTDIvol with the ACR reference levels.", ["The CTDIvol measured on the Dosimetry page is compared with the ACR reference level of each protocol; enter the displayed values of the common exams for the benchmarking table."]],
};
for (const t of tests) { const [purpose, steps] = walk[t.id] ?? walk.displayVisual; t.walkthrough = { purpose, steps }; }

// ---------------------------------------------------------------- vendor layers (override layers by make)
// One patchPage per page per layer: tablePatches collects { page: { table: columnPatch } } and emits a single op per page.
const pageOps = (spec) => Object.entries(spec).map(([page, tables]) => ({ op: "patchPage", id: page, set: { tables: Object.fromEntries(Object.entries(tables).map(([t, p]) => [t, p])) } }));
const colPatch = (o) => ({ columns: Object.fromEntries(Object.entries(o).map(([c, p]) => [c, p])) });
const labels = (o) => colPatch(Object.fromEntries(Object.entries(o).map(([c, l]) => [c, { label: l }])));
const formulas = (o) => colPatch(Object.fromEntries(Object.entries(o).map(([c, f]) => [c, { formula: f }])));
const refLabels = (a, b, c) => ({ protocols: { recon: labels({ ref1: a, ref2: b, ref3: c }) } });
const canonK = (head, centre) => head ? `cases({const.canonKHead} "if" {row.n} = 1, ${centre ? "{const.canonKPedHeadCentre}" : "{const.canonKPedHeadPeriphery}"} "otherwise")` : "{const.canonKHead}";
const canonDose = (head) => formulas({
  cCtdi: `mean({c1}, {c2}, {c3}) times ${canonK(head, true)}`, pCtdi: `mean({p1}, {p2}, {p3}) times ${canonK(head, false)}`, vol: "{ctdiw}" });
const overrides = [
  { make: "GE", note: "GE labels: Smart mA noise index and ASiR; the pediatric dosimetry and shielding sheets are hidden in the template (leave them empty when not performed).",
    ops: pageOps(refLabels("Noise Index", "mA Range", "ASiR Setting")) },
  { make: "Canon", note: "Canon dosimetry: the CTDI readings are converted with the practice's fixed mR to mGy factors and CTDIvol equals CTDIw (helical measurement); SURE Exposure labels; 135 kVp in place of 140 kVp.",
    ops: pageOps({ ...refLabels("SURE Exposure Control", "mA Range", "Noise Setting"),
      dosimetry: { head: canonDose(true), body: canonDose(false) },
      phantom: { ctKvp: { rows: { labels: ["80 kVp", "100 kVp", "135 kVp"] } } } }) },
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
