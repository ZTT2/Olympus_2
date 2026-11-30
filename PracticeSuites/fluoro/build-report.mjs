// Builds the "Fluoroscopic" test report templates that reproduce the printed pages of the practice's Fluoroscopic V11 (room, C-arm,
// cath lab) and Mini C-Arm V6 Excel templates. Run: node build-report.mjs
// Writes fluoro-room / fluoro-c-arm / fluoro-cath-lab / fluoro-mini-c-arm .olympus-template.json (pictures embedded).
// The cover, header, footer, summary page and credentials page come from ../common/report-kit.mjs.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const NOTIFY = "In fluoroscopy, notification values are used as benchmarks for fluoroscopy users to be aware of potential adverse radiation effects. "
  + "Longer and more complex fluoroscopy procedures have a high chance of producing tissue reactions in patients at the irradiated area. These "
  + "notification values are typically set at 2 Gy, 5 Gy and 15 Gy of exposure, where 2 Gy is the threshold at which skin erythema may occur and "
  + "at 15 Gy erythema can progress into deep lesions and necrosis, for which long term recovery and surgical intervention may be required. The "
  + "estimated time to reach these notification values based upon average measured patient exposure rates below. These times may vary according "
  + "to patient thickness and variation of fluoroscopy acquisition settings.";

const build = (mini) => {
  const k = reportKit({ dir: here, title: "X-Ray Physics Evaluation" });
  const { block, text, heading, columns, pageData, chart, results, performed, pageBreak, image } = k;
  const cur = mini ? "µA" : "mA";
  const rateUnit = "mGy/min";
  const notify = (title, row, when) => chart(title, "bar",
    [2, 5, 15].map((gy) => `${gy} Gy | | ${gy * 1000} / {data.dose.rates.meas.${row}}`), { yLabel: "min", height: 110 }, when);

  const body = [...k.front(),
    // Checklists
    heading("General Fluoroscopic Requirements Checklist"),
    pageData("checklists", "general", ["#row | Description", "answer | Pass / Fail"], [], null, { skipUnusedRows: false }),
    heading("Physical and Mechanical Checklist"),
    pageData("checklists", "physical", ["category | Category", "#row | Checklist Item", "answer | Pass / Fail"], [], null, { skipUnusedRows: false }),
    pageBreak(),
    // kVp accuracy and output
    heading("kVp Accuracy"),
    pageData("generator", "stations", ["set | kVp", "meas | Measured kVp", "err | % Error | %"]),
    results("Generator"),
    chart("kVp Accuracy", "scatter", ["% Error | {data.generator.stations.set} | {data.generator.stations.err} | dashed"],
      { xLabel: "kVp", yLabel: "% Error", yMin: -10, yMax: 10 }),
    heading(`kVp vs. (mR/min)/${cur}`),
    pageData("generator", "output", ["set | kVp", `cur | ${cur}`, "rate | Measured mR/min", "rpm | (mR/min)/" + cur]),
    chart(`kVp vs. (mR/min)/${cur}`, "scatter", [`(mR/min)/${cur} | {data.generator.output.set} | {data.generator.output.rpm} | points+fit`],
      { xLabel: "kVp", yLabel: `(mR/min)/${cur}` }),
    pageBreak(),
    // HVL
    heading("Half-Value Layer (Beam Quality)"),
    pageData("generator", "hvl", ["set | kVp", "hvl | HVL (mm Al)", "req | Pass Criteria (mm Al)"]),
    chart("HVL vs. kVp", "line", ["Measured HVL | {data.generator.hvl.set} | {data.generator.hvl.hvl} | dashed",
      "Minimum Allowed | {data.generator.hvl.set} | {data.generator.hvl.req} | dashed"], { xLabel: "kVp", yLabel: "mm Al" }),
    pageBreak(),
    // ESE
    heading("Entrance Skin Exposure (ESE)", 2, performed("ese")),
    columns([1, 1],
      [text("Phantom: 7\" x 7\" Al Blocks\nAdult thickness 4.5 cm; child thickness 2.25 cm", "body")],
      [pageData("dose", "setup", ["protocol | Site Protocol", "irp | IRP", "frameRate | Frame Rate", "fps | Pulse Rate | fps"], [], performed("ese"), { skipUnusedRows: false })]),
    pageData("dose", "rates", mini
      ? ["mode | Mode", "phantom | Phantom", "field | Field", "kvp | kVp", `cur | ${cur}`, `meas | Unfors ${rateUnit}`, `disp | Displayed ${rateUnit}`, "err | % Error | %"]
      : ["mode | Mode", "phantom | Phantom", "field | Field", "kvp | kVp", `cur | ${cur}`, `meas | Measured ${rateUnit}`, `disp | Displayed ${rateUnit}`, "err | % Error | %"],
      [], performed("ese")),
    results("Dose rate", performed("ese")),
    chart("ESE Rate Comparison", "bar",
      [`Normal | | {data.dose.rates.meas.1}`, ...(mini ? [] : [`HLC/Boost | | {data.dose.rates.meas.6}`, `Cine | | {data.dose.rates.meas.7}`])],
      { yLabel: rateUnit, height: 110 }, performed("ese")),
    pageBreak(performed("ese")),
    // Notification values
    heading("Estimated Time to Notification Values", 2, performed("ese")),
    text(NOTIFY, "caption"),
    columns([1, 2],
      [image("body-outline.png", 70, {}, performed("ese"))],
      [notify("Normal", 1, performed("ese")),
       ...(mini ? [] : [notify("HLC/Boost", 6, performed("maxRateHlc")), notify("Cine", 7, "{unit.cine}")])]),
    pageBreak(),
    // Maximum exposure rate
    heading("Maximum Exposure Rate"),
    text("Phantom details: 10\" x " + (mini ? "12\"" : "12\"") + " Pb, 1.58 mm", "body"),
    pageData("maxRate", "rates", ["#row | Mode", "disp | Displayed mGy/min", "kvp | kVp", `cur | ${cur}`, "meas | Measured Max R/min"]),
    results("Maximum exposure rate"),
    chart("Maximum Exposure Rate", "bar",
      [`Normal | | {data.maxRate.rates.meas.1}`, ...(mini ? [] : [`HLC/Boost | | {data.maxRate.rates.meas.2}`])],
      { yLabel: "Exposure Rate (R/min)", height: 110, lines: ["Maximum Allowed | " + (mini ? "10" : "20") + " | dashed"] }),
    pageBreak(),
    // Image quality
    heading("Image Quality"),
    heading("High Contrast Resolution", 3),
    pageData("imageQuality", "highContrast", ["mode | Mode", "field | Field", "kvp | kVp", `cur | ${cur}`, "mesh | Observed Mesh"]),
    heading("Low Contrast Resolution", 3),
    pageData("imageQuality", "lowContrast", ["mode | Mode", "field | Field", "kvp | kVp", `cur | ${cur}`, "contrast | % Contrast | %", "target | Smallest Visible Target | mm"]),
    heading("Artifact and Qualitative Evaluation", 3),
    pageData("imageQuality", "artifacts", ["#row | Artifact and Qualitative Evaluation", "answer | "], [], null, { skipUnusedRows: false }),
    results("Image quality"),
    columns([1, 1],
      [chart("High Contrast Resolution", "scatter", ["Max Resolution | {data.imageQuality.history.year} | {data.imageQuality.history.high} | points"], { xLabel: "Year", yLabel: "Max Resolution (wires/inch)" })],
      [chart("Low Contrast Resolution", "scatter", ["Smallest Visible Target | {data.imageQuality.history.year} | {data.imageQuality.history.low} | points"], { xLabel: "Year", yLabel: "Smallest Visible Target (mm)" })]),
    ...(mini ? [] : [
      pageBreak(performed("hcIq3d")),
      heading("Image Quality - 3D", 2, performed("hcIq3d")),
      heading("High Contrast Resolution", 3, performed("hcIq3d")),
      pageData("iq3dHigh", "highContrast", ["#row | Mode", "field | Field", "kvp | kVp", "cur | mA", "group | Observed Line Pair Group"], [], performed("hcIq3d")),
      heading("Low Contrast Resolution", 3, performed("hcIq3d")),
      pageData("iq3dLow", "lowContrast", ["#row | Mode", "field | Field", "kvp | kVp", "cur | mA", "distinguishable | Targets Distinguishable?"], [], performed("hcIq3d")),
      heading("Artifact and Qualitative Evaluation", 3, performed("hcIq3d")),
      pageData("iq3dArtifacts", "artifacts", ["#row | Artifact and Qualitative Evaluation", "answer | "], [], performed("hcIq3d"), { skipUnusedRows: false }),
      results("Image quality 3D", performed("hcIq3d")),
    ]),
    ...k.back()];
  return { k, body };
};

for (const [file, name, scope, mini] of [
  ["fluoro-room.olympus-template.json", "Fluoroscopic", "Fluoroscopy (Room)", false],
  ["fluoro-c-arm.olympus-template.json", "Fluoroscopic (C-Arm)", "Fluoroscopy (C-Arm)", false],
  ["fluoro-cath-lab.olympus-template.json", "Fluoroscopic (Cath Lab)", "Fluoroscopy (Cath Lab)", false],
  ["fluoro-mini-c-arm.olympus-template.json", "Fluoroscopic (Mini C-Arm)", "Fluoroscopy (Mini C-Arm)", true]]) {
  const { k, body } = build(mini);
  k.writeTemplate({ file, name, scope, body,
    description: mini ? "Matches the practice's Fluoroscopic Mini C-Arm V6 Excel report pages." : "Matches the practice's Fluoroscopic V11 Excel report pages.",
    changeNote: mini ? "From the practice's Fluoroscopic Mini C-Arm template V6." : "From the practice's Fluoroscopic template V11." });
}
