// Builds the "Dental (CBCT)" test report template from the practice's completed CBCT workbooks (Carestream CS 8100 3D 2020, iCAT FLX 2019).
// Run: node build-report-cbct.mjs. The cover, header, footer, summary page and credentials page come from ../common/report-kit.mjs.
// The Carestream and iCAT sections are gated on the make brand, as the tests are.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const k = reportKit({ dir: here, title: "Dental Physics Evaluation" });
const { heading, pageData, pageCells, results, performed, pageBreak } = k;
const carestream = '{unit.brand} = "Carestream"';
const icat = '{unit.brand} = "iCAT" or {unit.brand} = "i-CAT" or {unit.brand} = "Imaging Sciences"';
// The CS 8100 workbook's own wording, with its state regulation (WAC 246-225) made "applicable state regulations".
const STATEMENT = "The following performance testing and reviews were performed in accordance with manufacturer specific requirements for acceptance "
  + "testing and image quality testing, applicable state regulations and 21 CFR 1020, with AAPM Report 175 and NCRP Report 177 as references.";

const body = [...k.front({ statement: STATEMENT }),
  heading("kVp Accuracy and Reproducibility", 2, performed("kvpAccuracy", "kvpRepro")),
  pageCells("generator", ["tkv | kV | kV", "tma | mA | mA", "ttime | Scan Time | s", "tdap | Dose | mGy-cm²"], performed("kvpAccuracy", "kvpRepro"), { cellLayout: "row" }),
  pageData("generator", "kvp", ["set | Nominal kVp", "m1 | 1", "m2 | 2", "m3 | 3", "avg | Mean", "err | % Error | %", "cv | COV | %"], [" | 1", "Measured Voltage (kV) | 3", " | 2"], performed("kvpAccuracy", "kvpRepro")),
  results("Generator", performed("kvpAccuracy", "kvpRepro")),
  heading("Half-Value Layer (Beam Quality)", 2, performed("hvl")),
  pageCells("beam", ["kvp | kVp | kV", "hvl | Unfors X2 HVL (mm Al)", "req | Pass Criteria (mm Al)", "margin | Margin (mm Al)"], performed("hvl"), { cellLayout: "row" }),
  results("Beam quality", performed("hvl")),
  heading("Dose at the Receptor", 2, carestream),
  pageData("receptor", "doses", ["#row | Exposure", "dose | Dose | mGy"], [], carestream),
  pageCells("receptor", ["mean | Mean Dose | mGy", "cov | COV | %"], carestream, { cellLayout: "row" }),
  results("Dose", carestream),
  pageBreak(),
  heading("CT Dose (CTDIw)"),
  pageCells("dose", ["pkv | kV | kV", "pma | mA | mA", "pscan | Scan Time | s", "pdap | Dose | mGy-cm²", "voxel | Voxel Size | µm"], null, { cellLayout: "row" }),
  pageData("dose", "readings", ["#row | Measurement", "iso | At Isocenter | mR", "top | At 12 o'clock | mR"]),
  pageCells("dose", ["isoMean | Isocenter Mean | mR", "topMean | 12 o'clock Mean | mR", "ctdiw | CTDIw (Current) | mGy", "last | CTDIw (Last Year) | mGy", "change | Percent Difference | %"], null, { cellLayout: "row" }),
  results("CT dose"),
  heading("Image Quality Testing", 2, carestream),
  pageCells("quality", ["snr | SNR", "hom | Homogeneity", "con | Contrast Value", "sr10 | Resolution at 0.1 | lp/mm", "sr50 | Resolution at 0.5 | lp/mm"], carestream, { cellLayout: "row" }),
  pageCells("quality", ["aid | Position Aid (mm)", "aidDev | Deviation from 10 mm", "distMm | Distance (mm)", "distUm | Distance (µm)"], carestream, { cellLayout: "row" }),
  heading("Image Quality Testing", 2, icat),
  pageCells("icat", ["resNow | Observed Resolution (Group)", "resPrev | Previous Year (Group)", "resChange | Change"], icat, { cellLayout: "row" }),
  pageData("icat", "ctnum", ["#row | Material", "lo | Reference From (HU)", "hi | Reference To (HU)", "hu | CT #", "fromRef | Outside Reference By (HU)"], [], icat),
  pageData("icat", "unif", ["#row | Position", "ct | Mean CT Number", "var | Variance from Center", "over | Beyond ± 10 HU By"], [], icat),
  pageData("icat", "artifacts", ["#row | Artifact", "present | Present?", "answer | Pass / Fail"], [], icat, { skipUnusedRows: false }),
  pageData("icat", "judge", ["#row | Test", "answer | Pass / Fail"], [], icat, { skipUnusedRows: false }),
  results("Image quality", `${carestream} or ${icat}`),
  heading("Acquisition Display", 2, performed("monitorUniformity", "monitorVisual")),
  pageData("display", "patches", ["#row | Pattern", "lum | Measured Luminance | cd/m²"], [], performed("monitorUniformity")),
  pageCells("display", ["lmax | Lmax | cd/m²", "lmin | Lmin | cd/m²", "dev | % Deviation | %"], performed("monitorUniformity"), { cellLayout: "row" }),
  pageData("display", "visual", ["#row | Visual Assessment", "answer | Pass / Fail"], [], performed("monitorVisual"), { skipUnusedRows: false }),
  results("Acquisition display", performed("monitorUniformity", "monitorVisual")),
  heading("X-Ray Beam Collimation", 2, performed("collimation")),
  pageCells("collimation", ["width | Width (mm)", "height | Height (mm)", "ckv | kV | kV", "cma | mA | mA", "ctime | Scan Time | s"], performed("collimation"), { cellLayout: "row" }),
  pageData("collimation", "check", ["#row | Check", "answer | Pass / Fail"], [], performed("collimation"), { skipUnusedRows: false }),
  results("Beam collimation", performed("collimation")),
  ...k.back()];

k.writeTemplate({ file: "dental-cbct.olympus-template.json", name: "Dental (CBCT)", scope: "Dental (CBCT)", body,
  description: "Matches the practice's completed CBCT annual workbooks (Carestream CS 8100 3D, iCAT FLX).",
  changeNote: "From the practice's completed CBCT workbooks." });
