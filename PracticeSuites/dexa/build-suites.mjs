// Builds the Bone Densitometry (DEXA) suite from the practice's DEXA templates: "DEXA GE V5 Jul 2026" and "DEXA Hologic V6 Feb 2026".
// Run: node build-suites.mjs   Writes dexa.olympus-suite.json next to this file.
//
// The two Excel templates (no VBA, no capability switches) share only the DEXA Results Summary table and the Radiation Scatter
// Measurements table; the rest is each vendor's own QC (GE: QA summary, BMD and composition calibration; Hologic: control-plot trend,
// BMD change, body composition calibration, radiographic uniformity). The base suite holds the shared pages with a generic
// results/scatter test (any other make); the GE and Hologic make layers remove those two tests and add their full test list in the
// order of the Excel's Summary page, so the report's summary and the testing order match each template.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reading, calc, choice, fixed, writeSuite, constants } from "../common/suite-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const PFN = ["Pass", "Fail", "N/A"], YN = ["Yes", "No"];
const same = (n, v) => Array(n).fill(v);
const fails = (page, table, n, col = "answer", value = "Fail") => Array.from({ length: n }, (_, i) =>
  `cases(1 "if" {data.${page}.${table}.${col}.${i + 1}} = "${value}", 0 "otherwise")`).join(" + ");

// ---- test helper (as the other practice suites) ----
const test = (id, name, section, formula, o = {}) => {
  const t = { id, name, section, inputs: [] };
  if (o.kind) t.kind = o.kind;
  t.formula = formula;
  if (o.unit != null) t.resultUnit = o.unit;
  t.decimals = o.decimals ?? 2;
  const limits = {};
  if (o.min != null) limits.min = String(o.min);
  if (o.max != null) limits.max = String(o.max);
  if (Object.keys(limits).length) t.limits = limits;
  for (const k of ["applies", "when", "criteria", "reference"]) if (o[k]) t[k] = o[k];
  t.walkthrough = o.walk;
  return t;
};
const walk = (purpose, ...steps) => ({ purpose, steps: steps.flat() });

// ---- shared pages ----
const resultsPage = { id: "results", name: "DEXA Results Summary", tables: [
  { id: "total", label: "DEXA results summary (phantom scan)", rowLabel: "Region", rows: fixed(["Total"]),
    columns: [reading("area", "Area", "cm²"), reading("bmc", "BMC", "g"), reading("bmd", "BMD", "g/cm²")] },
] };
const scatterPage = { id: "scatter", name: "Radiation Scatter Measurements", tables: [
  { id: "rows", label: "Radiation scatter measurements (measured during the daily QC scan)", rowLabel: "Location", rows: fixed(["1 m from phantom"]),
    columns: [reading("rate", "Highest measured rate", "mR/hr"), choice("operator", "Operator station beyond the required distance from the scanner", YN)] },
] };

// ---- shared tests (ids differ per layer so each layer lists its tests in the Excel's order) ----
const SCATTER = "Radiation Scatter Measurements";
const OPERATOR_1M = "Operator station at least 1 m from the scanner";
const scatterTest = (id) => test(id, SCATTER, SCATTER, fails("scatter", "rows", 1, "operator", "No"), {
  unit: "operator stations too close", decimals: 0, max: 0,
  criteria: `${OPERATOR_1M} (2 m for the GE Lunar iDXA). The highest rate measured at 1 m from the phantom is recorded, not judged: the manufacturers publish no operator-position limit that applies at 1 m`,
  reference: "GE Lunar enCORE user manual, Operator Safety (Prodigy: 1 m, iDXA: 2 m from the centre of the scanner); Hologic QDR Technical Specifications MAN-11124 (scatter < 0.01 mGy/h at 2 m, Horizon)",
  walk: walk("Measure the scattered radiation at 1 m from the phantom while the daily QC scan runs, and check the operator's distance from the scanner.", [
    "Place the scatter probe 1 m from the phantom (a sphere around the scanned area) and start the daily QC scan; the scatter reading is taken during the QC scan.",
    "Record the highest rate measured at 1 m, in mR/hr.",
    "Confirm the operator station is at least the operator distance from the scanner: 1 m, or 2 m for a GE Lunar iDXA (Yes or No). No fails the test."]) });
const RESULTS = "DEXA Results Summary";
const PHANTOM_STEP = "Scan the manufacturer's QC phantom as for the daily QC.";

// ---- base: generic results and scatter (any make) ----
const baseTests = [
  test("dexaResults", RESULTS, RESULTS, "{data.results.total.bmd.1}", { kind: "informational", unit: "g/cm²", decimals: 3,
    criteria: "Informational: total BMD of the phantom scan (make layers add the manufacturer's criteria)",
    walk: walk("Record the phantom scan results.", [PHANTOM_STEP, "Enter the total area, BMC and BMD of the scan."]) }),
  scatterTest("scatter"),
];

// ---- GE (Lunar) layer: DEXA GE V5 Jul 2026 ----
const QA = ["Startup Status", "Mechanical Tests", "X-Ray / Detector Status", "Calibration Status", "Phantom Status"];
const CAL = ["BMD High", "BMD Medium", "BMD Low"];
const COMP = ["Fat", "Normal", "Lean"];
const GEREF = "GE Lunar manufacturer QC and calibration procedures";
const GEQA = "GE Lunar enCORE user manual, Daily Quality Assurance (Precision and Accuracy): the BMD of each calibration block chamber within 0.030 g/cm² of its expected value";
const gePages = [
  { id: "geQa", name: "Quality Assurance Summary", tables: [
    { id: "items", label: "Quality assurance summary", rowLabel: "Test description", rows: fixed(QA),
      columns: [choice("answer", "Pass / Fail", PFN)] }] },
  { id: "geMedium", name: "BMD Medium", cells: [
    reading("bmdMedium", "BMD Medium (3.000 mA)", "g/cm²"), reading("deviation", "Deviation", "%")], tables: [] },
  { id: "geCal", name: "BMD Calibration", tables: [
    { id: "rows", label: "BMD calibration", rowLabel: "Test", rows: fixed(CAL),
      columns: [reading("avg", "Mean", "g/cm²"), reading("covPct", "COV", "%"), choice("result", "Pass / Fail", PFN),
        calc("dev", "Deviation from expected", 'round({avg} - cases({const.chamberHigh} "if" {row.n} = 1, {const.chamberMedium} "if" {row.n} = 2, {const.chamberLow} "otherwise"), 4)', "g/cm²", 3)] }] },
  { id: "geComp", name: "Composition Calibration", tables: [
    { id: "rows", label: "Composition calibration (tissue reference values)", rowLabel: "Test", rows: fixed(COMP),
      columns: [reading("lower", "Lower limit", "%"), reading("avg", "Mean", "%"), reading("upper", "Upper limit", "%"),
        choice("qc", "QC result", PFN),
        calc("outside", "Outside the limits (1 = yes)", 'cases(1 "if" {avg} < {lower} or {avg} > {upper}, 0 "otherwise")', null, 0)] }] },
];
const geTests = [
  test("geQa", "Quality Assurance Summary", "Quality Assurance Summary", fails("geQa", "items", QA.length), {
    unit: "failed items", decimals: 0, max: 0, criteria: "No item marked Fail (N/A allowed)", reference: GEREF,
    walk: walk("Record the outcome of the system's own start-up, mechanical, x-ray and detector, calibration and phantom checks.", [
      "Start the system and watch the start-up sequence; note any error message.",
      "Check the mechanical operation of the scan arm and table.",
      "Review the x-ray and detector status and the calibration status in the system's QC and service screens.",
      "Review the phantom (daily QC) status.",
      "Choose Pass, Fail or N/A for each line. Any Fail fails the test."]) }),
  test("geResults", RESULTS, RESULTS, "max(max({data.geCal.rows.dev}), -min({data.geCal.rows.dev}))", { unit: "g/cm²", max: "{const.geChamberTolerance}", decimals: 3,
    criteria: "BMD of each calibration block chamber (High, Medium, Low) within 0.030 g/cm² of its expected value (GE daily quality assurance); the phantom scan results and the Medium chamber deviation % are recorded", reference: GEQA,
    walk: walk("Record the phantom scan results and check each calibration block chamber against its expected BMD.", [
      PHANTOM_STEP, "Enter the total area, BMC and BMD of the scan.",
      "Enter the BMD Medium (3.000 mA) and the deviation % reported by the QC trend (recorded).",
      "On the BMD Calibration page enter the mean BMD of the High, Medium and Low chambers. The deviation of each chamber from its nominal expected value (1.500, 1.000 and 0.500 g/cm²) is calculated; the largest must not exceed 0.030 g/cm²."]) }),
  test("geBmdCal", "BMD Calibration", "BMD Calibration", fails("geCal", "rows", 3, "result"), {
    unit: "failed standards", decimals: 0, max: 0, criteria: "BMD High, Medium and Low calibration results Pass (as reported by the system); the Mean and COV are recorded", reference: GEREF,
    walk: walk("Record the BMD calibration (secondary calibration) results.", [
      "Run or open the BMD calibration check with the calibration standards.", "Enter the mean BMD and the COV of each of the High, Medium and Low standards.",
      "Choose Pass, Fail or N/A for each. Any Fail fails the test."]) }),
  test("geComp", "Composition Calibration", "Composition Calibration", `max({data.geComp.rows.outside}) + ${fails("geComp", "rows", 3, "qc")}`, {
    unit: "failures", decimals: 0, max: 0, criteria: "Fat, Normal and Lean tissue means within their lower and upper limits, and no QC result marked Fail", reference: GEREF,
    walk: walk("Check the tissue composition calibration against the system's limits.", [
      "Open the composition (tissue) calibration results.", "Enter the lower limit, mean and upper limit of Fat, Normal and Lean.",
      "Choose the system's QC result. The test fails if a mean is outside its limits or a result is Fail."]) }),
  scatterTest("geScatter"),
];
const geLayer = { make: "GE", note: "GE (Lunar): QA summary, BMD and composition calibration; the DEXA results test judges each calibration chamber against the GE daily QA tolerance",
  ops: [{ op: "remove", id: "dexaResults" }, { op: "remove", id: "scatter" },
    ...gePages.map((p) => ({ op: "addPage", page: p })), ...geTests.map((t) => ({ op: "add", test: t }))] };

// The GE Lunar iDXA (fan beam) asks the operator to stay 2 m from the scanner (the Prodigy: 1 m).
const idxaLayer = { make: "GE", model: "Lunar iDXA", note: "GE Lunar iDXA: the operator stays at least 2 m from the scanner",
  ops: [
    { op: "patchPage", id: "scatter", set: { tables: { rows: { columns: { operator: { label: "Operator station beyond the required distance from the scanner (2 m)" } } } } } },
    { op: "patch", id: "geScatter", set: {
      criteria: "Operator station at least 2 m from the scanner (GE Lunar iDXA). The highest rate measured at 1 m from the phantom is recorded, not judged: the manufacturer publishes no operator-position limit that applies at 1 m" } }] };

// ---- Hologic layer: DEXA Hologic V6 Feb 2026 ----
const PLOTS = ["BMD", "BMC", "Area"];
const HREF = "Hologic QDR system QC (control plots, uniformity and body composition calibration)";
const hPages = [
  { id: "hTrend", name: "Trend Summary", tables: [
    { id: "plots", label: "Trend summary (control plots)", rowLabel: "Control plot", rows: fixed(PLOTS),
      columns: [reading("points", "No. of points"), reading("plotMean", "Plot mean"), reading("refMean", "Ref. mean"),
        calc("diff", "Plot mean vs ref. mean", "abs(({plotMean} - {refMean}) / {refMean}) times 100", "%", 2),
        reading("cv", "CV", "%"), choice("answer", "Pass / Fail", PFN),
        calc("bad", "Failed (1 = yes)", 'cases(0 "if" {answer} = "N/A", 1 "if" {answer} = "Fail", 1 "if" {diff} > {const.trendLimit}, 0 "otherwise")', null, 0),
        // The Excel's "< ±1.5 %" column, as text: the plot mean against the reference mean.
        calc("within", "Within the limit", 'cases("Pass" "if" {diff} <= {const.trendLimit}, "Fail" "otherwise")', null, 0)] }] },
  { id: "hChange", name: "BMD Change", cells: [
    reading("previous", "Previous BMD", "g/cm²"),
    calc("vsBaseline", "BMD change vs. baseline (plot mean)", "({data.results.total.bmd.1} - {data.hTrend.plots.plotMean.1}) / {data.hTrend.plots.plotMean.1} times 100", "%", 2),
    calc("vsReference", "BMD change vs. reference mean", "({data.results.total.bmd.1} - {data.hTrend.plots.refMean.1}) / {data.hTrend.plots.refMean.1} times 100", "%", 2),
    calc("vsPrevious", "BMD change vs. previous", "({data.results.total.bmd.1} - {data.hChange.previous}) / {data.hChange.previous} times 100", "%", 2)], tables: [] },
  { id: "hBody", name: "Body Composition Calibration", tables: [
    { id: "result", label: "Body composition calibration", rowLabel: "Test", rows: fixed(["Result"]),
      columns: [choice("answer", "Result", PFN)] }] },
  { id: "hUniformity", name: "Radiographic Uniformity", tables: [
    { id: "sd", label: "Radiographic uniformity", rowLabel: "Test", rows: fixed(["Global SD"]),
      columns: [reading("high", "High air", null), reading("low", "Low air", null), choice("answer", "Result", PFN)] }] },
];
const hTests = [
  test("hTrend", "Trend Summary", "Trend Summary", "max({data.hTrend.plots.bad})", { unit: "failed plots", decimals: 0, max: 0,
    criteria: "Plot mean within ±1.5 % of the reference mean and no plot marked Fail (BMD, BMC, Area; N/A rows are left out); the CV is recorded, not judged", reference: HREF,
    walk: walk("Review the phantom control plots (trend) of BMD, BMC and area.", [
      "Run the daily QC phantom scan history report (the control plots) and note the number of points, plot mean and reference mean of BMD, BMC and Area.",
      "Enter the CV of each plot and choose Pass, Fail or N/A for each. The percent difference of the plot mean from the reference mean is calculated.",
      "The test fails when a plot is marked Fail or its plot mean differs from the reference mean by more than 1.5 %."]) }),
  test("hResults", RESULTS, RESULTS, "{data.results.total.bmd.1}", { kind: "informational", unit: "g/cm²", decimals: 3,
    criteria: "Informational: total BMD of the phantom scan (judged in BMD Change)",
    walk: walk("Record the phantom scan results.", [PHANTOM_STEP, "Enter the total area, BMC and BMD of the scan."]) }),
  test("hChange", "BMD Change", "BMD Change", "{data.hChange.vsReference}", { unit: "%", min: "-{const.trendLimit}", max: "{const.trendLimit}", decimals: 2,
    criteria: "BMD of the phantom scan within ±1.5 % of the reference mean of the BMD control plot (Hologic's control-plot tolerance); the change from the plot mean (baseline) and from the previous survey is recorded (added by the suite: the Excel types Pass)", reference: HREF,
    walk: walk("Compare the phantom BMD with the control plot's reference mean, its plot mean and the previous survey.", [
      "Use the total BMD entered in the DEXA Results Summary and the BMD row of the trend (plot mean and reference mean).",
      "Enter the BMD of the previous survey. The change vs. the reference mean, vs. the plot mean (baseline) and vs. previous is calculated.",
      "The test fails when the change vs. the reference mean is outside ±1.5 %."]) }),
  test("hBody", "Body Composition Calibration", "Body Composition Calibration", fails("hBody", "result", 1), { unit: "failed", decimals: 0, max: 0,
    criteria: "Body composition calibration result Pass (as reported by the system)", reference: HREF,
    walk: walk("Record the body composition calibration result.", ["Open the body composition calibration result of the daily QC.", "Choose Pass, Fail or N/A."]) }),
  test("hUniformity", "Radiographic Uniformity", "Radiographic Uniformity", fails("hUniformity", "sd", 1), { unit: "failed", decimals: 0, max: 0,
    criteria: "Radiographic uniformity (global SD of the high and low air scans) Pass (as reported by the system)", reference: HREF,
    walk: walk("Record the radiographic uniformity (air scan) result.", [
      "Open the radiographic uniformity result of the daily QC.", "Enter the global SD of the high air and low air scans.", "Choose the system's result: Pass, Fail or N/A."]) }),
  scatterTest("hScatter"),
];
const hologicLayer = { make: "Hologic", note: "Hologic: control-plot trend, BMD change, body composition calibration, radiographic uniformity",
  ops: [{ op: "remove", id: "dexaResults" }, { op: "remove", id: "scatter" },
    ...hPages.map((p) => ({ op: "addPage", page: p })), ...hTests.map((t) => ({ op: "add", test: t }))] };

writeSuite({ dir: here, file: "dexa.olympus-suite.json", modality: "Bone Densitometry (DEXA)", name: "Bone Densitometry (DEXA)",
  description: "Annual bone densitometry (DEXA) physics evaluation: GE (Lunar) and Hologic QC review and radiation scatter",
  changeNote: "From the practice's DEXA templates: GE V5 (Jul 2026) and Hologic V6 (Feb 2026).",
  definition: { equipment: ["Calibrated survey / scatter meter (R/F probe)", "Manufacturer's QC phantom", "Manufacturer's calibration standards (GE: BMD and tissue)"],
    generalNotes: ["Built from the practice's DEXA templates GE V5 (Jul 2026) and Hologic V6 (Feb 2026). The templates have no macros; the pass/fail results the system's own QC reports are entered as answers."],
    constants: constants([["trendLimit", 1.5, "%", "Hologic control plot and BMD change tolerance"], ["geChamberTolerance", 0.03, "g/cm²", "GE daily QA: calibration block chamber BMD tolerance from its expected value"],
      ["chamberHigh", 1.5, "g/cm²", "GE calibration block: nominal expected BMD of the High chamber"], ["chamberMedium", 1.0, "g/cm²", "GE calibration block: nominal expected BMD of the Medium chamber"],
      ["chamberLow", 0.5, "g/cm²", "GE calibration block: nominal expected BMD of the Low chamber"]]),
    pages: [resultsPage, scatterPage], tests: baseTests, overrides: [geLayer, idxaLayer, hologicLayer] } });
