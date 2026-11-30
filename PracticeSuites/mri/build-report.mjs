// Builds the "MRI" test report template that reproduces the printed pages of the practice's MRI Excel templates
// (Siemens V4, GE V3 and Siemens 0.55T V1, Jun 2026). Run: node build-report.mjs
// Writes mri.olympus-template.json (pictures embedded).
// The cover, header, footer, summary page and credentials page come from ../common/report-kit.mjs.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const k = reportKit({ dir: here, title: "MRI Physics Evaluation" });
const { block, text, heading, columns, pageData, chart, results, performed, pageBreak } = k;

const description = (title, body) => [heading(title, 3), text(body, "body", { size: 8.5 })];

const body = [...k.front(),
  // Review of MRI protocols
  heading("Review of MRI Protocols"),
  pageData("protocols", "review", ["#row | Protocol Name", "sequence | Pulse Sequence", "tr | TR | ms", "te | TE", "fov | FOV | cm", "slices | Slices",
    "thickness | Thickness | mm", "gap | Gap | mm", "nex | NEX", "matrix | Matrix", "bandwidth | Bandwidth", "scanTime | Scan Time"]),
  pageBreak(),
  // Setup, frequency and gain, geometry, resolution, low contrast
  heading("Setup and Table Position Accuracy"),
  pageData("setup", "position", ["#row | Check", "result | Pass / Fail"], [], null, { skipUnusedRows: false }),
  results("Setup"),
  heading("Center Frequency and Transmitter Gain or Attenuation"),
  pageData("setup", "drift", ["#row | Parameter", "weekly | Weekly QC", "physics | Physics Evaluation", "change | Change | % or Hz", "limit | Limit | % or Hz"]),
  results("Frequency and gain"),
  heading("Geometric Accuracy Measurements"),
  pageData("geometry", "measurements", ["#row | Measurement", "measured | Measured | mm", "expected | Actual | mm", "error | Error | mm"]),
  results("Geometric accuracy"),
  heading("High Contrast Spatial Resolution"),
  pageData("resolution", "holes", ["#row | Protocol", "array | Hole Array", "direction | Direction", "resolution | Resolution | mm"]),
  results("Spatial resolution"),
  heading("Low Contrast Detectability"),
  pageData("lowContrast", "spokes", ["#row | Protocol", "field | Field | T", "s8 | Slice 8", "s9 | Slice 9", "s10 | Slice 10", "s11 | Slice 11", "total | Total Spokes", "criteria | Criteria"]),
  results("Low contrast"),
  pageBreak(),
  // Artifacts, visual checklist, homogeneity, slice position
  heading("Artifact Evaluation"),
  pageData("artifacts", "checks", ["#row | Artifacts", "result | Pass / Fail"], [], null, { skipUnusedRows: false }),
  results("Artifacts"),
  heading("Visual Checklist"),
  pageData("visual", "items", ["#row | Checklist Item", "category | Category", "result | Pass / Fail"], [], null, { skipUnusedRows: false }),
  results("Visual checklist"),
  heading("Magnetic Field Homogeneity", 2, performed("homogeneity", "phantomShim", "lvShim")),
  pageData("homogeneity", "peak", ["#row | Method", "volume | Volume of Interest", "hz | Width | Hz", "ppm | Homogeneity | ppm", "spec | Specification | ppm"], [], performed("homogeneity")),
  pageData("phantomShim", "terms", ["#row | Term", "volume | Volume of Interest", "value | Result | ppm", "minimum | Minimum | ppm", "maximum | Maximum | ppm"], [], performed("phantomShim")),
  pageData("lvShim", "volumes", ["#row | Volume", "ppm | Homogeneity | ppm", "hz | Width | Hz", "spec | Specification | ppm"], [], performed("lvShim")),
  results("Magnetic field homogeneity", performed("homogeneity", "phantomShim", "lvShim")),
  pageBreak(),
  // Slice position and thickness
  heading("Slice Position Accuracy"),
  pageData("slicePosition", "bars", ["#row | Protocol", "slice | Slice", "longer | Longer Bar", "diff | Length Difference | mm", "error | Position Error | mm"]),
  heading("Slice Thickness Accuracy"),
  pageData("sliceThickness", "protocols", ["#row | Protocol", "top | Top Mean", "bottom | Bottom Mean", "window | Window", "thickness | Thickness | mm"]),
  results("Slice position and thickness"),
  heading("Technologist QC Evaluation", 2, performed("techQc")),
  pageData("technologist", "qc", ["#row | Test", "value | Result", "limit | Action Limit", "result | Pass / Fail"], [], performed("techQc"), { skipUnusedRows: false }),
  pageData("technologist", "review", ["dates | Review Dates", "missing | Missing QC?"], [], performed("techQc"), { skipUnusedRows: false }),
  results("Technologist QC", performed("techQc")),
  pageBreak(),
  // Radiofrequency coils
  heading("ACR Volume Coil Checks"),
  pageData("coils", "volume", ["coil | Coil", "plane | Image Plane", "freq | Frequency Direction", "sigMean | Signal Mean", "sigMax | Signal Max", "sigMin | Signal Min"]),
  pageData("coils", "volume", ["coil | Coil", "lMean | Left Mean", "lSd | Left SD", "rMean | Right Mean", "rSd | Right SD", "tMean | Top Mean", "tSd | Top SD", "bMean | Bottom Mean", "bSd | Bottom SD"]),
  pageData("coils", "volume", ["coil | Coil", "snr | SNR", "baseline | Baseline SNR", "change | SNR Change | %", "ghosting | Signal Ghosting | %", "piu | Image Uniformity | %", "piuLimit | Criteria | %"]),
  heading("Surface Coils", 2, performed("surfaceCoils")),
  pageData("coils", "surface", ["coil | Coil", "description | Coil Description", "protocol | Imaging Protocol", "signal | Mean Signal", "background | Mean Background", "noise | Standard Deviation",
    "snr | SNR", "baseline | Baseline SNR", "change | Change | %", "check | Pass / Fail"], [], performed("surfaceCoils")),
  heading("Vendor Coil Quality Assurance Checks", 2, performed("coilQa")),
  pageData("coils", "qa", ["selection | Coil Selection", "description | Coil Description", "channels | Channels", "type | Coil Type", "check | Result"], [], performed("coilQa")),
  results("Radiofrequency coil checks"),
  pageBreak(),
  // Soft copy monitor
  heading("Video Display", 2, performed("monitorQc")),
  columns([1, 1],
    [pageData("monitor", "luminance", ["step | SMPTE Step | %", "lum | Measured Luminance | Cd/m2"], [], performed("monitorQc"))],
    [chart("Luminance Response Curve", "scatter", ["Luminance | {data.monitor.luminance.step} | {data.monitor.luminance.lum} | points"],
      { xLabel: "SMPTE Luminance Step", yLabel: "Cd/m2" }, performed("monitorQc"))]),
  columns([1, 1],
    [pageData("monitor", "visual", ["#row | Visual Assessment", "result | Pass / Fail"], [], performed("monitorQc"), { skipUnusedRows: false })],
    [pageData("monitor", "uniformity", ["#row | Pattern", "lum | Measured Luminance | Cd/m2"], [], performed("monitorQc"))]),
  results("Soft copy monitor", performed("monitorQc")),
  pageBreak(),
  // Annual performance test descriptions (the Excel's Annual Tests sheet)
  heading("Annual Performance Test Descriptions", 1),
  ...description("Setup and Table Position Accuracy", "The setup and table position accuracy determines that the MRI scanner is performing patient setup, data entry, and prescan tasks properly. The laser and table positioning systems should be accurate within ± 5 mm."),
  ...description("Center Frequency", "Resonance frequency adjustment is most often performed automatically by the MRI system to ensure the correct center frequency to achieve maximum signal. Changes in the center frequency reflect changes in the magnetic field (Bo) which can adversely affect SNR. ACR recommends no more than a 2 ppm change per week in center frequency. This translates to a change of 128 Hz for a 1.5T scanner and a change of 256 Hz for a 3T scanner."),
  ...description("Transmitter Gain or Attenuation", "Transmitter Gain is a measure of the power required to obtain the proper flip angles. TX Gain should remain relatively constant in a normal functioning MRI unit. Changes in TX gain are directly related to changes in SNR. Any change in TX gain should be taken as an indication of potential MRI system problems."),
  ...description("Geometric Accuracy Measurements", "Geometric accuracy measurements are performed to verify that the image is scaled in a manner reflecting the true dimensions of the body part under investigation. Geometric accuracy measurements should be ± 3 mm."),
  ...description("High Contrast Spatial Resolution", "The high contrast spatial resolution test assesses the scanner's ability to resolve small objects. For the ACR T1 and ACR T2 protocols, high contrast spatial resolution should be at least 1.0 mm in both directions."),
  ...description("Low Contrast Detectability", "Low contrast detectability assesses the extent to which objects of low contrast are discernible in the images. Scanners less than 3T should have a total score of at least 30 spokes. 3T scanners should have a total score of at least 37 spokes."),
  ...description("Artifact Evaluation", "Uniformity images are evaluated to ensure they are free of artifacts. Common artifacts include gross geometric distortion, ghost images, line or pixels with unusually high and/or low intensities, receiver saturation errors, and inappropriate image blurring or enhanced truncation artifacts."),
  ...description("Visual Checklist", "The visual checklist is performed to verify the MRI system patient bed transport, alignment and system indicator lights, RF room integrity, emergency cart, safety lights, signage, and monitors are present and working properly and are mechanically and electrically stable."),
  ...description("Magnetic Field Homogeneity", "Homogeneity refers to the uniformity of the main magnetic field strength (Bo) over a designated volume. Magnetic field inhomogeneity is usually specified in parts per million (ppm). Homogeneity can be influenced by imperfections in the magnet manufacturing, the degree to which the Bo magnetic field is perturbed by external ferromagnetic structures or, the presence of the patient within the field and the degree to which the above influences can be compensated using magnetic fields produced by shim and/or gradient coils. The reported homogeneity is specified by the MRI system manufacturer."),
  ...k.back()];

k.writeTemplate({ file: "mri.olympus-template.json", name: "MRI", scope: "MRI", body,
  description: "Matches the practice's MRI Excel report pages (Siemens, GE and Siemens 0.55 T).",
  changeNote: "From the practice's MRI templates: Siemens V4, GE V3 and Siemens 0.55T V1 (Jun 2026)." });
