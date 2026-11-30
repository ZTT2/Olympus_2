// Builds the Dental (CBCT) suite from the practice's two completed CBCT annual workbooks (there is no blank template):
//   Carestream CS 8100 3D  (Pac Endo CBCT Nordstrom Tower 6_22_2020.xlsx: kV and Dosimetry, Image Quality Testing, Monitor)
//   iCAT FLX               (SMG 600 Broadway Suite 460 5_7_2019.xlsx: Image Quality and Dosimetry)
// Run: node build-cbct.mjs. Writes dental-cbct.olympus-suite.json next to this file.
// The base is what both workbooks and the regulations share (kV, HVL, CTDIw and its year-on-year change, the display, the beam);
// each manufacturer's own tests are gated with `when` on the make brand, with that manufacturer's printed limits.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reading, calc, choice, fixed, constants, writeSuite } from "../common/suite-kit.mjs";
import { hvlMinimum, HVL_TEXT } from "./hvl.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const PF = ["Pass", "Fail", "N/A"], YN = ["Yes", "No"];
const findings = (n) => reading("findings", "Findings noted", "", Array(n).fill(0));   // a table needs a reading column (engine gap)
const carestream = '{unit.brand} = "Carestream"';
const icat = '{unit.brand} = "iCAT" or {unit.brand} = "i-CAT" or {unit.brand} = "Imaging Sciences"';

const G = "{data.generator.kvp";
const ACR_CT = [["Polyethylene", -107, -84], ["Acrylic", 110, 135], ["Teflon", 850, 970], ["Air", -1005, -970], ["Water", -7, 7]];
const acrByRow = (k) => "cases(" + ACR_CT.slice(0, -1).map((r, i) => `${r[k]} "if" {row.n} = ${i + 1}`).join(", ") + `, ${ACR_CT[ACR_CT.length - 1][k]} "otherwise")`;
const UNIF = ["Center of field", "3 o'clock", "6 o'clock", "9 o'clock", "12 o'clock"];

const pages = [
  // ---- base ----
  { id: "generator", name: "kV and Technique",
    cells: [reading("tkv", "Test kV", "kV"), reading("tma", "Test mA", "mA"), reading("ttime", "Scan time", "s"), reading("tdap", "Dose (DAP)", "mGy-cm²")],
    tables: [{ id: "kvp", label: "kVp accuracy and reproducibility", rowLabel: "Station", rows: fixed(["Station 1", "Station 2"]),
      columns: [reading("set", "Nominal kVp", "kV"), reading("m1", "1", "kV"), reading("m2", "2", "kV"), reading("m3", "3", "kV"),
        calc("avg", "Mean", "mean({m1}, {m2}, {m3})", "kV", 2), calc("err", "% Error", "({avg} - {set}) / {set} times 100", "%", 2),
        calc("cv", "COV", "sd({m1}, {m2}, {m3}) / {avg} times 100", "%", 2)] }] },
  { id: "beam", name: "Beam Quality",
    cells: [reading("kvp", "kVp", "kV"), reading("hvl", "Unfors X2 HVL", "mm Al"),
      calc("req", "Pass Criteria", hvlMinimum("{data.beam.kvp}", "other"), "mm Al", 2), calc("margin", "Margin", "{data.beam.hvl} - {data.beam.req}", "mm Al", 2)] },
  { id: "dose", name: "CT Dose (CTDIw)",
    cells: [reading("pkv", "kV", "kV"), reading("pma", "mA", "mA"), reading("pscan", "Scan time", "s"), reading("pdap", "Dose (DAP)", "mGy-cm²"), reading("voxel", "Voxel size", "µm"),
      calc("isoMean", "Isocenter mean", "mean({data.dose.readings.iso})", "mR", 2), calc("topMean", "12 o'clock mean", "mean({data.dose.readings.top})", "mR", 2),
      calc("ctdiw", "CTDIw (current)", "((2 / 3) times {data.dose.topMean} + (1 / 3) times {data.dose.isoMean}) times {const.fFactor}", "mGy", 3),
      reading("last", "CTDIw (last year)", "mGy"),
      calc("change", "Percent difference", "({data.dose.ctdiw} - {data.dose.last}) / {data.dose.last} times 100", "%", 2)],
    tables: [{ id: "readings", label: "Pencil chamber measurements (16 cm phantom)", rowLabel: "Exposure", rows: fixed(["mR 1", "mR 2", "mR 3"]),
      columns: [reading("iso", "Isocenter", "mR"), reading("top", "12 o'clock", "mR")] }] },
  { id: "display", name: "Acquisition Display",
    cells: [calc("lmax", "Lmax", "max({data.display.patches.lum})", "cd/m²", 1), calc("lmin", "Lmin", "min({data.display.patches.lum})", "cd/m²", 1),
      calc("dev", "% Deviation", "2 times (max({data.display.patches.lum}) - min({data.display.patches.lum})) / (max({data.display.patches.lum}) + min({data.display.patches.lum})) times 100", "%", 1)],
    tables: [
      { id: "patches", label: "Luminance uniformity", rowLabel: "Pattern", rows: fixed(["Top Left", "Top Right", "Bottom Left", "Bottom Right", "Center"]), columns: [reading("lum", "Measured Luminance", "cd/m²")] },
      { id: "visual", label: "Visual assessment (SMPTE pattern)", rowLabel: "Check", rows: fixed(["95% patch visible", "5% patch visible", "Distortion acceptable", "Tearing or blurring absent", "Focus acceptable"]),
        columns: [choice("answer", "Pass / Fail", PF), findings(5)] }] },
  { id: "collimation", name: "Beam Collimation",
    cells: [reading("width", "Beam width", "mm"), reading("height", "Beam height", "mm"), reading("ckv", "kV", "kV"), reading("cma", "mA", "mA"), reading("ctime", "Scan time", "s")],
    tables: [{ id: "check", label: "Beam collimation", rowLabel: "Check", rows: fixed(["X-ray beam matches the selected field of view and stays within the receptor"]), columns: [choice("answer", "Pass / Fail", PF), findings(1)] }] },
  // ---- Carestream CS 8100 3D (the manufacturer's own limits) ----
  { id: "receptor", name: "Dose at the Receptor",
    cells: [calc("mean", "Mean dose", "mean({data.receptor.doses.dose})", "mGy", 2), calc("cov", "COV", "sd({data.receptor.doses.dose}) / mean({data.receptor.doses.dose}) times 100", "%", 3)],
    tables: [{ id: "doses", label: "Dose at the receptor, service-mode exposure", rowLabel: "Exposure", rows: fixed(["1", "2", "3"]), columns: [reading("dose", "Dose", "mGy")] }] },
  { id: "quality", name: "Image Quality (Carestream)",
    cells: [reading("snr", "SNR", ""), reading("hom", "Homogeneity", ""), reading("con", "Contrast value", ""),
      reading("sr10", "Spatial resolution at 0.1", "lp/mm"), reading("sr50", "Spatial resolution at 0.5", "lp/mm"),
      reading("aid", "Position aid: measured distance", "mm"), reading("distMm", "Distance accuracy (mm)", "mm"), reading("distUm", "Distance accuracy (µm)", "µm"),
      calc("aidDev", "Position aid deviation from 10 mm", "abs({data.quality.aid} - 10)", "mm", 2),
      calc("distMmErr", "Distance error (mm)", "abs({data.quality.distMm} - 40) / 40 times 100", "%", 2), calc("distUmErr", "Distance error (µm)", "abs({data.quality.distUm} - 150) / 150 times 100", "%", 2)] },
  // ---- iCAT FLX ----
  { id: "icat", name: "Image Quality (iCAT)",
    cells: [reading("resNow", "Observed resolution", "group"), reading("resPrev", "Previous year", "group"), calc("resChange", "Change from previous year", "{data.icat.resNow} - {data.icat.resPrev}", "groups", 0)],
    tables: [
      { id: "ctnum", label: "CT number accuracy (ACR values: for reference)", rowLabel: "Material", rows: fixed(ACR_CT.map((r) => r[0])),
        columns: [calc("lo", "Reference from", acrByRow(1), "HU", 0), calc("hi", "Reference to", acrByRow(2), "HU", 0), reading("hu", "CT #", "HU"),
          calc("fromRef", "Outside reference by", "max(max({lo} - {hu}, {hu} - {hi}), 0)", "HU", 0)] },
      { id: "unif", label: "CT number uniformity", rowLabel: "Position", rows: fixed(UNIF),
        columns: [reading("ct", "Mean CT number", "HU"), calc("var", "Variance from center", "abs({ct} - {data.icat.unif.ct.1})", "HU", 0),
          calc("over", "Beyond ± 10 HU by", "max({var} - 10, 0)", "HU", 0)] },
      { id: "artifacts", label: "Artifact evaluation", rowLabel: "Artifact", rows: fixed(["Streak artifacts", "Ring artifacts", "Other artifacts"]),
        columns: [choice("present", "Present?", YN), choice("answer", "Pass / Fail", PF), findings(3)] },
      { id: "judge", label: "Physicist's judgement (the manufacturer gives no criteria)", rowLabel: "Test", rows: fixed(["CT number accuracy", "CT number uniformity"]),
        columns: [choice("answer", "Pass / Fail", PF), findings(2)] },
    ] },
];

const test = (id, name, section, formula, o = {}) => {
  const t = { id, name, section, inputs: [], formula };
  if (o.kind) t.kind = o.kind;
  if (o.unit != null) t.resultUnit = o.unit;
  t.decimals = o.decimals ?? 2;
  const limits = {};
  if (o.min != null) limits.min = String(o.min);
  if (o.max != null) limits.max = String(o.max);
  if (Object.keys(limits).length) t.limits = limits;
  for (const k of ["when", "criteria", "reference"]) if (o[k]) t[k] = o[k];
  return t;
};
const worstAbs = (list) => `max(max(${list}), -min(${list}))`;
const failCount = (page, table, n, col = "answer") =>
  Array.from({ length: n }, (_, i) => `cases(1 "if" {data.${page}.${table}.${col}.${i + 1}} = "Fail", 0 "otherwise")`).join(" + ");
const MFR = "Manufacturer's specification";
const DENTAL = "AAPM Report 175; NCRP Report 177";

const tests = [
  // base
  test("kvpAccuracy", "kVp Accuracy", "Generator", worstAbs(`${G}.err}`), { unit: "%", max: 5, criteria: "Mean kVp within ± 5 % of the nominal (the CS 8100 3D manufacturer range: 76 to 84 kV at 80 kV)", reference: DENTAL + "; state regulations" }),
  test("kvpRepro", "kVp Reproducibility", "Generator", `max(${G}.cv})`, { unit: "%", max: 1, criteria: "COV ≤ 1 % over the exposures at a station (the workbook's printed criterion)", reference: "21 CFR 1020.31(b)" }),
  test("hvl", "Half-Value Layer (HVL)", "Beam quality", "{data.beam.margin}", { unit: "mm Al", min: 0, criteria: `HVL ≥ the 21 CFR 1020.30(m)(1) minimum for the kVp, "all other systems" column: ${HVL_TEXT.other}`, reference: "21 CFR 1020.30(m)(1) Table 1" }),
  test("ctdiw", "CTDIw", "CT dose", "{data.dose.ctdiw}", { kind: "informational", unit: "mGy", decimals: 3, criteria: "Recorded: (2/3 × 12 o'clock + 1/3 × isocenter) × 0.0087 mGy/mR, 16 cm phantom, 100 mm pencil chamber", reference: DENTAL }),
  test("ctdiwChange", "CTDIw Year-to-Year Change", "CT dose", "abs({data.dose.change})", { unit: "%", max: 10, criteria: "Current CTDIw within 10 % of last year's (the iCAT workbook's printed criterion; the CS 8100 workbook records the difference)", reference: DENTAL }),
  test("monitorUniformity", "Acquisition Display Luminance Uniformity", "Acquisition display", "{data.display.dev}", { unit: "%", max: 15, criteria: "% deviation of Lmax and Lmin < 15 %", reference: "AAPM TG-18" }),
  test("monitorVisual", "Acquisition Display Visual Assessment", "Acquisition display", failCount("display", "visual", 5), { unit: "failed items", decimals: 0, max: 0, criteria: "95 % and 5 % patches visible; no distortion, tearing, blurring or focus problem", reference: "AAPM TG-18" }),
  test("collimation", "X-Ray Beam Collimation", "Beam collimation", failCount("collimation", "check", 1), { unit: "failed", decimals: 0, max: 0, criteria: "Beam matches the selected field of view and stays within the receptor (width and height recorded)", reference: DENTAL }),
  // Carestream
  test("maxDose", "Maximum Dose at the Receptor", "Dose", "{data.receptor.mean}", { when: carestream, unit: "mGy", max: 12, criteria: "Average dose at the receptor < 12 mGy", reference: MFR }),
  test("doseRepro", "Dose Reproducibility", "Dose", "{data.receptor.cov}", { when: carestream, unit: "%", decimals: 3, max: 5, criteria: "COV ≤ 5 %", reference: MFR }),
  test("snr", "Signal-to-Noise Ratio (SNR)", "Image quality", "{data.quality.snr}", { when: carestream, unit: "", min: 10, criteria: "SNR ≥ 10", reference: MFR }),
  test("homogeneity", "Homogeneity", "Image quality", "{data.quality.hom}", { when: carestream, unit: "", decimals: 4, max: 0.1, criteria: "Homogeneity ≤ 0.1", reference: MFR }),
  test("contrast", "Contrast Checking", "Image quality", "{data.quality.con}", { when: carestream, unit: "", min: 3, criteria: "Contrast value ≥ 3", reference: MFR }),
  test("spatialRes", "Spatial Resolution", "Image quality", "{data.quality.sr10}", { when: carestream, unit: "lp/mm", min: 1, criteria: "Spatial resolution at 0.1 ≥ 1 lp/mm (the value at 0.5 is recorded)", reference: MFR }),
  test("positionAid", "Position Aid Checking", "Image quality", "{data.quality.aidDev}", { when: carestream, unit: "mm", max: 5, criteria: "Measured distance 10 mm ± 5 mm (5 to 15 mm)", reference: MFR }),
  test("distanceAccuracy", "Distance Measurement Accuracy", "Image quality", "max({data.quality.distMmErr}, {data.quality.distUmErr})", { when: carestream, unit: "%", max: 2.5, criteria: "40 mm within 39 to 41 mm and 150 µm within 146.25 to 153.75 µm (± 2.5 %)", reference: MFR }),
  // iCAT
  test("resolutionChange", "Spatial Resolution (change from previous year)", "Image quality", "{data.icat.resChange}", { when: icat, unit: "groups", decimals: 0, min: 0, criteria: "Observed line-pair group no lower than last year's (the manufacturer gives no absolute criterion)", reference: DENTAL }),
  test("ctNumber", "CT Number Accuracy", "Image quality", failCount("icat", "judge", 1), { when: icat, unit: "failed", decimals: 0, max: 0, criteria: "Physicist's judgement; the ACR values are for reference only and do not apply to this system", reference: "ACR CT QC Manual (reference)" }),
  test("ctUniformity", "CT Number Uniformity", "Image quality", `cases(1 "if" {data.icat.judge.answer.2} = "Fail", 0 "otherwise")`, { when: icat, unit: "failed", decimals: 0, max: 0, criteria: "Physicist's judgement; ± 10 HU of center is the reference (the manufacturer gives no criterion)", reference: "ACR CT QC Manual (reference)" }),
  test("artifacts", "Artifact Evaluation", "Image quality", failCount("icat", "artifacts", 3), { when: icat, unit: "failed", decimals: 0, max: 0, criteria: "No streak, ring or other artifacts that affect the image", reference: "ACR CT QC Manual (reference)" }),
];
// ctNumber reads judge row 1, ctUniformity row 2.
tests.find((t) => t.id === "ctNumber").formula = `cases(1 "if" {data.icat.judge.answer.1} = "Fail", 0 "otherwise")`;

const walkthroughs = {
  kvpAccuracy: ["Check the measured kV against the nominal kV.", ["Select the acceptance parameters in service mode.", "Make three exposures at the nominal kV and enter the measured kV (non-invasive meter) in columns 1 to 3."]],
  kvpRepro: ["Check the kV is reproducible across the exposures.", ["Use the three readings entered for kVp accuracy; the COV is worked out."]],
  hvl: ["Record the beam's HVL with the Unfors X2.", ["Measure the HVL at the kV entered for the test and enter it with the kV.", "The minimum for the kV is shown in Pass Criteria."]],
  ctdiw: ["Measure the CTDIw with the 100 mm pencil chamber in the 16 cm phantom.", ["Take three exposures with the chamber at the isocenter and three at the 12 o'clock position, and enter the mR readings.", "Enter last year's CTDIw to get the year-to-year difference."]],
  ctdiwChange: ["Compare this year's CTDIw with last year's.", ["Enter last year's CTDIw on the CT Dose page; with no previous value mark this test not performed."]],
  monitorUniformity: ["Measure the acquisition display luminance at five positions.", ["Display the test pattern and measure the luminance at each position with the photometer."]],
  monitorVisual: ["Judge the SMPTE pattern on the acquisition display.", ["Check the 95 % and 5 % patches, distortion, tearing or blurring and focus; choose Pass or Fail for each. Mark both display tests not performed when the display is not reviewed on site."]],
  collimation: ["Check the beam against the receptor.", ["Expose at the settings entered and measure the beam width and height at the receptor.", "Choose Pass when the beam matches the selected field of view and stays within the receptor."]],
  maxDose: ["Measure the dose at the receptor in service mode.", ["Select the acceptance parameters in service mode and make three exposures at the preset value.", "Enter the dose of each exposure in mGy."]],
  doseRepro: ["Check the dose is reproducible.", ["Use the three doses entered for the maximum dose."]],
  snr: ["Measure the SNR in the image quality phantom image.", ["Select the Image Quality test in service mode and analyze the image with the manufacturer's tool; enter the SNR."]],
  homogeneity: ["Measure the homogeneity of the image quality phantom image.", ["Enter the homogeneity value from the manufacturer's analysis."]],
  contrast: ["Measure the contrast value of the image quality phantom image.", ["Enter the contrast value from the manufacturer's analysis."]],
  spatialRes: ["Measure the spatial resolution of the image quality phantom image.", ["Enter the resolution in lp/mm at 0.1 and at 0.5 from the manufacturer's analysis."]],
  positionAid: ["Check the position aid.", ["Measure the distance on the position aid in the image and enter it in mm."]],
  distanceAccuracy: ["Check distance measurement accuracy.", ["Measure the 40 mm and the 150 µm features in the image and enter both."]],
  resolutionChange: ["Compare the resolution with last year's.", ["Image the manufacturer's line-pair phantom in the QC protocol and enter the group observed and last year's group."]],
  ctNumber: ["Measure the CT numbers of the QA materials.", ["Use TxStudio's HU tool on each material and enter the CT # (water from a water container, as the manufacturer recommends).", "Compare with the ACR reference values shown and choose Pass or Fail for the CT number accuracy row in the judgement table."]],
  ctUniformity: ["Measure CT number uniformity.", ["Measure the mean CT number at the center and the four positions of the water or air QA material and enter them.", "Choose Pass or Fail for the CT number uniformity row in the judgement table."]],
  artifacts: ["Look for artifacts in a uniform image.", ["Choose whether streak, ring and other artifacts are present and Pass or Fail for each."]],
};
for (const t of tests) { const [purpose, steps] = walkthroughs[t.id]; t.walkthrough = { purpose, steps }; }

writeSuite({ dir: here, file: "dental-cbct.olympus-suite.json", modality: "Dental (CBCT)", name: "Dental CBCT Annual Evaluation", description: "Annual dental cone beam CT evaluation: generator, beam quality, CT dose, display, collimation and the manufacturer's image quality tests",
  changeNote: "From the practice's completed CBCT workbooks (Carestream CS 8100 3D 2020, iCAT FLX 2019).",
  definition: {
    equipment: ["Unfors RaySafe X2 (kV, HVL)", "100 mm pencil ion chamber with the 16 cm CT phantom", "Photometer", "Manufacturer's image quality and line-pair phantoms"],
    generalNotes: ["Built from the practice's two completed CBCT workbooks: Carestream CS 8100 3D (2020) and iCAT FLX (2019). The base tests (kV, HVL, CTDIw, display, collimation) apply to every CBCT; the Carestream and iCAT tests are gated on the make brand.",
      "Other CBCT makes have no practice form: they get the base tests only."],
    constants: constants([["fFactor", 0.0087, "mGy/mR", "100 mm pencil chamber: mR to mGy in air (8.7 mGy/R)"]]),
    pages, tests, overrides: [] } });
