// Builds the Dental (Panoramic) suite from the practice's panoramic survey form: "Dental Radiographic Units - Annual Survey, Panorex
// Unit with Digital Sensor" (the State of Alaska regulations checklist and the exposure values per program), seen as the completed
// 2024 survey `Alaska Medical Center/Past Reports/Panorex-24.pdf`. There is no Excel for it. Run: node build-panoramic.mjs
// Writes dental-panoramic.olympus-suite.json next to this file.
// The form itself has only the state-regulation checklist and the recorded exposure values; the practice's decision (2026-11-30) adds
// the generator, beam-quality, reproducibility and patient-dose tests of the intraoral suite, with panoramic settings and the
// "other x-ray systems" column of 21 CFR 1020.30(m)(1) Table 1 (the dental intraoral column does not apply to panoramic units).
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reading, calc, choice, textCol, fixed, writeSuite, popCovPct, popSd, minHvl } from "../common/suite-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const YNA = ["Yes", "No", "N/A"];
// The Excel's per-row Pass / Fail column, printed as text (the numeric columns beside it are what the tests read).
const verdict = (cond, id = "ok", label = "Pass / Fail") => calc(id, label, `cases("Pass" "if" ${cond}, "Fail" "otherwise")`, "", 0);

// The form's items, numbered as the State of Alaska regulation (a) Dental Unit Evaluation; Yes = compliant. No answer has a default.
const ITEMS = [
  "(2)(A) The useful beam is not more than 7 cm at the surface of the skin.",
  "(3) The cone or spacer frame gives a target-skin distance of not less than 18 cm (7 in) with the apparatus operating above 50 kVp.",
  "(4) Total filtration in the useful beam meets the minimum for the unit's kVp range (below).",
  "(5) A device terminates the exposure after a preset time or exposure.",
  "(6) The exposure control switch is of the dead-man type.",
  "(7) A protective barrier is provided for the operator, or the operator can stand at least 6 feet from the patient and the useful beam.",
  "(8) Mechanical support of the tube head and cone maintains the exposure position without drift or vibration.",
  "(10) Cephalometric installation: the radiographic field is restricted to the area of the image receptor.",
  "(11) The control panel indicates tube voltage, tube current and exposure duration, and gives a clear visual or audible indication when x-rays are produced.",
];
const FILTRATION = ["Below 50 kVp (at least 0.5 mm Al)", "50 through 70 kVp (at least 1.5 mm Al)", "Above 70 kVp (at least 2.5 mm Al)"];

// Panoramic stations: four kV settings (the second is the repeated one) and four exposure times in seconds, shortest first (the third is the repeated one).
const KV = [60, 66, 70, 74], SECONDS = [5, 8, 13, 16];
const rowMean = (repeatRow) => `cases(mean({m1}, {m2}, {m3}, {m4}) "if" ${repeatRow} = {row.n}, {m1} "otherwise")`;
const stationTable = (id, label, rowLabel, setUnit, sets, unit, repeatRow, labels, limit) => ({
  id, label, rowLabel, rows: fixed(labels ?? sets.map((v) => `${v} ${setUnit}`)),
  columns: [reading("set", "Indicated", setUnit, sets),
    reading("m1", "1", unit), reading("m2", "2", unit), reading("m3", "3", unit), reading("m4", "4", unit),
    calc("avg", "Mean", rowMean(repeatRow), unit, 2),
    calc("err", "% Error", "({avg} - {set}) / {set} times 100", "%", 2), verdict(`abs({err}) <= ${limit}`)],
});
const REPRO = "{data.technique.repro.mr}";

const pages = [
  { id: "regulatory", name: "Dental Unit Evaluation", tables: [
    { id: "items", label: "State regulations: dental unit evaluation", rowLabel: "Item", rows: fixed(ITEMS), columns: [choice("answer", "Yes / No / N/A", YNA)] },
    { id: "filtration", label: "Total filtration required for the unit", rowLabel: "", rows: fixed(["Equipment kVp range"]), columns: [choice("kvRange", "Equipment kVp range", FILTRATION)] },
  ] },
  { id: "exposure", name: "Exposure Values", tables: [
    { id: "program", label: "Program", rowLabel: "", rows: fixed(["Program"]), columns: [textCol("name", "Program")] },
    { id: "settings", label: "Exposure values (measured at the detector surface)", rowLabel: "Setting", rows: fixed(["1", "2", "3", "4", "5"]),
      columns: [reading("kvp", "kVp", "kV"), reading("ma", "mA", "mA"), reading("time", "Time", "s"), reading("eak", "EAK", "mR"),
        calc("mas", "mAs", "{ma} times {time}", "mAs", 1)] },
  ] },
  { id: "technique", name: "kV, Timer and Exposure Reproducibility",
    cells: [reading("mas", "Exposure reproducibility mAs", "mAs"), reading("rkvp", "Exposure reproducibility kVp", "kV"), reading("rtime", "Exposure reproducibility time", "s"),
      calc("ravg", "Average", `mean(${REPRO})`, "mR", 2), calc("rsd", "SD", popSd(REPRO), "mR", 2), calc("rcov", "COV", popCovPct(REPRO), "%", 2),
      calc("kcov", "COV at the repeated station", popCovPct(...[1, 2, 3, 4].map((j) => `{data.technique.kvp.m${j}.2}`)), "%", 2),
      calc("tcov", "COV at the repeated station", popCovPct(...[1, 2, 3, 4].map((j) => `{data.technique.time.m${j}.3}`)), "%", 2)],
    tables: [
    stationTable("kvp", "kVp accuracy and reproducibility", "Station", "kV", KV, "kV", 2, ["Station 1", "Station 2", "Station 3", "Station 4"], 10),
    stationTable("time", "Timer accuracy and reproducibility", "Indicated time", "s", SECONDS, "s", 3, undefined, 10),
    { id: "hvl", label: "Half-value layer", rowLabel: "Station", rows: fixed([1, 2, 3, 4].map((i) => `Station ${i}`)),
      columns: [reading("kvp", "kVp", "kV", KV), reading("hvl", "Measured HVL", "mm Al"),
        calc("req", "Pass Criteria", minHvl("{kvp}"), "mm Al", 2), calc("margin", "Margin", "{hvl} - {req}", "mm Al", 2), verdict("{margin} >= 0")] },

    { id: "repro", label: "Exposure reproducibility", rowLabel: "Exposure No.", rows: fixed(["1", "2", "3", "4"]),
      columns: [reading("mr", "Measured Exposure", "mR")] },
  ] },
  { id: "dose", name: "Patient Dose", tables: [
    { id: "values", label: "Patient dose per program", rowLabel: "Program", rows: fixed(["1", "2", "3", "4"]),
      columns: [textCol("program", "Program"), reading("kvp", "kVp", "kV"), reading("dap", "DAP (KAP) displayed by the unit", "mGy cm2"),
        reading("slit", "Exposure at the secondary slit", "mR")] },
  ] },
];

const test = (id, name, section, formula, o = {}) => {
  const t = { id, name, section, inputs: [], formula };
  if (o.kind) t.kind = o.kind;
  if (o.unit) t.resultUnit = o.unit;
  t.decimals = o.decimals ?? 2;
  const limits = {};
  if (o.min != null) limits.min = String(o.min);
  if (o.max != null) limits.max = String(o.max);
  if (Object.keys(limits).length) t.limits = limits;
  for (const k of ["applies", "criteria", "reference"]) if (o[k]) t[k] = o[k];
  return t;
};
const countNo = Array.from({ length: ITEMS.length }, (_, i) => `cases(1 "if" {data.regulatory.items.answer.${i + 1}} = "No", 0 "otherwise")`).join(" + ");
const K = "{data.technique.kvp", T = "{data.technique.time";
const at = (base, row) => [1, 2, 3, 4].map((j) => `${base}.m${j}.${row}}`);
const worstAbs = (list) => `max(max(${list}), -min(${list}))`;
const PANO = "AAPM Report 175; NCRP Report 177; state regulations";
const tests = [
  test("regulatory", "Dental Unit Evaluation (State Regulations)", "Regulatory", countNo,
    { unit: "items not compliant", decimals: 0, max: 0, criteria: "Every applicable item answered Yes (N/A for items the unit does not have)", reference: "State of Alaska radiation control regulations, dental unit evaluation (the practice's Panorex survey form)" }),
  test("exposureValues", "Exposure Values", "Exposure values", "max({data.exposure.settings.eak})",
    { kind: "informational", unit: "mR", criteria: "Recorded per setting (no limit on the form); the values give the entrance exposure for any exam on this unit" }),
  test("kvpRepro", "kVp Reproducibility", "Generator", popCovPct(...at(K, 2)), { unit: "%", max: 5, criteria: "COV ≤ 5 % over the four exposures", reference: "21 CFR 1020.31(b); " + PANO }),
  test("kvpAccuracy", "kVp Accuracy", "Generator", worstAbs(`${K}.err}`), { unit: "%", max: 10, criteria: "Error ≤ 10 % at every station (as the intraoral suite)", reference: PANO }),
  test("timerRepro", "Timer Reproducibility", "Generator", popCovPct(...at(T, 3)), { unit: "%", max: 5, criteria: "COV ≤ 5 %", reference: PANO }),
  test("timerAccuracy", "Timer Accuracy", "Generator", worstAbs(`${T}.err}`), { unit: "%", max: 10, applies: "{unit.selectableTimer}", criteria: "Error ≤ 10 % at every station", reference: PANO }),
  test("hvl", "Half-Value Layer (HVL)", "Beam quality", "min({data.technique.hvl.margin})",
    { unit: "mm Al", min: 0, criteria: "HVL ≥ the 21 CFR 1020.30(m)(1) minimum for the kVp, other x-ray systems column (the dental intraoral column does not apply to panoramic units): 1.5 mm Al at 60 kVp, 1.8 at 70, 2.9 at 80 (interpolated between rows)", reference: "21 CFR 1020.30(m)(1) Table 1" }),
  test("exposureRepro", "Exposure Reproducibility", "Output", popCovPct(`${"{data.technique.repro"}.mr}`), { unit: "%", max: 5, criteria: "COV ≤ 5 %", reference: "21 CFR 1020.31(b); " + PANO }),
  test("patientDoseDap", "Patient Dose: DAP (KAP)", "Patient dose", "max({data.dose.values.dap})",
    { kind: "informational", unit: "mGy cm2", applies: '{unit.kapMeter} != "None"', criteria: "Recorded per program: the DAP (KAP) the unit displays (no limit)", reference: "21 CFR 1020.30(h)(3)" }),
  test("patientDoseSlit", "Patient Dose: Exposure at the Secondary Slit", "Patient dose", "max({data.dose.values.slit})",
    { kind: "informational", unit: "mR", criteria: "Recorded per program: exposure measured at the secondary slit (no limit); used when the unit does not display DAP" }),
];
const X2 = "Place the X2 R/F sensor in the beam at the receptor slit, centred.";
const walkthroughs = {
  regulatory: ["Go through the dental unit evaluation items of the state regulations.", ["Answer each item Yes, No or N/A (for example the cone items are N/A on a panoramic unit with no cone, and the cephalometric item is N/A without a cephalometric arm); there is no default answer.", "Choose the equipment kVp range in the filtration table: it sets the minimum total filtration the unit needs.", "Note any item of non-compliance in the session notes."]],
  kvpRepro: ["Measure the kV of four exposures at the second station.", [X2, "Make four exposures at the second station's kV and enter each measured kV in row Station 2, columns 1 to 4.", "The COV of the four readings is the result."]],
  kvpAccuracy: ["Check the measured kV against the indicated kV at each station.", [X2, "Expose once at the other stations and enter the measured kV in column 1.", "Change the indicated kV when a station's kV differs from the default."]],
  timerRepro: ["Measure the exposure time of four exposures at the third station.", ["Read the exposure time of each exposure from the X2.", "Enter them in row 3 (the third indicated time), columns 1 to 4."]],
  timerAccuracy: ["Check measured against set exposure time at each station (only when the exposure time can be set).", ["Enter the measured time (s) of each station beside its indicated time.", "On a unit with no selectable exposure time this test shows Not applicable."]],
  hvl: ["Check the beam quality with the X2's HVL reading at each station.", ["Read the HVL from the X2 for each station exposure.", "Enter it in the Half-value layer table; the minimum for the kVp (21 CFR 1020.30(m)(1), other systems column) is shown in Pass Criteria."]],
  exposureRepro: ["Check four exposures at one technique for output reproducibility.", ["Enter the four measured exposures in the Exposure reproducibility table, with the mAs, kVp and time used."]],
  patientDoseDap: ["Record the DAP (KAP) the unit displays for each program.", ["Make an exposure of each program and read the DAP (KAP) shown on the unit.", "Enter the program, kVp and displayed DAP on the Patient Dose page. Not applied on a unit with no DAP meter."]],
  patientDoseSlit: ["Record the exposure at the secondary slit for each program.", ["Place the dosimeter at the secondary slit and expose each program.", "Enter the measured exposure (mR) on the Patient Dose page."]],
  exposureValues: ["Record the exposure at the detector surface for each setting of the standard panoramic program.", ["Place the dosimeter at the detector surface and expose each program setting.", "Enter the kVp, mA, time and measured exposure (mR) of each setting."]],
};
for (const t of tests) { const [purpose, steps] = walkthroughs[t.id]; t.walkthrough = { purpose, steps }; }

writeSuite({ dir: here, file: "dental-panoramic.olympus-suite.json", modality: "Dental (Panoramic)", name: "Dental Panoramic Annual Survey",
  description: "Annual dental panoramic unit survey: state regulations checklist, exposure values, kV, timer, HVL, reproducibility and patient dose",
  changeNote: "From the practice's Panorex annual survey form (completed 2024 survey, Alaska Medical Center past reports), extended with the kV, timer, HVL, reproducibility and patient-dose tests (2026-11-30).",
  definition: {
    equipment: ["Dosimeter with a detector-surface probe (RadCal / Unfors multi-sensor)", "Unfors RaySafe X2 with R/F sensor"],
    generalNotes: ["Built from the practice's dental radiographic units annual survey form (Panorex unit with digital sensor), seen in the completed 2024 survey. The form itself has no kVp, timer or HVL tests (it is the State of Alaska dental unit checklist and the exposure values per setting); the kV, timer, HVL, exposure reproducibility and patient-dose tests are the practice's additions (2026-11-30), mirroring the intraoral suite. HVL uses the other-systems column of 21 CFR 1020.30(m)(1) Table 1.",
      "No answer has a default: with nothing entered the checklist test is Incomplete."],
    constants: [], pages, tests, overrides: [] } });
