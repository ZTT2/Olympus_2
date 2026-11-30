// Builds the Fluoroscopy suites from the practice's "Fluoroscopic V11 Aug 2026" (room, C-arm, cath lab), "Fluoroscopic Mini C-Arm V6
// Aug 2026" and "Fluoroscopic O-Arm V3 Aug 2026" Excel templates. Run: node build-suites.mjs
// Writes fluoro-room / fluoro-c-arm / fluoro-cath-lab / fluoro-mini-c-arm .olympus-suite.json next to this file. The first three
// share one definition (the V11 template); the Medtronic O-arm is a make layer on the C-Arm suite.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reading, calc, choice, textCol, fixed, constants, writeSuite } from "../common/suite-kit.mjs";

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
// A table needs a reading column; the choice-only tables (checklists, artifact questions) carry a count of findings noted.
const findings = (n) => reading("findings", "Findings noted", "", Array(n).fill(0));
const checklistPage = () => ({ id: "checklists", name: "Checklists", tables: [
  { id: "general", label: "General fluoroscopic requirements checklist", rowLabel: "Description", rows: fixed(GENERAL),
    columns: [choice("answer", "Pass / Fail", ANSWERS, GENERAL.map(() => "Pass")), findings(GENERAL.length)] },
  { id: "physical", label: "Physical and mechanical checklist", rowLabel: "Checklist item", rows: fixed(PHYSICAL.map((p) => p[1])),
    columns: [choice("category", "Category", CATEGORIES, PHYSICAL.map((p) => p[0])), choice("answer", "Pass / Fail", ANSWERS, PHYSICAL.map(() => "Pass")), findings(PHYSICAL.length)] },
] });
const fails = (page, table, n) => Array.from({ length: n }, (_, i) =>
  `cases(1 "if" {data.${page}.${table}.answer.${i + 1}} = "Fail", 0 "otherwise")`).join(" + ");

// ---- Minimum HVL by indicated kVp, 21 CFR 1020.30(m) (the Excel's VLOOKUP over a stepped table) ----
const hvlReq = (kv) => `cases(0.3 "if" ${kv} < 40, 0.4 "if" ${kv} < 50, 0.5 "if" ${kv} < 51, 1.3 "if" ${kv} < 60, 1.5 "if" ${kv} < 70, `
  + `1.8 "if" ${kv} < 71, 2.5 "if" ${kv} < 80, 2.9 "if" ${kv} < 90, 3.2 "if" ${kv} < 100, 3.6 "if" ${kv} < 110, 3.9 "if" ${kv} < 120, 4.3 "otherwise")`;

/** The input pages. mini: the Mini C-Arm template (µA, µGy/min scaled to the IRP, six kV stations, one maximum-rate row). */
const pages = (mini) => {
  const kv = mini ? [50, 55, 60, 65, 70, 75, 80, 85] : [50, 60, 70, 80, 90, 100, 110, 120];
  const cur = mini ? ["µA", "µA"] : ["mA", "mA"];
  const rateUnit = "mGy/min";
  const modeRows = (n) => fixed(Array.from({ length: n }, (_, i) => `${i + 1}`));
  const rateColumns = mini
    ? [textCol("mode", "Mode"), textCol("phantom", "Phantom"), textCol("field", "Field"), reading("kvp", "kVp", "kV"), reading("cur", "Tube current", cur[0]),
       reading("raw", "Unfors reading", rateUnit), reading("disp", "Displayed", rateUnit),
       calc("meas", "Unfors (at IRP)", "{raw} times ({const.irpDistance} / {const.probeDistance})^2", rateUnit, 2),
       calc("err", "% Error", "({disp} - {meas}) / {disp} times 100", "%", 2)]
    : [textCol("mode", "Mode"), textCol("phantom", "Phantom"), textCol("field", "Field"), reading("kvp", "kVp", "kV"), reading("cur", "Tube current", cur[0]),
       reading("meas", "Measured", rateUnit), reading("disp", "Displayed", rateUnit),
       calc("err", "% Error", "({disp} - {meas}) / {disp} times 100", "%", 2)];
  const out = [
    checklistPage(),
    { id: "generator", name: "kVp, HVL and Output", tables: [
      { id: "stations", label: "kVp accuracy", rowLabel: "Indicated kVp", rows: fixed(kv.map((v) => `${v} kV`)),
        columns: [reading("set", "Indicated kVp", "kV", kv), reading("meas", "Unfors kVp", "kV"),
          calc("err", "% Error", "({meas} - {set}) / {set} times 100", "%", 2)] },
      { id: "output", label: "Tube output", rowLabel: "Indicated kVp", rows: fixed(kv.map((v) => `${v} kV`)),
        columns: [reading("set", "Indicated kVp", "kV", kv), reading("cur", "Tube current", cur[1]), reading("rate", "Output rate", "mR/min"),
          calc("rpm", `(mR/min)/${cur[1]}`, "{rate} / {cur}", mini ? "(mR/min)/µA" : "(mR/min)/mA", mini ? 4 : 2)] },
      { id: "hvl", label: "Half-value layer", rowLabel: "Indicated kVp", rows: fixed(kv.map((v) => `${v} kV`)),
        columns: [reading("set", "Indicated kVp", "kV", kv), reading("hvl", "HVL", "mm Al"),
          calc("req", "Minimum HVL", hvlReq("{set}"), "mm Al", 2), calc("margin", "Margin", "{hvl} - {req}", "mm Al", 2)] },
    ] },
    { id: "dose", name: "Entrance Skin Exposure", tables: [
      { id: "setup", label: "Measurement setup", rowLabel: "", rows: fixed(["Setup"]),
        columns: [textCol("protocol", "Site protocol"), textCol("irp", "IRP"), textCol("frameRate", "Frame rate"), reading("fps", "Pulse rate", "fps")] },
      { id: "rates", label: "Dose rate accuracy at the IRP", rowLabel: "Row", rows: modeRows(mini ? 6 : 8), columns: rateColumns },
    ] },
    { id: "maxRate", name: "Maximum Exposure Rate", tables: [
      { id: "rates", label: "Maximum exposure rate", rowLabel: "Mode", rows: fixed(mini ? ["Normal"] : ["Normal", "HLC/Boost"]),
        columns: [reading("disp", "Displayed", "mGy/min"), reading("kvp", "kVp", "kV"), reading("cur", "Tube current", cur[0]), reading("meas", "Measured max rate", "R/min")] },
    ] },
    { id: "imageQuality", name: "Image Quality", tables: [
      { id: "highContrast", label: "High contrast resolution", rowLabel: "Row", rows: modeRows(3),
        columns: [textCol("mode", "Mode"), textCol("field", "Field"), reading("kvp", "kVp", "kV"), reading("cur", "Tube current", cur[0]), reading("mesh", "Observed mesh", "mesh")] },
      { id: "lowContrast", label: "Low contrast resolution", rowLabel: "Row", rows: modeRows(2),
        columns: [textCol("mode", "Mode"), textCol("field", "Field"), reading("kvp", "kVp", "kV"), reading("cur", "Tube current", cur[0]),
          reading("contrast", "Contrast", "%"), reading("target", "Smallest visible target", "mm")] },
      { id: "artifacts", label: "Artifact and qualitative evaluation", rowLabel: "Question",
        rows: fixed(["Artifacts visible in Field-of-View?", "Any warping or bending of test patterns?", "Overall System Image Quality"]),
        columns: [choice("answer", "Answer", ["Yes", "No", "Pass", "Fail"], ["No", "No", "Pass"]), findings(3)] },
      { id: "history", label: "Image quality history", rowLabel: "Row", rows: modeRows(5),
        columns: [reading("year", "Year"), reading("high", "High contrast (max mesh)", "mesh"), reading("low", "Low contrast (smallest target)", "mm")] },
    ] },
  ];
  if (!mini) out.push(
    { id: "iq3dHigh", name: "Image Quality 3D: High Contrast", test: "hcIq3d", tables: [
      { id: "highContrast", label: "High contrast resolution, 3D", rowLabel: "Mode", rows: fixed(["3D"]),
        columns: [textCol("field", "Field"), reading("kvp", "kVp", "kV"), reading("cur", "Tube current", "mA"), reading("group", "Observed line pair group")] }] },
    { id: "iq3dLow", name: "Image Quality 3D: Low Contrast", test: "lcIq3d", tables: [
      { id: "lowContrast", label: "Low contrast resolution, 3D", rowLabel: "Mode", rows: fixed(["3D"]),
        columns: [textCol("field", "Field"), reading("kvp", "kVp", "kV"), reading("cur", "Tube current", "mA"),
          choice("distinguishable", "All targets distinguishable?", ["Yes", "No"], ["Yes"])] }] },
    { id: "iq3dArtifacts", name: "Image Quality 3D: Artifacts", test: "artifact3d", tables: [
      { id: "artifacts", label: "Artifact and qualitative evaluation, 3D", rowLabel: "Question",
        rows: fixed(["Is the image uniform?", "Are there any rings, streaks, ghosts or shading?", "Overall System Image Quality"]),
        columns: [choice("answer", "Answer", ["Yes", "No", "Pass", "Fail"], ["Yes", "No", "Pass"]), findings(3)] }] });
  return out;
};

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

const tests = (mini) => {
  const list = [
    test("generalChecklist", "General Fluoroscopy Checklist", "Checklists", fails("checklists", "general", GENERAL.length),
      { unit: "failed items", decimals: 0, max: 0, criteria: "No item marked Fail (N/A allowed)", reference: "21 CFR 1020.32; state regulations" }),
    test("physicalChecklist", "Physical and Mechanical Checklist", "Checklists", fails("checklists", "physical", PHYSICAL.length),
      { unit: "failed items", decimals: 0, max: 0, criteria: "No item marked Fail (N/A allowed)" }),
    test("kvpAccuracy", "kVp Accuracy", "Generator", worstAbs(`${S}.err}`), { unit: "%", max: 5, criteria: "Error ≤ 5% at every station", reference: AAPM }),
    test("hvl", "Half Value Layer (HVL)", "Beam quality", "min({data.generator.hvl.margin})",
      { unit: "mm Al", min: 0, criteria: "HVL ≥ the minimum at each kVp", reference: "21 CFR 1020.30(m)" }),
    test("kvpVsOutput", mini ? "kVp vs. (mR/min)/µA" : "kVp vs. (mR/min)/mA", "Generator", `linfit(${O}.set}, ${O}.rpm})_1`,
      { kind: "informational", unit: mini ? "(mR/min)/µA per kV" : "(mR/min)/mA per kV", decimals: 4, criteria: "Informational: slope of the output rate per tube current against kVp" }),
    test("ese", "Entrance Skin Exposure", "Dose rate", worstAbs(`${R}.err}`),
      { unit: "%", max: 35, applies: "{unit.rateDisplay}", criteria: "Displayed rate within 35 % of the measured rate in every mode", reference: "21 CFR 1020.32(h); AAPM Report 272" }),
    test("maxRate", "Maximum Exposure Rate", "Maximum exposure rate", "{data.maxRate.rates.meas.1}",
      { unit: "R/min", decimals: 3, max: 10, criteria: "Max rate ≤ 10 R/min", reference: "21 CFR 1020.32(d)" }),
  ];
  if (!mini) list.push(test("maxRateHlc", "Maximum Exposure Rate (Boost/HLC)", "Maximum exposure rate", "{data.maxRate.rates.meas.2}",
    { unit: "R/min", decimals: 3, max: 20, applies: "{unit.hlc}", criteria: "Max rate with the high-level control ≤ 20 R/min", reference: "21 CFR 1020.32(e)" }));
  list.push(
    test("hcIq", "High Contrast Image Quality", "Image quality", `min(${IQ}.highContrast.mesh})`, { unit: "mesh", decimals: 0, min: 24, criteria: "Observed mesh ≥ 24 in every mode" }),
    test("lcIq", "Low Contrast Image Quality", "Image quality", `max(${IQ}.lowContrast.target})`, { unit: "mm", decimals: 1, max: 3.1, criteria: "Smallest visible target ≤ 3.1 mm in every mode" }));
  if (!mini) list.push(
    test("hcIq3d", "High Contrast Image Quality - 3D", "Image quality 3D", "{data.iq3dHigh.highContrast.group.1}",
      { unit: "line pair group", decimals: 0, min: 10, when: "{unit.cbct}", criteria: "Observed line pair group ≥ 10" }),
    test("lcIq3d", "Low Contrast Image Quality - 3D", "Image quality 3D", 'cases(1 "if" {data.iq3dLow.lowContrast.distinguishable.1} = "Yes", 0 "otherwise")',
      { unit: "", decimals: 0, min: 1, when: "{unit.cbct}", criteria: "All targets (acrylic, air, bone, poly) distinguishable from background" }),
    test("artifact3d", "Artifact Evaluation - 3D", "Image quality 3D", 'cases(1 "if" {data.iq3dArtifacts.artifacts.answer.3} = "Pass", 0 "otherwise")',
      { unit: "", decimals: 0, min: 1, when: "{unit.cbct}", criteria: "Overall 3D image quality is Pass" }));
  return list;
};

const walk = (mini) => {
  const cur = mini ? "µA" : "mA";
  const X2 = "Place the Unfors X2 R/F sensor in the beam on the table or at the image receptor, centred, with the field collimated just past the sensor.";
  return {
    generalChecklist: ["Confirm the regulatory fluoroscopic features and safety equipment are present and working.", ["Walk through each item with the user.", "Choose Pass, Fail or N/A (for example HLC items on a unit without a high-level control).", "Any Fail fails the test."]],
    physicalChecklist: ["Inspect the unit's housings, cables, switches, collimator, motions, angle indicators and table.", ["Check each item by eye and by operating the control.", "Choose Pass, Fail or N/A (for example Table items on a mobile C-arm).", "Any Fail fails the test."]],
    kvpAccuracy: ["Compare the measured kVp with the indicated kVp across the clinical range.", [X2, "Use a manual technique or lock the kVp (deselect ABC) at each station.", `Enter the indicated kVp, the Unfors kVp, the output rate (mR/min) and the tube current (${cur}) of each exposure.`, "The worst absolute error is the result."]],
    hvl: ["Check the beam quality against the 21 CFR 1020.30(m) minimum for each kVp.", ["Use the same stations as the kVp test.", "Enter the HVL the X2 reports for each exposure.", "The minimum HVL for each indicated kVp is calculated; the smallest margin is the result."]],
    kvpVsOutput: ["Record how the output per tube current changes with kVp.", ["The output rate and tube current come from the kVp stations.", "The slope is informational."]],
    ese: ["Check that the displayed dose rate agrees with the measured rate at the interventional reference point.", ["Place the phantom (7 in x 7 in Al blocks, adult 4.5 cm, child 2.25 cm) and the sensor at the IRP.", "For each mode and field enter the kVp, tube current, the measured rate and the rate the system displays.", "Leave rows empty for modes the unit does not have (the Cine row, for example)."]],
    maxRate: ["Measure the maximum exposure rate with the Pb sheet over the receptor.", ["Cover the receptor with the 10 in x 12 in (1.58 mm) Pb sheet so the unit runs at its maximum technique.", "Enter the displayed rate, kVp, tube current and the maximum measured rate in R/min."]],
    maxRateHlc: ["Measure the maximum exposure rate with the high-level control (boost) active.", ["Repeat the maximum rate measurement with the high-level control held.", "Enter the displayed rate, kVp, tube current and the maximum measured rate in R/min."]],
    hcIq: ["Image the resolution mesh and record the finest mesh seen in each field.", ["Image the mesh in the Normal mode at each field size.", "Enter the technique and the maximum observed mesh (wires per inch)."]],
    lcIq: ["Image the low-contrast object and record the smallest target seen.", ["Image the low-contrast test object at the listed contrast.", "Enter the technique and the smallest visible target in mm."]],
    hcIq3d: ["Scan the Gammex 464 at isocenter and record the line pair group.", ["Place the Gammex 464 at isocenter and acquire a standard 3D scan.", "Enter the technique and the highest line pair group resolved."]],
    lcIq3d: ["Check the low-contrast targets in the 3D scan.", ["In the same scan check whether the acrylic, air, bone and poly targets are distinguishable from the background.", "Answer Yes or No."]],
    artifact3d: ["Review the 3D scan for artifacts.", ["Answer whether the image is uniform and whether rings, streaks, ghosts or shading are visible.", "Mark the overall 3D image quality Pass or Fail."]],
  };
};

const miniConstants = constants([["irpDistance", 42.5, "cm", "Distance to the IRP used by the template"], ["probeDistance", 40, "cm", "Distance the Unfors reading is made at"]]);

const build = (mini) => {
  const ts = tests(mini); const w = walk(mini);
  for (const t of ts) { const [purpose, steps] = w[t.id]; t.walkthrough = { purpose, steps }; }
  return { pages: pages(mini), tests: ts };
};

const equipment = (mini) => ["Unfors RaySafe X2 with R/F sensor", "7 in x 7 in Al blocks (patient phantom)", "10 in x 12 in Pb sheet, 1.58 mm", mini ? "Mesh and low-contrast test objects (Mini C-Arm)" : "Resolution mesh and low-contrast test objects"];

// The Medtronic O-arm (Fluoroscopic O-Arm V3): the C-arm tests plus the 3D image quality tests (the base suite carries them,
// shown when the unit's reference model has 3D / cone-beam CT) and the 2D artifact evaluation on its summary.
const oArm = { make: "Medtronic", note: "O-arm: 3D image quality from a Gammex 464, and the 2D artifact evaluation on the summary", ops: [
  { op: "add", after: "lcIq", test: { ...test("artifactEval", "Artifact Evaluation", "Image quality", 'cases(1 "if" {data.imageQuality.artifacts.answer.3} = "Pass", 0 "otherwise")',
      { unit: "", decimals: 0, min: 1, criteria: "Overall system image quality is Pass" }),
    walkthrough: { purpose: "Record the overall image quality after the 2D image tests.", steps: ["Answer the three artifact questions on the Image Quality page.", "Mark the overall system image quality Pass or Fail."] } } },
  { op: "patch", id: "hcIq3d", set: { criteria: "Gammex 464 line pair group ≥ 10 at isocenter", walkthrough: { purpose: "Scan the Gammex 464 at isocenter and record the line pair group.",
    steps: ["Place the Gammex 464 at isocenter (patient spacer horizontal for 3D).", "Acquire the standard adult 3D scan.", "Enter the technique and the highest line pair group resolved."] } } },
] };

const write = (file, modality, name, mini, overrides = []) => {
  const { pages: p, tests: t } = build(mini);
  writeSuite({ dir: here, file, modality, name, description: mini ? "Annual fluoroscopic performance evaluation (mini C-arm)" : "Annual fluoroscopic performance evaluation",
    changeNote: mini ? "From the practice's Fluoroscopic Mini C-Arm template V6 (Aug 2026)." : "From the practice's Fluoroscopic template V11 (Aug 2026).",
    definition: { equipment: equipment(mini),
      generalNotes: [mini ? "Built from the practice's Fluoroscopic Mini C-Arm template V6 (Aug 2026)." : "Built from the practice's Fluoroscopic template V11 (Aug 2026) and the O-Arm template V3."],
      constants: mini ? miniConstants : [], pages: p, tests: t, overrides } });
};
write("fluoro-room.olympus-suite.json", "Fluoroscopy (Room)", "Fluoroscopic", false);
write("fluoro-c-arm.olympus-suite.json", "Fluoroscopy (C-Arm)", "Fluoroscopic", false, [oArm]);
write("fluoro-cath-lab.olympus-suite.json", "Fluoroscopy (Cath Lab)", "Fluoroscopic", false);
write("fluoro-mini-c-arm.olympus-suite.json", "Fluoroscopy (Mini C-Arm)", "Fluoroscopic (Mini C-Arm)", true);
