// Builds the Mammography (Monitor) suite from the practice's review workstation templates in
// ReportTemplates/Report Templates/Mammography/Monitors: ACR V1 (Jun 2024), Barco V9 (Feb 2026), Barco Oversight V6 (May 2025),
// DBI V4 (Jan 2026), Eizo V1 (Jun 2025) and JVC V1 (Jan 2024).
// Run: node build-suites.mjs   Writes mammography-monitor.olympus-suite.json next to this file.
//
// One suite. The Barco, Hologic (SecurView, Barco hardware), Double Black Imaging, Eizo and JVC templates are layers; the ACR
// "11. Radiologist Workstation Monitor QC" form is a set of tests gated by the unit field "ACR workstation QC form" (acrForm);
// the Oversight template is the same Barco suite with the measurement source set to "Oversight" (a visit type, not a unit property).
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reading, calc, choice, textCol, fixed, constants, writeSuite } from "../common/suite-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const rows = (n) => Array.from({ length: n }, (_, i) => i + 1);
const same = (n, v) => Array(n).fill(v);
const PF = ["Pass", "Fail", "N/A"], YN = ["Yes", "No", "N/A"];
// Monitors down the rows (the Excel has one column per monitor); a row is used only when a reading is entered, so a
// single-monitor workstation fills row 1 only.
const MON = ["Monitor 1 (left or only)", "Monitor 2 (right)"];
const worstAbs = (l) => `max(max(${l}), -min(${l}))`;
const fails = (page, table, n, col = "answer", value = "Fail") => rows(n).map((i) =>
  `cases(1 "if" {data.${page}.${table}.${col}.${i}} = "${value}", 0 "otherwise")`).join(" + ");
// Failures over a pair of monitor columns (m1, m2) of an item table.
const failsPair = (page, table, n, value = "Fail") => rows(n).map((i) => ["m1", "m2"].map((c) =>
  `cases(1 "if" {data.${page}.${table}.${c}.${i}} = "${value}", 0 "otherwise")`).join(" + ")).join(" + ");

// ---- the visual check lists, per template ------------------------------------------------------------------------
const TG18_BARCO = ["Artifacts, Non-uniformities", "Grayscale Continuity", "0% - 5% Contrast", "95% - 100% Contrast", "Gray Steps", "Alphanumerics",
  "Line-pairs (center)", "Line-pairs (corners)"];
const TG18_DBI = ["Clean Screen", "Pixel Defects", "Pixel Ghosting", "Geometrical Distortion", "Gray Ramps", "Gray steps", "0-5% Contrast", "95-100% Contrast",
  "Low Contrast Letters"];
const SMPTE_EIZO = ["High-contrast bar patterns", "Low-contrast patterns", "Shadow, overshoot, ghosting, artifacts", "Grayscale steps, 5%-0%, & 95%-100%"];
const SMPTE_JVC = ["Black-in-White & White-in-Black Levels", "Grayscale Display Function", "0-5%, 95-100% Contrast", "Artifact / Noise"];
const ACR_PATTERN = ["Test pattern centered appropriately?", "0%-5% contrast boxes visible?", "95%-100% contrast boxes visible?", "Alphanumerics sharp and legible?",
  "3 \"Quality Control\" patches visible (TG18)?", "Line-pair images distinct (center)?", "Line-pair images distinct (corners)?", "Grayscale ramps smooth?"];
// No answer defaults to Pass (an untouched session is Incomplete). Monitor 2 defaults to N/A (the single-monitor workstation).
const monitorPair = (n) => [choice("m1", "Monitor 1 (left or only)", PF), choice("m2", "Monitor 2 (right)", PF, same(n, "N/A"))];

// ---- pages -------------------------------------------------------------------------------------------------------
const pages = [
  { id: "conditions", name: "Viewing Conditions", tables: [
    { id: "source", label: "Measurement source", rowLabel: "Question", rows: fixed(["Measurements made with"]),
      columns: [choice("answer", "Source", ["Photometer", "Oversight"], ["Photometer"])] },
    { id: "cleanliness", label: "Display screen cleanliness", rowLabel: "Check", rows: fixed(["Are all monitors free from dust, fingerprints and other marks?"]),
      columns: [choice("answer", "Pass / Fail", PF)] },
    { id: "setup", label: "Environmental conditions", rowLabel: "Condition", rows: fixed(["Display position(s)", "Room light(s)", "Desk light(s)", "Other light(s)"]),
      columns: [textCol("value", "Setting")] },
    { id: "illuminance", label: "Ambient illuminance on the surface of the display(s)", rowLabel: "Measurement location", rows: fixed(MON),
      columns: [reading("lux", "Measured illuminance", "lux"), textCol("note", "Notes")] },
    { id: "stable", label: "Illuminance stability", rowLabel: "Check", rows: fixed(["Measurement is stable, ± 5 lux over 1 minute"]),
      columns: [choice("answer", "Yes / No", ["Yes", "No"])] },
  ] },
  { id: "luminance", name: "Luminance and Calibration", tables: [
    { id: "lum", label: "Compliance test / luminance and grayscale calibration", rowLabel: "Monitor", rows: fixed(MON), columns: [
      textCol("serial", "Monitor serial number"), textCol("gamma", "Gamma setting"),
      reading("cal", "Calibration level (white luminance target)", "cd/m²"), reading("lmax", "Lmax", "cd/m²"), reading("lmin", "Lmin", "cd/m²"),
      reading("lamb", "Lamb", "cd/m²"), reading("mfrLmax", "Manufacturer recommended Lmax (0 if not available)", "cd/m²", [0, 0]),
      reading("mfrLmin", "Manufacturer recommended Lmin (0 if not available)", "cd/m²", [0, 0]), reading("offset", "Low-level luminance offset", "cd/m²"),
      reading("gsdfErr", "Luminance response (maximum GSDF error)", "%"),
      calc("whiteDiff", "% Difference of Lmax", "({lmax} - {cal}) / {lmax} times 100", "%", 2),
      calc("ratio", "Lmax / Lmin", "{lmax} / {lmin}", null, 0), calc("ambRatio", "Lmin / Lamb", "{lmin} / {lamb}", null, 2),
      calc("lminFail", "Lmin outside limit (1 = yes)",
        'cases(1 "if" {mfrLmin} > 0 and abs({lmin} - {mfrLmin}) / {mfrLmin} times 100 > {const.lminTol}, 1 "if" {mfrLmin} <= 0 and {lmin} > {const.lminAbsMax}, 0 "otherwise")', null, 0),
      calc("lmaxFail", "Lmax outside limit (1 = yes)",
        'cases(1 "if" {mfrLmax} > 0 and abs({lmax} - {mfrLmax}) / {mfrLmax} times 100 > {const.lmaxTol}, 1 "if" {mfrLmax} <= 0 and {lmax} < {const.lmaxAbsMin}, 0 "otherwise")', null, 0),
    ] },
    { id: "ageCheck", label: "Luminance check (equipment older than five years)", rowLabel: "Monitor", rows: fixed(MON), columns: [
      choice("performed", "Performed (older than five years)?", ["Yes", "No"], same(2, "No")),
      textCol("dom", "Date of manufacture"), reading("calLum", "Calibrated luminance", "cd/m²"), reading("measLum", "Measured luminance", "cd/m²"),
      calc("pctErr", "Percent error", "({measLum} - {calLum}) / {calLum} times 100", "%", 2),
    ] },
  ] },
  { id: "image", name: "Image Quality", tables: [
    { id: "pattern", label: "Pattern assessment (TG18 or SMPTE)", rowLabel: "Check", rows: fixed(TG18_BARCO), columns: monitorPair(TG18_BARCO.length) },
    { id: "un80", label: "Uniformity pattern assessment (visual)", rowLabel: "Check", rows: fixed(["TG18-UN80 pattern assessment"]), columns: monitorPair(1) },
    { id: "temporal", label: "Visual check of temporal response", rowLabel: "Check",
      rows: fixed(["RapidFrame-corrected half of the display is brighter than the uncorrected half?"]), columns: [choice("answer", "Pass / Fail", PF)] },
  ] },
  { id: "uniformity", name: "Luminance Uniformity", tables: [
    { id: "method", label: "Uniformity assessment", rowLabel: "Question", rows: fixed(["Uniformity assessed by"]),
      columns: [choice("answer", "Method", ["Measured", "Visual"], ["Measured"])] },
    { id: "readings", label: "Luminance uniformity (five points)", rowLabel: "Monitor", rows: fixed(MON), columns: [
      choice("level", "Test level", ["IS 100%", "DIN 50%", "TG-18 80%", "TG-18 10%"], same(2, "TG-18 80%")),
      reading("center", "Center", "cd/m²"), reading("ul", "Upper Left", "cd/m²"), reading("ur", "Upper Right", "cd/m²"),
      reading("lr", "Lower Right", "cd/m²"), reading("ll", "Lower Left", "cd/m²"),
      calc("lmax", "Max", "max({center}, {ul}, {ur}, {lr}, {ll})", "cd/m²", 1), calc("lmin", "Min", "min({center}, {ul}, {ur}, {lr}, {ll})", "cd/m²", 1),
      calc("dev", "Maximum luminance deviation", "200 times ({lmax} - {lmin}) / ({lmax} + {lmin})", "%", 2),
    ] },
  ] },
  { id: "acr", name: "ACR Workstation Form", tables: [
    { id: "ambient", label: "Ambient light", rowLabel: "Check", rows: fixed(["Are ambient light conditions adequate for DM?"]),
      columns: [choice("answer", "Yes / No", ["Yes", "No"])] },
    { id: "condition", label: "Monitor condition", rowLabel: "Check", rows: fixed(["Significant findings"]),
      columns: [choice("answer", "Pass / Fail", PF)] },
    { id: "monitor", label: "ACR DM phantom, distance, GSDF and manufacturer tests", rowLabel: "Monitor", rows: fixed(MON), columns: [
      choice("artifacts", "Artifacts", ["Pass", "Fail"]), reading("fiber", "Fiber score"), reading("speck", "Speck group score"), reading("mass", "Mass score"),
      reading("dist", "Distance parallel to A-C axis", "mm"),
      choice("gsdf", "GSDF within ±10 % of target", PF), choice("mfrTest", "Manufacturer automated tests", PF),
      calc("phantomFail", "Phantom checks failed",
        'cases(1 "if" {artifacts} = "Fail", 0 "otherwise") + cases(1 "if" {fiber} < {const.fiberMin}, 0 "otherwise") + cases(1 "if" {speck} < {const.speckMin}, 0 "otherwise") + cases(1 "if" {mass} < {const.massMin}, 0 "otherwise")', null, 0),
      calc("distErr", "Deviation from 70 mm", "abs({dist} - {const.distanceNominal})", "mm", 1),
      calc("gsdfFail", "GSDF failed (1 = yes)", 'cases(1 "if" {gsdf} = "Fail", 0 "otherwise")', null, 0),
      calc("mfrFail", "Manufacturer test failed (1 = yes)", 'cases(1 "if" {mfrTest} = "Fail", 0 "otherwise")', null, 0),
    ] },
    { id: "pattern", label: "Test pattern image quality", rowLabel: "Check", rows: fixed(ACR_PATTERN), columns: [
      choice("m1", "Monitor 1 (left or only)", YN), choice("m2", "Monitor 2 (right)", YN, same(ACR_PATTERN.length, "N/A"))] },
  ] },
];

// A Comments box under the sections (the Excel sheets have several): a one-row table with a text column on each page.
const COMMENTS = { id: "comments", label: "Comments", rowLabel: "", rows: fixed(["Comments"]), columns: [textCol("text", "Comments")] };
for (const id of ["conditions", "luminance", "image", "uniformity", "acr"]) pages.find((p) => p.id === id).tables.push(COMMENTS);

// ---- tests -------------------------------------------------------------------------------------------------------
const test = (id, name, section, formula, o = {}) => {
  const t = { id, name, section, inputs: [] };
  if (o.kind) t.kind = o.kind;
  t.formula = formula;
  if (o.unit != null) t.resultUnit = o.unit;
  t.decimals = o.decimals ?? 2;
  const limits = {};
  if (o.min != null) limits.min = String(o.min);
  if (o.max != null) limits.max = String(o.max);
  if (o.minExclusive) limits.minExclusive = true;   // strict: a result equal to min fails; the report prints "> min"
  if (o.maxExclusive) limits.maxExclusive = true;
  if (Object.keys(limits).length) t.limits = limits;
  for (const k of ["applies", "when", "criteria", "reference", "walkthrough"]) if (o[k]) t[k] = o[k];
  return t;
};
const wt = (purpose, steps) => ({ purpose, steps });
const photometer = "{data.conditions.source.answer.1} = \"Photometer\"";
const UN = "{data.uniformity.method.answer.1}";
const TG = "AAPM TG18 / AAPM MPPG 17 (quality management of mammography review workstation displays)";
const ACR = "ACR Digital Mammography QC Manual, Radiologist Workstation Monitor QC form";
const BARCO = "Barco recommended quality assurance for mammography display systems";

const tests = [
  test("cleanliness", "Display Screen Cleanliness", "Display condition", fails("conditions", "cleanliness", 1),
    { unit: "failed checks", decimals: 0, max: 0, criteria: "All monitors free from dust, fingerprints and other marks", reference: BARCO,
      walkthrough: wt("Check that every display of the workstation is clean and free of marks.", ["Turn the displays on and view a mid-gray pattern.", "Look for dust, fingerprints and other marks.", "Choose Pass or Fail on the Viewing Conditions page."]) }),
  test("illuminance", "Ambient Illuminance on Surface of Display(s)", "Viewing conditions", "mean({data.conditions.illuminance.lux})",
    { unit: "lux", decimals: 2, max: "{const.illuminanceLimit}", criteria: "Average ambient illuminance on the display surface ≤ 20 lux (40 lux for the Barco 12 MP displays)", reference: BARCO, applies: photometer,
      walkthrough: wt("Measure the room light falling on each display with the photometer's illuminance probe.", ["Record the room, desk and other lights in the Environmental conditions table.", "Place the illuminance probe on the face of each display with the display showing a dark pattern.", "Enter the illuminance and any note for each monitor; the average is the result."]) }),
  test("whiteLevel", "White Level Performance", "Luminance and calibration", worstAbs("{data.luminance.lum.whiteDiff}"),
    { unit: "%", decimals: 2, max: "{const.whiteLevelLimit}", criteria: "|Lmax - calibration level| / Lmax ≤ 6 %", reference: BARCO,
      walkthrough: wt("Compare the measured maximum luminance with the calibration level the display was set to.", ["Display the white (maximum) luminance pattern and measure Lmax with the photometer, or read it from the manufacturer's QC software.", "Enter the calibration level, Lmax, Lmin and Lamb for each monitor.", "The percent difference of Lmax is calculated; the largest absolute difference is the result."]) }),
  test("luminanceResponse", "Luminance Response (Maximum GSDF Error)", "Luminance and calibration", worstAbs("{data.luminance.lum.gsdfErr}"),
    { unit: "%", decimals: 2, max: "{const.gsdfLimit}", criteria: "Luminance response within 10 % of the DICOM GSDF", reference: TG,
      walkthrough: wt("Check that the display follows the DICOM grayscale standard display function.", ["Run the luminance response (GSDF) measurement with the photometer or read the result from the manufacturer's QC software.", "Enter the maximum error from the GSDF in percent for each monitor.", "The largest absolute error is the result."]) }),
  test("pattern", "Image Quality (Visual Pattern Assessment)", "Image quality", failsPair("image", "pattern", TG18_BARCO.length),
    { unit: "failed checks", decimals: 0, max: 0, criteria: "Every item of the TG18 pattern assessment passes", reference: TG,
      walkthrough: wt("Look at the TG18 test pattern on each display and judge each item.", ["Display the TG18-QC pattern in a dimmed room.", "Judge each item (artifacts, grayscale continuity, 0-5 % and 95-100 % contrast, gray steps, alphanumerics, line-pairs) and choose Pass or Fail for each monitor.", "Choose N/A for monitor 2 when the workstation has one monitor."]) }),
  test("uniformity", "Luminance Uniformity", "Luminance uniformity", "max({data.uniformity.readings.dev})",
    { unit: "%", decimals: 2, max: "{const.uniformityLimit}", criteria: "Maximum luminance deviation across the five points ≤ 30 %", reference: TG,
      applies: `${UN} = "Measured"`,
      walkthrough: wt("Measure the luminance at the centre and four corners of a uniform pattern.", ["Display the uniformity pattern (TG18-UNL80 or the manufacturer's) and choose its level.", "Measure the luminance at the centre and the four corner positions of each monitor.", "The maximum luminance deviation, 200 x (Max - Min) / (Max + Min), is calculated; the largest of the monitors is the result."]) }),
  test("uniformityVisual", "Luminance Uniformity (Visual)", "Luminance uniformity", fails("image", "un80", 1, "m1") + " + " + fails("image", "un80", 1, "m2"),
    { unit: "failed checks", decimals: 0, max: 0, criteria: "TG18-UN80 pattern shows no visible non-uniformity", reference: TG,
      applies: `${UN} = "Visual"`,
      walkthrough: wt("Judge the uniformity pattern by eye when no luminance readings are taken.", ["Display the TG18-UN80 pattern on each monitor.", "Choose Pass or Fail for each monitor on the Image Quality page.", "Set the uniformity method to Visual on the Luminance Uniformity page."]) }),
];

// The ACR form (the practice's "ACR V1 Jun 2024" template): applies when the unit's ACR workstation form field is Yes.
const acrOnly = "{unit.acrForm}";
tests.push(
  test("acrAmbient", "ACR: Ambient Light Adequate for Digital Mammography", "ACR workstation form", fails("acr", "ambient", 1, "answer", "No"),
    { unit: "failed checks", decimals: 0, max: 0, criteria: "Ambient light conditions adequate for digital mammography (45 lux maximum is recommended)", reference: ACR, when: acrOnly,
      walkthrough: wt("Judge whether the reading room lighting suits mammography.", ["Look at the room lighting with the reading room as the radiologists use it.", "Answer Yes or No on the ACR Workstation Form page."]) }),
  test("acrCondition", "ACR: Monitor Condition", "ACR workstation form", fails("acr", "condition", 1),
    { unit: "failed checks", decimals: 0, max: 0, criteria: "No monitor blemish that could interfere with clinical information", reference: ACR, when: acrOnly,
      walkthrough: wt("Look for blemishes on each monitor.", ["Display a mid-gray pattern and inspect the screens.", "Choose Fail when a blemish could interfere with clinical information."]) }),
  test("acrPhantom", "ACR: DM Phantom Evaluation", "ACR workstation form", "max({data.acr.monitor.phantomFail})",
    { unit: "failed checks", decimals: 0, max: 0, criteria: "No clinically significant artifacts; fiber score ≥ 2.0, speck group score ≥ 3.0, mass score ≥ 2.0", reference: ACR, when: acrOnly,
      walkthrough: wt("Score the ACR DM phantom image on each monitor.", ["Display the ACR DM phantom image acquired on a digital mammography unit of the facility.", "Judge artifacts and score the fibers, speck groups and masses for each monitor.", "Enter the scores; the checks below the minimum are counted."]) }),
  test("acrDistance", "ACR: Distance Measurement", "ACR workstation form", "max({data.acr.monitor.distErr})",
    { unit: "mm", decimals: 1, max: "{const.distanceTol}", criteria: "Measured distance of the wax insert parallel to the A-C axis 70.0 ± 14.0 mm", reference: ACR, when: acrOnly,
      walkthrough: wt("Measure the wax insert of the ACR DM phantom image with the workstation's distance tool.", ["Measure the insert parallel to the A-C axis on each monitor.", "Enter the measured distance in mm; the deviation from 70 mm is the result."]) }),
  test("acrPattern", "ACR: Test Pattern Image Quality", "ACR workstation form", failsPair("acr", "pattern", ACR_PATTERN.length, "No"),
    { unit: "failed checks", decimals: 0, max: 0, criteria: "All test pattern visual checks answered Yes", reference: ACR, when: acrOnly,
      walkthrough: wt("Judge the TG18-QC, SMPTE or other test pattern on each monitor.", ["Display the test pattern.", "Answer each question Yes or No for each monitor; choose N/A for monitor 2 on a single-monitor workstation."]) }),
  test("acrLmin", "ACR: Lmin Meets Manufacturer Recommendation", "ACR workstation form", "max({data.luminance.lum.lminFail})",
    { unit: "monitors outside limit", decimals: 0, max: 0, criteria: "Lmin within ±30 % of the manufacturer's value (or, if not available, ≤ 1.5 cd/m²)", reference: ACR, when: acrOnly,
      walkthrough: wt("Compare the measured minimum luminance with the manufacturer's recommendation.", ["Measure Lmin with the photometer.", "Enter Lmin and the manufacturer's recommended Lmin (leave 0 when it is not available)."]) }),
  test("acrLmax", "ACR: Lmax Meets Manufacturer Recommendation", "ACR workstation form", "max({data.luminance.lum.lmaxFail})",
    { unit: "monitors outside limit", decimals: 0, max: 0, criteria: "Lmax within ±10 % of the manufacturer's value (or, if not available, ≥ 420 cd/m²)", reference: ACR, when: acrOnly,
      walkthrough: wt("Compare the measured maximum luminance with the manufacturer's recommendation.", ["Measure Lmax with the photometer.", "Enter Lmax and the manufacturer's recommended Lmax (leave 0 when it is not available)."]) }),
  test("acrMatching", "ACR: Luminance Matching", "ACR workstation form",
    'cases(0 "if" count({data.uniformity.readings.center}) = 1, abs({data.uniformity.readings.center.1} - {data.uniformity.readings.center.2}) / mean({data.uniformity.readings.center}) times 100 "otherwise")',
    { unit: "%", decimals: 2, max: "{const.matchingLimit}", criteria: "Center luminance of the left and right monitors differs by ≤ 20 % (a single monitor passes)", reference: ACR, when: acrOnly,
      walkthrough: wt("Compare the luminance of the two monitors of the workstation.", ["Enter the centre luminance of each monitor on the Luminance Uniformity page.", "The percent difference of the two centre values is the result; a single-monitor workstation needs no entry."]) }),
  test("acrGsdf", "ACR: DICOM GSDF Contrast Response", "ACR workstation form", "max({data.acr.monitor.gsdfFail})",
    { unit: "monitors failed", decimals: 0, max: 0, criteria: "Measured contrast response within ±10 % of the targeted contrast response (if available)", reference: ACR, when: acrOnly,
      walkthrough: wt("Record whether the contrast response follows the DICOM GSDF.", ["Use the manufacturer's QC software or a luminance response measurement.", "Choose Pass, Fail or N/A for each monitor."]) }),
  test("acrMfrTest", "ACR: Manufacturer Automated Tests", "ACR workstation form", "max({data.acr.monitor.mfrFail})",
    { unit: "monitors failed", decimals: 0, max: 0, criteria: "The most recent set of the manufacturer's automated tests passes (one failed test = Fail)", reference: ACR, when: acrOnly,
      walkthrough: wt("Review the most recent automated test results of the manufacturer's QC software.", ["Open the QC software's results for each monitor.", "Choose Fail if any test failed, Pass if all passed, or N/A when there are none."]) }),
);

// ---- layers: the vendor templates --------------------------------------------------------------------------------
const patchPattern = (labels) => ({ op: "patchPage", id: "image", set: { tables: { pattern: { rows: { labels },
  columns: { m2: { defaults: same(labels.length, "N/A") } } } } } });
const patchPatternTest = (labels, name, purposeSteps) => ({ op: "patch", id: "pattern", set: { name, formula: failsPair("image", "pattern", labels.length),
  walkthrough: wt(`Look at the ${name.includes("SMPTE") ? "SMPTE" : "TG18"} test pattern on each display and judge each item.`, purposeSteps) } });
const patchMethod = (method) => ({ op: "patchPage", id: "uniformity", set: { tables: { method: { columns: { answer: { defaults: [method] } } } } } });
// The templates without a luminance uniformity section keep the test only for the ACR form.
const onlyAcr = (method) => ({ when: "{unit.acrForm}", applies: `${UN} = "${method}"` });

const barcoTemporal = test("temporal", "Visual Check of Temporal Response", "Image quality", fails("image", "temporal", 1),
  { unit: "failed checks", decimals: 0, max: 0, criteria: "The RapidFrame-corrected half of the display is brighter than the uncorrected half (not required for the MDNC-6121 and MDNG-6221)",
    reference: BARCO, applies: photometer, when: '{unit.model} != "MDNC-6121" and {unit.model} != "MDNG-6221"',
    walkthrough: wt("Check the RapidFrame temporal response of the display.", ["Display the RapidFrame test pattern with the correction on in one half of the display.", "Choose Pass when the corrected half is brighter than the uncorrected half."]) });
const barcoAge = test("ageCheck", "Luminance Check (Equipment Older Than Five Years)", "Luminance and calibration", worstAbs("{data.luminance.ageCheck.pctErr}"),
  { unit: "%", decimals: 2, max: "{const.ageErrorLimit}", criteria: "Measured luminance within 15 % of the calibrated luminance; only for equipment more than five years old", reference: BARCO,
    applies: '{data.luminance.ageCheck.performed.1} = "Yes"',
    walkthrough: wt("Compare the luminance measured now with the calibrated luminance of the old display.", ["Set Performed to Yes only when the display is more than five years old.", "Enter the date of manufacture, the calibrated luminance and the luminance measured with the photometer.", "The percent error is calculated; the largest absolute error is the result."]) });

const barcoLayer = (make) => ({ make, note: `${make}: also checks the temporal response (RapidFrame, not the MDNC-6121 and MDNG-6221) and the luminance check of equipment older than five years; luminance uniformity only for the ACR form`,
  ops: [{ op: "add", after: "pattern", test: barcoTemporal }, { op: "add", after: "luminanceResponse", test: barcoAge },
    { op: "patch", id: "uniformity", set: onlyAcr("Measured") }, { op: "patch", id: "uniformityVisual", set: onlyAcr("Visual") }] });
// Barco 12 MP displays (and Hologic SecurView displays with them) allow 40 lux of ambient illuminance.
const twelveMp = (make, model) => ({ make, model, note: `${model}: ambient illuminance limit 40 lux (12 MP display)`,
  ops: [{ op: "patch", id: "illuminance", set: { limits: { max: "40" }, criteria: "Average ambient illuminance on the display surface ≤ 40 lux (12 MP display)" } }] });

const eizoTests = [
  test("illuminanceStable", "Illuminance Measurement Stability", "Viewing conditions", fails("conditions", "stable", 1, "answer", "No"),
    { unit: "failed checks", decimals: 0, max: 0, criteria: "Measurement is stable, ± 5 lux over 1 minute", reference: "Eizo MQSA quality control manual", applies: photometer,
      walkthrough: wt("Check that the illuminance reading is steady.", ["Watch the illuminance reading for one minute.", "Answer Yes when it stays within ± 5 lux."]) }),
  test("eizoRatio", "L'max / L'min", "Luminance and calibration", "min({data.luminance.lum.ratio})",
    { unit: "", decimals: 2, min: "{const.eizoRatioMin}", minExclusive: true, criteria: "L'max / L'min > 250 (exactly 250 fails)", reference: "Eizo MQSA quality control manual",
      walkthrough: wt("Check the luminance ratio of the display.", ["Enter L'max and L'min for each monitor.", "The ratio is calculated; the smallest of the monitors is the result."]) }),
  test("eizoLmax", "L'max", "Luminance and calibration", "min({data.luminance.lum.lmax})",
    { unit: "cd/m²", decimals: 2, min: "{const.eizoLmaxMin}", minExclusive: true, criteria: "L'max > 450 cd/m² (exactly 450 fails)", reference: "Eizo MQSA quality control manual",
      walkthrough: wt("Check the maximum luminance of the display.", ["Enter L'max for each monitor.", "The smallest of the monitors is the result."]) }),
  test("eizoAmbient", "Lamb Relative to L'min", "Luminance and calibration", "min({data.luminance.lum.ambRatio})",
    { unit: "", decimals: 2, min: "{const.eizoAmbientFactor}", minExclusive: true, criteria: "Lamb < L'min / 1.5 (L'min / Lamb > 1.5; exactly 1.5 fails)", reference: "Eizo MQSA quality control manual",
      walkthrough: wt("Check that room light reflected from the display is small against the darkest luminance.", ["Enter L'min and Lamb for each monitor.", "L'min / Lamb is calculated; the smallest of the monitors is the result."]) }),
];

// DBI (`O38 < 0.3`) and Eizo (`>= 30` fails) pass the uniformity strictly below 30 %; the ACR form says "<= 30 %". The strictness depends on the
// unit (the ACR workstation form field), so the layer has two tests: the strict one for units off the ACR form and an inclusive copy for the ACR form.
const uniBase = tests.find((t) => t.id === "uniformity");
const uniAcr = { ...uniBase, id: "uniformityAcr", when: "{unit.acrForm}", limits: { max: "{const.uniformityLimit}" },
  criteria: "Maximum luminance deviation across the five points ≤ 30 % (ACR workstation form)" };
const UNI_STRICT = [
  { op: "patch", id: "uniformity", set: { when: "not {unit.acrForm}", limits: { max: "{const.uniformityLimit}", maxExclusive: true }, criteria: "Maximum luminance deviation across the five points < 30 % (exactly 30 % fails)" } },
  { op: "add", after: "uniformity", test: uniAcr },
];
const overrides = [
  barcoLayer("Barco"), barcoLayer("Hologic"),
  ...["Barco", "Hologic"].flatMap((make) => ["MDMC-12133", "MDNC-12130", "MDMC-32133"].map((model) => twelveMp(make, model))),
  { make: "Double Black Imaging", note: "Double Black Imaging: GSDF calibration and conformance (white luminance within 10 % of target), five-point uniformity (test level IS 100 %), nine-item visual acceptance check; no viewing conditions test",
    ops: [{ op: "remove", id: "cleanliness" }, { op: "remove", id: "illuminance" }, { op: "remove", id: "luminanceResponse" }, { op: "remove", id: "uniformityVisual" },
      { op: "patch", id: "whiteLevel", set: { limits: { max: "10" }, criteria: "|White luminance value - target| / value ≤ 10 % (percentage deviation from nominal)" } },
      ...UNI_STRICT,
      patchPattern(TG18_DBI), patchPatternTest(TG18_DBI, "Visual Acceptance Check (TG18-QC Pattern Assessment)",
        ["Display the TG18-QC pattern.", "Judge each item of the visual acceptance check and choose Pass or Fail for each monitor.", "Choose N/A for monitor 2 when the workstation has one monitor."]),
      { op: "patchPage", id: "uniformity", set: { tables: { readings: { columns: { level: { defaults: same(2, "IS 100%") } } } } } }] },
  { make: "Eizo", note: "Eizo: SMPTE pattern assessment, uniformity by visual TG18-UN80 or measured TG18-UNL80, luminance and grayscale calibration criteria",
    ops: [{ op: "remove", id: "cleanliness" }, { op: "add", after: "illuminance", test: eizoTests[0] }, { op: "add", after: "whiteLevel", test: eizoTests[1] },
      { op: "add", after: "eizoRatio", test: eizoTests[2] }, { op: "add", after: "eizoLmax", test: eizoTests[3] },
      { op: "patch", id: "whiteLevel", set: { limits: { max: "10", maxExclusive: true }, criteria: "|L'max - calibration level| / L'max < 10 % (exactly 10 % fails)" } },
      { op: "patch", id: "luminanceResponse", set: { limits: { max: "10", maxExclusive: true }, criteria: "Luminance response error < 10 % (exactly 10 % fails)" } },
      ...UNI_STRICT,
      patchPattern(SMPTE_EIZO), patchPatternTest(SMPTE_EIZO, "Image Quality Check (SMPTE Pattern Assessment)",
        ["Display the SMPTE pattern.", "Judge each item and choose Pass or Fail for each monitor.", "Choose N/A for monitor 2 when the workstation has one monitor."]),
      patchMethod("Visual")] },
  { make: "JVC", note: "JVC: SMPTE pattern assessment, uniformity checked visually with TG18-UN80, calibration with a gamma setting",
    ops: [{ op: "remove", id: "cleanliness" },
      patchPattern(SMPTE_JVC), patchPatternTest(SMPTE_JVC, "Image Quality Check (SMPTE Pattern Assessment)",
        ["Display the SMPTE pattern.", "Judge each item and choose Pass or Fail for each monitor.", "Choose N/A for monitor 2 when the workstation has one monitor."]),
      patchMethod("Visual"), { op: "patch", id: "uniformity", set: onlyAcr("Measured") }] },
];

const consts = constants([
  ["whiteLevelLimit", 6, "%", "White level performance limit (Lmax against calibration level)"], ["gsdfLimit", 10, "%", "Luminance response (GSDF error) limit"],
  ["illuminanceLimit", 20, "lux", "Ambient illuminance limit on the display surface"], ["uniformityLimit", 30, "%", "Luminance uniformity limit"],
  ["ageErrorLimit", 15, "%", "Luminance check limit for equipment older than five years"],
  ["fiberMin", 2, "", "ACR DM phantom minimum fiber score"], ["speckMin", 3, "", "ACR DM phantom minimum speck group score"], ["massMin", 2, "", "ACR DM phantom minimum mass score"],
  ["distanceNominal", 70, "mm", "ACR DM phantom wax insert distance"], ["distanceTol", 14, "mm", "ACR distance measurement tolerance"],
  ["lminTol", 30, "%", "ACR Lmin tolerance about the manufacturer's value"], ["lmaxTol", 10, "%", "ACR Lmax tolerance about the manufacturer's value"],
  ["lminAbsMax", 1.5, "cd/m²", "ACR Lmin limit when the manufacturer's value is not available"], ["lmaxAbsMin", 420, "cd/m²", "ACR Lmax limit when the manufacturer's value is not available"],
  ["matchingLimit", 20, "%", "ACR luminance matching limit between the monitors"],
  ["eizoRatioMin", 250, "", "Eizo L'max / L'min minimum"], ["eizoLmaxMin", 450, "cd/m²", "Eizo L'max minimum"], ["eizoAmbientFactor", 1.5, "", "Eizo L'min / Lamb minimum"],
]);

writeSuite({ dir: here, file: "mammography-monitor.olympus-suite.json", modality: "Mammography (Monitor)", name: "Mammography (Monitor)",
  description: "Annual mammography review workstation display evaluation (TG18 / MPPG 17; Barco, Hologic, Double Black Imaging, Eizo and JVC layers; ACR workstation form)",
  changeNote: "From the practice's Monitors templates: ACR V1 (Jun 2024), Barco V9 (Feb 2026), Barco Oversight V6 (May 2025), DBI V4 (Jan 2026), Eizo V1 (Jun 2025), JVC V1 (Jan 2024).",
  definition: { equipment: ["Calibrated photometer (luminance meter) with illuminance probe", "TG18-QC, TG18-UN80/UNL80 and SMPTE test patterns", "ACR DM phantom image (ACR workstation form)"],
    generalNotes: ["Built from the practice's Monitors templates. Monitors are down the rows (monitor 2 is left empty on a single-monitor workstation). "
      + "Set Measurements made with to Oversight when the physicist reviews the site's own QC software results instead of measuring."],
    constants: consts, pages, tests, overrides } });
