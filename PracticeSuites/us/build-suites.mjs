// Builds the Ultrasound suite from the practice's "Ultrasound Template V5 Aug 2026" Excel template.
// Run: node build-suites.mjs   Writes ultrasound.olympus-suite.json next to this file.
//
// The Excel template tests every transducer of the system (up to 12 per system) on one Data Page. The macro that hides unused
// transducer blocks is not stored in the template, so the only "switch" is how many transducer rows have readings: the suite's
// transducer table has 12 fixed rows (one per transducer) and the report prints only the used rows. The suite does not use
// per-transducer (for-each) tests, because a for-each test cannot own an input page and the report needs the Excel's tables.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reading, calc, choice, textCol, fixed, writeSuite, constants } from "../common/suite-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const N = 12;                                   // transducer rows on the Data Page (rows 31-42)
const rows = (n) => Array.from({ length: n }, (_, i) => i + 1);
const PF = ["Pass", "Fail"], PFN = ["Pass", "Fail", "N/A"];
// A table needs a reading column: choice-only tables carry a count of findings noted (not printed).
const findings = (n) => reading("findings", "Findings noted", "", Array(n).fill(0));
const fails = (page, table, n, col = "answer", value = "Fail") => rows(n).map((i) =>
  `cases(1 "if" {data.${page}.${table}.${col}.${i}} = "${value}", 0 "otherwise")`).join(" + ");
// The sum of a calculated per-row count over the used transducer rows (an unused row is left out; a used row with a missing answer or
// no used row at all leaves the test Incomplete, so an untouched page never passes).
const total = (list) => `mean(${list}) times count(${list})`;
const bad = (cond) => `cases(1 "if" ${cond}, 0 "otherwise")`;
const geoOk = "round(abs({errH}), 2) <= {const.geoLimit} and round(abs({errV}), 2) <= {const.geoLimit}";

const MECH = ["Power Cord", "Controls", "Wheels and Wheel Locks", "Scanner Housing"];
const STEPS = [0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100];
const PATTERNS = ["Upper Left", "Upper Right", "Lower Left", "Lower Right", "Center"];
const VISUAL = ["95% Patch Visible", "5% Patch Visible", "Distortion Acceptable", "Tearing or Blurring", "Focus Acceptable"];

const pages = [
  { id: "inspection", name: "System Inspection", tables: [
    { id: "items", label: "Ultrasound system mechanical inspection", rowLabel: "System component", rows: fixed(MECH),
      columns: [choice("answer", "Pass / Fail", PFN), textCol("comment", "Comments"), findings(MECH.length)] },
  ] },
  { id: "transducers", name: "Transducers", tables: [
    // A table holds at most 20 columns, so a transducer's inventory and its tests are two tables with the same 12 rows
    // (row n of the evaluation table is transducer n of the inventory table).
    { id: "inventory", label: "Transducer inventory (one row per transducer)", rowLabel: "Transducer", rows: fixed(rows(N).map(String)),
      columns: [
        textCol("model", "Transducer model"), textCol("array", "Array type"), textCol("serial", "Serial No."), textCol("setting", "Exam setting"),
        textCol("freq", "Default frequency"), textCol("gain", "Gain"), reading("ti", "Thermal index", ""), reading("mi", "Mechanical index", ""),
        choice("overall", "Pass / Fail", PF), textCol("comments", "Comments"),
        choice("sens", "System sensitivity Pass / Fail", PF), choice("res", "Spatial resolution Pass / Fail", PF),
        calc("overallBad", "Failed (1 = yes)", bad('{overall} = "Fail"'), null, 0),
        calc("sensBad", "Sensitivity failed (1 = yes)", bad('{sens} = "Fail"'), null, 0),
        calc("resBad", "Spatial resolution failed (1 = yes)", bad('{res} = "Fail"'), null, 0),
      ] },
    { id: "eval", label: "Transducer tests (row n is transducer n above)", rowLabel: "Transducer", rows: fixed(rows(N).map(String)),
      columns: [
        choice("uniformity", "Uniformity", PF),
        choice("artifacts", "Artifacts observed", ["None", "Minor", "Significant"]),
        choice("mech", "Mechanical inspection", PF),
        reading("dop", "Depth of penetration", "cm"), reading("ringDown", "Ring down", "mm"),
        reading("horizT", "Horizontal target", "cm"), reading("horizM", "Horizontal measured", "cm"),
        reading("vertT", "Vertical target", "cm"), reading("vertM", "Vertical measured", "cm"),
        calc("errH", "Horizontal error", "({horizM} - {horizT}) / {horizT} times 100", "%", 2),
        calc("errV", "Vertical error", "({vertM} - {vertT}) / {vertT} times 100", "%", 2),
        calc("geo", "Geometric accuracy within limit", `${bad(geoOk)} = 1`, null),
        reading("axial", "Vertical (axial) cyst diameter", "mm"), reading("lateral", "Horizontal (lateral) cyst diameter", "mm"),
        choice("targets", "1 mm targets observed?", ["Yes", "No"]),
        choice("grayscale", "-6, -3, 3, 6 dB targets observed?", ["Yes", "No"]),
        calc("rc", "All targets observed", `${bad('{targets} = "Yes" and {grayscale} = "Yes"')} = 1`, null),
        calc("uniBad", "Uniformity or artifact failures", bad('{uniformity} = "Fail"') + " + " + bad('{artifacts} = "Significant"'), null, 0),
        calc("mechBad", "Mechanical inspection failed (1 = yes)", bad('{mech} = "Fail"'), null, 0),
        calc("rcBad", "Targets not seen", bad('{targets} = "No"') + " + " + bad('{grayscale} = "No"'), null, 0),
      ] },
  ] },
  { id: "review", name: "Review", tables: [
    { id: "evaluated", label: "Transducer coverage", rowLabel: "Question", rows: fixed(["All clinically used transducers evaluated?"]),
      columns: [choice("answer", "Answer", ["Yes", "No"]), findings(1)] },
    { id: "qc", label: "Quality control review", rowLabel: "Review", rows: fixed(["Quality Control Review"]),
      columns: [choice("answer", "Pass / Fail", PFN), textCol("comment", "Comment"), findings(1)] },
  ] },
  { id: "monitor", name: "Image Display", cells: [
      calc("lmax", "Max. Luminance", "max({data.monitor.steps.lum})", "Cd/m²", 1), calc("lmin", "Min. Luminance", "min({data.monitor.steps.lum})", "Cd/m²", 3),
      calc("lumOk", "Within limits", `${bad("{data.monitor.lmax} >= {const.lmaxMinimum} and {data.monitor.lmin} <= {const.lminMaximum}")} = 1`, null),
      calc("umax", "Lmax", "max({data.monitor.uniformity.lum})", "Cd/m²", 1), calc("umin", "Lmin", "min({data.monitor.uniformity.lum})", "Cd/m²", 1),
      calc("deviation", "% Deviation", "2 times ({data.monitor.umax} - {data.monitor.umin}) / ({data.monitor.umax} + {data.monitor.umin}) times 100", "%", 2),
      calc("uniOk", "Within limit", `${bad("{data.monitor.deviation} <= {const.uniformityLimit}")} = 1`, null)],
    tables: [
    { id: "steps", label: "SMPTE luminance steps", rowLabel: "SMPTE step", rows: fixed(STEPS.map(String)),
      columns: [calc("step", "SMPTE step", "({row.n} - 1) times 10", "%", 0), reading("lum", "Measured luminance", "Cd/m²")] },
    { id: "visual", label: "Visual assessment", rowLabel: "Check", rows: fixed(VISUAL),
      columns: [choice("answer", "Pass / Fail", PF), findings(VISUAL.length)] },
    { id: "uniformity", label: "Luminance uniformity", rowLabel: "Pattern", rows: fixed(PATTERNS),
      columns: [reading("lum", "Measured luminance", "Cd/m²")] },
  ] },
];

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
  return t;
};
const ACR = "ACR Ultrasound Accreditation Program testing instructions";
const worstGeo = "max(max({data.transducers.eval.errH}), -min({data.transducers.eval.errH}), max({data.transducers.eval.errV}), -min({data.transducers.eval.errV}))";
const lumFail = 'cases(1 "if" {data.monitor.lmax} < {const.lmaxMinimum}, 0 "otherwise") + cases(1 "if" {data.monitor.lmin} > {const.lminMaximum}, 0 "otherwise")';
const devFail = 'cases(1 "if" {data.monitor.deviation} > {const.uniformityLimit}, 0 "otherwise")';

const tests = [
  test("mechanical", "Ultrasound System Mechanical Inspection", "Mechanical inspection", fails("inspection", "items", MECH.length),
    { unit: "failed items", decimals: 0, max: 0, criteria: "No item marked Fail (N/A allowed)", reference: ACR }),
  test("transducerEval", "Transducer Evaluation", "Transducers", `${total("{data.transducers.inventory.overallBad}")} + ${total("{data.transducers.eval.mechBad}")}`,
    { unit: "failures", decimals: 0, max: 0, criteria: "Every transducer Pass overall and its physical and mechanical inspection Pass", reference: ACR }),
  test("allEvaluated", "All clinically used transducers evaluated?", "Transducers", fails("review", "evaluated", 1, "answer", "No"),
    { unit: "", decimals: 0, max: 0, criteria: "Answer Yes", reference: ACR }),
  test("uniformity", "Uniformity and Artifact Evaluation", "Transducers", total("{data.transducers.eval.uniBad}"),
    { unit: "failures", decimals: 0, max: 0, criteria: "Uniformity Pass and no significant artifacts for every transducer", reference: ACR }),
  test("sensitivity", "System Sensitivity", "Transducers", total("{data.transducers.inventory.sensBad}"),
    { unit: "failures", decimals: 0, max: 0, criteria: "The physicist's Pass / Fail for each transducer, judged on its depth of penetration (printed; a 16+ cm reading is entered as 16) against the baseline", reference: ACR }),
  test("geometric", "Geometric Accuracy", "Transducers", worstGeo,
    { unit: "%", max: "{const.geoLimit}", criteria: "Horizontal and vertical distance error within ±5 % for every transducer", reference: ACR }),
  test("contrast", "Contrast Resolution", "Transducers", total("{data.transducers.eval.rcBad}"),
    { unit: "targets not seen", decimals: 0, max: 0, criteria: "1 mm targets and -6, -3, 3, 6 dB targets observed for every transducer", reference: ACR }),
  test("spatialResolution", "Spatial Resolution", "Transducers", total("{data.transducers.inventory.resBad}"),
    { unit: "failures", decimals: 0, max: 0, criteria: "The physicist's Pass / Fail for each transducer, judged on the measured cyst diameters (printed) against the baseline", reference: ACR }),
  test("monitor", "Image Display Performance (Monitor)", "Image display", `${lumFail} + ${devFail} + ${fails("monitor", "visual", VISUAL.length)}`,
    { unit: "failed checks", decimals: 0, max: 0, criteria: "Max luminance ≥ 90 Cd/m², min luminance ≤ 1.2 Cd/m², luminance deviation ≤ 30 %, every visual check Pass", reference: "AAPM TG18; ACR Ultrasound Accreditation Program" }),
  test("qcReview", "Quality Control Review", "Quality control", fails("review", "qc", 1),
    { unit: "failed items", decimals: 0, max: 0, criteria: "Quality control programme reviewed: not marked Fail", reference: ACR }),
];

const phantom = "Multipurpose ultrasound phantom (ATS Model 539)";
const walk = {
  mechanical: ["Inspect the ultrasound system for physical damage and wear.", ["Check the power cord and plug for cracks, discoloration or damage.", "Check the controls for dirty or broken switches and knobs and burned out lights.", "Check that the wheels turn freely and the wheel locks hold.", "Check the scanner housing for dents or other damage.", "Choose Pass, Fail or N/A for each component. Any Fail fails the test."]],
  transducerEval: ["Record the overall result of each transducer tested.", ["Add one row per transducer on the Transducers page: model, array type, serial number, exam setting, indices and gain.", "Fill in the tests below for that transducer.", "Mark the transducer Pass or Fail overall, and its mechanical inspection (transducer, cable and connector) Pass or Fail. Any Fail fails the test."]],
  allEvaluated: ["Confirm every transducer the site uses clinically was evaluated.", ["Compare the transducers tested with the site's list of clinically used transducers.", "Answer Yes or No on the Review page."]],
  uniformity: ["Scan the uniform region of the phantom with each transducer and look for artifacts.", [phantom + " on the scan head with gel; use the transducer's default exam preset.", "Judge the uniformity of the image Pass or Fail.", "Record the artifacts seen (None, Minor, Significant), for example drop-outs under the transducer face. Significant artifacts fail the test."]],
  sensitivity: ["Measure the depth of penetration of each transducer.", ["Scan the uniform region of the phantom at the default setting.", "Record the greatest depth at which the speckle is still visible, in cm (enter 16 for a 16+ cm reading).", "Record the ring down (dead zone) in mm.", "Mark each transducer's System sensitivity Pass or Fail in the transducer inventory (the physicist's judgement against the baseline). Any Fail fails the test."]],
  geometric: ["Measure vertical and horizontal distances on the wire targets.", ["Scan the vertical and horizontal pin groups of the phantom.", "Enter the known (target) and measured distances for each axis in cm.", "The percent error of each axis is calculated; the largest absolute error is the result."]],
  contrast: ["Check that the 1 mm targets and the grayscale (-6, -3, +3, +6 dB) targets are visible.", ["Scan the targets with each transducer where the phantom allows.", "Answer Yes or No for the 1 mm targets and for the grayscale targets.", "Each No fails the test."]],
  spatialResolution: ["Measure the cyst diameters in the phantom image.", ["Measure the vertical and horizontal diameter of a cyst target with the calipers.", "Enter both in mm.", "Mark each transducer's Spatial resolution Pass or Fail in the transducer inventory (the physicist's judgement against the baseline). Any Fail fails the test."]],
  monitor: ["Evaluate the system's display with the SMPTE pattern.", ["Display the SMPTE pattern and measure the luminance of each step with the photometer.", "Check the 95 % and 5 % patches, distortion, tearing or blurring and focus, and mark each Pass or Fail.", "Measure the luminance of the four corners and the centre of a uniform pattern; the maximum, minimum and % deviation are calculated.", "The test fails when the maximum luminance is below 90 Cd/m², the minimum is above 1.2 Cd/m², the uniformity deviation exceeds 30 % or a visual check fails."]],
  qcReview: ["Review the site's ultrasound quality control records.", ["Review the site's QC log for the system with the QC technologist.", "Choose Pass, Fail or N/A on the Review page."]],
};
for (const t of tests) { const [purpose, steps] = walk[t.id]; t.walkthrough = { purpose, steps }; }

writeSuite({ dir: here, file: "ultrasound.olympus-suite.json", modality: "Ultrasound", name: "Ultrasound",
  description: "Annual ultrasound physics evaluation (ACR Ultrasound Accreditation Program tests, per transducer)",
  changeNote: "From the practice's Ultrasound template V5 (Aug 2026).",
  definition: { equipment: [phantom, "Calibrated photometer (luminance meter)", "SMPTE test pattern", "Ultrasound gel"],
    generalNotes: ["Built from the practice's Ultrasound template V5 (Aug 2026). The transducer table has 12 fixed rows, as the template does; unused rows are left empty."],
    constants: constants([["geoLimit", 5, "%", "Geometric accuracy: largest horizontal or vertical distance error"], ["lmaxMinimum", 90, "Cd/m²", "Image display: minimum of the maximum luminance"],
      ["lminMaximum", 1.2, "Cd/m²", "Image display: maximum of the minimum luminance"], ["uniformityLimit", 30, "%", "Image display: luminance uniformity deviation limit"]]),
    pages, tests, overrides: [] } });
