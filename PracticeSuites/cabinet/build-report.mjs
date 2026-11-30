// Builds the "Cabinet X-Ray" test report template that reproduces the printed pages of the practice's cabinet Excel templates
// (Radiographic Cabinet V6, Brevera V1 and Baggage Scanner V1). Run: node build-report.mjs
// Writes xray-cabinet.olympus-template.json (pictures embedded). One template for every cabinet: the differences are gated
// here with `when` on the Cabinet use field, the model and the test performed. The cover, header, footer, summary page and
// credentials page come from ../common/report-kit.mjs.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const k = reportKit({ dir: here, title: "Radiographic Physics Evaluation" });
const { block, heading, spacer, columns, pageData, results, performed, pageBreak, image } = k;

const baggage = '{unit.cabinetUse} = "Baggage / parcel inspection"';
const brevera = '{unit.brand} = "Hologic"';      // the suite's Hologic layer: the Brevera is the only Hologic cabinet
const faxitron = `not (${baggage}) and not (${brevera})`;

// The Excel's own wording, with the "BioVision Technical Manual" of the Faxitron workbook made the unit's manual (the Brevera and
// baggage workbooks repeat it by mistake).
const STATEMENT = "The following performance testing and reviews were performed in accordance with applicable state and federal regulatory "
  + "agencies as well as recommendations from the manufacturer's technical manual.";

const body = [...k.front({ statement: STATEMENT }),
  heading("System Cleaning"),
  pageData("cleaning", "cleaned", ["#row | Evaluation", "answer | Yes/No"], [], null, { skipUnusedRows: false }),
  block("notes", { title: "Comments", source: "page", pageItem: "cleaning.comments.text", style: "practice", hideWhenEmpty: true }),
  heading("System Maintenance"),
  pageData("cleaning", "maintenance", ["#row | System", "notes | Notes", "answer | Pass/Fail"], [], null, { skipUnusedRows: false }),
  heading("Indicator Light Testing"),
  pageData("lights", "lights", ["#row | Light", "answer | Pass/Fail"], [], null, { skipUnusedRows: false }),
  pageData("lights", "others", ["#row | Light", "answer | Pass/Fail"], [], `not (${baggage})`, { skipUnusedRows: false }),
  heading("X-Ray Tube Conditioning", 2, performed("conditioning")),
  pageData("conditioning", "steps", ["time | Exposure Time | s", "avg | Image Averaging", "kvp | kV | kV", "answer | Pass/Fail"], [], performed("conditioning")),
  heading("Gain Calibration", 2, brevera),
  pageData("gain", "result", ["answer | Result"], [], brevera, { skipUnusedRows: false }),
  pageBreak(performed("phantomSnr", "uniformity")),
  // ACR wax phantom and uniformity (the Excel's Phantom & Uniformity sheet: hidden for the Brevera, absent for baggage scanners)
  heading("ACR Wax Phantom Evaluation", 2, performed("phantomSnr")),
  pageData("phantom", "setup", ["mode | Mode", "kvp | kVp", "time | Time | s"], [], performed("phantomSnr"), { skipUnusedRows: false }),
  pageData("phantom", "features", ["#row | Object", "observed | Observed", "total | Total Features"], [], performed("phantomSnr"), { skipUnusedRows: false }),
  pageData("phantom", "roi", ["#row | ROI", "roiMean | Mean ROI", "roiSd | STD ROI", "snr | SNR", "meanDiff | Mean % Difference | %", "snrDiff | SNR % Difference | %", "ok | Pass / Fail"], [], performed("phantomSnr")),
  results("ACR Wax Phantom", performed("phantomSnr")),
  heading("Field-of-View Uniformity Evaluation", 2, performed("uniformity")),
  pageData("uniformity", "setup", ["mode | Mode", "kvp | kVp", "time | Time | s"], [], performed("uniformity"), { skipUnusedRows: false }),
  pageData("uniformity", "blocks", ["#row | Uniformity Test", "block | Block", "artifacts | Artifacts Observed?", "answer | Pass/Fail"], [], performed("uniformity"), { skipUnusedRows: false }),
  results("Field-of-View Uniformity", performed("uniformity")),
  pageBreak(performed("phantomSnr", "uniformity")),
  // Radiation survey (the per-section results of the first page are on the summary, to keep the Excel's page)
  heading("Radiation Survey"),
  pageData("survey", "setup", ["phantom | Phantom", "meter | Survey Meter", "kvp | kV", "time | Time | s", "settings | Settings"], [], `not (${baggage})`, { skipUnusedRows: false }),
  pageData("survey", "setup", ["phantom | Phantom", "meter | Survey Meter", "kvp | kV", "ma | mA", "bg | Background | mR/hr"], [], baggage, { skipUnusedRows: false }),
  image("cabinet-survey.png", 360, {}, faxitron),
  image("brevera-survey.png", 250, {}, brevera),
  image("baggage-survey.png", 300, {}, baggage),
  pageData("survey", "points", ["#row | Location", "rate | Measured | mR/hr", "dist | Distance from Surface", "limit | Survey Criteria | mR/hr", "ok | Pass / Fail"]),

  results("Radiation Survey"),
  ...k.back()];

k.writeTemplate({ file: "xray-cabinet.olympus-template.json", name: "Cabinet X-Ray", scope: "X-Ray (Cabinet)", body,
  description: "Matches the practice's Radiographic Cabinet V6, Brevera V1 and Baggage Scanner V1 Excel report pages.",
  changeNote: "From the practice's Radiographic Cabinet V6, Brevera V1 and Baggage Scanner V1 Excel templates." });
