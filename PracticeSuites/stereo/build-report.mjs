// Builds the Stereotactic report template that reproduces the printed pages of the practice's Stereo Excel templates
// (Hologic Affirm Upright V10, Affirm Prone Biopsy V1, GE Serena V3). Run: node build-report.mjs
// Writes stereo.olympus-template.json (pictures embedded). The cover, header, footer, summary page and credentials page
// come from ../common/report-kit.mjs.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const NOT_GE = '{unit.brand} != "GE"';
const IS_GE = '{unit.brand} = "GE"';

const k = reportKit({ dir: here, title: "Stereotactic Breast Biopsy Physics Evaluation" });
const { block, text, heading, columns, pageData, results, performed, pageBreak } = k;
const kv = (page, table, cols, when = null, extra = {}) => pageData(page, table, cols, [], when, { readingDecimals: true, ...extra });
const notes = (page, when = null) => block("notes", { title: "Comments", source: "page", pageItem: `${page}.comments.text`, style: "practice", hideWhenEmpty: true }, when);
const fixedRows = { skipUnusedRows: false };

const body = [...k.front({ compact: true }),
  // Equipment page
  heading("Stereotactic Equipment Evaluation"),
  columns([1, 1],
    [block("infoPanel", { title: "Facility Information", style: "grid", rows: [{ label: "Site Name", value: "{site.name}" }, { label: "Address", value: "[[{site.address}, ]]{site.city}, {site.state} {site.zip}" }] })],
    [block("infoPanel", { title: "Facility Equipment", style: "grid", rows: [
      { label: "Room", value: "{unit.room}" }, { label: "Biopsy Unit", value: "{unit.make} {unit.model}" }, { label: "Serial No.", value: "{unit.serial}" }] })]),
  kv("setup", "components", ["#row | Component", "make | Manufacturer", "model | Model", "serial | Serial No."], null, fixedRows),
  block("instruments", { title: "X-Ray Test Equipment", style: "grid", hideWhenEmpty: true }),
  heading("Mammography Phototimer Technique Chart", 3, NOT_GE),
  ...[["fatty", "Fatty Breast"], ["mixed", "50% Fatty - 50% Dense Breast"], ["dense", "Dense Breast"]].map(([t, label]) =>
    kv("setup", t, ["#row | " + label, "target | Target", "filter | Filter", "kvp | kVp", "density | Density"], NOT_GE, fixedRows)),
  heading("Mammographic Unit Assembly Evaluation", 3),
  kv("assembly", "items", ["#row | Assembly Checks", "answer | Pass / Fail"], null, fixedRows),
  notes("assembly"),
  results("Assembly"),

  // Collimation
  heading("Collimation Assessment"),
  heading("X-Ray Field to Light Field Coincidence", 3),
  kv("collimation", "light", ["#row | Edge", "lf | Physical Measurement | mm", "fg | f(geom)", "corr | Corrected Deviation | mm", "sid | SID | cm"]),
  heading("X-Ray Field to Image Receptor Alignment", 3),
  kv("collimation", "receptor", ["#row | Edge", "meas | Measured Deviation | mm", "fermf | f(ERMF)", "corr | f(ERMF) Corrected | mm"]),
  kv("collimation", "window", ["#row | Pass / Fail", "answer | "], null, fixedRows),
  results("Collimation"),

  // Resolution
  heading("System Limiting Spatial Resolution"),
  kv("resolution", "res", ["#row | Mode", "fs | Nominal Focal Spot | mm", "tf | Filter", "kvp | kVp", "mas | mAs", "par | Bars Parallel to AC Axis | lp/mm", "perp | Bars Perpendicular to AC Axis | lp/mm"]),
  heading("Previous Data", 3),
  kv("resolution", "prev", ["#row | Mode", "kvp | kVp", "mas | mAs", "par | Bars Parallel to AC Axis | lp/mm", "perp | Bars Perpendicular to AC Axis | lp/mm"]),
  results("Resolution"),

  // kVp and HVL
  heading("kVp Accuracy and Reproducibility"),
  kv("kvp", "stations", ["#row | Station", "nom | Nominal kVp | kV", "tf | Target / Filter", "mas | mAs", "m1 | Measured 1 | kV", "m2 | Measured 2 | kV", "m3 | Measured 3 | kV", "m4 | Measured 4 | kV",
    "avg | Mean kVp | kV", "err | Error | %", "covp | COV | %"]),
  results("kVp"),
  heading("Beam Quality Assessment - HVL Measurement"),
  kv("hvl", "stations", ["#row | Mode", "nom | kVp | kV", "tf | Target / Filter", "mas | mAs", "paddle | Paddle in Place?", "req | Minimum Allowed | mm Al", "hvl | Measured HVL | mm Al"]),
  results("HVL"),

  // AEC (Hologic)
  heading("Automatic Exposure Control (AEC) Function Performance", 2, performed("aecContact")),
  heading("Contact Imaging, LFS with Grid", 3, performed("aecContact")),
  kv("aec", "contact", ["#row | Phantom Thickness", "mode | AEC Mode", "kvp | kVp", "mas | mAs", "filter | Filter", "step | Exp. Comp. Step", "ei | Exposure Index", "cnr | CNR Correction Factor", "corr | Corrected Pixel Value"], performed("aecContact")),
  heading("Tomosynthesis Imaging, LFS with Grid", 3, performed("aecDbt")),
  kv("aec", "dbt", ["#row | Phantom Thickness", "mode | AEC Mode", "kvp | kVp", "mas | mAs", "filter | Filter", "step | Exp. Comp. Step", "ei | Exposure Index", "cnr | CNR Correction Factor", "corr | Corrected Pixel Value"], performed("aecDbt")),
  results("AEC", performed("aecContact", "aecDbt")),

  // Uniformity
  heading("Digital Receptor Uniformity"),
  kv("uniformity", "settings", ["#row | Settings", "receptor | Image Receptor", "phantom | Phantom Used", "filter | Target / Filter", "kvp | kVp", "mas | mAs"], null, fixedRows),
  kv("uniformity", "roi", ["#row | ROI", "mn | Minimum", "mx | Maximum", "avg | Mean", "dev | SD", "snr | SNR"]),
  results("Uniformity"),

  // BEE and AGD, Hologic
  heading("Breast Entrance Exposure (BEE), AEC Reproducibility and Average Glandular Dose (AGD)", 2, performed("agd")),
  heading("Flat Field Conventional Mode", 3, performed("agd")),
  kv("bee", "setup", ["tf | Target / Filter", "kvp | kVp | kV", "manMas | Manual mAs | mAs", "hvl | HVL | mm Al", "expMr | Manual Exposure | mR", "mode | AEC Mode / Position"], performed("agd"), fixedRows),
  kv("bee", "exposures", ["#row | Exposure", "mas | mAs", "agd | AGD Displayed | mGy"], performed("agd")),
  results("BEE and AGD (Conventional)", performed("agd")),
  pageBreak(performed("agd")),
  heading("Breast Entrance Exposure (BEE), AEC Reproducibility and Average Glandular Dose (AGD)", 2, performed("agdDbt")),
  heading("Tomosynthesis Option", 3, performed("agdDbt")),
  kv("beeDbt", "setup", ["kvp | kVp | kV", "manMas | Manual mAs | mAs", "hvl | HVL | mm Al", "expMr | Manual Exposure | mR", "mode | AEC Mode / Position"], performed("agdDbt"), fixedRows),
  kv("beeDbt", "exposures", ["#row | Exposure", "mas | mAs", "agd | AGD Displayed | mGy"], performed("agdDbt")),
  results("BEE and AGD (Tomosynthesis)", performed("agdDbt")),
  pageBreak(performed("agdDbt")),
  heading("Breast Entrance Exposure (BEE), AEC Reproducibility and Average Glandular Dose (AGD)", 2, performed("agdCedm")),
  heading("Contrast Enhanced Digital Mammography (CEDM) Option", 3, performed("agdCedm")),
  columns([1, 1],
    [kv("beeCedm", "lowSetup", ["kvp | Low Energy kVp | kV", "manMas | Manual mAs | mAs", "hvl | HVL | mm Al", "expMr | Manual Exposure | mR"], performed("agdCedm"), fixedRows),
     kv("beeCedm", "low", ["#row | Low Energy", "mas | mAs", "agd | AGD Displayed | mGy"], performed("agdCedm"))],
    [kv("beeCedm", "highSetup", ["kvp | High Energy kVp | kV", "manMas | Manual mAs | mAs", "hvl | HVL | mm Al", "expMr | Manual Exposure | mR"], performed("agdCedm"), fixedRows),
     kv("beeCedm", "high", ["#row | High Energy", "mas | mAs", "agd | AGD Displayed | mGy"], performed("agdCedm"))]),
  results("BEE and AGD (CEDM)", performed("agdCedm")),
  pageBreak(performed("agdCedm")),

  // Phantom image quality
  heading("Phantom Image Quality Evaluation"),
  kv("phantom", "info", ["make | Phantom Manufacturer", "model | Model Number", "serial | Serial Number", "type | Phantom Type"], null, fixedRows),
  heading("Flat Field Conventional", 3),
  kv("phantom", "conv", ["#row | Image", "date | Date", "kvp | kVp", "mas | mAs", "fibers | Fibers Seen", "specks | Speck Groups Seen", "masses | Masses Seen", "comments | Comments"]),
  kv("phantom", "conv", ["#row | Image", "agd | AGD Displayed | mGy", "step | Exp. Comp. Step", "ei | Exposure Index"], NOT_GE),
  kv("phantom", "conv", ["#row | Image", "zoom | Zoom", "ww | Window Width", "wl | Window Level"], IS_GE),
  heading("Tomosynthesis Option", 3, performed("phantomIqDbt")),
  kv("phantom", "dbt", ["#row | Image", "date | Date", "kvp | kVp", "mas | mAs", "fibers | Fibers Seen", "specks | Speck Groups Seen", "masses | Masses Seen", "comments | Comments"], performed("phantomIqDbt")),
  kv("phantom", "dbt", ["#row | Image", "agd | AGD Displayed | mGy", "step | Exp. Comp. Step", "ei | Exposure Index", "slice | Image Slice Number"], `(${performed("phantomIqDbt")}) and (${NOT_GE})`),
  kv("phantom", "dbt", ["#row | Image", "slice | Image Plane Number", "zoom | Zoom", "ww | Window Width", "wl | Window Level"], `(${performed("phantomIqDbt")}) and (${IS_GE})`),
  results("Phantom Image Quality"),
  pageBreak(),

  // Artifact evaluation and localization (Hologic)
  heading("Artifact Evaluation", 2, performed("artifact")),
  kv("artifact", "images", ["#row | Image", "size | Image Size", "technique | Technique", "visible | Artifacts Visible?", "answer | Pass / Fail", "comments | Comments"], performed("artifact"), fixedRows),
  notes("artifact", performed("artifact")),
  results("Artifact", performed("artifact")),
  heading("Localization Accuracy", 2, performed("localization")),
  kv("artifact", "targets", ["#row | Object Capture", "x | X | mm", "y | Y | mm", "z | Z | mm", "dev | Largest Deviation | mm"], performed("localization")),
  results("Localization", performed("localization")),
  // No page break here: the Hologic pages end with the back matter, which starts its own page (a break left a blank page 15).

  // GE Pristina Serena pages
  heading("Flat Field and Detector Calibration Update", 2, performed("geFlat2d", "geFlat3d", "geFlatCesm")),
  ...[["geFlat2d", "2D Contact Mode", "n2d", "m2d"], ["geFlat3d", "3D", "n3d", null], ["geFlatCesm", "CESM", "nCesm", "mCesm"]].flatMap(([id, label, num, maps]) => [
    heading(label, 3, performed(id)),
    kv("geFlat", num, ["#row | Test", "val | Result", "limit | Upper Limit", "over | Above Limit"], performed(id)),
    ...(maps ? [kv("geFlat", maps, ["#row | Check", "answer | Result"], performed(id), fixedRows)] : []),
  ]),
  results("Flat-field calibration", performed("geFlat2d", "geFlat3d", "geFlatCesm")),
  pageBreak(performed("geFlat2d", "geFlat3d", "geFlatCesm")),
  heading("Artifact Evaluation and Flat Field Uniformity", 2, performed("geArtifact2d", "geArtifact3d", "geArtifactCesm")),
  ...[["geArtifact2d", "2D Contact Mode", "a2d"], ["geArtifact3d", "3D", "a3d"], ["geArtifactCesm", "CESM", "aCesm"]].flatMap(([id, label, tbl]) => [
    heading(label, 3, performed(id)), kv("geArtifact", tbl, ["#row | Test", "answer | Pass / Fail", "comments | Comments"], performed(id), fixedRows)]),
  results("Artifact", performed("geArtifact2d", "geArtifact3d", "geArtifactCesm")),
  pageBreak(performed("geArtifact2d", "geArtifact3d", "geArtifactCesm")),
  heading("AOP and SNR Check", 2, performed("geSnr")),
  kv("geAop", "snr", ["#row | Phantom Thickness", "snr | SNR", "snrMin | Lower Limit", "mas | mAs", "masMin | mAs Lower Limit", "masMax | mAs Upper Limit", "aop | AOP"], performed("geSnr")),
  kv("geAop", "dev", ["#row | Phantom Thickness", "dev | SNR Deviation", "lo | Lower Limit", "hi | Upper Limit"], performed("geSnr")),
  results("AOP and SNR", performed("geSnr")),
  pageBreak(performed("geSnr")),
  heading("Breast Entrance Exposure (BEE), Average Glandular Dose (AGD), and Reproducibility", 2, performed("geAgd2d")),
  heading("2D Contact Mode", 3, performed("geAgd2d")),
  kv("geBee", "setup", ["shotMas | Phantom Shot mAs", "eseSys | Displayed ESE | mGy", "agdSys | Displayed AGD | mGy", "hvl | Measured HVL | mm Al", "gc | g x c Factor"], performed("geAgd2d"), fixedRows),
  kv("geBee", "exposures", ["#row | Exposure", "kvp | kVp", "ese | ESE Measured | mGy", "mas | mAs", "eseSys | ESE System | mGy", "agdSys | AGD System | mGy"], performed("geAgd2d")),
  results("BEE and AGD (2D)", performed("geAgd2d")),
  heading("3D Mode", 3, performed("geAgd3d")),
  kv("geBee", "setup3d", ["totalMas | Total mAs", "dispEse | Displayed ESE | mGy", "dispAgd | Displayed AGD | mGy", "manMas | Manual mAs", "measEse | Measured ESE | mGy", "hvl | HVL | mm Al", "gc | g x c Factor"], performed("geAgd3d"), fixedRows),
  results("BEE and AGD (3D)", performed("geAgd3d")),
  pageBreak(performed("geAgd2d", "geAgd3d")),
  heading("Needle Holder Accuracy and Gantry Alert Check", 2, performed("geNeedleGantry")),
  kv("geNeedle", "checks", ["#row | Check", "answer | Result"], performed("geNeedleGantry"), fixedRows),
  results("Needle holder", performed("geNeedleGantry")),
  heading("Localization Accuracy", 2, performed("geLocalization")),
  kv("geNeedle", "targets", ["#row | Approach", "ok | Target Successful?", "dx | ΔX | mm", "dy | ΔY | mm", "dz | ΔZ | mm"], performed("geLocalization"), fixedRows),
  results("Localization", performed("geLocalization")),
  ...k.back()];

k.writeTemplate({ file: "stereo.olympus-template.json", name: "Stereotactic", scope: "Mammography (Stereotactic)", body,
  description: "Matches the practice's Stereo Excel report pages (Hologic Affirm Upright, Affirm Prone Biopsy, GE Serena).",
  changeNote: "From the practice's Stereo templates: Affirm Upright V10, Affirm Prone Biopsy V1, GE Serena V3." });
