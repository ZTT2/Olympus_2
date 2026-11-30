// Builds a report template from a practice suite file: every input page becomes a heading, its tables (printed as the Excel's print
// sheets do) and the Test / Result / Limits / Status tables of the sections its tests belong to, gated on the tests having been
// performed. The annual test descriptions come from each test's criteria. Used by build-report.mjs and build-pet-report.mjs.
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { reportKit } from "../common/report-kit.mjs";

const here = dirname(fileURLToPath(import.meta.url));

export function buildReport({ suiteFile, templateFile, title, scope, description, changeNote, pageOrder = null, skipPages = [] }) {
  const def = JSON.parse(readFileSync(join(here, suiteFile), "utf8")).definition;
  const k = reportKit({ dir: here, title });
  const { text, heading, pageData, results, performed, pageBreak } = k;
  const readers = (pageId) => def.tests.filter((t) => t.formula.includes(`data.${pageId}.`)).map((t) => t);
  const pages = (pageOrder ? pageOrder.map((id) => def.pages.find((p) => p.id === id)) : def.pages).filter((p) => !skipPages.includes(p.id));
  const body = [...k.front()];
  for (const page of pages) {
    const rd = readers(page.id);
    const when = rd.length ? performed(...rd.map((t) => t.id)) : null;
    body.push(heading(page.name, 2, when));
    for (const table of page.tables ?? []) {
      const cols = table.columns.filter((c) => c.kind !== "text" || true).slice(0, 20).map((c) => `${c.id} | ${c.label}${c.unit ? ` | ${c.unit}` : ""}`);
      const rowCol = table.rowLabel ? [`#row | ${table.rowLabel}`] : [];
      const choiceOnly = table.columns.every((c) => ["choice", "text"].includes(c.kind) || c.id === "findings");
      body.push(pageData(page.id, table.id, [...rowCol, ...cols].slice(0, 20), [], when, choiceOnly ? { skipUnusedRows: false } : {}));
    }
    for (const section of [...new Set(rd.map((t) => t.section))]) body.push(results(section, when));
    body.push(pageBreak(when));
  }
  body.push(heading("Annual Performance Test Descriptions", 1));
  for (const t of def.tests) {
    body.push(heading(t.name, 3, performed(t.id)), text(`${t.criteria ?? ""}${t.reference ? ` (${t.reference})` : ""}`, "body", { size: 8.5 }));
  }
  body.push(...k.back());
  k.writeTemplate({ file: templateFile, name: title.replace(/ Physics Evaluation$/, ""), scope, body, description, changeNote });
}
