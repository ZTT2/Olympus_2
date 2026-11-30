// Builds the "MRI" test report template that reproduces the printed pages of the practice's MRI Excel templates
// (Siemens V4, GE V3 and Siemens 0.55T V1, Jun 2026). Run: node build-report.mjs
// Writes mri.olympus-template.json (the pictures are the company cover, logo and QR codes from the kit; the Excel report has no others).
// The cover, header, footer, summary page and credentials page come from ../common/report-kit.mjs.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const k = reportKit({ dir: here, title: "MRI Physics Evaluation" });
const { block, text, heading, columns, pageData, chart, results, performed, pageBreak } = k;

const notes = (page, table, when = null) => block("notes", { title: "Comments", source: "page", pageItem: `${page}.${table}.text`, style: "practice", hideWhenEmpty: true }, when);
const description = (title, body) => [heading(title, 3), text(body, "body", { size: 7.5 })];

const body = [...k.front({
    statement: "The following performance testing and reviews were performed in accordance with American College of Radiology (ACR) MRI Accreditation "
      + "Program Testing Instructions and ACR Magnetic Resonance Imaging Quality Control Manual.",
    unitRows: [{ label: "MRAP No.", value: "{unit.mrapNumber}" }, { label: "Phantom Serial No.", value: "{unit.phantomSerial}" },
      { label: "Field Strength", value: "[[{unit.fieldStrength} T]]" }] }),
  // Review of MRI protocols
  heading("Review of MRI Protocols"),
  pageData("protocols", "review", ["#row | Protocol Name", "sequence | Pulse Sequence", "tr | TR | ms", "te | TE", "fov | FOV | cm", "slices | Slices",
    "thickness | Thickness | mm", "gap | Gap | mm", "nex | NEX", "matrix | Matrix", "bandwidth | Bandwidth", "scanTime | Scan Time"]),
  notes("protocols", "comments"),
  // Setup, frequency and gain, geometry, resolution, low contrast
  heading("Setup and Table Position Accuracy"),
  pageData("setup", "position", ["#row | Check", "result | Pass / Fail"], [], null, { skipUnusedRows: false }),
  results("Setup"),
  heading("Center Frequency and Transmitter Gain or Attenuation"),
  pageData("setup", "drift", ["#row | Parameter", "weekly | Weekly QC", "physics | Physics Evaluation", "change | Change", "limit | Limit", "result | Pass / Fail"]),
  results("Frequency and gain"),
  heading("Geometric Accuracy Measurements"),
  pageData("geometry", "measurements", ["#row | Measurement", "measured | Measured | mm", "expected | Actual | mm", "error | Error | mm", "limit | Limit | mm", "result | Pass / Fail"]),
  results("Geometric accuracy"),
  heading("High Contrast Spatial Resolution"),
  pageData("resolution", "holes", ["#row | Protocol", "array | Hole Array", "direction | Direction", "resolution | Resolution | mm", "limit | Limit | mm", "result | Pass / Fail"]),
  results("Spatial resolution"),
  heading("Low Contrast Detectability"),
  pageData("lowContrast", "spokes", ["#row | Protocol", "field | Field | T", "s8 | Slice 8", "s9 | Slice 9", "s10 | Slice 10", "s11 | Slice 11", "total | Total Spokes", "criteria | Criteria", "result | Pass / Fail"]),
  results("Low contrast"),
  // Artifacts, visual checklist, homogeneity, slice position
  heading("Artifact Evaluation"),
  pageData("artifacts", "checks", ["#row | Artifacts", "result | Pass / Fail"], [], null, { skipUnusedRows: false }),
  results("Artifacts"),
  heading("Visual Checklist"),
  pageData("visual", "items", ["#row | Checklist Item", "category | Category", "result | Pass / Fail"], [], null, { skipUnusedRows: false }),
  results("Visual checklist"),
  heading("Magnetic Field Homogeneity", 2, performed("homogeneity", "phantomShim", "lvShim")),
  pageData("homogeneity", "peak", ["#row | Method", "volume | Volume of Interest", "hz | Width | Hz", "ppm | Homogeneity | ppm", "spec | Specification | ppm", "result | Pass / Fail"], [], performed("homogeneity")),
  pageData("phantomShim", "terms", ["#row | Term", "volume | Volume of Interest", "value | Result | ppm", "minimum | Minimum | ppm", "maximum | Maximum | ppm", "result | Pass / Fail"], [], performed("phantomShim")),
  pageData("lvShim", "volumes", ["#row | Volume", "ppm | Homogeneity | ppm", "hz | Width | Hz", "spec | Specification | ppm", "result | Pass / Fail"], [], performed("lvShim")),
  results("Magnetic field homogeneity", performed("homogeneity", "phantomShim", "lvShim")),
  // Slice position and thickness
  heading("Slice Position Accuracy"),
  pageData("slicePosition", "bars", ["#row | Protocol", "slice | Slice", "longer | Longer Bar", "diff | Bar Length Difference | mm", "limit | Limit | mm", "error | Displacement | mm", "result | Pass / Fail"]),
  heading("Slice Thickness Accuracy"),
  pageData("sliceThickness", "protocols", ["#row | Protocol", "top | Top Mean", "bottom | Bottom Mean", "window | Window Level", "topLength | Top Length | mm", "bottomLength | Bottom Length | mm", "thickness | Thickness | mm", "limit | Tolerance | mm", "result | Pass / Fail"]),
  results("Slice position and thickness"),
  heading("Technologist QC Evaluation", 2, performed("techQc")),
  pageData("technologist", "qc", ["#row | Test", "value | Result", "limit | Action Limit", "result | Pass / Fail"], [], performed("techQc"), { skipUnusedRows: false }),
  pageData("technologist", "review", ["dates | Review Dates", "missing | Missing QC?"], [], performed("techQc"), { skipUnusedRows: false }),
  notes("technologist", "comments", performed("techQc")),
  results("Technologist QC", performed("techQc")),
  pageBreak(),
  // Radiofrequency coils
  heading("ACR Volume Coil Checks"),
  pageData("coils", "volume", ["coil | Coil", "plane | Image Plane", "freq | Frequency Direction", "sigMean | Signal Mean", "sigMax | Signal Max", "sigMin | Signal Min"]),
  pageData("coils", "volume", ["coil | Coil", "lMean | Left Mean", "lSd | Left SD", "rMean | Right Mean", "rSd | Right SD", "tMean | Top Mean", "tSd | Top SD", "bMean | Bottom Mean", "bSd | Bottom SD"]),
  pageData("coils", "volume", ["coil | Coil", "snr | SNR", "baseline | Baseline SNR", "change | SNR Change | %", "ghosting | Signal Ghosting | %", "piu | Image Uniformity | %", "snrResult | SNR Judgement"]),
  notes("coils", "volumeComments"),
  heading("Surface Coils", 2, performed("surfaceCoils")),
  pageData("coils", "surface", ["coil | Coil", "description | Coil Description", "protocol | Imaging Protocol", "signal | Mean Signal", "background | Mean Bkgd.", "noise | Std. Dev.",
    "snr | SNR", "baseline | Baseline SNR", "change | Change | %", "check | Pass / Fail"], [], performed("surfaceCoils")),
  notes("coils", "surfaceComments", performed("surfaceCoils")),
  heading("Vendor Coil Quality Assurance Checks", 2, performed("coilQa")),
  pageData("coils", "qa", ["selection | Coil Selection", "description | Coil Description", "channels | Channels", "type | Coil Type", "check | Result"], [], performed("coilQa")),
  results("Radiofrequency coil checks"),
  // Siemens system status and QA checks (the Excel's Acceptance Checks sheet)
  heading("Siemens System Status", 2, performed("siemensChecks")),
  pageData("siemensChecks", "status", ["#row | System Status", "state | Result"], [], performed("siemensChecks"), { skipUnusedRows: false }),
  heading("Siemens Quality Assurance Checks", 2, performed("siemensChecks")),
  pageData("siemensChecks", "qa", ["#row | QA Check", "description | Description", "state | Result"], [], performed("siemensChecks"), { skipUnusedRows: false }),
  block("text", { text: "* Performed by engineer", style: "small" }, performed("siemensChecks")),
  notes("siemensChecks", "comments", performed("siemensChecks")),
  results("Siemens system checks", performed("siemensChecks")),
  pageBreak(),
  // Soft copy monitor
  heading("Video Display", 2, performed("monitorQc")),
  columns([1, 1],
    [pageData("monitor", "luminance", ["step | SMPTE Step | %", "lum | Measured Luminance | Cd/m2"], [], performed("monitorQc")),
     k.pageCells("monitor", ["lmax | Max. Luminance | Cd/m2", "lmin | Min. Luminance | Cd/m2"], performed("monitorQc"), { cellLayout: "row" })],
    [chart("Luminance Response Curve", "scatter", ["Luminance | {data.monitor.luminance.step} | {data.monitor.luminance.lum} | line"],
      { xLabel: "SMPTE Luminance Step", yLabel: "Cd/m2" }, performed("monitorQc"))]),
  columns([1, 1],
    [pageData("monitor", "visual", ["#row | Visual Assessment", "result | Pass / Fail"], [], performed("monitorQc"), { skipUnusedRows: false })],
    [pageData("monitor", "uniformity", ["#row | Luminance Uniformity", "lum | Measured Luminance | Cd/m2"], [], performed("monitorQc")),
     k.pageCells("monitor", ["umax | Lmax | Cd/m2", "umin | Lmin | Cd/m2", "deviation | % Deviation | %"], performed("monitorQc"), { cellLayout: "row" })]),
  notes("monitor", "comments", performed("monitorQc")),
  results("Soft copy monitor", performed("monitorQc")),
  pageBreak(),
  // MR Safety Program Assessment (the Excel's Safety Program sheet)
  heading("MR Safety Program Assessment Checklist", 2, performed("safetyProgram")),
  pageData("safety", "policies", ["#row | The site's written MRI safety policy addresses the following", "result | Yes / No / NA", "comment | Comments"], [], performed("safetyProgram"), { skipUnusedRows: false }),
  block("text", { text: "For additional information on MRI Safety Policies, please refer to the ACR Guidance Document for MR Safe Practices: 2013 and/or the ACR Manual on MR Safety: 2020. "
    + "Both of these can be found on the ACR's website at www.acr.org.", style: "body", size: 8.5 }, performed("safetyProgram")),
  pageData("safety", "compliance", ["#row | ACR Criteria for Compliance", "result | Yes / No / NA", "comment | Comments"], [], performed("safetyProgram"), { skipUnusedRows: false }),
  notes("safety", "comments", performed("safetyProgram")),
  results("MRI Safety Program", performed("safetyProgram")),
  // Annual performance test descriptions (the Excel's Annual Tests sheet)
  heading("Annual Performance Test Descriptions", 1),
  ...description("Setup and Table Position Accuracy", "The setup and table position accuracy determines that the MRI scanner is performing patient setup, data entry, and prescan tasks properly. The laser and table positioning systems should be accurate within ± 5 mm."),
  ...description("Center Frequency", "Resonance frequency adjustment is most often performed automatically by the MRI system to ensure the correct center frequency to achieve maximum signal. Changes in the center frequency reflect changes in the magnetic field (Bo) which can adversely affect SNR. ACR recommends no more than a 2 ppm change per week in center frequency. This translates to a change of 128 Hz for a 1.5T scanner and a change of 256 Hz for a 3T scanner."),
  ...description("Transmitter Gain or Attenuation", "Transmitter Gain is a measure of the power required to obtain the proper flip angles. TX Gain should remain relatively constant in a normal functioning MRI unit. Changes in TX gain are directly related to changes in SNR. Any change in TX gain should be taken as an indication of potential MRI system problems."),
  ...description("Geometric Accuracy Measurements", "Geometric accuracy measurements are performed to verify that the image is scaled in a manner reflecting the true dimensions of the body part under investigation. Geometric accuracy measurements should be ± 3 mm."),
  ...description("High Contrast Spatial Resolution", "The high contrast spatial resolution test assesses the scanner's ability to resolve small objects. For the ACR T1 and ACR T2 protocols, high contrast spatial resolution should be at least 1.0 mm in both directions."),
  ...description("Low Contrast Detectability", "Low contrast detectability assesses the extent to which objects of low contrast are discernible in the images. Each ACR series should have a total score of at least 7 spokes below 1.5T; from 1.5T to below 3T at least 30 spokes for the ACR T1 series and 25 spokes for the ACR T2 series; and at least 37 spokes at 3T (ACR Large and Medium Phantom Test Guidance, 2022)."),
  ...description("Artifact Evaluation", "Uniformity images are evaluated to ensure they are free of artifacts. Common artifacts include gross geometric distortion, ghost images, line or pixels with unusually high and/or low intensities, receiver saturation errors, and inappropriate image blurring or enhanced truncation artifacts."),
  ...description("Visual Checklist", "The visual checklist is performed to verify the MRI system patient bed transport, alignment and system indicator lights, RF room integrity, emergency cart, safety lights, signage, and monitors are present and working properly and are mechanically and electrically stable."),
  ...description("Magnetic Field Homogeneity", "Homogeneity refers to the uniformity of the main magnetic field strength (Bo) over a designated volume. Magnetic field inhomogeneity is usually specified in parts per million (ppm). Homogeneity can be influenced by imperfections in the magnet manufacturing, the degree to which the Bo magnetic field is perturbed by external ferromagnetic structures or, the presence of the patient within the field and the degree to which the above influences can be compensated using magnetic fields produced by shim and/or gradient coils. The reported homogeneity is specified by the MRI system manufacturer."),
  ...k.back()];

k.writeTemplate({ file: "mri.olympus-template.json", name: "MRI", scope: "MRI", body,
  description: "Matches the practice's MRI Excel report pages (Siemens, GE and Siemens 0.55 T).",
  changeNote: "From the practice's MRI templates: Siemens V4, GE V3 and Siemens 0.55T V1 (Jun 2026)." });
