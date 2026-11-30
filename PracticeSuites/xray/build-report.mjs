// Builds the "Radiographic" test report template that reproduces the printed pages of the
// practice's Radiographic V21 Excel template. Run: node build-report.mjs
// Writes radiographic.olympus-template.json (pictures embedded) next to this file.
import { readFileSync, writeFileSync } from "node:fs";
import { createHash } from "node:crypto";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const images = {};
const picture = (file) => {
  const bytes = readFileSync(join(here, "images", file));
  const path = `ReportTemplates/images/${createHash("sha256").update(bytes).digest("hex").slice(0, 32)}.png`;
  images[path] = bytes.toString("base64");
  return path;
};
const logo = picture("logo.png"), artwork = picture("cover-artwork.png"), collimator = picture("collimator.png");
const qrCredentials = picture("qr-credentials.png"), qrCalibration = picture("qr-calibration.png"), services = picture("additional-services.png");

let n = 0;
const block = (type, props = {}, when = null, children = null) => ({ type, id: `b${++n}`, props, when, tags: [], children });
const text = (t, style = "body", extra = {}) => block("text", { text: t, style, ...extra });
const heading = (t, level = 2, when = null) => block("heading", { text: t, level, color: "accent", rule: false }, when);
const spacer = (h = 10) => block("spacer", { height: h });
const columns = (widths, ...cols) => block("columns", { widths }, null, cols);
const pageData = (page, table, cols, group = [], when = null, extra = {}) =>
  block("pageData", { page, table, columns: cols, ...(group.length && { group }), skipUnusedRows: true, ...extra }, when);
const chart = (title, kind, series, opts = {}, when = null) => block("dataChart", { title, kind, series, height: 105, ...opts }, when);
const results = (section, when = null) =>
  block("summaryTable", { title: "", columns: ["test", "result", "limits", "status"], filter: "section", section, groupBySection: false, testColor: "accent" }, when);
const performed = (...ids) => ids.map((id) => `{test.${id}.performed}`).join(" or ");
const pageBreak = () => block("pageBreak");

const D = "{data.technique";
// The running header is not printed on the summary page (the first page after the cover), as in the Excel.
const header = [
  block("columns", { widths: [1, 1], skipFirstPage: true }, null, [
    [text("{site.name}", "small"), text("{unit.make} {unit.model}[[ - {unit.room}]]", "small")],
    [text("X-Ray Physics Evaluation", "small", { align: "right" }), text("{session.testMonthYear}", "small", { align: "right" })]]),
  block("spacer", { height: 4, skipFirstPage: true }),
];
const footer = [columns([1, 1], [block("image", { image: logo, width: 120, align: "left" })],
  [spacer(14), text("{page.number}", "body", { align: "right", semibold: true, color: "accent" })])];
const firstBodyId = n;

const means = (p) => ["L", "C", "R"].map((s) => `mean({data.${p}.exposures.mr${s}})`).join(", ");
const aecSection = (p, title, id) => [
  heading(title, 3, performed(id)),
  pageData(p, "setup", ["kvp | kVp", "sid | SID (in.)", "phantom | Phantom"], [], performed(id)),
  pageData(p, "exposures", ["#row | Exposure No.", "mrL | mR", "masL | mAs", "mrC | mR", "masC | mAs", "mrR | mR", "masR | mAs"],
    [" | 1", "Left AEC | 2", "Center AEC | 2", "Right AEC | 2"], performed(id), { }),
  chart(`${title.replace(" AEC", "")} Balance`, "numberLine",
    [`L | mean({data.${p}.exposures.mrL})`, `C | mean({data.${p}.exposures.mrC})`, `R | mean({data.${p}.exposures.mrR})`],
    { height: 70, lines: [`Min | 0.95 * mean(${means(p)})`, `Balanced | mean(${means(p)})`, `Max | 1.05 * mean(${means(p)})`] }, performed(id)),
];

const eseChart = (id, title, row) => chart(title, "bar",
  [`Site ESD | | {test.${id}.result}`, `AD | | {data.ese.exams.ad.${row}}`, `DRL | | {data.ese.exams.drl.${row}}`], { yLabel: "mGy", height: 120 });

const makeBody = (portable) => [
  block("coverPage", {
    lines: ["{site.name}", "[[{site.address}, ]]{site.city}, {site.state} {site.zip}"],
    title: "X-Ray Physics\nEvaluation", subtitle: "{unit.make} {unit.model}",
    performedBy: ["{session.physicist}", "Medical Physicist"], date: "{session.testDateLong}",
    background: artwork, copyright: "© {session.testYear} | Olympic Health Physics, INC",
    footer: "253.254.6988   |   3781 Rosedale St. Suite 102 Gig Harbor, WA 98335   |   www.olympichp.com",
  }),
  // Page 1: test results summary, laid out like the Excel's Summary sheet.
  block("heading", { text: "TEST RESULTS SUMMARY", level: 1, color: "accent", rule: true }),
  spacer(6),
  columns([11, 0.6, 8],
    [block("infoPanel", { title: "", style: "grid", rows: [
      { label: "Facility", value: "{site.name}" }, { label: "Address", value: "[[{site.address}, ]]{site.city}, {site.state} {site.zip}" },
      { label: "Room", value: "{unit.room}" }, { label: "Test Date", value: "{session.testDateLong}" },
      { label: "Report Date", value: "{session.signedDate}" }, { label: "Physicist", value: "{session.physicist}" }] })],
    [],
    [block("infoPanel", { title: "", style: "grid", rows: [
      { label: "Manufacturer", value: "{unit.make}" }, { label: "Model", value: "{unit.model}" },
      { label: "Equipment ID", value: "{unit.localId}" }, { label: "Serial No.", value: "{unit.serial}" }] }),
     block("instruments", { title: "", style: "grid", hideWhenEmpty: true })]),
  // The rule and the statement under it are one unit, so the body's block gap doesn't open up between them.
  columns([2, 3], [],
    [block("rule", { thickness: 0.75, color: "ink", width: 0.8, align: "right" }),
     spacer(6),
     text("The following performance testing and reviews were performed in accordance with applicable state and federal regulatory "
      + "agencies as well as recommendations from the American Association of Physicists in Medicine.", "body", { align: "right", italic: true, size: 8.5 })]),
  columns([11, 1, 9],
    [block("summaryTable", { title: "", columns: ["test", "status"], headers: ["Medical Physicist Tests", "Pass / Fail"], filter: "all",
       groupBySection: false, style: "practice", statusColor: false }),
     spacer(24),
     block("signature", { style: "practice", lines: ["{session.physicist}", "Medical Physicist", "{session.physicistEmail}"], showSigned: true })],
    [],
    [block("notes", { title: "Comments", source: "session", hideWhenEmpty: false, style: "practice" })]),
  pageBreak(),
  // kVp and timer
  heading("kVp Accuracy and Reproducibility"),
  pageData("technique", "kvp", ["set | Indicated kVp", "m1 | 1", "m2 | 2", "m3 | 3", "m4 | 4", "avg | Mean", "err | % Error | %"],
    [" | 1", "Measured Voltage (kV) | 4", " | 2"]),
  chart("kVp Accuracy", "scatter", [`% Error | ${D}.kvp.set} | ${D}.kvp.err} | dashed`], { xLabel: "kVp", yLabel: "% Error", yMin: -10, yMax: 10 }),
  heading("Timer Accuracy and Reproducibility", 2, performed("timerRepro", "timerAccuracy")),
  pageData("technique", "time", ["set | Indicated Time (ms)", "m1 | 1", "m2 | 2", "m3 | 3", "m4 | 4", "avg | Mean", "err | % Error | %"],
    [" | 1", "Measured Exposure Time (ms) | 4", " | 2"], performed("timerAccuracy")),
  // No selectable time: the Excel prints N/A for the indicated time and % error, so only the readings are shown.
  pageData("technique", "time", ["m1 | 1", "m2 | 2", "m3 | 3", "m4 | 4", "avg | Mean"],
    ["Measured Exposure Time (ms) | 4", " | 1"], `${performed("timerRepro")} and not ${performed("timerAccuracy")}`),
  chart("Timer Accuracy", "scatter", [`% Error | ${D}.time.set} | ${D}.time.err} | dashed`],
    { xLabel: "Time (ms)", yLabel: "% Error", yMin: -10, yMax: 10 }, performed("timerAccuracy")),
  results("Generator"),
  pageBreak(),
  // Output and beam quality
  heading("kVp vs mR/mAs"),
  pageData("technique", "output", ["kvp | kVp", "mas | mAs", "avg | Measured Exposure (mR)", "mrPerMas | mR/mAs"]),
  chart("kVp vs. mR/mAs", "scatter", [`mR/mAs | ${D}.output.kvp} | ${D}.output.mrPerMas} | points+fit`], { xLabel: "kVp", yLabel: "mR/mAs" }),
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
  results("Output"),
  pageBreak(),
  // AEC (rooms only)
  ...(portable ? [] : [
  heading("AEC Reproducibility and Balance", 2, performed("tableAecBalance", "wallAecBalance")),
  ...aecSection("aecTable", "Table AEC", "tableAecBalance"),
  ...aecSection("aecWall", "Wall AEC", "wallAecBalance"),
  results("AEC", performed("tableAecBalance", "wallAecBalance")),
  block("pageBreak", {}, performed("tableAecBalance", "wallAecBalance")),
  ]),
  // ESE
  heading("Entrance Skin Exposure (ESE)", 2, performed("ese")),
  text("The entrance skin exposure (ESE) is defined as the radiation exposure to the patient at the point where the X-Ray beam is "
    + "incident on the skin. The entrance skin dose (ESD) is the attributable skin dose to the ESE. Achievable Doses (AD) are dose "
    + "benchmarks defined by the National Council on Radiation Protection and Measurements (NCRP), which represents the median dose "
    + "(50th percentile) for a specific anatomic exam. Diagnostic Reference Levels (DRLs) defined by the International Commission on "
    + "Radiological Protection (ICRP) represent the 75th percentile dose. The specific purpose of ADs and DRLs is to provide "
    + "benchmarks for comparison, not to define maximum or minimum dose limits.", "caption"),
  pageData("ese", "exams", ["#row | Exam", "kvp | kVp", "mas | mAs", "sid | SID | in.", "sdd | SDD | in.", "ad | AD* | mGy", "drl | DRL* | mGy"], [], performed("ese")),
  results("Patient dose", performed("ese")),
  columns([1, 1, 1], [eseChart("eseLumbar", "Lumbar Spine (A/P)", 1)], [eseChart("eseChest", "Chest (P/A)", 2)], [eseChart("eseAbdomen", "Abdomen (A/P)", 3)]),
  text("*Achievable Doses defined in NCRP 172. Diagnostic Reference Levels defined in ICRP 135.", "caption"),
  pageBreak(),
  // Collimator
  heading("Collimator", 2, performed("fieldIndicator", "fieldAlignment", "lightBrightness")),
  columns([3, 2],
    [heading("Light Field vs. Numerical Field Size Indicator", 3, performed("fieldIndicator")),
     pageData("collimator", "indicator", ["#row | Light Field Size", "indicated | Indicated", "measured | Measured", "error | Error | in."], [], performed("fieldIndicator")),
     heading("Light Field Brightness", 3, performed("lightBrightness")),
     pageData("collimator", "lux", ["#row | Light Field Area", "lux | Brightness | Lux"], [], performed("lightBrightness")),
     heading("Light Field vs X-ray Field Alignment", 3, performed("fieldAlignment")),
     pageData("collimator", "edges", ["#row | X-Ray Field Alignment", "offset | Measured | in."], [], performed("fieldAlignment"))],
    [block("image", { image: collimator, width: 190, align: "center" }, performed("fieldIndicator", "fieldAlignment", "lightBrightness"))]),
  results("Collimator", performed("fieldIndicator", "fieldAlignment", "lightBrightness")),
  // Last page: the template's Credentials sheet.
  pageBreak(),
  text("Medical Physicist Credentials", "title", { size: 22, semibold: true, color: "accent" }),
  columns([3, 2],
    [heading("{session.physicist}", 2),
     text("Current physics credentials including initial qualifications, continuing education, and continuing experience can be found "
       + "on the Olympic Health Physics website at www.olympichp.com. A clickable link and/or the QR code below may also be used to "
       + "access physics credentials directly.", "body", { size: 8.5 }),
     spacer(14), text("https://www.olympichp.com/current-credentials/", "small", { color: "accent" })],
    [block("image", { image: qrCredentials, width: 88, align: "center", caption: "QR Code to Physics Credentials" })]),
  spacer(6),
  text("Equipment Calibration Certificates", "title", { size: 22, semibold: true, color: "accent" }),
  columns([3, 2],
    [text("Current calibration certificates for equipment used during this evaluation can be found on the Olympic Health Physics "
       + "website at www.olympichp.com. A clickable link and/or the QR code below may also be used to access equipment calibration "
       + "certificates directly.", "body", { size: 8.5 }),
     spacer(14), text("https://www.olympichp.com/calibration-certificates/", "small", { color: "accent" })],
    [block("image", { image: qrCalibration, width: 88, align: "center", caption: "QR Code to Equipment Calibration Certificates" })]),
  spacer(10),
  block("image", { image: services, width: 500, align: "center" }),
];

// The content hash the app checks on import: SHA-256 of the layout with every key sorted, compact
// (Models/Reporting/LayoutJson.Canonical).
const sortDeep = (v) => Array.isArray(v) ? v.map(sortDeep)
  : v && typeof v === "object" ? Object.fromEntries(Object.keys(v).sort().map((k) => [k, sortDeep(v[k])])) : v;

const makeLayout = (portable) => ({ page: { size: "Letter", orientation: "portrait", margins: 43.2, font: "Montserrat", baseSize: 9 },
  styles: { accent: "#104378", tableStripe: false }, header, body: makeBody(portable), footer });
for (const [file, name, scope, portable] of [["radiographic.olympus-template.json", "Radiographic", "X-Ray (Room)", false],
  ["radiographic-portable.olympus-template.json", "Radiographic (Portable)", "X-Ray (Portable)", true]]) {
  n = firstBodyId;
  const layout = makeLayout(portable);
  const envelope = { format: "olympus-report-template", schemaVersion: 1,
    template: { name, scope, description: "Matches the practice's Radiographic V21 Excel report pages." },
    version: { state: "draft", changeNote: "From the practice's Radiographic V21 Excel template.",
      contentHash: createHash("sha256").update(JSON.stringify(sortDeep(layout)), "utf8").digest("hex") },
    layout, images };
  writeFileSync(join(here, file), JSON.stringify(envelope, null, 2) + "\n");
  console.log(file, layout.body.length, "body blocks,", Object.keys(images).length, "pictures");
}
