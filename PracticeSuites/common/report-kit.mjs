// Shared building blocks for the practice's report templates: one look for every modality (the company's cover,
// running header and footer, summary page and credentials last page), so a modality's build-report.mjs only writes
// its own test pages. Usage:
//   const k = reportKit({ dir: here, title: "CT Physics Evaluation" });
//   k.writeTemplate({ file, name, scope, description, changeNote, body: [...k.front(), ...pages, ...k.back()] });
// Make one kit per template file: block ids count from b1 in each file.
import { readFileSync, writeFileSync } from "node:fs";
import { createHash } from "node:crypto";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const commonImages = join(dirname(fileURLToPath(import.meta.url)), "images");

// The content hash the app checks on import: SHA-256 of the layout with every key sorted, compact
// (Models/Reporting/LayoutJson.Canonical).
const sortDeep = (v) => Array.isArray(v) ? v.map(sortDeep)
  : v && typeof v === "object" ? Object.fromEntries(Object.keys(v).sort().map((k) => [k, sortDeep(v[k])])) : v;

export const ACCENT = "#104378";
/** The summary page's default statement; a modality with an accreditation statement passes its own to front(). */
export const STATEMENT = "The following performance testing and reviews were performed in accordance with applicable state and federal regulatory "
  + "agencies as well as recommendations from the American Association of Physicists in Medicine.";
export const ADDRESS = "[[{site.address}, ]]{site.city}, {site.state} {site.zip}";

/**
 * @param {object} o
 * @param {string} o.dir    the modality folder (its images/ holds the modality's own pictures)
 * @param {string} o.title  the report title, e.g. "X-Ray Physics Evaluation"; the cover breaks it before "Evaluation"
 */
export function reportKit({ dir, title }) {
  const images = {};
  // A picture from the modality's images/ folder, or from common/images when it isn't there.
  const picture = (file) => {
    let bytes;
    try { bytes = readFileSync(join(dir, "images", file)); } catch { bytes = readFileSync(join(commonImages, file)); }
    const path = `ReportTemplates/images/${createHash("sha256").update(bytes).digest("hex").slice(0, 32)}.png`;
    images[path] = bytes.toString("base64");
    return path;
  };
  const logo = picture("logo.png"), artwork = picture("cover-artwork.png");
  const qrCredentials = picture("qr-credentials.png"), qrCalibration = picture("qr-calibration.png"), services = picture("additional-services.png");

  let n = 0;
  const block = (type, props = {}, when = null, children = null) => ({ type, id: `b${++n}`, props, when, tags: [], children });
  const text = (t, style = "body", extra = {}) => block("text", { text: t, style, ...extra });
  /** A section heading in company blue: level 2 for a page's sections, 3 for a sub-table's title. */
  const heading = (t, level = 2, when = null) => block("heading", { text: t, level, color: "accent", rule: false }, when);
  const spacer = (h = 10) => block("spacer", { height: h });
  const columns = (widths, ...cols) => block("columns", { widths }, null, cols);
  /** A table from a suite input page: cols are "columnId | Header[ | unit]" ("#row" is the row label). */
  const pageData = (page, table, cols, group = [], when = null, extra = {}) =>
    block("pageData", { page, table, columns: cols, ...(group.length && { group }), skipUnusedRows: true, ...extra }, when);
  /** Page cells (not a table) as a printed table: cells are "cellId | Header[ | unit]"; extra { cellLayout: "column" } for Label | Value rows. */
  const pageCells = (page, cells, when = null, extra = {}) => block("pageData", { page, table: "", cells, ...extra }, when);
  /** A data chart: kind "scatter" | "line" | "bar" | "numberLine"; series "Name | x | y[ | points]". */
  const chart = (chartTitle, kind, series, opts = {}, when = null) => block("dataChart", { title: chartTitle, kind, series, height: 105, ...opts }, when);
  /** The Test / Result / Limits / Status table for one suite section; a test not performed prints N/A, as on the summary page. */
  const results = (section, when = null) =>
    block("summaryTable", { title: "", columns: ["test", "result", "limits", "status"], filter: "section", section, groupBySection: false, testColor: "accent",
      notPerformedText: "N/A" }, when);
  /** A "when" that is true if any of the tests was performed. */
  const performed = (...ids) => ids.map((id) => `{test.${id}.performed}`).join(" or ");
  const pageBreak = (when = null) => block("pageBreak", {}, when);
  const image = (file, width, extra = {}, when = null) => block("image", { image: picture(file), width, align: "center", ...extra }, when);

  // The running header is not printed on the summary page (the first page after the cover), as in the Excel templates.
  const header = [
    block("columns", { widths: [1, 1], skipFirstPage: true }, null, [
      [text("{site.name}", "small"), text("{unit.make} {unit.model}[[ - {unit.room}]]", "small")],
      [text(title, "small", { align: "right" }), text("{session.testMonthYear}", "small", { align: "right" })]]),
    block("spacer", { height: 4, skipFirstPage: true }),
  ];
  const footer = [columns([1, 1], [block("image", { image: logo, width: 120, align: "left" })],
    [spacer(14), text("{page.number}", "body", { align: "right", semibold: true, color: "accent" })])];

  /**
   * The cover and the summary page (unit and site panels, statement, pass/fail list, signature, comments), then a page break.
   * opts.statement replaces the regulatory statement (e.g. an ACR accreditation statement); opts.unitRows adds rows
   * ({ label, value } with tokens such as "{unit.fieldStrength}") under Serial No.; opts.siteRows adds rows under Physicist;
   * opts.indent lists the test ids the summary prints as sub-rows of the test above; opts.compact packs a long summary onto one page.
   */
  const front = (opts = {}) => [
    block("coverPage", {
      lines: ["{site.name}", ADDRESS],
      title: title.replace(/ Evaluation$/, "\nEvaluation"), subtitle: "{unit.make} {unit.model}",
      performedBy: ["{session.physicist}", "Medical Physicist"], date: "{session.testDateLong}",
      background: artwork, copyright: "© {session.testYear} | Olympic Health Physics, INC",
      footer: "253.254.6988   |   3781 Rosedale St. Suite 102 Gig Harbor, WA 98335   |   www.olympichp.com",
    }),
    block("heading", { text: "TEST RESULTS SUMMARY", level: 1, color: "accent", rule: true }),
    spacer(6),
    columns([11, 0.6, 8],
      [block("infoPanel", { title: "", style: "grid", rows: [
        { label: "Facility", value: "{site.name}" }, { label: "Address", value: ADDRESS },
        { label: "Room", value: "{unit.room}" }, { label: "Test Date", value: "{session.testDateLong}" },
        { label: "Report Date", value: "{session.signedDate}" }, { label: "Physicist", value: "{session.physicist}" },
        ...(opts.siteRows ?? [])] })],
      [],
      [block("infoPanel", { title: "", style: "grid", rows: [
        { label: "Manufacturer", value: "{unit.make}" }, { label: "Model", value: "{unit.model}" },
        { label: "Equipment ID", value: "{unit.localId}" }, { label: "Serial No.", value: "{unit.serial}" },
        ...(opts.unitRows ?? [])] }),
       block("instruments", { title: "", style: "grid", hideWhenEmpty: true })]),
    // The rule and the statement under it are one unit, so the body's block gap doesn't open up between them.
    columns([2, 3], [],
      [block("rule", { thickness: 0.75, color: "ink", width: 0.8, align: "right" }),
       spacer(6),
       text(opts.statement ?? STATEMENT, "body", { align: "right", italic: true, size: 8.5 })]),
    // A compact summary is wider (fewer test names wrap) and sits closer to the signature, so about 45 tests fit on the page.
    columns(opts.compact ? [13, 1, 7] : [11, 1, 9],
      [block("summaryTable", { title: "", columns: ["test", "status"], headers: ["Medical Physicist Tests", "Pass / Fail"], filter: "all",
         groupBySection: false, style: "practice", statusColor: false,
         ...(opts.indent?.length && { indent: opts.indent }), ...(opts.compact && { compact: true }) }),
       spacer(opts.compact ? 4 : 24),
       block("signature", { style: "practice", lines: ["{session.physicist}", "Medical Physicist", "{session.physicistEmail}"], showSigned: true })],
      [],
      [block("notes", { title: "Comments", source: "session", hideWhenEmpty: false, style: "practice" })]),
    pageBreak(),
  ];

  /** The last page, from the templates' Credentials sheet: credentials and calibration-certificate links, QR codes, the services banner. */
  const back = () => [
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

  /** Writes the template envelope (layout, content hash and embedded pictures) to dir/file. */
  const writeTemplate = ({ file, name, scope, description, changeNote, body }) => {
    const layout = { page: { size: "Letter", orientation: "portrait", margins: 43.2, font: "Montserrat", baseSize: 9 },
      styles: { accent: ACCENT, tableStripe: false }, header, body, footer };
    const envelope = { format: "olympus-report-template", schemaVersion: 1,
      template: { name, scope, description },
      version: { state: "draft", changeNote,
        contentHash: createHash("sha256").update(JSON.stringify(sortDeep(layout)), "utf8").digest("hex") },
      layout, images };
    writeFileSync(join(dir, file), JSON.stringify(envelope, null, 2) + "\n");
    console.log(file, body.length, "body blocks,", Object.keys(images).length, "pictures");
  };

  return { block, text, heading, spacer, columns, pageData, pageCells, chart, results, performed, pageBreak, image, picture, front, back, writeTemplate };
}
