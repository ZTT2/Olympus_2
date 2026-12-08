// Builds the "Ultrasound" test report template that reproduces the printed pages of the practice's Ultrasound V5 (Aug 2026)
// Excel template. Run: node build-report.mjs   Writes ultrasound.olympus-template.json.
// The cover, header, footer, summary page and credentials page come from ../common/report-kit.mjs.
//
// The Excel prints one block per transducer (up to 12); the template hides the unused blocks. So does this one: each block's
// tables print one row (the page data block's "row"), and a row that was not used prints nothing.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const k = reportKit({ dir: here, title: "Ultrasound Physics Evaluation" });
const { text, heading, pageData, pageCells, chart, results, pageBreak, columns } = k;

const notes = (page, table) => k.block("notes", { title: "Comments", source: "page", pageItem: `${page}.${table}.text`, style: "practice", hideWhenEmpty: true });
const inv = (cols, group = []) => pageData("transducers", "inventory", ["#row | No.", "model | Transducer Model", ...cols], group);
// One transducer's block: its inventory line under a "Transducer n" title, then its evaluation tables (row n of each table).
const one = (n) => {
  const row = { row: n, hideWhenEmpty: true };
  const inv1 = (cols, extra = {}) => pageData("transducers", "inventory", cols, [], null, { ...row, ...extra });
  const ev1 = (cols, group = []) => pageData("transducers", "eval", cols, group, null, row);
  return [
    inv1(["model | Transducer Model", "array | Array Type", "serial | Serial No.", "setting | Exam Setting", "freq | Default Frequency", "gain | Gain",
      "ti | Thermal Index", "mi | Mech. Index"], { title: `Transducer ${n}` }),
    ev1(["uniformity | Uniformity", "artifacts | Artifacts Observed", "mech | Mechanical Inspection", "dop | Depth of Penetration | cm", "ringDown | Ring Down | mm"],
      ["Uniformity and Artifact Evaluation | 3", "Transducer Sensitivity | 2"]),
    ev1(["horizT | Horizontal Target | cm", "horizM | Horizontal Measured | cm", "errH | Horizontal Error (%) | %",
      "vertT | Vertical Target | cm", "vertM | Vertical Measured | cm", "errV | Vertical Error (%) | %", "geo | Within Limit"], ["Geometric Accuracy | 7"]),
    ev1(["axial | Vertical Cyst Diameter | mm", "lateral | Horizontal Cyst Diameter | mm", "targets | 1 mm Targets Observed?",
      "grayscale | -6, -3, 3, 6 dB Targets Observed?", "rc | All Targets Observed"], ["Resolution & Contrast | 5"]),
    inv1(["sens | System Sensitivity Pass/Fail", "res | Spatial Resolution Pass/Fail", "overall | Transducer Pass/Fail"]),
  ];
};

// The Excel's summary sentence and unit panel rows (USAP number).
const body = [...k.front({
    statement: "The following performance testing and reviews were performed in accordance with American College of Radiology (ACR) Ultrasound Accreditation Program Testing Instructions.",
    unitRows: [{ label: "USAP No.", value: "{unit.usapNumber}" }],
    // The Excel's summary prints the transducer tests as sub-rows of Transducer Evaluation.
    indent: ["allEvaluated", "uniformity", "sensitivity", "geometric", "contrast", "spatialResolution"] }),
  // Inventory and mechanical inspection
  heading("Transducer Inventory and Summary"),
  inv(["array | Array Type", "serial | Serial No.", "setting | Exam Setting", "overall | Pass/Fail", "comments | Comments"]),
  notes("transducers", "inventoryComments"),
  heading("Ultrasound System Mechanical Inspection"),
  text("Power cord: no visible cracks, discoloration, or damage to the cable and plug. Controls: no dirty or broken switches or knobs, no burned out "
    + "lights. Wheels and wheel locks: all wheels rotate freely, the unit is easy to maneuver, and the wheels and wheel locks are seated securely. "
    + "Scanner housing: in good repair, with no dents or other cosmetic damage that indicates possible damage to internal electronics.", "caption"),
  pageData("inspection", "items", ["#row | System Component", "answer | Pass/Fail", "comment | Comments"], [], null, { skipUnusedRows: false }),
  results("Mechanical inspection"),
  // Transducer evaluation (follows the inspection on the same page: the Excel's sheets are short, ours are one table per column group)
  heading("Transducer Evaluation"),
  ...Array.from({ length: 12 }, (_, i) => one(i + 1)).flat(),
  notes("transducers", "evalComments"),
  results("Transducers"),
  pageBreak(),
  // Image display: one page, as the Excel's Monitor sheet (SMPTE table with the chart beside it, visual assessment and uniformity side by side)
  heading("Image Display"),
  columns([1, 1],
    [pageData("monitor", "steps", ["step | SMPTE Steps | %", "lum | Measured Luminance (Cd/m2)"]),
     pageCells("monitor", ["lmax | Max. Luminance | Cd/m2", "lmin | Min. Luminance | Cd/m2", "lumOk | Within Limits"], null, { cellLayout: "column" })],
    [chart("Luminance Response Curve", "line", ["Measured | {data.monitor.steps.step} | {data.monitor.steps.lum} | line"],
      { xLabel: "SMPTE Pattern Luminance Steps", yLabel: "Cd/m2" })]),
  columns([1, 1],
    [pageData("monitor", "visual", ["#row | Visual Assessment", "answer | Pass / Fail"], [], null, { skipUnusedRows: false })],
    [heading("Luminance Uniformity", 3),
     pageData("monitor", "uniformity", ["#row | Pattern", "lum | Measured Luminance (Cd/m2)"], [], null, { skipUnusedRows: false }),
     pageCells("monitor", ["umax | Lmax | Cd/m2", "umin | Lmin | Cd/m2", "deviation | % Deviation | %", "uniOk | Within Limit"], null, { cellLayout: "column" })]),
  notes("monitor", "comments"),
  results("Image display"),
  ...k.back()];

k.writeTemplate({ file: "ultrasound.olympus-template.json", name: "Ultrasound", scope: "Ultrasound", body,
  description: "Matches the practice's Ultrasound V5 Excel report pages.", changeNote: "From the practice's Ultrasound template V5." });
