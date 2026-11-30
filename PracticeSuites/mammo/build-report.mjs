// Builds the "Mammography" report template that reproduces the printed pages of the practice's Hologic
// mammography Excel template (V21). Run: node build-report.mjs
// Writes mammography.olympus-template.json. The cover, header, footer, summary page and credentials page come from ../common/report-kit.mjs.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const DBT = "{unit.dbt}", CEDM = "{unit.cedm}", MAG = "{unit.magMode}", SMART = "{unit.smartCurve}";

export const mammography = (kind = "hologic") => {
  const k = reportKit({ dir: here, title: "Mammography Physics Evaluation" });
  const { block, text, heading, pageData, results, performed, pageBreak } = k;
  const asm = kind === "hologic" ? performed("assembly") : null;
  const ho = (b) => (kind === "hologic" ? b : []), hs = (b) => (kind !== "ge" ? b : []), si = (b) => (kind === "siemens" ? b : []), ge = (b) => (kind === "ge" ? b : []);
  const eq = ["compression", "thicknessIndicator", "lightIllumination", "geometryCal", "flatFieldCal", "printerQc"];
  const aecCols = ["#row | Phantom Thickness", "kvp | kVp", "mas | mAs", "filter | Filter", "expComp | Exp. Comp. Step", "ei | Exposure Index", "cf | CNR Correction Factor", "cpv | Corrected Pixel Value"];
  const notes = (page) => block("notes", { title: "Comments", source: "page", pageItem: `${page}.comments.text`, style: "practice", hideWhenEmpty: true });
  const stationCols = ["#row | Mode", "kvp | kVp", "target | Target", "filter | Filter", "aecMode | AEC Mode", "aecPos | AEC Position", "expComp | Exp. Comp. Step", "hvl | HVL | mm Al", "minHvl | Minimum | mm Al"];
  const expCols = ["#row | Exposure", "kvp | kVp", "mr | Exposure | mR", "mas | mAs", "agd | AGD Displayed | mGy"];
  const mee = performed("mqsaEquipment", ...eq);
  // The ACR/MQSA "Medical Physicist's Mammography QC Test Summary" form (Lorad/Hologic), after the app's own summary page: survey type and
  // features, then the numbered tests as result tables (AGD, phantom scores, SNR and CNR values sit in the result column).
  const form = (ctx) => ctx !== "hologic" ? [] : [
    block("heading", { text: "MEDICAL PHYSICIST'S MAMMOGRAPHY QC TEST SUMMARY", level: 1, color: "accent", rule: true }),
    text("Full-Field Digital - Lorad/Hologic", "small"),
    pageData("survey", "type", ["#row | Question", "kind | Survey Type"], [], null, { skipUnusedRows: false }),
    text("Features: 2D", "small"), block("text", { text: "Digital Breast Tomosynthesis (DBT)", style: "small" }, DBT), block("text", { text: "Contrast Enhanced Digital Mammography (CEDM)", style: "small" }, CEDM),
    text("Important: the facility's quality assurance program shall be substantially the same as the one recommended by the image receptor manufacturer (required by the FDA). "
      + "All tests must be evaluated for the facility's on- and off-site equipment; if the evaluation was done on a different day than the survey date, note the date. "
      + "See the FDA-approved alternative standard for Lorad FFDM regarding corrective action periods when components fail QC; for an equipment evaluation, corrective action must be taken before mammographic images are acquired.", "small"),
    ...[["1. Mammographic Unit Assembly Evaluation", "Unit assembly"], ["2. Collimation Assessment", "Collimation"], ["3. Artifact Evaluation", "Artifacts"], ["4. kVp Accuracy and Reproducibility", "kVp"],
      ["5. Beam Quality Assessment - HVL Measurement", "Beam quality"], ["6. Evaluation of System Resolution", "Resolution"], ["7. Automatic Exposure Control (AEC) Function Performance", "AEC"],
      ["8 and 9. BEE, AEC Reproducibility, AGD and Radiation Output Rate", "Dose"],
      ["10 and 11. Phantom Image Quality, SNR and CNR (values required for all tests)", "Image quality"],
      ["12. Technologist QC Program and Diagnostic Review Workstation (RWS) QC", "Technologist QC"]]
      .flatMap(([t, s]) => [heading(t, 3), results(s)]),
    heading("13 to 17. Mammography Equipment Evaluation tests (MEE only)", 3, mee), results("Equipment evaluation", mee),
    pageBreak(),
  ];
  const stmt = '("Pass" means all components of the test passes; indicate "Fail" if any component fails. Tests must be done for both on and off-site equipment.)';
  const body = [...k.front(kind === "hologic" ? { statement: stmt } : {}), ...form(kind),
    ...(kind === "hologic" ? [] : [heading("Evaluation of Technologist QC Program"), results("Technologist QC")]),

    heading("Mammography Unit Assembly Evaluation", 2, asm), results("Unit assembly", asm),

    ...hs([
    heading("Collimation Assessment"),
    k.pageCells("geometry", ["sid | SID | cm", "sbpd | SBPD | cm", "sdd | SDD | cm", "thick | Breast Thickness | cm", "xltHeight | Light Field Height | cm", "xirHeight | Receptor Height | cm"], null, { cellLayout: "row" }),
    k.pageCells("geometry", ["cpirHeight | Paddle Height | cm", "ermf | ERMF", "fLight | f(geom) Light", "fIrErmf | f(ERMF) Receptor", "fIrGeom | f(geom) Receptor"], null, { cellLayout: "row" }),
    ...hs(kind === "siemens" ? [pageData("survey", "type", ["#row | Question", "kind | Survey Type"], [], null, { skipUnusedRows: false })] : []),
    heading("X-Ray Field to Light Field Coincidence", 3),
    pageData("collimation", "light", ["#row | Edge", "phys | Physical Measurement | mm", "corr | Corrected Deviation | mm"]),
    heading("X-Ray Field to Image Receptor Alignment", 3),
    // One table per field size (a size that was not measured does not print).
    ...[["ir", "24 x 29"], ...(kind === "hologic" ? [["ir2", "18 x 24 (L)"], ["ir3", "18 x 24 (C)"], ["ir4", "18 x 24 (R)"]] : [])].map(([t, label]) =>
      pageData("collimation", t, ["#row | Edge", "d1 | Measured | mm", "p1 | Deviation | % SID"], [" | 1", `${label} | 2`])),
    heading("X-Ray Field to Image Receptor Alignment (Tomosynthesis)", 3, DBT),
    pageData("collimation", "irTomo", ["#row | Edge", "d1 | Deviation | mm", "p1 | Total Deviation | % SID"], [], DBT),
    heading("Compression Paddle to Image Receptor Alignment", 3),
    pageData("collimation", "paddle", ["#row | Compression Paddle", "visible | Visible Edge", "prev | Preview Measurement | mm", "corr | f(ERMF) Corrected | mm",
      "att | Attenuator Difference | mm", "tot | Total Deviation | mm", "pct | Deviation | % SID"]),
    heading("SmartCurve Compression Paddle to Image Receptor Alignment", 3, SMART),
    pageData("collimation", "smart", ["#row | Compression Paddle", "flat | Flat Measurement | mm", "curved | Curved Measurement | mm", "ruler | Ruler Difference | mm",
      "att | Attenuator Difference | mm", "tot | Total Deviation | mm", "pct | Deviation | % SID"], [], SMART),
    results("Collimation"), pageBreak(),

    heading("Artifact Evaluation"),
    pageData("artifact", "config", ["#row | Acrylic Phantom", "kvp | kVp Setting | kV", "focal | Focal Spot", "visible | Artifacts Visible"]),
    notes("artifact"),
    results("Artifacts"), pageBreak(),

    heading("kVp Accuracy and Reproducibility"),
    pageData("kvp", "stations", ["#row | Station", "nominal | Nom. kVp | kV", "mas | mAs Setting", "m1 | 1 | kV", "m2 | 2 | kV", "m3 | 3 | kV", "m4 | 4 | kV",
      "avg | Mean kVp", "sdev | SD", "diff | Mean - Nom. (kV)", "err | % Error | %", "covar | COV"], [" | 3", "Measured kVp Values | 4", " | 5"]),
    results("kVp"),

    heading("Beam Quality Assessment - HVL Measurement"),
    pageData("agd", "hvlExtra", ["#row | Mode", "kvp | kVp Setting | kV", "target | Target", "filter | Filter", "paddle | Paddle in Place", "hvl | Measured HVL | mm Al", "minHvl | Minimum | mm Al"]),
    results("Beam quality"), pageBreak(),

    heading("System Limiting Spatial Resolution"),
    pageData("resolution", "limiting", ["#row | Mode", "fs | Focal Spot | mm", "filter | Filter", "kvp | kVp", "mas | mAs", "lp | Limiting Resolution | lp/mm"]),
    notes("resolution"),
    results("Resolution"),
    ]),

    ...hs([
    heading("Automatic Exposure Control (AEC) Function Performance"),
    heading("Contact Imaging, Large Focal Spot with Grid", 3),
    pageData("aec", "conv", aecCols),
    ...ho([heading("Magnification Imaging, Small Focal Spot without Grid", 3, MAG),
    pageData("aec", "mag", aecCols, [], MAG),]),
    ...ho([heading("Tomosynthesis Imaging, Large Focal Spot with Grid", 3, DBT),
    pageData("aec", "tomo", aecCols, [], DBT),]),
    heading("Exposure Compensation AEC Performance", 3),
    pageData("aec", "comp", ["#row | Step", "ei | Exposure Index", "ratio | Ratio", "loText | Allowed From", "hiText | Allowed To", "verdict | Pass / Fail"]),
    notes("aec"),
    results("AEC"), pageBreak(),
    ]),

    ...hs([
    heading("Breast Entrance Exposure (BEE), AEC Reproducibility and Average Glandular Dose (AGD)"),
    heading("Conventional Mode", 3),
    pageData("agd", "sConv", stationCols),
    ...ho([pageData("agd", "flat", expCols),
    heading("Tomosynthesis Option", 3, DBT),
    pageData("agd", "sTomo", stationCols, [], DBT),
    pageData("agd", "tomoExp", expCols, [], DBT),
    heading("Combo Mode (Conventional and Tomosynthesis)", 3, DBT),
    pageData("agd", "combo", ["#row | Exposure", "mr | Exposure | mR", "mas | mAs", "agd | AGD Displayed | mGy"], [], DBT),
    heading("Contrast Enhanced Digital Mammography (CEDM) Option", 3, CEDM),
    pageData("agd", "sCedm", stationCols, [], CEDM),
    pageData("agd", "cedmLe", ["#row | Low Energy", "mr | Exposure | mR", "mas | mAs", "agd | AGD Displayed | mGy"], [], CEDM),
    pageData("agd", "cedmHe", ["#row | High Energy", "kvp | kVp", "mr | Exposure | mR", "mas | mAs", "agd | AGD Displayed | mGy"], [], CEDM),]),
    heading("Radiation Output Rate", 3),
    ...(kind === "siemens"
      ? [pageData("output", "rate", ["#row | Exposure", "kvp | kVp", "anode | Anode", "filter | Filter", "mr | Air Kerma | mGy", "mas | mAs", "time | Time | s", "rate | Air Kerma Rate | mGy/s", "kerma | Rate | mR/s"])]
      : [pageData("output", "rate", ["#row | Exposure", "kvp | kVp", "anode | Anode", "filter | Filter", "mr | Exposure | mR", "mas | mAs", "time | Time | s", "rate | Rate | mR/s", "kerma | Air Kerma Rate | mGy/s"])]),
    results("Dose"), pageBreak(),
    ]),

    ...hs([
    heading("Phantom Image Quality Evaluation"),
    pageData("phantom", "scores", ["#row | Mode", "kvp | kVp", "mas | mAs", "expComp | Exp. Comp. Step", "ei | Exposure Index", "slice | Slice"]),
    pageData("phantom", "scores", ["#row | Mode", "pFibers | Previous Fibers", "pSpecks | Previous Speck Groups", "pMasses | Previous Masses", "fibers | Fibers", "specks | Speck Groups", "masses | Masses"]),
    notes("phantom"),
    ...ho([
    heading("Signal-to-Noise Ratio (SNR) and Contrast-to-Noise Ratio (CNR) Measurements"),
    pageData("snr", "meas", ["#row | Image", "kvp | kVp", "mas | mAs", "expComp | Exp. Comp. Step", "ei | Exp. Index", "bgMean | Bkg. Mean", "bgSd | Bkg. SD",
      "snr | SNR", "sigMean | Disk Mean", "sigSd | Disk SD", "cnr | CNR"]),
    notes("snr"),
    ]),
    results("Image quality"), pageBreak(mee),
    ]),


    ...si([
    // Siemens: the sections that only the Siemens template has (its dose, AEC, SNR and uniformity results join the sections above).
    heading("Siemens Mean Glandular Dose and Image Quality", 2),
    pageData("sieDose", "exp", ["#row | Exposure", "kvp | kVp | kV", "eak | Entrance Air Kerma | mGy", "mas | mAs", "agd | AGD Displayed | mGy"], []),
    pageData("sieSnr", "rep", ["#row | Exposure", "mas | mAs", "eak | Entrance Air Kerma | mGy", "bgMean | Bkg. Mean", "bgSd | Bkg. SD", "massMean | Mass Mean", "snr | SNR", "cnr | CNR"], []),
    heading("AEC Stability", 3),
    pageData("sieAec", "stab", ["#row | PMMA", "kvp | Voltage | kV", "mas | Tube Load | mAs", "region | AEC Region in PMMA", "mpv | Mean Pixel Value", "dev | Relative Deviation"], []),
    heading("Detector Uniformity", 3),
    pageData("sieUni", "roi", ["#row | ROI", "mpv | Mean Pixel Value", "dev | Relative Deviation"], []),
    results("Uniformity"),
    heading("Siemens Tomosynthesis", 2, DBT),
    pageData("sieDbt", "agd", ["#row | PMMA", "kvp | Voltage | kV", "mas | Tube Load | mAs", "agd | AGD Displayed | mGy", "cap | Maximum | mGy", "margin | Margin | mGy"], [], DBT),
    pageData("sieDbt", "xy", ["#row | Measurement", "recon | Reconstructed | mm", "phantom | Phantom | mm", "dev | Deviation | %"], [], DBT),
    pageData("sieDbt", "z", ["#row | Slice", "specks | Specks Maximum Mean", "bkd | Background Mean", "diff | Difference", "asf | ASF"], [], DBT),
    results("DBT", DBT),
    results("AWS monitor"),
    ]),

    ...ge([
    // GE: the Pristina and SenoClaire sections.
    heading("GE Collimation and Compression Paddle", 2),
    pageData("geColl", "light", ["#row | Field of View", "l | Left | mm", "r | Right | mm", "a | Anterior | mm", "c | Chest Wall | mm", "lr | Left + Right | mm", "ac | Anterior + Chest Wall | mm", "pct | Worst Sum | % SID"], []),
    pageData("geColl", "ir", ["#row | Field of View", "l | Left | mm", "r | Right | mm", "a | Anterior | mm", "c | Chest Wall | mm", "ext | Reaches Chest Wall Edge", "over | Worst Edge Over Limit | mm"], []),
    pageData("geCw", "paddle", ["#row | Paddle", "meas | AWS Measurement | mm", "res | Result | mm"], []),
    heading("GE Artifacts and Flat Field", 2),
    pageData("geArt", "a2d", ["#row | Mode", "kvp | kVp | kV", "vis | Artifacts Visible", "ff | Flat Field", "eq | Equipment", "det | Detector", "grid | Grid", "att | Attenuator", "oth | Other"], []),
    pageData("geArt", "a3d", ["#row | Mode", "kvp | kVp | kV", "vis | Artifacts Visible", "ff | Flat Field", "eq | Equipment", "det | Detector", "grid | Grid", "att | Attenuator", "oth | Other"], [], DBT),
    heading("GE IQST, Sub-System MTF and Phantom Image Quality", 2),
    pageData("geIqst", "contact", ["#row | Test", "res | Result", "margin | Margin"], []),
    pageData("geIqst", "mag", ["#row | Test", "res | Result", "margin | Margin"], []),
    pageData("geMtf", "large", ["#row | Track", "m1 | MTF 1", "m2 | MTF 2", "lim1 | Limit 1", "lim2 | Limit 2", "margin | Margin"], []),
    pageData("geMtf", "small", ["#row | Track", "m1 | MTF 1", "m2 | MTF 2", "lim1 | Limit 1", "lim2 | Limit 2", "margin | Margin"], []),
    pageData("gePhantom", "p2d", ["#row | Mode", "kvp | kVp | kV", "mas | mAs", "slice | Plane", "fibers | Fibers", "specks | Speck Groups", "masses | Masses"], []),
    pageData("gePhantom", "p3d", ["#row | Mode", "kvp | kVp | kV", "mas | mAs", "slice | Plane", "fibers | Fibers", "specks | Speck Groups", "masses | Masses"], [], DBT),
    results("IQST"), results("Phantom image quality"),
    heading("GE AOP, SNR, Dose, kVp, HVL and Output", 2),
    pageData("geAop", "snr", ["#row | Mode", "snr | SNR", "mas | mAs", "dev | SNR Deviation", "margin | Margin"], []),
    pageData("geAop", "aop3d", ["#row | Thickness", "mas | mAs", "margin | Margin"], [], DBT),
    pageData("geDose", "exp", ["#row | Exposure", "kvp | kVp | kV", "ese | Measured ESE | mGy", "mas | mAs", "eseSys | Displayed ESE | mGy", "agdSys | Displayed AGD | mGy"], []),
    pageData("geDose", "exp3d", ["#row | Exposure", "kvp | kVp | kV", "ese | Measured ESE | mGy", "mas | mAs", "eseSys | Displayed ESE | mGy", "agdSys | Displayed AGD | mGy"], [], DBT),
    pageData("geDose", "exp2d", ["#row | Exposure", "kvp | kVp | kV", "ese | Measured ESE | mGy", "mas | mAs", "eseSys | Displayed ESE | mGy", "agdSys | Displayed AGD | mGy"], [], DBT),
    pageData("geKvp", "kvp", ["#row | Station", "nominal | Nominal kVp | kV", "meas | Measured kVp | kV", "err | % Error | %"], []),
    pageData("geKvp", "hvl", ["#row | Station", "kvp | kVp | kV", "hvl | Measured HVL | mm Al", "lim | Minimum | mm Al", "margin | Margin | mm Al"], []),
    pageData("geOutput", "rate", ["#row | Setting", "kvp | kVp | kV", "ese | ESE | mGy", "mas | mAs", "time | Time | s", "rate | Air Kerma Rate | mGy/s"], []),
    results("AOP and SNR"), results("kVp and HVL"), results("Output"),
    heading("GE Tomosynthesis", 2, DBT),
    pageData("geVol", "cover", ["#row | Paddle", "plane | Focal Plane | mm", "seen | Visible"], [], DBT),
    pageData("geVol", "deflect", ["#row | Paddle", "force | Compression | daN", "clear | Clearance"], []),
    results("DBT", DBT), results("Compression"), results("AWS monitor"),
    ]),

    ...hs([heading("Mammography Equipment Evaluation", 2, mee),
    heading("Compression", 3, performed("compression")),
    pageData("mee", "compression", ["#row | Power Drive Setting", "force | Measured Compression | lb", "lo | Minimum | lb"], [], performed("compression")),
    heading("Compression Thickness Indicator", 3, performed("thicknessIndicator")),
    pageData("mee", "thickness", ["#row | Equipment", "measured | Measured | cm", "lo | Minimum | cm", "hi | Maximum | cm"], [], performed("thicknessIndicator")),
    notes("mee"),
    results("Equipment evaluation", mee),
    ]),
    ...k.back()];
  return { k, body };
};

const out = {
  hologic: { file: "mammography.olympus-template.json", name: "Mammography", description: "Matches the practice's Hologic Mammography V21 Excel report pages.", changeNote: "From the practice's Hologic mammography V21 Excel template." },
  siemens: { file: "mammography-siemens.olympus-template.json", name: "Mammography (Siemens)", description: "Matches the practice's Siemens Mammo V2 Excel report pages.", changeNote: "From the practice's Siemens mammography V2 Excel template." },
  ge: { file: "mammography-ge.olympus-template.json", name: "Mammography (GE)", description: "Matches the practice's GE Pristina and SenoClaire Excel report pages.", changeNote: "From the practice's GE mammography Excel templates." },
};
for (const [kind, o] of Object.entries(out)) {
  const { k, body } = mammography(kind);
  k.writeTemplate({ ...o, scope: "Mammography (Room)", body });
}
