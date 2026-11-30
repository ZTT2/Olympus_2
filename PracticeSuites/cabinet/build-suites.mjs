// Builds the X-Ray (Cabinet) suite from the practice's cabinet x-ray Excel templates: Radiographic Cabinet V6 (Jan 2026, the
// Faxitron BioVision specimen cabinet, the base), Cabinet Brevera V1 (Hologic Brevera, a make and model layer) and Baggage
// Scanner V1 (Aug 2026; baggage scanners have many makes, so it is selected by the unit's "Cabinet use" field, not a layer).
// Run: node build-suites.mjs. Writes xray-cabinet.olympus-suite.json next to this file.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reading, calc, choice, textCol, fixed, constants, writeSuite } from "../common/suite-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const BAGGAGE = "Baggage / parcel inspection";
const baggage = `{unit.cabinetUse} = "${BAGGAGE}"`;
const notBaggage = `{unit.cabinetUse} != "${BAGGAGE}"`;
// The Hologic Brevera is the only Hologic cabinet in the practice's templates; matching the brand (not the exact model text)
// keeps "Brevera Breast Biopsy System" and the like on the same path as the layer, which matches the make.
const notBrevera = `{unit.brand} != "Hologic"`;
const PF = ["Pass", "Fail", "N/A"], YN = ["Yes", "No"];
// A section's Comments box: a one-row table with a text column, printed by the report's "notes" block (page item <page>.<id>.text).
const commentsTable = (id) => ({ id, label: "Comments", rowLabel: "", rows: fixed(["Comments"]), columns: [textCol("text", "Comments")] });
// A per-row verdict printed as text (the numeric columns beside it are what the tests read).
const verdict = (cond, id = "ok", label = "Pass / Fail") => calc(id, label, `cases("Pass" "if" ${cond}, "Fail" "otherwise")`, "", 0);

// No answer column has a default: an untouched page is Incomplete, never Pass (the orchestrator's decision for every modality).
// The Excel lists the lights in one table; a baggage scanner has only Power, X-Ray On and Stop, so those three are one table
// (always answered) and the rest another (not required, and not printed, for a baggage scanner).
const COMMON_LIGHTS = ["Power", "X-Ray On", "Stop"];
const OTHER_LIGHTS = ["Standby", "Door Open", "Ready", "X-Ray", "Error"];
const SYSTEMS = ["Cabinet Housing", "Cables", "Switches"];
const NOTES = ["Cabinet housing was inspected for damage.  The cabinet housing appears to be intact and adequately secured.",
  "Cables were inspected for damage.  Cables are secure and void of fraying or exposed wiring.",
  "All switches are functioning correctly.  No errors were noted when powering the unit on/off."];
// Where the survey picture of each cabinet puts a reading (the Faxitron picture, the Brevera picture and the baggage scanner picture).
const POINTS = ["Top", "Control Panel", "Door", "Front", "Back", "Left Side", "Right Side", "Entrance", "Exit", "Bottom"];

const ANSWER = () => [choice("answer", "Pass / Fail", PF)];

const pages = [
  { id: "cleaning", name: "Cleaning and Maintenance", tables: [
    { id: "cleaned", label: "System cleaning", rowLabel: "Evaluation", rows: fixed(["Were all system surfaces cleaned?", "Was the X-Ray chamber interior floor cleaned?"]),
      columns: [choice("answer", "Yes / No", YN)] },
    { id: "maintenance", label: "System maintenance", rowLabel: "System", rows: fixed(SYSTEMS),
      columns: [{ ...textCol("notes", "Notes"), defaults: NOTES }, ...ANSWER()] },
    commentsTable("comments"),
  ] },
  { id: "lights", name: "Indicator Lights", tables: [
    { id: "lights", label: "Indicator light testing", rowLabel: "Light", rows: fixed(COMMON_LIGHTS), columns: ANSWER() },
    { id: "others", label: "Other indicator lights (not on a baggage scanner)", rowLabel: "Light", rows: fixed(OTHER_LIGHTS), columns: ANSWER() },
  ] },
  { id: "conditioning", name: "X-Ray Tube Conditioning", tables: [
    { id: "steps", label: "X-ray tube conditioning", rowLabel: "Step", rows: fixed(["1", "2", "3", "4", "5"]),
      columns: [reading("time", "Exposure Time", "s"), choice("avg", "Image Averaging", ["None", "2x", "4x", "8x", "16x"], Array(5).fill("8x")),
        reading("kvp", "kV", "kV"), choice("answer", "Pass / Fail", PF)] },
  ] },
  { id: "phantom", name: "ACR Wax Phantom", tables: [
    { id: "setup", label: "Technique", rowLabel: "", rows: fixed(["Setup"]), columns: [textCol("mode", "Mode"), reading("kvp", "kVp", "kV"), reading("time", "Time", "s")] },
    { id: "features", label: "Features observed", rowLabel: "Object", rows: fixed(["Masses", "Fibers", "Specks"]),
      columns: [reading("observed", "Observed"), reading("total", "Total Features", "", [4, 4, 4])] },
    { id: "roi", label: "ROI measurements", rowLabel: "ROI", rows: fixed(["1", "2", "3", "4"]),
      columns: [reading("roiMean", "Mean ROI"), reading("roiSd", "STD ROI"),
        calc("snr", "SNR", "{roiMean} / {roiSd}", "", 2),
        calc("meanDiff", "Mean % Difference", "abs({roiMean} - mean({data.phantom.roi.roiMean})) / (({roiMean} + mean({data.phantom.roi.roiMean})) / 2) times 100", "%", 2),
        calc("snrDiff", "SNR % Difference", "abs({snr} - mean({data.phantom.roi.snr})) / (({snr} + mean({data.phantom.roi.snr})) / 2) times 100", "%", 2),
        verdict("{meanDiff} <= 5 and {snrDiff} <= 10")] },
  ] },
  { id: "uniformity", name: "Field-of-View Uniformity", tables: [
    { id: "setup", label: "Technique", rowLabel: "", rows: fixed(["Setup"]), columns: [textCol("mode", "Mode"), reading("kvp", "kVp", "kV"), reading("time", "Time", "s")] },
    { id: "blocks", label: "Uniformity test", rowLabel: "Exposure", rows: fixed(["Manual Exposure", "Manual Exposure", "Auto Exposure", "Auto Exposure"]),
      columns: [choice("block", "Block", ["Without", "With"], ["Without", "With", "Without", "With"]), choice("artifacts", "Artifacts Observed?", YN),
        choice("answer", "Pass / Fail", PF)] },
  ] },
  { id: "gain", name: "Gain Calibration", tables: [
    { id: "result", label: "Gain calibration (Hologic Brevera)", rowLabel: "Result", rows: fixed(["Gain calibration"]), columns: [choice("answer", "Result", PF)] }] },
  { id: "survey", name: "Radiation Survey", tables: [
    { id: "setup", label: "Survey setup", rowLabel: "", rows: fixed(["Setup"]),
      columns: [textCol("phantom", "Phantom"), textCol("meter", "Survey Meter"), reading("kvp", "kV", "kV"), reading("ma", "mA", "mA"), reading("time", "Time", "s"),
        reading("bg", "Background", "mR/hr"), textCol("settings", "Settings")] },
    { id: "points", label: "Exposure rate at the accessible surfaces", rowLabel: "Location", rows: fixed(POINTS),
      columns: [reading("rate", "Measured", "mR/hr"), choice("dist", "Distance from surface", ["5 cm", "10 cm"], Array(10).fill("5 cm")),
        calc("limit", "Limit", 'cases({const.limit5} "if" {dist} = "5 cm", {const.limit10} "otherwise")', "mR/hr", 2),
        calc("pct", "% of Limit", "{rate} / {limit} times 100", "%", 0), verdict("{pct} <= 100")] },

  ] },
];

// Count of "Fail" answers over a table's rows. An unanswered row makes the test Incomplete (no default answer).
const ans = (page, table, i, col = "answer") => `{data.${page}.${table}.${col}.${i}}`;
const fails = (page, table, n, bad = "Fail", col = "answer") =>
  Array.from({ length: n }, (_, i) => `cases(1 "if" ${ans(page, table, i + 1, col)} = "${bad}", 0 "otherwise")`).join(" + ");
// Only the rows the physicist has started (a time or kV entered) are judged; with none started the test is Incomplete (E316).
const failsOfUsed = (page, table, n) =>
  Array.from({ length: n }, (_, i) =>
    `cases(cases(1 "if" ${ans(page, table, i + 1)} = "Fail", 0 "otherwise") "if" {data.${page}.${table}.rows} >= ${i + 1}, 0 "otherwise")`).join(" + ");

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
const CFR = "21 CFR 1020.40; state regulations";
const P = "{data.phantom.roi";
// A baggage scanner has none of these tests (its Excel summary has three rows); the Brevera lists them as N/A (its Excel summary prints N/A).
const imaging = { when: notBaggage, applies: notBrevera };
const tests = [
  test("cleaning", "System Cleaning", "System Cleaning", fails("cleaning", "cleaned", 2, "No"), { unit: "items not done", decimals: 0, max: 0, criteria: "System surfaces and the chamber floor cleaned" }),
  test("maintenance", "System Maintenance", "System Cleaning", fails("cleaning", "maintenance", 3), { unit: "failed items", decimals: 0, max: 0, criteria: "Housing, cables and switches intact and working", reference: CFR }),
  test("lights", "Indicator Light Testing", "Indicator Lights", `${fails("lights", "lights", 3)} + cases(0 "if" ${baggage}, ${fails("lights", "others", 5)} "otherwise")`,
    { unit: "failed lights", decimals: 0, max: 0, criteria: "Every indicator light fitted works (N/A for a light the unit does not have; a baggage scanner has Power, X-Ray On and Stop)", reference: CFR }),
  test("conditioning", "X-Ray Tube Conditioning", "X-Ray Tube Conditioning", failsOfUsed("conditioning", "steps", 5), { unit: "failed steps", decimals: 0, max: 0, ...imaging, criteria: "Every conditioning step completes without error" }),
  test("phantomMeanDiff", "ACR Wax Phantom: Mean ROI % Difference", "ACR Wax Phantom", `max(${P}.meanDiff})`, { unit: "%", max: 5, ...imaging, criteria: "Mean % difference ≤ 5 %" }),
  test("phantomSnrDiff", "ACR Wax Phantom: SNR % Difference", "ACR Wax Phantom", `max(${P}.snrDiff})`, { unit: "%", max: 10, ...imaging, criteria: "SNR % difference ≤ 10 %" }),
  test("phantomSnr", "ACR Wax Phantom: SNR", "ACR Wax Phantom", `mean(${P}.snr})`, { unit: "", min: 50, ...imaging, criteria: "Average SNR ≥ 50" }),
  test("uniformity", "Field-of-View Uniformity Evaluation", "Field-of-View Uniformity", fails("uniformity", "blocks", 4), { unit: "failed exposures", decimals: 0, max: 0, ...imaging, criteria: "No artifacts that affect the image" }),
  test("survey", "Radiation Survey", "Radiation Survey", "max({data.survey.points.pct})",
    { unit: "% of limit", decimals: 0, max: 100, criteria: "< 0.3 mR/hr at ≤ 5 cm, < 0.1 mR/hr at ≤ 10 cm from any accessible surface", reference: "21 CFR 1020.40(c)(1): 0.5 mR in 1 hour at 5 cm" }),
];

const walkthroughs = {
  cleaning: ["Clean the system and record it.", ["Clean all surfaces and the chamber floor with isopropyl alcohol wipes.", "Answer Yes or No for each item on the Cleaning and Maintenance page; there is no default answer."]],
  maintenance: ["Inspect the cabinet housing, cables and switches.", ["Look for damage to the housing and check it is secured.", "Check cables for fraying or exposed wiring and that every switch works when powering the unit on and off.", "Choose Pass or Fail for each system and edit the notes."]],
  lights: ["Check every indicator light the unit has.", ["Operate the unit and watch each light (power, standby, door open, ready, x-ray, x-ray on, stop, error).", "Choose Pass or Fail for each light; choose N/A for a light the unit does not have. A baggage scanner needs only the first table (Power, X-Ray On, Stop)."]],
  conditioning: ["Condition the x-ray tube before imaging.", ["Run the unit's conditioning sequence at each kV step with the exposure time and image averaging shown.", "Enter the time and kV of each step you ran and choose Pass or Fail for it; leave unused steps empty."]],
  phantomMeanDiff: ["Image the ACR wax phantom and measure four ROIs.", ["Expose the phantom in full manual at the kVp and time of the technique.", "Draw an ROI in each quadrant and enter the mean and the standard deviation of each.", "Record the masses, fibers and specks observed; the SNR and differences are worked out."]],
  phantomSnrDiff: ["Compare each ROI's SNR with the average SNR.", ["Use the four ROIs entered for the phantom evaluation."]],
  phantomSnr: ["Check the average SNR is at least 50.", ["Use the four ROIs entered for the phantom evaluation."]],
  uniformity: ["Image a uniform field and look for artifacts.", ["Expose with and without the block, in manual and in auto exposure.", "Mark whether artifacts are seen and choose Pass or Fail for each exposure."]],
  survey: ["Survey the accessible surfaces of the cabinet while it exposes the phantom.", ["Put the phantom in the chamber (specimen wheel, 1/2 in acrylic block or an 11 in x 11 in lead sheet) and expose at the technique entered.", "With the survey meter, measure at each accessible surface (top, control panel, door, front, back, sides, entrance, exit, bottom) and note the background.", "Enter each reading; choose 10 cm for a reading taken at 10 cm. The result is the highest reading as a share of its limit."]],
};
for (const t of tests) { const [purpose, steps] = walkthroughs[t.id]; t.walkthrough = { purpose, steps }; }

// Hologic Brevera (Radiographic Cabinet Brevera V1): a breast biopsy specimen cabinet. Tube conditioning, the ACR wax phantom and
// the uniformity evaluation are N/A (the Excel hides the conditioning rows and the Phantom & Uniformity sheet); the gain
// calibration test is added (its input page is in the base suite, where only the Brevera layer uses it).
const brevera = { make: "Hologic", note: "Hologic Brevera: gain calibration replaces tube conditioning, the ACR wax phantom and uniformity", ops: [
  { op: "add", test: { ...test("gainCalibration", "Gain Calibration", "Gain Calibration", fails("gain", "result", 1), { unit: "failed", decimals: 0, max: 0, criteria: "Gain calibration completed without error" }),
    walkthrough: { purpose: "Run the Brevera gain calibration procedure.", steps: ["Run the gain calibration procedure from the system's settings.", "Choose Pass when it completes, Fail if it reports an error."] } } },
] };

const definition = {
  equipment: ["Survey meter (Ludlum 14C, Unfors scatter probe)", "ACR wax phantom (specimen cabinets)", "1/2 in acrylic block, specimen wheel or 11 in x 11 in lead sheet"],
  generalNotes: ["Built from the practice's Radiographic Cabinet V6 (Jan 2026), Cabinet Brevera V1 (Jan 2026) and Baggage Scanner V1 (Aug 2026) templates.",
    "Baggage scanners are selected with the unit's Cabinet use field (Baggage / parcel inspection): tube conditioning, the phantom and the uniformity evaluation are left out of the suite (the Excel's summary has three rows).",
    "No answer column has a default: with nothing entered a test is Incomplete."],
  constants: constants([["limit5", 0.3, "mR/hr", "Practice limit at 5 cm (21 CFR 1020.40 allows 0.5 mR in one hour)"], ["limit10", 0.1, "mR/hr", "Practice limit at 10 cm"]]),
  pages, tests, overrides: [brevera],
};
writeSuite({ dir: here, file: "xray-cabinet.olympus-suite.json", modality: "X-Ray (Cabinet)", name: "Cabinet X-Ray", description: "Annual cabinet x-ray system evaluation",
  changeNote: "From the practice's Cabinet V6, Brevera V1 and Baggage Scanner V1 Excel templates.", definition });
