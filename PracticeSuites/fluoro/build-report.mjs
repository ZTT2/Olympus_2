// Builds the "Fluoroscopic" test report templates that reproduce the printed pages of the practice's Fluoroscopic V11 (room, C-arm,
// cath lab) and Mini C-Arm V6 Excel templates. Run: node build-report.mjs
// Writes fluoro-room / fluoro-c-arm / fluoro-cath-lab / fluoro-mini-c-arm .olympus-template.json (pictures embedded).
// The cover, header, footer, summary page and credentials page come from ../common/report-kit.mjs.
import { dirname } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const NOTIFY = "In fluoroscopy, notification values are used as benchmarks for fluoroscopy users to be aware of potential adverse radiation effects. "
  + "Longer and more complex fluoroscopy procedures have a high chance of producing tissue reactions in patients at the irradiated area. These "
  + "notification values are typically set at 2 Gy, 5 Gy and 15 Gy of exposure, where 2 Gy is the threshold at which skin erythema may occur and "
  + "at 15 Gy erythema can progress into deep lesions and necrosis, for which long term recovery and surgical intervention may be required. The "
  + "estimated time to reach these notification values based upon average measured patient exposure rates below. These times may vary according "
  + "to patient thickness and variation of fluoroscopy acquisition settings.";

const build = (kind) => {
  const mini = kind === "mini", carm = kind === "carm";
  const k = reportKit({ dir: here, title: "Fluoroscopic Physics Evaluation" });
  const { block, text, heading, columns, pageData, chart, results, performed, pageBreak, image } = k;
  const cur = mini ? "µA" : "mA";
  const rateUnit = "mGy/min";
  // A section's Comments box (from the one-row comments table on the section's input page); nothing prints when it is empty.
  const comments = (item) => block("notes", { title: "Comments", source: "page", pageItem: item, style: "practice", hideWhenEmpty: true });

  // The Medtronic O-arm's radiographic mode (Radiographic O-Arm V1): printed only for units whose suite carries those tests.
  const radiographic = () => {
    const D = "{data.radTechnique", RO = "{data.radTechnique.output";
    const w = (...ids) => performed(...ids);
    const means = ["L", "C", "R"].map((s) => `mean({data.radAec.exposures.mr${s}})`).join(", ");
    const eseChart = (title, row) => chart(title, "bar",
      [`Site ESD | | {data.radEse.exams.esd.${row}}`, `AD | | {data.radEse.exams.ad.${row}}`, `DRL | | {data.radEse.exams.drl.${row}}`], { yLabel: "mGy", height: 120 }, w("radEse"));
    return [
      pageBreak(w("radKvpAccuracy")),
      heading("Radiographic Mode: kVp Accuracy and Reproducibility", 2, w("radKvpAccuracy")),
      pageData("radTechnique", "kvp", ["set | Indicated kVp", "m1 | 1", "m2 | 2", "m3 | 3", "m4 | 4", "avg | Mean", "err | % Error | %", "ok | Pass / Fail"],
        [" | 1", "Measured Voltage (kV) | 4", " | 3"], w("radKvpAccuracy")),
      heading("Radiographic Mode: Timer Accuracy and Reproducibility", 2, w("radTimerAccuracy")),
      pageData("radTechnique", "time", ["set | Indicated Time (ms)", "m1 | 1", "m2 | 2", "m3 | 3", "m4 | 4", "avg | Mean", "err | % Error | %", "ok | Pass / Fail"],
        [" | 1", "Measured Exposure Time (ms) | 4", " | 3"], w("radTimerAccuracy")),
      results("Radiographic mode: Generator", w("radKvpAccuracy")),
      comments("radTechnique.comments.text"),
      pageBreak(w("radKvpAccuracy")),
      heading("Radiographic Mode: kVp vs mR/mAs", 2, w("radKvpVsOutput")),
      pageData("radTechnique", "output", ["kvp | kVp", "mas | mAs", "avg | Measured Exposure (mR)", "mrPerMas | mR/mAs"], [], w("radKvpVsOutput")),
      chart("kVp vs. mR/mAs", "scatter", [`mR/mAs | ${RO}.kvp} | ${RO}.mrPerMas} | points+fit`], { xLabel: "kVp", yLabel: "mR/mAs" }, w("radKvpVsOutput")),
      heading("Radiographic Mode: Half-Value Layer (Beam Quality)", 2, w("radHvl")),
      pageData("radTechnique", "hvl", ["kvp | kVp", "hvl | Measured HVL (mm Al)", "req | Pass Criteria (mm Al)", "ok | Pass / Fail"], [], w("radHvl")),
      chart("HVL vs. kVp", "line", [`Measured HVL | ${D}.hvl.kvp} | ${D}.hvl.hvl} | dashed`, `Minimum Allowed | ${D}.hvl.kvp} | ${D}.hvl.req} | dashed`],
        { xLabel: "kVp", yLabel: "mm Al" }, w("radHvl")),
      results("Radiographic mode: Beam quality", w("radHvl")),
      pageBreak(w("radLinearity")),
      heading("Radiographic Mode: Exposure Linearity", 2, w("radLinearity")),
      pageData("radLinearity", "steps", ["#row | Focal Spot", "mas | mAs", "mr | Measured Exposure (mR)", "mrPerMas | mR/mAs"], [], w("radLinearity")),
      chart("Exposure Linearity", "scatter", ["mR/mAs | {data.radLinearity.steps.mas} | {data.radLinearity.steps.mrPerMas} | points"],
        { xLabel: "mAs", yLabel: "mR/mAs", lines: ["Allowable Range | 1.1 * mean({data.radLinearity.steps.mrPerMas}) | dashed",
          "Allowable Range | 0.9 * mean({data.radLinearity.steps.mrPerMas}) | dashed"] }, w("radLinearity")),
      results("Radiographic mode: Output", w("radLinearity")),
      comments("radLinearity.comments.text"),
      pageBreak(w("radAecBalance")),
      heading("Radiographic Mode: Table AEC Reproducibility and Balance", 2, w("radAecBalance")),
      pageData("radAec", "setup", ["kvp | kVp", "sid | SID (in.)", "phantom | Phantom"], [], w("radAecBalance")),
      pageData("radAec", "exposures", ["#row | Exposure No.", "mrL | mR", "masL | mAs", "mrC | mR", "masC | mAs", "mrR | mR", "masR | mAs"],
        [" | 1", "Left AEC | 2", "Center AEC | 2", "Right AEC | 2"], w("radAecBalance")),
      chart("Table Balance", "numberLine",
        ["L | mean({data.radAec.exposures.mrL})", "C | mean({data.radAec.exposures.mrC})", "R | mean({data.radAec.exposures.mrR})"],
        { height: 70, lines: [`Min | 0.95 * mean(${means})`, `Balanced | mean(${means})`, `Max | 1.05 * mean(${means})`] }, w("radAecBalance")),
      heading("AEC Test", 3, w("radAecTest")),
      pageData("radAec", "chambers", ["#row | AEC Chamber", "mas | mAs", "lo | Minimum (mAs)", "hi | Maximum (mAs)", "ok | Pass / Fail"], [], w("radAecTest")),
      results("Radiographic mode: AEC", w("radAecBalance")),
      comments("radAec.comments.text"),
      pageBreak(w("radEse")),
      heading("Radiographic Mode: Entrance Skin Exposure (ESE)", 2, w("radEse")),
      pageData("radEse", "exams", ["#row | Exam", "kvp | kVp", "mas | mAs", "sid | SID | in.", "sdd | SDD | in.", "esd | Site ESD | mGy", "ad | AD* | mGy", "drl | DRL* | mGy", "ok | Pass / Fail"], [], w("radEse")),
      results("Radiographic mode: Patient dose", w("radEse")),
      comments("radEse.comments.text"),
      block("columns", { widths: [1, 1, 1] }, w("radEse"), [[eseChart("Lumbar Spine (A/P)", 1)], [eseChart("Chest (P/A)", 2)], [eseChart("Abdomen (A/P)", 3)]]),
      block("text", { text: "*Achievable Doses defined in NCRP 172. Diagnostic Reference Levels defined in ICRP 135.", style: "caption" }, w("radEse")),
    ];
  };

  const notify = (title, row, when) => chart(title, "gauge",
    [2, 5, 15].map((gy) => `${gy} Gy | ${gy} | ${gy * 1000} / {data.dose.rates.meas.${row}}`), { yLabel: "min", height: 90 }, when);

  const body = [...k.front(),
    // Checklists
    heading("General Fluoroscopic Requirements Checklist"),
    pageData("checklists", "general", ["#row | Description", "answer | Pass / Fail"], [], null, { skipUnusedRows: false }),
    comments("checklists.commentsGeneral.text"),
    heading("Physical and Mechanical Checklist"),
    pageData("checklists", "physical", ["category | Category", "#row | Checklist Item", "answer | Pass / Fail"], [], null, { skipUnusedRows: false, mergeRepeated: ["category"] }),
    comments("checklists.commentsPhysical.text"),
    results("Checklists"),
    pageBreak(),
    // kVp accuracy and output
    heading("kVp Accuracy"),
    pageData("generator", "stations", ["set | kVp", `cur | ${cur}`, "meas | Measured kVp", "err | % Error | %", "=± 5 % | Pass Criteria", "ok | Pass / Fail"]),
    results("Generator"),
    comments("generator.commentsKvp.text"),
    // The Excel has one chart on this page (the output); the kVp errors are in the table and the result.
    heading(`kVp vs. (mR/min)/${cur}`),
    pageData("generator", "output", ["set | kVp", `cur | ${cur}`, "rate | Measured mR/min", "rpm | (mR/min)/" + cur]),
    chart(`kVp vs. (mR/min)/${cur}`, "scatter", [`(mR/min)/${cur} | {data.generator.output.set} | {data.generator.output.rpm} | points+fit`],
      { xLabel: "kVp", yLabel: `(mR/min)/${cur}` }),
    pageBreak(),
    // HVL
    heading("Half-Value Layer (Beam Quality)"),
    pageData("generator", "hvl", ["set | kVp", "hvl | HVL (mm Al)", "req | Pass Criteria (mm Al)", "ok | Pass / Fail"]),
    chart("HVL vs. kVp", "line", ["Measured HVL | {data.generator.hvl.set} | {data.generator.hvl.hvl} | dashed",
      "Minimum Allowed | {data.generator.hvl.set} | {data.generator.hvl.req} | dashed"], { xLabel: "kVp", yLabel: "mm Al" }),
    results("Beam quality"),
    comments("generator.commentsHvl.text"),
    pageBreak(),
    // ESE: the measured rates, chart and notification times print on every unit that has them; a unit with no dose-rate display
    // (no "ese" test) prints the table without the Displayed and % Error columns.
    heading("Entrance Skin Exposure (ESE)", 2, performed("doseRates")),
    columns([1, 1],
      [block("text", { text: "Phantom: 7\" x 7\" Al Blocks\nAdult thickness 4.5 cm; child thickness 2.25 cm", style: "body" }, performed("doseRates"))],
      [pageData("dose", "setup", ["protocol | Site Protocol", "irp | IRP", "frameRate | Frame Rate", "fps | Pulse Rate | fps"], [], performed("doseRates"), { skipUnusedRows: false })]),
    ...(mini ? [block("text", { text: `Dose rates in ${rateUnit}; the Unfors reading is made at 40 cm and scaled to the 42.5 cm IRP.`, style: "caption" }, performed("doseRates"))] : []),

    pageData("dose", "rates", mini

      ? ["mode | Mode", "phantom | Phantom", "field | Field", "kvp | kVp", `cur | ${cur}`, "raw | Unfors 40 cm", "irp | Unfors at IRP", "disp | Displayed", "err | % Error | %", "=± 35 % | Pass Criteria", "ok | Pass / Fail"]
      : ["mode | Mode", "phantom | Phantom", "field | Field", "kvp | kVp", `cur | ${cur}`, `meas | Measured ${rateUnit}`, `disp | Displayed ${rateUnit}`, "err | % Error | %", "=± 35 % | Pass Criteria", "ok | Pass / Fail"],
      [], performed("ese")),
    pageData("dose", "rates", ["mode | Mode", "phantom | Phantom", "field | Field", "kvp | kVp", `cur | ${cur}`, mini ? `irp | Measured ${rateUnit}` : `meas | Measured ${rateUnit}`],
      [], `${performed("doseRates")} and not ${performed("ese")}`),
    results("Dose rate", performed("doseRates")),
    ...(mini ? [] : [comments("dose.comments.text")]),
    // As the Excel: the body outline (the entrance point) beside the rate comparison chart.
    columns([1, 3],
      [image("body-outline.png", 70, {}, performed("doseRates"))],
      [chart("ESE Rate Comparison", "bar",
        [`Normal | | {data.dose.rates.${mini ? "irp" : "meas"}.1}`, ...(mini ? [] : [`HLC/Boost | | {data.dose.rates.meas.6}`, `Cine | | {data.dose.rates.meas.7}`])],
        { yLabel: rateUnit, height: 110 }, performed("doseRates"))]),
    pageBreak(performed("doseRates")),
    // Notification values
    heading("Estimated Time to Notification Values", 2, performed("doseRates")),
    block("text", { text: NOTIFY, style: "caption" }, performed("doseRates")),
    // The Excel's notification-value dials: one gauge per mode, bands to 2, 5 and 15 Gy labelled with the minutes to reach them.
    notify("Normal", 1, performed("doseRates")),
    ...(mini ? [] : [notify("HLC/Boost", 6, `${performed("doseRates")} and {unit.hlc}`), notify("Cine", 7, `${performed("doseRates")} and {unit.cine}`)]),
    pageBreak(),
    // Maximum exposure rate
    heading("Maximum Exposure Rate"),
    text("Phantom details: 10\" x " + (mini ? "12\"" : "12\"") + " Pb, 1.58 mm", "body"),
    pageData("maxRate", "rates", ["#row | Mode", "disp | Displayed mGy/min", "kvp | kVp", `cur | ${cur}`, "meas | Measured Max R/min", ...(mini ? ["measGy | Measured Max mGy/min"] : []),
      "limit | Pass Criteria R/min", "ok | Pass / Fail"]),
    results("Maximum exposure rate"),
    comments("maxRate.comments.text"),
    // The Excel draws 10 R/min over Normal and 20 R/min over HLC/Boost: two lines with a high-level control, one without.
    chart("Maximum Exposure Rate", "bar",
      [`Normal | | {data.maxRate.rates.meas.1}`, ...(mini ? [] : [`HLC/Boost | | {data.maxRate.rates.meas.2}`])],
      { yLabel: "Exposure Rate (R/min)", height: 110, lines: mini ? ["Maximum Allowed (Normal) | 10 | dashed"]
        : ["Maximum Allowed (Normal) | 10 | dashed", "Maximum Allowed (HLC/Boost) | 20 | dashed"] }, mini ? null : performed("maxRateHlc")),
    ...(mini ? [] : [chart("Maximum Exposure Rate", "bar", [`Normal | | {data.maxRate.rates.meas.1}`],
      { yLabel: "Exposure Rate (R/min)", height: 110, lines: ["Maximum Allowed | 10 | dashed"] }, `not ${performed("maxRateHlc")}`)]),
    pageBreak(),
    // Image quality
    heading("Image Quality"),
    heading("High Contrast Resolution", 3),
    pageData("imageQuality", "highContrast", ["mode | Mode", "field | Field", "kvp | kVp", `cur | ${cur}`, "mesh | Observed Mesh", "=≥ 24 mesh | Pass Criteria", "ok | Pass / Fail"]),
    heading("Low Contrast Resolution", 3),
    pageData("imageQuality", "lowContrast", ["mode | Mode", "field | Field", "kvp | kVp", `cur | ${cur}`, "contrast | % Contrast | %", "target | Smallest Visible Target | mm", "=≤ 3.1 mm | Pass Criteria", "ok | Pass / Fail"]),
    heading("Artifact and Qualitative Evaluation", 3),
    pageData("imageQuality", "artifacts", ["#row | Artifact and Qualitative Evaluation", "answer | "], [], null, { skipUnusedRows: false }),
    results("Image quality"),
    comments("imageQuality.comments.text"),
    columns([1, 1],
      [chart("High Contrast Resolution", "scatter", ["Max Resolution | {data.imageQuality.history.year} | {data.imageQuality.history.high} | points"], { xLabel: "Year", yLabel: "Max Resolution (wires/inch)" })],
      [chart("Low Contrast Resolution", "scatter", ["Smallest Visible Target | {data.imageQuality.history.year} | {data.imageQuality.history.low} | points"], { xLabel: "Year", yLabel: "Smallest Visible Target (mm)" })]),
    ...(!carm ? [] : [
      pageBreak(performed("hcIq3d")),
      heading("Image Quality - 3D", 2, performed("hcIq3d")),
      heading("High Contrast Resolution", 3, performed("hcIq3d")),
      pageData("iq3dHigh", "highContrast", ["#row | Mode", "field | Field", "kvp | kVp", "cur | mA", "group | Observed Line Pair Group"], [], performed("hcIq3d")),
      heading("Low Contrast Resolution", 3, performed("hcIq3d")),
      pageData("iq3dLow", "lowContrast", ["#row | Mode", "field | Field", "kvp | kVp", "cur | mA", "distinguishable | Targets Distinguishable?"], [], performed("hcIq3d"), { skipUnusedRows: false }),
      heading("Artifact and Qualitative Evaluation", 3, performed("hcIq3d")),
      pageData("iq3dArtifacts", "artifacts", ["#row | Artifact and Qualitative Evaluation", "answer | "], [], performed("hcIq3d"), { skipUnusedRows: false }),
      results("Image quality 3D", performed("hcIq3d")),
      comments("iq3dArtifacts.comments.text"),

      ...radiographic(),
    ]),
    ...k.back()];
  return { k, body };
};

for (const [file, name, scope, kind] of [
  ["fluoro-room.olympus-template.json", "Fluoroscopic", "Fluoroscopy (Room)", "room"],
  ["fluoro-c-arm.olympus-template.json", "Fluoroscopic (C-Arm)", "Fluoroscopy (C-Arm)", "carm"],
  ["fluoro-cath-lab.olympus-template.json", "Fluoroscopic (Cath Lab)", "Fluoroscopy (Cath Lab)", "cath"],
  ["fluoro-mini-c-arm.olympus-template.json", "Fluoroscopic (Mini C-Arm)", "Fluoroscopy (Mini C-Arm)", "mini"]]) {
  const mini = kind === "mini";
  const { k, body } = build(kind);
  k.writeTemplate({ file, name, scope, body,
    description: mini ? "Matches the practice's Fluoroscopic Mini C-Arm V6 Excel report pages." : "Matches the practice's Fluoroscopic V11 Excel report pages.",
    changeNote: mini ? "From the practice's Fluoroscopic Mini C-Arm template V6." : "From the practice's Fluoroscopic template V11." });
}
