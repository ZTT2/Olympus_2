// Builds the "PET Physics Evaluation" report template from nm-pet.olympus-suite.json (run build-pet-suite.mjs first).
// Run: node build-pet-report.mjs  -> nm-pet.olympus-template.json
import { buildReport } from "./report-from-suite.mjs";

buildReport({ suiteFile: "nm-pet.olympus-suite.json", templateFile: "nm-pet.olympus-template.json",
  title: "PET Physics Evaluation", scope: "Nuclear Medicine (PET)",
  description: "Matches the practice's PET Excel report pages.",
  changeNote: "From the practice's PET Template V2 (Apr 2025)." });
