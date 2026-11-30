// Builds the Dental (Panoramic) suite from the practice's panoramic survey form: "Dental Radiographic Units - Annual Survey, Panorex
// Unit with Digital Sensor" (the State of Alaska regulations checklist and the exposure values per program), seen as the completed
// 2024 survey `Alaska Medical Center/Past Reports/Panorex-24.pdf`. There is no Excel for it. Run: node build-panoramic.mjs
// Writes dental-panoramic.olympus-suite.json next to this file.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reading, calc, choice, textCol, fixed, writeSuite } from "../common/suite-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const YNA = ["Yes", "No", "N/A"];
const findings = (n) => reading("findings", "Findings noted", "", Array(n).fill(0));   // a table needs a reading column (engine gap)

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

const pages = [
  { id: "regulatory", name: "Dental Unit Evaluation", tables: [
    { id: "items", label: "State regulations: dental unit evaluation", rowLabel: "Item", rows: fixed(ITEMS), columns: [choice("answer", "Yes / No / N/A", YNA), findings(ITEMS.length)] },
    { id: "filtration", label: "Total filtration required for the unit", rowLabel: "", rows: fixed(["Equipment kVp range"]), columns: [choice("kvRange", "Equipment kVp range", FILTRATION), findings(1)] },
  ] },
  { id: "exposure", name: "Exposure Values", tables: [
    { id: "program", label: "Program", rowLabel: "", rows: fixed(["Program"]), columns: [textCol("name", "Program"), findings(1)] },
    { id: "settings", label: "Exposure values (measured at the detector surface)", rowLabel: "Setting", rows: fixed(["1", "2", "3", "4", "5"]),
      columns: [reading("kvp", "kVp", "kV"), reading("ma", "mA", "mA"), reading("time", "Time", "s"), reading("eak", "EAK", "mR"),
        calc("mas", "mAs", "{ma} times {time}", "mAs", 1)] },
  ] },
];

const test = (id, name, section, formula, o = {}) => {
  const t = { id, name, section, inputs: [], formula };
  if (o.kind) t.kind = o.kind;
  if (o.unit) t.resultUnit = o.unit;
  t.decimals = o.decimals ?? 2;
  const limits = {};
  if (o.max != null) limits.max = String(o.max);
  if (Object.keys(limits).length) t.limits = limits;
  for (const k of ["criteria", "reference"]) if (o[k]) t[k] = o[k];
  return t;
};
const countNo = Array.from({ length: ITEMS.length }, (_, i) => `cases(1 "if" {data.regulatory.items.answer.${i + 1}} = "No", 0 "otherwise")`).join(" + ");
const tests = [
  test("regulatory", "Dental Unit Evaluation (State Regulations)", "Regulatory", countNo,
    { unit: "items not compliant", decimals: 0, max: 0, criteria: "Every applicable item answered Yes (N/A for items the unit does not have)", reference: "State of Alaska radiation control regulations, dental unit evaluation (the practice's Panorex survey form)" }),
  test("exposureValues", "Exposure Values", "Exposure values", "max({data.exposure.settings.eak})",
    { kind: "informational", unit: "mR", criteria: "Recorded per setting (no limit on the form); the values give the entrance exposure for any exam on this unit" }),
];
const walkthroughs = {
  regulatory: ["Go through the dental unit evaluation items of the state regulations.", ["Answer each item Yes, No or N/A (for example the cone items are N/A on a panoramic unit with no cone, and the cephalometric item is N/A without a cephalometric arm); there is no default answer.", "Choose the equipment kVp range in the filtration table: it sets the minimum total filtration the unit needs.", "Note any item of non-compliance in the session notes."]],
  exposureValues: ["Record the exposure at the detector surface for each setting of the standard panoramic program.", ["Place the dosimeter at the detector surface and expose each program setting.", "Enter the kVp, mA, time and measured exposure (mR) of each setting."]],
};
for (const t of tests) { const [purpose, steps] = walkthroughs[t.id]; t.walkthrough = { purpose, steps }; }

writeSuite({ dir: here, file: "dental-panoramic.olympus-suite.json", modality: "Dental (Panoramic)", name: "Dental Panoramic Annual Survey",
  description: "Annual dental panoramic unit survey: state regulations checklist and exposure values",
  changeNote: "From the practice's Panorex annual survey form (completed 2024 survey, Alaska Medical Center past reports).",
  definition: {
    equipment: ["Dosimeter with a detector-surface probe (RadCal / Unfors multi-sensor)"],
    generalNotes: ["Built from the practice's dental radiographic units annual survey form (Panorex unit with digital sensor), seen in the completed 2024 survey. The form has no kVp, timer or HVL tests: it is the State of Alaska dental unit checklist and the exposure values per setting.",
      "No answer has a default: with nothing entered the checklist test is Incomplete."],
    constants: [], pages, tests, overrides: [] } });
