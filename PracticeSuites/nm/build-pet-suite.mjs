// Builds the PET suite from the practice's "PET Template V2 Apr 2025" (PET/CT; the Excel has one set of sheets for every vendor).
// Run: node build-pet-suite.mjs  ->  nm-pet.olympus-suite.json
// The Excel's only vendor switch is the Software Vendor choice on the summary page (General Electric / Siemens / Toshiba), which sets
// the sensitivity limits; only the GE limits are filled in (the Siemens and Canon cells read "INSERT ... VALUE"), so one set of limits
// serves all three and no make layers are needed. The CT tests apply when the unit's Hybrid field is PET/CT (see the README).
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reading, calc, choice, fixed, constants, writeSuite } from "../common/suite-kit.mjs";
import { PFN, VIS, same, failCount, text, findings, test, pages as gammaPages, tests as gammaTests } from "./build-suites.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const pages = [];
const REF = "AAPM Report 126; ACR PET Accreditation Program";
const CT = { when: '{unit.hybrid} = "PET/CT"' };
const setup = (cols) => ({ id: "setup", label: "Acquisition parameters", rowLabel: "", rows: fixed(["Acquisition"]), columns: cols });
const petCols = [reading("beds", "Beds"), reading("timeBed", "Time/Bed", "min"), text("matrix", "Matrix"), reading("zoom", "Zoom"), text("isotope", "Isotope"), reading("activity", "Activity", "mCi")];
const ctCols = [reading("topoMas", "Topo mAs"), reading("topoKvp", "Topo kVp"), reading("mas", "mAs"), reading("kvp", "kVp"), reading("slices", "No. slices"), reading("thickness", "Slice thickness", "mm")];
const reconCols = [text("recon", "Reconstruction"), reading("iterations", "Iterations"), reading("subsets", "Subsets"), text("filter", "Filter"), text("setting", "Setting")];
const answer = (n, items = PFN) => [choice("answer", "Pass / Fail", items, same(n, "Pass")), findings(n)];
const ROD_ROWS = ["12.7 mm", "11.1 mm", "9.5 mm", "7.9 mm", "6.4 mm", "4.8 mm"];

const ct = { id: "ct", label: "CT acquisition parameters", rowLabel: "", rows: fixed(["Acquisition"]), columns: ctCols };
const recon = { id: "recon", label: "Reconstruction techniques", rowLabel: "", rows: fixed(["Reconstruction"]), columns: reconCols.concat([reading("thickness", "Slice thickness", "mm")]) };
pages.push({ id: "resolution", name: "Spatial Resolution", tables: [setup(petCols), ct, { id: "recon", label: "Reconstruction techniques", rowLabel: "", rows: fixed(["Reconstruction"]), columns: reconCols.concat([reading("thickness", "Slice thickness", "mm")]) },
  { id: "rods", label: "Rods", rowLabel: "Rods", rows: fixed(ROD_ROWS), columns: [choice("seen", "Visualized", VIS, same(6, "Visualized")), findings(6)] }] });
pages.push({ id: "countRate", name: "Count Rate Performance", tables: [
  { id: "run", label: "Count rate", rowLabel: "Phantom", rows: fixed(["Count rate run"]), columns: [text("mode", "Mode"), reading("activity", "Phantom activity", "mCi"), reading("time", "Time", "min"),
    reading("total", "Total counts"), reading("randoms", "Randoms"), calc("trues", "Net true", "{total} - {randoms}", null, 0), reading("rate", "Count rate", "kcps")] },
  { id: "check", label: "Result", rowLabel: "Result", rows: fixed(["Count rate performance (optional)"]), columns: answer(1) }] });
pages.push({ id: "sensitivity", name: "Sensitivity", cells: [reading("factor", "Sensitivity correction factor"), reading("activityFactor", "Activity correction factor")],
  tables: [{ id: "check", label: "Activity correction factor", rowLabel: "Result", rows: fixed(["Activity correction factor within 2 to 12"]), columns: answer(1) }] });
const SLICES = Array.from({ length: 12 }, (_, i) => `Slice row ${i + 1}`);
pages.push({ id: "uniformity", name: "Image Uniformity", cells: [reading("activity", "Activity at scan time", "mCi")], tables: [
  { id: "slices", label: "Mean activity concentration", rowLabel: "Row", rows: fixed(SLICES), columns: [reading("slice", "Slice"), reading("roiTop", "ROI 12 o'clock", "kBq/ml"), reading("roiRight", "ROI 3 o'clock", "kBq/ml"),
    reading("roiBottom", "ROI 6 o'clock", "kBq/ml"), reading("roiLeft", "ROI 9 o'clock", "kBq/ml"), reading("roiCenter", "ROI center", "kBq/ml"),
    calc("integral", "Integral uniformity", "(max({roiTop}, {roiRight}, {roiBottom}, {roiLeft}, {roiCenter}) - min({roiTop}, {roiRight}, {roiBottom}, {roiLeft}, {roiCenter})) / (max({roiTop}, {roiRight}, {roiBottom}, {roiLeft}, {roiCenter}) + min({roiTop}, {roiRight}, {roiBottom}, {roiLeft}, {roiCenter})) times 100", "%", 2)] }] });
pages.push({ id: "imageQuality", name: "Image Quality Phantom", tables: [
  setup(petCols), ct, recon,
  { id: "doses", label: "Doses", rowLabel: "Dose", rows: fixed(["FDG dose (A)", "FDG dose (B)", "Test dose 1", "Test dose 2"]), columns: [reading("dose", "Dose"), text("time", "Time")] },
  { id: "uniformity", label: "Uniformity", rowLabel: "Check", rows: fixed(["Coefficient of variation", "Visual inspection"]), columns: answer(2) },
  { id: "rods", label: "Resolution rods", rowLabel: "Rods", rows: fixed(ROD_ROWS), columns: [choice("seen", "Visualized", VIS, same(6, "Visualized")), findings(6)] },
  { id: "cylinders", label: "Contrast cylinders", rowLabel: "Cylinders", rows: fixed(["25 mm", "16 mm", "12 mm", "8 mm", "Bone", "Air", "Water"]), columns: [choice("seen", "Visualized", VIS, same(7, "Visualized")), findings(7)] }] });
pages.push({ id: "ctNumber", name: "Accuracy of CT Number", tables: [
  { id: "materials", label: "CT numbers", rowLabel: "Phantom material", rows: fixed(["Bone", "Air", "Water"]), columns: [reading("hu", "CT number", "HU"),
    calc("lo", "Minimum", 'cases({const.boneMin} "if" {row.n} = 1, {const.airMin} "if" {row.n} = 2, {const.waterMin} "otherwise")', "HU", 0),
    calc("hi", "Maximum", 'cases({const.boneMax} "if" {row.n} = 1, {const.airMax} "if" {row.n} = 2, {const.waterMax} "otherwise")', "HU", 0),
    calc("mu", "Linear attenuation coefficient", "{hu} times 0.096 / 1000 + 0.096", "1/cm", 4)] }] });
pages.push({ id: "suv", name: "Accuracy of SUV Measurement", tables: [
  { id: "values", label: "Measured SUVs", rowLabel: "Cylinders", rows: fixed(["25 mm", "16 mm", "12 mm", "8 mm", "Bone", "Air", "Water", "Background"]),
    columns: [reading("minSuv", "Min"), reading("meanSuv", "Mean"), reading("maxSuv", "Max")] },
  { id: "check", label: "Air and water to bone", rowLabel: "Result", rows: fixed(["Min. air or water to min. bone"]), columns: answer(1) }] });
pages.push({ id: "coreg", name: "Image Co-registration", tables: [
  { id: "alignment", label: "PET/CT gantry alignment", rowLabel: "Result", rows: fixed(["Adequate alignment between the fused PET and CT data sets"]), columns: answer(1) },
  { id: "position", label: "Distance between PET and CT", rowLabel: "Point source position", rows: fixed(["Center of FOV (0,1)", "Center of FOV (0,10)", "Center of FOV (10,0)", "1/4 of FOV (0,1)", "1/4 of FOV (0,10)", "1/4 of FOV (10,0)"]),
    columns: [reading("distance", "Distance", "mm"), reading("tolerance", "Tolerance (pixel size)", "mm"), calc("over", "Over tolerance", "cases({distance} - {tolerance} + 0.0001 \"if\" {distance} >= {tolerance}, 0 \"otherwise\")", "mm", 2)] }] });
const monitor = JSON.parse(JSON.stringify(gammaPages.find((p) => p.id === "monitor"))); monitor.name = "Processing Monitor"; pages.push(monitor);
const INTERLOCKS = [["Gantry Housing", "Gantry housing inspected for damage"], ["Gantry Housing", "Gantry housing intact and adequately secured"], ["Cables", "Cables inspected for damage"], ["Cables", "Cables secured and void of fraying or exposed wiring"],
  ["Switches", "All switches functioning correctly"], ["Switches", "No errors noted when powering the camera on/off"], ["Gantry Controls & Motions", "Gantry controls functioning as designed"], ["Gantry Controls & Motions", "Gantry motions performed as designed"],
  ["Angle Indicators", "Angle indicators were accurate"], ["Table", "Table is free of damage"], ["Table", "Table is capable of supporting patient loads"], ["Table", "Table motion is adequate for the system"],
  ["Emergency Stop", "All emergency stop switches are operable"], ["Emergency Stop", "Emergency stop switches functioning as designed"], ["Safety", "Mechanical safety evaluation"], ["Safety", "Electrical safety evaluation"]];
pages.push({ id: "interlocks", name: "Camera Interlocks & Safety Evaluation", tables: [{ id: "items", label: "Camera interlocks and safety", rowLabel: "Checklist item", rows: fixed(INTERLOCKS.map((p) => p[1])),
  columns: [choice("category", "Category", [...new Set(INTERLOCKS.map((p) => p[0]))], INTERLOCKS.map((p) => p[0])), ...answer(INTERLOCKS.length)] }] });
const counting = [["Constancy"], ["Linearity"], ["Accuracy"]];
pages.push({ id: "doseCal", name: "Dose Calibrator", tables: [{ id: "calibrator", label: "Dose calibrator", rowLabel: "Test", rows: fixed(counting.map((r) => r[0])), columns: [text("date", "Test Date"), ...answer(3)] }] });
const QC = [["Daily QA (DQA)", "Daily"], ["Normalization", "Weekly"], ["Well Counter Calibration", "Quarterly"], ["PET Jaszczak Phantom", "Biannually"], ["CT Calibration/Checks", "Daily"], ["CT DQA", "Daily"], ["CT Monthly QA", "Monthly"]];
pages.push({ id: "techQc", name: "Technologist QC Evaluation", tables: [
  { id: "qc", label: "Technologist QC evaluation", rowLabel: "Test", rows: fixed(QC.map((r) => r[0])), columns: [text("frequency", "Test Frequency", QC.map((r) => r[1])), text("lastDone", "Last Performed"), ...answer(QC.length)] },
  { id: "review", label: "Review", rowLabel: "", rows: fixed(["Technologist QC"]), columns: [text("dates", "Review Dates"), text("missing", "Missing QC?", ["None"]), reading("weeks", "Weeks reviewed")] }] });

const T = (p, t, c, i) => `{data.${p}.${t}.${c}${i ? `.${i}` : ""}}`;
const bad = (c) => `cases(1 "if" ${c}, 0 "otherwise")`;
const hu = (i, lo, hi) => bad(`${T("ctNumber", "materials", "hu", i)} < {const.${lo}} or ${T("ctNumber", "materials", "hu", i)} > {const.${hi}}`);
const suv = (i, c) => T("suv", "values", c, i);
const tests = [
  test("spatialResolution", "Spatial Resolution", "Spatial resolution", `${bad(`${T("resolution", "rods", "seen", 3)} = "Not Visualized"`)}`, { unit: "rods not visualized", decimals: 0, max: 0, criteria: "Rods of 9.5 mm and larger visualized", reference: REF }),
  test("countRate", "Count Rate Performance (optional)", "Count rate performance", failCount("countRate.check.answer", 1), { unit: "failed", decimals: 0, max: 0, criteria: "Count rate within the manufacturer's specification", reference: REF }),
  test("sensitivity", "Sensitivity", "Sensitivity", T("sensitivity", null, "factor").replace(".null", ""), { unit: "", decimals: 2, min: "{const.sensMin}", max: "{const.sensMax}", criteria: "Sensitivity correction factor within 0.8 to 1.5 (GE; the Excel gives no Siemens or Canon limits)", reference: REF }),
  test("imageUniformity", "Image Uniformity", "Image uniformity", "max({data.uniformity.slices.integral})", { unit: "%", max: "{const.petUniformity}", criteria: "Integral uniformity within each slice ≤ 5 %", reference: REF }),
  test("imageQuality", "Image Quality Phantom", "Image quality phantom",
    `${failCount("imageQuality.uniformity.answer", 2)} + ${bad(`${T("imageQuality", "rods", "seen", 3)} = "Not Visualized"`)} + ${bad(`${T("imageQuality", "cylinders", "seen", 3)} = "Not Visualized"`)} + ${bad(`${T("imageQuality", "cylinders", "seen", 5)} = "Not Visualized"`)} + ${bad(`${T("imageQuality", "cylinders", "seen", 6)} = "Not Visualized"`)} + ${bad(`${T("imageQuality", "cylinders", "seen", 7)} = "Not Visualized"`)}`,
    { unit: "failed", decimals: 0, max: 0, criteria: "Uniform, 9.5 mm rods, 12 mm cylinder and bone, air and water inserts visualized", reference: REF }),
  test("ctNumber", "Accuracy of CT Number", "Accuracy of CT number", `${hu(1, "boneMin", "boneMax")} + ${hu(2, "airMin", "airMax")} + ${hu(3, "waterMin", "waterMax")}`,
    { unit: "out of range", decimals: 0, max: 0, criteria: "Bone 850 to 970 HU, air -1005 to -970 HU, water -7 to 7 HU", reference: REF, ...CT }),
  test("suvAccuracy", "Accuracy of SUV Measurement", "Accuracy of SUV",
    `${bad(`${suv(1, "maxSuv")} <= {const.suvLow} or ${suv(1, "maxSuv")} >= {const.suvHigh}`)} + ${bad(`${suv(8, "meanSuv")} <= 0.9 or ${suv(8, "meanSuv")} >= 1.1`)} + ${bad(`${suv(2, "maxSuv")} / ${suv(1, "maxSuv")} <= 0.7`)} + ${failCount("suv.check.answer", 1)}`,
    { unit: "failed", decimals: 0, max: 0, criteria: "25 mm vial SUV 1.87 to 2.91, background mean SUV 0.9 to 1.1, 16 mm / 25 mm vial ratio above 0.7", reference: REF }),
  test("coRegistration", "Image Co-registration", "Image co-registration", `max({data.coreg.position.over}) + ${failCount("coreg.alignment.answer", 1)}`,
    { unit: "mm over", decimals: 2, max: 0, criteria: "PET to CT distance below the pixel size at every point source position", reference: REF, ...CT }),
  { ...gammaTests.find((t) => t.id === "videoDisplay"), name: "Processing Monitor", section: "Processing monitor" },
  test("interlocks", "Camera Interlocks", "Camera interlocks and safety", failCount("interlocks.items.answer", INTERLOCKS.length), { unit: "failed", decimals: 0, max: 0, criteria: "Every item passes or is not applicable", reference: REF }),
  test("doseCal", "Dose Calibrator", "Dose calibrator", failCount("doseCal.calibrator.answer", 3), { unit: "failed", decimals: 0, max: 0, criteria: "Constancy, linearity and accuracy records pass", reference: REF }),
  test("techQc", "Technologist QC Evaluation", "Technologist QC", failCount("techQc.qc.answer", QC.length), { unit: "failed", decimals: 0, max: 0, criteria: "Physicist's review of the technologist's routine PET and CT QC", reference: REF }),
];
const wt = {
  spatialResolution: ["Image the resolution rods.", ["Choose Visualized or Not Visualized per rod size.", "The 9.5 mm rods must be seen."]],
  countRate: ["Record the count rate run (optional).", ["Enter total counts and randoms; net trues are calculated.", "Mark Pass or Fail against the manufacturer's specification."]],
  sensitivity: ["Record the sensitivity correction factor.", ["Enter the factor from the system's QC report.", "It must fall in the manufacturer's range."]],
  imageUniformity: ["Measure the uniformity across slices.", ["Place the five ROIs on each slice and enter the mean activity concentration.", "Integral uniformity is calculated per slice."]],
  imageQuality: ["Evaluate the ACR PET phantom image.", ["Judge the uniform section, rods, cylinders and inserts."]],
  ctNumber: ["Measure the CT numbers of the bone, air and water inserts.", ["Enter the mean HU of each insert."]],
  suvAccuracy: ["Check the SUV accuracy.", ["Enter the min, mean and max SUV of each cylinder and the background."]],
  coRegistration: ["Check the PET to CT registration.", ["Enter the distance between the PET and CT point source centers and the tolerance (pixel size)."]],
  videoDisplay: ["Check the display with the SMPTE pattern.", ["Measure the luminance of each SMPTE step and the five uniformity patches.", "Check the 95 % and 5 % patches, distortion, tearing and focus."]],
  interlocks: ["Inspect the gantry, cables, switches, table and emergency stops.", ["Answer Pass, Fail or N/A for each item."]],
  doseCal: ["Review the dose calibrator records.", ["Enter the test dates and Pass or Fail."]],
  techQc: ["Review the technologist's QC records.", ["Enter the dates and Pass or Fail."]],
};
for (const t of tests) { const [purpose, steps] = wt[t.id]; t.walkthrough = { purpose, steps }; }

writeSuite({ dir: here, file: "nm-pet.olympus-suite.json", modality: "Nuclear Medicine (PET)", name: "PET",
  description: "Annual PET/CT physics evaluation (AAPM Report 126, ACR PET Accreditation Program)",
  changeNote: "From the practice's PET Template V2 (Apr 2025).",
  definition: { equipment: ["ACR PET phantom", "Dose calibrator", "Photometer and SMPTE pattern"],
    generalNotes: ["Built from the practice's PET template; one suite for every vendor (the Excel's vendor choice only sets the sensitivity limits)."],
    constants: constants([["sensMin", 0.8, "", "Sensitivity correction factor minimum"], ["sensMax", 1.5, "", "Sensitivity correction factor maximum"], ["petUniformity", 5, "%", "Integral uniformity limit"], ["uniformityLimit", 30, "%", "Luminance uniformity limit"],
      ["boneMin", 850, "HU", "Bone minimum"], ["boneMax", 970, "HU", "Bone maximum"], ["airMin", -1005, "HU", "Air minimum"], ["airMax", -970, "HU", "Air maximum"], ["waterMin", -7, "HU", "Water minimum"], ["waterMax", 7, "HU", "Water maximum"],
      ["suvLow", 1.87, "", "25 mm vial SUV low"], ["suvHigh", 2.91, "", "25 mm vial SUV high"], ["lmaxMinimum", 90, "Cd/m2", "Lmax minimum"], ["lminMaximum", 1.2, "Cd/m2", "Lmin maximum"]]),
    pages, tests, overrides: [] } });
