// The shot table of the X-Ray suites (page "technique", table "shots") and the formulas that read it by station. Shared by
// build-suites.mjs (the tests) and build-report.mjs (the charts), so the report plots exactly what the tests evaluate.
// One shot table for the four things the RaySafe X2 reads off the same exposure (kVp, time, exposure, HVL). The shots follow the
// practice's technique: 60 kV @ 40 mAs / 200 ms, four exposures at 80 kV @ 20 mAs / 100 ms, then 100 kV @ 10 mAs / 50 ms and
// 120 kV @ 5 mAs / 25 ms. The four stations (60, 80, 100, 120 kV) are shot 1, shots 2 to 5 (their mean), shot 6 and shot 7. HVL is read
// once per station, on its first shot (1, 2, 6, 7); the HVL of shots 3 to 5 may stay empty, so no formula reads them.
export const SH = "{data.technique.shots";
export const shot = (col, n) => `${SH}.${col}.${n}}`;
export const stationShots = [[1], [2, 3, 4, 5], [6], [7]];
export const firstShot = (col, i) => shot(col, stationShots[i][0]);
export const stationValue = (col, i) => stationShots[i].length === 1 ? shot(col, stationShots[i][0]) : `mean(${stationShots[i].map((n) => shot(col, n)).join(", ")})`;
export const repeats = (col) => stationShots[1].map((n) => shot(col, n));
export const ROWS = `${SH}.rows}`;
/**
 * A formula over the stations that were measured. A unit with a fixed kV (a handheld) is measured at 60 and 80 kV only, so shots 6
 * and 7 are not used rows: with the highest used shot below 6 only stations 60 and 80 count, with 6 also 100 kV, with 7 all four.
 * (cases() only evaluates the branch that applies.) A missing station inside that range is an error, as an empty reading is.
 */
export const overStations = (build) => `cases(${build([0, 1, 2, 3])} "if" ${ROWS} >= 7, ${build([0, 1, 2])} "if" ${ROWS} >= 6, ${build([0, 1])} "otherwise")`;
export const stationErr = (set, measured) => (i) => `(${stationValue(measured, i)} - ${firstShot(set, i)}) / ${firstShot(set, i)} times 100`;
/** The mR/mAs of station i (the page cell out1 to out4: shot 1, the mean of shots 2 to 5, shot 6, shot 7). */
export const stationOut = (i) => `{data.technique.out${i + 1}}`;
/** The four stations by kV, for the per-station page cells (kvpErr60, msErr60, hvlMargin60 …). */
export const stationKv = ["60", "80", "100", "120"];
/** A per-station page cell of the technique page: {data.technique.<prefix><kV>}. */
export const stationCell = (prefix, i) => `{data.technique.${prefix}${stationKv[i]}}`;
/**
 * The formula of a per-station page cell. Stations 100 and 120 kV count only when measured (the highest used shot is 6, or 7, as
 * overStations); a station that was not measured repeats the 80 kV station's value, which every worst case already includes, so the
 * tests read all four cells (max(abs(…)) or min(…)) and get exactly what overStations gave.
 */
export const stationCellFormula = (prefix, i, expr) =>
  i < 2 ? expr : `cases(${expr} "if" ${ROWS} >= ${i + 4}, ${stationCell(prefix, 1)} "otherwise")`;
// Least-squares line of the station mR/mAs against the indicated kVp, written out (the formula language has no list literal for linfit).
export const fitSlope = overStations((idx) => {
  const xs = idx.map((i) => firstShot("kvp", i)), ys = idx.map(stationOut), n = idx.length;
  const sx = xs.join(" + "), sy = ys.join(" + ");
  const sxy = xs.map((x, k) => `(${x}) times (${ys[k]})`).join(" + "), sxx = xs.map((x) => `(${x})^2`).join(" + ");
  return `(${n} times (${sxy}) - (${sx}) times (${sy})) / (${n} times (${sxx}) - (${sx})^2)`;
});
export const fitIntercept = overStations((idx) => {
  const xs = idx.map((i) => firstShot("kvp", i)), ys = idx.map(stationOut);
  return `((${ys.join(" + ")}) - {data.technique.fitSlope} times (${xs.join(" + ")})) / ${idx.length}`;
});
export const FIT = "{data.technique.fitSlope}", FIT0 = "{data.technique.fitIntercept}";
/** One formula per station (60, 80, 100, 120 kV), written as a chart series list "a ; b ; c ; d". */
export const perStation = (fn) => [0, 1, 2, 3].map(fn).join(" ; ");

