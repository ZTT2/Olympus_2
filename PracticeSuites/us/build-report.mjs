// Builds the "Ultrasound" test report template that reproduces the printed pages of the practice's Ultrasound V5 (Aug 2026)
// Excel template. Run: node build-report.mjs   Writes ultrasound.olympus-template.json.
// The cover, header, footer, summary page and credentials page come from ../common/report-kit.mjs.
//
// The Excel prints one block per transducer (up to 12); the template hides the unused blocks. A page data block prints a whole
// table, so each group of columns is one table with a row per used transducer, headed by the transducer model.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const k = reportKit({ dir: here, title: "Ultrasound Physics Evaluation" });
const { text, heading, pageData, chart, results, pageBreak } = k;

const inv = (cols, group = []) => pageData("transducers", "inventory", ["#row | No.", "model | Transducer Model", ...cols], group);
const ev = (cols, group = []) => pageData("transducers", "eval", ["#row | Transducer No.", ...cols], group);

const body = [...k.front(),
  // Inventory and mechanical inspection
  heading("Transducer Inventory and Summary"),
  inv(["array | Array Type", "serial | Serial No.", "setting | Exam Setting", "overall | Pass/Fail", "comments | Comments"]),
  heading("Ultrasound System Mechanical Inspection"),
  text("Power cord: no visible cracks, discoloration, or damage to the cable and plug. Controls: no dirty or broken switches or knobs, no burned out "
    + "lights. Wheels and wheel locks: all wheels rotate freely, the unit is easy to maneuver, and the wheels and wheel locks are seated securely. "
    + "Scanner housing: in good repair, with no dents or other cosmetic damage that indicates possible damage to internal electronics.", "caption"),
  pageData("inspection", "items", ["#row | System Component", "answer | Pass/Fail"], [], null, { skipUnusedRows: false }),
  results("Mechanical inspection"),
  pageBreak(),
  // Transducer evaluation
  heading("Transducer Evaluation"),
  inv(["array | Array Type", "setting | Exam Setting", "freq | Default Frequency", "gain | Gain", "ti | Thermal Index", "mi | Mech. Index"]),
  heading("Uniformity and Artifact Evaluation and Transducer Sensitivity", 3),
  ev(["uniformity | Uniformity", "artifacts | Artifacts Observed", "mech | Mechanical Inspection", "dop | Depth of Penetration | cm", "ringDown | Ring Down | mm"],
    [" | 1", "Uniformity and Artifact Evaluation | 3", "Transducer Sensitivity | 2"]),
  heading("Geometric Accuracy", 3),
  ev(["horizT | Horizontal Target | cm", "horizM | Horizontal Measured | cm", "errH | Horizontal Error (%) | %",
    "vertT | Vertical Target | cm", "vertM | Vertical Measured | cm", "errV | Vertical Error (%) | %"]),
  heading("Resolution & Contrast", 3),
  ev(["axial | Vertical Cyst Diameter | mm", "lateral | Horizontal Cyst Diameter | mm", "targets | 1 mm Targets Observed?",
    "grayscale | -6, -3, 3, 6 dB Targets Observed?"]),
  results("Transducers"),
  pageBreak(),
  // Image display
  heading("Image Display"),
  pageData("monitor", "steps", ["step | SMPTE Steps", "lum | Measured Luminance (Cd/m2) | Cd/m²"]),
  chart("Luminance Response Curve", "line", ["Measured | {data.monitor.steps.step} | {data.monitor.steps.lum} | points"],
    { xLabel: "SMPTE Pattern Luminance Steps", yLabel: "Cd/m2",
      lines: ["Max. Luminance | max({data.monitor.steps.lum}) | dashed", "Min. Luminance | min({data.monitor.steps.lum}) | dashed"] }),
  pageData("monitor", "visual", ["#row | Visual Assessment", "answer | Pass / Fail"], [], null, { skipUnusedRows: false }),
  heading("Luminance Uniformity", 3),
  pageData("monitor", "uniformity", ["#row | Pattern", "lum | Measured Luminance (Cd/m2) | Cd/m²"], [], null, { skipUnusedRows: false }),
  results("Image display"),
  ...k.back()];

k.writeTemplate({ file: "ultrasound.olympus-template.json", name: "Ultrasound", scope: "Ultrasound", body,
  description: "Matches the practice's Ultrasound V5 Excel report pages.", changeNote: "From the practice's Ultrasound template V5." });
