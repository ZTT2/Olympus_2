// Builds the "Dental" test report template that reproduces the printed pages of the practice's dental Excel templates
// (Dexcowin V2, KaVo V1, MidmarkProgeny V1). Run: node build-report.mjs
// Writes dental-intraoral.olympus-template.json, dental-panoramic.olympus-template.json and dental-cbct.olympus-template.json.
// The cover, header, footer, summary page and credentials page come from ../common/report-kit.mjs.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const D = "{data.technique";

const build = () => {
  const k = reportKit({ dir: here, title: "Dental Physics Evaluation" });
  const { heading, pageData, pageCells, chart, results, performed, pageBreak } = k;
  const body = [...k.front(),
    // kVp and timer
    heading("kVp Accuracy and Reproducibility"),
    pageData("technique", "kvp", ["set | Indicated kVp", "m1 | 1", "m2 | 2", "m3 | 3", "m4 | 4", "avg | Mean", "err | % Error | %"],
      [" | 1", "Measured Voltage (kV) | 4", " | 2"]),
    chart("kVp Accuracy", "scatter", [`% Error | ${D}.kvp.set} | ${D}.kvp.err} | dashed`], { xLabel: "kVp", yLabel: "% Error", yMin: -10, yMax: 10 }),
    // The Excel's heading and table change with the Timer control? switch: no selectable time prints readings only.
    heading("Timer Accuracy and Reproducibility", 2, performed("timerAccuracy")),
    heading("Timer Reproducibility", 2, `${performed("timerRepro")} and not ${performed("timerAccuracy")}`),
    pageData("technique", "time", ["set | Indicated Time (ms)", "m1 | 1", "m2 | 2", "m3 | 3", "m4 | 4", "avg | Mean", "err | % Error | %"],
      [" | 1", "Measured Exposure Time (ms) | 4", " | 2"], performed("timerAccuracy")),
    pageData("technique", "time", ["m1 | 1", "m2 | 2", "m3 | 3", "m4 | 4", "avg | Mean"],
      ["Measured Exposure Time (ms) | 4", " | 1"], `${performed("timerRepro")} and not ${performed("timerAccuracy")}`),
    chart("Timer Accuracy", "scatter", [`% Error | ${D}.time.set} | ${D}.time.err} | dashed`],
      { xLabel: "Time (ms)", yLabel: "% Error", yMin: -10, yMax: 10 }, performed("timerAccuracy")),
    results("Generator"),
    pageBreak(),
    // Beam quality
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
    pageCells("technique", ["mas | mAs | mAs"], null, { cellLayout: "row" }),
    pageData("technique", "repro", ["#row | Exposure No.", "mr | Measured Exposure (mR)"]),
    results("Output"),
    ...k.back()];
  return { k, body };
};

for (const [file, name, scope] of [["dental-intraoral.olympus-template.json", "Dental (Intraoral)", "Dental (Intraoral)"],
  ["dental-panoramic.olympus-template.json", "Dental (Panoramic)", "Dental (Panoramic)"],
  ["dental-cbct.olympus-template.json", "Dental (CBCT)", "Dental (CBCT)"]]) {
  const { k, body } = build();
  k.writeTemplate({ file, name, scope, body, description: "Matches the practice's dental Excel report pages (Dexcowin V2, KaVo V1, MidmarkProgeny V1).",
    changeNote: "From the practice's dental Excel templates." });
}
