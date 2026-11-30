// Builds the three Dental suites (Intraoral, Panoramic, CBCT) from the practice's dental Excel templates: Dental Dexcowin V2
// (Jun 2026), Dental KaVo V1 (Aug 2026) and Dental MidmarkProgeny V1 (Aug 2026). Run: node build-suites.mjs
// Writes dental-intraoral / dental-panoramic / dental-cbct .olympus-suite.json next to this file. The three share one definition
// (the templates have no panoramic or CBCT content; see ../README.md); vendor differences are make layers.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reading, calc, fixed, popCovPct, writeSuite } from "../common/suite-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const worstAbs = (list) => `max(max(${list}), -min(${list}))`;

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

const stationTable = (id, label, rowLabel, setUnit, sets, unit, repeatRow, labels) => ({
  id, label, rowLabel, rows: fixed(labels ?? sets.map((v) => `${v} ${setUnit}`)),
  columns: [reading("set", "Indicated", setUnit, sets),
    reading("m1", "1", unit), reading("m2", "2", unit), reading("m3", "3", unit), reading("m4", "4", unit),
    calc("avg", "Mean", rowMean(repeatRow), unit, 2),
    calc("err", "% Error", "({avg} - {set}) / {set} times 100", "%", 2)],
});

// The templates' own minimum-HVL table (Data Entry lookup: 60 kV 1.3, 70 kV 1.8, 80 kV 2.3, 100 kV 2.7, 120 kV 3.2 mm Al).
const hvlReq = (kv) => `cases(3.2 "if" ${kv} >= 120, 2.7 "if" ${kv} >= 100, 2.3 "if" ${kv} >= 80, 1.8 "if" ${kv} >= 70, 1.3 "otherwise")`;

const pages = [
  { id: "technique", name: "kV, Timer and Exposure Reproducibility",
    cells: [reading("mas", "Exposure reproducibility mAs", "mAs")],
    tables: [
    stationTable("kvp", "kVp accuracy and reproducibility", "Station", "kV", KAVO.kv, "kV", 2, ["Station 1", "Station 2", "Station 3", "Station 4"]),
    stationTable("time", "Timer accuracy and reproducibility", "Indicated time", "ms", timerOrder(KAVO.ms), "ms", 3),
    { id: "hvl", label: "Half-value layer", rowLabel: "Station", rows: fixed([1, 2, 3, 4].map((i) => `Station ${i}`)),
      columns: [reading("kvp", "kVp", "kV", KAVO.kv), reading("hvl", "Measured HVL", "mm Al"),
        calc("req", "Pass Criteria", hvlReq("{kvp}"), "mm Al", 2), calc("margin", "Margin", "{hvl} - {req}", "mm Al", 2)] },
    { id: "repro", label: "Exposure reproducibility", rowLabel: "Exposure No.", rows: fixed(["1", "2", "3", "4"]),
      columns: [reading("mr", "Measured Exposure", "mR")] },
  ] },
  { id: "linearity", name: "Exposure Linearity", cells: [reading("kvp", "kVp setting", "kV")], tables: [
    { id: "steps", label: "Exposure linearity", rowLabel: "Focal spot", rows: fixed(["Large", "Large", "Large", "Large", "Large", "Small", "Small", "Small", "Small", "Small"]),
      columns: [reading("mas", "mAs", "mAs", [...KAVO.mas, ...SMALL_MAS]), reading("mr", "Measured Exposure", "mR"), calc("mrPerMas", "mR/mAs", "{mr} / {mas}", "mR/mAs", 2)] },
  ] },
];

const K = "{data.technique.kvp", T = "{data.technique.time", R = "{data.technique.repro";
const at = (base, row) => [1, 2, 3, 4].map((j) => `${base}.m${j}.${row}}`);
const lin = (a) => `max(max(${a}) / mean(${a}) - 1, 1 - min(${a}) / mean(${a})) times 100`;

const test = (id, name, section, formula, o = {}) => {
  const t = { id, name, section, inputs: [] };
  if (o.kind) t.kind = o.kind;
  if (formula) t.formula = formula;
  if (o.unit) t.resultUnit = o.unit;
  if (o.kind !== "checklist") t.decimals = o.decimals ?? 2;
  const limits = {};
  if (o.min != null) limits.min = String(o.min);
  if (o.max != null) limits.max = String(o.max);
  if (Object.keys(limits).length) t.limits = limits;
  for (const k of ["applies", "criteria", "reference"]) if (o[k]) t[k] = o[k];
  if (o.kind === "checklist") t.inputs = [{ id: "consistent", label: "Exposures consistent across techniques" }];
  return t;
};
const AAPM = "AAPM Report 74; state regulations";
const tests = [
  test("kvpRepro", "kVp Reproducibility", "Generator", popCovPct(...at(K, 2)), { unit: "%", max: 5, criteria: "COV ≤ 5 % over the four exposures", reference: AAPM }),
  test("kvpAccuracy", "kVp Accuracy", "Generator", worstAbs(`${K}.err}`), { unit: "%", max: 5, criteria: "Error ≤ 5 % at every station", reference: AAPM }),
  test("timerRepro", "Timer Reproducibility", "Generator", popCovPct(...at(T, 3)), { unit: "%", max: 5, criteria: "COV ≤ 5 %", reference: AAPM }),
  test("timerAccuracy", "Timer Accuracy", "Generator", worstAbs(`${T}.err}`), { unit: "%", max: 10, applies: "{unit.selectableTimer}", criteria: "Error ≤ 10 % at every station", reference: AAPM }),
  test("hvl", "Half-Value Layer (HVL)", "Beam quality", "min({data.technique.hvl.margin})", { unit: "mm Al", min: 0, criteria: "HVL ≥ the minimum for the kVp (1.3 mm Al at 60 kVp, 1.8 at 70, 2.3 at 80, 2.7 at 100, 3.2 at 120)", reference: "21 CFR 1020.30(m)" }),
  test("linearity", "Exposure Linearity (mR/mAs) at Fixed kVp", "Output", lin("{data.linearity.steps.mrPerMas}"),
    { unit: "%", max: 10, applies: "{unit.selectableMas}", criteria: "Every mR/mAs within ± 10 % of the average", reference: "21 CFR 1020.31(c)" }),
  test("exposureVariability", "Exposure Variability", "Output", null, { kind: "checklist", criteria: "Visual check of exposure consistency" }),
  test("exposureRepro", "Exposure Reproducibility", "Output", popCovPct(`${R}.mr}`), { unit: "%", max: 5, criteria: "COV ≤ 5 %", reference: "21 CFR 1020.31(b)" }),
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
  exposureVariability: ["Confirm exposures are consistent across the techniques used.", ["Review the station readings for any unexpected jumps or dropped exposures."]],
  exposureRepro: ["Check the four second-station exposures for output reproducibility.", ["Enter the four measured exposures in the Exposure reproducibility table and the mAs used."]],
};
for (const t of tests) { const [purpose, steps] = walkthroughs[t.id]; t.walkthrough = { purpose, steps }; }

// ---- Vendor layers: the station defaults each template ships with (kV and time per station, linearity mAs steps) ----
const patchDefaults = (d) => ({ op: "patchPage", id: "technique", set: { tables: {
  kvp: { columns: { set: { defaults: d.kv } } },
  time: { columns: { set: { defaults: timerOrder(d.ms) } }, rows: { labels: timerOrder(d.ms).map((v) => `${v} ms`) } },
  hvl: { columns: { kvp: { defaults: d.kv } } },
} } });
const patchLinearity = (d) => ({ op: "patchPage", id: "linearity", set: { tables: { steps: { columns: { mas: { defaults: [...d.mas, ...SMALL_MAS] } } } } } });
const overrides = [
  { make: "Dexcowin", note: "Dexcowin template (Cocoon DX-7017): 70 kV at every station; 1000, 500, 100 and 50 ms; linearity from 0.085 to 1.7 mAs.", ops: [patchDefaults(DEX), patchLinearity(DEX)] },
  ...["Progeny", "Midmark"].map((make) => ({ make, note: "Midmark / Progeny template (Preva): 60, 65, 70 and 70 kV; 2000, 1000, 500 and 250 ms; linearity 2.5 to 14 mAs.", ops: [patchDefaults(MID), patchLinearity(MID)] })),
];

const write = (file, modality, name) => writeSuite({ dir: here, file, modality, name, description: "Annual dental x-ray generator and beam-quality evaluation",
  changeNote: "From the practice's dental templates (Dexcowin V2 Jun 2026, KaVo V1 Aug 2026, MidmarkProgeny V1 Aug 2026).",
  definition: {
    equipment: ["Unfors RaySafe X2 with R/F sensor"],
    generalNotes: ["Built from the practice's dental templates: Dexcowin V2 (Jun 2026), KaVo V1 (Aug 2026), MidmarkProgeny V1 (Aug 2026). The templates hold one test set, so the three dental suites share it."],
    constants: [], pages, tests, overrides } });
write("dental-intraoral.olympus-suite.json", "Dental (Intraoral)", "Dental Intraoral Annual Evaluation");
write("dental-panoramic.olympus-suite.json", "Dental (Panoramic)", "Dental Panoramic Annual Evaluation");
write("dental-cbct.olympus-suite.json", "Dental (CBCT)", "Dental CBCT Annual Evaluation");
