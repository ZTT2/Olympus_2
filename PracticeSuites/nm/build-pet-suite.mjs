// Builds the PET suite from the practice's "PET Template V2 Apr 2025" (PET/CT; the Excel has one set of sheets for every vendor).
// Run: node build-pet-suite.mjs  ->  nm-pet.olympus-suite.json
// The Excel's only vendor switch is the Software Vendor choice on the summary page (General Electric / Siemens / Toshiba), which sets
// the sensitivity quantity and its limits; only the GE limits are known (the Siemens and Canon cells read "INSERT ... VALUE"). The base
// suite records the sensitivity factor as informational; the GE layer judges it (0.8 to 1.5), and the Siemens and Canon layers only name
// the quantity (ECAT calibration factor, Volume SUV Bias) until their limits are known. The CT tests apply when the unit's Hybrid field
// is PET/CT (see the README).
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reading, calc, choice, fixed, constants, writeSuite } from "../common/suite-kit.mjs";
import { addComments } from "./notes.mjs";
import { PFN, VIS, same, failCount, text, test, pages as gammaPages, tests as gammaTests } from "./build-suites.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const pages = [];
const REF = "AAPM Report 126; ACR PET Accreditation Program";
const CT = { when: '{unit.hybrid} = "PET/CT"' };
const setup = (cols) => ({ id: "setup", label: "Acquisition parameters", rowLabel: "", rows: fixed(["Acquisition"]), columns: cols });
const petCols = [reading("beds", "Beds"), reading("timeBed", "Time/Bed", "min"), text("matrix", "Matrix"), reading("zoom", "Zoom"), text("isotope", "Isotope"), reading("activity", "Activity", "mCi")];
const ctCols = [reading("topoMas", "Topo mAs"), reading("topoKvp", "Topo kVp"), reading("mas", "mAs"), reading("kvp", "kVp"), reading("slices", "No. slices"), reading("thickness", "Slice thickness", "mm")];
const reconCols = [text("recon", "Reconstruction"), reading("iterations", "Iterations"), reading("subsets", "Subsets"), text("filter", "Filter"), text("setting", "Setting")];
const answer = (n, items = PFN) => [choice("answer", "Pass / Fail", items)];
const ROD_ROWS = ["12.7 mm", "11.1 mm", "9.5 mm", "7.9 mm", "6.4 mm", "4.8 mm"];

const ct = { id: "ct", label: "CT acquisition parameters", rowLabel: "", rows: fixed(["Acquisition"]), columns: ctCols };
const recon = { id: "recon", label: "Reconstruction techniques", rowLabel: "", rows: fixed(["Reconstruction"]), columns: reconCols.concat([reading("thickness", "Slice thickness", "mm")]) };
pages.push({ id: "resolution", name: "Spatial Resolution", tables: [setup(petCols), ct, { id: "recon", label: "Reconstruction techniques", rowLabel: "", rows: fixed(["Reconstruction"]), columns: reconCols.concat([reading("thickness", "Slice thickness", "mm")]) },
  { id: "rods", label: "Rods", rowLabel: "Rods", rows: fixed(ROD_ROWS), columns: [choice("seen", "Visualized", VIS)] }] });
pages.push({ id: "countRate", name: "Count Rate Performance", tables: [
  { id: "run", label: "Count rate", rowLabel: "Phantom", rows: fixed(["Count rate run"]), columns: [text("mode", "Mode"), reading("activity", "Phantom activity", "mCi"), reading("time", "Time", "min"),
    reading("total", "Total counts"), reading("randoms", "Randoms"), reading("rate", "Count rate", "kcps")] },
  { id: "check", label: "Result", rowLabel: "Result", rows: fixed(["Count rate performance (optional)"]), columns: answer(1) }] });
pages.push({ id: "sensitivity", name: "Sensitivity", cells: [reading("factor", "Sensitivity correction factor"), reading("activityFactor", "Activity correction factor")], tables: [] });
const SLICES = Array.from({ length: 12 }, (_, i) => `Slice row ${i + 1}`);
// Across slices (Excel H35:AF35, over every slice row rather than the template's three blank ones): per ROI position, (max - min) / (max + min) of its mean activity concentration.
const across = (col) => `(max({data.uniformity.slices.${col}}) - min({data.uniformity.slices.${col}})) / (max({data.uniformity.slices.${col}}) + min({data.uniformity.slices.${col}})) times 100`;
pages.push({ id: "uniformity", name: "Image Uniformity", cells: [reading("activity", "Activity at scan time", "mCi"),
  calc("acrossTop", "Across slices, ROI 12 o'clock", across("roiTop"), "%", 2), calc("acrossRight", "Across slices, ROI 3 o'clock", across("roiRight"), "%", 2),
  calc("acrossBottom", "Across slices, ROI 6 o'clock", across("roiBottom"), "%", 2), calc("acrossLeft", "Across slices, ROI 9 o'clock", across("roiLeft"), "%", 2),
  calc("acrossCenter", "Across slices, ROI center", across("roiCenter"), "%", 2)], tables: [
  { id: "slices", label: "Mean activity concentration", rowLabel: "Row", rows: fixed(SLICES), columns: [reading("slice", "Slice"), reading("roiTop", "ROI 12 o'clock", "kBq/ml"), reading("roiRight", "ROI 3 o'clock", "kBq/ml"),
    reading("roiBottom", "ROI 6 o'clock", "kBq/ml"), reading("roiLeft", "ROI 9 o'clock", "kBq/ml"), reading("roiCenter", "ROI center", "kBq/ml"),
    calc("integral", "Integral uniformity", "(max({roiTop}, {roiRight}, {roiBottom}, {roiLeft}, {roiCenter}) - min({roiTop}, {roiRight}, {roiBottom}, {roiLeft}, {roiCenter})) / (max({roiTop}, {roiRight}, {roiBottom}, {roiLeft}, {roiCenter}) + min({roiTop}, {roiRight}, {roiBottom}, {roiLeft}, {roiCenter})) times 100", "%", 2)] }] });
pages.push({ id: "imageQuality", name: "Image Quality Phantom",
  cells: [calc("ratioBA", "FDG doses: B/A", "{data.imageQuality.doses.dose.3} / {data.imageQuality.doses.dose.2}", null, 2), calc("ratioTest", "Test doses: 1/2", "{data.imageQuality.doses.dose.4} / {data.imageQuality.doses.dose.5}", null, 2)], tables: [
  setup(petCols), ct, recon,
  { id: "doses", label: "Doses", rowLabel: "Dose", rows: fixed(["Patient dose", "FDG dose (A)", "FDG dose (B)", "Test dose 1", "Test dose 2", "Actual start time"]), columns: [reading("dose", "Dose"), text("time", "Time")] },
  { id: "uniformity", label: "Uniformity", rowLabel: "Check", rows: fixed(["Coefficient of variation", "Visual inspection"]), columns: answer(2) },
  { id: "rods", label: "Resolution rods", rowLabel: "Rods", rows: fixed(ROD_ROWS), columns: [choice("seen", "Visualized", VIS)] },
  { id: "cylinders", label: "Contrast cylinders", rowLabel: "Cylinders", rows: fixed(["25 mm", "16 mm", "12 mm", "8 mm", "Bone", "Air", "Water"]), columns: [choice("seen", "Visualized", VIS)] }] });
pages.push({ id: "ctNumber", name: "Accuracy of CT Number", tables: [
  { id: "materials", label: "CT numbers", rowLabel: "Phantom material", rows: fixed(["Bone", "Air", "Water"]), columns: [reading("hu", "CT number", "HU"),
    calc("lo", "Minimum", 'cases({const.boneMin} "if" {row.n} = 1, {const.airMin} "if" {row.n} = 2, {const.waterMin} "otherwise")', "HU", 0),
    calc("hi", "Maximum", 'cases({const.boneMax} "if" {row.n} = 1, {const.airMax} "if" {row.n} = 2, {const.waterMax} "otherwise")', "HU", 0),
    calc("mu", "Linear attenuation coefficient", "{hu} times 0.096 / 1000 + 0.096", "1/cm", 4)] }] });
const SU = (i, c) => `{data.suv.values.${c}.${i}}`;     // rows: 25 mm, 16 mm, 12 mm, 8 mm, bone, air, water, background
pages.push({ id: "suv", name: "Accuracy of SUV Measurement", cells: [
  calc("bk25", "25 mm max SUV / mean background", `${SU(1, "maxSuv")} / ${SU(8, "meanSuv")}`, null, 2), calc("bk16", "16 mm max SUV / mean background", `${SU(2, "maxSuv")} / ${SU(8, "meanSuv")}`, null, 2),
  calc("bk12", "12 mm max SUV / mean background", `${SU(3, "maxSuv")} / ${SU(8, "meanSuv")}`, null, 2),
  calc("r16", "16 mm / 25 mm max SUV", `${SU(2, "maxSuv")} / ${SU(1, "maxSuv")}`, null, 2), calc("r12", "12 mm / 25 mm max SUV", `${SU(3, "maxSuv")} / ${SU(1, "maxSuv")}`, null, 2),
  calc("airBone", "Min SUV air / bone", `${SU(6, "minSuv")} / ${SU(5, "minSuv")}`, null, 2), calc("waterBone", "Min SUV water / bone", `${SU(7, "minSuv")} / ${SU(5, "minSuv")}`, null, 2)], tables: [
  { id: "values", label: "Measured SUVs", rowLabel: "Cylinders", rows: fixed(["25 mm", "16 mm", "12 mm", "8 mm", "Bone", "Air", "Water", "Background"]),
    columns: [reading("minSuv", "Min"), reading("meanSuv", "Mean"), reading("maxSuv", "Max")] },
  { id: "check", label: "Air and water to bone", rowLabel: "Result", rows: fixed(["Min. air or water to min. bone"]), columns: answer(1) }] });
pages.push({ id: "coreg", name: "Image Co-registration", tables: [
  { id: "alignment", label: "PET/CT gantry alignment", rowLabel: "Result", rows: fixed(["Adequate alignment between the fused PET and CT data sets"]), columns: answer(1) },
  { id: "position", label: "Distance between PET and CT", rowLabel: "Point source position", rows: fixed(["Center of FOV (0,1)", "Center of FOV (0,10)", "Center of FOV (10,0)", "1/4 of FOV (0,1)", "1/4 of FOV (0,10)", "1/4 of FOV (10,0)"]),
    columns: [reading("distance", "Distance", "mm"), reading("tolerance", "Tolerance (pixel size)", "mm"), calc("over", "Distance minus tolerance", "{distance} - {tolerance}", "mm", 2)] }] });
const monitor = JSON.parse(JSON.stringify(gammaPages.find((p) => p.id === "monitor"))); monitor.name = "Processing Monitor"; pages.push(monitor);
const INTERLOCKS = [["Gantry Housing", "Gantry housing inspected for damage"], ["Gantry Housing", "Gantry housing intact and adequately secured"], ["Cables", "Cables inspected for damage"], ["Cables", "Cables secured and void of fraying or exposed wiring"],
  ["Switches", "All switches functioning correctly"], ["Switches", "No errors noted when powering the camera on/off"], ["Gantry Controls & Motions", "Gantry controls functioning as designed"], ["Gantry Controls & Motions", "Gantry motions performed as designed"],
  ["Angle Indicators", "Angle indicators were accurate"], ["Table", "Table is free of damage"], ["Table", "Table is capable of supporting patient loads"], ["Table", "Table motion is adequate for the system"],
  ["Emergency Stop", "All emergency stop switches are operable"], ["Emergency Stop", "Emergency stop switches functioning as designed"], ["Safety", "Mechanical safety evaluation"], ["Safety", "Electrical safety evaluation"]];
pages.push({ id: "interlocks", name: "Camera Interlocks & Safety Evaluation", tables: [{ id: "items", label: "Camera interlocks and safety", rowLabel: "Checklist item", rows: fixed(INTERLOCKS.map((p) => p[1])),
  columns: [choice("category", "Category", [...new Set(INTERLOCKS.map((p) => p[0]))], INTERLOCKS.map((p) => p[0])), ...answer(INTERLOCKS.length)] }] });
const counting = [["Constancy"], ["Linearity"], ["Accuracy"]];
pages.push({ id: "doseCal", name: "Dose Calibrator", tables: [{ id: "calibrator", label: "Dose calibrator", rowLabel: "Test", rows: fixed(counting.map((r) => r[0])), columns: [text("date", "Test Date"), ...answer(3)] }] });
const QC = [["Daily QA (DQA)", "Daily"], ["Normalization", "Weekly"], ["Well Counter Calibration", "Quarterly"], ["PET Jaszczak Phantom", "Biannually"], ["CT Calibration/Checks", "Daily"], ["CT DQA", "Daily"], ["CT Monthly QA", "Monthly"], ["Display QC (SMPTE evaluation)", "Annually"]];
pages.push({ id: "techQc", name: "Technologist QC Evaluation", tables: [
  { id: "qc", label: "Technologist QC evaluation", rowLabel: "Test", rows: fixed(QC.map((r) => r[0])), columns: [text("frequency", "Test Frequency", QC.map((r) => r[1])), text("lastDone", "Last Performed"), ...answer(QC.length)] },
  { id: "review", label: "Review", rowLabel: "", rows: fixed(["Technologist QC"]), columns: [text("dates", "Review Dates"), text("missing", "Missing QC?", ["None"])] }] });

const T = (p, t, c, i) => `{data.${p}.${t}.${c}${i ? `.${i}` : ""}}`;
const bad = (c) => `cases(1 "if" ${c}, 0 "otherwise")`;
const hu = (i, lo, hi) => bad(`${T("ctNumber", "materials", "hu", i)} < {const.${lo}} or ${T("ctNumber", "materials", "hu", i)} > {const.${hi}}`);
const suv = (i, c) => T("suv", "values", c, i);
const tests = [
  test("spatialResolution", "Spatial Resolution", "Spatial resolution", `${bad(`${T("resolution", "rods", "seen", 3)} = "Not Visualized"`)}`, { unit: "rods not visualized", decimals: 0, max: 0, criteria: "Rods of 9.5 mm and larger visualized", reference: REF }),
  test("countRate", "Count Rate Performance (optional)", "Count rate performance", failCount("countRate.check.answer", 1), { unit: "failed", decimals: 0, max: 0, criteria: "Count rate within the manufacturer's specification", reference: REF }),
  test("sensitivity", "Sensitivity", "Sensitivity", "{data.sensitivity.factor}", { kind: "informational", unit: "", decimals: 2,
    criteria: "Informational: the vendor's sensitivity quantity (the practice's template gives limits for GE only; see the GE layer)", reference: REF }),
  test("activityFactor", "Activity Correction Factor", "Sensitivity", "{data.sensitivity.activityFactor}", { unit: "", decimals: 2, min: "{const.activityMin}", max: "{const.activityMax}",
    criteria: "Activity correction factor within 2 to 12", reference: REF }),
  test("imageUniformity", "Image Uniformity", "Image uniformity",
    "max(max({data.uniformity.slices.integral}), max({data.uniformity.acrossTop}, {data.uniformity.acrossRight}, {data.uniformity.acrossBottom}, {data.uniformity.acrossLeft}, {data.uniformity.acrossCenter}))",
    { unit: "%", max: "{const.petUniformity}", criteria: "Integral uniformity within each slice and, per ROI position, across the slices ≤ 5 %", reference: "AAPM Report 126; ACR PET Accreditation Program; practice template" }),
  test("imageQuality", "Image Quality Phantom", "Image quality phantom",
    `${failCount("imageQuality.uniformity.answer", 2)} + ${bad(`${T("imageQuality", "rods", "seen", 3)} = "Not Visualized"`)} + ${bad(`${T("imageQuality", "cylinders", "seen", 3)} = "Not Visualized"`)}`,
    { unit: "failed", decimals: 0, max: 0, criteria: "Uniform, 9.5 mm rods and 12 mm cylinder visualized (as the Excel's Phantom sheet)", reference: REF }),
  test("ctNumber", "Accuracy of CT Number", "Accuracy of CT number", `${hu(1, "boneMin", "boneMax")} + ${hu(2, "airMin", "airMax")} + ${hu(3, "waterMin", "waterMax")}`,
    { unit: "out of range", decimals: 0, max: 0, criteria: "Bone 850 to 970 HU, air -1005 to -970 HU, water -7 to 7 HU", reference: REF, ...CT }),
  test("suvAccuracy", "Accuracy of SUV Measurement", "Accuracy of SUV",
    `${bad(`${suv(1, "maxSuv")} <= {const.suvLow} or ${suv(1, "maxSuv")} >= {const.suvHigh}`)} + ${bad(`${suv(8, "meanSuv")} < {const.suvBkgLow} or ${suv(8, "meanSuv")} > {const.suvBkgHigh}`)} + ${bad(`${suv(2, "maxSuv")} / ${suv(1, "maxSuv")} <= {const.suvRatio}`)} + ${failCount("suv.check.answer", 1)}`,
    { unit: "failed", decimals: 0, max: 0, criteria: "25 mm cylinder max SUV above 1.8 and below 2.8, mean background SUV 0.85 to 1.15, 16 mm / 25 mm ratio above 0.7 (ACR PET Phantom Instructions, SUV Analysis Worksheet)",
      reference: "ACR PET Phantom Instructions (PETPhantomInstructions.pdf), Evaluation of SUV Analysis Worksheet: Mean Bkgd 0.85 - 1.15; 25 mm cylinder >1.8 - <2.8; 16/25 ratio >.7" }),
  test("coRegistrationAlignment", "Image Co-registration: Gantry Alignment", "Image co-registration", failCount("coreg.alignment.answer", 1),
    { unit: "failed", decimals: 0, max: 0, criteria: "Adequate alignment between the fused PET and CT data sets", reference: REF, ...CT }),
  test("coRegistration", "Image Co-registration: PET to CT Distance", "Image co-registration", "max({data.coreg.position.over})",
    { unit: "mm", decimals: 2, max: 0, maxExclusive: true, criteria: "PET to CT distance below the pixel size at every point source position (distance equal to the pixel size fails)", reference: REF, ...CT }),
  { ...gammaTests.find((t) => t.id === "videoDisplay"), name: "Processing Monitor", section: "Processing monitor" },
  test("interlocks", "Camera Interlocks", "Camera interlocks and safety", failCount("interlocks.items.answer", INTERLOCKS.length), { unit: "failed", decimals: 0, max: 0, criteria: "Every item passes or is not applicable", reference: REF }),
  test("doseCal", "Dose Calibrator", "Dose calibrator", failCount("doseCal.calibrator.answer", 3), { unit: "failed", decimals: 0, max: 0, criteria: "Constancy, linearity and accuracy records pass", reference: REF }),
  test("techQc", "Technologist QC Evaluation", "Technologist QC", failCount("techQc.qc.answer", QC.length), { unit: "failed", decimals: 0, max: 0, criteria: "Physicist's review of the technologist's routine PET and CT QC", reference: REF }),
];
const wt = {
  spatialResolution: ["Image the resolution rods.", ["Choose Visualized or Not Visualized per rod size.", "The 9.5 mm rods must be seen."]],
  countRate: ["Record the count rate run (optional).", ["Enter the total count rate; total counts and randoms are optional.", "Mark Pass or Fail against the manufacturer's specification."]],
  sensitivity: ["Record the vendor's sensitivity quantity.", ["Enter the sensitivity correction factor (GE), ECAT calibration factor (Siemens) or Volume SUV Bias (Canon) from the system's QC report.", "GE units are judged against 0.8 to 1.5; the other vendors' limits are not known yet, so the value is recorded only."]],
  activityFactor: ["Record the activity correction factor.", ["Enter the activity correction factor from the system's QC report.", "It must fall in 2 to 12."]],
  imageUniformity: ["Measure the uniformity across slices.", ["Place the five ROIs on each slice and enter the mean activity concentration.", "Integral uniformity is calculated per slice."]],
  imageQuality: ["Evaluate the ACR PET phantom image.", ["Judge the uniform section, rods, cylinders and inserts."]],
  ctNumber: ["Measure the CT numbers of the bone, air and water inserts.", ["Enter the mean HU of each insert."]],
  suvAccuracy: ["Check the SUV accuracy.", ["Enter the min, mean and max SUV of each cylinder and the background."]],
  coRegistrationAlignment: ["Check the PET/CT gantry alignment.", ["Review the fused images of the point source and answer whether the PET and CT data sets are adequately aligned."]],
  coRegistration: ["Check the PET to CT registration.", ["Enter the distance between the PET and CT point source centers and the tolerance (pixel size).", "The largest distance minus the tolerance must be below zero."]],
  videoDisplay: ["Check the display with the SMPTE pattern.", ["Measure the luminance of each SMPTE step and the five uniformity patches.", "Check the 95 % and 5 % patches, distortion, tearing and focus."]],
  interlocks: ["Inspect the gantry, cables, switches, table and emergency stops.", ["Answer Pass, Fail or N/A for each item."]],
  doseCal: ["Review the dose calibrator records.", ["Enter the test dates and Pass or Fail."]],
  techQc: ["Review the technologist's QC records.", ["Enter the dates and Pass or Fail."]],
};
for (const t of tests) { const [purpose, steps] = wt[t.id]; t.walkthrough = { purpose, steps }; }

// Vendor layers (match by brand: "GE HealthCare" is GE, "Canon Medical Systems" is Canon). Only the GE limits are known.
const sens = tests.find((t) => t.id === "sensitivity");
const geSensitivity = { ...sens, kind: undefined, limits: { min: "{const.sensMin}", max: "{const.sensMax}" }, criteria: "Sensitivity correction factor within 0.8 to 1.5 (GE)" };
delete geSensitivity.kind;
const named = (label) => ({ op: "patchPage", id: "sensitivity", set: { cells: { factor: { label } } } });
const overrides = [
  { make: "GE", note: "GE: the sensitivity correction factor must fall within 0.8 to 1.5 (PET Template V2, Sensitivity.Uniformity AB7:AH7)", ops: [
    { op: "replace", id: "sensitivity", test: geSensitivity }, named("Sensitivity correction factor")] },
  { make: "Siemens", note: "Siemens: the quantity is the ECAT calibration factor; the template has no limits (informational)", ops: [named("ECAT calibration factor")] },
  { make: "Canon", note: "Canon: the quantity is the Volume SUV Bias; the template has no limits (informational)", ops: [named("Volume SUV Bias")] },
];

addComments(pages, tests, { fixed, textCol: (id, label) => ({ id, label, kind: "text" }) });
writeSuite({ dir: here, file: "nm-pet.olympus-suite.json", modality: "Nuclear Medicine (PET)", name: "PET",
  description: "Annual PET/CT physics evaluation (AAPM Report 126, ACR PET Accreditation Program)",
  changeNote: "From the practice's PET Template V2 (Apr 2025).",
  definition: { equipment: ["ACR PET phantom", "Dose calibrator", "Photometer and SMPTE pattern"],
    generalNotes: ["Built from the practice's PET template; one suite for every vendor (the Excel's vendor choice only sets the sensitivity limits)."],
    constants: constants([["sensMin", 0.8, "", "GE sensitivity correction factor minimum"], ["sensMax", 1.5, "", "GE sensitivity correction factor maximum"],
      ["activityMin", 2, "", "Activity correction factor minimum"], ["activityMax", 12, "", "Activity correction factor maximum"], ["petUniformity", 5, "%", "Integral uniformity limit"], ["uniformityLimit", 30, "%", "Luminance uniformity limit"],
      ["boneMin", 850, "HU", "Bone minimum"], ["boneMax", 970, "HU", "Bone maximum"], ["airMin", -1005, "HU", "Air minimum"], ["airMax", -970, "HU", "Air maximum"], ["waterMin", -7, "HU", "Water minimum"], ["waterMax", 7, "HU", "Water maximum"],
      ["suvLow", 1.8, "", "25 mm cylinder max SUV, above (ACR)"], ["suvHigh", 2.8, "", "25 mm cylinder max SUV, below (ACR)"],
      ["suvBkgLow", 0.85, "", "Mean background SUV minimum (ACR)"], ["suvBkgHigh", 1.15, "", "Mean background SUV maximum (ACR)"], ["suvRatio", 0.7, "", "16 mm / 25 mm max SUV ratio, above (ACR)"], ["lmaxMinimum", 90, "Cd/m2", "Lmax minimum"], ["lminMaximum", 1.2, "Cd/m2", "Lmin maximum"]]),
    pages, tests, overrides } });
