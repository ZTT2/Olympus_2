// Builds the "Gamma Camera Physics Evaluation" report template from nm-gamma-camera.olympus-suite.json (run build-suites.mjs first).
// Run: node build-report.mjs  -> nm-gamma-camera.olympus-template.json
import { buildReport } from "./report-from-suite.mjs";

buildReport({ suiteFile: "nm-gamma-camera.olympus-suite.json", templateFile: "nm-gamma-camera.olympus-template.json",
  title: "Gamma Camera Physics Evaluation", scope: "Nuclear Medicine (Gamma Camera)",
  description: "Matches the practice's gamma camera Excel report pages (Siemens, GE, Philips, Digirad, CZT, MBI and D-SPECT).",
  changeNote: "From the practice's Siemens V6, GE V3, CardioMD, Digirad, GE CZT, GE MBI and D-SPECT gamma camera templates." });
