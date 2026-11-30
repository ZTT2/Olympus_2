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
