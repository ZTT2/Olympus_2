// Builds the "Mammography" report template that reproduces the printed pages of the practice's Hologic
// mammography Excel template (V21). Run: node build-report.mjs
// Writes mammography.olympus-template.json. The cover, header, footer, summary page and credentials page come from ../common/report-kit.mjs.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const DBT = "{unit.dbt}", CEDM = "{unit.cedm}", MAG = "{unit.magMode}", SMART = "{unit.smartCurve}";

export const mammography = () => {
  const k = reportKit({ dir: here, title: "Mammography Physics Evaluation" });
  const { heading, pageData, results, performed, pageBreak } = k;
  const eq = ["compression", "thicknessIndicator", "lightIllumination", "geometryCal", "flatFieldCal", "printerQc"];
  const aecCols = ["#row | Phantom Thickness", "kvp | kVp", "mas | mAs", "filter | Filter", "expComp | Exp. Comp. Step", "ei | Exposure Index", "cf | CNR Correction Factor", "cpv | Corrected Pixel Value"];
  const stationCols = ["#row | Mode", "kvp | kVp", "target | Target", "filter | Filter", "aecMode | AEC Mode", "aecPos | AEC Position", "expComp | Exp. Comp. Step", "hvl | HVL | mm Al", "minHvl | Minimum | mm Al"];
  const expCols = ["#row | Exposure", "kvp | kVp", "mr | Exposure | mR", "mas | mAs", "agd | AGD Displayed | mGy"];
  const body = [...k.front(),
    heading("Evaluation of Technologist QC Program"), results("Technologist QC"), pageBreak(),

    heading("Mammography Unit Assembly Evaluation", 2, performed("assembly")), results("Unit assembly", performed("assembly")),

    heading("Collimation Assessment"),
    heading("X-Ray Field to Light Field Coincidence", 3),
    pageData("collimation", "light", ["#row | Edge", "phys | Physical Measurement | mm", "corr | Corrected Deviation | mm"]),
    heading("X-Ray Field to Image Receptor Alignment", 3),
    pageData("collimation", "ir", ["#row | Edge", "d1 | 24 x 29 | mm", "p1 | 24 x 29 | % SID", "d2 | 18 x 24 (L) | mm", "p2 | 18 x 24 (L) | % SID",
      "d3 | 18 x 24 (C) | mm", "p3 | 18 x 24 (C) | % SID", "d4 | 18 x 24 (R) | mm", "p4 | 18 x 24 (R) | % SID"]),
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
    results("Artifacts"), pageBreak(),

    heading("kVp Accuracy and Reproducibility"),
    pageData("kvp", "stations", ["#row | Station", "nominal | Nominal kVp | kV", "mas | mAs Setting", "m1 | 1 | kV", "m2 | 2 | kV", "m3 | 3 | kV", "m4 | 4 | kV",
      "avg | Mean kVp | kV", "sdev | SD | kV", "diff | Mean - Nominal | kV", "err | % Error | %", "covar | COV"], [" | 3", "Measured kVp Values | 4", " | 5"]),
    results("kVp"),

    heading("Beam Quality Assessment - HVL Measurement"),
    pageData("agd", "hvlExtra", ["#row | Mode", "kvp | kVp Setting | kV", "target | Target", "filter | Filter", "paddle | Paddle in Place", "hvl | Measured HVL | mm Al", "minHvl | Minimum | mm Al"]),
    results("Beam quality"), pageBreak(),

    heading("System Limiting Spatial Resolution"),
    pageData("resolution", "limiting", ["#row | Mode", "fs | Focal Spot | mm", "filter | Filter", "kvp | kVp", "mas | mAs", "lp | Limiting Resolution | lp/mm"]),
    results("Resolution"),

    heading("Automatic Exposure Control (AEC) Function Performance"),
    heading("Contact Imaging, Large Focal Spot with Grid", 3),
    pageData("aec", "conv", aecCols),
    heading("Magnification Imaging, Small Focal Spot without Grid", 3, MAG),
    pageData("aec", "mag", aecCols, [], MAG),
    heading("Tomosynthesis Imaging, Large Focal Spot with Grid", 3, DBT),
    pageData("aec", "tomo", aecCols, [], DBT),
    heading("Exposure Compensation AEC Performance", 3),
    pageData("aec", "comp", ["#row | Step", "ei | Exposure Index", "ratio | Ratio", "lo | Allowed From", "hi | Allowed To"]),
    results("AEC"), pageBreak(),

    heading("Breast Entrance Exposure (BEE), AEC Reproducibility and Average Glandular Dose (AGD)"),
    heading("Conventional Mode", 3),
    pageData("agd", "sConv", stationCols),
    pageData("agd", "flat", expCols),
    heading("Tomosynthesis Option", 3, DBT),
    pageData("agd", "sTomo", stationCols, [], DBT),
    pageData("agd", "tomoExp", expCols, [], DBT),
    heading("Combo Mode (Conventional and Tomosynthesis)", 3, DBT),
    pageData("agd", "combo", ["#row | Exposure", "mr | Exposure | mR", "mas | mAs", "agd | AGD Displayed | mGy"], [], DBT),
    heading("Contrast Enhanced Digital Mammography (CEDM) Option", 3, CEDM),
    pageData("agd", "sCedm", stationCols, [], CEDM),
    pageData("agd", "cedmLe", ["#row | Low Energy", "mr | Exposure | mR", "mas | mAs", "agd | AGD Displayed | mGy"], [], CEDM),
    pageData("agd", "cedmHe", ["#row | High Energy", "kvp | kVp", "mr | Exposure | mR", "mas | mAs", "agd | AGD Displayed | mGy"], [], CEDM),
    heading("Radiation Output Rate", 3),
    pageData("output", "rate", ["#row | Exposure", "kvp | kVp", "anode | Anode", "filter | Filter", "mr | Exposure | mR", "mas | mAs", "time | Time | s", "rate | Rate | mR/s", "kerma | Air Kerma Rate | mGy/s"]),
    results("Dose"), pageBreak(),

    heading("Phantom Image Quality Evaluation"),
    pageData("phantom", "scores", ["#row | Mode", "kvp | kVp", "mas | mAs", "expComp | Exp. Comp. Step", "ei | Exposure Index", "slice | Slice",
      "pFibers | Previous Fibers", "pSpecks | Previous Speck Groups", "pMasses | Previous Masses", "fibers | Fibers", "specks | Speck Groups", "masses | Masses"]),
    heading("Signal-to-Noise Ratio (SNR) and Contrast-to-Noise Ratio (CNR) Measurements"),
    pageData("snr", "meas", ["#row | Image", "kvp | kVp", "mas | mAs", "expComp | Exp. Comp. Step", "ei | Exposure Index", "bgMean | Background Mean", "bgSd | Background SD",
      "snr | SNR", "sigMean | Disk Mean", "sigSd | Disk SD", "cnr | CNR"]),
    results("Image quality"), pageBreak(),

    heading("Mammography Equipment Evaluation", 2, performed(...eq)),
    heading("Compression", 3, performed("compression")),
    pageData("mee", "compression", ["#row | Power Drive Setting", "force | Measured Compression | lb", "lo | Minimum | lb", "hi | Maximum | lb"], [], performed("compression")),
    heading("Compression Thickness Indicator", 3, performed("thicknessIndicator")),
    pageData("mee", "thickness", ["#row | Equipment", "measured | Measured | cm", "lo | Minimum | cm", "hi | Maximum | cm"], [], performed("thicknessIndicator")),
    results("Equipment evaluation", performed(...eq)),
    ...k.back()];
  return { k, body };
};

const { k, body } = mammography();
k.writeTemplate({ file: "mammography.olympus-template.json", name: "Mammography", scope: "Mammography (Room)", body,
  description: "Matches the practice's Hologic Mammography V21 Excel report pages.",
  changeNote: "From the practice's Hologic mammography V21 Excel template." });
