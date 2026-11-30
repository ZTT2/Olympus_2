// Builds the "Dental (Panoramic)" test report template from the practice's Panorex annual survey form (Alaska Medical Center
// past report Panorex-24.pdf): the State of Alaska dental unit evaluation and the exposure values per setting.
// Run: node build-report-panoramic.mjs. The cover, header, footer, summary page and credentials page come from ../common/report-kit.mjs.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const k = reportKit({ dir: here, title: "Dental Physics Evaluation" });
const { heading, pageData, results } = k;
const STATEMENT = "The following dental unit evaluation and exposure measurements were performed in accordance with applicable state radiation control regulations.";

const body = [...k.front({ statement: STATEMENT }),
  heading("Dental Unit Evaluation"),
  pageData("regulatory", "items", ["#row | Item", "answer | Yes / No / N/A"], [], null, { skipUnusedRows: false }),
  pageData("regulatory", "filtration", ["kvRange | Total Filtration: Equipment kVp Range"], [], null, { skipUnusedRows: false }),
  results("Regulatory"),
  heading("Exposure Values"),
  pageData("exposure", "program", ["name | Program"], [], null, { skipUnusedRows: false }),
  pageData("exposure", "settings", ["#row | Setting", "kvp | kVp | kV", "ma | mA | mA", "time | Time | s", "eak | EAK | mR"]),
  results("Exposure values"),
  ...k.back()];

k.writeTemplate({ file: "dental-panoramic.olympus-template.json", name: "Dental (Panoramic)", scope: "Dental (Panoramic)", body,
  description: "Matches the practice's Panorex annual survey form (State of Alaska dental unit evaluation and exposure values).",
  changeNote: "From the practice's Panorex annual survey form." });
