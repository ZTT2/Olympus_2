// The minimum half-value layer of 21 CFR 1020.30(m)(1), Table 1, as a suite formula. The table has three columns; interpolation
// between its rows is allowed by the regulation ("linear interpolation or extrapolation may be used"), and the formula does it.
// Checked against the Table 1 text of 21 CFR 1020.30(m)(1) (Cornell LII mirror of the eCFR; ecfr.gov refuses automated fetches).
//   dentalIntraoral : dental x-ray systems for intraoral image receptors, made after 1 December 1980 (1.5 mm Al to 70 kVp)
//   other           : all other systems made on or after 10 June 2006 (panoramic, cephalometric, CBCT, radiographic)
export const HVL_TABLES = {
  dentalIntraoral: [[70, 1.5], [71, 2.1], [80, 2.3], [90, 2.5], [100, 2.7], [110, 3.0], [120, 3.2], [130, 3.5], [140, 3.8], [150, 4.1]],
  other: [[30, 0.3], [40, 0.4], [50, 0.5], [51, 1.3], [60, 1.5], [70, 1.8], [71, 2.5], [80, 2.9], [90, 3.2], [100, 3.6], [110, 3.9], [120, 4.3], [130, 4.7], [140, 5.0], [150, 5.4]],
};

const num = (x) => String(Number(x.toFixed(6)));

/** The formula text of the minimum HVL (mm Al) for the kVp expression `kv` (e.g. "{kvp}"): flat below the first row and above the last, linear between rows. */
export const hvlMinimum = (kv, column) => {
  const rows = HVL_TABLES[column];
  if (!rows) throw new Error(`Unknown HVL column ${column}`);
  const parts = [`${num(rows[0][1])} "if" ${kv} < ${rows[0][0]}`];
  for (let i = 0; i < rows.length - 1; i++) {
    const [x0, y0] = rows[i], [x1, y1] = rows[i + 1];
    const slope = (y1 - y0) / (x1 - x0);
    parts.push(`${num(y0)} + (${kv} - ${x0}) times ${num(slope)} "if" ${kv} < ${x1}`);
  }
  parts.push(`${num(rows[rows.length - 1][1])} "otherwise"`);
  return `cases(${parts.join(", ")})`;
};

/** The same in plain words for a test's criteria text. */
export const HVL_TEXT = {
  dentalIntraoral: "1.5 mm Al up to 70 kVp, 2.1 at 71, 2.3 at 80, 2.5 at 90, 2.7 at 100, 3.0 at 110, 3.2 at 120 (interpolated between rows)",
  other: "1.5 mm Al at 60 kVp, 1.8 at 70, 2.9 at 80, 3.2 at 90, 3.6 at 100, 4.3 at 120 (interpolated between rows)",
};
