// Builds the "Mammography (Monitor)" test report templates that reproduce the printed pages of the practice's Monitors Excel
// templates (ACR V1, Barco V9, Barco Oversight V6, DBI V4, Eizo V1, JVC V1). Run: node build-report.mjs
// Writes mammography-monitor.olympus-template.json ("Mammography Monitor Physics Evaluation") and
// mammography-monitor-oversight.olympus-template.json ("Mammography Monitor Physics Oversight").
// The cover, header, footer, summary page and credentials page come from ../common/report-kit.mjs.
//
// One layout serves every vendor: each vendor's pages are gated on the unit's make (the Excel has one workbook per vendor) and the
// sections on the tests that apply, so a test left out of the suite (vendor layer) or Not performed hides its section.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const DBI = '{unit.brand} = "Double Black Imaging"', EIZO = '{unit.brand} = "Eizo"', JVC = '{unit.brand} = "JVC"';
const BARCO = 'not ({unit.brand} = "Double Black Imaging" or {unit.brand} = "Eizo" or {unit.brand} = "JVC")';
const NOT_DBI = '{unit.brand} != "Double Black Imaging"';
const LAYOUT_NOTE = '{unit.brand} = "Hologic" or {unit.brand} = "Eizo" or {unit.brand} = "Double Black Imaging"';
const and = (...c) => c.map((x) => `(${x})`).join(" and ");

function build({ title, file, name, description, changeNote }) {
  const k = reportKit({ dir: here, title });
  const { text, heading, spacer, pageData, results, performed, pageBreak } = k;
  const mon = ["m1 | Monitor 1 (left or only)", "m2 | Monitor 2 (right)"];
  const lum = (cols, when) => pageData("luminance", "lum", ["#row | Monitor", ...cols], [], when);
  const patternTable = (when) => pageData("image", "pattern", ["#row | Check", ...mon], [], when, { skipUnusedRows: false, hideBlankColumns: ["m2"] });
  const un80 = (when) => pageData("image", "un80", ["#row | Check", ...mon], [], when, { skipUnusedRows: false, hideBlankColumns: ["m2"] });
  const uniformityReadings = (when) => pageData("uniformity", "readings", ["#row | Monitor", "level | Test Level", "center | Center | cd/m²", "ul | Upper Left | cd/m²",
    "ur | Upper Right | cd/m²", "lr | Lower Right | cd/m²", "ll | Lower Left | cd/m²", "dev | Maximum Luminance Deviation | %"], [], when);
  const notes = (page, when = null) => k.block("notes", { title: "Comments", source: "page", pageItem: `${page}.comments.text`, style: "practice", hideWhenEmpty: true }, when);
  const tw = (t, when) => ({ ...text(t, "caption"), when });
  const env = (when, noteWhen) => [
    heading("Viewing Conditions Check and Setting", 2, when),
    pageData("conditions", "setup", ["#row | Environmental Conditions", "value | Setting"], [], when, { skipUnusedRows: false }),
    tw("A room layout is not required by the manufacturer's QC Manual.", and(when, noteWhen)),
    pageData("conditions", "illuminance", ["#row | Measurement Location", "lux | Measured Illuminance | lux", "note | Notes"], [], and(when, performed("illuminance"))),
    pageData("conditions", "stable", ["#row | Check", "answer | Yes / No"], [], and(when, performed("illuminanceStable")), { skipUnusedRows: false }),
    results("Viewing conditions", and(when, performed("illuminance", "illuminanceStable"))),
    notes("conditions", when),
  ];

  const body = [...k.front(),
    // ---- Barco, Hologic and other makes: Barco template ------------------------------------------------------------------
    heading("Display Screen Cleanliness", 2, and(BARCO, performed("cleanliness"))),
    pageData("conditions", "cleanliness", ["#row | Check", "answer | Pass / Fail"], [], and(BARCO, performed("cleanliness")), { skipUnusedRows: false }),
    results("Display condition", and(BARCO, performed("cleanliness"))),
    ...env(BARCO, LAYOUT_NOTE),
    pageBreak(BARCO),
    heading("Compliance Test", 2, BARCO),
    lum(["serial | Monitor Serial Number", "lmin | Lmin | cd/m²", "lmax | Lmax | cd/m²", "lamb | Lamb | cd/m²", "cal | Calibration Level | cd/m²",
      "whiteDiff | % Difference of Lmax | %", "gsdfErr | Luminance Response | %"], BARCO),
    heading("Image Quality (Visual Test)", 2, BARCO),
    heading("TG18 Pattern Assessment", 3, BARCO),
    patternTable(BARCO),
    heading("Visual Check of Temporal Response*", 2, and(BARCO, performed("temporal"))),
    pageData("image", "temporal", ["#row | Check", "answer | Pass / Fail"], [], and(BARCO, performed("temporal")), { skipUnusedRows: false }),
    tw("*Not required for MDNC-6121 & MDNG-6221", and(BARCO, performed("temporal"))),
    results("Image quality", BARCO),
    notes("image", BARCO),
    heading("Luminance Check**", 2, and(BARCO, performed("ageCheck"))),
    pageData("luminance", "ageCheck", ["#row | Monitor", "dom | Date of Manufacture", "calLum | Calibrated Luminance | cd/m²", "measLum | Measured Luminance | cd/m²", "pctErr | Percent Error | %"],
      [], and(BARCO, performed("ageCheck"))),
    tw("**Only performed on equipment greater than five years old.", and(BARCO, performed("ageCheck"))),
    results("Luminance and calibration", BARCO),
    notes("luminance", BARCO),

    // ---- Double Black Imaging ----------------------------------------------------------------------------------------------
    // The deviation column divides by the entered values: print the table only when the white level test was performed (an ACR-only DBI
    // workstation has no white luminance target, and the empty calculation would print as an error code).
    heading("DICOM GSDF Calibration and Conformance Test", 2, and(DBI, performed("whiteLevel"))),
    lum(["serial | Monitor Serial Number", "cal | White Luminance Target | cd/m²", "lmax | White Luminance Value | cd/m²", "whiteDiff | Luminance Deviation Percentage | %",
      "lmin | Black Luminance Value | cd/m²", "offset | Low-Level Luminance Offset | cd/m²", "lamb | Ambient Luminance Sense | cd/m²"], and(DBI, performed("whiteLevel"))),
    results("Luminance and calibration", and(DBI, performed("whiteLevel"))),
    notes("luminance", DBI),
    heading("Uniformity Test", 2, and(DBI, performed("uniformity", "uniformityAcr"))),
    uniformityReadings(and(DBI, performed("uniformity", "uniformityAcr"))),
    results("Luminance uniformity", and(DBI, performed("uniformity", "uniformityAcr"))),
    notes("uniformity", DBI),
    heading("Visual Acceptance Check", 2, DBI),
    heading("TG18-QC Pattern Assessment", 3, DBI),
    patternTable(DBI),
    results("Image quality", DBI),
    notes("image", DBI),

    // ---- Eizo ---------------------------------------------------------------------------------------------------------------
    ...env(EIZO, EIZO),
    heading("Luminance & Grayscale Calibration", 2, EIZO),
    lum(["serial | Monitor Serial Number", "cal | Calibration Level | cd/m²", "lmax | L'max | cd/m²", "lmin | L'min | cd/m²", "lamb | Lamb | cd/m²", "ratio | L'max / L'min",
      "whiteDiff | Percent Difference of L'max | %", "gsdfErr | Maximum GSDF Error | %"], EIZO),
    results("Luminance and calibration", EIZO),
    notes("luminance", EIZO),
    heading("Image Quality Check", 2, EIZO),
    heading("SMPTE Pattern Assessment", 3, EIZO),
    patternTable(EIZO),
    heading("Luminance Uniformity", 3, and(EIZO, performed("uniformity", "uniformityAcr", "uniformityVisual"))),
    un80(and(EIZO, performed("uniformityVisual"))),
    uniformityReadings(and(EIZO, performed("uniformity", "uniformityAcr"))),
    results("Luminance uniformity", and(EIZO, performed("uniformity", "uniformityAcr", "uniformityVisual"))),
    results("Image quality", EIZO),
    notes("image", EIZO),

    // ---- JVC ----------------------------------------------------------------------------------------------------------------
    ...env(JVC, "1 = 0"),
    heading("Calibration", 2, JVC),
    lum(["serial | Monitor Serial Number", "gamma | Gamma Setting", "cal | Calibration Level | cd/m²", "lmax | Lmax | cd/m²", "lmin | Lmin | cd/m²", "lamb | Lamb | cd/m²",
      "whiteDiff | % Difference of Lmax | %", "gsdfErr | Maximum GSDF Error | %"], JVC),
    results("Luminance and calibration", JVC),
    notes("luminance", JVC),
    heading("Image Quality Check", 2, JVC),
    heading("SMPTE Pattern Assessment", 3, JVC),
    patternTable(JVC),
    un80(and(JVC, performed("uniformityVisual"))),
    uniformityReadings(and(JVC, performed("uniformity"))),
    results("Luminance uniformity", and(JVC, performed("uniformity", "uniformityVisual"))),
    results("Image quality", JVC),
    notes("image", JVC),

    // ---- ACR Radiologist Workstation Monitor QC form (unit field "ACR workstation QC form") --------------------------------
    pageBreak("{unit.acrForm}"),
    heading("Radiologist Workstation (RW) Monitor QC", 2, "{unit.acrForm}"),
    pageData("acr", "ambient", ["#row | Ambient Light", "answer | Yes / No"], [], "{unit.acrForm}", { skipUnusedRows: false }),
    pageData("acr", "condition", ["#row | Monitor Condition", "answer | Pass / Fail"], [], "{unit.acrForm}", { skipUnusedRows: false }),
    heading("ACR DM Phantom Evaluation and Distance Measurement", 3, "{unit.acrForm}"),
    pageData("acr", "monitor", ["#row | Monitor", "artifacts | Artifacts", "fiber | Fiber Score", "speck | Speck Group Score", "mass | Mass Score",
      "dist | Distance Parallel to A-C Axis | mm", "gsdf | GSDF Within ±10 %", "mfrTest | Mfr. Automated Tests"], [], "{unit.acrForm}"),
    heading("Test Pattern Image Quality", 3, "{unit.acrForm}"),
    pageData("acr", "pattern", ["#row | Check", ...mon], [], "{unit.acrForm}", { skipUnusedRows: false, hideBlankColumns: ["m2"] }),
    heading("Luminance Check", 3, "{unit.acrForm}"),
    lum(["lmin | Measured Lmin | cd/m²", "mfrLmin | Manufacturer Lmin | cd/m²", "lmax | Measured Lmax | cd/m²", "mfrLmax | Manufacturer Lmax | cd/m²"], "{unit.acrForm}"),
    heading("Luminance Uniformity and Matching", 3, and("{unit.acrForm}", BARCO)),
    uniformityReadings(and("{unit.acrForm}", BARCO, performed("uniformity"))),
    notes("acr", "{unit.acrForm}"),
    results("ACR workstation form", "{unit.acrForm}"),
    tw("Required: any identified monitor blemish that could interfere with clinical information must be removed; the ACR DM phantom image must be free of clinically "
      + "significant artifacts; fiber score ≥ 2.0, speck group score ≥ 3.0, mass score ≥ 2.0; measured distance of the wax insert 70.0 ± 14.0 mm; test pattern image quality "
      + "must pass all visual tests; Lmin within ±30 % and Lmax within ±10 % of the manufacturer's specifications (or, if not available, Lmin ≤ 1.5 cd/m² and Lmax ≥ 420 cd/m²); "
      + "luminance uniformity ≤ 30 % and luminance matching ≤ 20 %; GSDF within ±10 % of the targeted contrast response; the manufacturer's automated tests must pass. "
      + "Recommended: ambient light appropriate for mammography, 45 lux maximum. Phantom failures and significant monitor cleanliness defects must be corrected before clinical use; "
      + "all other required tests within 30 days.", "{unit.acrForm}"),
    ...k.back()];
  k.writeTemplate({ file, name, scope: "Mammography (Monitor)", body, description, changeNote });
}

build({ title: "Mammography Monitor Physics Evaluation", file: "mammography-monitor.olympus-template.json", name: "Mammography (Monitor)",
  description: "Matches the practice's Monitors Excel report pages (Barco, DBI, Eizo, JVC and the ACR workstation form).",
  changeNote: "From the practice's Monitors templates: ACR V1, Barco V9, DBI V4, Eizo V1, JVC V1." });
build({ title: "Mammography Monitor Physics Oversight", file: "mammography-monitor-oversight.olympus-template.json", name: "Mammography (Monitor) Oversight",
  description: "Matches the practice's Barco Oversight Excel report pages: the same layout as the evaluation, titled Oversight (set Measurements made with to Oversight).",
  changeNote: "From the practice's Barco Oversight template V6 (May 2025)." });
