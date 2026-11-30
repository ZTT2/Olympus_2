// Builds the CT test report template that reproduces the printed pages of the practice's CT Excel templates
// (Siemens V3, GE V3, Canon V1, Philips V1, Fuji V1). Run: node build-report.mjs
// Writes ct.olympus-template.json. The cover, header, footer, summary page and credentials page come from ../common/report-kit.mjs.
// One template for every make: the vendor differences are in the suite's override layers (labels, formulas) and in the
// sections gated here with `when` on {unit.brand} or on the test performed.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const k = reportKit({ dir: here, title: "CT Physics Evaluation" });
const { block, text, heading, spacer, chart, results, performed, pageBreak } = k;

// Units go in the column header ("Mean CT Number (HU)"), as in the Excel, not in every cell: "id | Header | unit" becomes "id | Header (unit)".
const header = (c) => { const [id, h, u] = c.split(" | "); return u ? `${id} | ${h} (${u})` : c; };
const pageData = (page, table, cols, group = [], when = null, extra = {}) => k.pageData(page, table, cols.map(header), group, when, extra);
const pageCells = (page, cells, when = null, extra = {}) => k.pageCells(page, cells.map(header), when, extra);

const make = (m) => `{unit.brand} = "${m}"`;
const note = (t, when) => block("text", { text: t, style: "caption" }, when);
/** A section's Comments box (the one-row comments table on the section's input page); nothing prints when it is empty. */
const comments = (item) => block("notes", { title: "Comments", source: "page", pageItem: item, style: "practice", hideWhenEmpty: true });
/** The reviewed items of a checklist test, as the Excel's Pass / Fail rows. */
const judged = (section, when = null, title = "") =>
  block("readings", { title, sections: [section], groupBySection: false, showTargets: false, showCriteria: false, showNotes: true,
    showFormula: false, showWork: false, showStepImages: false, skipNotPerformed: true, showPages: false }, when);

const acqA = ["#row | Protocol", "name | Protocol Name", "scan | Scan Type", "kvp | kVp", "ma | mA", "effMas | Effective mAs", "rot | Rotation (s)"];
const acqB = ["#row | Protocol", "chan | Channels (N)", "t | Width (T) | mm", "incr | Table Incr. or Speed | mm", "beam | Beam Width | mm", "pitch | Pitch"];
const reconA = ["#row | Protocol", "dfov | DFOV (cm)", "sfov | SFOV (cm)", "recoW | Recon. Width | mm", "recoI | Recon. Interval | mm", "ctdi | Displayed CTDIvol | mGy", "algo | Algorithm"];
const reconB = ["#row | Protocol", "doseRed | Dose Reduction Techniques", "ref1 | Quality Reference mAs", "ref2 | Reference kV", "ref3 | SAFIRE Strength"];

// Dosimetry: the Excel prints one vertical form per protocol; here one table per phantom with a row per protocol.
const dosimetry = (table, title) => [
  heading(title, 2, performed("dosimetry", "doseLimit")),
  pageData("dosimetry", table + "Setup", ["#row | Protocol", "meas | Method", ...(table === "body" ? ["phantom | CTDIvol Reported On"] : []),
    "nCh | No. data channels (N)", "tCol | Z-axis collimation (T) | mm", "len | Active Chamber Length | mm", "cf | Chamber Correction Factor",
    "notif | Dose Notification Value | mGy"], [], performed("dosimetry", "doseLimit")),
  pageData("dosimetry", table, ["#row | Protocol", "c1 | Center 1 | mR", "c2 | Center 2 | mR", "c3 | Center 3 | mR", "cCtdi | CTDI at isocenter | mGy",
    "p1 | 12 o'clock 1 | mR", "p2 | 12 o'clock 2 | mR", "p3 | 12 o'clock 3 | mR", "pCtdi | CTDI at 12 o'clock | mGy"], [], performed("dosimetry", "doseLimit")),
  pageData("dosimetry", table, ["#row | Protocol", "ctdiw | CTDIw | mGy", "vol | CTDIvol | mGy", "diff | Difference from displayed | %",
    "dlp | DLP | mGy-cm", ...(table === "body" ? ["ssde | SSDE | mGy"] : []), "eff | Effective Dose | mSv"], [], performed("dosimetry", "doseLimit")),
  pageData("dosimetry", table, ["#row | Protocol", "vol | CTDIvol | mGy", "lim | ACR Pass/Fail Limit | mGy", "pctLim | % of Pass/Fail Limit | %"], [], performed("doseLimit")),
];
const qcTests = ["qcWater", "qcArtifact", "qcWetLaser", "qcVisual", "qcDryLaser", "qcDisplay"];

const mid = [
  // ACR data sheet and technique
  heading("ACR Data Sheet"),
  pageData("acrdata", "equipment", ["ctap | CTAP No.", "phantomSn | Phantom Serial No.", "geometry | Geometry", "spiral | Spiral Helical", "multislice | Multi Slice",
    "nmax | Nmax", "minRotation | Minimum Rotation Time | s"]),
  heading("Technique", 3),
  pageData("protocols", "acq", acqA),
  pageData("protocols", "acq", acqB),
  // CT protocols
  pageBreak(performed("protocolReview")),
  heading("CT Protocols", 2, performed("protocolReview")),
  text("The following protocols were reviewed during this evaluation. Protocols are reviewed in accordance with ACR requirements.", "caption", {}),
  pageData("protocols", "recon", reconA, [], performed("protocolReview")),
  pageData("protocols", "recon", reconB, [], performed("protocolReview")),
  judged("CT Protocols", performed("protocolReview")),
  // Alignment, thickness, table travel, uniformity
  heading("Scout Prescription and Alignment Light Accuracy", 2, performed("scoutAccuracy", "alignmentLight")),
  note("Philips: the alignment evaluation covers the internal alignment light only.", make("Philips")),
  judged("Alignment", performed("scoutAccuracy", "alignmentLight")),
  comments("comments.sections.alignment"),
  heading("Image Thickness", 2, performed("imageThickness")),
  text("Reconstructed image thicknesses should be accurate to ± 1.5 mm. Measured image thicknesses are the average of two measurements.", "caption", {}, ),
  pageData("phantom", "thickness", ["#row | Slice", "sel | Selected Scan Width | mm", "meas | Measured Scan Width | mm", "err | Error | mm", "ok | Pass / Fail"], [], performed("imageThickness")),
  results("Image Thickness", performed("imageThickness")),
  comments("comments.sections.thickness"),
  heading("Table Travel Accuracy", 2, performed("tableTravel")),
  judged("Table Travel", performed("tableTravel")),
  comments("comments.sections.tableTravel"),
  heading("CT Number Uniformity", 2, performed("uniformity")),
  pageData("phantom", "uniformity", ["#row | Position", "avg | Mean CT Number | HU", "var | Variance | HU", "ok | Within 5 HU"], [], performed("uniformity")),
  results("CT Number Uniformity", performed("uniformity")),
  comments("comments.sections.uniformity"),
  // Low contrast, spatial resolution, artifacts
  heading("Low Contrast Performance", 2, performed("lowContrast")),
  pageData("phantom", "contrast", ["#row | Technique", "obj | 25 mm Object Mean CT No. | HU", "bkg | Background Mean CT No. | HU", "bsd | Background Standard Deviation | HU",
    "crit | Pass Criteria", "cnr | Measured CNR", "ok | Pass / Fail"], [], performed("lowContrast")),
  chart("Low Contrast Performance", "bar", ["Measured CNR | | {data.phantom.contrast.cnr}", "Pass Criteria | | {data.phantom.contrast.crit}"],
    { yLabel: "CNR", height: 105, grouped: true, categories: ["Adult Head", "Adult Abdomen", "Pediatric Head", "Pediatric Abdomen"] }, performed("lowContrast")),

  results("Low Contrast", performed("lowContrast")),
  comments("comments.sections.contrast"),
  heading("High Contrast (Spatial) Resolution", 2, performed("spatialResolution")),
  pageData("phantom", "resolution", ["#row | Technique", "lp | Measured Resolution | lp/cm", "crit | Pass Criteria | lp/cm", "ok | Pass / Fail"], [], performed("spatialResolution")),
  results("Spatial Resolution", performed("spatialResolution")),
  comments("comments.sections.resolution"),
  heading("Artifact Evaluation", 2, performed("artifacts")),
  judged("Artifacts", performed("artifacts")),
  comments("comments.sections.artifacts"),
  // CT number accuracy, distance, beam width
  heading("CT Number Accuracy (Calibration)", 2, performed("ctNumbers")),
  pageCells("phantom", ["waterMin | Water Min | HU", "waterMax | Water Max | HU", "polyMin | Poly Min | HU", "polyMax | Poly Max | HU",
    "acrylicMin | Acrylic Min | HU", "acrylicMax | Acrylic Max | HU", "teflonMin | Teflon Min | HU", "teflonMax | Teflon Max | HU", "airMin | Air Min | HU", "airMax | Air Max | HU"],
    performed("ctNumbers"), { cellLayout: "row" }),
  pageData("phantom", "ctNumbers", ["#row | Technique", "water | Water | HU", "poly | Polyethylene | HU", "acrylic | Acrylic | HU", "teflon | Teflon | HU", "air | Air | HU", "ok | Within ACR Values"], [], performed("ctNumbers")),
  heading("CT Number Dependency on kVp", 3, performed("ctNumbers")),
  pageData("phantom", "ctKvp", ["kvp | kVp", "technique | Technique", "water | Water CT Number | HU", "ok | Within ACR Values"], [], performed("ctNumbers")),
  results("CT Number Accuracy", performed("ctNumbers")),
  comments("comments.sections.ctNumbers"),
  heading("Distance Measurement Accuracy", 2, performed("distance")),
  pageData("phantom", "distance", ["actual | Actual Distance | mm", "meas | Measured Distance | mm", "err | Measurement Error | mm", "pct | Percent Variance | %", "ok | Pass / Fail"], [], performed("distance")),
  results("Distance Accuracy", performed("distance")),
  comments("comments.sections.distance"),
  heading("Radiation Beam Width", 2, performed("beamWidth")),
  pageData("phantom", "beam", ["chan | Channels (N)", "t | Channel Width (T) | mm", "nominal | Nominal Beam Width (N x T) | mm", "meas | Measured Width | mm",
    "diff | Difference | mm", "pct | Percent Error | %", "margin | Within 3 mm or 30% By | mm", "ok | Pass / Fail"], [], performed("beamWidth")),
  results("Beam Width", performed("beamWidth")),
  comments("comments.sections.beam"),
  // Dosimetry
  ...dosimetry("head", "Head Dosimetry (16 cm diameter PMMA phantom)"),
  ...dosimetry("body", "Body Dosimetry (PMMA body phantom)"),
  results("Dosimetry", performed("dosimetry", "doseLimit")),
  // Technologist QC
  heading("Technologist QC Evaluation", 2, performed(...qcTests)),
  judged("Technologist QC", performed(...qcTests)),
  comments("comments.sections.qc"),
  // Video display
  heading("Video Display", 2, performed("display", "displayVisual")),
  pageData("monitor", "smpte", ["#row | SMPTE Step", "lum | Measured Luminance (Cd/m2)"], [], performed("display"), { skipUnusedRows: true }),
  pageCells("monitor", ["lmax | Max. Luminance | Cd/m2", "lmin | Min. Luminance | Cd/m2"], performed("display"), { cellLayout: "row" }),
  chart("Luminance Response Curve", "line", ["Luminance | {data.monitor.smpte.step} | {data.monitor.smpte.lum} | points"], { xLabel: "SMPTE Pattern Luminance Steps", yLabel: "Cd/m2" }, performed("display")),
  judged("Acquisition Display Visual", performed("displayVisual")),
  heading("Luminance Uniformity", 3, performed("display")),
  pageData("monitor", "uniformity", ["#row | Pattern", "lum | Measured Luminance (Cd/m2)"], [], performed("display")),
  pageCells("monitor", ["ulmax | Lmax | Cd/m2", "ulmin | Lmin | Cd/m2", "dev | % Deviation | %"], performed("display"), { cellLayout: "row" }),
  results("Acquisition Display", performed("display")),
  comments("monitor.comments.text"),
  // Regulatory compliance
  heading("Regulatory Compliance Assessment", 2, performed("compliance")),
  judged("Regulatory Compliance", performed("compliance")),
  comments("comments.sections.compliance"),
  // Shielding and scatter
  heading("Radiation Shielding Verification and Scatter Measurements", 2, performed("shielding", "scatter")),
  text("Radiation shielding evaluation performed with a scatter probe. Two measurements were performed at each location with the probe positioned in front and behind "
    + "the shielded wall or barrier (Unshielded vs. Shielded), where applicable. Total exposure and exposure rates are reported.", "caption", {}, ),
  pageData("shielding", "technique", ["kvp | kVp", "mas | mAs", "collimation | Collimation | mm", "phantom | Phantom", "probe | Detection Equipment"], [], performed("shielding", "scatter")),
  pageData("shielding", "locations", ["#row | No.", "location | Location", "status | Shielding Status", "rate | Rate | mR/hr", "exposure | Exposure per Scan | µR"], [], performed("shielding", "scatter")),
  judged("Shielding and Scatter", performed("shielding", "scatter")),
  comments("shielding.comments.text"),

  pageBreak(),
  // Benchmarking
  heading("Radiation Dose Benchmarking", 2, performed("benchmarking")),
  text("In modern CT scanners, CTDIvol and/or DLP are reported for each CT scan. Although these parameters are tagged to individual patient exams, they do not represent the "
    + "patient's dose but rather the radiation dose to one of two standard phantoms. CTDIvol is primarily used as a quality assurance tool to compare the dose from "
    + "techniques using the same size phantom and to compare CT scanner output from different manufacturers' equipment. The data presented here can be used for "
    + "benchmarking this CT scanner against nationally recognized standards as well as the ACR Dose Index Registry.", "caption", {}, ),
  heading("Measured Radiation Dosimetry Benchmarking", 3, performed("benchmarking")),
  pageData("dosimetry", "head", ["#row | Protocol", "vol | This Scanner | mGy", "pctRef | % of ACR Reference Level | %"], [], performed("benchmarking")),
  pageData("dosimetry", "body", ["#row | Protocol", "vol | This Scanner | mGy", "pctRef | % of ACR Reference Level | %"], [], performed("benchmarking")),
  pageData("benchmark", "phantoms", ["#row | Protocol", "ad | Achievable Dose | mGy", "drl | Diagnostic Reference Level | mGy", "dirMean | ACR DIR Mean | mGy", "dir75 | ACR DIR 75th Percentile | mGy"],
    [], performed("benchmarking"), { skipUnusedRows: false }),
  chart("Measured CTDIvol Benchmarking", "bar", ["Head phantom | | {data.dosimetry.head.vol}", "Body phantom | | {data.dosimetry.body.vol}"],
    { yLabel: "mGy", height: 120, grouped: true, categories: ["Adult", "Pediatric"] }, performed("benchmarking")),
  note("ACR reference levels (a value above one calls for review): adult head 75 mGy, adult abdomen 25 mGy, pediatric head 35 mGy, pediatric abdomen 7.5 mGy (32 cm phantom) or 15 mGy (16 cm phantom). ACR pass/fail limits: 80, 30, 40, and 10 or 20 mGy. Achievable Dose and Diagnostic Reference Level: Kanal KM et al., Radiology 2017; Goske MJ et al., Radiology 2013. ACR DIR: January to December 2022 data.", performed("benchmarking")),
  heading("Displayed Radiation Dosimetry Benchmarking", 2, performed("benchmarking")),
  pageData("benchmark", "exams", ["#row | Exam", "ctdi | This Scanner | mGy", "ad | Achievable Dose | mGy", "drl | Diagnostic Reference Level | mGy", "dirMean | ACR DIR Mean | mGy", "dir75 | ACR DIR 75th Percentile | mGy"],
    [], performed("benchmarking")),
  chart("Displayed CTDIvol Benchmarking", "bar", ["This Scanner | | {data.benchmark.exams.ctdi}", "ACR DIR Mean | | {data.benchmark.exams.dirMean}"], { yLabel: "mGy", height: 120 }

, performed("benchmarking")),
  text("Representative mA and/or mAs values were used when tube current modulation was employed to more accurately reflect the CTDIvol typically encountered in the clinical setting.", "caption", {}),
  judged("Dose Benchmarking", performed("benchmarking")),
  pageBreak(),
  // Static descriptions (pages 19 and 20)
  heading("Annual Performance Test Descriptions"),
  ...[
    ["Review of CT Protocols", "Protocols are reviewed to ensure that a selection of clinical protocols appropriately utilizes the scanner features, including kV, mAs, detector configuration, reconstructed scan width, pitch, reconstruction algorithm, and other features such as dose reduction options, including automatic exposure controls, iterative reconstruction techniques, etc. It also ensures that protocols obtain the diagnostic image quality required for the CT exam while minimizing radiation dose to the patient."],
    ["Scout Prescription Accuracy", "Performed to verify that the scout image prescription correctly identifies the scan position. The scout prescription should be accurate to within ± 2 mm."],
    ["Alignment Light Accuracy", "Performed to verify that the incorporated alignment lights correctly indicate that scan position. The alignment lights should be accurate to within ± 2 mm."],
    ["Image Thickness", "Images are reconstructed from axial acquisitions to verify that the image thickness is in agreement with the nominal value. The measured reconstructed image thickness should match the nominal value to within ± 1.5 mm."],
    ["Table Travel Accuracy", "The table travel is tested to verify that the patient table translates as indicated. The table translation accuracy and return to a fixed position should be accurate to within ± 2 mm."],
    ["CT Number Uniformity", "The purpose of this test is to identify and correct nonuniformities in the CT numbers in images of a uniform test phantom before they become severe enough to impact patient diagnosis. The difference between the mean CT value of each peripheral ROI and the center ROI should not exceed 5 HU, and must not exceed 7 HU."],
    ["Low Contrast Performance", "Low contrast is evaluated to verify that the low contrast performance of clinical protocols is adequate for diagnosis. In the Gammex 464 phantom, the CNR is evaluated and compared to ACR reference levels for acceptable noise values."],
    ["Spatial Resolution", "Spatial resolution is evaluated to verify that the spatial resolution performance of clinical protocols is adequate for diagnosis. In the Gammex 464 phantom, 6 lp/cm should be visualized in the Adult Abdomen protocol and 8 lp/cm should be visualized in the High Resolution Chest protocol."],
    ["CT Number Accuracy", "An evaluation of the CT numbers ensures that the CT numbers reported by the CT scanner are acceptably accurate and vary as expected. Acceptable values for various protocols are published by the ACR and are used as performance criteria. CT numbers are also evaluated as a function of kV."],
    ["Artifact Evaluation", "The purpose of this test is to identify and correct artifacts in images of a uniform test phantom before they become severe enough to be detected in patient images. Artifacts includes streaks and rings, cupping, or capping."],
    ["Dosimetry", "Dosimetry measurements are obtained to verify scanner performance and to allow for calculation of dosimetric quantities relevant to patient exam estimates. This is performed for relevant protocols performed at the site. These typically include Adult Head, Adult Abdomen, Pediatric Head, and Pediatric Abdomen protocols. The measured CTDIvol is also compared with the ACR CT Accreditation Program pass/fail limits (adult head 80 mGy, adult abdomen 30 mGy, pediatric head 40 mGy, pediatric abdomen 10 mGy on the 32 cm phantom or 20 mGy on the 16 cm phantom); a value above a reference level but within its limit calls for review."],
    ["Distance Measurement Accuracy", "A distance measurement is obtained using the Gammex 464 phantom and measuring the distance between two pins located 100 mm apart. The distance measurement should be accurate to within ± 1.5 mm."],
    ["Radiation Beam Width", "The radiation beam width is measured to assess its relationship to the nominal collimated beam width. It is expected that the measured radiation beam width will be wider than the nominal collimated beam width. The measured radiation beam width should be accurate to within 3 mm or 30% of the total nominal collimated beam width (N x T), whichever is greater."],
    ["Acquisition Display Calibration", "The acquisition display monitor is evaluated to ensure that images on the CT scanner monitors display the entire range of gray shades produced by the CT scanner. Evaluation is typically performed using a photometer and SMPTE pattern. The minimum brightness must be ≤ 1.2 Cd/m2 and the maximum brightness must be ≥ 100 Cd/m2. The nonuniformity should not exceed ± 15% for flat panel displays."],
    ["Technologist QC Evaluation", "The QC program is evaluated to assess ongoing performance of routine quality control. This evaluation includes Water CT Number & Standard Deviation, Artifact Evaluation, Laser Printer Quality Control (if applicable), Visual Checklist, and Gray Level Performance of CT Acquisition Display Monitors."],
    ["Regulatory Compliance Assessment", "A compliance assessment is completed to ensure all required regulatory items as well as accrediting body standards are satisfied."],
    ["Radiation Shielding Evaluation", "The radiation shielding evaluation is used to determine typical exposure rates in various locations throughout the CT department. Additionally, this evaluation is used to determine the effectiveness of essential barriers necessary for the protection of staff."],
    ["Radiation Dose Benchmarking", "Radiation Dose Benchmarking is performed using both the measured CTDIvol and displayed CTDIvol and comparing to appropriate external benchmarks for the most commonly used protocols. Recommendations for improvements may be made from this data."],
  ].flatMap(([h, t]) => [heading(h, 3), text(t, "caption", {})]),
];
// The summary page's statement is the Excel's own (Summary!O12).
const statement = "The following performance testing and reviews were performed in accordance with American College of Radiology (ACR) CT Accreditation Program "
  + "Testing Instructions and ACR Computed Tomography Quality Control Manual.";
const body = [...k.front({ statement }), ...mid, ...k.back()];

k.writeTemplate({ file: "ct.olympus-template.json", name: "CT Physics Evaluation", scope: "CT",
  description: "CT annual physics evaluation report: ACR data sheet, protocols, phantom tests, dosimetry, display, compliance, shielding, benchmarking.",
  changeNote: "From the practice's CT templates (Siemens V3, GE V3, Canon V1, Philips V1, Fuji V1).", body });
