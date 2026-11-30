// Builds the Dental (Intraoral) suite from the practice's dental Excel templates: Dental Dexcowin V2 (Jun 2026), Dental KaVo V1
// (Aug 2026) and Dental MidmarkProgeny V1 (Aug 2026). Run: node build-suites.mjs
// Writes dental-intraoral.olympus-suite.json next to this file. The panoramic and CBCT suites have their own forms and builders
// (build-panoramic.mjs, build-cbct.mjs); the three templates here are all intraoral forms. Vendor differences are make layers.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reading, calc, choice, textCol, fixed, popCovPct, popSd, writeSuite } from "../common/suite-kit.mjs";
import { hvlMinimum, HVL_TEXT } from "./hvl.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const worstAbs = (list) => `max(max(${list}), -min(${list}))`;

// ---- Limits. The kVp accuracy limit is one number per template: the newest templates (KaVo V1, MidmarkProgeny V1, Aug 2026) print
// "Error ≤ 10% & COV ≤ 5%" (their formula still tests 5 %); the Dexcowin V2 template (Jun 2026) prints "Error & COV ≤ 5%". The suite
// follows each template's printed limit: the base (KaVo) is 10 %, the Dexcowin layer patches it to 5 %. To change a limit, change it here.
const KVP_ERROR = 10, KVP_ERROR_DEXCOWIN = 5, KVP_COV = 5, TIMER_ERROR = 10, TIMER_COV = 5;

// The repeated station (four exposures) averages m1..m4; the other stations take one reading.
const rowMean = (repeatRow) => `cases(mean({m1}, {m2}, {m3}, {m4}) "if" ${repeatRow} = {row.n}, {m1} "otherwise")`;

// Station defaults of the KaVo template (the base); the Dexcowin and Progeny/Midmark layers patch them.
//   kv: the four kV settings; ms: the four exposure times, longest first (the Data Entry order). The timer table lists them
//   shortest first, as the Excel prints them, so its repeated station is row 3.
const KAVO = { kv: [60, 60, 60, 60], ms: [1000, 500, 250, 100], mas: [0.125, 0.25, 0.625, 1.25, 2.5] };
const DEX = { kv: [70, 70, 70, 70], ms: [1000, 500, 100, 50], mas: [0.085, 0.17, 0.425, 0.85, 1.7] };
const MID = { kv: [60, 65, 70, 70], ms: [2000, 1000, 500, 250], mas: [2.5, 5, 10, 12, 14] };
const SMALL_MAS = [25, 20, 10, 5, 2.5];
const timerOrder = (ms) => [...ms].reverse();

// A section's Comments box: a one-row table with a text column, printed by the report's "notes" block (page item <page>.<id>.text).
const commentsTable = (id) => ({ id, label: "Comments", rowLabel: "", rows: fixed(["Comments"]), columns: [textCol("text", "Comments")] });
// The Excel's per-row Pass / Fail column, printed as text (the numeric columns beside it are what the tests read).
const verdict = (cond, id = "ok", label = "Pass / Fail") => calc(id, label, `cases("Pass" "if" ${cond}, "Fail" "otherwise")`, "", 0);

const stationTable = (id, label, rowLabel, setUnit, sets, unit, repeatRow, labels, limit) => ({
  id, label, rowLabel, rows: fixed(labels ?? sets.map((v) => `${v} ${setUnit}`)),
  columns: [reading("set", "Indicated", setUnit, sets),
    reading("m1", "1", unit), reading("m2", "2", unit), reading("m3", "3", unit), reading("m4", "4", unit),
    calc("avg", "Mean", rowMean(repeatRow), unit, 2),
    calc("err", "% Error", "({avg} - {set}) / {set} times 100", "%", 2), verdict(`abs({err}) <= ${limit}`)],
});

// The dental (intraoral) column of 21 CFR 1020.30(m)(1) Table 1 (see hvl.mjs), interpolated.
const hvlReq = (kv) => hvlMinimum(kv, "dentalIntraoral");

const REPRO = "{data.technique.repro.mr}";
const pages = [
  { id: "technique", name: "kV, Timer and Exposure Reproducibility",
    cells: [reading("mas", "Exposure reproducibility mAs", "mAs"), reading("rkvp", "Exposure reproducibility kVp", "kV"), reading("rms", "Exposure reproducibility time", "ms"),
      calc("ravg", "Average", `mean(${REPRO})`, "mR", 2), calc("rsd", "SD", popSd(REPRO), "mR", 2), calc("rcov", "COV", popCovPct(REPRO), "%", 2),
      calc("kcov", "COV at the repeated station", popCovPct(...[1, 2, 3, 4].map((j) => `{data.technique.kvp.m${j}.2}`)), "%", 2),
      calc("tcov", "COV at the repeated station", popCovPct(...[1, 2, 3, 4].map((j) => `{data.technique.time.m${j}.3}`)), "%", 2)],
    tables: [
    stationTable("kvp", "kVp accuracy and reproducibility", "Station", "kV", KAVO.kv, "kV", 2, ["Station 1", "Station 2", "Station 3", "Station 4"], KVP_ERROR),
    stationTable("time", "Timer accuracy and reproducibility", "Indicated time", "ms", timerOrder(KAVO.ms), "ms", 3, undefined, TIMER_ERROR),
    { id: "hvl", label: "Half-value layer", rowLabel: "Station", rows: fixed([1, 2, 3, 4].map((i) => `Station ${i}`)),
      columns: [reading("kvp", "kVp", "kV", KAVO.kv), reading("hvl", "Measured HVL", "mm Al"),
        calc("req", "Pass Criteria", hvlReq("{kvp}"), "mm Al", 2), calc("margin", "Margin", "{hvl} - {req}", "mm Al", 2), verdict("{margin} >= 0")] },
    { id: "repro", label: "Exposure reproducibility", rowLabel: "Exposure No.", rows: fixed(["1", "2", "3", "4"]),
      columns: [reading("mr", "Measured Exposure", "mR")] },
    { id: "variability", label: "Exposure variability", rowLabel: "Check", rows: fixed(["Exposures consistent across the techniques used"]),
      columns: [choice("answer", "Pass / Fail", ["Pass", "Fail", "N/A"])] },
    commentsTable("commentsKvp"), commentsTable("commentsTime"), commentsTable("commentsHvl"), commentsTable("commentsRepro"),
  ] },
  { id: "linearity", name: "Exposure Linearity",
    cells: [reading("kvp", "kVp setting", "kV"),
      calc("n", "No. of mAs stations", "count({data.linearity.steps.mrPerMas})", "", 0), calc("avg", "Average mR/mAs", "mean({data.linearity.steps.mrPerMas})", "mR/mAs", 2),
      calc("lo", "Lowest mR/mAs", "min({data.linearity.steps.mrPerMas})", "mR/mAs", 2), calc("hi", "Highest mR/mAs", "max({data.linearity.steps.mrPerMas})", "mR/mAs", 2),
      calc("allowLo", "Allowable minimum", "0.9 times mean({data.linearity.steps.mrPerMas})", "mR/mAs", 2), calc("allowHi", "Allowable maximum", "1.1 times mean({data.linearity.steps.mrPerMas})", "mR/mAs", 2)],
    tables: [
    { id: "steps", label: "Exposure linearity", rowLabel: "Focal spot", rows: fixed(["Large", "Large", "Large", "Large", "Large", "Small", "Small", "Small", "Small", "Small"]),
      columns: [reading("mas", "mAs", "mAs", [...KAVO.mas, ...SMALL_MAS]), reading("mr", "Measured Exposure", "mR"), calc("mrPerMas", "mR/mAs", "{mr} / {mas}", "mR/mAs", 2)] },
    commentsTable("comments"),
  ] },
];

const K = "{data.technique.kvp", T = "{data.technique.time", R = "{data.technique.repro";
const at = (base, row) => [1, 2, 3, 4].map((j) => `${base}.m${j}.${row}}`);
const lin = (a) => `max(max(${a}) / mean(${a}) - 1, 1 - min(${a}) / mean(${a})) times 100`;

const test = (id, name, section, formula, o = {}) => {
  const t = { id, name, section, inputs: [] };
  if (o.formula !== undefined) t.formula = o.formula; else if (formula) t.formula = formula;
  if (o.unit) t.resultUnit = o.unit;
  t.decimals = o.decimals ?? 2;
  const limits = {};
  if (o.min != null) limits.min = String(o.min);
  if (o.max != null) limits.max = String(o.max);
  if (Object.keys(limits).length) t.limits = limits;
  for (const k of ["applies", "criteria", "reference"]) if (o[k]) t[k] = o[k];
  return t;
};
// Dental references: AAPM Report 175 (Acceptance Testing and Quality Control of Dental Imaging Equipment) and NCRP Report 177.
const DENTAL = "AAPM Report 175; NCRP Report 177; state regulations";
const kvpAccuracyCriteria = (e) => `Error ≤ ${e} % at every station (the template's printed criterion)`;
const tests = [
  test("kvpRepro", "kVp Reproducibility", "Generator", popCovPct(...at(K, 2)), { unit: "%", max: KVP_COV, criteria: `COV ≤ ${KVP_COV} % over the four exposures`, reference: "21 CFR 1020.31(b); " + DENTAL }),
  test("kvpAccuracy", "kVp Accuracy", "Generator", worstAbs(`${K}.err}`), { unit: "%", max: KVP_ERROR, criteria: kvpAccuracyCriteria(KVP_ERROR), reference: DENTAL }),
  test("timerRepro", "Timer Reproducibility", "Generator", popCovPct(...at(T, 3)), { unit: "%", max: TIMER_COV, criteria: `COV ≤ ${TIMER_COV} %`, reference: DENTAL }),
  test("timerAccuracy", "Timer Accuracy", "Generator", worstAbs(`${T}.err}`), { unit: "%", max: TIMER_ERROR, applies: "{unit.selectableTimer}", criteria: `Error ≤ ${TIMER_ERROR} % at every station`, reference: DENTAL }),
  test("hvl", "Half-Value Layer (HVL)", "Beam quality", "min({data.technique.hvl.margin})", { unit: "mm Al", min: 0, criteria: `HVL ≥ the 21 CFR 1020.30(m)(1) minimum for the kVp, dental (intraoral) column: ${HVL_TEXT.dentalIntraoral}`, reference: "21 CFR 1020.30(m)(1) Table 1" }),
  test("linearity", "Exposure Linearity (mR/mAs) at Fixed kVp", "Output", lin("{data.linearity.steps.mrPerMas}"),
    { unit: "%", max: 10, applies: "{unit.selectableMas}", criteria: "Every mR/mAs within ± 10 % of the average", reference: "21 CFR 1020.31(c); " + DENTAL }),
  test("exposureVariability", "Exposure Variability", "Output", 'cases(1 "if" {data.technique.variability.answer.1} = "Fail", 0 "otherwise")', { unit: "failed", decimals: 0, max: 0, criteria: "Visual check of exposure consistency" }),
  test("exposureRepro", "Exposure Reproducibility", "Output", popCovPct(`${R}.mr}`), { unit: "%", max: 5, criteria: "COV ≤ 5 %", reference: "21 CFR 1020.31(b); " + DENTAL }),
];

// Walkthroughs: the practice's measurement routine from the templates' X2 technique sheet.
const X2 = "Place the X2 R/F sensor in the beam at the cone's distance, centred.";
const walkthroughs = {
  kvpRepro: ["Measure the kV of four exposures at the second station.", [X2, "Make four exposures at the second station's kV and time and enter each measured kV in row Station 2, columns 1 to 4.", "The COV of the four readings is the result."]],
  kvpAccuracy: ["Check the measured kV against the indicated kV at each station.", [X2, "Expose once at the other stations and enter the measured kV in column 1.", "Change the indicated kV when a station's kV differs from the default."]],
  timerRepro: ["Measure the exposure time of the four second-station exposures.", ["Read the exposure time of each exposure from the X2.", "Enter them in row 3 (the second station's time), columns 1 to 4. The table lists the times shortest first, as the Excel prints them."]],
  timerAccuracy: ["Check measured against set exposure time at each station (only when the exposure time can be set).", ["Enter the measured time of each station beside its indicated time.", "On a unit with no selectable exposure time this test shows Not applicable."]],
  hvl: ["Check the beam quality with the X2's HVL reading at each station.", ["Read the HVL from the X2 for each station exposure.", "Enter it in the Half-value layer table; the minimum for the kVp is shown in Pass Criteria."]],
  linearity: ["Check mR/mAs stays constant across mAs at a fixed kV.", ["Set one kV and step the mAs (by exposure time on a fixed-mA unit) as listed.", "Enter the measured exposure for each step; leave the small focal spot rows empty when the unit has one focal spot."]],
  exposureVariability: ["Confirm exposures are consistent across the techniques used.", ["Review the station readings for any unexpected jumps or dropped exposures.", "Choose Pass or Fail in the Exposure variability table; there is no default answer."]],
  exposureRepro: ["Check the four second-station exposures for output reproducibility.", ["Enter the four measured exposures in the Exposure reproducibility table, with the mAs, kVp and time used."]],
};
for (const t of tests) { const [purpose, steps] = walkthroughs[t.id]; t.walkthrough = { purpose, steps }; }

// ---- Vendor layers: the station defaults each template ships with (kV and time per station, linearity mAs steps) ----
const patchDefaults = (d, kvpOkFormula) => ({ op: "patchPage", id: "technique", set: { tables: {
  kvp: { columns: { set: { defaults: d.kv }, ...(kvpOkFormula && { ok: { formula: kvpOkFormula } }) } },
  time: { columns: { set: { defaults: timerOrder(d.ms) } }, rows: { labels: timerOrder(d.ms).map((v) => `${v} ms`) } },
  hvl: { columns: { kvp: { defaults: d.kv } } },
} } });
const patchLinearity = (d) => ({ op: "patchPage", id: "linearity", set: { tables: { steps: { columns: { mas: { defaults: [...d.mas, ...SMALL_MAS] } } } } } });
// The Dexcowin template prints the 5 % criterion: the test limit and its criteria text follow.
const dexcowinKvp = [
  { op: "patch", id: "kvpAccuracy", set: { limits: { max: String(KVP_ERROR_DEXCOWIN) }, criteria: kvpAccuracyCriteria(KVP_ERROR_DEXCOWIN) } },
];

const overrides = [
  { make: "Dexcowin", note: "Dexcowin template (Cocoon DX-7017): 70 kV at every station; 1000, 500, 100 and 50 ms; linearity from 0.085 to 1.7 mAs; kVp error limit 5 % (its printed criterion).", ops: [patchDefaults(DEX, `cases("Pass" "if" abs({err}) <= ${KVP_ERROR_DEXCOWIN}, "Fail" "otherwise")`), patchLinearity(DEX), ...dexcowinKvp] },
  ...["Progeny", "Midmark"].map((make) => ({ make, note: "Midmark / Progeny template (Preva): 60, 65, 70 and 70 kV; 2000, 1000, 500 and 250 ms; linearity 2.5 to 14 mAs.", ops: [patchDefaults(MID), patchLinearity(MID)] })),
];

writeSuite({ dir: here, file: "dental-intraoral.olympus-suite.json", modality: "Dental (Intraoral)", name: "Dental Intraoral Annual Evaluation", description: "Annual dental intraoral x-ray generator and beam-quality evaluation",
  changeNote: "From the practice's dental templates (Dexcowin V2 Jun 2026, KaVo V1 Aug 2026, MidmarkProgeny V1 Aug 2026).",
  definition: {
    equipment: ["Unfors RaySafe X2 with R/F sensor"],
    generalNotes: ["Built from the practice's dental templates: Dexcowin V2 (Jun 2026), KaVo V1 (Aug 2026), MidmarkProgeny V1 (Aug 2026). All three are intraoral forms; panoramic and CBCT have their own suites.",
      "The minimum HVL is the dental (intraoral) column of 21 CFR 1020.30(m)(1) Table 1, interpolated. The kVp accuracy limit follows each template's printed criterion (10 % KaVo and Midmark / Progeny, 5 % Dexcowin)."],
    constants: [], pages, tests, overrides } });
