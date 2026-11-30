// Hologic dose conversion factor tables (dcf-hologic.json: conv = W/Rh, ag = W/Ag, tomo = W/Al, cedm = W/Cu) as calculated page
// cells, shared by the Mammography (Room) and Stereotactic suites. One cell per kVp column (linear in HVL between the table's rows) and
// cells that interpolate between the two neighbouring kVp columns, so the result is the true bilinear value that Hologic's VBA
// BILINTERP was meant to give (the Excel's own function brackets the kVp in the wrong range). Outside the table the result divides
// by zero, so the test is Incomplete (the Excel prints "kVp not within table extents").
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { calc } from "../common/suite-kit.mjs";

export const dcfTables = JSON.parse(readFileSync(join(dirname(fileURLToPath(import.meta.url)), "dcf-hologic.json"), "utf8"));
const num = (x) => String(Number(Number(x).toPrecision(12)));

const hvlColumn = (t, j, h) => {
  const H = t.hvl, V = t.v.map((r) => r[j]);
  const branches = [];
  for (let i = 0; i < H.length - 1; i++) {
    const slope = (V[i + 1] - V[i]) / (H[i + 1] - H[i]);
    const expr = `${num(V[i])} + ${num(slope)} times (${h} - ${num(H[i])})`;
    branches.push(i < H.length - 2 ? `${expr} "if" ${h} <= ${num(H[i + 1])}` : `${expr} "otherwise"`);
  }
  return `cases(cases(${branches.join(", ")}) "if" ${h} >= ${num(H[0])} and ${h} <= ${num(H.at(-1))}, 1 / 0 "otherwise")`;
};

/** Calculated cells for one table. page: the page id the cells live on; prefix: cell id prefix (several tables on one page);
 *  kvp and h: formula references to the kVp and HVL readings. The cell `${prefix}dcf` is the factor. */
export const dcfCells = (page, prefix, t, kvp, h) => {
  // Long references would push the per-column formulas past the 2000-character limit, so they are copied into short cells first.
  const cells = [];
  if (h.length > 24) { cells.push(calc(`${prefix}hv`, "HVL used", h, null, 3), calc(`${prefix}kv`, "kVp used", kvp, null, 3)); h = `{data.${page}.${prefix}hv}`; kvp = `{data.${page}.${prefix}kv}`; }
  cells.push(...t.kvp.map((k, j) => calc(`${prefix}c${k}`, `DCF at ${k} kVp`, hvlColumn(t, j, h), null, 1)));
  // The kVp interpolation is split into segments of ten intervals so every formula stays under the 2000-character limit.
  const K = t.kvp, segments = [];
  for (let from0 = 0; from0 < K.length - 1; from0 += 10) {
    const to = Math.min(from0 + 10, K.length - 1), branches = [];
    for (let i = from0; i < to; i++) {
      const g = K[i + 1] - K[i] === 1 ? `(${kvp} - ${K[i]})` : `(${kvp} - ${K[i]}) / ${K[i + 1] - K[i]}`;
      const expr = `{data.${page}.${prefix}c${K[i]}} + ${g} times ({data.${page}.${prefix}c${K[i + 1]}} - {data.${page}.${prefix}c${K[i]}})`;
      branches.push(i < to - 1 ? `${expr} "if" ${kvp} < ${K[i + 1]}` : `${expr} "otherwise"`);
    }
    segments.push({ id: `${prefix}s${segments.length + 1}`, lo: K[from0], hi: K[to], formula: `cases(${branches.join(", ")})` });
  }
  for (const g of segments) cells.push(calc(g.id, `DCF for ${g.lo} to ${g.hi} kVp`, g.formula, null, 2));
  const pick = segments.map((g, i) => (i < segments.length - 1 ? `{data.${page}.${g.id}} "if" ${kvp} < ${g.hi}` : `{data.${page}.${g.id}} "otherwise"`)).join(", ");
  cells.push(calc(`${prefix}dcf`, "Dose conversion factor", `cases(cases(${pick}) "if" ${kvp} >= ${K[0]} and ${kvp} <= ${K.at(-1)}, 1 / 0 "otherwise")`, null, 2));
  return cells;
};
