// Builds the Fluoroscopy suites from the practice's "Fluoroscopic V11 Aug 2026" (room, C-arm, cath lab), "Fluoroscopic Mini C-Arm V6
// Aug 2026" and "Fluoroscopic O-Arm V3 Aug 2026" Excel templates. Run: node build-suites.mjs
// Writes fluoro-room / fluoro-c-arm / fluoro-cath-lab / fluoro-mini-c-arm .olympus-suite.json next to this file. The first three
// share one definition (the V11 template); the Medtronic O-arm is a make layer on the C-Arm suite.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reading, calc, choice, textCol, fixed, constants, popCovPct, minHvl, writeSuite } from "../common/suite-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const worstAbs = (list) => `max(max(${list}), -min(${list}))`;

// ---- Checklists (answers Pass / Fail / N/A; the suite counts the Fails) ----
const GENERAL = [
  "Lead aprons, tower shields, and/or other adequate PPE is available for fluoroscopy users",
  "Field Size visually verified to be ≤ 5 cm x 5 cm at max SID",
  "Minimum Field Size at max SID is ≤ 5 cm x 5 cm",
  "Dead man switch",
  "HLC Separate control",
  "HLC Audible Signal",
  "Maximum exposure rate posting is present and up-to-date",
  "Potential and Current Indicator Present",
  "Exposure rate or Dose rate indicator present",
  "Cumulative fluoroscopy timer is present",
];
const PHYSICAL = [
  ["X-Ray Tube Housing", "Tube housing inspected for damage"], ["X-Ray Tube Housing", "Tube housing intact and adequately secured"],
  ["Cables", "Cables inspected for damage"], ["Cables", "Cables secured and void of fraying or exposed wiring"],
  ["Switches", "All switches functioning correctly"], ["Switches", "No errors noted when powering the system on/off"],
  ["Collimators", "Collimator visually inspected for damage"], ["Collimators", "Collimator controls functioning correctly"],
  ["Collimators", "Field size indicators present"], ["Collimators", "Light-field free of visual artifacts"],
  ["C-Arm Controls & Motions", "C-Arm controls functioning as designed"], ["C-Arm Controls & Motions", "C-Arm motions performed as designed"],
  ["Angle Indicators", "Angle indicators were accurate"],
  ["Table", "Table is free of damage"], ["Table", "Table is capable of supporting patient loads"], ["Table", "Table motion is adequate for the system"],
];
const CATEGORIES = [...new Set(PHYSICAL.map((p) => p[0]))];
const ANSWERS = ["Pass", "Fail", "N/A"];
// A section's Comments box: a one-row table with a text column, printed by the report's "notes" block (page item <page>.<id>.text).
const commentsTable = (id) => ({ id, label: "Comments", rowLabel: "", rows: fixed(["Comments"]), columns: [textCol("text", "Comments")] });
// A per-row verdict printed as text (the numeric column beside it is what the tests read).
const verdict = (id, label, cond) => calc(id, label, `cases("Pass" "if" ${cond}, "Fail" "otherwise")`, "", 0);
// No answer is a default: an untouched checklist is Incomplete, not Pass. Where the Excel defaults items to N/A for a unit type
// (the Table items on a C-arm, the high-level control items on a mini C-arm) the suite does the same.
const NA_ITEMS = { carm: ["Table"], mini: ["HLC"] };
const defaultAnswers = (kind, rows) => {
  const na = NA_ITEMS[kind] ?? [];
  return rows.some((r) => na.some((n) => r.startsWith(n))) ? rows.map((r) => (na.some((n) => r.startsWith(n)) ? "N/A" : null)) : undefined;
};
const checklistPage = (kind) => ({ id: "checklists", name: "Checklists", tables: [
  { id: "general", label: "General fluoroscopic requirements checklist", rowLabel: "Description", rows: fixed(GENERAL),
    columns: [choice("answer", "Pass / Fail", ANSWERS, defaultAnswers(kind, GENERAL))] },
  { id: "physical", label: "Physical and mechanical checklist", rowLabel: "Checklist item", rows: fixed(PHYSICAL.map((p) => p[1])),
    columns: [choice("category", "Category", CATEGORIES, PHYSICAL.map((p) => p[0])),
      choice("answer", "Pass / Fail", ANSWERS, defaultAnswers(kind, PHYSICAL.map((p) => p[0])))] },
  commentsTable("commentsGeneral"), commentsTable("commentsPhysical"),
] });
// The high-level-control items are not asked of a unit without one (the Excel ties them to the HLC row).
const HLC_ITEMS = [5, 6];
const fails = (page, table, n, guard = {}) => Array.from({ length: n }, (_, i) => {
  const term = `cases(1 "if" {data.${page}.${table}.answer.${i + 1}} = "Fail", 0 "otherwise")`;
  return guard[i + 1] ? `cases(${term} "if" ${guard[i + 1]}, 0 "otherwise")` : term;
}).join(" + ");

// Minimum HVL by indicated kVp: 21 CFR 1020.30(m)(1) Table 1, interpolated between its rows (common/suite-kit.mjs).
const hvlReq = minHvl;


// ESE rows as the Excel pre-fills them (V11 Data Entry B40:N47); the report's charts and notification times read rows 1 (Normal),
// 6 (HLC/Boost) and 7 (Cine). The Mini C-Arm template has three rows (Data Entry B25:N27).
const ESE_ROWS = {
  full: { labels: ["Normal", "Normal Mag 1", "Normal Mag 2", "Pulsed (8 PPS)", "Low Dose", "HLC/Boost", "Cine", "Normal Child"],
    mode: ["Normal", "Normal", "Normal", "Pulsed (8 PPS)", "Low Dose", "HLC/Boost", "Cine", "Normal"],
    phantom: ["Adult", "Adult", "Adult", "Adult", "Adult", "Adult", "Adult", "Child"],
    field: ["Normal", "Mag 1", "Mag 2", "Normal", "Normal", "Normal", "Normal", "Normal"] },
  mini: { labels: ['Normal Child 6"', 'Normal Child 4"', '15 FPS Child 6"', "Additional 1", "Additional 2", "Additional 3"],
    mode: ["Normal", "Normal", "15 FPS", null, null, null], phantom: ["Child", "Child", "Child", null, null, null],
    field: ["6''", "4''", "6''", null, null, null] },
};
const withDefaults = (col, defaults) => ({ ...col, defaults });

/** The input pages. kind: "room" | "carm" | "cath" | "mini" (the Mini C-Arm template: µA, readings scaled to the IRP, six kV stations). */
const pages = (kind) => {
  const mini = kind === "mini", carm = kind === "carm";
  const kv = mini ? [50, 55, 60, 65, 70, 75, 80, 85] : [50, 60, 70, 80, 90, 100, 110, 120];
  const cur = mini ? ["µA", "µA"] : ["mA", "mA"];
  const rateUnit = "mGy/min";
  const rows = mini ? ESE_ROWS.mini : ESE_ROWS.full;
  const textDefaults = (id, label, key) => withDefaults(textCol(id, label), rows[key]);
  const modeCols = [textDefaults("mode", "Mode", "mode"), textDefaults("phantom", "Phantom", "phantom"), textDefaults("field", "Field", "field")];
  // 21 CFR 1020.32(k)(6): the displayed rate may deviate from the actual (measured) rate by at most 35 % at actual rates of 6 mGy/min and more.
  // The mini C-arm's Unfors and displayed rates are in mGy/min; the Unfors reading is scaled from 40 cm to the 42.5 cm IRP.
  const err = calc("err", "% Error", mini ? "({disp} - {irp}) / {irp} times 100" : "({disp} - {meas}) / {meas} times 100", "%", 2);
  const judged = calc("judged", "% Error (≥ 6 mGy/min)", 'cases({err} "if" {meas} >= 6, 0 "otherwise")', "%", 2);
  // Printed per row, as the Excel does; a row below 6 mGy/min is not judged.
  const rowVerdict = calc("ok", "Pass / Fail", 'cases("N/A" "if" {meas} < 6, "Pass" "if" abs({err}) <= 35, "Fail" "otherwise")', "", 0);
  const rateColumns = mini
    ? [...modeCols, reading("kvp", "kVp", "kV"), reading("cur", "Tube current", cur[0]),
       reading("raw", "Unfors reading", rateUnit), reading("disp", "Displayed", rateUnit),
       calc("irp", "Unfors (at IRP)", "{raw} times ({const.irpDistance} / {const.probeDistance})^2", rateUnit, 2),
       calc("meas", "Measured (at IRP)", "{irp}", rateUnit, 2), err, judged, rowVerdict]
    : [...modeCols, reading("kvp", "kVp", "kV"), reading("cur", "Tube current", cur[0]),
       reading("meas", "Measured", rateUnit), reading("disp", "Displayed", rateUnit), err, judged, rowVerdict];
  const out = [
    checklistPage(kind),
    { id: "generator", name: "kVp, HVL and Output", tables: [
      { id: "stations", label: "kVp accuracy", rowLabel: "Indicated kVp", rows: fixed(kv.map((v) => `${v} kV`)),
        columns: [reading("set", "Indicated kVp", "kV", kv), reading("cur", "Tube current", cur[1]), reading("meas", "Unfors kVp", "kV"),
          calc("err", "% Error", "({meas} - {set}) / {set} times 100", "%", 2), verdict("ok", "Pass / Fail", "abs({err}) <= 5")] },
      commentsTable("commentsKvp"),
      { id: "output", label: "Tube output", rowLabel: "Indicated kVp", rows: fixed(kv.map((v) => `${v} kV`)),
        columns: [reading("set", "Indicated kVp", "kV", kv), reading("cur", "Tube current", cur[1]), reading("rate", "Output rate", "mR/min"),
          calc("rpm", `(mR/min)/${cur[1]}`, "{rate} / {cur}", mini ? "(mR/min)/µA" : "(mR/min)/mA", mini ? 4 : 2)] },
      { id: "hvl", label: "Half-value layer", rowLabel: "Indicated kVp", rows: fixed(kv.map((v) => `${v} kV`)),
        columns: [reading("set", "Indicated kVp", "kV", kv), reading("hvl", "HVL", "mm Al"),
          calc("req", "Minimum HVL", hvlReq("{set}"), "mm Al", 2), calc("margin", "Margin", "{hvl} - {req}", "mm Al", 2),
          verdict("ok", "Pass / Fail", "{margin} >= 0")] },
      commentsTable("commentsHvl"),
    ] },
    { id: "dose", name: "Entrance Skin Exposure", tables: [
      { id: "setup", label: "Measurement setup", rowLabel: "", rows: fixed(["Setup"]),
        columns: [withDefaults(textCol("protocol", "Site protocol"), [mini ? "None" : "General"]),
          withDefaults(textCol("irp", "IRP"), [mini ? "2.5 cm from II" : "30 cm from II"]),
          withDefaults(textCol("frameRate", "Frame rate"), [mini ? "N/A" : "Continuous"]), textCol("fps", "Pulse rate")] },
      { id: "rates", label: "Dose rate accuracy at the IRP (rows 1 Normal, 6 HLC/Boost and 7 Cine feed the report's charts)", rowLabel: "Row",
        rows: fixed(rows.labels.map((l, i) => `${i + 1} ${l}`)), columns: rateColumns },
      ...(mini ? [] : [commentsTable("comments")]),   // the Mini C-Arm template has no Comments box on its ESE sheet
    ] },
    { id: "maxRate", name: "Maximum Exposure Rate", tables: [
      { id: "rates", label: "Maximum exposure rate", rowLabel: "Mode", rows: fixed(mini ? ["Normal"] : ["Normal", "HLC/Boost"]),
        columns: [reading("disp", "Displayed", "mGy/min"), reading("kvp", "kVp", "kV"), reading("cur", "Tube current", cur[0]), reading("meas", "Measured max rate", "R/min"),
          calc("limit", "Pass criteria", 'cases(10 "if" {row.n} = 1, 20 "otherwise")', "R/min", 0),
          calc("ok", "Pass / Fail", 'cases("Pass" "if" {meas} <= {limit}, "Fail" "otherwise")', "", 0),
          ...(mini ? [calc("measGy", "Measured max rate", "{meas} times 1000 times {const.mrToMgy}", "mGy/min", 2)] : [])] },
      commentsTable("comments"),
    ] },
    { id: "imageQuality", name: "Image Quality", tables: [
      { id: "highContrast", label: "High contrast resolution", rowLabel: "Row", rows: fixed(["1", "2", "3"]),
        columns: [textCol("mode", "Mode"), textCol("field", "Field"), reading("kvp", "kVp", "kV"), reading("cur", "Tube current", cur[0]), reading("mesh", "Observed mesh", "mesh"),
          verdict("ok", "Pass / Fail", "{mesh} >= 24")] },
      { id: "lowContrast", label: "Low contrast resolution", rowLabel: "Row", rows: fixed(["1", "2"]),
        columns: [textCol("mode", "Mode"), textCol("field", "Field"), reading("kvp", "kVp", "kV"), reading("cur", "Tube current", cur[0]),
          reading("contrast", "Contrast", "%"), reading("target", "Smallest visible target", "mm"), verdict("ok", "Pass / Fail", "{target} <= 3.1")] },
      { id: "artifacts", label: "Artifact and qualitative evaluation", rowLabel: "Question",
        rows: fixed(["Artifacts visible in Field-of-View?", "Any warping or bending of test patterns?", "Overall System Image Quality"]),
        columns: [choice("answer", "Answer", ["Yes", "No", "Pass", "Fail"])] },
      commentsTable("comments"),
      { id: "history", label: "Image quality history", rowLabel: "Row", rows: fixed(["1", "2", "3", "4", "5"]),
        columns: [reading("year", "Year"), reading("high", "High contrast (max mesh)", "mesh"), reading("low", "Low contrast (smallest target)", "mm")] },
    ] },
  ];
  // The O-arm's 3D image quality (Fluoroscopic O-Arm V3): only the C-arm suite carries it, and a unit only when it has 3D / cone-beam CT.
  if (carm) out.push(
    { id: "iq3dHigh", name: "Image Quality 3D: High Contrast", test: "hcIq3d", tables: [
      { id: "highContrast", label: "High contrast resolution, 3D", rowLabel: "Mode", rows: fixed(["3D"]),
        columns: [textCol("field", "Field"), reading("kvp", "kVp", "kV"), reading("cur", "Tube current", "mA"), reading("group", "Observed line pair group")] }] },
    { id: "iq3dLow", name: "Image Quality 3D: Low Contrast", test: "lcIq3d", tables: [
      { id: "lowContrast", label: "Low contrast resolution, 3D", rowLabel: "Mode", rows: fixed(["3D"]),
        columns: [textCol("field", "Field"), reading("kvp", "kVp", "kV"), reading("cur", "Tube current", "mA"),
          choice("distinguishable", "All targets distinguishable?", ["Yes", "No"])] }] },
    { id: "iq3dArtifacts", name: "Image Quality 3D: Artifacts", test: "artifact3d", tables: [
      { id: "artifacts", label: "Artifact and qualitative evaluation, 3D", rowLabel: "Question",
        rows: fixed(["Is the image uniform?", "Are there any rings, streaks, ghosts or shading?", "Overall System Image Quality"]),
        columns: [choice("answer", "Answer", ["Yes", "No", "Pass", "Fail"])] },
      commentsTable("comments")] },
    ...radiographicPages());

  return out;
};

// ---- The Medtronic O-arm's radiographic mode (Radiographic O-Arm V1, Mar 2025) ----
// The same measurements as the radiographic suite's generator, output, beam quality, linearity, AEC and ESE tests, on the C-arm suite.
// They live in the base suite behind a brand condition and not in the Medtronic layer: the report template can only name pages and
// sections the unfiltered base suite has (R603), and a layer's pages and tests are invisible to it. The pages cannot be tied to a test
// (a page that names a test can only be read by that test, F221, and these pages are shared by several), so every C-arm unit gets the
// pages (named "Radiographic mode") and only Medtronic units get the tests that read them.
const RAD_WHEN = '{unit.brand} = "Medtronic"';
const RAD = { generator: "Radiographic mode: Generator", output: "Radiographic mode: Output", beam: "Radiographic mode: Beam quality",
  aec: "Radiographic mode: AEC", dose: "Radiographic mode: Patient dose" };
const RAD_KV = [60, 80, 100, 120], RAD_MS = [40, 100, 350, 750];
// A station table: the repeated station (four exposures, row repeatRow) averages m1..m4; the others take one reading.
const rowMean = (repeatRow) => `cases(mean({m1}, {m2}, {m3}, {m4}) "if" ${repeatRow} = {row.n}, {m1} "otherwise")`;
const stationTable = (id, label, rowLabel, setUnit, sets, unit, repeatRow) => ({
  id, label, rowLabel, rows: fixed(sets.map((v) => `${v} ${setUnit}`)),
  columns: [reading("set", "Indicated", setUnit, sets), reading("m1", "1", unit), reading("m2", "2", unit), reading("m3", "3", unit), reading("m4", "4", unit),
    calc("avg", "Mean", rowMean(repeatRow), unit, 2), calc("err", "% Error", "({avg} - {set}) / {set} times 100", "%", 2),
    verdict("ok", "Pass / Fail", "abs({err}) <= 5")],
});
const FIT = "linfit({data.radTechnique.output.kvp}, {data.radTechnique.output.mrPerMas})";
function radiographicPages() {
  const aec = { id: "radAec", name: "Radiographic mode: Table AEC", tables: [
    { id: "setup", label: "Technique", rowLabel: "", rows: fixed(["Setup"]),
      columns: [reading("kvp", "kVp", "kV"), reading("sid", "SID", "in"), textCol("phantom", "Phantom")] },
    { id: "exposures", label: "Exposures", rowLabel: "Exposure No.", rows: fixed(["1", "2", "3"]),
      columns: ["L", "C", "R"].flatMap((s) => { const n = { L: "Left", C: "Center", R: "Right" }[s];
        return [reading(`mr${s}`, `${n} AEC mR`, "mR"), reading(`mas${s}`, `${n} AEC mAs`, "mAs")]; }) },
    { id: "chambers", label: "AEC test: terminating mAs per chamber", rowLabel: "AEC chamber", rows: fixed(["None (4 mAs)", "Left", "Center", "Right"]),
      columns: [reading("mas", "mAs", "mAs"),
        calc("lo", "Minimum", 'cases({const.aecNoneMin} "if" {row.n} = 1, {const.aecChamberMin} "otherwise")', "mAs", 1),
        calc("hi", "Maximum", 'cases({const.aecNoneMax} "if" {row.n} = 1, {const.aecChamberMax} "otherwise")', "mAs", 1),
        calc("out", "Outside the range", 'cases(1 "if" {mas} < {lo}, 1 "if" {mas} > {hi}, 0 "otherwise")', "", 0),
        verdict("ok", "Pass / Fail", "{out} = 0")] },
    commentsTable("comments"),
  ] };
  return [
    { id: "radTechnique", name: "Radiographic mode: kV, Timer and Output", tables: [
      stationTable("kvp", "kVp accuracy and reproducibility", "Indicated kVp", "kV", RAD_KV, "kV", 2),
      stationTable("time", "Timer accuracy and reproducibility", "Indicated time", "ms", RAD_MS, "ms", 3),
      { id: "output", label: "Exposure output", rowLabel: "kVp", rows: fixed(RAD_KV.map((v) => `${v} kV`)),
        columns: [reading("kvp", "kVp", "kV", RAD_KV), reading("mas", "mAs", "mAs", [40, 20, 10, 4]),
          reading("m1", "1", "mR"), reading("m2", "2", "mR"), reading("m3", "3", "mR"), reading("m4", "4", "mR"),
          calc("avg", "Measured Exposure", rowMean(2), "mR", 1), calc("mrPerMas", "mR/mAs", "{avg} / {mas}", "mR/mAs", 2)] },
      { id: "hvl", label: "Half-value layer", rowLabel: "kVp", rows: fixed(RAD_KV.map((v) => `${v} kV`)),
        columns: [reading("kvp", "kVp", "kV", RAD_KV), reading("hvl", "Measured HVL", "mm Al"),
          calc("req", "Pass Criteria", hvlReq("{kvp}"), "mm Al", 2), calc("margin", "Margin", "{hvl} - {req}", "mm Al", 2),
          verdict("ok", "Pass / Fail", "{margin} >= 0")] },
      commentsTable("comments"),
    ] },
    { id: "radLinearity", name: "Radiographic mode: Exposure Linearity", cells: [reading("kvp", "kVp setting", "kV")], tables: [
      { id: "steps", label: "Exposure linearity", rowLabel: "Focal spot", rows: fixed(["Large", "Large", "Large", "Large", "Large", "Small", "Small", "Small", "Small", "Small"]),
        columns: [reading("mas", "mAs", "mAs", [20, 25, 40, 50, 63, 2.5, 5, 10, 20, 25]), reading("mr", "Measured Exposure", "mR"),
          calc("mrPerMas", "mR/mAs", "{mr} / {mas}", "mR/mAs", 2)] }, commentsTable("comments")] },
    aec,
    { id: "radEse", name: "Radiographic mode: Entrance Skin Exposure", tables: [{ id: "exams", label: "Site protocols", rowLabel: "Exam",
      rows: fixed(["Lumbar Spine (A/P)", "Chest (P/A)", "Abdomen (A/P)"]),
      columns: [reading("kvp", "kVp", "kV"), reading("mas", "mAs", "mAs"), reading("sid", "SID", "in"),
        calc("sdd", "SDD", "{sid} - {const.patientThickness}", "in", 0),
        calc("ad", "AD", 'cases({const.adLumbar} "if" {row.n} = 1, {const.adChest} "if" {row.n} = 2, {const.adAbdomen} "otherwise")', "mGy", 2),
        calc("drl", "DRL", 'cases({const.drlLumbar} "if" {row.n} = 1, {const.drlChest} "if" {row.n} = 2, {const.drlAbdomen} "otherwise")', "mGy", 2),
        calc("esd", "Site ESD", `(${FIT}_1 times {kvp} + ${FIT}_2) times {mas} / ({sdd} / {const.eseDistance})^2 times {const.mrToMgy}`, "mGy", 2),
        calc("ratio", "% of DRL", "{esd} / {drl} times 100", "%", 0), verdict("ok", "Pass / Fail", "{ratio} <= 100")] },
      commentsTable("comments")] },
  ];
}

// ---- Tests ----
const test = (id, name, section, formula, o = {}) => {
  const t = { id, name, section, inputs: [] };
  if (o.kind) t.kind = o.kind;
  if (formula) t.formula = formula;
  if (o.unit) t.resultUnit = o.unit;
  t.decimals = o.decimals ?? 2;
  const limits = {};
  if (o.min != null) limits.min = String(o.min);
  if (o.max != null) limits.max = String(o.max);
  if (Object.keys(limits).length) t.limits = limits;
  for (const k of ["applies", "when", "criteria", "reference"]) if (o[k]) t[k] = o[k];
  return t;
};
const AAPM = "AAPM Report 272; state regulations";
const S = "{data.generator.stations", O = "{data.generator.output", R = "{data.dose.rates", IQ = "{data.imageQuality";

const tests = (kind) => {
  const mini = kind === "mini", carm = kind === "carm";
  // The HLC items of the general checklist are not asked of a unit without a high-level control (HLC items 5 and 6).
  const guard = mini ? {} : Object.fromEntries(HLC_ITEMS.map((i) => [i, "{unit.hlc}"]));
  const list = [
    test("generalChecklist", "General Fluoroscopy Checklist", "Checklists", fails("checklists", "general", GENERAL.length, guard),
      { unit: "failed items", decimals: 0, max: 0, criteria: "No item marked Fail (N/A allowed)", reference: "21 CFR 1020.32; state regulations" }),
    test("physicalChecklist", "Physical and Mechanical Checklist", "Checklists", fails("checklists", "physical", PHYSICAL.length),
      { unit: "failed items", decimals: 0, max: 0, criteria: "No item marked Fail (N/A allowed)" }),
    test("kvpAccuracy", "kVp Accuracy", "Generator", worstAbs(`${S}.err}`), { unit: "%", max: 5, criteria: "Error ≤ 5% at every station", reference: AAPM }),
    test("hvl", "Half-Value Layer (HVL)", "Beam quality", "min({data.generator.hvl.margin})",
      { unit: "mm Al", min: 0, criteria: "HVL ≥ the minimum at each kVp (interpolated between the table's rows)", reference: "21 CFR 1020.30(m)(1)" }),
    test("kvpVsOutput", mini ? "kVp vs. (mR/min)/µA" : "kVp vs. (mR/min)/mA", "Generator", `linfit(${O}.set}, ${O}.rpm})_1`,
      { kind: "informational", unit: mini ? "(mR/min)/µA per kV" : "(mR/min)/mA per kV", decimals: 4, criteria: "Informational: slope of the output rate per tube current against kVp" }),
    test("doseRates", "Measured Dose Rates", "Dose rate", mini ? `${R}.irp.1}` : `${R}.meas.1}`,
      { kind: "informational", unit: "mGy/min", criteria: "Informational: the measured rate in the Normal mode at the IRP (prints the dose-rate tables, charts and notification times even on a unit with no rate display)" }),
    test("ese", "Entrance Skin Exposure", "Dose rate", worstAbs(`${R}.judged}`),
      { unit: "%", max: 35, applies: "{unit.rateDisplay}", criteria: "Displayed rate within 35 % of the measured rate in every mode, at measured rates of 6 mGy/min and above", reference: "21 CFR 1020.32(k)(6); AAPM Report 272" }),
    test("maxRate", "Maximum Exposure Rate", "Maximum exposure rate", "{data.maxRate.rates.meas.1}",
      { unit: "R/min", decimals: 3, max: 10, criteria: "Max rate ≤ 10 R/min", reference: "21 CFR 1020.32(d)(2)(ii)" }),
  ];
  if (!mini) list.push(test("maxRateHlc", "Maximum Exposure Rate (Boost/HLC)", "Maximum exposure rate", "{data.maxRate.rates.meas.2}",
    { unit: "R/min", decimals: 3, max: 20, applies: "{unit.hlc}", criteria: "Max rate with the high-level control ≤ 20 R/min", reference: "21 CFR 1020.32(d)(2)(iii)" }));
  list.push(
    test("hcIq", "High Contrast Image Quality", "Image quality", `min(${IQ}.highContrast.mesh})`, { unit: "mesh", decimals: 0, min: 24, criteria: "Observed mesh ≥ 24 in every mode" }),
    test("lcIq", "Low Contrast Image Quality", "Image quality", `max(${IQ}.lowContrast.target})`, { unit: "mm", decimals: 1, max: 3.1, criteria: "Smallest visible target ≤ 3.1 mm in every mode" }));
  if (carm) list.push(
    test("hcIq3d", "High Contrast Image Quality - 3D", "Image quality 3D", "{data.iq3dHigh.highContrast.group.1}",
      { unit: "line pair group", decimals: 0, min: 10, when: "{unit.cbct}", criteria: "Observed line pair group ≥ 10" }),
    test("lcIq3d", "Low Contrast Image Quality - 3D", "Image quality 3D", 'cases(1 "if" {data.iq3dLow.lowContrast.distinguishable.1} = "Yes", 0 "otherwise")',
      { unit: "", decimals: 0, min: 1, when: "{unit.cbct}", criteria: "All targets (acrylic, air, bone, poly) distinguishable from background" }),
    test("artifact3d", "Artifact Evaluation - 3D", "Image quality 3D", 'cases(1 "if" {data.iq3dArtifacts.artifacts.answer.3} = "Pass", 0 "otherwise")',
      { unit: "", decimals: 0, min: 1, when: "{unit.cbct}", criteria: "Overall 3D image quality is Pass" }),
    ...radiographicTests());
  return list;
};

function radiographicTests() {
  const K = "{data.radTechnique.kvp", T = "{data.radTechnique.time", RO = "{data.radTechnique.output";
  const at = (base, row) => [1, 2, 3, 4].map((j) => `${base}.m${j}.${row}}`);
  const fit = `linfit(${RO}.kvp}, ${RO}.mrPerMas})`;
  const lin = (a) => `max(max(${a}) / mean(${a}) - 1, 1 - min(${a}) / mean(${a})) times 100`;
  const means = ["L", "C", "R"].map((s) => `mean({data.radAec.exposures.mr${s}})`).join(", ");
  const o = (extra) => ({ when: RAD_WHEN, ...extra });
  const p = "Radiographic: ";
  return [
    test("radKvpRepro", p + "kVp Reproducibility", RAD.generator, popCovPct(...at(K, 2)), o({ unit: "%", max: 5, criteria: "COV ≤ 5 % at 80 kVp", reference: AAPM })),
    test("radKvpAccuracy", p + "kVp Accuracy", RAD.generator, worstAbs(`${K}.err}`), o({ unit: "%", max: 5, criteria: "Error ≤ 5 % at every station", reference: AAPM })),
    test("radTimerRepro", p + "Timer Reproducibility", RAD.generator, popCovPct(...at(T, 3)), o({ unit: "%", max: 5, criteria: "COV ≤ 5 % at 350 ms", reference: AAPM })),
    test("radTimerAccuracy", p + "Timer Accuracy", RAD.generator, worstAbs(`${T}.err}`), o({ unit: "%", max: 5, criteria: "Error ≤ 5 % at every station", reference: AAPM })),
    test("radKvpVsOutput", p + "kVp vs. mR/mAs", RAD.output, `${fit}_1`, o({ kind: "informational", unit: "mR/mAs per kV", decimals: 4, criteria: "Informational: slope of mR/mAs against kVp" })),
    test("radHvl", p + "Half-Value Layer (HVL)", RAD.beam, "min({data.radTechnique.hvl.margin})",
      o({ unit: "mm Al", min: 0, criteria: "HVL ≥ the minimum at each kVp", reference: "21 CFR 1020.30(m)(1)" })),
    test("radLinearity", p + "Exposure Linearity", RAD.output, lin("{data.radLinearity.steps.mrPerMas}"),
      o({ unit: "%", max: 10, criteria: "Every mR/mAs within ± 10 % of the average", reference: "21 CFR 1020.31(c)" })),
    test("radExposureRepro", p + "Exposure Reproducibility", RAD.output, popCovPct(...at(RO, 2)), o({ unit: "%", max: 5, criteria: "COV ≤ 5 %", reference: "21 CFR 1020.31(b)" })),
    test("radAecBalance", p + "Table AEC Balance", RAD.aec, `(max(${means}) - min(${means})) / mean(${means}) times 100`,
      o({ unit: "%", max: 10, criteria: "(Max − Min) ≤ 0.1 × Mean" })),
    test("radAecRepro", p + "Table AEC Reproducibility", RAD.aec, `max(${["L", "C", "R"].map((s) => popCovPct(`{data.radAec.exposures.mr${s}}`)).join(", ")})`,
      o({ unit: "%", max: 5, criteria: "COV ≤ 5 % per chamber" })),
    test("radAecTest", p + "AEC Chamber Test", RAD.aec, "max({data.radAec.chambers.out})",
      o({ unit: "", decimals: 0, max: 0, criteria: "The terminating mAs of each chamber within its limits: 3.6 to 4.4 mAs with no chamber (4 mAs setting), 0 to 1 mAs with a single chamber (result 1 when one is outside)" })),
    test("radEse", p + "Entrance Skin Exposure", RAD.dose, "max({data.radEse.exams.ratio})",
      o({ unit: "% of DRL", decimals: 0, max: 100, criteria: "Site ESD (from the measured mR/mAs fit and the inverse square law) ≤ DRL for each exam", reference: "NCRP 172; ICRP 135" })),
  ];
}

const walk = (kind) => {
  const mini = kind === "mini";
  const cur = mini ? "µA" : "mA";
  const X2 = "Place the Unfors X2 R/F sensor in the beam on the table or at the image receptor, centred, with the field collimated just past the sensor.";
  const RX2 = "Place the X2 R/F sensor on the table at 40 in SID, centred, field collimated just past the sensor.";
  return {
    generalChecklist: ["Confirm the regulatory fluoroscopic features and safety equipment are present and working.", ["Walk through each item with the user.", "Choose Pass, Fail or N/A for each item; none is answered for you.", "The high-level-control items are only asked when the unit has an HLC.", "Any Fail fails the test."]],
    physicalChecklist: ["Inspect the unit's housings, cables, switches, collimator, motions, angle indicators and table.", ["Check each item by eye and by operating the control.", "Choose Pass, Fail or N/A for each item (the Table items are N/A by default on a C-arm).", "Any Fail fails the test."]],
    kvpAccuracy: ["Compare the measured kVp with the indicated kVp across the clinical range.", [X2, "Use a manual technique or lock the kVp (deselect ABC) at each station.", `Enter the indicated kVp, the Unfors kVp, the output rate (mR/min) and the tube current (${cur}) of each exposure.`, "The worst absolute error is the result."]],
    hvl: ["Check the beam quality against the 21 CFR 1020.30(m)(1) minimum for each kVp.", ["Use the same stations as the kVp test.", "Enter the HVL the X2 reports for each exposure.", "The minimum HVL for each indicated kVp is calculated by interpolating the CFR table; the smallest margin is the result."]],
    kvpVsOutput: ["Record how the output per tube current changes with kVp.", ["The output rate and tube current come from the kVp stations.", "The slope is informational."]],
    doseRates: ["Record the measured dose rate in each mode at the interventional reference point.", ["Fill the Entrance Skin Exposure page: rows 1 (Normal), 6 (HLC/Boost) and 7 (Cine) feed the report's charts and notification times.", "The Normal rate is the informational result; the report prints the tables even on a unit that shows no dose rate."]],
    ese: ["Check that the displayed dose rate agrees with the measured rate at the interventional reference point.", ["Place the phantom (7 in x 7 in Al blocks, adult 4.5 cm, child 2.25 cm) and the sensor at the IRP.", "For each mode and field enter the kVp, tube current, the measured rate and the rate the system displays.", "Leave rows empty for modes the unit does not have (the Cine row, for example).", "Only rows measured at 6 mGy/min or more are judged (21 CFR 1020.32(k)(6)); on a mini C-arm the Unfors reading is made at 40 cm and scaled to the 42.5 cm IRP."]],
    maxRate: ["Measure the maximum exposure rate with the Pb sheet over the receptor.", ["Cover the receptor with the 10 in x 12 in (1.58 mm) Pb sheet so the unit runs at its maximum technique.", "Enter the displayed rate (mGy/min), kVp, tube current and the maximum measured rate in R/min (a mini C-arm also prints it in mGy/min)."]],
    maxRateHlc: ["Measure the maximum exposure rate with the high-level control (boost) active.", ["Repeat the maximum rate measurement with the high-level control held.", "Enter the displayed rate, kVp, tube current and the maximum measured rate in R/min."]],
    hcIq: ["Image the resolution mesh and record the finest mesh seen in each field.", ["Image the mesh in the Normal mode at each field size.", "Enter the technique and the maximum observed mesh (wires per inch)."]],
    lcIq: ["Image the low-contrast object and record the smallest target seen.", ["Image the low-contrast test object at the listed contrast.", "Enter the technique and the smallest visible target in mm."]],
    hcIq3d: ["Scan the Gammex 464 at isocenter and record the line pair group.", ["Place the Gammex 464 at isocenter and acquire a standard 3D scan.", "Enter the technique and the highest line pair group resolved."]],
    lcIq3d: ["Check the low-contrast targets in the 3D scan.", ["In the same scan check whether the acrylic, air, bone and poly targets are distinguishable from the background.", "Answer Yes or No."]],
    artifact3d: ["Review the 3D scan for artifacts.", ["Answer whether the image is uniform and whether rings, streaks, ghosts or shading are visible.", "Mark the overall 3D image quality Pass or Fail."]],
    radKvpRepro: ["Measure the 80 kV station in radiographic mode: four exposures at 80 kV, 20 mAs.", [RX2, "Make four exposures at 80 kV and enter each measured kV in row 80 kV, columns 1 to 4.", "The COV of the four readings is the result."]],
    radKvpAccuracy: ["Check the measured kV against the indicated kV at 60, 80, 100 and 120 kV in radiographic mode.", [RX2, "Expose once at 60, 100 and 120 kV (40, 10 and 4 mAs); 80 kV uses the four reproducibility exposures.", "Enter the indicated kV if it differs from the default."]],
    radTimerRepro: ["Measure the exposure time of the four 350 ms exposures.", ["Read the exposure time of each exposure from the X2.", "Enter them in row 350 ms, columns 1 to 4."]],
    radTimerAccuracy: ["Check measured against set exposure time at 40, 100, 350 and 750 ms.", ["Use the stations' exposures; enter each measured time beside its indicated time."]],
    radKvpVsOutput: ["Record the output (mR/mAs) at each kV station; the slope is used for the ESE estimate.", ["Enter the exposure of each station in Exposure output (the 80 kV row takes the four reproducibility exposures).", "Check the mAs column matches the technique used."]],
    radHvl: ["Check the radiographic beam quality with the X2's HVL reading at each station.", ["Read the HVL from the X2 for each station exposure.", "Enter it in the Half-value layer table; the minimum per row is shown in Pass Criteria."]],
    radLinearity: ["Check mR/mAs stays constant across mAs at a fixed kV, on each focal spot.", ["Set 80 kV and step the mAs as listed (large focal spot, then small focal spot).", "Enter the measured exposure for each step; leave the small focal spot rows empty when the unit has none."]],
    radExposureRepro: ["Check the four 80 kV exposures for output reproducibility.", ["Enter the four measured exposures in row 80 kV of Exposure output."]],
    radAecBalance: ["Check the table AEC chambers terminate at the same exposure.", ["Place the Cu phantom on the table, 42 in SID, sensor on top of the bucky.", "Make three exposures with each chamber (left, centre, right) and enter mR and mAs."]],
    radAecRepro: ["Check each table chamber repeats.", ["Use the three exposures per chamber from the balance test."]],
    radAecTest: ["Check the terminating mAs of each AEC chamber at 100 kV.", ["Make one exposure with no phantom and each chamber selected alone.", "Enter the mAs reached; the limits for each chamber are shown beside it."]],
    radEse: ["Estimate the entrance skin exposure for the site's lumbar spine, chest and abdomen protocols in radiographic mode.", ["Enter the site's kVp, mAs and SID for each exam from its protocol book.", "The ESE uses the measured mR/mAs fit and inverse square to the skin; it is compared with NCRP 172 AD and ICRP 135 DRL."]],
  };
};

const miniConstants = constants([["irpDistance", 42.5, "cm", "Distance to the IRP used by the template"], ["probeDistance", 40, "cm", "Distance the Unfors reading is made at"],
  ["mrToMgy", 0.0087, "mGy/mR", "Exposure to air kerma"]]);
const radConstants = constants([
  ["aecNoneMin", 3.6, "mAs", "AEC test, no chamber (4 mAs): minimum"], ["aecNoneMax", 4.4, "mAs", "AEC test, no chamber (4 mAs): maximum"],
  ["aecChamberMin", 0, "mAs", "AEC test, single chamber: minimum"], ["aecChamberMax", 1, "mAs", "AEC test, single chamber: maximum"],
  ["patientThickness", 12, "in", "Patient thickness for SDD"], ["eseDistance", 28, "in", "Output measurement distance"], ["mrToMgy", 0.0087, "mGy/mR", "Exposure to air kerma"],
  ["adLumbar", 2.8, "mGy", "NCRP 172 AD, lumbar spine A/P"], ["adChest", 0.11, "mGy", "NCRP 172 AD, chest P/A"], ["adAbdomen", 2.4, "mGy", "NCRP 172 AD, abdomen A/P"],
  ["drlLumbar", 4.2, "mGy", "ICRP 135 DRL, lumbar spine A/P"], ["drlChest", 0.15, "mGy", "ICRP 135 DRL, chest P/A"], ["drlAbdomen", 3.4, "mGy", "ICRP 135 DRL, abdomen A/P"]]);

const build = (kind) => {
  const ts = tests(kind); const w = walk(kind);
  for (const t of ts) { const [purpose, steps] = w[t.id]; t.walkthrough = { purpose, steps }; }
  return { pages: pages(kind), tests: ts };
};

const equipment = (mini) => ["Unfors RaySafe X2 with R/F sensor", "7 in x 7 in Al blocks (patient phantom)", "10 in x 12 in Pb sheet, 1.58 mm", mini ? "Mesh and low-contrast test objects (Mini C-Arm)" : "Resolution mesh and low-contrast test objects"];

// The Medtronic O-arm (Fluoroscopic O-Arm V3 and Radiographic O-Arm V1): the C-arm tests plus the 2D artifact evaluation on its summary
// and the Gammex 464 criteria for the 3D tests. The 3D and radiographic-mode tests themselves are in the base suite (see radiographicPages).
const oArm = { make: "Medtronic", note: "O-arm: the 2D artifact evaluation on the summary, and the Gammex 464 3D image quality (the radiographic-mode tests are in the base suite, shown for Medtronic units)", ops: [
  { op: "add", after: "lcIq", test: { ...test("artifactEval", "Artifact Evaluation", "Image quality", 'cases(1 "if" {data.imageQuality.artifacts.answer.3} = "Pass", 0 "otherwise")',
      { unit: "", decimals: 0, min: 1, criteria: "Overall system image quality is Pass" }),
    walkthrough: { purpose: "Record the overall image quality after the 2D image tests.", steps: ["Answer the three artifact questions on the Image Quality page.", "Mark the overall system image quality Pass or Fail."] } } },
  { op: "patch", id: "hcIq3d", set: { criteria: "Gammex 464 line pair group ≥ 10 at isocenter", walkthrough: { purpose: "Scan the Gammex 464 at isocenter and record the line pair group.",
    steps: ["Place the Gammex 464 at isocenter (patient spacer horizontal for 3D).", "Acquire the standard adult 3D scan.", "Enter the technique and the highest line pair group resolved."] } } },
] };

const write = (file, modality, kind, overrides = []) => {
  const mini = kind === "mini";
  const { pages: p, tests: t } = build(kind);
  writeSuite({ dir: here, file, modality, name: mini ? "Fluoroscopic (Mini C-Arm)" : "Fluoroscopic", description: mini ? "Annual fluoroscopic performance evaluation (mini C-arm)" : "Annual fluoroscopic performance evaluation",
    changeNote: mini ? "From the practice's Fluoroscopic Mini C-Arm template V6 (Aug 2026)." : "From the practice's Fluoroscopic template V11 (Aug 2026).",
    definition: { equipment: equipment(mini),
      generalNotes: [mini ? "Built from the practice's Fluoroscopic Mini C-Arm template V6 (Aug 2026)."
        : kind === "carm" ? "Built from the practice's Fluoroscopic template V11 (Aug 2026), the O-Arm template V3 (Aug 2026) and, for Medtronic O-arms, the Radiographic O-Arm template V1 (Mar 2025)."
        : "Built from the practice's Fluoroscopic template V11 (Aug 2026)."],
      constants: mini ? miniConstants : kind === "carm" ? radConstants : [], pages: p, tests: t, overrides } });
};
write("fluoro-room.olympus-suite.json", "Fluoroscopy (Room)", "room");
write("fluoro-c-arm.olympus-suite.json", "Fluoroscopy (C-Arm)", "carm", [oArm]);
write("fluoro-cath-lab.olympus-suite.json", "Fluoroscopy (Cath Lab)", "cath");
write("fluoro-mini-c-arm.olympus-suite.json", "Fluoroscopy (Mini C-Arm)", "mini");
