// Builds the X-Ray (Room) and X-Ray (Portable) suites from the practice's
// "Radiographic V21 Aug 2026" Excel template. Run: node build-suites.mjs
// Writes xray-room.olympus-suite.json and xray-portable.olympus-suite.json next to this file.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reading, calc, choice, fixed, popCovPct, minHvl, writeSuite } from "../common/suite-kit.mjs";
import { firstShot, stationValue, repeats, stationErr, fitSlope, fitIntercept, FIT, FIT0, stationKv, stationCell, stationCellFormula } from "./shots.mjs";

const here = dirname(fileURLToPath(import.meta.url));

const pages = [
  { id: "technique", name: "kV, Timer and Output",
    // Worked out from the shots, so the test formulas stay short: the output of each station (shot 1, the mean of shots 2 to 5, shot
    // 6, shot 7) and the line through them (the ESE estimate uses it), then each station's kVp error, time error and HVL margin
    // (stationCellFormula: a station not measured repeats the 80 kV value).
    cells: [...stationKv.map((kv, i) => calc(`out${i + 1}`, `mR/mAs at ${kv} kV`, stationValue("mrPerMas", i), "mR/mAs", 2)),
      calc("fitSlope", "mR/mAs vs kVp slope", fitSlope, "mR/mAs per kV", 4), calc("fitIntercept", "mR/mAs vs kVp intercept", fitIntercept, "mR/mAs", 3),
      ...stationKv.map((kv, i) => ({ ...calc(`kvpErr${kv}`, `kVp error at ${kv} kV`, stationCellFormula("kvpErr", i, stationErr("kvp", "mkvp")(i)), "%", 2), symbol: `"kVp err"_${kv}` })),
      ...stationKv.map((kv, i) => ({ ...calc(`msErr${kv}`, `Time error at ${kv} kV`, stationCellFormula("msErr", i, stationErr("ms", "mms")(i)), "%", 2), symbol: `"time err"_${kv}` })),
      ...stationKv.map((kv, i) => ({ ...calc(`hvlMargin${kv}`, `HVL margin at ${kv} kV`, stationCellFormula("hvlMargin", i, firstShot("hvlMargin", i)), "mm Al", 2), symbol: `"HVL margin"_${kv}` }))],
    tables: [
    { id: "shots", label: "Shots", rowLabel: "Shot", rows: fixed(["1", "2", "3", "4", "5", "6", "7"]),
      columns: [reading("kvp", "Set kVp", "kV", [60, 80, 80, 80, 80, 100, 120]), reading("mas", "Set mAs", "mAs", [40, 20, 20, 20, 20, 10, 5]),
        reading("ms", "Set Time", "ms", [200, 100, 100, 100, 100, 50, 25]),
        // Demo readings (designer preview, demonstration sessions): a unit in good order at 40 in SID.
        { ...reading("mkvp", "Meas. kVp", "kV"), demo: [60.8, 80.6, 80.9, 80.4, 80.7, 99.2, 118.6] },
        { ...reading("mms", "Meas. Time", "ms"), demo: [201.2, 100.6, 100.4, 100.9, 100.5, 50.4, 25.3] },
        { ...reading("mr", "Exposure", "mR"), demo: [141.6, 130.2, 131.4, 129.8, 130.6, 101.5, 70.2] },
        { ...reading("hvl", "HVL", "mm Al"), demo: [2.4, 3.3, 3.3, 3.2, 3.3, 4.3, 5.2] },
        // Shots 2 to 5 repeat shot 2's technique, so their mR/mAs divides by shot 2's Set mAs (an edit of shot 2 alone carries to 3 to 5).
        calc("mrPerMas", "mR/mAs", 'cases({mr} / {data.technique.shots.mas.2} "if" {row.n} >= 3 and {row.n} <= 5, {mr} / {mas} "otherwise")', "mR/mAs", 2),
        calc("hvlMin", "Min HVL", minHvl("{kvp}"), "mm Al", 2),
        calc("hvlMargin", "Margin", "{hvl} - {hvlMin}", "mm Al", 2)] },
  ] },
  { id: "linearity", name: "Exposure Linearity", cells: [reading("kvp", "kVp setting", "kV")], tables: [
    { id: "steps", label: "Exposure linearity", rowLabel: "Focal spot", rows: fixed(["Large", "Large", "Large", "Large", "Large", "Small", "Small", "Small", "Small", "Small"]),
      columns: [reading("mas", "mAs", "mAs", [20, 25, 40, 50, 63, 25, 20, 10, 5, 2.5]), reading("mr", "Measured Exposure", "mR"), calc("mrPerMas", "mR/mAs", "{mr} / {mas}", "mR/mAs", 2)] },
  ] },
];

const aecPage = (id, name) => ({ id, name,
  tables: [{ id: "setup", label: "Technique", rowLabel: "", rows: fixed(["Setup"]),
    columns: [reading("kvp", "kVp", "kV"), reading("sid", "SID", "in"), { id: "phantom", label: "Phantom", kind: "text" }] },
    { id: "exposures", label: "Exposures", rowLabel: "Exposure No.", rows: fixed(["1", "2", "3"]),
    columns: ["L", "C", "R"].flatMap((s) => { const n = { L: "Left", C: "Center", R: "Right" }[s];
      return [reading(`mr${s}`, `${n} AEC mR`, "mR"), reading(`mas${s}`, `${n} AEC mAs`, "mAs")]; }) }] });
pages.push(aecPage("aecTable", "Table AEC"), aecPage("aecWall", "Wall AEC"));

pages.push({ id: "collimator", name: "Collimator",
  tables: [
    { id: "indicator", label: "Light field vs numerical field size indicator", rowLabel: "Light field size", rows: fixed(["Left-Right", "Top-Bottom"]),
      columns: [choice("units", "Units", ["in", "cm"], ["in", "in"]), reading("indicated", "Indicated"), reading("measured", "Measured"),
        calc("error", "Error", 'cases({measured} - {indicated} "if" {units} = "in", ({measured} - {indicated}) / 2.54 "otherwise")', "in", 2)] },
    { id: "lux", label: "Light field brightness", rowLabel: "Light field area", rows: fixed(["Top Left", "Top Right", "Bottom Left", "Bottom Right"]),
      columns: [reading("lux", "Brightness", "lux")] },
    { id: "edges", label: "Light field vs x-ray field", rowLabel: "Edge", rows: fixed(["Top", "Right", "Bottom", "Left"]),
      columns: [reading("ticks", "Ticks"), calc("offset", "Measured", "{ticks} times {const.tickInches}", "in", 3)] },
  ] });

pages.push({ id: "ese", name: "Entrance Skin Exposure", tables: [{ id: "exams", label: "Site protocols", rowLabel: "Exam",
  rows: fixed(["Lumbar Spine (A/P)", "Chest (P/A)", "Abdomen (A/P)"]),
  columns: [{ ...reading("kvp", "kVp", "kV"), demo: [90, 109, 85] }, { ...reading("mas", "mAs", "mAs"), demo: [20, 2.5, 16] },
    { ...reading("sid", "SID", "in"), demo: [40, 72, 40] },
    calc("sdd", "SDD", "{sid} - {const.patientThickness}", "in", 0),
    calc("ad", "AD", 'cases({const.adLumbar} "if" {row.n} = 1, {const.adChest} "if" {row.n} = 2, {const.adAbdomen} "otherwise")', "mGy", 2),
    calc("drl", "DRL", 'cases({const.drlLumbar} "if" {row.n} = 1, {const.drlChest} "if" {row.n} = 2, {const.drlAbdomen} "otherwise")', "mGy", 2)] }] });

const eseMr = (i) => `(${FIT} times {data.ese.exams.kvp.${i}} + ${FIT0}) times {data.ese.exams.mas.${i}} / ({data.ese.exams.sdd.${i}} / {const.eseDistance})^2`;
const lin = (a) => `max(max(${a}) / mean(${a}) - 1, 1 - min(${a}) / mean(${a})) times 100`;
const chamberMeans = (p) => ["L", "C", "R"].map((s) => `mean({data.${p}.exposures.mr${s}})`).join(", ");
const aecBalance = (p) => `(max(${chamberMeans(p)}) - min(${chamberMeans(p)})) / mean(${chamberMeans(p)}) times 100`;
const aecBalanceCentre = (p) => `(max(${chamberMeans(p)}) - min(${chamberMeans(p)})) / mean({data.${p}.exposures.mrC}) times 100`;
const aecRepro = (p) => `max(${["L", "C", "R"].map((s) => popCovPct(`{data.${p}.exposures.mr${s}}`)).join(", ")})`;

/** The worst station of a per-station error cell: max(abs({data.technique.kvpErr60}), …). */
const worstAbs = (prefix) => `max(${stationKv.map((_, i) => `abs(${stationCell(prefix, i)})`).join(", ")})`;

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
  test("kvpRepro", "kVp Reproducibility", "Generator", popCovPct(...repeats("mkvp")), { unit: "%", max: 5, criteria: "COV ≤ 5 % at 80 kVp", reference: AAPM }),
  test("kvpAccuracy", "kVp Accuracy", "Generator", worstAbs("kvpErr"), { unit: "%", max: 5, criteria: "Error ≤ 5 % at every station", reference: AAPM }),
  test("timerRepro", "Timer Reproducibility", "Generator", popCovPct(...repeats("mms")), { unit: "%", max: 5, criteria: "COV ≤ 5 %", reference: AAPM }),
  test("timerAccuracy", "Timer Accuracy", "Generator", worstAbs("msErr"), { unit: "%", max: 5, applies: "{unit.selectableTimer}", criteria: "Error ≤ 5 % at every station", reference: AAPM }),
  test("kvpVsOutput", "kVp vs. mR/mAs", "Output", FIT, { kind: "informational", unit: "mR/mAs per kV", decimals: 4, criteria: "Informational: slope of mR/mAs against kVp" }),
  test("hvl", "Half-Value Layer (HVL)", "Beam quality", `min(${stationKv.map((_, i) => stationCell("hvlMargin", i)).join(", ")})`, { unit: "mm Al", min: 0, criteria: "HVL ≥ the minimum at each kVp", reference: "21 CFR 1020.30(m)" }),
  test("linearity", "Exposure Linearity (mR/mAs) at Fixed kVp", "Output", lin("{data.linearity.steps.mrPerMas}"),
    { unit: "%", max: 10, applies: "{unit.selectableMas}", criteria: "Every mR/mAs within ± 10 % of the average", reference: "21 CFR 1020.31(c)" }),
  test("exposureVariability", "Exposure Variability", "Output", null, { kind: "checklist", criteria: "Visual check of exposure consistency" }),
  test("exposureRepro", "Exposure Reproducibility", "Output", popCovPct(...repeats("mr")), { unit: "%", max: 5, criteria: "COV ≤ 5 %", reference: "21 CFR 1020.31(b)" }),
  test("wallAecBalance", "Wall AEC Balance", "AEC", aecBalance("aecWall"), { unit: "%", max: 10, applies: "{unit.aecWall}", criteria: "(Max − Min) ≤ 0.1 × Mean" }),
  test("wallAecRepro", "Wall AEC Reproducibility", "AEC", aecRepro("aecWall"), { unit: "%", max: 5, applies: "{unit.aecWall}", criteria: "COV ≤ 5 % per chamber" }),
  test("tableAecBalance", "Table AEC Balance", "AEC", aecBalance("aecTable"), { unit: "%", max: 10, applies: "{unit.aecTable}", criteria: "(Max − Min) ≤ 0.1 × Mean" }),
  test("tableAecRepro", "Table AEC Reproducibility", "AEC", aecRepro("aecTable"), { unit: "%", max: 5, applies: "{unit.aecTable}", criteria: "COV ≤ 5 % per chamber" }),
  test("fieldIndicator", "Light Field vs. Numerical Indicator Accuracy", "Collimator",
    "max(abs({data.collimator.indicator.error.1}), abs({data.collimator.indicator.error.2}))",
    { unit: "in", max: "{const.collimationLimit}", criteria: "Errors ≤ 0.8 inches", reference: "21 CFR 1020.31(e)" }),
  test("fieldAlignment", "Light Field vs. X-Ray Field Alignment", "Collimator",
    "sqrt(({data.collimator.edges.offset.2} + {data.collimator.edges.offset.4})^2 + ({data.collimator.edges.offset.1} + {data.collimator.edges.offset.3})^2)",
    { unit: "in", max: "{const.collimationLimit}", criteria: "Horizontal, vertical and axis offset errors ≤ 0.8 inches", reference: "21 CFR 1020.31(d)" }),
  test("lightBrightness", "Light Field Indicator Brightness", "Collimator", "mean({data.collimator.lux.lux})", { unit: "lux", decimals: 0, min: 160, criteria: "Average brightness ≥ 160 lux", reference: "21 CFR 1020.31(d)(2)" }),
  ...[["eseLumbar", "Lumbar Spine (A/P)", 1], ["eseChest", "Chest (P/A)", 2], ["eseAbdomen", "Abdomen (A/P)", 3]].map(([id, exam, i]) =>
    test(id, `Site ESD: ${exam}`, "Patient dose", `${eseMr(i)} times {const.mrToMgy}`,
      { unit: "mGy", max: `{data.ese.exams.drl.${i}}`, criteria: "Site ESD ≤ DRL (ICRP 135); AD from NCRP 172 for comparison", reference: "NCRP 172; ICRP 135" })),
  test("ese", "Entrance Skin Exposure", "Patient dose",
    "max({test.eseLumbar.result} / {data.ese.exams.drl.1}, {test.eseChest.result} / {data.ese.exams.drl.2}, {test.eseAbdomen.result} / {data.ese.exams.drl.3}) times 100",
    { unit: "% of DRL", decimals: 0, max: 100, criteria: "Site ESD ≤ DRL for each exam", reference: "NCRP 172; ICRP 135" }),
];


// Walkthroughs: the practice's measurement routine from the template's X2 technique sheet.
const X2 = "Place the X2 R/F sensor on the table at 40 in SID, centred, field collimated just past the sensor.";
const SHOTS = "Make seven exposures and enter them on the Shots table: 60 kV at 40 mAs / 200 ms, four at 80 kV at 20 mAs / 100 ms, 100 kV at 10 mAs / 50 ms and 120 kV at 5 mAs / 25 ms.";
const SAME = "Shots 2 to 5 repeat shot 2's technique: the results use shot 2's Set kVp, Set mAs and Set Time, so change a technique on shot 2 only.";
const walkthroughs = {
  kvpRepro: ["Measure the 80 kV station free in air: four exposures at 80 kV, 20 mAs (100 ms where the time can be set).", [X2, SHOTS, "Read the kV of shots 2 to 5 from the X2 and enter each in Meas. kVp.", "The COV of the four readings is the result."]],
  kvpAccuracy: ["Check the measured kV against the indicated kV at 60, 80, 100 and 120 kV.", [X2, SHOTS, "Enter the measured kV of each shot in Meas. kVp; the 80 kV station is the mean of shots 2 to 5.", "Enter the indicated kV in Set kVp if it differs from the default (e.g. 81 or 121 kV on Siemens units).", SAME]],
  timerRepro: ["Measure the exposure time of the four 80 kV exposures.", ["Read the exposure time of each 80 kV exposure (shots 2 to 5) from the X2.", "Enter them in Meas. Time (keep 100 ms in Set Time only when the time can be set)."]],
  timerAccuracy: ["Check measured against set exposure time at 25, 50, 100 and 200 ms.", ["Use the same exposures: 200 ms at 60 kV (shot 1), 100 ms at 80 kV (shots 2 to 5, their mean), 50 ms at 100 kV (shot 6) and 25 ms at 120 kV (shot 7).", "Enter each measured time in Meas. Time beside its set time.", SAME]],
  kvpVsOutput: ["Record the output (mR/mAs) at each kV station; the slope is used for the ESE estimate.", ["Enter the exposure of each shot in Exposure (the 80 kV station takes the mean of shots 2 to 5).", "Check Set mAs matches the technique used.", SAME]],
  hvl: ["Check the beam quality with the X2's HVL reading at each station.", ["Read the HVL from the X2 on the first shot of each station: shots 1, 2, 6 and 7.", "Enter it in HVL; the minimum for the shot's kV is shown in Min HVL and the margin under it. HVL of shots 3 to 5 can stay empty."]],
  linearity: ["Check mR/mAs stays constant across mAs at a fixed kV, on each focal spot.", ["Set 80 kV and step the mAs as listed (large focal spot, then small focal spot).", "Enter the measured exposure for each step; leave the small focal spot table empty when the unit has none."]],
  exposureVariability: ["Confirm exposures are consistent across the techniques used.", ["Review the station readings for any unexpected jumps or dropped exposures."]],
  exposureRepro: ["Check the four 80 kV exposures for output reproducibility.", ["Enter the four measured exposures of shots 2 to 5 in Exposure.", SAME]],
  wallAecBalance: ["Check the wall stand AEC chambers terminate at the same exposure.", ["Place the Cu phantom at the wall stand, 72 in SID, sensor behind the phantom.", "Make three exposures with each chamber (left, centre, right) and enter mR and mAs."]],
  wallAecRepro: ["Check each wall stand chamber repeats.", ["Use the three exposures per chamber from the balance test."]],
  tableAecBalance: ["Check the table AEC chambers terminate at the same exposure.", ["Place the Cu phantom on the table, 40 in SID, sensor on top of the bucky.", "Make three exposures with each chamber and enter mR and mAs."]],
  tableAecRepro: ["Check each table chamber repeats.", ["Use the three exposures per chamber from the balance test."]],
  fieldIndicator: ["Compare the light field size with the collimator's numerical indicator.", ["At 40 in SID set a field on the indicator and measure the light field left-right and top-bottom.", "Enter indicated and measured; choose cm if you measured in centimetres."]],
  fieldAlignment: ["Check the light field matches the x-ray field.", ["Expose the collimator test tool on the detector at 40 in SID.", "Count the ticks the x-ray field edge sits outside (+) or inside (−) the light edge on each side."]],
  lightBrightness: ["Check the light field brightness.", ["Darken the room and measure the illuminance in each quadrant of the light field at 40 in SID."]],
  eseLumbar: ["Site ESD for the lumbar spine protocol.", ["Enter the site's lumbar spine kVp, mAs and SID on the Entrance Skin Exposure page."]],
  eseChest: ["Site ESD for the chest protocol.", ["Enter the site's chest kVp, mAs and SID on the Entrance Skin Exposure page."]],
  eseAbdomen: ["Site ESD for the abdomen protocol.", ["Enter the site's abdomen kVp, mAs and SID on the Entrance Skin Exposure page."]],
  ese: ["Estimate the entrance skin exposure for the site's lumbar spine, chest and abdomen protocols.", ["Enter the site's kVp, mAs and SID for each exam from its protocol book.", "The ESE uses the measured mR/mAs fit and inverse square to the skin; it is compared with NCRP 172 AD and ICRP 135 DRL."]],
};
for (const t of tests) { const [purpose, steps] = walkthroughs[t.id]; t.walkthrough = { purpose, steps }; }

const constants = [
  ["tickInches", 0.125, "in", "Collimator test tool tick spacing"], ["collimationLimit", 0.8, "in", "2 % of 40 in SID"],
  ["patientThickness", 12, "in", "Patient thickness for SDD"], ["eseDistance", 28, "in", "Output measurement distance"],
  ["mrToMgy", 0.0087, "mGy/mR", "Exposure to air kerma"],
  ["adLumbar", 2.8, "mGy", "NCRP 172 AD, lumbar spine A/P"], ["adChest", 0.11, "mGy", "NCRP 172 AD, chest P/A"], ["adAbdomen", 2.4, "mGy", "NCRP 172 AD, abdomen A/P"],
  ["drlLumbar", 4.2, "mGy", "ICRP 135 DRL, lumbar spine A/P"], ["drlChest", 0.15, "mGy", "ICRP 135 DRL, chest P/A"], ["drlAbdomen", 3.4, "mGy", "ICRP 135 DRL, abdomen A/P"],
].map(([id, value, unit, label]) => ({ id, value, unit, label }));

// Siemens specify AEC balance against the centre chamber (the template prints "≤ 0.2 × Center").
const overrides = ["Ysio Max", "Multix Fusion Max", "Multix M"].map((model) => ({
  make: "Siemens", model, note: "AEC balance is specified against the centre chamber",
  ops: [["aecWall", "wallAecBalance"], ["aecTable", "tableAecBalance"]].map(([p, id]) => ({
    op: "patch", id, set: { formula: aecBalanceCentre(p), limits: { max: "20" }, criteria: "(Max − Min) ≤ 0.2 × Center" } })) }));

const write = (file, modality, name, portable) => {
  const isAec = (id) => id.startsWith("aec") || id.startsWith("wallAec") || id.startsWith("tableAec");
  const definition = {
    equipment: ["Unfors RaySafe X2 with R/F sensor", "Light meter", "Collimator test tool", ...(portable ? [] : ["AEC phantom (Cu)"])],
    generalNotes: ["Built from the practice's Radiographic template V21 (Aug 2026)."],
    constants, pages: pages.filter((p) => !portable || !isAec(p.id)), tests: tests.filter((t) => !portable || !isAec(t.id)),
    overrides: portable ? [] : overrides,
  };
  // The app refuses a formula over 2000 characters (F101): the station formulas are written out, so keep an eye on them.
  const formulas = [...definition.tests.map((t) => [t.id, t.formula]), ...definition.pages.flatMap((p) => [...p.cells ?? [], ...p.tables.flatMap((t) => t.columns)].map((c) => [`${p.id}.${c.id}`, c.formula]))];
  for (const [id, formula] of formulas) if (formula && formula.length > 2000) throw new Error(`${id}: the formula is ${formula.length} characters (2000 at most)`);
  writeSuite({ dir: here, file, modality, name, description: "Annual radiographic performance evaluation",
    changeNote: "From the practice's Radiographic template V21 (Aug 2026).", definition });
};
write("xray-room.olympus-suite.json", "X-Ray (Room)", "Radiographic", false);
write("xray-portable.olympus-suite.json", "X-Ray (Portable)", "Radiographic (Portable)", true);
