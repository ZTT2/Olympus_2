// Builds the "Gamma Camera Physics Evaluation" report template that reproduces the printed pages of the practice's gamma camera
// Excel templates (Siemens and Philips V6, GE V3, CardioMD or c.cam V2, Digirad CZT V2, GE Cardiac CZT V2, GE MBI V1, D-SPECT V1).
// Run: node build-report.mjs  (after build-suites.mjs) -> nm-gamma-camera.olympus-template.json
// The cover, header, footer, summary page and credentials page come from ../common/report-kit.mjs. One template for every make:
// the make and model differences are in the suite's layers (which tests exist) and in the `when` conditions below (which columns print).
// Pages in the Excel's print order: floods, spatial resolution, sensitivity, energy resolution, count rate, video display, SPECT,
// head alignment, interlocks, dose calibrator and counting systems, technologist QC, test descriptions, references.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";
import { withNotes } from "./notes.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const k = reportKit({ dir: here, title: "Gamma Camera Physics Evaluation" });
const { block, text, heading, spacer, columns, chart, results, performed, pageBreak } = k;
/** Page cells as a printed table (calculated cells too). */
const cells = (page, spec, when = null, layout = "row") => k.pageCells(page, spec, when, { cellLayout: layout });
// Choice-only tables (every row has a default answer) print all their rows; tables of readings print only the rows that were entered.
const CHOICE_TABLES = new Set(["check", "spheres", "rodsSeen", "bars", "linearity", "rods", "artifact", "alignment", "items", "calibrator", "well", "uptake", "qc", "review", "visual"]);
const pageData = (page, table, cols, group = [], when = null, extra = {}) =>
  k.pageData(page, table, cols, group, when, { ...(CHOICE_TABLES.has(table) && { skipUnusedRows: false }), ...extra });

// ---- which unit prints which columns ---------------------------------------------------------------------------------
const CZT_MODELS = ["MyoSPECT", "MyoSPECT ES", "Discovery NM 530c", "Discovery NM/CT 570c", "Discovery NM 570c", "Alcyone"];
const model = (m) => `{unit.model} = "${m}"`;
const IS_GE = '{unit.brand} = "GE"';
const IS_CARDIO = `${model("CardioMD")} or ${model("c.cam")}`;
const IS_DIGIRAD = '{unit.brand} = "Digirad"';
const IS_SPECTRUM = '{unit.brand} = "Siemens" or {unit.brand} = "Philips"';
const IS_CZT = CZT_MODELS.map(model).join(" or ");
const IS_MBI = ["Discovery NM 750b", "Discovery NM750b"].map(model).join(" or ");
const and = (a, b) => `(${a}) and (${b})`;
const not = (a) => `not (${a})`;
const GE_PLANAR = and(IS_GE, not(IS_CZT));

const P = performed;
// The Excel prints these results with a metric per row and a detector per column: the tables are turned.
const TURN = { transpose: true };
const SPECT_TESTS = ["spectUniformity", "spectNoise", "spectRods", "spectSpheres"];

// ---- building blocks -------------------------------------------------------------------------------------------------
const SETUP = { matrix: "Matrix", counts: "Counts", isotope: "Isotope", collimator: "Collimator", peak: "Peak | keV", window: "Window | %",
  activity: "Activity | µCi", rate: "Count Rate | kcps", time: "Acq. Time | s", qcK: "Daily QC Counts | K" };
/** The acquisition parameters of a flood or phantom acquisition: one row under an "Acquisition Parameters" header. */
const setup = (page, ids, when, table = "setup") =>
  pageData(page, table, ids.map((id) => `${id} | ${SETUP[id]}`), [`Acquisition Parameters | ${ids.length}`], when);

/** The uniformity metrics each family prints (the Excel's rows are the metrics and its columns the detectors). */
const METRICS = {
  siemensIntrinsic: ["cfovInt | CFOV Integral | %", "ufovInt | UFOV Integral | %", "cfovDiff | CFOV Differential | %", "ufovDiff | UFOV Differential | %"],
  siemensSystem: ["cfovInt | CFOV Integral | %", "cfovX | CFOV X-Diff | %", "cfovY | CFOV Y-Diff | %", "ufovInt | UFOV Integral | %"],
  ge: ["cfovInt | CFOV Integral | %", "cfovX | CFOV X-Diff | %", "cfovY | CFOV Y-Diff | %", "ufovInt | UFOV Integral | %", "ufovX | UFOV X-Diff | %", "ufovY | UFOV Y-Diff | %"],
  cardio: ["ufovInt | UFOV Integral | %"],
  digirad: ["ufovInt | Integral | %", "ufovDiff | Differential | %"],
};
// The limits each family is judged against (the Excel's Pass Criteria column).
const CRIT = {
  siemensIntrinsic: "CFOV integral ≤ 5 %, UFOV integral ≤ 6 %, CFOV differential ≤ 2.5 %, UFOV differential ≤ 3 %.",
  siemensSystem: "CFOV integral ≤ 5 %, CFOV X-differential ≤ 6 %, CFOV Y-differential ≤ 3.5 %, UFOV integral ≤ 4 %.",
  ge: "CFOV integral ≤ 3 %, CFOV X and Y differential ≤ 2.1 %, UFOV integral ≤ 3.6 %, UFOV X and Y differential ≤ 2.3 %.",
  cardio: "UFOV integral ≤ 5 %.",
  digirad: "Daily QC Results: integral ≤ 6 %, differential ≤ 4 %; High Count NEMA Results: integral ≤ 2 %, differential ≤ 1.5 %.",
};
const floodSection = (title, page, section, tests, families, setupIds) => {
  const out = [heading(title, 2, P(...tests)), setup(page, setupIds, P(...tests))];
  for (const [cond, metrics, criteria] of families) {
    out.push(pageData(page, "results", ["#row | Detector", ...metrics, "ok | Within Limits"], [`Results | ${metrics.length + 2}`], and(P(...tests), cond), TURN));
    out.push(block("text", { text: `Pass criteria: ${criteria}`, style: "caption" }, and(P(...tests), cond)));
  }
  out.push(pageData(page, "check", ["#row | Artifacts", "answer | Pass / Fail"], [], P(tests[1])));
  out.push(results(section, P(...tests)));
  return out;
};

const intrinsic = floodSection("Intrinsic Uniformity & Artifact Evaluation", "intrinsicFlood", "Intrinsic uniformity", ["intrinsicUniformity", "intrinsicArtifacts"],
  [[IS_GE, METRICS.ge, CRIT.ge], [IS_CARDIO, METRICS.cardio, CRIT.cardio], [and(not(IS_GE), not(IS_CARDIO)), METRICS.siemensIntrinsic, CRIT.siemensIntrinsic]],
  ["matrix", "counts", "isotope", "peak", "window", "activity", "rate", "time"]);
const system = floodSection("System Uniformity & Artifact Evaluation", "systemFlood", "System uniformity", ["systemUniformity", "systemArtifacts"],
  [[GE_PLANAR, METRICS.ge, CRIT.ge], [IS_CARDIO, METRICS.cardio, CRIT.cardio], [IS_DIGIRAD, METRICS.digirad, CRIT.digirad], [and(not(IS_GE), and(not(IS_CARDIO), not(IS_DIGIRAD))), METRICS.siemensSystem, CRIT.siemensSystem]],
  ["matrix", "counts", "isotope", "collimator", "peak", "window", "activity", "time"]);

const barsAndFwhm = (page, ids, tests) => [
  setup(page, ids, P(...tests)),
  pageData(page, "bars", ["#row | Bars", "d1 | Detector 1", "d2 | Detector 2"], ["Results | 3"], P(tests[0])),
  pageData(page, "linearity", ["#row | Spatial Linearity", "answer | Pass / Fail"], [], P(tests[0])),
  pageData(page, "fwhm", ["#row | Bars", "bar | Bar Size | mm", "profMean | Mean", "profSd | Standard Dev.", "mtf | MTF", "fwhm | FWHM | mm"], [], P(tests[0])),
];
const intrinsicRes = [
  heading("Intrinsic Spatial Resolution", 2, P("intrinsicBars", "intrinsicFwhm")),
  ...barsAndFwhm("intrinsicRes", ["matrix", "counts", "isotope", "peak", "window", "activity", "time"], ["intrinsicBars", "intrinsicFwhm"]),
  results("Intrinsic spatial resolution", P("intrinsicBars", "intrinsicFwhm")),
];
const extrinsicRes = [
  heading("Extrinsic Spatial Resolution", 2, P("extrinsicRes")),
  setup("extrinsicRes", ["matrix", "counts", "isotope", "collimator", "peak", "window", "time"], P("extrinsicRes")),
  pageData("extrinsicRes", "rods", ["#row | Rods", "d1 | Detector 1", "d2 | Detector 2"], ["Results | 3"], P("extrinsicRes")),
  results("Extrinsic spatial resolution", P("extrinsicRes")),
];
// GE MBI: system flood by bad pixels, the extrinsic bar phantom and the point source registration.
const mbiFlood = [
  heading("System Uniformity & Artifact Evaluation", 2, P("mbiUniformity", "mbiArtifacts")),
  setup("mbiFlood", ["matrix", "counts", "isotope", "collimator", "peak", "window", "activity", "time"], P("mbiUniformity")),
  pageData("mbiFlood", "results", ["#row | Detector", "clusters | No. of BP Clusters > 1 pxl", "maxCluster | Max Cluster Size of BP | px", "bp | No. of BP", "uniformity | Uniformity | %"], ["Results | 5"], P("mbiUniformity")),
  pageData("mbiFlood", "check", ["#row | Artifacts", "answer | Pass / Fail"], [], P("mbiArtifacts")),
  results("System uniformity", P("mbiUniformity", "mbiArtifacts")),
];
const mbi = [
  heading("Extrinsic Bar Phantom Test", 2, P("mbiBars", "mbiFwhm")),
  ...barsAndFwhm("mbiBars", ["matrix", "counts", "isotope", "collimator", "peak", "window", "activity", "time"], ["mbiBars", "mbiFwhm"]),
  heading("Extrinsic Spatial Resolution & Registration", 2, P("mbiRegistration")),
  pageData("mbiRes", "setup", ["matrix | Matrix", "isotope | Isotope", "peak | Peak | keV", "window | Window | %", "activity | Activity | µCi", "time | Acq. Time | s", "collimator | Collimator"], ["Acquisition Parameters | 7"], P("mbiRegistration")),
  cells("mbiRes", ["pixelSize | Pixel Size | mm"], P("mbiRegistration")),
  pageData("mbiRes", "fwhm", ["#row | Measurement", "d1 | Detector 1 | px", "d2 | Detector 2 | px", "avg | Average | mm"], ["Results (mm) | 4"], P("mbiRegistration")),
  results("Extrinsic spatial resolution", P("mbiBars", "mbiFwhm", "mbiRegistration")),
];

const sensitivity = [
  heading("Sensitivity", 2, P("sensitivity", "sensitivityAir", "czSensitivity", "dsSensitivity")),
  setup("sensitivity", ["isotope", "peak", "window", "time", "collimator", "activity"], P("sensitivity", "sensitivityAir")),
  cells("sensitivity", ["drawTime | Time of Draw | h", "assay | Initial Assay Activity | µCi", "residual | Residual Activity | µCi", "net | Net Activity | µCi"], P("sensitivity", "sensitivityAir")),
  block("text", { text: "Phantom placement: 3 cm in air", style: "caption" }, and(P("sensitivity"), IS_MBI)),
  block("text", { text: "Phantom placement: surface", style: "caption" }, and(P("sensitivity"), not(IS_MBI))),
  pageData("sensitivity", "det", ["#row | Detector", "acqTime | Acquisition Start | h", "counts | Counts", "elapsed | Elapsed | h", "sens | Sensitivity | cpm/µCi"], ["Results | 5"], P("sensitivity"), TURN),
  block("text", { text: "Phantom placement: 10 cm in air", style: "caption" }, P("sensitivityAir")),
  pageData("sensitivity", "air", ["#row | Detector", "acqTime | Acquisition Start | h", "counts | Counts", "elapsed | Elapsed | h", "sens | Sensitivity | cpm/µCi"], ["Results | 5"], P("sensitivityAir"), TURN),
  // GE cardiac CZT: one point source at the focal point.
  pageData("cztFlood", "source", ["prep | Source Preparation Time | h", "activity | Activity at Preparation | mCi", "start | Acquisition Start | h", "elapsed | Elapsed | h",
    "decayed | Activity at Acquisition | mCi", "counts | Total Counts | kcts", "sens | System Sensitivity | cps/MBq"], ["Results | 7"], P("czSensitivity")),
  results("Sensitivity", P("sensitivity", "sensitivityAir", "czSensitivity", "dsSensitivity")),
];

const spectrumWhen = `${and(P("energyRes"), IS_SPECTRUM)} and ${not(IS_CARDIO)}`;
const spectrumChart = (d, n) => chart(`Detector ${n}`, "line",
  [`Counts | {data.energyRes.low.kev} | {data.energyRes.low.${d}} | points`, `Counts | {data.energyRes.high.kev} | {data.energyRes.high.${d}} | points`],
  { xLabel: "keV", yLabel: "Counts", height: 100 }, spectrumWhen);
const energy = [
  heading("Energy Resolution", 2, P("energyRes", "czEnergy", "dsEnergy")),
  setup("energyRes", ["isotope", "peak", "window", "collimator"], P("energyRes")),
  pageData("energyRes", "results", ["#row | Detector", "peak | Measured Peak | keV", "fwhm | FWHM | keV", "er | Energy Resolution | %"], ["Results | 4"], `${P("energyRes")} and ${not(spectrumWhen)}`, TURN),
  // Siemens and Philips: the 16-point spectrum of each detector.
  pageData("energyRes", "low", ["#row | Energy", "kev | Energy | keV", "d1 | Detector 1 Counts", "d2 | Detector 2 Counts"], ["Spectrum, rising edge | 4"], spectrumWhen),
  pageData("energyRes", "high", ["#row | Energy", "kev | Energy | keV", "d1 | Detector 1 Counts", "d2 | Detector 2 Counts"], ["Spectrum, falling edge | 4"], spectrumWhen),
  cells("energyRes", ["peak1 | Detector 1 Measured Peak | keV", "fwhm1 | Detector 1 FWHM | keV", "er1 | Detector 1 Energy Resolution | %",
    "peak2 | Detector 2 Measured Peak | keV", "fwhm2 | Detector 2 FWHM | keV", "er2 | Detector 2 Energy Resolution | %"], spectrumWhen),
  block("text", { text: "Pass criteria: energy resolution (FWHM) ≤ 11.0 % on every detector.", style: "caption" }, P("energyRes")),
  columns([1, 1], [spectrumChart("d1", 1)], [spectrumChart("d2", 2)]),
  // GE cardiac CZT: every detector module.
  pageData("cztFlood", "modules", ["#row | Detector", "ePeak | Peak | keV", "eFwhm | FWHM | %", "er | Energy Resolution | %"], ["Results | 4"], P("czEnergy")),
  results("Energy resolution", P("energyRes", "czEnergy", "dsEnergy")),
];

const countRate = [
  heading("Count Rate Performance", 2, P("countRate", "countRateSeries", "czCountRate")),
  pageData("countRate", "setup", ["window | Window"], ["Acquisition Parameters | 1"], P("countRate", "countRateSeries")),
  pageData("countRate", "rate", ["#row | Detector", "peak | Maximum Count Rate | kcps"], ["Results | 2"], P("countRate"), TURN),
  pageData("countRate", "series", ["#row | Copper Plates", "d1 | Detector 1 | kcps", "d2 | Detector 2 | kcps"], ["Results | 3"], P("countRateSeries")),
  chart("Count Rate vs. Copper Attenuation", "line", ["Detector 1 | {data.countRate.series.plates} | {data.countRate.series.d1} | points", "Detector 2 | {data.countRate.series.plates} | {data.countRate.series.d2} | points"],
    { xLabel: "Copper Plates", yLabel: "kcps", height: 105 }, P("countRateSeries")),
  pageData("cztFlood", "points", ["#row | Acquisition", "activity | Activity | mCi", "counts | Total Counts | kcts", "observed | Observed Count Rate | kcps", "perMci | Count Rate per Activity | kcps/mCi"],
    ["Results | 5"], P("czCountRate")),
  results("Count rate performance", P("countRate", "countRateSeries", "czCountRate")),
];

/** One video display: the SMPTE luminance steps with the response curve, the visual checks and the luminance uniformity. */
const display = (page, title, when) => [
  heading(title, 2, when),
  columns([1, 2],
    [pageData(page, "luminance", ["#row | SMPTE Steps", "lum | Measured Luminance (Cd/m2)"], [], when)],
    [chart("Luminance Response Curve", "line", [`Luminance | {data.${page}.luminance.step} | {data.${page}.luminance.lum} | points`],
      { xLabel: "SMPTE Pattern Luminance Steps", yLabel: "Cd/m2" }, when)]),
  columns([1, 1],
    [pageData(page, "visual", ["#row | Visual Assessment", "result | Pass / Fail"], [], when)],
    [pageData(page, "uniformity", ["#row | Luminance Uniformity", "lum | Measured Luminance (Cd/m2)"], [], when)]),
  cells(page, ["lmax | Max. Luminance | Cd/m2", "lmin | Min. Luminance | Cd/m2", "umax | Lmax | Cd/m2", "umin | Lmin | Cd/m2", "deviation | % Deviation | %"], when),
];
const video = [
  ...display("monitor", "Video Display", `${P("videoDisplay")} and not ${P("videoDisplayRight")}`),
  ...display("monitor", "Video Display - Left", `${P("videoDisplay")} and ${P("videoDisplayRight")}`),
  pageBreak(P("videoDisplayRight")),
  ...display("monitor2", "Video Display - Right", P("videoDisplayRight")),
  results("Video display", P("videoDisplay")),
];

const spect = [
  heading("System Performance for SPECT Systems", 2, P(...SPECT_TESTS)),
  pageData("spect", "acq", ["matrix | Matrix", "activity | Activity | mCi", "isotope | Isotope", "peak | Peak | keV", "window | Window | %", "zoom | Zoom", "orbit | Acq. Orbit"],
    ["Acquisition Parameters | 7"], P(...SPECT_TESTS)),
  pageData("spect", "acq", ["radius | Radius of Rotation | cm", "technique | Technique", "shape | Orbit Shape", "projections | No. of Projections", "rate | Count Rate | kcps", "tpp | Time per Projection | s",
    "total | Total Counts", "proj1 | 1st Projection Counts"], ["Acquisition Parameters (continued) | 8"], P(...SPECT_TESTS)),
  pageData("spect", "recon", ["filter | Filter", "order | Order (Slope)", "cutoff | Cutoff", "pixel | Pixel Size | mm", "thickness | Slice Thickness | mm", "atten | Attenuation Coefficient"],
    ["Reconstruction Techniques | 6"], P(...SPECT_TESTS)),
  heading("Tomographic Uniformity", 3, P("spectUniformity", "spectNoise")),
  cells("spect", ["maxPixel | Max Pixel", "minPixel | Min Pixel", "mean | Mean Pixel", "sd | Standard Deviation", "integral | Integral Uniformity | %", "rms | RMS Noise | %"], P("spectUniformity", "spectNoise")),
  heading("Tomographic Resolution", 3, P("spectRods")),
  cells("spect", ["rods | Smallest Rods Visible | mm"], P("spectRods")),
  block("text", { text: "Pass criteria: rods of 11.1 mm and larger visualized.", style: "caption" }, P("spectRods")),
  heading("Tomographic Contrast", 3, P("spectSpheres")),
  cells("spect", ["spheresSeen | Smallest Spheres Visible | mm", "bkg | Sphere Background Mean Pixel"], P("spectSpheres")),
  pageData("spect", "spheres", ["#row | Sphere", "seen | Visualized", "minPx | Min Pixel", "contrast | % Contrast | %"], [], P("spectSpheres")),
  block("text", { text: "Pass criteria: spheres of 25.4 mm and larger visualized.", style: "caption" }, P("spectSpheres")),
  results("System performance for SPECT", P(...SPECT_TESTS)),
  heading("SPECT Artifact Evaluation", 2, P("spectArtifacts")),
  pageData("spect", "artifact", ["#row | Results", "answer | Pass / Fail"], [], P("spectArtifacts")),
  heading("Head Alignment Verification", 2, P("headAlignment")),
  pageData("spect", "alignment", ["#row | Alignment", "answer | Pass / Fail"], [], P("headAlignment")),
];

// GE cardiac CZT: the flood by detector module.
const czt = [
  heading("System Uniformity & Artifact Evaluation", 2, P("czUniformity", "czArtifacts")),
  pageData("cztFlood", "setup", ["matrix | Matrix", "counts | Counts", "isotope | Isotope", "activity | Activity | µCi"], ["Acquisition Parameters | 4"], P("czUniformity")),
  pageData("cztFlood", "modules", ["#row | Detector", "uniformity | Uniformity | %", "central | Central Bad Pixels", "primary | Max Cluster Size, Primary Area | px", "secondary | Max Cluster Size, Secondary Area | px",
    "floodPeak | Peak | keV", "floodFwhm | FWHM | %"], ["Results | 7"], P("czUniformity")),
  cells("cztFlood", ["clusters | Detectors with Clusters Bigger than 7 Bad Pixels", "noise | Noise Level"], P("czArtifacts")),
  pageData("cztFlood", "check", ["#row | Artifacts", "answer | Yes / No"], [], P("czArtifacts")),
  results("System uniformity", P("czUniformity", "czArtifacts")),
];
// D-SPECT: homogeneity indices and the QC jig.
const dspect = [
  heading("Uniformity & Artifact Evaluation", 2, P("dsUniformity", "dsArtifacts")),
  pageData("dsFlood", "setup", ["counts | Counts | M", "isotope | Isotope", "activity | Activity | mCi", "time | Acq. Time | s"], ["Acquisition Parameters | 4"], P("dsUniformity")),
  pageData("dsFlood", "indices", ["#row | Index", "value | Result", "answer | Pass / Fail"], ["Results | 3"], P("dsUniformity")),
  pageData("dsFlood", "check", ["#row | Artifacts", "answer | Pass / Fail"], [], P("dsArtifacts")),
  results("Uniformity", P("dsUniformity", "dsArtifacts")),
  heading("Sensitivity and Energy Resolution (QC Jig)", 2, P("dsSensitivity", "dsEnergy")),
  pageData("dsJig", "jig", ["#row | Test", "value | Result", "answer | Pass / Fail"], ["QC Jig | 3"], P("dsSensitivity")),
];

const checklist = [
  heading("System Interlocks", 2, P("interlocks")),
  pageData("interlocks", "items", ["category | Category", "#row | Checklist Item", "answer | Pass / Fail"], [], P("interlocks")),
  heading("Dose Calibrator & Counting Systems", 2, P("doseCal")),
  heading("Dose Calibrator", 3, P("doseCal")),
  pageData("doseCal", "calibrator", ["#row | Test", "date | Test Date", "answer | Pass / Fail"], [], P("doseCal")),
  heading("Well Counter", 3, P("doseCal")),
  pageData("doseCal", "well", ["#row | Test", "date | Test Date", "answer | Pass / Fail"], [], P("doseCal")),
  heading("Thyroid Uptake Probe", 3, P("doseCal")),
  pageData("doseCal", "uptake", ["#row | Test", "date | Test Date", "answer | Pass / Fail"], [], P("doseCal")),
  pageBreak(and(P("techQc"), P("interlocks", "doseCal"))),
  heading("Technologist QC Evaluation", 2, P("techQc")),
  pageData("techQc", "qc", ["#row | Test", "frequency | Test Frequency", "lastDone | Last Performed", "answer | Pass / Fail"], [], P("techQc")),
  pageData("techQc", "review", ["dates | Review Dates", "missing | Missing QC?"], [], P("techQc")),
  // The Excel's pasted pictures (flood images, spectra, tomographic slices) are the session's key images.
  block("keyImages", { title: "Images", perRow: 3, showCaptions: true, hideWhenEmpty: true }),
];

// ---- annual performance test descriptions (the Excel's Annual Tests sheet) -------------------------------------------
const describe = (title, body, when = null) => [heading(title, 3, when), block("text", { text: body, style: "caption", size: 7.5 }, when)];
const descriptions = [
  heading("Annual Performance Test Descriptions"),
  ...describe("Intrinsic Uniformity & Artifact Evaluation", "Intrinsic uniformity is performed to ensure that the intrinsic detector integral and differential uniformity are sufficient to minimize the production of artifacts and ensure that patient abnormalities can be visualized without interference from the imaging system. These tests also monitor a scintillation unit for electronic problems and crystal deterioration (hydration).", P("intrinsicUniformity")),
  ...describe("System Uniformity & Artifact Evaluation", "System uniformity is performed on all commonly used collimators for defects that might produce artifacts in planar and tomographic studies. System uniformity also ensures that patient abnormalities can be visualized without interference from the imaging system.", P("systemUniformity", "czUniformity", "mbiUniformity")),
  ...describe("Intrinsic Spatial Resolution", "Intrinsic spatial resolution is performed without the collimators to ensure that the system is sufficient to provide satisfactory detection of lesions and delineate detail in clinical images.", P("intrinsicBars", "intrinsicFwhm")),
  ...describe("Extrinsic Spatial Resolution", "Extrinsic spatial resolution is performed to ensure that the system is sufficient to provide satisfactory detection of lesions and delineate detail in clinical images.", P("extrinsicRes", "mbiBars", "mbiRegistration")),
  ...describe("Sensitivity", "System sensitivity is performed to verify that the count rate per time between the two heads is within 5% and to verify that count rate per measured activity is acceptable and within the manufacturers recommendations.", P("sensitivity", "sensitivityAir", "czSensitivity", "dsSensitivity")),
  ...describe("Energy Resolution", "Energy resolution is performed to verify that the full width at half maximum of the photopeak is within the manufacturer's specification, so that scatter is rejected effectively.", P("energyRes", "czEnergy", "dsEnergy")),
  ...describe("Count Rate Performance", "Count rate parameters are performed to ensure that the time to process an event is sufficient to maintain spatial resolution and uniformity in clinical images acquired at high count rates.", P("countRate", "countRateSeries", "czCountRate")),
  ...describe("Video Display", "Performed to ensure that systems used to produce hard copy and monitors that are used for interpretation of clinical studies provide satisfactory image quality in terms of uniformity and spatial resolution.", P("videoDisplay")),
  ...describe("System Performance for SPECT Systems", "Tomographic images of a Jaszczak phantom are acquired to quantitatively verify that SPECT systems provide satisfactory tomographic uniformity, contrast, and spatial resolution.", P(...SPECT_TESTS)),
  ...describe("SPECT Artifact Evaluation", "Analysis of each tomographic slices is performed to assess for any artifacts present in the SPECT images with particular attention given to the detection of ring artifacts.", P("spectArtifacts")),
  ...describe("Head Alignment Verification", "Analysis of the sinogram and linogram is performed to ensure adequate mechanical head alignment as well as current COR corrections are in use.", P("headAlignment")),
  ...describe("System Interlocks", "System interlocks are checked to verify that all system interlocks are operating as designed and that the system is safe and reliable for the nuclear medicine technologist to operate and for imaging patients.", P("interlocks")),
  ...describe("Dose Calibrator & Counting Systems", "Dose calibrators are tested annually to verify that readings from the instruments are accurate. All basic measurements of performance are done at the time of installation and repeated after major repair. Other tests include voltage checks, background, linearity, constancy, and geometry. Thyroid uptake and other counting systems are tested to ensure adequate function.", P("doseCal")),
  ...describe("Technologist Quality Control Evaluation", "Routine quality control is performed to ensure adequate operation on a daily, weekly, and monthly basis. Historical records are reviewed to evaluate implementation of Quality Control Program.", `${P("techQc")} and ${not(IS_CZT)}`),
  ...describe("Technologist Quality Control Evaluation", "Routine quality control is performed to ensure adequate operation on a daily and as needed basis. Historical records are reviewed to evaluate implementation of Quality Control Program.", and(P("techQc"), IS_CZT)),
  heading("References", 3),
  text("American College of Radiology Nuclear Medicine Accreditation Program: https://accreditationsupport.acr.org/support/solutions/articles/11000063279-complete-accreditation-information-nuclear-medicine-and-pet\n"
    + "AAPM Report No. 177 - Acceptance Testing and Annual Physics Survey Recommendations for Gamma Camera, SPECT, and SPECT/CT Systems: https://www.aapm.org/pubs/reports/RPT_177.pdf", "small", { color: "accent", size: 7 }),
];

// Page breaks: a break comes before a group of sections only when the group is printed and an earlier group was too, so a break never
// sits at the top of a page (the groups follow the Excel's pages: floods, resolution, sensitivity with energy resolution and count rate, ...).
const GROUPS = [
  ["flood", P("intrinsicUniformity", "intrinsicArtifacts", "systemUniformity", "systemArtifacts", "czUniformity", "czArtifacts", "mbiUniformity", "mbiArtifacts")],
  ["ds", P("dsUniformity", "dsArtifacts", "dsSensitivity", "dsEnergy")],
  ["res", P("intrinsicBars", "intrinsicFwhm", "extrinsicRes", "mbiBars", "mbiFwhm", "mbiRegistration")],
  ["sens", P("sensitivity", "sensitivityAir", "czSensitivity", "energyRes", "czEnergy", "countRate", "countRateSeries", "czCountRate")],
  ["video", P("videoDisplay")],
  ["spect", P(...SPECT_TESTS, "spectArtifacts", "headAlignment")],
  ["lists", P("interlocks", "doseCal", "techQc")],
];
const breakBefore = (name) => {
  const at = GROUPS.findIndex((g) => g[0] === name);
  return pageBreak(and(GROUPS[at][1], GROUPS.slice(0, at).map((g) => g[1]).join(" or ")));
};

const body = withNotes(k, [...k.front(),
  ...intrinsic, ...system, ...czt, ...mbiFlood,
  ...dspect,
  ...intrinsicRes, ...extrinsicRes, ...mbi,
  ...sensitivity, ...energy, ...countRate,
  breakBefore("video"), ...video,
  breakBefore("spect"), ...spect,
  breakBefore("lists"), ...checklist,
  ...descriptions, ...k.back()], here, "nm-gamma-camera.olympus-suite.json");

k.writeTemplate({ file: "nm-gamma-camera.olympus-template.json", name: "Gamma Camera", scope: "Nuclear Medicine (Gamma Camera)", body,
  description: "Gamma camera annual physics evaluation report: floods, spatial resolution, sensitivity, energy resolution, count rate, video display, SPECT, interlocks, dose calibrator, technologist QC.",
  changeNote: "From the practice's Siemens V6, GE V3, CardioMD, Digirad, GE CZT, GE MBI and D-SPECT gamma camera templates." });
