// Builds the "PET Physics Evaluation" report template that reproduces the printed pages of the practice's PET Excel template
// (PET Template V2 Apr 2025). Run: node build-pet-report.mjs (after build-pet-suite.mjs) -> nm-pet.olympus-template.json
// The cover, header, footer, summary page and credentials page come from ../common/report-kit.mjs.
// Excel pages in order: Spatial Resolution and Count Rate, Sensitivity and Image Uniformity, Image Quality Phantom, Accuracy of CT Number,
// Accuracy of SUV Measurement, Image Co-registration (PET/CT Gantry Alignment), Processing Monitor, Camera Interlocks & Safety Evaluation with
// Dose Calibrator, Technologist QC Evaluation, test descriptions.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";
import { withNotes } from "./notes.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const k = reportKit({ dir: here, title: "PET Physics Evaluation" });
const { block, text, heading, columns, chart, results, performed: P, pageBreak } = k;
const cells = (page, spec, when = null, layout = "row") => k.pageCells(page, spec, when, { cellLayout: layout });
const IS_PETCT = '{unit.hybrid} = "PET/CT"';
// Choice-only tables (every row has a default answer) print all their rows; tables of readings print only the rows that were entered.
const CHOICE_TABLES = new Set(["rods", "check", "alignment", "cylinders", "uniformity", "doses", "visual", "items", "calibrator", "qc", "review"]);
const pageData = (page, table, cols, group = [], when = null, extra = {}) =>
  k.pageData(page, table, cols, group, when, { ...(CHOICE_TABLES.has(table) && !(page === "monitor" && table === "uniformity") && { skipUnusedRows: false }), ...extra });

const PET = ["beds | Beds", "timeBed | Time/Bed | min", "matrix | Matrix", "zoom | Zoom", "isotope | Isotope", "activity | Activity | mCi"];
const CT = ["topoMas | Topo mAs", "topoKvp | Topo kVp", "mas | mAs", "kvp | kVp", "slices | No. Slices", "thickness | Slice Thickness | mm"];
const RECON = ["recon | Reconstruction", "iterations | Iterations", "subsets | Subsets", "filter | Filter", "setting | Setting", "thickness | Slice Thickness | mm"];
/** The PET acquisition, CT acquisition and reconstruction parameters, printed under their three headers. */
const acquisition = (page, when) => [
  pageData(page, "setup", PET, ["PET Acquisition Parameters | 6"], when),
  pageData(page, "ct", CT, ["CT Acquisition Parameters | 6"], `(${when}) and ${IS_PETCT}`),
  pageData(page, "recon", RECON, ["Reconstruction Techniques | 6"], when),
];

const body = withNotes(k, [...k.front(),
  // Spatial resolution and count rate
  heading("Spatial Resolution", 2, P("spatialResolution")),
  ...acquisition("resolution", P("spatialResolution")),
  pageData("resolution", "rods", ["#row | Rods | mm", "seen | Visualized"], ["Resolution | 2"], P("spatialResolution")),
  results("Spatial resolution", P("spatialResolution")),
  heading("Count Rate Performance", 2, P("countRate")),
  pageData("countRate", "run", ["mode | Mode", "activity | Phantom Activity | mCi", "time | Time | min", "total | Total Counts", "randoms | Randoms", "rate | Count Rate | kcps"],
    ["Results | 6"], P("countRate")),
  pageData("countRate", "check", ["#row | Count Rate", "answer | Pass / Fail"], [], P("countRate")),
  results("Count rate performance", P("countRate")),
  // Sensitivity and image uniformity
  heading("Sensitivity", 2, P("sensitivity", "activityFactor")),
  cells("sensitivity", ["factor | Sensitivity Correction Factor / ECAT Calibration Factor / Volume SUV Bias", "activityFactor | Activity Correction Factor"], P("sensitivity", "activityFactor")),
  block("text", { text: "Pass criteria: activity correction factor 2 to 12; sensitivity correction factor 0.8 to 1.5 (GE; no limits are known for the other vendors).", style: "caption" }, P("sensitivity", "activityFactor")),
  results("Sensitivity", P("sensitivity", "activityFactor")),
  heading("Image Uniformity", 2, P("imageUniformity")),
  pageData("uniformity", "slices", ["#row | Slice Row", "slice | Slice", "roiTop | ROI 12 o'clock | kBq/ml", "roiRight | ROI 3 o'clock | kBq/ml", "roiBottom | ROI 6 o'clock | kBq/ml",
    "roiLeft | ROI 9 o'clock | kBq/ml", "roiCenter | ROI center | kBq/ml", "integral | Integral Uniformity within Slice | %"], ["Mean Activity Concentration (kBq/ml) | 8"], P("imageUniformity")),
  cells("uniformity", ["acrossTop | ROI 12 o'clock | %", "acrossRight | ROI 3 o'clock | %", "acrossBottom | ROI 6 o'clock | %", "acrossLeft | ROI 9 o'clock | %", "acrossCenter | ROI center | %"], P("imageUniformity")),
  block("text", { text: "Integral uniformity across slices (per ROI position). Pass criteria: ± 5.0 % within each slice and across slices.", style: "caption" }, P("imageUniformity")),
  results("Image uniformity", P("imageUniformity")),
  pageBreak(P("sensitivity", "imageUniformity")),
  // Image quality phantom
  heading("Image Quality Phantom", 2, P("imageQuality")),
  ...acquisition("imageQuality", P("imageQuality")),
  pageData("imageQuality", "doses", ["#row | ACR PET Phantom Dilution", "dose | Dose", "time | Time"], ["ACR PET Phantom Dilution | 3"], P("imageQuality"), { shadeBlanks: false }),
  cells("imageQuality", ["ratioBA | FDG Doses: B/A", "ratioTest | Test Doses: 1/2"], P("imageQuality")),
  pageData("imageQuality", "uniformity", ["#row | Uniformity", "answer | Pass / Fail"], ["Uniformity | 2"], P("imageQuality")),
  pageData("imageQuality", "rods", ["#row | Rods", "seen | Visualized"], ["Resolution | 2"], P("imageQuality")),
  pageData("imageQuality", "cylinders", ["#row | Cylinders", "seen | Visualized"], ["Contrast | 2"], P("imageQuality")),
  results("Image quality phantom", P("imageQuality")),
  // The Excel's "Transaxial Images" are the phantom pictures pasted by the physicist: the session's key images.
  block("keyImages", { title: "Transaxial Images", perRow: 3, showCaptions: true, hideWhenEmpty: true }),
  pageBreak(P("imageQuality")),
  // Accuracy of CT number
  heading("Accuracy of CT Number", 2, P("ctNumber")),
  pageData("ctNumber", "materials", ["#row | Phantom Material", "hu | CT Number | HU", "lo | Minimum | HU", "hi | Maximum | HU"], [], P("ctNumber")),
  heading("CT Number Linearity", 3, P("ctNumber")),
  chart("CT Number Linearity", "scatter", ["CT Number | {data.ctNumber.materials.mu} | {data.ctNumber.materials.hu} | points"],
    { xLabel: "Linear Attenuation Coefficient µ (1/cm)", yLabel: "CT Number (HU)", height: 150 }, P("ctNumber")),
  results("Accuracy of CT number", P("ctNumber")),
  pageBreak(P("ctNumber")),
  // Accuracy of SUV measurement
  heading("Accuracy of Standard Uptake Value (SUV) Measurement", 2, P("suvAccuracy")),
  pageData("suv", "values", ["#row | Cylinders", "minSuv | Min", "meanSuv | Mean", "maxSuv | Max"], ["Measured SUV's | 4"], P("suvAccuracy")),
  heading("Ratio Calculations", 3, P("suvAccuracy")),
  cells("suv", ["bk12 | 12 mm / Bkgd", "bk16 | 16 mm / Bkgd", "bk25 | 25 mm / Bkgd"], P("suvAccuracy")),
  cells("suv", ["r12 | 12 mm / 25 mm", "r16 | 16 mm / 25 mm"], P("suvAccuracy")),
  cells("suv", ["airBone | Air / Bone", "waterBone | Water / Bone"], P("suvAccuracy")),
  block("text", { text: "Pass criteria (ACR PET phantom instructions): 25 mm cylinder max SUV above 1.8 and below 2.8; mean background SUV 0.85 to 1.15; 16 mm / 25 mm max SUV ratio above 0.7.", style: "caption" }, P("suvAccuracy")),
  pageData("suv", "check", ["#row | Min. Air or Water to Min. Bone", "answer | Pass / Fail"], [], P("suvAccuracy")),
  results("Accuracy of SUV", P("suvAccuracy")),
  pageBreak(P("suvAccuracy")),
  // Co-registration
  heading("PET/CT Gantry Alignment", 2, P("coRegistration", "coRegistrationAlignment")),
  block("keyImages", { title: "Fused Images", perRow: 2, showCaptions: true, hideWhenEmpty: true }, P("coRegistration", "coRegistrationAlignment")),
  pageData("coreg", "alignment", ["#row | Notes", "answer | Pass / Fail"], [], P("coRegistration", "coRegistrationAlignment")),
  pageData("coreg", "position", ["#row | Point Source Position", "distance | Distance | mm", "tolerance | Tolerance (Pixel Size) | mm"], ["Distance between PET and CT | 3"], P("coRegistration", "coRegistrationAlignment")),
  block("text", { text: "Pass criteria: distance below the pixel size (tolerance) at every point source position.", style: "caption" }, P("coRegistration", "coRegistrationAlignment")),
  results("Image co-registration", P("coRegistration", "coRegistrationAlignment")),
  pageBreak(P("coRegistration", "coRegistrationAlignment")),
  // Processing monitor
  heading("Processing Monitor", 2, P("videoDisplay")),
  columns([1, 2],
    [pageData("monitor", "luminance", ["#row | SMPTE Steps", "lum | Measured Luminance (Cd/m2)"], [], P("videoDisplay"))],
    [chart("Luminance Response Curve", "line", ["Luminance | {data.monitor.luminance.step} | {data.monitor.luminance.lum} | points"],
      { xLabel: "SMPTE Pattern Luminance Steps", yLabel: "Cd/m2" }, P("videoDisplay"))]),
  pageData("monitor", "visual", ["#row | Visual Assessment", "result | Pass / Fail"], [], P("videoDisplay")),
  heading("Luminance Uniformity", 3, P("videoDisplay")),
  pageData("monitor", "uniformity", ["#row | Pattern", "lum | Measured Luminance (Cd/m2)"], [], P("videoDisplay")),
  results("Processing monitor", P("videoDisplay")),
  pageBreak(P("videoDisplay")),
  // Interlocks and dose calibrator
  heading("Camera Interlocks & Safety Evaluation", 2, P("interlocks")),
  pageData("interlocks", "items", ["category | Category", "#row | Checklist Item", "answer | Pass/Fail"], [], P("interlocks")),
  heading("Dose Calibrator & Counting Systems", 2, P("doseCal")),
  pageData("doseCal", "calibrator", ["#row | Test", "date | Test Date", "answer | Pass/Fail"], ["Dose Calibrator | 3"], P("doseCal")),
  pageBreak(P("interlocks", "doseCal")),
  // Technologist QC
  heading("Technologist QC Evaluation", 2, P("techQc")),
  pageData("techQc", "qc", ["#row | PET QC / CT QC / Display QC", "frequency | Test Frequency", "lastDone | Last Performed", "answer | Pass/Fail"], [], P("techQc")),
  pageData("techQc", "review", ["dates | Review Dates", "missing | Missing QC?"], [], P("techQc")),
  pageBreak(P("techQc")),
  // Annual performance test descriptions (the Excel's Annual Tests sheet)
  heading("Annual Performance Test Descriptions"),
  ...[
    ["Spatial Resolution", "Spatial resolution is used to define the scanner's ability to depict two point sources as distinct in a reconstructed image. This value is measured so the resolution of the scanner can be tracked and degradation of scanner performance readily identified.", "spatialResolution"],
    ["Count Rate Performance", "The count rate is reported for typical doses used during patient acquisitions.", "countRate"],
    ["Sensitivity", "The sensitivity of a PET scanner in count rate per unit activity is an important indicator of a scanner's performance and should remain relatively constant over time if calibrations are routinely performed and verified.", "sensitivity"],
    ["Image Uniformity", "Image uniformity is assessed across the entire PET axial FOV to ensure that patient abnormalities can be visualized without interference from the imaging system.", "imageUniformity"],
    ["Image Quality", "The ACR PET phantom is used to evaluate the overall system performance and provide qualitative and quantitative image analysis. The analysis includes slices taken through the uniformity, cylinder, and rod sections. The PET phantom is prepared and imaged according to ACR recommendations.", "imageQuality"],
    ["Accuracy of CT Number", "CT numbers are used to differentiate healthy from diseased tissue. Test objects simulating bone, air and water are measured to ensure the scanner's ability to accurately identify these objects.", "ctNumber"],
    ["Accuracy of SUV Measurement", "The ACR PET phantom SUVs through the cylinder section of the phantom are quantitatively analyzed according to ACR recommendations. This consists of direct SUV measurement for each cylinder using appropriate ROIs. Subsequent comparison and analysis of SUVs ensures the system accurately depicts various tissues and \"hot\" nodules. This analysis includes contrast, scatter/resolution, and ratio calculations.", "suvAccuracy"],
    ["Image Co-registration", "PET/CT Gantry alignment is performed to demonstrate adequate alignment between fused PET and CT data sets. Adequate gantry alignment indicates full overlap of the PET and CT data sets with no evidence of transaxial or axial misalignment in the phantom images.", "coRegistration"],
    ["Processing Monitor", "Performed to ensure that systems used to produce hard copy and monitors that are used for interpretation of clinical studies provide satisfactory image quality in terms of uniformity and spatial resolution.", "videoDisplay"],
    ["System Interlocks", "System interlocks are checked to verify that all system interlocks are operating as designed and that the system is safe and reliable for the nuclear medicine technologist to operate and for imaging patients.", "interlocks"],
    ["Dose Calibrator & Counting Systems", "Dose calibrators are tested annually to verify that readings from the instruments are accurate. All basic measurements of performance are done at the time of installation and repeated after major repair. Other tests include voltage checks, background, linearity, constancy, and geometry. Thyroid uptake and other counting systems are tested to ensure adequate function.", "doseCal"],
    ["Technologist Quality Control Evaluation", "Routine quality control is performed to ensure adequate operation on a daily, weekly, and monthly basis. Historical records are reviewed to evaluate implementation of Quality Control Program.", "techQc"],
  ].flatMap(([h, t, id]) => [heading(h, 3, P(id)), block("text", { text: t, style: "caption" }, P(id))]),
  ...k.back()], here, "nm-pet.olympus-suite.json");

k.writeTemplate({ file: "nm-pet.olympus-template.json", name: "PET", scope: "Nuclear Medicine (PET)", body,
  description: "PET/CT annual physics evaluation report: spatial resolution, count rate, sensitivity, uniformity, image quality phantom, CT number, SUV, co-registration, monitor, interlocks, QC.",
  changeNote: "From the practice's PET Template V2 (Apr 2025)." });
