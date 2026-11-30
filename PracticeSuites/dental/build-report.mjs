// Builds the "Dental (Intraoral)" test report template that reproduces the printed pages of the practice's dental Excel templates
// (Dexcowin V2, KaVo V1, MidmarkProgeny V1). Run: node build-report.mjs
// Writes dental-intraoral.olympus-template.json. The panoramic and CBCT templates are built by build-report-panoramic.mjs and
// build-report-cbct.mjs. The cover, header, footer, summary page and credentials page come from ../common/report-kit.mjs.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const D = "{data.technique";

const k = reportKit({ dir: here, title: "Dental Physics Evaluation" });
const { heading, pageData, pageCells, chart, results, performed } = k;
const STAT = ["set | Indicated kVp", "m1 | 1", "m2 | 2", "m3 | 3", "m4 | 4", "avg | Mean", "err | % Error | %", "ok | Pass / Fail"];
const GROUP = [" | 1", "Measured Voltage (kV) | 4", " | 3"];
/** A section's Comments box (the one-row comments table on the section's input page); nothing prints when it is empty. */
const comments = (item, when = null) => k.block("notes", { title: "Comments", source: "page", pageItem: item, style: "practice", hideWhenEmpty: true }, when);
const body = [...k.front(),
  // kVp and timer (the Excel prints both, and the HVL below them, on one page)
  heading("kVp Accuracy and Reproducibility"),
  pageData("technique", "kvp", STAT, GROUP),
  pageCells("technique", ["kcov | COV at the Repeated Station (Station 2) | %"], null, { cellLayout: "row" }),
  chart("kVp Accuracy", "scatter", [`% Error | ${D}.kvp.set} | ${D}.kvp.err} | dashed`], { xLabel: "kVp", yLabel: "% Error", yMin: -10, yMax: 10, height: 80 }),
  // The Excel's heading and table change with the Timer control? switch: no selectable time prints readings only.
  heading("Timer Accuracy and Reproducibility", 2, performed("timerAccuracy")),
  heading("Timer Reproducibility", 2, `${performed("timerRepro")} and not ${performed("timerAccuracy")}`),
  pageData("technique", "time", ["set | Indicated Time (ms)", "m1 | 1", "m2 | 2", "m3 | 3", "m4 | 4", "avg | Mean", "err | % Error | %", "ok | Pass / Fail"],
    [" | 1", "Measured Exposure Time (ms) | 4", " | 3"], performed("timerAccuracy")),
  pageData("technique", "time", ["m1 | 1", "m2 | 2", "m3 | 3", "m4 | 4", "avg | Mean"],
    ["Measured Exposure Time (ms) | 4", " | 1"], `${performed("timerRepro")} and not ${performed("timerAccuracy")}`),
  pageCells("technique", ["tcov | COV at the Repeated Station | %"], performed("timerRepro"), { cellLayout: "row" }),
  chart("Timer Accuracy", "scatter", [`% Error | ${D}.time.set} | ${D}.time.err} | dashed`],
    { xLabel: "Time (ms)", yLabel: "% Error", yMin: -10, yMax: 10, height: 80 }, performed("timerAccuracy")),
  results("Generator"),
  comments("technique.commentsKvp.text"),
  comments("technique.commentsTime.text", performed("timerRepro")),
  // Beam quality
  heading("Half-Value Layer (Beam Quality)"),
  pageData("technique", "hvl", ["kvp | kVp", "hvl | Measured HVL (mm Al)", "req | Pass Criteria (mm Al)", "margin | Margin (mm Al)", "ok | Pass / Fail"]),
  chart("HVL vs. kVp", "line", [`Measured HVL | ${D}.hvl.kvp} | ${D}.hvl.hvl} | dashed`, `Minimum Allowed | ${D}.hvl.kvp} | ${D}.hvl.req} | dashed`],
    { xLabel: "kVp", yLabel: "mm Al", height: 80 }),
  results("Beam quality"),
  comments("technique.commentsHvl.text"),
  // Linearity and reproducibility
  heading("Exposure Linearity", 2, performed("linearity")),
  pageCells("linearity", ["kvp | kVp | kV"], performed("linearity"), { cellLayout: "row" }),
  pageData("linearity", "steps", ["#row | Focal Spot", "mas | mAs", "mr | Measured Exposure (mR)", "mrPerMas | mR/mAs"], [], performed("linearity")),
  pageCells("linearity", ["n | No. of mAs Stations", "avg | Average mR/mAs", "lo | Lowest mR/mAs", "hi | Highest mR/mAs", "allowLo | Allowable Minimum", "allowHi | Allowable Maximum"], performed("linearity"), { cellLayout: "row" }),
  chart("Exposure Linearity", "scatter", ["mR/mAs | {data.linearity.steps.mas} | {data.linearity.steps.mrPerMas} | points"],
    { xLabel: "mAs", yLabel: "mR/mAs", height: 80, lines: ["Allowable Range | 1.1 * mean({data.linearity.steps.mrPerMas}) | dashed",
      "Allowable Range | 0.9 * mean({data.linearity.steps.mrPerMas}) | dashed"] }, performed("linearity")),
  comments("linearity.comments.text", performed("linearity")),
  heading("Exposure Reproducibility"),
  pageCells("technique", ["mas | mAs | mAs", "rkvp | kVp | kV", "rms | Time | ms"], null, { cellLayout: "row" }),
  pageData("technique", "repro", ["#row | Exposure No.", "mr | Measured Exposure (mR)"]),
  pageCells("technique", ["ravg | Average | mR", "rsd | SD | mR", "rcov | COV | %"], null, { cellLayout: "row" }),
  pageData("technique", "variability", ["#row | Check", "answer | Pass / Fail"], [], null, { skipUnusedRows: false }),
  results("Output"),
  comments("technique.commentsRepro.text"),

  ...k.back()];

k.writeTemplate({ file: "dental-intraoral.olympus-template.json", name: "Dental (Intraoral)", scope: "Dental (Intraoral)", body,
  description: "Matches the practice's dental Excel report pages (Dexcowin V2, KaVo V1, MidmarkProgeny V1).",
  changeNote: "From the practice's dental Excel templates." });
