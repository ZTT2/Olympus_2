// Builds the Mammography (Room) and Mammography (Stereotactic) suites from the practice's Excel templates:
// Hologic V21 (Jan 2026) as the base, with make/model layers for GE Pristina, GE SenoClaire and Siemens; stereotactic from
// the GE Serena, Hologic Affirm Upright and Hologic Affirm Prone templates.  Run: node build-suites.mjs
// Writes mammo-room.olympus-suite.json and mammo-stereotactic.olympus-suite.json next to this file.
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { reading, calc, choice, textCol, fixed, writeSuite } from "../common/suite-kit.mjs";
import { geLayers } from "./vendors-ge.mjs";
import { siemensLayer } from "./vendors-siemens.mjs";

const here = dirname(fileURLToPath(import.meta.url));
export const dcfTables = JSON.parse(readFileSync(join(here, "dcf-hologic.json"), "utf8"));

const num = (x) => String(Number(Number(x).toPrecision(12)));

// ---------------------------------------------------------------------------------------------------------------------
// Hologic's dose conversion factor tables (HVL x kVp) as one calculated column per kVp (linear in HVL) and one final
// column that interpolates between the two neighbouring kVp columns, so the result is Excel's BILINTERP.
// ---------------------------------------------------------------------------------------------------------------------
const hvlColumn = (t, j, h) => {
  const H = t.hvl, V = t.v.map((r) => r[j]);
  const branches = [];
  for (let i = 0; i < H.length - 1; i++) {
    const slope = (V[i + 1] - V[i]) / (H[i + 1] - H[i]);
    const expr = `${num(V[i])} + ${num(slope)} times (${h} - ${num(H[i])})`;
    branches.push(i < H.length - 2 ? `${expr} "if" ${h} <= ${num(H[i + 1])}` : `${expr} "otherwise"`);
  }
  return `cases(cases(${branches.join(", ")}) "if" ${h} >= ${num(H[0])} and ${h} <= ${num(H.at(-1))}, 1 / 0 "otherwise")`;
};
// One calculated page cell per kVp column (linear in HVL) and one cell that interpolates between the two neighbouring kVp
// columns, so the result is Excel's BILINTERP. kvp and hvl are the entries of the mode's settings table.
const dcfPage = (id, name, t, from) => {
  const kvp = `{data.agd.${from}.kvp.1}`, h = `{data.agd.${from}.hvl.1}`;
  const cells = t.kvp.map((k, j) => calc(`c${k}`, `DCF at ${k} kVp`, hvlColumn(t, j, h), null, 1));
  // The kVp interpolation is split into segments of ten intervals so every formula stays under the 2000-character limit.
  const K = t.kvp, segments = [];
  for (let from0 = 0; from0 < K.length - 1; from0 += 10) {
    const to = Math.min(from0 + 10, K.length - 1), branches = [];
    for (let i = from0; i < to; i++) {
      const g = K[i + 1] - K[i] === 1 ? `(${kvp} - ${K[i]})` : `(${kvp} - ${K[i]}) / ${K[i + 1] - K[i]}`;
      const expr = `{data.${id}.c${K[i]}} + ${g} times ({data.${id}.c${K[i + 1]}} - {data.${id}.c${K[i]}})`;
      branches.push(i < to - 1 ? `${expr} "if" ${kvp} < ${K[i + 1]}` : `${expr} "otherwise"`);
    }
    segments.push({ id: `s${segments.length + 1}`, lo: K[from0], hi: K[to], formula: `cases(${branches.join(", ")})` });
  }
  for (const g of segments) cells.push(calc(g.id, `DCF for ${g.lo} to ${g.hi} kVp`, g.formula, null, 2));
  const pick = segments.map((g, i) => (i < segments.length - 1 ? `{data.${id}.${g.id}} "if" ${kvp} < ${g.hi}` : `{data.${id}.${g.id}} "otherwise"`)).join(", ");
  cells.push(calc("dcf", "Dose conversion factor", `cases(cases(${pick}) "if" ${kvp} >= ${K[0]} and ${kvp} <= ${K.at(-1)}, 1 / 0 "otherwise")`, null, 2));
  return { id, name, cells, tables: [] };
};

// ---------------------------------------------------------------------------------------------------------------------
// Pages
// ---------------------------------------------------------------------------------------------------------------------
const G = (c) => `{data.geometry.${c}}`;
const modeText = [choice("target", "Target", ["W", "Rh", "Ag", "Mo"]), choice("filter", "Filter", ["Rh", "Ag", "Al", "Cu"]),
  choice("aecMode", "AEC mode", ["Auto-Filter", "Auto-kV", "Auto-Time", "Manual"], ["Auto-Filter"]),
  reading("aecPos", "AEC position", null, [2]), reading("expComp", "Exp. comp. step", null, [0])];
const settingsTable = (id, label, rowLabel, rows, kvpDefault) => ({
  id, label, rowLabel, rows: fixed(rows),
  columns: [reading("kvp", "kVp setting", "kV", kvpDefault ? [kvpDefault] : undefined), ...modeText, reading("hvl", "Measured HVL", "mm Al"),
    calc("minHvl", "Minimum allowed HVL", "{kvp} / 100 + 0.03", "mm Al", 3), calc("margin", "HVL margin", "{hvl} - {minHvl}", "mm Al", 3)],
});
const expTable = (id, label, withKvp = true) => ({
  id, label, rowLabel: "Exposure", rows: fixed(["#1", "#2", "#3", "#4"]),
  columns: [...(withKvp ? [reading("kvp", "Measured kVp", "kV")] : []), reading("mr", "Exposure", "mR"), reading("mas", "mAs", "mAs"), reading("agd", "AGD displayed", "mGy")],
});

const atRow = (ref, n) => `{data.${ref}.${n}}`;
const lightPhys = (n) => atRow("collimation.light.phys", n);
const rowCases = (f) => `cases(${[1, 2, 3].map((n) => `${f(n)} "if" {row.n} = ${n}`).join(", ")}, ${f(4)} "otherwise")`;

const irCols = (k) => [reading(`d${k}`, `Measured deviation ${k}`, "mm"),
  calc(`p${k}`, `% SID ${k}`, `(({d${k}} times ${G("fIrErmf")}) times ${G("fIrGeom")} - ${rowCases(lightPhys)}) / (${G("sid")} times 10) times 100`, "%", 2)];

const pages = [
  { id: "geometry", name: "Geometry",
    cells: [reading("sid", "Source to image receptor distance (SID)", "cm"), reading("sbpd", "Source to breast support platform distance (SBPD)", "cm"),
      reading("sdd", "Source to radiation detector distance (SDD)", "cm"), reading("thick", "Breast thickness (phantom)", "cm"),
      reading("xltHeight", "Light field test height above platform", "cm"), reading("xirHeight", "Image receptor test height above platform", "cm"),
      reading("cpirHeight", "Paddle test height above platform", "cm"), reading("ermf", "Edge response marker factor (EMRF)", null),
      reading("attenWidth", "Attenuator edge to image receptor edge", "mm"),
      calc("fLight", "f(geom) for light field", `${G("sid")} / (${G("sbpd")} - ${G("xltHeight")})`, null, 3),
      calc("fIrErmf", "f(ERMF) for image receptor alignment", `(${G("sbpd")} - ${G("xirHeight")}) times ${G("ermf")} / ${G("sid")}`, null, 3),
      calc("fIrGeom", "f(geom) for image receptor alignment", `${G("sid")} / (${G("sbpd")} - ${G("xirHeight")})`, null, 3),
      calc("fCpErmf", "f(ERMF) for paddle alignment", `(${G("sbpd")} - ${G("cpirHeight")}) times ${G("ermf")} / ${G("sid")}`, null, 3),
      calc("fCpGeom", "f(geom) for paddle alignment", `${G("sid")} / (${G("sbpd")} - ${G("cpirHeight")})`, null, 3)],
    tables: [] },

  { id: "collimation", name: "Collimation",
    tables: [
      { id: "light", label: "X-ray field to light field coincidence", rowLabel: "Edge", rows: fixed(["Left", "Right", "Anterior", "Chest wall"]),
        columns: [reading("phys", "Physical measurement", "mm"), calc("corr", "Corrected deviation", `{phys} times ${G("fLight")}`, "mm", 1)] },
      { id: "ir", label: "X-ray field to image receptor alignment", rowLabel: "Edge", rows: fixed(["Left", "Right", "Anterior", "Chest wall"]),
        columns: [1, 2, 3, 4].flatMap(irCols) },
      { id: "irTomo", label: "X-ray field to image receptor alignment (18 x 29 tomosynthesis)", rowLabel: "Edge", rows: fixed(["Left", "Right", "Anterior", "Chest wall"]),
        columns: irCols(1) },
      { id: "paddle", label: "Compression paddle to image receptor alignment", rowLabel: "Paddle", rows: fixed(["24 x 29 cm", "18 x 24 cm", "Small breast"]),
        columns: [choice("visible", "Visible edge?", ["Yes", "No"]), reading("prev", "Preview measurement", "mm"),
          calc("corr", "f(ERMF) corrected", `{prev} times ${G("fCpErmf")}`, "mm", 1),
          calc("att", "Attenuator difference", `${G("attenWidth")} - {corr}`, "mm", 1),
          calc("tot", "Total deviation", `{att} times ${G("fCpGeom")}`, "mm", 1),
          calc("pct", "% SID", `{tot} / (${G("sid")} times 10) times 100`, "%", 2)] },
      { id: "smart", label: "SmartCurve compression paddle to image receptor alignment", rowLabel: "Paddle", rows: fixed(["24 x 29 SmartCurve", "18 x 24 SmartCurve"]),
        columns: [reading("flat", "Flat measurement", "mm"), reading("curved", "Curved measurement", "mm"),
          calc("ruler", "Ruler difference", "{curved} - {flat}", "mm", 1),
          calc("att", "Attenuator difference", 'cases({data.collimation.paddle.att.1} "if" {row.n} = 1, {data.collimation.paddle.att.2} "otherwise")', "mm", 1),
          calc("tot", "Total deviation", `({att} + {ruler}) times ${G("fCpGeom")}`, "mm", 1),
          calc("pct", "% SID", `{tot} / (${G("sid")} times 10) times 100`, "%", 2)] },
    ] },

  { id: "artifact", name: "Artifacts",
    cells: [reading("thickness", "Attenuator thickness", "cm")],
    tables: [{ id: "config", label: "Artifact evaluation (acrylic phantom)", rowLabel: "Configuration",
      rows: fixed(["24 x 29 W/Rh", "24 x 29 W/Ag", "24 x 29 W/Al (tomosynthesis)", "18 x 24 W/Rh (diagnostic)", "18 x 24 W/Ag (diagnostic)", "24 x 29 W/Rh & Cu (CEDM)"]),
      columns: [reading("kvp", "kVp setting", "kV"), choice("focal", "Focal spot", ["Large", "Small"]), choice("visible", "Artifacts visible", ["Yes", "No"]),
        calc("bad", "Artifact flag", 'cases(1 "if" {visible} = "Yes", 0 "otherwise")', null, 0)] }] },

  { id: "kvp", name: "kVp accuracy and reproducibility",
    tables: [{ id: "stations", label: "kVp accuracy and reproducibility", rowLabel: "Station",
      rows: fixed(["Conv 25 kV", "Tomo 26 kV", "Conv 28 kV", "Tomo 29 kV", "Conv 32 kV", "Tomo 38 kV", "CEDM 45 kV"]),
      columns: [reading("nominal", "Nominal kVp", "kV", [25, 26, 28, 29, 32, 38, 45]), reading("mas", "mAs setting", "mAs"),
        reading("m1", "Measured 1", "kV"), reading("m2", "Measured 2", "kV"), reading("m3", "Measured 3", "kV"), reading("m4", "Measured 4", "kV"),
        calc("avg", "Mean kVp", 'cases(mean({m1}, {m2}, {m3}, {m4}) "if" {row.n} = 3 or {row.n} = 4 or {row.n} = 7, {m1} "otherwise")', "kV", 2),
        calc("sdev", "Standard deviation", 'cases(sd({m1}, {m2}, {m3}, {m4}) "if" {row.n} = 3 or {row.n} = 4 or {row.n} = 7, 0 "otherwise")', "kV", 2),
        calc("diff", "Mean - nominal", "{avg} - {nominal}", "kV", 2), calc("lim", "0.05 x nominal", "0.05 times {nominal}", "kV", 2),
        calc("err", "% error", "{diff} / {nominal} times 100", "%", 2),
        calc("covar", "COV", 'cases({sdev} / {avg} "if" {row.n} = 3 or {row.n} = 4 or {row.n} = 7, 0 "otherwise")', null, 3)] }] },

  { id: "agd", name: "Dose and beam quality",
    cells: [],
    tables: [
      settingsTable("sConv", "Flat field conventional: settings and dose conversion", "Mode", ["Conventional"], 28),
      settingsTable("sTomo", "Tomosynthesis: settings and dose conversion", "Mode", ["Tomosynthesis"], 29),
      settingsTable("sCedm", "CEDM high energy: settings and dose conversion", "Mode", ["CEDM high energy"], 45),
      { id: "hvlExtra", label: "Additional HVL station", rowLabel: "Station", rows: fixed(["Conventional"]),
        columns: [reading("kvp", "kVp setting", "kV", [32]), reading("mas", "mAs setting", "mAs"), choice("target", "Target", ["W", "Rh", "Ag"]), choice("filter", "Filter", ["Rh", "Ag", "Al"]),
          choice("paddle", "Paddle in place?", ["Yes", "No"], ["Yes"]), reading("hvl", "Measured HVL", "mm Al"),
          calc("minHvl", "Minimum allowed HVL", "{kvp} / 100 + 0.03", "mm Al", 3), calc("margin", "HVL margin", "{hvl} - {minHvl}", "mm Al", 3)] },
      expTable("flat", "Flat field conventional: breast entrance exposure and AEC reproducibility"),
      expTable("tomoExp", "Tomosynthesis: breast entrance exposure and AEC reproducibility"),
      { id: "combo", label: "Combo mode: single exposure of each part", rowLabel: "Part", rows: fixed(["Conventional", "Tomosynthesis"]),
        columns: [reading("mr", "Measured exposure", "mR"), reading("mas", "Reported mAs", "mAs"), reading("agd", "Displayed AGD", "mGy")] },
      expTable("cedmLe", "CEDM low energy: breast entrance exposure and AEC reproducibility", false),
      expTable("cedmHe", "CEDM high energy: breast entrance exposure and AEC reproducibility"),
    ] },

  dcfPage("dcfConv", "Dose conversion factor (conventional)", dcfTables.conv, "sConv"),
  dcfPage("dcfTomo", "Dose conversion factor (tomosynthesis)", dcfTables.tomo, "sTomo"),
  dcfPage("dcfCedm", "Dose conversion factor (CEDM)", dcfTables.cedm, "sCedm"),

  { id: "resolution", name: "System resolution",
    tables: [{ id: "limiting", label: "System limiting spatial resolution", rowLabel: "Mode", rows: fixed(["Flat field conventional", "Tomosynthesis"]),
      columns: [reading("fs", "Nominal focal spot", "mm", [0.3, 0.3]), choice("filter", "Filter", ["Rh", "Al", "Ag"]), reading("kvp", "kVp setting", "kV"), reading("mas", "mAs setting", "mAs"),
        reading("lp", "Limiting resolution", "cycles/mm"), calc("margin", "Margin over minimum", 'cases({lp} - 7 "if" {row.n} = 1, {lp} - 3 "otherwise")', "cycles/mm", 1)] }] },

  { id: "aec", name: "AEC performance",
    cells: [reading("detDigit", "Detector serial number, third character (6 or 8)", null), reading("swOld", "Software 1.10.x, 1.11.x or 2.1.x to 2.3.x (1 = yes, 0 = no)", null)],
    tables: [
      { id: "conv", label: "Contact imaging, large focal spot with grid", rowLabel: "Phantom thickness", rows: fixed(["2 cm", "4 cm", "6 cm", "8 cm"]),
        columns: [reading("kvp", "kVp", "kV"), reading("mas", "mAs", "mAs"), choice("filter", "Filter", ["Rh", "Ag", "Al", "Cu"]), reading("expComp", "Exp. comp. step", null, [0, 0, 0, 0]),
          reading("ei", "Exposure index", null),
          calc("cf", "CNR correction factor", 'cases(1 "if" {row.n} = 1 or {row.n} = 2, cases(1.3 "if" {data.aec.detDigit} = 6, 1.35 "otherwise") "if" {row.n} = 3, cases(1.7 "if" {data.aec.detDigit} = 6, 1.82 "otherwise") "otherwise")', null, 2),
          calc("cpv", "Corrected pixel value", "({ei} - 50) / {cf}", null, 1)] },
      { id: "mag", label: "Magnification imaging, small focal spot without grid", rowLabel: "Phantom thickness", rows: fixed(["4 cm"]),
        columns: [reading("kvp", "kVp", "kV"), reading("mas", "mAs", "mAs"), choice("filter", "Filter", ["Rh", "Ag", "Al", "Cu"]), reading("expComp", "Exp. comp. step", null, [0]),
          reading("ei", "Exposure index", null), calc("cf", "CNR correction factor", "1.5", null, 2), calc("cpv", "Corrected pixel value", "({ei} - 50) / {cf}", null, 1)] },
      { id: "tomo", label: "Tomosynthesis imaging, large focal spot with grid", rowLabel: "Phantom thickness", rows: fixed(["2 cm", "4 cm", "6 cm", "8 cm"]),
        columns: [reading("kvp", "kVp", "kV"), reading("mas", "mAs", "mAs"), choice("filter", "Filter", ["Al"], ["Al", "Al", "Al", "Al"]), reading("expComp", "Exp. comp. step", null, [0, 0, 0, 0]),
          reading("ei", "Exposure index", null),
          calc("cf", "CNR correction factor", `cases(cases(0.64 "if" {data.aec.swOld} = 1, 0.7 "otherwise") "if" {row.n} = 1, 0.91 "if" {row.n} = 2, cases(1.46 "if" {data.aec.detDigit} = 6, 1.55 "otherwise") "if" {row.n} = 3, cases(2.37 "if" {data.aec.detDigit} = 6, 2.78 "otherwise") "otherwise")`, null, 2),
          calc("cpv", "Corrected pixel value", "({ei} - 50) / {cf}", null, 1)] },
      { id: "comp", label: "Exposure compensation", rowLabel: "Step", rows: fixed(["-3", "-2", "-1", "0", "0", "+1", "+2", "+3", "+4"]),
        columns: [reading("step", "Exp. comp. step", null, [-3, -2, -1, 0, 0, 1, 2, 3, 4]), reading("ei", "Exposure index", null),
          calc("ratio", "Ratio to mean", "({ei} - 50) / (mean({data.aec.conv.ei.2}, {data.aec.comp.ei.4}, {data.aec.comp.ei.5}) - 50)", null, 2),
          calc("lo", "Allowed ratio from", 'cases(0.56 "if" {row.n} = 1, 0.66 "if" {row.n} = 2, 0.78 "if" {row.n} = 3, 1.06 "if" {row.n} = 6, 1.22 "if" {row.n} = 7, 1.4 "if" {row.n} = 8, 1.61 "if" {row.n} = 9, 0 "otherwise")', null, 2),
          calc("hi", "Allowed ratio to", 'cases(0.66 "if" {row.n} = 1, 0.78 "if" {row.n} = 2, 0.92 "if" {row.n} = 3, 1.24 "if" {row.n} = 6, 1.43 "if" {row.n} = 7, 1.64 "if" {row.n} = 8, 1.89 "if" {row.n} = 9, 100 "otherwise")', null, 2),
          calc("out", "Out of range", 'cases(1 "if" {ratio} < {lo} or {ratio} > {hi}, 0 "otherwise")', null, 0)] },
    ] },

  { id: "output", name: "Radiation output",
    tables: [{ id: "rate", label: "Radiation output rate, 4.5 cm above the breast support", rowLabel: "Setting", rows: fixed(["Setting"]),
      columns: [reading("kvp", "kVp", "kV"), choice("anode", "Anode", ["W", "Rh", "Mo"]), choice("filter", "Filter", ["Rh", "Ag", "Al", "Cu"]), reading("mr", "Exposure", "mR"), reading("mas", "mAs", "mAs"),
        reading("time", "Time", "s"), calc("rate", "Exposure rate", "{mr} / {time}", "mR/s", 0), calc("kerma", "Air kerma rate", "{mr} / {time} times 0.00873", "mGy/s", 2)] }] },

  { id: "phantom", name: "Phantom image quality",
    tables: [{ id: "scores", label: "Phantom image quality evaluation", rowLabel: "Mode", rows: fixed(["Flat field conventional", "Tomosynthesis"]),
      columns: [reading("kvp", "kVp setting", "kV"), reading("mas", "mAs setting", "mAs"), reading("expComp", "Exp. comp. step", null, [0, 0]), reading("ei", "Exposure index", null),
        reading("slice", "Image slice number", null),
        reading("pFibers", "Previous fibers", null), reading("pSpecks", "Previous speck groups", null), reading("pMasses", "Previous masses", null),
        reading("fibers", "Fibers seen after deduction", null), reading("specks", "Speck groups after deduction", null), reading("masses", "Masses seen after deduction", null)] }] },

  { id: "snr", name: "SNR and CNR",
    cells: [reading("baselineCnr", "Technologist CNR baseline", null)],
    tables: [{ id: "meas", label: "Signal-to-noise and contrast-to-noise measurements", rowLabel: "Image", rows: fixed(["Baseline", "Previous", "Current"]),
      columns: [reading("kvp", "kVp setting", "kV"), reading("mas", "mAs setting", "mAs"), reading("expComp", "Exp. comp. step", null, [0, 0, 0]), reading("ei", "Exposure index", null),
        reading("bgMean", "Background mean value", null), reading("bgSd", "Background standard deviation", null),
        calc("snr", "Signal-to-noise ratio", "({bgMean} - 50) / {bgSd}", null, 2),
        reading("sigMean", "Mean value on top of disk", null), reading("sigSd", "Standard deviation on top of disk", null),
        calc("cnr", "Contrast-to-noise ratio", 'cases({data.snr.baselineCnr} "if" {row.n} = 1, ({bgMean} - {sigMean}) / {bgSd} "otherwise")', null, 2)] }] },

  { id: "mee", name: "Equipment evaluation",
    tables: [
      { id: "compression", label: "Compression", rowLabel: "Power drive setting", rows: fixed(["Automatic", "Manual"]),
        columns: [reading("force", "Measured compression", "lb"), reading("lo", "Minimum", "lb", [25, 25]), reading("hi", "Maximum", "lb", [45, 1000]),
          calc("miss", "Amount outside the range", "max({lo} - {force}, {force} - {hi}, 0)", "lb", 1)] },
      { id: "thickness", label: "Compression thickness indicator", rowLabel: "Equipment", rows: fixed(["Flat field phantom"]),
        columns: [reading("measured", "Measured thickness", "cm"), reading("lo", "Minimum", "cm", [3.5]), reading("hi", "Maximum", "cm", [4.5]),
          calc("miss", "Amount outside the range", "max({lo} - {measured}, {measured} - {hi}, 0)", "cm", 2)] },
    ],
    cells: [reading("illumination", "Average light field illumination", "lux")] },
];

// ---------------------------------------------------------------------------------------------------------------------
// Tests
// ---------------------------------------------------------------------------------------------------------------------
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
  for (const k of ["applies", "when", "criteria", "reference"]) if (o[k]) t[k] = o[k];
  if (o.kind === "checklist") t.inputs = o.items.map((label, i) => ({ id: `i${i + 1}`, label }));
  return t;
};
const worstAbs = (l) => `max(max(${l}), -min(${l}))`;
const D = (p) => `{data.${p}}`;
const MQSA = "21 CFR 900.12(e); ACR Mammography QC Manual";
const cov = (l) => `sd(${l}) / mean(${l})`;
const invSq = (mean) => `${mean} / (((${G("sbpd")} - ${G("thick")})^2) / (${G("sdd")}^2))`;
const agdOf = (mean, dcf) => `${invSq(mean)} times ${dcf} / 100000`;

const flatMr = "{data.agd.flat.mr}", tomoMr = "{data.agd.tomoExp.mr}", leMr = "{data.agd.cedmLe.mr}", heMr = "{data.agd.cedmHe.mr}";
const dcfC = "{data.dcfConv.dcf}", dcfT = "{data.dcfTomo.dcf}", dcfH = "{data.dcfCedm.dcf}";
const agdFlat = agdOf(`mean(${flatMr})`, dcfC), agdTomo = agdOf(`mean(${tomoMr})`, dcfT);
const agdLe = agdOf(`mean(${leMr})`, dcfC), agdHe = agdOf(`mean(${heMr})`, dcfH);
const comboConv = agdOf("{data.agd.combo.mr.1}", dcfC), comboTomo = agdOf("{data.agd.combo.mr.2}", dcfT);
const accuracy = (disp, computed) => `abs((${disp} - (${computed})) / (${computed})) times 100`;

const tests = [
  test("assembly", "Mammographic Unit Assembly Evaluation", "Unit assembly", null, { kind: "checklist", items: [
    "Free-standing unit is mechanically stable", "All moving parts move smoothly, without obstructions to motion", "All locks and detents work properly",
    "Image receptor holder assembly is free from vibrations", "Compressed breast thickness scale accurate to ± 0.5 cm, reproducible to ± 0.2 cm",
    "Patient or operator is not exposed to sharp or rough edges, or other hazards", "Operator technique control charts are posted",
    "Operator protected during exposure by adequate radiation shielding", "All indicator lights are working properly",
    "Autodecompression can be overridden to maintain compression (and status displayed)", "Manual emergency compression release can be activated in the event of a power failure"],
    criteria: "Every item passes", reference: MQSA }),
  test("lightFieldLR", "X-Ray Field to Light Field: Left and Right", "Collimation",
    `(abs({data.collimation.light.corr.1}) + abs({data.collimation.light.corr.2})) / (${G("sid")} times 10) times 100`, { unit: "% SID", max: 2, criteria: "Total left + right deviation ≤ 2 % of SID", reference: "21 CFR 1020.31(f)" }),
  test("lightFieldAC", "X-Ray Field to Light Field: Anterior and Chest Wall", "Collimation",
    `(abs({data.collimation.light.corr.3}) + abs({data.collimation.light.corr.4})) / (${G("sid")} times 10) times 100`, { unit: "% SID", max: 2, criteria: "Total anterior + chest wall deviation ≤ 2 % of SID", reference: "21 CFR 1020.31(f)" }),
  test("irAlign", "X-Ray Field to Image Receptor Alignment", "Collimation", worstAbs("{data.collimation.ir.p1}, {data.collimation.ir.p2}, {data.collimation.ir.p3}, {data.collimation.ir.p4}"),
    { unit: "% SID", max: 2, criteria: "Deviation at every edge ≤ 2 % of SID", reference: "21 CFR 1020.31(f)" }),
  test("irAlignTomo", "X-Ray Field to Image Receptor Alignment (Tomosynthesis)", "Collimation", worstAbs("{data.collimation.irTomo.p1}"),
    { unit: "% SID", max: 2, applies: "{unit.dbt}", criteria: "Deviation at every edge ≤ 2 % of SID", reference: "21 CFR 1020.31(f)" }),
  test("paddle", "Compression Paddle to Image Receptor Alignment", "Collimation", worstAbs("{data.collimation.paddle.pct}"),
    { unit: "% SID", max: 1, criteria: "Chest wall edge deviation ≤ 1 % of SID", reference: "21 CFR 900.12(e)(5)(iii)" }),
  test("paddleSmart", "SmartCurve Compression Paddle to Image Receptor Alignment", "Collimation", worstAbs("{data.collimation.smart.pct}"),
    { unit: "% SID", max: 1, applies: "{unit.smartCurve}", criteria: "Chest wall edge deviation ≤ 1 % of SID", reference: "21 CFR 900.12(e)(5)(iii)" }),
  test("artifacts", "Artifact Evaluation", "Artifacts", "max({data.artifact.config.bad})",
    { unit: "configurations with artifacts", decimals: 0, max: 0, criteria: "No artifacts visible in any configuration", reference: MQSA }),
  test("kvpAccuracy", "kVp Accuracy", "kVp", worstAbs("{data.kvp.stations.err}"), { unit: "%", max: 5, criteria: "Mean kVp within ± 5 % of nominal at every station", reference: "21 CFR 900.12(e)(5)(vi)" }),
  test("kvpRepro", "kVp Reproducibility", "kVp", "max({data.kvp.stations.covar}) times 100", { unit: "% COV", max: 2, criteria: "COV ≤ 0.02 where repeated", reference: "ACR Mammography QC Manual" }),
  test("hvl", "Beam Quality Assessment: Half-Value Layer", "Beam quality", 'min({data.agd.sConv.margin}, {data.agd.hvlExtra.margin}, cases(min({data.agd.sTomo.margin}) "if" {unit.dbt}, 100 "otherwise"), cases(min({data.agd.sCedm.margin}) "if" {unit.cedm}, 100 "otherwise"))',
    { unit: "mm Al", decimals: 3, min: 0, criteria: "HVL ≥ kVp/100 + 0.03 mm Al at every station", reference: "21 CFR 900.12(e)(5)(iv)" }),
  test("resolution", "Evaluation of System Resolution", "Resolution", "min({data.resolution.limiting.margin})", { unit: "cycles/mm", decimals: 1, min: 0.0001, criteria: "Limiting resolution > 7 cycles/mm (conventional), > 3 (tomosynthesis)", reference: "Manufacturer QC manual" }),
  test("aecPerformance", "AEC Function Performance (Contact and Magnification)", "AEC",
    `cases(max(max(${D("aec.conv.cpv")}, ${D("aec.mag.cpv")}) / mean(${D("aec.conv.cpv")}, ${D("aec.mag.cpv")}) - 1, 1 - min(${D("aec.conv.cpv")}, ${D("aec.mag.cpv")}) / mean(${D("aec.conv.cpv")}, ${D("aec.mag.cpv")})) times 100 "if" {unit.magMode}, ` +
    `max(max(${D("aec.conv.cpv")}) / mean(${D("aec.conv.cpv")}) - 1, 1 - min(${D("aec.conv.cpv")}) / mean(${D("aec.conv.cpv")})) times 100 "otherwise")`,
    { unit: "% from mean", max: 10, criteria: "Corrected pixel value within 10 % of the mean", reference: "Manufacturer QC manual" }),
  test("aecTomo", "AEC Function Performance (Tomosynthesis)", "AEC", `max(max(${D("aec.tomo.cpv")}) / mean(${D("aec.tomo.cpv")}) - 1, 1 - min(${D("aec.tomo.cpv")}) / mean(${D("aec.tomo.cpv")})) times 100`,
    { unit: "% from mean", max: 10, applies: "{unit.dbt}", criteria: "Corrected pixel value within 10 % of the mean", reference: "Manufacturer QC manual" }),
  test("aecExpComp", "AEC Exposure Compensation", "AEC", "max({data.aec.comp.out})", { unit: "steps out of range", decimals: 0, max: 0, criteria: "Pixel value ratio within the allowed range at every compensation step", reference: "Manufacturer QC manual" }),

  test("beeReproConv", "Conventional: BEE and AEC Reproducibility", "Dose", `max(${cov(flatMr)}, ${cov("{data.agd.flat.mas}")}) times 100`, { unit: "% COV", max: 5, criteria: "COV of exposure and of mAs ≤ 0.05", reference: "21 CFR 900.12(e)(5)(vii)" }),
  test("agdConv", "Average Glandular Dose (Conventional)", "Dose", agdFlat, { unit: "mGy", max: 3, criteria: "AGD for the average breast ≤ 3 mGy", reference: "21 CFR 900.12(e)(5)(vi)" }),
  test("agdAccConv", "Displayed AGD Accuracy (Conventional)", "Dose", accuracy("mean({data.agd.flat.agd})", agdFlat), { unit: "%", max: 20, criteria: "Displayed AGD within 20 % of the computed AGD", reference: "Manufacturer QC manual" }),
  test("beeReproTomo", "Tomosynthesis: BEE and AEC Reproducibility", "Dose", `max(${cov(tomoMr)}, ${cov("{data.agd.tomoExp.mas}")}) times 100`, { unit: "% COV", max: 5, applies: "{unit.dbt}", criteria: "COV of exposure and of mAs ≤ 0.05" }),
  test("agdTomo", "Average Glandular Dose (Tomosynthesis)", "Dose", agdTomo, { unit: "mGy", max: 3, applies: "{unit.dbt}", criteria: "AGD for the average breast ≤ 3 mGy" }),
  test("agdAccTomo", "Displayed AGD Accuracy (Tomosynthesis)", "Dose", accuracy("mean({data.agd.tomoExp.agd})", agdTomo), { unit: "%", max: 20, applies: "{unit.dbt}", criteria: "Displayed AGD within 20 % of the computed AGD" }),
  test("agdCombo", "Total Average Glandular Dose (Combo Mode)", "Dose", `${comboConv} + ${comboTomo}`, { unit: "mGy", max: 3, applies: "{unit.dbt}", criteria: "Conventional + tomosynthesis AGD ≤ 3 mGy" }),
  test("agdAccCombo", "Displayed AGD Accuracy (Combo Mode)", "Dose", `max(${accuracy("{data.agd.combo.agd.1}", comboConv)}, ${accuracy("{data.agd.combo.agd.2}", comboTomo)})`, { unit: "%", max: 20, applies: "{unit.dbt}", criteria: "Displayed AGD of each part within 20 % of the computed AGD" }),
  test("beeReproCedm", "CEDM: BEE and AEC Reproducibility", "Dose", `max(${cov(leMr)}, ${cov("{data.agd.cedmLe.mas}")}, ${cov(heMr)}, ${cov("{data.agd.cedmHe.mas}")}) times 100`, { unit: "% COV", max: 5, applies: "{unit.cedm}", criteria: "COV of exposure and of mAs ≤ 0.05 at both energies" }),
  test("agdCedm", "Total Average Glandular Dose (CEDM)", "Dose", `${agdLe} + ${agdHe}`, { unit: "mGy", max: 3, applies: "{unit.cedm}", criteria: "Low + high energy AGD ≤ 3 mGy" }),
  test("agdAccCedm", "Displayed AGD Accuracy (CEDM)", "Dose", `max(${accuracy("mean({data.agd.cedmLe.agd})", agdLe)}, ${accuracy("mean({data.agd.cedmHe.agd})", agdHe)})`, { unit: "%", max: 25, applies: "{unit.cedm}", criteria: "Displayed AGD within 25 % of the computed AGD at both energies" }),
  test("outputRate", "Radiation Output Rate", "Dose", "{data.output.rate.rate.1}", { unit: "mR/s", decimals: 2, min: 230, criteria: "Exposure rate ≥ 230 mR/s", reference: "21 CFR 900.12(e)(5)(vii)" }),

  test("phantomConv", "Phantom Image Quality (Conventional)", "Image quality",
    "max(min({data.phantom.scores.fibers.1} - 5, {data.phantom.scores.specks.1} - 4, {data.phantom.scores.masses.1} - 4), min({data.phantom.scores.fibers.1} - 4.5, {data.phantom.scores.specks.1} - 4, {data.phantom.scores.masses.1} - 3.5))",
    { unit: "score margin", decimals: 1, min: 0, criteria: "At least 5 fibers, 4 speck groups, 4 masses (or 4.5, 4, 3.5)", reference: "ACR Mammography QC Manual" }),
  test("phantomTomo", "Phantom Image Quality (Tomosynthesis)", "Image quality",
    "min({data.phantom.scores.fibers.2} - 4, {data.phantom.scores.specks.2} - 3, {data.phantom.scores.masses.2} - 3)",
    { unit: "score margin", decimals: 1, min: 0.1, applies: "{unit.dbt}", criteria: "More than 4 fibers, 3 speck groups and 3 masses", reference: "Manufacturer QC manual" }),
  test("snr", "Signal-to-Noise Ratio", "Image quality", "{data.snr.meas.snr.3}", { unit: "SNR", min: 40, criteria: "SNR ≥ 40", reference: "Manufacturer QC manual" }),
  test("cnr", "Contrast-to-Noise Ratio", "Image quality", "{data.snr.meas.cnr.3}", { kind: "informational", unit: "CNR", criteria: "Value required for annual survey and equipment evaluation" }),
  test("cnrChange", "CNR Change from Baseline", "Image quality", "abs(({data.snr.meas.cnr.3} - {data.snr.baselineCnr}) / {data.snr.baselineCnr}) times 100", { unit: "%", max: 15, criteria: "CNR within ± 15 % of the baseline (N/A for equipment evaluation)" }),

  test("compression", "Compression", "Equipment evaluation", "max({data.mee.compression.miss})", { unit: "lb outside range", max: 0, criteria: "Automatic 25-45 lb; manual ≥ 25 lb (equipment evaluation only)", reference: "21 CFR 900.12(e)(5)(ix)" }),
  test("thicknessIndicator", "Compression Thickness Indicator", "Equipment evaluation", "{data.mee.thickness.miss.1}", { unit: "cm outside range", max: 0, criteria: "Within 3.5-4.5 cm on the flat field phantom (equipment evaluation only)" }),
  test("lightIllumination", "Collimator Light Illumination", "Equipment evaluation", "{data.mee.illumination}", { unit: "lux", decimals: 0, min: 160, criteria: "Average light field illumination ≥ 160 lux (equipment evaluation only)", reference: "21 CFR 1020.31(g)" }),
  test("geometryCal", "Geometry Calibration for Tomosynthesis", "Equipment evaluation", null, { kind: "checklist", items: ["Did the geometry calibration complete successfully?"], applies: "{unit.dbt}", criteria: "Equipment evaluation only" }),
  test("flatFieldCal", "Detector Flat Field Calibration", "Equipment evaluation", null, { kind: "checklist", items: ["Are the images free from foreign objects?", "Are the images free from artifacts other than non-uniformities?", "Are collimator blades not visible in the field of view?", "Did the gain calibration complete successfully?"], criteria: "Equipment evaluation only" }),
  test("printerQc", "DICOM Printer QC", "Equipment evaluation", null, { kind: "checklist", items: ["DICOM printer QC performed and within tolerance"], applies: "{unit.filmPrinter}", criteria: "Equipment evaluation only" }),
  test("techQc", "Evaluation of Technologist QC Program", "Technologist QC", null, { kind: "checklist", items: [
    "DICOM printer quality control (weekly, if applicable)", "Viewboxes and viewing conditions (weekly)", "Artifact evaluation (weekly)", "Signal-to-noise and contrast-to-noise measurements (weekly)",
    "Phantom image quality evaluation (weekly)", "Detector flat-field calibration (weekly)", "Compression thickness indicator (bi-weekly)", "Visual checklist (monthly)", "Repeat/reject analysis (quarterly)",
    "Compression (semi-annually)", "Geometry calibration, tomosynthesis option (semi-annually)", "Diagnostic review workstation QC (see the Mammography Monitors report)", "Mobile unit quality control (after every move, if applicable)"],
    criteria: "Every applicable item passes", reference: "Manufacturer QC manual; 21 CFR 900.12(d)" }),
  test("rws", "Diagnostic Review Workstation (RWS) QC", "Technologist QC", null, { kind: "checklist", items: ["Review workstation QC performed and within tolerance (details in the Mammography Monitors report)"], criteria: "Performed for every review workstation, on-site or off-site", reference: "Manufacturer QC manual; AAPM MPPG 17" }),
];

// Walkthroughs
const W = (purpose, ...steps) => ({ purpose, steps });
const walk = {
  assembly: W("Check the mechanical condition and safety of the unit.", "Work through the checklist with the unit powered and the compression device in use.", "Mark any item that fails and describe it in the comments."),
  lightFieldLR: W("Compare the light field with the x-ray field at the left and right edges.", "Place the attenuator and a ruler or film at the test height on the breast support.", "Enter the physical measurement of each edge in mm (the corrected value uses f(geom))."),
  lightFieldAC: W("Compare the light field with the x-ray field at the anterior and chest wall edges.", "Use the same exposure as for the left and right edges.", "Enter the physical measurement of each edge in mm."),
  irAlign: W("Check the x-ray field against the image receptor edges for each field size.", "Expose each collimation size and measure the deviation at each edge in mm.", "Edges are corrected with f(ERMF) and f(geom) and compared with the light field result."),
  irAlignTomo: W("Check the 18 x 29 tomosynthesis field against the image receptor.", "Expose the tomosynthesis field and measure the deviation at each edge in mm."),
  paddle: W("Check that the compression paddle does not appear in the image at the chest wall edge.", "Place the attenuator under each paddle and measure the preview distance in mm.", "Record whether the paddle edge is visible."),
  paddleSmart: W("Repeat the paddle alignment for SmartCurve paddles.", "Measure the flat and curved readings in mm for each SmartCurve paddle."),
  artifacts: W("Image the acrylic phantom in each configuration and look for artifacts.", "Use the technique listed for each row and view the image on the acquisition workstation.", "Answer Yes when an artifact is visible."),
  kvpAccuracy: W("Compare measured kVp with nominal at each station.", "Place the kV meter at the breast support and expose at each listed technique.", "At 28 kV, 29 kV (tomosynthesis) and 45 kV (CEDM) make four exposures; other stations need one."),
  kvpRepro: W("Check kVp reproducibility from the repeated exposures.", "Use the four exposures at 28 kV, 29 kV (tomosynthesis) and 45 kV (CEDM)."),
  hvl: W("Check beam quality at each target/filter.", "Measure HVL with the paddle in place for each listed technique.", "Enter the HVL in the settings table of each mode."),
  resolution: W("Measure the limiting spatial resolution with a bar pattern.", "Place the bar pattern on the breast support and read the highest resolved group in cycles/mm."),
  aecPerformance: W("Check AEC consistency over phantom thickness.", "Expose 2, 4, 6 and 8 cm of BR-12 with the AEC in the clinical mode.", "Enter the exposure index; the table applies the CNR correction factor."),
  aecTomo: W("Check the tomosynthesis AEC over phantom thickness.", "Expose 2, 4, 6 and 8 cm of BR-12 in tomosynthesis mode."),
  aecExpComp: W("Check the AEC exposure compensation steps.", "Expose 4 cm of BR-12 at -3 to +4 steps and three times at 0.", "Enter each exposure index."),
  outputRate: W("Measure the radiation output rate.", "Place the dosimeter 4.5 cm above the breast support, expose in a high-rate technique and record exposure and time."),
  phantomConv: W("Score the accreditation phantom image.", "Image the phantom, view it and count fibers, speck groups and masses after deductions."),
  phantomTomo: W("Score the phantom image in tomosynthesis mode.", "Find the best slice and count fibers, speck groups and masses after deductions."),
  snr: W("Measure signal-to-noise ratio on the phantom image.", "Measure mean and standard deviation of the background ROI."),
  cnr: W("Record the contrast-to-noise ratio of the current image.", "Measure the mean and standard deviation on the disk and in the background."),
  cnrChange: W("Compare today's CNR with the baseline.", "Enter the technologist's CNR baseline and the current measurement.", "When the baseline is being reset, mark this test not performed."),
  compression: W("Check the compression force.", "Use a compression scale and record the automatic and manual power drive force in lb."),
  thicknessIndicator: W("Check the compression thickness indicator.", "Compress a flat field phantom of known thickness and record the display."),
  lightIllumination: W("Measure the light field illumination.", "Measure with the light meter at the breast support."),
  geometryCal: W("Confirm the tomosynthesis geometry calibration.", "Run the calibration and confirm it completes."),
  flatFieldCal: W("Confirm the detector flat field calibration.", "Run the calibration and review the images."),
  printerQc: W("Check the DICOM printer QC.", "Review the printer test image and the technologist's printer QC."),
  techQc: W("Review the technologist's QC program.", "Review the QC records at the frequency stated for each item."),
  rws: W("Confirm review workstation QC was done.", "The detailed monitor tests belong to the Mammography (Monitor) report."),
};
for (const id of ["beeReproConv", "beeReproTomo", "beeReproCedm"]) walk[id] = W("Check exposure and mAs reproducibility.", "Make four exposures of the phantom in the clinical AEC mode and record mR, mAs and the displayed AGD.");
for (const id of ["agdConv", "agdTomo", "agdCombo", "agdCedm"]) walk[id] = W("Compute the average glandular dose from the measured exposure.", "Record the measured HVL and the exposure; the dose conversion factor comes from the manufacturer's table.");
for (const id of ["agdAccConv", "agdAccTomo", "agdAccCombo", "agdAccCedm"]) walk[id] = W("Compare the displayed AGD with the computed AGD.", "Enter the AGD displayed by the unit for each exposure.");
for (const t of tests) { const [purpose, steps] = [walk[t.id].purpose, walk[t.id].steps]; t.walkthrough = { purpose, steps }; }

const room = {
  equipment: ["Unfors X2 with MAM sensor", "Acrylic (PMMA) or BR-12 phantom, 2 to 8 cm", "Accreditation phantom", "Bar pattern", "Compression scale", "Light meter", "Attenuator and ruler"],
  generalNotes: ["Built from the practice's Hologic mammography template V21 (Jan 2026). The Siemens and GE make layers (and the SenoClaire model layer) carry those vendors' templates."],
  constants: [["cwScale", 0.964, "", "GE: AWS scale of the compression paddle measurement"], ["cwLimit", 6.6, "mm", "GE: compression paddle chest wall limit"]]
    .map(([id, value, unit, label]) => ({ id, value, unit, label })), pages, tests, overrides: [],
};
// Vendor layers. Hologic is the base; the GE and Siemens layers remove, patch and add tests and pages (see the README).
const K = { reading, calc, choice, fixed, test, W, base: { removeAll: () => [...tests.map((t) => ({ op: "remove", id: t.id })), ...pages.map((p) => ({ op: "removePage", id: p.id }))] } };
const { ge, seno } = geLayers(K);
room.overrides = [siemensLayer(K), ge, seno];
export { room, test, tests, pages, expTable, G, W, worstAbs, D, MQSA, cov, walk };

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  writeSuite({ dir: here, file: "mammo-room.olympus-suite.json", modality: "Mammography (Room)", name: "Mammography", description: "Annual mammography physics survey and equipment evaluation",
    changeNote: "From the practice's Hologic mammography template V21 (Jan 2026).", definition: room });
}
