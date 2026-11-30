// Siemens override layer for the Mammography (Room) suite, from the practice's Siemens template (Mammomat, V2 Jan 2024).
// The Siemens template shares the Hologic one's collimation, paddle, HVL, kVp, output and exposure compensation sheets, so the
// layer keeps those tests and pages and replaces the dose, AEC, image quality repeatability, uniformity, mechanical and DBT geometry tests.
export const siemensLayer = (K) => {
  const { reading, calc, choice, fixed, test, W } = K;
  const YN = ["Yes", "No"];
  const SQC = "Siemens Mammomat QC manual";
  const A = (p) => `{data.${p}}`;

  const pages = [
    { id: "sieSnr", name: "SNR, CNR and AEC repeatability",
      tables: [{ id: "rep", label: "SNR, CNR and AEC repeatability (five exposures of the phantom)", rowLabel: "Exposure", rows: fixed(["1st", "2nd", "3rd", "4th", "5th"]),
        columns: [reading("mas", "mAs", "mAs"), reading("eak", "Entrance air kerma", "mGy"), reading("bgMean", "Mean ROI background", null), reading("bgSd", "SD ROI background", null),
          reading("massMean", "Mean ROI mass", null), calc("snr", "SNR", "{bgMean} / {bgSd}", null, 2), calc("cnr", "CNR", "({bgMean} - {massMean}) / {bgSd}", null, 2),
          ...[["devBg", "bgMean", "Deviation of the background mean"], ["devSnr", "snr", "Deviation of the SNR"], ["devMass", "massMean", "Deviation of the mass mean"], ["devCnr", "cnr", "Deviation of the CNR"]]
            .map(([id, col, label]) => calc(id, label, `abs(mean(${A(`sieSnr.rep.${col}`)}) - {${col}}) / mean(${A(`sieSnr.rep.${col}`)})`, null, 4))] }] },
    { id: "sieDose", name: "Mean glandular dose",
      cells: [reading("g", "g-factor", null), reading("c", "c-factor", null), reading("s", "s-factor", null), reading("clin", "Clinical dose level factor", null)],
      tables: [{ id: "exp", label: "Breast entrance exposure and AEC reproducibility (4.5 cm PMMA)", rowLabel: "Exposure", rows: fixed(["#1", "#2", "#3", "#4", "#5"]),
        columns: [reading("kvp", "kVp", "kV"), reading("eak", "Entrance air kerma", "mGy"), reading("mas", "mAs", "mAs"), reading("agd", "Displayed AGD", "mGy")] }] },
    { id: "sieAec", name: "AEC stability",
      tables: [{ id: "stab", label: "AEC function performance at different PMMA thicknesses", rowLabel: "PMMA thickness", rows: fixed(["20 mm", "40 mm", "60 mm"]),
        columns: [reading("kvp", "Voltage", "kV"), reading("mas", "Tube load", "mAs"), choice("region", "AEC region inside PMMA", YN), reading("mpv", "Mean pixel value", null),
          calc("dev", "Relative deviation from the global average", `abs(mean(${A("sieAec.stab.mpv")}) - {mpv}) / mean(${A("sieAec.stab.mpv")})`, null, 4)] }] },
    { id: "sieUni", name: "Detector uniformity",
      tables: [{ id: "roi", label: "Detector uniformity (2D, PMMA)", rowLabel: "ROI", rows: fixed(["ROI 1", "ROI 2", "ROI 3", "ROI 4", "ROI 5"]),
        columns: [reading("mpv", "Mean pixel value", null), calc("dev", "Relative deviation from the global average", `abs(mean(${A("sieUni.roi.mpv")}) - {mpv}) / mean(${A("sieUni.roi.mpv")})`, null, 4)] }] },
    { id: "sieDbt", name: "DBT dose and geometry",
      tables: [
        { id: "agd", label: "Average glandular dose (3D)", rowLabel: "PMMA thickness", rows: fixed(["20 mm", "40 mm", "60 mm"]),
          columns: [reading("kvp", "Voltage", "kV"), reading("mas", "Tube load", "mAs"), reading("agd", "Displayed AGD", "mGy"),
            calc("cap", "Maximum value", 'cases(1.1 "if" {row.n} = 1, 2.2 "if" {row.n} = 2, 4.7 "otherwise")', "mGy", 1), calc("margin", "Margin under the maximum", "{cap} - {agd}", "mGy", 2)] },
        { id: "xy", label: "Geometric accuracy in X and Y (test object, slice at the object)", rowLabel: "Direction", rows: fixed(["X", "Y"]),
          columns: [reading("recon", "Reconstructed measurement", "mm"), reading("phantom", "Measured value of the phantom", "mm"),
            calc("dev", "Deviation from the phantom", "abs({recon} - {phantom}) / {phantom} times 100", "%", 2)] },
        { id: "z", label: "Z-resolution (artifact spread function)", rowLabel: "Slice", rows: fixed(["z-2", "z-1", "z0", "z+1", "z+2"]),
          columns: [reading("specks", "Maximum mean of the specks", null), reading("bkd", "Mean of the background", null), calc("diff", "Difference", "{specks} - {bkd}", null, 1),
            calc("asf", "Artifact spread function", `{diff} / ${A("sieDbt.z.diff.3")}`, null, 3)] }] },
    { id: "sieMech", name: "Mechanical tests",
      cells: [reading("setForce", "Compression force set", "N"), reading("afterForce", "Compression force after one minute", "N"), reading("hp", "Measured phantom thickness (hp)", "mm"), reading("hi", "Indicated thickness (hi)", "mm")] },
  ];

  const base = [];
  const mk = (id, name, section, formula, o, w) => { const t = test(id, name, section, formula, o); t.walkthrough = w; return t; };
  const chk = (id, name, section, items, o, w) => mk(id, name, section, null, { kind: "checklist", items, reference: SQC, ...o }, w);
  const rep = (c) => `sd(${A(`sieSnr.rep.${c}`)}) / mean(${A(`sieSnr.rep.${c}`)})`;
  const mgd = `mean(${A("sieDose.exp.eak")}) times ${A("sieDose.g")} times ${A("sieDose.c")} times ${A("sieDose.s")}`;
  const tests = [
    mk("sieAws", "Acquisition Workstation Monitor Check", "AWS monitor", null, { kind: "checklist", reference: SQC, criteria: "Every item passes",
      items: ["5 % square visible inside the 0 % square", "95 % square visible inside the 100 % square", "All lines in all bar patterns can be differentiated", "No streaking", "No flicker", "No shadows"] },
    W("Check the acquisition workstation monitor.", "Display the test pattern at the AWS.", "Mark each item and note any failure in the comments.")),
    mk("sieBeeRepro", "Entrance Air Kerma and mAs Reproducibility", "Dose", `max(sd(${A("sieDose.exp.eak")}) / mean(${A("sieDose.exp.eak")}), sd(${A("sieDose.exp.mas")}) / mean(${A("sieDose.exp.mas")}))`,
      { unit: "COV", decimals: 4, max: 0.05, criteria: "COV of entrance air kerma and of mAs ≤ 0.05", reference: SQC },
      W("Make five exposures of the PMMA phantom in the clinical mode.", "Record the entrance air kerma, mAs and displayed AGD of each.")),
    mk("sieMgd", "Mean Glandular Dose (PMMA phantom)", "Dose", mgd, { unit: "mGy", max: 2, criteria: "Calculated MGD ≤ 2 mGy (Excel dose sheet)", reference: SQC },
      W("Compute the MGD from the mean entrance air kerma with the g, c and s factors.", "Enter the factors for the kVp, target/filter and thickness used.")),
    mk("sieMgdClin", "Mean Glandular Dose (clinical dose level)", "Dose", `${mgd} times ${A("sieDose.clin")}`, { unit: "mGy", max: 3, criteria: "MGD at the clinical dose level ≤ 3 mGy", reference: "21 CFR 900.12(e)(5)(vi)" },
      W("Scale the computed MGD by the clinical dose level factor.", "Enter the factor for the clinical dose level.")),
    mk("sieMgdAcc", "Displayed AGD Accuracy", "Dose", `abs(mean(${A("sieDose.exp.agd")}) - (${mgd})) / (${mgd}) times 100`, { unit: "%", max: 20, criteria: "Displayed AGD within 20 % of the computed MGD", reference: SQC },
      W("Compare the displayed AGD with the computed MGD.", "Enter the AGD displayed for each exposure.")),
    mk("sieAecCv", "AEC Stability: Coefficient of Variation", "AEC", `sd(${A("sieAec.stab.mpv")}) / mean(${A("sieAec.stab.mpv")})`, { unit: "COV", decimals: 4, max: 0.05, criteria: "COV of the mean pixel values ≤ 0.05", reference: SQC },
      W("Expose 20, 40 and 60 mm of PMMA with the AEC.", "Record the mean pixel value in the AEC region of each image.")),
    mk("sieAecDev", "AEC Stability: Maximum Relative Deviation", "AEC", `max(${A("sieAec.stab.dev")})`, { unit: "relative", decimals: 4, max: 0.1, criteria: "Each mean pixel value within 10 % of the global average", reference: SQC },
      W("Use the same images as the AEC stability coefficient of variation.", "Compare each mean pixel value with the global average.")),
    mk("sieUniformity", "Detector Uniformity", "Uniformity", `max(${A("sieUni.roi.dev")})`, { unit: "relative", decimals: 4, max: 0.07, criteria: "Each ROI within 7 % of the global average", reference: SQC },
      W("Expose 4 cm of PMMA with the AEC.", "Measure the mean pixel value in five ROIs.")),
    mk("sieSnrRepro", "SNR, CNR and AEC Repeatability: Coefficient of Variation", "Image quality", `max(${rep("mas")}, ${rep("eak")})`, { unit: "COV", decimals: 4, max: 0.05, criteria: "COV of mAs and entrance air kerma ≤ 0.05", reference: SQC },
      W("Make five exposures of the phantom.", "Record mAs, entrance air kerma and the ROI statistics of each image.")),
    mk("sieSnrDev", "SNR, CNR and AEC Repeatability: Maximum Deviation", "Image quality", `max(max(${A("sieSnr.rep.devBg")}), max(${A("sieSnr.rep.devSnr")}), max(${A("sieSnr.rep.devMass")}), max(${A("sieSnr.rep.devCnr")}))`, { unit: "relative", decimals: 4, max: 0.15, criteria: "Background, SNR, mass and CNR within 15 % of their means", reference: SQC },
      W("Use the same five images.", "Compare each image with the mean of the five.")),
    mk("sieCnr", "Contrast-to-Noise Ratio", "Image quality", `mean(${A("sieSnr.rep.cnr")})`, { kind: "informational", unit: "CNR", decimals: 2, criteria: "Mean CNR of the five exposures is the baseline for the technologist's QC" },
      W("Use the mean CNR of the five exposures as the baseline.", "Record it for the technologist's QC.")),
    mk("sieAgdTomo", "Average Glandular Dose (DBT)", "DBT", "min({data.sieDbt.agd.margin})", { unit: "mGy under the maximum", min: 0, applies: "{unit.dbt}", criteria: "Displayed AGD ≤ 1.1, 2.2 and 4.7 mGy at 20, 40 and 60 mm of PMMA", reference: SQC },
      W("Expose 20, 40 and 60 mm of PMMA in tomosynthesis mode.", "Record the displayed AGD of each.")),
    mk("sieGeomXY", "Geometric Accuracy in X and Y (DBT)", "DBT", "max({data.sieDbt.xy.dev})", { unit: "%", max: 2, applies: "{unit.dbt}", criteria: "Reconstructed measurement within ± 2 % of the phantom", reference: SQC },
      W("Image the test object and measure it in the reconstructed slice.", "Compare with the true dimension of the object.")),
    mk("sieAsf", "Z-Resolution (DBT)", "DBT", `min(0.9 - (${A("sieDbt.z.asf.2")} + ${A("sieDbt.z.asf.4")}) / 2, 0.6 - (${A("sieDbt.z.asf.1")} + ${A("sieDbt.z.asf.5")}) / 2)`,
      { unit: "margin", decimals: 3, min: 0, applies: "{unit.dbt}", criteria: "Mean ASF of the adjacent slices ≤ 0.9, of the next slices ≤ 0.6", reference: SQC },
      W("Measure the specks and background in the slices around the object slice.", "Enter the mean values for slices 1 to 5.")),
    chk("sieRadField", "Radiation Field (DBT)", "DBT", ["Edges of the collimator or compression plate are not visible"], { applies: "{unit.dbt}", criteria: "Every item passes" },
      W("Image 4 cm of PMMA in tomosynthesis mode.", "Check that the collimator and compression plate edges are not visible.")),
    chk("sieMech", "Mechanical Tests", "Unit assembly",
      ["Control pad lights up", "System stops above the floor", "Motorized movements run smoothly", "Lift from the lowest to the highest position", "Foot switches operate correctly", "Movements are blocked at a compression force of 30 N or more",
        "Emergency stop button works", "Grid motion", "No sharp edges or cracks on the object table and compression paddles", "Radiation shield outline is clearly defined", "Manual compression and decompression work",
        "Automatic decompression works and can be deactivated", "Decompression button on the control box works", "Emergency decompression button works"], { criteria: "Every item passes", reference: SQC },
      W("Check the mechanical condition and safety of the unit.", "Work through the checklist and mark any item that fails.")),
    mk("sieCompStab", "Compression Force Stability", "Unit assembly", `abs(${A("sieMech.afterForce")} - ${A("sieMech.setForce")})`, { unit: "N", decimals: 1, max: 10, criteria: "Force after one minute within 10 N of the applied force", reference: SQC },
      W("Compress a phantom to 100 N and wait one minute.", "Enter the force set and the force after one minute.")),
    mk("sieThickness", "Compression Thickness Indicator", "Unit assembly", `${A("sieMech.hi")} - ${A("sieMech.hp")}`, { unit: "mm", decimals: 1, min: 0, max: 5, criteria: "hp ≤ hi ≤ hp + 5 mm", reference: SQC },
      W("Compress the ACR phantom at 70 N.", "Enter the phantom thickness and the indicated thickness.")),
    chk("sieTechQc", "Site Audit and Evaluation of Technologist QC Program", "Technologist QC",
      ["Phantom image quality (daily or weekly)", "Artifact detection (weekly)", "SNR and CNR measurements (weekly)", "Detector calibration (weekly or quarterly)", "Repeat/reject analysis (quarterly)", "Compression force (semi-annually)",
        "System imaging quality, DBT (weekly)", "Printer check (daily, when images printed; if applicable)", "Review workstation QC, overall", "Mobile unit quality control (after every move, if applicable)"],
      { criteria: "Every applicable item passes", reference: "Siemens QC manual; 21 CFR 900.12(d)" }, W("Review the technologist's QC program.", "Review the QC records at the frequency stated for each item.")),
  ];

  const remove = ["aecPerformance", "aecTomo", "beeReproConv", "agdConv", "agdAccConv", "beeReproTomo", "agdTomo", "agdAccTomo", "agdCombo", "agdAccCombo", "beeReproCedm", "agdCedm", "agdAccCedm",
    "snr", "cnr", "cnrChange", "assembly", "techQc"];
  const ops = [
    ...remove.map((id) => ({ op: "remove", id })),
    ...["dcfConv", "dcfTomo", "dcfCedm", "snr"].map((id) => ({ op: "removePage", id })),
    { op: "patchPage", id: "agd", set: { tables: { flat: null, tomoExp: null, combo: null, cedmLe: null, cedmHe: null } } },
    { op: "patchPage", id: "aec", set: { tables: { mag: null, tomo: null } } },
    // Siemens resolution: Data Page T99 = IF(T98 >= 6, ...) for 2D, AF99 = IF(AF98 > 3, ...) for tomosynthesis (two tests: 2D inclusive, tomosynthesis strict).
    { op: "patchPage", id: "resolution", set: { tables: { limiting: { columns: { margin: { formula: 'cases({lp} - 6 "if" {row.n} = 1, {lp} - 3 "otherwise")' } } } } } },
    { op: "patch", id: "resolution", set: { name: "Evaluation of System Resolution (Conventional)", formula: "{data.resolution.limiting.margin.1}", limits: { min: "0" }, criteria: "Limiting resolution ≥ 6 cycles/mm (conventional)", reference: SQC } },
    // The Siemens template tests the DBT phantom with > 3.5 / > 2.5 / > 2.5 on half-point scores, which is the base's 4 / 3 / 3 minimum: no patch.
    // Siemens output: the template measures air kerma (mGy) and requires 2.7 mGy/s (HVL.Output.kVp AG24 >= 2.7) = 309 mR/s, not Hologic's 230 mR/s.
    { op: "patchPage", id: "output", set: { tables: { rate: { columns: {
      mr: { label: "Air kerma", unit: "mGy" },
      rate: { label: "Air kerma rate", unit: "mGy/s", formula: "{mr} / {time}", decimals: 2 },
      kerma: { label: "Exposure rate", unit: "mR/s", formula: "{mr} / {time} / 0.00873", decimals: 0 } } } } } },
    { op: "patch", id: "outputRate", set: { resultUnit: "mGy/s", limits: { min: "2.7" }, decimals: 2, criteria: "Air kerma rate ≥ 2.7 mGy/s (309 mR/s) over an exposure of at least 3 s", reference: SQC } },
    { op: "patch", id: "hvl", set: { formula: `min(${A("agd.sConv.margin")})` } },
    { op: "patch", id: "irAlign", set: { formula: "max(max({data.collimation.ir.p1}), -min({data.collimation.ir.p1}))" } },
    ...pages.map((p) => ({ op: "addPage", page: p })),
    ...tests.map((t) => ({ op: "add", test: t })),
    { op: "add", test: mk("resolutionTomo", "Evaluation of System Resolution (Tomosynthesis)", "Resolution", "{data.resolution.limiting.margin.2}",
      { unit: "cycles/mm over the minimum", decimals: 1, min: 0, minExclusive: true, applies: "{unit.dbt}", criteria: "Limiting resolution > 3 cycles/mm (tomosynthesis)", reference: SQC },
      W("Image the resolution pattern in tomosynthesis mode.", "Enter the highest resolved line-pair group in the Tomosynthesis row; it must be above 3 cycles/mm.")) },
  ];
  return { make: "Siemens", note: "Siemens Mammomat: collimation, HVL, kVp, output, resolution and exposure compensation as Hologic (resolution limit 6 cycles/mm); dose from the g, c and s factors; own AEC, uniformity, repeatability, mechanical and DBT geometry tests.", ops };
};
