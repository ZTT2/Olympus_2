// Builds the "DEXA" test report templates that reproduce the printed pages of the practice's DEXA GE V5 (Jul 2026) and
// DEXA Hologic V6 (Feb 2026) Excel templates. Run: node build-report.mjs   Writes dexa-ge.olympus-template.json and
// dexa-hologic.olympus-template.json. The cover, header, footer, summary page and credentials page come from ../common/report-kit.mjs.
//
// The two Excel templates are different forms (GE: QA summary, BMD and composition calibration; Hologic: trend, BMD change, body
// composition calibration, uniformity), so each make has its own template; both end with the radiation scatter survey section.
// The templates hold no pictures or charts on the Test Results sheet.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const TITLE = "DEXA Physics Evaluation";
const full = { skipUnusedRows: false };   // typed tables print every row, as the Excel does

// A test the physicist marks Not performed hides its section (heading and table). The Excel's Test Results sheet prints the tables
// only: the results are on the summary page, so the sections carry no Test / Result / Limits / Status table.
const section = (k, id, title, table) => {
  const when = k.performed(id);
  return [k.heading(title, 2, when), ...table(when)];
};
const scatter = (k, id) => section(k, id, "Radiation Scatter Measurements", (when) => [
  k.pageData("scatter", "rows", ["#row | Location", "rate | Highest Measured Rate (mR/hr)", "operator | Operator Station Beyond Required Distance"], [], when, full)]);

// ---- GE (Lunar) ----
{
  const k = reportKit({ dir: here, title: TITLE });
  const body = [...k.front(),
    ...section(k, "geQa", "Quality Assurance Summary", (when) => [
      k.pageData("geQa", "items", ["#row | Test Description", "answer | Pass/ Fail"], [], when, full)]),
    ...section(k, "geResults", "DEXA Results Summary", (when) => [
      k.pageData("results", "total", ["#row | Region", "area | Area (cm²)", "bmc | BMC (g)", "bmd | BMD (g/cm2)"], [], when, full),
      k.pageCells("geMedium", ["bmdMedium | BMD Medium (3.000 mA) (g/cm²)", "deviation | Deviation (%)"], when, { cellLayout: "row" })]),
    ...section(k, "geBmdCal", "BMD Calibration", (when) => [
      // The Excel merges one COV cell beside BMD High; the COV entered on the first row prints across the rows under it.
      k.pageData("geCal", "rows", ["#row | Test", "avg | Mean (g/cm²)", "covPct | COV (%)", "result | Pass / Fail"], [], when, { ...full, mergeBlanks: ["covPct"] })]),
    ...section(k, "geComp", "Composition Calibration", (when) => [
      k.pageData("geComp", "rows", ["#row | Test", "lower | Lower Limit", "avg | Mean", "upper | Upper Limit", "qc | QC Result"], [], when, full)]),
    ...scatter(k, "geScatter"),
    ...k.back()];
  k.writeTemplate({ file: "dexa-ge.olympus-template.json", name: "DEXA (GE)", scope: "Bone Densitometry (DEXA)", body,
    description: "Matches the practice's DEXA GE V5 (Jul 2026) Excel report pages.", changeNote: "From the practice's DEXA GE template V5." });
}

// ---- Hologic ----
{
  const k = reportKit({ dir: here, title: TITLE });
  const body = [...k.front(),
    ...section(k, "hTrend", "Trend Summary", (when) => [
      k.pageData("hTrend", "plots", ["#row | Control Plot", "points | No. of Points", "plotMean | Plot Mean", "refMean | Ref. Mean", "diff | Plot vs Ref. (%)", "within | Within Limit", "cv | CV (%)", "answer | Pass/Fail"], [], when, full)]),
    ...section(k, "hResults", "DEXA Results Summary", (when) => [
      k.pageData("results", "total", ["#row | Region", "area | Area (cm2)", "bmc | BMC (g)", "bmd | BMD (g/cm2)"], [], when, full)]),
    ...section(k, "hChange", "BMD Change", (when) => [
      k.pageCells("hChange", ["vsReference | vs. Reference Mean (%)", "vsBaseline | vs. Baseline (%)", "previous | Previous (g/cm²)", "vsPrevious | vs. Previous (%)"], when, { cellLayout: "row" })]),
    ...section(k, "hBody", "Body Composition Calibration", (when) => [
      k.pageData("hBody", "result", ["answer | Result"], [], when, full)]),
    ...section(k, "hUniformity", "Radiographic Uniformity", (when) => [
      k.pageData("hUniformity", "sd", ["#row | Test", "high | High Air", "low | Low Air", "answer | Result"], [], when, full)]),
    ...scatter(k, "hScatter"),
    ...k.back()];
  k.writeTemplate({ file: "dexa-hologic.olympus-template.json", name: "DEXA (Hologic)", scope: "Bone Densitometry (DEXA)", body,
    description: "Matches the practice's DEXA Hologic V6 (Feb 2026) Excel report pages.", changeNote: "From the practice's DEXA Hologic template V6." });
}
