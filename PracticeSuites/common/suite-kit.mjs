// Shared helpers for the practice's test suites (format "olympus-test-suite", schemaVersion 5). See
// docs for the formula language: {data.page.table.col}, {unit.key}, {const.x}, {row.n}, cases(), mean(), sd(), linfit().
import { writeFileSync } from "node:fs";
import { join } from "node:path";

/** A reading column or page cell. defaults: one value per fixed row (a row is "used" only if a reading differs from its default). */
export const reading = (id, label, unit, defaults, decimals) =>
  ({ id, label, kind: "reading", ...(unit && { unit }), ...(defaults && { defaults }), ...(decimals != null && { decimals }) });
export const calc = (id, label, formula, unit, decimals = 2) => ({ id, label, kind: "calculated", formula, decimals, ...(unit && { unit }) });
/** A choice column (tables only: page cells may only be readings or calculated). */
export const choice = (id, label, items, defaults) => ({ id, label, kind: "choice", items, ...(defaults && { defaults }) });
/** A text column (tables only). */
export const textCol = (id, label) => ({ id, label, kind: "text" });
export const fixed = (labels) => ({ mode: "fixed", labels });

// Population SD / COV (Excel STDEV.P), so results match the practice's past reports.
export const popSd = (...l) => { const a = l.join(", "); return `sd(${a}) times sqrt((count(${a}) - 1) / count(${a}))`; };
export const popCovPct = (...l) => `${popSd(...l)} / mean(${l.join(", ")}) times 100`;

/** Constants from [id, value, unit, label] rows. */
export const constants = (rows) => rows.map(([id, value, unit, label]) => ({ id, value, unit, label }));

/** Writes the suite envelope to dir/file. definition: { equipment, generalNotes, constants, pages, tests, overrides }. */
export const writeSuite = ({ dir, file, modality, name, description, changeNote, definition }) => {
  const envelope = { format: "olympus-test-suite", schemaVersion: 5, suite: { modality, name, description }, version: { changeNote }, definition };
  writeFileSync(join(dir, file), JSON.stringify(envelope, null, 2) + "\n");
  console.log(file, definition.tests.length, "tests,", definition.pages.length, "pages");
};

// ---- Minimum half-value layer, 21 CFR 1020.30(m)(1) Table 1 ("other x-ray systems", made on or after 10 Jun 2006) ----
// The CFR allows linear interpolation (and extrapolation) between the listed potentials. The 50 / 51 and 70 / 71 kVp pairs are
// the table's own steps, so a kVp between two rows is interpolated between those two rows only.
export const HVL_TABLE_OTHER = [[30, 0.3], [40, 0.4], [50, 0.5], [51, 1.3], [60, 1.5], [70, 1.8], [71, 2.5], [80, 2.9], [90, 3.2],
  [100, 3.6], [110, 3.9], [120, 4.3], [130, 4.7], [140, 5.0], [150, 5.4]];

/**
 * A formula for the minimum HVL (mm Al) at a tube potential, linearly interpolated between the table's rows: the 30 kVp value
 * below 30 kVp, the last segment's slope above 150 kVp. kvpExpr is a formula expression such as "{set}" or "{data.page.table.kvp.1}".
 * Use it instead of copying a stepped lookup: the Excel's VLOOKUP gives the lower row's value between rows, which is too lenient.
 */
export const minHvl = (kvpExpr, table = HVL_TABLE_OTHER) => {
  const kv = `(${kvpExpr})`;
  const num = (x) => String(+x.toFixed(6));
  const line = (a, b) => `${num(a[1])} + (${kv} - ${a[0]}) times (${num(b[1] - a[1])} / ${b[0] - a[0]})`;
  const arms = [`${num(table[0][1])} "if" ${kv} <= ${table[0][0]}`];
  for (let i = 1; i < table.length; i++) arms.push(`${line(table[i - 1], table[i])} "if" ${kv} <= ${table[i][0]}`);
  arms.push(`${line(table[table.length - 2], table[table.length - 1])} "otherwise"`);
  return `cases(${arms.join(", ")})`;
};
