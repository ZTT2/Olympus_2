// GE override layers for the Mammography (Room) suite, from the practice's GE Pristina template (QC manual
// 5845677-8EN Rev 5, V8 Jun 2026), the older Pristina template (5762778-8EN Rev 6, V3 Nov 2024) and the GE SenoClaire
// template (V1 Apr 2023). The GE templates share almost nothing with the Hologic base (different tests, limits and pages),
// so the GE layer removes the Hologic tests and pages and adds its own (see the README). Called with the kit from build-suites.mjs.
export const geLayers = (K) => {
  const { reading, calc, choice, fixed, test, W, base } = K;
  const PF = ["Pass", "Fail", "N/A"];
  const YN = ["Yes", "No"];
  const R5 = '{unit.qcManual} = "5845677-8EN Rev 5"', R6 = '{unit.qcManual} = "5762778-8EN Rev 6"';
  const GEQC = "GE Senographe Pristina QC manual; ACR Mammography QC Manual";
  const A = (id) => `{data.${id}}`;

  // ------------------------------------------------------------------ pages
  const fovRows = ["24 x 29 Mo/Mo", "24 x 29 Rh/Ag", "19 x 23 (L) Mo/Mo", "19 x 23 (L) Rh/Ag", "19 x 23 (C) Mo/Mo", "19 x 23 (C) Rh/Ag", "19 x 23 (R) Mo/Mo", "19 x 23 (R) Rh/Ag"];
  const edges = [reading("l", "Left edge", "mm"), reading("r", "Right edge", "mm"), reading("a", "Anterior edge", "mm"), reading("c", "Chest wall edge", "mm")];
  const artifactRows = ["2D contact Mo/Mo (grid)", "2D contact Rh/Ag (grid)", "CESM Mo/Cu (grid)", "CESM Rh/Cu (grid)", "1.5x magnified Mo/Mo", "1.5x magnified Rh/Ag", "1.8x magnified Mo/Mo", "1.8x magnified Rh/Ag"];
  const artifactCols = [reading("kvp", "kVp used", "kV"), choice("vis", "Artifacts visible", PF), choice("ff", "Flat field non-uniformity", PF), choice("eq", "Equipment artifact", PF), choice("det", "Detector", PF),
    choice("grid", "Grid", PF), choice("att", "Attenuator defect", PF), choice("oth", "Other", PF),
    calc("fails", "Failed checks", ["vis", "ff", "eq", "det", "grid", "att", "oth"].map((c) => `cases(1 "if" {${c}} = "Fail", 0 "otherwise")`).join(" + "), null, 0)];
  const mtfRows = ["Mo/Mo 2 lp/mm perpendicular", "Mo/Mo 4 lp/mm perpendicular", "Mo/Mo 2 lp/mm parallel", "Mo/Mo 4 lp/mm parallel", "Rh/Ag 2 lp/mm perpendicular", "Rh/Ag 4 lp/mm perpendicular", "Rh/Ag 2 lp/mm parallel", "Rh/Ag 4 lp/mm parallel", "Resolution non-uniformity"];
  const mtfLo = [49, 18, 49, 18, 49, 18, 49, 18];
  const sub = (id, label, f1, f2, lim1, lim2) => ({ id, label, rowLabel: "Track and axis", rows: fixed(["Mo width", "Rh width", "Mo length", "Rh length"]),
    columns: [reading("sd1", `SD at ${f1} lp/mm`, null), reading("sd2", `SD at ${f2} lp/mm`, null), reading("sMean", "Mean of the signal ROI", null), reading("sSd", "SD of the signal ROI", null),
      reading("bMean", "Mean of the background ROI", null), reading("bSd", "SD of the background ROI", null),
      calc("m1", `MTF at ${f1} lp/mm`, `sqrt({sd1}^2 - ({sSd}^2 + {bSd}^2) / 2) / ((sqrt(2) / 3.14159) times ({sMean} - {bMean}))`, null, 3),
      calc("m2", `MTF at ${f2} lp/mm`, `sqrt({sd2}^2 - ({sSd}^2 + {bSd}^2) / 2) / ((sqrt(2) / 3.14159) times ({sMean} - {bMean}))`, null, 3),
      calc("lim1", `Lower limit at ${f1} lp/mm`, `cases(${lim1[0]} "if" {row.n} <= 2, ${lim1[1]} "otherwise")`, null, 2),
      calc("lim2", `Lower limit at ${f2} lp/mm`, `cases(${lim2[0]} "if" {row.n} <= 2, ${lim2[1]} "otherwise")`, null, 2),
      calc("margin", "Margin over the lower limit", "min({m1} - {lim1}, {m2} - {lim2})", null, 3)] });
  const phantomCols = [reading("kvp", "kVp setting", "kV"), reading("mas", "mAs setting", "mAs"), reading("slice", "Plane, slab or zoom", null),
    reading("fibers", "Fibers after deduction", null), reading("specks", "Speck groups after deduction", null), reading("masses", "Masses after deduction", null),
    calc("margin", "Margin over the minimum", "min({fibers} - 4, {specks} - 3, {masses} - 3)", null, 1)];
  const aopRows = ["30 mm", "50 mm", "30 mm (CESM)", "50 mm (CESM)", "30 mm (auto implant)", "50 mm (auto implant)", "30 mm (1.8x magnified)", "50 mm (1.8x magnified)"];
  const snrMin = [57, 72, 165, 180, 57, 72, 57, 72], masLo = [30, 24, 60, 90, 30, 25, 25, 32], masHi = [55, 45, 121, 190, 55, 50, 50, 60];
  const pick = (a) => `cases(${a.map((v, i) => `${v} "if" {row.n} = ${i + 1}`).slice(0, -1).join(", ")}, ${a.at(-1)} "otherwise")`;
  const expCols = [reading("kvp", "kVp", "kV"), reading("ese", "Measured exposure", "mGy"), reading("mas", "mAs", "mAs"), reading("eseSys", "Displayed ESE", "mGy"), reading("agdSys", "Displayed AGD", "mGy")];
  const gePages = [
    { id: "geColl", name: "Collimation", cells: [reading("sid", "Source to image distance (SID)", "mm")],
      tables: [
        { id: "light", label: "X-ray field to light field", rowLabel: "Field of view", rows: fixed(fovRows),
          columns: [...edges, calc("lr", "Left + right", "abs({l}) + abs({r})", "mm", 1), calc("ac", "Anterior + chest wall", "abs({a}) + abs({c})", "mm", 1),
            calc("pct", "Worst sum as % of SID", `max({lr}, {ac}) / ${A("geColl.sid")} times 100`, "% SID", 2)] },
        { id: "ir", label: "X-ray field to image receptor", rowLabel: "Field of view", rows: fixed(fovRows),
          columns: [...edges, choice("ext", "Field reaches the chest wall edge", YN),
            calc("over", "Worst edge over its limit", "max(abs({l}) - 13.2, abs({r}) - 13.2, abs({a}) - 13.2, abs({c}) - 10)", "mm", 1)] }] },
    { id: "geCw", name: "Compression paddle chest wall alignment",
      cells: [reading("coin", "Diameter of the coin measured on the AWS", "mm")],
      tables: [{ id: "paddle", label: "Compression paddle chest wall edge", rowLabel: "Paddle and target/filter",
        rows: fixed(["24 x 29 Mo/Mo", "24 x 29 Rh/Ag", "24 x 29 flexible Mo/Mo", "24 x 29 flexible Rh/Ag", "19 x 23 sliding Mo/Mo", "19 x 23 sliding Rh/Ag", "19 x 23 flexible sliding Mo/Mo", "19 x 23 flexible sliding Rh/Ag", "10 x 23 sliding implant Mo/Mo", "10 x 23 sliding implant Rh/Ag"]),
        columns: [reading("meas", "Measurement on the AWS", "mm"), calc("res", "Result", `(${A("geCw.coin")} - {meas}) times {const.cwScale}`, "mm", 1),
          calc("bad", "Out of range", 'cases(1 "if" {res} < 0 or {res} >= {const.cwLimit}, 0 "otherwise")', null, 0)] }] },
    { id: "geArt", name: "Artifacts and flat field",
      tables: [{ id: "a2d", label: "2D artifact evaluation and flat field uniformity", rowLabel: "Mode", rows: fixed(artifactRows), columns: artifactCols },
        { id: "a3d", label: "3D artifact evaluation and flat field uniformity", rowLabel: "Mode", rows: fixed(["3D Mo/Mo (grid)", "3D Rh/Ag (grid)"]), columns: artifactCols }] },
    { id: "geIqst", name: "IQST",
      tables: [{ id: "contact", label: "IQST test (MTF and resolution non-uniformity)", rowLabel: "Test", rows: fixed(mtfRows),
        columns: [reading("res", "Result", null),
          calc("margin", "Margin over the limit", `cases(30 - {res} "if" {row.n} = 9, {res} - ${pick(mtfLo)} "otherwise")`, null, 1)] },
        { id: "mag", label: "IQST test, 1.8x magnified mode", rowLabel: "Test", rows: fixed(["Mo/Mo 5 lp/mm perpendicular", "Mo/Mo 8 lp/mm perpendicular", "Mo/Mo 5 lp/mm parallel", "Mo/Mo 8 lp/mm parallel", "Rh/Ag 5 lp/mm perpendicular", "Rh/Ag 8 lp/mm perpendicular", "Rh/Ag 5 lp/mm parallel", "Rh/Ag 8 lp/mm parallel"]),
          columns: [reading("res", "Result", null), calc("margin", "Margin over the limit", `{res} - cases(30 "if" {row.n} = 1 or {row.n} = 3 or {row.n} = 5 or {row.n} = 7, 9 "otherwise")`, null, 1)] }] },
    { id: "geMtf", name: "Sub-system MTF",
      tables: [sub("large", "Large focal spot sub-system MTF (contact mode)", 2.09, 3.93, [0.48, 0.51], [0.18, 0.19]),
        sub("small", "Small focal spot sub-system MTF (1.8x magnified mode)", 5, 8, [0.3, 0.34], [0.08, 0.11])] },
    { id: "gePhantom", name: "Phantom image quality",
      tables: [{ id: "p2d", label: "Phantom image quality, 2D", rowLabel: "Mode", rows: fixed(["2D AOP standard", "2D auto implant"]), columns: phantomCols },
        { id: "p3d", label: "Phantom image quality, 3D (DBT)", rowLabel: "Reconstruction", rows: fixed(["Planes", "Slabs"]), columns: phantomCols }] },
    { id: "geAop", name: "AOP and SNR",
      tables: [{ id: "snr", label: "AOP and SNR check", rowLabel: "Phantom", rows: fixed(aopRows),
        columns: [reading("snr", "SNR", null), reading("mas", "mAs", "mAs"), reading("dev", "SNR deviation from baseline", null, [0, 0, 0, 0, 0, 0, 0, 0]),
          calc("margin", "Margin over the limits", `min({snr} - ${pick(snrMin)}, {mas} - ${pick(masLo)}, ${pick(masHi)} - {mas}, 0.15 - abs({dev}))`, null, 2)] },
        { id: "aop3d", label: "AOP 3D check (DBT)", rowLabel: "Phantom", rows: fixed(["30 mm", "50 mm"]),
          columns: [reading("mas", "mAs", "mAs"), calc("margin", "Margin over the limits", 'min({mas} - cases(30 "if" {row.n} = 1, 24 "otherwise"), cases(55 "if" {row.n} = 1, 45 "otherwise") - {mas})', null, 1)] }] },
    { id: "geDose", name: "Breast entrance exposure and AGD",
      cells: [reading("hvl", "Measured HVL", "mm Al"), reading("gc", "g x c factor", null), reading("phantomMas", "mAs of the phantom shot", "mAs"),
        reading("hvl3", "Measured HVL, 3D", "mm Al"), reading("gc3", "g x c factor, 3D", null), reading("phantomMas3", "mAs of the 3D phantom shot", "mAs"), reading("phantomMas2", "mAs of the 2D phantom shot (3D + 2D)", "mAs")],
      tables: [{ id: "exp", label: "Breast entrance exposure and AEC reproducibility, 2D", rowLabel: "Exposure", rows: fixed(["#1", "#2", "#3", "#4"]), columns: expCols },
        { id: "exp3d", label: "Breast entrance exposure and AEC reproducibility, 3D", rowLabel: "Exposure", rows: fixed(["#1", "#2", "#3", "#4"]), columns: expCols },
        { id: "exp2d", label: "Breast entrance exposure and AEC reproducibility, 2D part of 3D + 2D", rowLabel: "Exposure", rows: fixed(["#1", "#2", "#3", "#4"]), columns: expCols }] },
    { id: "geKvp", name: "kVp and HVL",
      tables: [{ id: "kvp", label: "kVp accuracy", rowLabel: "Station", rows: fixed(["Mo/Mo 25 kV", "Mo/Mo 26 kV", "Mo/Mo 28 kV", "Rh/Ag 34 kV", "Rh/Ag 40 kV", "Rh/Ag 48 kV"]),
        columns: [reading("nominal", "Nominal kVp", "kV", [25, 26, 28, 34, 40, 48]), reading("meas", "Measured kVp", "kV"),
          calc("err", "% error", "({meas} - {nominal}) / {nominal} times 100", "%", 2)] },
        { id: "hvl", label: "Beam quality, half-value layer", rowLabel: "Target/filter", rows: fixed(["Mo/Mo", "Rh/Ag", "Mo/Cu (CESM)", "Rh/Cu (CESM)"]),
          columns: [reading("kvp", "kVp setting", "kV", [26, 34, 49, 49]), reading("hvl", "Measured HVL", "mm Al"),
            calc("lim", "Minimum allowed", 'cases({kvp} / 100 "if" {row.n} <= 2, 2.5 "otherwise")', "mm Al", 2), calc("margin", "HVL margin", "{hvl} - {lim}", "mm Al", 3)] }] },
    { id: "geOutput", name: "Radiation output",
      tables: [{ id: "rate", label: "Radiation output rate, 4.5 cm above the breast support", rowLabel: "Setting", rows: fixed(["Setting"]),
        columns: [reading("kvp", "kVp", "kV", [28]), reading("ese", "ESE", "mGy"), reading("mas", "mAs", "mAs"), reading("time", "Time", "s"),
          calc("rate", "Air kerma rate", "{ese} / {time}", "mGy/s", 2)] }] },
    { id: "geVol", name: "Volume coverage and paddle deflection",
      tables: [{ id: "cover", label: "Volume coverage (DBT)", rowLabel: "Paddle and focal plane",
        rows: fixed(["24 x 29 flexible: top object", "24 x 29 flexible: bottom object", "24 x 29 standard: top object", "24 x 29 standard: bottom object"]),
        columns: [reading("plane", "Height of the focal plane", "mm"), choice("seen", "Focal plane visible in the volume", YN), calc("bad", "Not visible", 'cases(1 "if" {seen} = "No", 0 "otherwise")', null, 0)] },
        { id: "deflect", label: "Flexible paddle deflection in compression", rowLabel: "Paddle and compression",
          rows: fixed(["24 x 29 flexible: moderate", "24 x 29 flexible: maximum", "19 x 23 flexible: centered", "19 x 23 flexible: left", "19 x 23 flexible: right"]),
          columns: [reading("force", "Compression force", "daN"), choice("clear", "Clearance observed", YN), calc("bad", "No clearance", 'cases(1 "if" {clear} = "No", 0 "otherwise")', null, 0)] }] },
  ];

  // ------------------------------------------------------------------ tests
  const t = [];
  const add = (id, name, section, formula, o, w) => { const x = test(id, name, section, formula, o); x.walkthrough = w; t.push(x); };
  const chk = (id, name, section, items, o = {}, w) => add(id, name, section, null, { kind: "checklist", items, reference: GEQC, ...o }, w);
  const minOf = (c) => `min(${c})`;

  chk("geAws", "Acquisition Workstation Monitor Cleaning and Check", "AWS monitor",
    ["Lines are straight", "Squares appear square", "Ramp bars appear continuous without any contour lines", "The 5 % contrast box is visible", "The 95 % contrast box is visible", "The high contrast (line-pair) resolution patterns at the center and four corners are clearly visible"],
    { criteria: "Every item passes" }, W("Check the acquisition workstation monitor.", "Display the test pattern at the AWS.", "Mark each item and note any failure in the comments."));
  add("geArtifact", "Artifact Evaluation and Flat Field Uniformity (2D)", "Artifacts", "max({data.geArt.a2d.fails})",
    { unit: "failed checks", decimals: 0, max: 0, criteria: "No artifact or flat field problem in any mode", reference: GEQC },
    W("Image the flat field plate or attenuator in each clinical 2D mode and look for artifacts.", "Use the technique listed for each mode.", "Answer Pass, Fail or N/A for each check; use N/A for modes not used clinically."));
  add("geIqst", "IQST Test", "IQST", `min(min({data.geIqst.contact.margin}), min({data.geIqst.mag.margin}))`,
    { unit: "margin", decimals: 1, min: 0, when: R5, criteria: "MTF above the lower limits at 2 and 4 lp/mm (5 and 8 lp/mm magnified); resolution non-uniformity ≤ 30", reference: GEQC },
    W("Image the IQST phantom and read the MTF.", "Run the IQST analysis for each target/filter.", "Enter the MTF at each frequency and the resolution non-uniformity."));
  add("geSubMtf", "Sub-System MTF Measurement", "IQST", "min(min({data.geMtf.large.margin}), min({data.geMtf.small.margin}))",
    { unit: "margin", decimals: 3, min: 0, when: R6, criteria: "MTF above the lower limit at each frequency", reference: GEQC },
    W("Measure the sub-system MTF from an edge image.", "Enter the SD and the signal and background statistics for each track.", "The two frequencies are computed from them."));
  add("gePhantom2d", "Phantom Image Quality (2D)", "Phantom image quality", "min({data.gePhantom.p2d.margin})",
    { unit: "score margin", decimals: 1, min: 0, criteria: "At least 4 fibers, 3 speck groups and 3 masses", reference: "ACR Mammography QC Manual" },
    W("Score the accreditation phantom image in 2D.", "Image the phantom in AOP standard mode and, if used clinically, auto implant mode.", "Count fibers, speck groups and masses after deduction."));
  add("geAop", "AOP and SNR Check", "AOP and SNR", "min({data.geAop.snr.margin})",
    { unit: "margin", decimals: 2, min: 0, criteria: "SNR at or above the limit, mAs within its range, SNR within ± 0.15 of baseline", reference: GEQC },
    W("Image the phantom at each thickness in AOP mode.", "Record the SNR and the mAs used.", "Enter the SNR deviation from the baseline where the template asks for it."));
  add("geLight", "X-Ray Field to Light Field", "Collimation", "max({data.geColl.light.pct})",
    { unit: "% SID", max: 2, criteria: "Left + right and anterior + chest wall deviations each ≤ 2 % of SID", reference: "21 CFR 1020.31(f)" },
    W("Compare the light field with the x-ray field.", "Place the attenuator and measure the edge deviations for each field of view.", "Enter each deviation in mm."));
  add("geIr", "X-Ray Field to Image Receptor Alignment", "Collimation", "max({data.geColl.ir.over})",
    { unit: "mm over the limit", decimals: 1, max: 0, criteria: "Left, right and anterior edges within 13.2 mm; chest wall within 10 mm", reference: GEQC },
    W("Compare the x-ray field with the image receptor.", "Measure the edge deviations in the image for each field of view.", "Enter each deviation in mm."));
  add("geCwAlign", "Compression Paddle Chest Wall Edge Alignment", "Collimation", "max({data.geCw.paddle.bad})",
    { unit: "out of range", decimals: 0, max: 0, criteria: "0 ≤ result < 6.6 mm for every paddle", reference: GEQC },
    W("Check where each compression paddle edge falls at the chest wall.", "Image the coin and each paddle and measure on the AWS.", "Enter the coin diameter and the measurement for each paddle."));
  add("geBeeRepro", "Breast Entrance Exposure and AEC Reproducibility", "Dose", `max(${[A("geDose.exp.ese"), A("geDose.exp.mas")].map((l) => `sd(${l}) / mean(${l})`).join(", ")})`,
    { unit: "COV", decimals: 4, max: 0.05, criteria: "COV of exposure and of mAs ≤ 0.05", reference: "21 CFR 900.12(e)(5)(vii)" },
    W("Make repeated exposures of the phantom in the clinical AEC mode.", "Record the measured exposure, mAs, displayed ESE and AGD for each."));
  const agd2d = `mean(${A("geDose.exp.ese")}) times 1.087 times ${A("geDose.gc")} times cases(${A("geDose.phantomMas")} / mean(${A("geDose.exp.mas")}) "if" ${A("geDose.phantomMas")} > 0, 1 "otherwise")`;
  add("geAgd", "Average Glandular Dose (2D)", "Dose", agd2d, { unit: "mGy", max: 3, criteria: "AGD for the average breast ≤ 3 mGy", reference: GEQC },
    W("Compute the AGD from the measured exposure.", "Enter the HVL-based g x c factor and the mAs of the phantom shot."));
  add("geAgdAcc", "Displayed ESE and AGD Accuracy (2D)", "Dose",
    `max(abs(mean(${A("geDose.exp.eseSys")}) - mean(${A("geDose.exp.ese")})) / mean(${A("geDose.exp.ese")}), abs(mean(${A("geDose.exp.agdSys")}) - (${agd2d})) / (${agd2d})) times 100`,
    { unit: "%", max: 25, criteria: "Displayed ESE and AGD within 25 % of the measured and computed values", reference: GEQC },
    W("Compare the displayed ESE and AGD with the measured and computed values.", "Enter the displayed values for each exposure."));
  add("geKvp", "kVp Accuracy", "kVp and HVL", "max(max({data.geKvp.kvp.err}), -min({data.geKvp.kvp.err}))",
    { unit: "%", max: 5, criteria: "Mean kVp within ± 5 % of nominal at every station", reference: "21 CFR 900.12(e)(5)(vi)" },
    W("Compare measured kVp with nominal.", "Place the kV meter at the breast support and expose at each station."));
  add("geHvl", "Beam Quality Assessment (Half-Value Layer)", "kVp and HVL", "min({data.geKvp.hvl.margin})",
    { unit: "mm Al", decimals: 3, min: 0, criteria: "HVL ≥ kVp/100 (≥ 2.5 mm Al for CESM)", reference: "21 CFR 900.12(e)(5)(iv)" },
    W("Measure the half-value layer for each target/filter.", "Place the dosimeter at the breast support with the paddle in the beam."));
  add("geOutput", "Radiation Output Rate", "Output", "{data.geOutput.rate.rate.1}",
    { unit: "mGy/s", min: 7, when: R6, criteria: "Air kerma rate ≥ 7.0 mGy/s over an exposure longer than 3 s", reference: GEQC },
    W("Measure the radiation output rate.", "Place the dosimeter 4.5 cm above the breast support and make a long exposure."));
  chk("geAssembly", "Mammographic Unit Assembly Evaluation", "Unit assembly",
    ["System does not move during normal use and attachments are stable", "All moving parts move freely, without hitting or rubbing", "There are no impediments or objects in the way of full motion", "All locks and limits perform as expected",
      "Image bucky returns to the correct position and does not shift or vibrate during use", "Patient or operator is not exposed to sharp or rough edges, or other hazards", "Operator technique control charts are posted and up to date",
      "Operator protected during exposure by adequate radiation shielding", "All indicator lights are working properly", "Compressed breast thickness scale accurate to ± 5 mm (5 to 10 daN)", "Compressed breast thickness scale reproducible",
      "Autodecompression can be overridden to maintain compression (and status displayed)", "Manual emergency compression release can be activated in the event of a power failure"],
    { criteria: "Every item passes", reference: "21 CFR 900.12(e)(3)" }, W("Check the mechanical condition and safety of the unit.", "Work through the checklist with the unit powered.", "Mark any item that fails and describe it in the comments."));
  add("geArtifact3d", "Artifact Evaluation and Flat Field Uniformity (DBT)", "DBT", "max({data.geArt.a3d.fails})",
    { unit: "failed checks", decimals: 0, max: 0, applies: "{unit.dbt}", criteria: "No artifact or flat field problem in either mode", reference: GEQC },
    W("Image the attenuator in 3D mode for each target/filter and review the reconstructed images.", "Answer Pass, Fail or N/A for each check."));
  add("gePhantom3d", "Phantom Image Quality (DBT)", "DBT", "min({data.gePhantom.p3d.margin})",
    { unit: "score margin", decimals: 1, min: 0, applies: "{unit.dbt}", criteria: "At least 4 fibers, 3 speck groups and 3 masses", reference: "ACR Mammography QC Manual" },
    W("Score the phantom in the 3D reconstruction.", "Review the best plane and the best slab and count fibers, speck groups and masses after deduction."));
  add("geAop3d", "AOP 3D Check (DBT)", "DBT", "min({data.geAop.aop3d.margin})",
    { unit: "margin", decimals: 1, min: 0, when: R6, applies: "{unit.dbt}", criteria: "mAs within its range at 30 mm (30 to 55) and 50 mm (24 to 45)", reference: GEQC },
    W("Image the phantom at 30 and 50 mm in 3D AOP mode.", "Record the mAs used."));
  const agd3d = `mean(${A("geDose.exp3d.ese")}) times 1.087 times ${A("geDose.gc3")} times ${A("geDose.phantomMas3")} / mean(${A("geDose.exp3d.mas")})`;
  const agd2of = `mean(${A("geDose.exp2d.ese")}) times 1.087 times ${A("geDose.gc")} times ${A("geDose.phantomMas2")} / mean(${A("geDose.exp2d.mas")})`;
  add("geAgd3d", "Average Glandular Dose (DBT, 3D + 2D)", "DBT", `${agd3d} + ${agd2of}`,
    { unit: "mGy", max: 3, applies: "{unit.dbt}", criteria: "Combined 3D + 2D AGD ≤ 3 mGy", reference: GEQC },
    W("Compute the combined AGD of the 3D and 2D parts.", "Expose the phantom in 3D + 2D mode and record the exposure and mAs of each part."));
  add("geAgdAcc3d", "Displayed ESE and AGD Accuracy (DBT, 3D + 2D)", "DBT",
    `max(abs(mean(${A("geDose.exp3d.eseSys")}) + mean(${A("geDose.exp2d.eseSys")}) - mean(${A("geDose.exp3d.ese")}) - mean(${A("geDose.exp2d.ese")})) / (mean(${A("geDose.exp3d.ese")}) + mean(${A("geDose.exp2d.ese")})), ` +
    `abs(mean(${A("geDose.exp3d.agdSys")}) + mean(${A("geDose.exp2d.agdSys")}) - (${agd3d} + ${agd2of})) / (${agd3d} + ${agd2of})) times 100`,
    { unit: "%", max: 25, applies: "{unit.dbt}", criteria: "Displayed values within 25 % of the measured and computed values", reference: GEQC },
    W("Compare the displayed ESE and AGD of the 3D + 2D exposure with the measured values.", "Use the same 3D + 2D exposures as the combined AGD."));
  add("geVolume", "Volume Coverage (DBT)", "DBT", "max({data.geVol.cover.bad})",
    { unit: "planes not visible", decimals: 0, max: 0, applies: "{unit.dbt}", criteria: "Top and bottom object focal planes visible in the reconstructed volume", reference: GEQC },
    W("Acquire the volume coverage phantom with each paddle and review it later at the RWS.", "Answer Yes when the focal plane is visible."));
  add("gePaddleDeflect", "Flexible Paddle Deflection in Compression", "Compression", "max({data.geVol.deflect.bad})",
    { unit: "paddles without clearance", decimals: 0, max: 0, criteria: "Clearance observed at every compression", reference: GEQC },
    W("Check that the flexible paddles clear the phantom under compression.", "Compress a phantom at the listed force and record whether clearance is observed."));
  chk("geTechQc", "Evaluation of Technologist QC Program", "Technologist QC",
    ["Acquisition station monitor cleaning (daily, monthly)", "Viewboxes and viewing conditions (weekly)", "Flat field test and detector calibration (weekly)", "IQST (weekly)", "Phantom image quality (weekly)", "AOP and SNR check (monthly)",
      "Visual checklist (monthly)", "Repeat analysis check (quarterly)", "Compression force test (semiannually)", "Flat field test and detector calibration, DBT (weekly)", "Phantom image quality, 3D (weekly)", "Review workstation QC (see FDA guidance)",
      "Film printer QC (if applicable)", "Mobile unit quality control (if applicable)"], { criteria: "Every applicable item passes", reference: "GE QC manual; 21 CFR 900.12(d)" },
    W("Review the technologist's QC program.", "Review the QC records at the frequency stated for each item."));
  chk("geRws", "Review Workstation (RWS) QC", "Technologist QC", ["Review workstation QC performed and within tolerance (details in the Mammography Monitors report)"],
    { criteria: "Performed for every review workstation, on-site or off-site", reference: "AAPM MPPG 17" }, W("Confirm review workstation QC was done.", "The detailed monitor tests belong to the Mammography (Monitor) report."));

  const ge = {
    make: "GE", note: "GE Pristina and other GE units: tests and pages from the practice's GE templates (5845677-8EN Rev 5 and 5762778-8EN Rev 6); the Hologic tests do not apply.",
    ops: [...base.removeAll(), ...gePages.map((p) => ({ op: "addPage", page: p })), ...t.map((x) => ({ op: "add", test: x }))],
  };

  // SenoClaire: the older GE set (sub-system MTF, radiation output) plus the SenoClaire tomosynthesis tests with the MTD.
  const sen = (id, name, section, items, o, w) => { const x = test(id, name, section, null, { kind: "checklist", items, reference: "GE SenoClaire QC manual", ...o }); x.walkthrough = w; return x; };
  const senoTests = [
    sen("senoCnr", "CNR and MTF Measurement with MTD (SenoClaire)", "DBT", ["MTF at 2 lp/mm and 4 lp/mm above the lower limits (parallel and perpendicular)", "CNR recorded; change in CNR ≤ 0.2 (not applicable for an equipment evaluation)"], { applies: "{unit.dbt}", criteria: "Every item passes" },
      W("Image the IQST phantom with the MTD and read the MTF and CNR.", "Compare the CNR with the baseline.")),
    sen("senoFlat3d", "Reconstructed Image Uniformity (SenoClaire DBT)", "DBT", ["3D brightness non-uniformity ≤ 15 and SNR non-uniformity ≤ 50 for Mo/Mo and Rh/Ag"], { applies: "{unit.dbt}", criteria: "Every item passes" },
      W("Acquire the 3D flat field and run the uniformity analysis.", "Compare each result with its upper limit.")),
    sen("senoGrid", "Grid Texture Test (SenoClaire)", "DBT", ["No grid texture visible in the images"], { applies: "{unit.dbt}", criteria: "Every item passes" }, W("Review the 2D and 3D flat field images for grid texture.", "Mark Fail when texture is visible.")),
    sen("senoMtdCw", "Compression Paddle Border to Chest Wall Alignment with MTD (SenoClaire)", "DBT", ["Paddle border within the chest wall limit with the MTD"], { applies: "{unit.dbt}", criteria: "Every item passes" },
      W("Image the MTD with each paddle.", "Check the paddle border at the chest wall.")),
    sen("senoMtdArtifact", "Artifact Evaluation and Flat Field Uniformity with MTD (SenoClaire)", "DBT", ["No artifacts or flat field problems with the MTD"], { applies: "{unit.dbt}", criteria: "Every item passes" },
      W("Image the flat field with the MTD in place.", "Review for artifacts.")),
  ];
  const seno = {
    make: "GE", model: "SenoClaire", note: "SenoClaire: sub-system MTF and radiation output as in the older GE template, SenoClaire DBT tests with the MTD, no IQST.",
    ops: [{ op: "remove", id: "geIqst" }, { op: "remove", id: "geAop3d" },
      { op: "patch", id: "geSubMtf", set: { when: null } }, { op: "patch", id: "geOutput", set: { when: null } },
      ...senoTests.map((x) => ({ op: "add", test: x })), { op: "patch", id: "geVolume", set: { criteria: "Top and bottom object focal planes visible in the reconstructed volume (SenoClaire)" } }],
  };
  return { ge, seno };
};
