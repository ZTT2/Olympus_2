// Builds the "Dental (Panoramic)" test report template from the practice's Panorex annual survey form (Alaska Medical Center
// past report Panorex-24.pdf): the State of Alaska dental unit evaluation and the exposure values per setting.
// Run: node build-report-panoramic.mjs. The cover, header, footer, summary page and credentials page come from ../common/report-kit.mjs.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const k = reportKit({ dir: here, title: "Dental Physics Evaluation" });
const { heading, pageData, pageCells, chart, results, performed } = k;
const D = "{data.technique";
const STATEMENT = "The following dental unit evaluation, performance testing and exposure measurements were performed in accordance with applicable state radiation control regulations.";

const body = [...k.front({ statement: STATEMENT }),
  heading("Dental Unit Evaluation"),
  pageData("regulatory", "items", ["#row | Item", "answer | Yes / No / N/A"], [], null, { skipUnusedRows: false }),
  pageData("regulatory", "filtration", ["kvRange | Total Filtration: Equipment kVp Range"], [], null, { skipUnusedRows: false }),
  results("Regulatory"),
  heading("Exposure Values"),
  pageData("exposure", "program", ["name | Program"], [], null, { skipUnusedRows: false }),
  pageData("exposure", "settings", ["#row | Setting", "kvp | kVp | kV", "ma | mA | mA", "time | Time | s", "eak | EAK | mR"]),
  results("Exposure values"),
  heading("kVp Accuracy and Reproducibility"),
  pageData("technique", "kvp", ["set | Indicated kVp", "m1 | 1", "m2 | 2", "m3 | 3", "m4 | 4", "avg | Mean", "err | % Error | %", "ok | Pass / Fail"], [" | 1", "Measured Voltage (kV) | 4", " | 3"]),
  pageCells("technique", ["kcov | COV at the Repeated Station (Station 2) | %"], null, { cellLayout: "row" }),
  chart("kVp Accuracy", "scatter", [`% Error | ${D}.kvp.set} | ${D}.kvp.err} | dashed`], { xLabel: "kVp", yLabel: "% Error", yMin: -10, yMax: 10, height: 80 }),
  heading("Timer Accuracy and Reproducibility", 2, performed("timerAccuracy")),
  heading("Timer Reproducibility", 2, `${performed("timerRepro")} and not ${performed("timerAccuracy")}`),
  pageData("technique", "time", ["set | Indicated Time (s)", "m1 | 1", "m2 | 2", "m3 | 3", "m4 | 4", "avg | Mean", "err | % Error | %", "ok | Pass / Fail"],
    [" | 1", "Measured Exposure Time (s) | 4", " | 3"], performed("timerAccuracy")),
  pageData("technique", "time", ["m1 | 1", "m2 | 2", "m3 | 3", "m4 | 4", "avg | Mean"],
    ["Measured Exposure Time (s) | 4", " | 1"], `${performed("timerRepro")} and not ${performed("timerAccuracy")}`),
  pageCells("technique", ["tcov | COV at the Repeated Station | %"], performed("timerRepro"), { cellLayout: "row" }),
  chart("Timer Accuracy", "scatter", [`% Error | ${D}.time.set} | ${D}.time.err} | dashed`],
    { xLabel: "Time (s)", yLabel: "% Error", yMin: -10, yMax: 10, height: 80 }, performed("timerAccuracy")),
  results("Generator"),
  heading("Half-Value Layer (Beam Quality)"),
  pageData("technique", "hvl", ["kvp | kVp", "hvl | Measured HVL (mm Al)", "req | Pass Criteria (mm Al)", "margin | Margin (mm Al)", "ok | Pass / Fail"]),
  chart("HVL vs. kVp", "line", [`Measured HVL | ${D}.hvl.kvp} | ${D}.hvl.hvl} | dashed`, `Minimum Allowed | ${D}.hvl.kvp} | ${D}.hvl.req} | dashed`],
    { xLabel: "kVp", yLabel: "mm Al", height: 80 }),
  results("Beam quality"),
  heading("Exposure Reproducibility"),
  pageCells("technique", ["mas | mAs | mAs", "rkvp | kVp | kV", "rtime | Time | s"], null, { cellLayout: "row" }),
  pageData("technique", "repro", ["#row | Exposure No.", "mr | Measured Exposure (mR)"]),
  pageCells("technique", ["ravg | Average | mR", "rsd | SD | mR", "rcov | COV | %"], null, { cellLayout: "row" }),
  results("Output"),
  heading("Patient Dose"),
  pageData("dose", "values", ["#row | No.", "program | Program", "kvp | kVp | kV", "dap | DAP (KAP) | mGy cm2", "slit | Exposure at the Secondary Slit | mR"]),
  results("Patient dose"),
  ...k.back()];

k.writeTemplate({ file: "dental-panoramic.olympus-template.json", name: "Dental (Panoramic)", scope: "Dental (Panoramic)", body,
  description: "Matches the practice's Panorex annual survey form (State of Alaska dental unit evaluation and exposure values) with the kV, timer, HVL, reproducibility and patient-dose sections the practice added.",
  changeNote: "From the practice's Panorex annual survey form." });
