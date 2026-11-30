// Builds the "Radiographic" test report templates that reproduce the printed pages of the practice's
// Radiographic V21 Excel template. Run: node build-report.mjs
// Writes radiographic.olympus-template.json and radiographic-portable.olympus-template.json (pictures embedded).
// The cover, header, footer, summary page and credentials page come from ../common/report-kit.mjs.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const D = "{data.technique";

const build = (portable) => {
  const k = reportKit({ dir: here, title: "X-Ray Physics Evaluation" });
  const { block, text, heading, columns, pageData, chart, results, performed, pageBreak } = k;
  const collimator = k.picture("collimator.png");
  const means = (p) => ["L", "C", "R"].map((s) => `mean({data.${p}.exposures.mr${s}})`).join(", ");
  const aecSection = (p, title, id) => [
    heading(title, 3, performed(id)),
    pageData(p, "setup", ["kvp | kVp", "sid | SID (in.)", "phantom | Phantom"], [], performed(id)),
    pageData(p, "exposures", ["#row | Exposure No.", "mrL | mR", "masL | mAs", "mrC | mR", "masC | mAs", "mrR | mR", "masR | mAs"],
      [" | 1", "Left AEC | 2", "Center AEC | 2", "Right AEC | 2"], performed(id), { }),
    chart(`${title.replace(" AEC", "")} Balance`, "numberLine",
      [`L | mean({data.${p}.exposures.mrL})`, `C | mean({data.${p}.exposures.mrC})`, `R | mean({data.${p}.exposures.mrR})`],
      { height: 70, lines: [`Min | 0.95 * mean(${means(p)})`, `Balanced | mean(${means(p)})`, `Max | 1.05 * mean(${means(p)})`] }, performed(id)),
  ];

  const eseChart = (id, title, row) => chart(title, "bar",
    [`Site ESD | | {test.${id}.result}`, `AD | | {data.ese.exams.ad.${row}}`, `DRL | | {data.ese.exams.drl.${row}}`], { yLabel: "mGy", height: 120 });

  const body = [...k.front(),
    // kVp and timer
    heading("kVp Accuracy and Reproducibility"),
    pageData("technique", "kvp", ["set | Indicated kVp", "m1 | 1", "m2 | 2", "m3 | 3", "m4 | 4", "avg | Mean", "err | % Error | %"],
      [" | 1", "Measured Voltage (kV) | 4", " | 2"]),
    chart("kVp Accuracy", "scatter", [`% Error | ${D}.kvp.set} | ${D}.kvp.err} | dashed`], { xLabel: "kVp", yLabel: "% Error", yMin: -10, yMax: 10 }),
    heading("Timer Accuracy and Reproducibility", 2, performed("timerRepro", "timerAccuracy")),
    pageData("technique", "time", ["set | Indicated Time (ms)", "m1 | 1", "m2 | 2", "m3 | 3", "m4 | 4", "avg | Mean", "err | % Error | %"],
      [" | 1", "Measured Exposure Time (ms) | 4", " | 2"], performed("timerAccuracy")),
    // No selectable time: the Excel prints N/A for the indicated time and % error, so only the readings are shown.
    pageData("technique", "time", ["m1 | 1", "m2 | 2", "m3 | 3", "m4 | 4", "avg | Mean"],
      ["Measured Exposure Time (ms) | 4", " | 1"], `${performed("timerRepro")} and not ${performed("timerAccuracy")}`),
    chart("Timer Accuracy", "scatter", [`% Error | ${D}.time.set} | ${D}.time.err} | dashed`],
      { xLabel: "Time (ms)", yLabel: "% Error", yMin: -10, yMax: 10 }, performed("timerAccuracy")),
    results("Generator"),
    pageBreak(),
    // Output and beam quality
    heading("kVp vs mR/mAs"),
    pageData("technique", "output", ["kvp | kVp", "mas | mAs", "avg | Measured Exposure (mR)", "mrPerMas | mR/mAs"]),
    chart("kVp vs. mR/mAs", "scatter", [`mR/mAs | ${D}.output.kvp} | ${D}.output.mrPerMas} | points+fit`], { xLabel: "kVp", yLabel: "mR/mAs" }),
    heading("Half-Value Layer (Beam Quality)"),
    pageData("technique", "hvl", ["kvp | kVp", "hvl | Measured HVL (mm Al)", "req | Pass Criteria (mm Al)"]),
    chart("HVL vs. kVp", "line", [`Measured HVL | ${D}.hvl.kvp} | ${D}.hvl.hvl} | dashed`, `Minimum Allowed | ${D}.hvl.kvp} | ${D}.hvl.req} | dashed`],
      { xLabel: "kVp", yLabel: "mm Al" }),
    results("Beam quality"),
    pageBreak(),
    // Linearity and reproducibility
    heading("Exposure Linearity", 2, performed("linearity")),
    pageData("linearity", "steps", ["#row | Focal Spot", "mas | mAs", "mr | Measured Exposure (mR)", "mrPerMas | mR/mAs"], [], performed("linearity")),
    chart("Exposure Linearity", "scatter", ["mR/mAs | {data.linearity.steps.mas} | {data.linearity.steps.mrPerMas} | points"],
      { xLabel: "mAs", yLabel: "mR/mAs", lines: ["Allowable Range | 1.1 * mean({data.linearity.steps.mrPerMas}) | dashed",
        "Allowable Range | 0.9 * mean({data.linearity.steps.mrPerMas}) | dashed"] }, performed("linearity")),
    heading("Exposure Reproducibility"),
    results("Output"),
    pageBreak(),
    // AEC (rooms only)
    ...(portable ? [] : [
    heading("AEC Reproducibility and Balance", 2, performed("tableAecBalance", "wallAecBalance")),
    ...aecSection("aecTable", "Table AEC", "tableAecBalance"),
    ...aecSection("aecWall", "Wall AEC", "wallAecBalance"),
    results("AEC", performed("tableAecBalance", "wallAecBalance")),
    block("pageBreak", {}, performed("tableAecBalance", "wallAecBalance")),
    ]),
    // ESE
    heading("Entrance Skin Exposure (ESE)", 2, performed("ese")),
    text("The entrance skin exposure (ESE) is defined as the radiation exposure to the patient at the point where the X-Ray beam is "
      + "incident on the skin. The entrance skin dose (ESD) is the attributable skin dose to the ESE. Achievable Doses (AD) are dose "
      + "benchmarks defined by the National Council on Radiation Protection and Measurements (NCRP), which represents the median dose "
      + "(50th percentile) for a specific anatomic exam. Diagnostic Reference Levels (DRLs) defined by the International Commission on "
      + "Radiological Protection (ICRP) represent the 75th percentile dose. The specific purpose of ADs and DRLs is to provide "
      + "benchmarks for comparison, not to define maximum or minimum dose limits.", "caption"),
    pageData("ese", "exams", ["#row | Exam", "kvp | kVp", "mas | mAs", "sid | SID | in.", "sdd | SDD | in.", "ad | AD* | mGy", "drl | DRL* | mGy"], [], performed("ese")),
    results("Patient dose", performed("ese")),
    columns([1, 1, 1], [eseChart("eseLumbar", "Lumbar Spine (A/P)", 1)], [eseChart("eseChest", "Chest (P/A)", 2)], [eseChart("eseAbdomen", "Abdomen (A/P)", 3)]),
    text("*Achievable Doses defined in NCRP 172. Diagnostic Reference Levels defined in ICRP 135.", "caption"),
    pageBreak(),
    // Collimator
    heading("Collimator", 2, performed("fieldIndicator", "fieldAlignment", "lightBrightness")),
    columns([3, 2],
      [heading("Light Field vs. Numerical Field Size Indicator", 3, performed("fieldIndicator")),
       pageData("collimator", "indicator", ["#row | Light Field Size", "indicated | Indicated", "measured | Measured", "error | Error | in."], [], performed("fieldIndicator")),
       heading("Light Field Brightness", 3, performed("lightBrightness")),
       pageData("collimator", "lux", ["#row | Light Field Area", "lux | Brightness | Lux"], [], performed("lightBrightness")),
       heading("Light Field vs X-ray Field Alignment", 3, performed("fieldAlignment")),
       pageData("collimator", "edges", ["#row | X-Ray Field Alignment", "offset | Measured | in."], [], performed("fieldAlignment"))],
      [block("image", { image: collimator, width: 190, align: "center" }, performed("fieldIndicator", "fieldAlignment", "lightBrightness"))]),
    results("Collimator", performed("fieldIndicator", "fieldAlignment", "lightBrightness")),
    ...k.back()];
  return { k, body };
};

for (const [file, name, scope, portable] of [["radiographic.olympus-template.json", "Radiographic", "X-Ray (Room)", false],
  ["radiographic-portable.olympus-template.json", "Radiographic (Portable)", "X-Ray (Portable)", true]]) {
  const { k, body } = build(portable);
  k.writeTemplate({ file, name, scope, body, description: "Matches the practice's Radiographic V21 Excel report pages.",
    changeNote: "From the practice's Radiographic V21 Excel template." });
}
