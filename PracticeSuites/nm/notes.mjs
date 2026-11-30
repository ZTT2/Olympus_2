// A Comments box per section, as the Excel sheets have: every page that a test reads gets a one-row table with a text column,
// and the report prints it under the first results table of a section that reads that page (hidden while empty).
import { readFileSync } from "node:fs";
import { join } from "node:path";

const PAGE_REF = /\{data\.([A-Za-z0-9_]+)\./g;
const pagesOf = (test) => [...new Set([...String(test.formula ?? "").matchAll(PAGE_REF)].map((m) => m[1]))];

/** Adds the one-row Comments table to every page (with tables) that a test of the suite reads. */
export const addComments = (pages, tests, { fixed, textCol }) => {
  const read = new Set(tests.flatMap(pagesOf));
  for (const p of pages) {
    if (!read.has(p.id) || !Array.isArray(p.tables) || p.tables.some((t) => t.id === "comments")) continue;
    p.tables.push({ id: "comments", label: "Comments", rowLabel: "", rows: fixed(["Comments"]), columns: [textCol("text", "Comments")] });
  }
};

/** Inserts a notes block after the first results table of each section, for the page that section reads. */
export const withNotes = (k, body, dir, suiteFile) => {
  const def = JSON.parse(readFileSync(join(dir, suiteFile), "utf8")).definition;
  const hasComments = new Set(def.pages.filter((p) => (p.tables ?? []).some((t) => t.id === "comments")).map((p) => p.id));
  const sectionPages = new Map();
  for (const t of def.tests) for (const p of pagesOf(t)) if (hasComments.has(p)) sectionPages.set(t.section, [...(sectionPages.get(t.section) ?? []), p]);
  const used = new Set();
  return body.flatMap((b) => {
    if (b?.type !== "summaryTable" || b.props?.filter !== "section") return [b];
    const page = (sectionPages.get(b.props.section) ?? []).find((p) => !used.has(p));
    if (!page) return [b];
    used.add(page);
    return [b, k.block("notes", { title: "Comments", source: "page", pageItem: `${page}.comments.text`, style: "practice", hideWhenEmpty: true }, b.when)];
  });
};
