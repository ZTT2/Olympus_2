// Builds xray-room.olympus-suite.json, the X-Ray (Room) test suite made from the radiographic survey spreadsheet.
// Run from the repository root:  node docs/examples/xray-room-suite/build-suite.mjs
// The guide next to this file (README.md) explains every part. Edit the data below, run the script again, and import
// the file on the Test Suites page (Suites tab > X-Ray (Room) > Versions > Import).
import { writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const round = (v, d = 3) => Math.round(v * 10 ** d) / 10 ** d;

// ---------------------------------------------------------------- helpers
const reading = (id, label, unit, extra = {}) => ({ id, label, ...(unit ? { unit } : {}), kind: 'reading', ...extra });
const calc = (id, label, unit, formula, decimals = 2) => ({ id, label, ...(unit ? { unit } : {}), kind: 'calculated', formula, decimals });
const choice = (id, label, items, defaults) => ({ id, label, kind: 'choice', items, ...(defaults ? { defaults } : {}) });
const text = (id, label) => ({ id, label, kind: 'text' });
const cell = (id, label, unit, demo) => ({ id, label, ...(unit ? { unit } : {}), kind: 'reading', ...(demo !== undefined ? { demo } : {}) });
const calcCell = (id, label, unit, formula, decimals = 2) => ({ id, label, ...(unit ? { unit } : {}), kind: 'calculated', formula, decimals });
const fixed = labels => ({ mode: 'fixed', labels });
// A table with one row: how a page holds a yes/no choice next to its readings (page cells take no choice and no default).
const oneRow = (id, label, columns) => ({ id, label, rowLabel: 'Item', rows: fixed(['Value']), columns });

// ---------------------------------------------------------------- reference data from the spreadsheet
const KV = [40, 50, 60, 70, 80, 90, 100, 110, 120, 130, 140];
const HVL_OLD = { 40: 0.4, 50: 0.5, 60: 1.3, 70: 1.5, 80: 2.3, 90: 2.5, 100: 2.7, 110: 3.0, 120: 3.2, 130: 3.5, 140: 3.8 };
const HVL_NEW = { 40: 0.4, 50: 0.5, 60: 1.5, 70: 1.8, 80: 2.9, 90: 3.2, 100: 3.6, 110: 3.9, 120: 4.3, 130: 4.7, 140: 5.0 };
const chartCases = m => 'cases(' + Object.entries(m).map(([k, v]) => `${v} "if" {kvNom} = ${k}`).join(', ') + ')';
// Demo output: about 0.045 mGy/mAs at 80 kVp at 100 cm, growing with kVp squared.
const demoOut = kv => 7e-6 * kv * kv;

// Adult chart: anatomy, SID (in), bucky, small kV, normal kV, large kV, thickness (cm), size factor small, size factor large.
const ADULT = [
  ['Chest PA/AP', 72, 'Wall', 110, 120, 120, 23, 0.8, 1.2], ['Chest Lat', 72, 'Wall', 110, 120, 120, 30, 0.85, 1.15],
  ['Ribs Upper', 40, 'Wall', 70, 75, 80, 23, 0.9, 1.1], ['Ribs Lower', 40, 'Wall', 70, 75, 80, 23, 0.93, 1.07],
  ['Abdomen KUB', 40, 'Table', 75, 80, 85, 23, 0.9, 1.1], ['Skull AP', 40, 'Wall', 80, 80, 80, 20, 0.9, 1.1],
  ['Skull Lat', 40, 'Wall', 80, 80, 80, 15, 0.9, 1.1], ['Facial Lateral', 40, 'Wall', 80, 80, 80, 15, 0.9, 1.1],
  ['C-Spine AP', 40, 'Wall', 80, 80, 80, 13, 0.9, 1.1], ['C-Spine Lat', 72, 'Wall', 80, 80, 80, 38, 0.9, 1.1],
  ['T-Spine AP', 40, 'Table', 80, 80, 80, 23, 0.9, 1.1], ['T-Spine Lat', 40, 'Table', 85, 85, 85, 30, 0.9, 1.1],
  ['L-Spine AP', 40, 'Table', 80, 80, 80, 20, 0.9, 1.1], ['L-Spine Lat', 40, 'Table', 85, 85, 85, 30, 0.9, 1.1],
  ['L-5/S-1 Spot', 40, 'Table', 90, 90, 90, 30, 0.9, 1.1], ['Finger', 40, 'Table Top', 50, 50, 50, 3, 0.9, 1.1],
  ['Hand PA/Obl', 40, 'Table Top', 50, 50, 55, 4, 0.9, 1.1], ['Hand Lat', 40, 'Table Top', 55, 55, 60, 4, 0.9, 1.1],
  ['Wrist PA/Obl', 40, 'Table Top', 50, 50, 55, 5, 0.9, 1.1], ['Wrist Lat', 40, 'Table Top', 55, 55, 60, 5, 0.9, 1.1],
  ['Forearm', 40, 'Table Top', 60, 60, 60, 7, 0.9, 1.1], ['Elbow', 40, 'Table Top', 60, 60, 60, 8, 0.85, 1.15],
  ['Humerus', 40, 'Table', 70, 70, 70, 8, 0.9, 1.1], ['Shoulder', 40, 'Table', 70, 70, 80, 14, 0.85, 1.05],
  ['Pelvis AP', 40, 'Table', 76, 80, 80, 20, 0.9, 1.1], ['Hip Lat', 40, 'Table', 80, 80, 80, 19, 0.9, 1.1],
  ['Femur AP/Lat', 40, 'Table', 75, 75, 75, 16, 0.9, 1.1], ['Knee AP/Lat', 40, 'Table Top', 70, 70, 70, 12, 0.85, 1.15],
  ['Tib-Fib AP/Lat', 40, 'Table Top', 70, 70, 70, 11, 0.9, 1.1], ['Ankle', 40, 'Table Top', 65, 65, 65, 9, 0.9, 1.1],
  ['Foot', 40, 'Table Top', 60, 55, 50, 7, 0.9, 1.1]];
const KIDS = [['Chest w/o grid', 40, 'Table Top'], ['Chest w/grid', 72, 'Wall'], ['Chest Lat', 40, 'Table Top'],
  ['Skull AP', 40, 'Table'], ['Skull Lat', 40, 'Table'], ['Abdomen KUB', 40, 'Table']];
const PEDS_THICK = [15, 15, 15, 17, 17, 15];
const INFANT_THICK = [14.45, 12.75, null, null, null, null];

// Reference data of a chart (thickness, size factors) as a calculated column that looks the value up by row position:
// read-only text instead of an editable box per row, which keeps a 31-row chart quick to open. A missing value (null)
// leaves that row's lookup without a branch, so the row shows an error until the value is added here.
const rowLookup = values => 'cases(' + values.map((v, i) => v === null ? null : `${v} "if" {row.n} = ${i + 1}`).filter(Boolean).join(', ') + ')';

// The ESE formula of the spreadsheet: 0.0087 × mAs × fit(kVp) × (40 / (SID − thickness/2.54 − IR distance))², in mGy.
const irDistance = '(cases({data.setup.geometry.ttird.1} "if" {bucky} = "Table", {data.setup.geometry.wbird.1} "if" {bucky} = "Wall", 0 "otherwise"))';
const fitAt = kv => `polyval({data.tube.kvSweep.kvNom}, {data.tube.kvSweep.out40}, {data.output.degree}, ${kv})`;
const ese = (kv, mas, thick) =>
  `0.0087 times ${mas} times ${fitAt(kv)} times (40 / ({sid} - ${thick} / 2.54 - ${irDistance}))^2 times {data.setup.geometry.eseFactor.1}`;

// ---------------------------------------------------------------- input pages
// The app calculates only the columns a test formula reads (PageEvaluator); a calculated column nobody reads would show
// blank. So the mR column goes only in the kVp sweep, where the output at 40 in reads it.
const exposureColumns = (kvNom, mas, msNom, withMr = false) => [
  reading('kvNom', 'Nominal kVp', 'kV', { defaults: kvNom }),
  reading('mas', 'Nominal mAs', 'mAs', { defaults: mas }),
  reading('msNom', 'Nominal time', 'ms', { defaults: msNom }),
  reading('kvMeas', 'Measured kVp', 'kV', { demo: kvNom.map((k, i) => round(k * (1 + (i % 3 - 1) * 0.012), 1)) }),
  reading('kerma', 'Air kerma', 'mGy', { demo: kvNom.map((k, i) => round(mas[i] * demoOut(k) * (1 + (i % 2 ? 0.01 : -0.01)), 4)) }),
  reading('msMeas', 'Measured time', 'ms', { demo: msNom.map((m, i) => round(m * (1 + (i % 2 ? 0.01 : -0.008)), 1)) }),
  ...(withMr ? [calc('mR', 'Exposure', 'mR', '{kerma} / 0.00877', 1)] : []),
  calc('kvErr', 'kVp error', '%', '({kvMeas} - {kvNom}) / {kvNom} times 100', 1),
  calc('kvAbs', 'kVp error (absolute)', '%', 'abs({kvErr})', 1),
];

const pages = [
  {
    id: 'setup', name: 'System setup',
    tables: [oneRow('geometry', 'Geometry', [
      reading('scd', 'Source to chamber distance', 'in', { demo: [39.5] }),
      reading('ttird', 'Table top to IR distance', 'in', { demo: [3] }),
      reading('wbird', 'Wall bucky to IR distance', 'in', { demo: [2.5] }),
      reading('eseFactor', 'ESE adjustment factor', '', { demo: [1] }),
      choice('focalSpot', 'Focal spot size', ['Small', 'Large'], ['Large']),
    ])],
  },
  {
    id: 'tube', name: 'Measurements conducted free in air',
    tables: [
      oneRow('backup', 'Backup timer test', [
        choice('hasAec', 'System has AEC?', ['Yes', 'No'], ['Yes']),
        reading('backupMa', 'mA', 'mA', { demo: [200] }),
        reading('cutoffMs', 'Cutoff time', 'ms', { demo: [2500] }),
        calc('backupMas', 'Backup timer mAs', 'mAs', '{backupMa} times {cutoffMs} / 1000', 0),
      ]),
      {
        id: 'kvSweep', label: 'kVp sweep', rowLabel: 'Step', rows: fixed(KV.map(k => `${k} kVp`)),
        columns: [
          ...exposureColumns(KV, KV.map(() => 20), [100, 100, 100, 100, 100, 100, 25, 50, 100, 250, 500], true),
          reading('hvl', 'Measured HVL', 'mm Al', { demo: KV.map(k => round(HVL_NEW[k] + 0.6, 2)) }),
          calc('hvlOld', 'HVL chart, before June 2006', 'mm Al', chartCases(HVL_OLD), 1),
          calc('hvlNew', 'HVL chart, after June 2006', 'mm Al', chartCases(HVL_NEW), 1),
          calc('hvlMin', 'Min HVL limit', 'mm Al', 'cases({hvlNew} "if" {unit.manufactureDate} >= {const.hvlChartDate}, {hvlOld} "otherwise")', 1),
          calc('hvlMargin', 'HVL margin', 'mm Al', '{hvl} - {hvlMin}', 2),
          calc('out40', 'Output at 40 in', 'mR/mAs', '{mR} / {mas} times ({data.setup.geometry.scd.1} / 40)^2', 3),
        ],
      },
      {
        id: 'masSteps', label: 'mAs steps at 80 kVp', rowLabel: 'Step', rows: fixed(['2.5 mAs', '10 mAs', '20 mAs', '32 mAs', '40 mAs', '80 mAs']),
        columns: [...exposureColumns([80, 80, 80, 80, 80, 80], [2.5, 10, 20, 32, 40, 80], [100, 100, 100, 100, 100, 100]),
          calc('outMas', 'Output', 'mGy/mAs', '{kerma} / {mas}', 4)],
      },
      {
        id: 'repeats', label: 'Repeat exposures (80 kVp, 20 mAs, 100 ms)', rowLabel: 'Exposure', rows: fixed(['1', '2', '3', '4', '5']),
        columns: exposureColumns([80, 80, 80, 80, 80], [20, 20, 20, 20, 20], [100, 100, 100, 100, 100]),
      },
    ],
  },
  {
    id: 'collimation', name: 'Collimation, lightfield and PBL',
    cells: [
      calcCell('fieldLux', 'Field luminance', 'lux', 'mean({data.collimation.lux.reading}) - {data.collimation.geometry.ambient.1}', 0),
      calcCell('uniformity', 'Field uniformity', '%',
        '(max({data.collimation.lux.reading}) - min({data.collimation.lux.reading})) / mean({data.collimation.lux.reading}) times 100', 1),
    ],
    tables: [
      oneRow('geometry', 'Geometry and light', [
        reading('sidNom', 'Nominal SID', 'in', { demo: [40] }), reading('sidMeas', 'Measured SID', 'in', { demo: [40.3] }),
        reading('spd', 'Source to plane distance (SPD)', 'in', { demo: [40.3] }), reading('ambient', 'Ambient light', 'lux', { demo: [12] }),
        reading('bb', 'BB distance (beam alignment tool)', 'cm', { demo: [0.2] }),
        reading('xrayIrOffset', 'X-ray to IR center offset', 'in', { demo: [0.3] }),
        choice('hasPbl', 'Unit has PBL?', ['Yes', 'No'], ['Yes']),
      ]),
      { id: 'lux', label: 'Luminance measurements', rowLabel: 'Quadrant', rows: fixed(['1', '2', '3', '4']),
        columns: [reading('reading', 'Luminance', 'lux', { demo: [210, 205, 198, 215] })] },
      { id: 'edges', label: 'Alignment testing', rowLabel: 'Edge', rows: fixed(['Anterior', 'Posterior', 'Anode', 'Cathode']),
        columns: [
          reading('indicated', 'Nominal indicated collimation', 'in', { demo: [5, 5, 6, 6] }),
          reading('light', 'Nominal lightfield size', 'in', { demo: [5, 5, 6, 6] }),
          reading('xray', 'Measured X-ray field size', 'in', { demo: [5.1, 4.95, 6.05, 5.9] }),
          calc('lightSid', 'Light field at SID', 'in', '{light} times {data.collimation.geometry.sidMeas.1} / {data.collimation.geometry.spd.1}', 2),
          calc('lightErr', 'Lightfield misalignment', 'in', 'abs({lightSid} - {xray})', 2),
          calc('collErr', 'X-ray field misalignment', 'in', 'abs({xray} - {indicated})', 2),
        ] },
      { id: 'pbl', label: 'Positive beam limitation', rowLabel: 'Dimension', rows: fixed(['Vertical', 'Horizontal']),
        columns: [
          reading('irSize', 'IR detector size', 'in', { demo: [17, 14] }),
          reading('xrayOnIr', 'X-ray field size on detector', 'in', { demo: [16.8, 13.9] }),
          calc('pblErr', 'Field size error', '% SID', 'abs({xrayOnIr} - {irSize}) / {data.collimation.geometry.sidMeas.1} times 100', 2),
        ] },
    ],
  },
  {
    id: 'aec', name: 'AEC cell testing',
    cells: [
      calcCell('tMean', 'Table: mean mAs (left, right, center)', 'mAs', 'avg({data.aec.table.mas.1}, {data.aec.table.mas.2}, {data.aec.table.mas.3})', 2),
      calcCell('wMean', 'Wall: mean mAs (left, right, center)', 'mAs', 'avg({data.aec.wall.mas.1}, {data.aec.wall.mas.2}, {data.aec.wall.mas.3})', 2),
    ],
    tables: [
      { id: 'settings', label: 'Technique', rowLabel: 'Bucky', rows: fixed(['Table', 'Wall']),
        columns: [
          reading('kvp', 'kVp', 'kV', { defaults: [80, 120] }), reading('ma', 'mA', 'mA', { defaults: [250, 320] }),
          reading('sid', 'SID', 'in', { defaults: [40, 72] }),
          choice('phantom', 'Phantom', ['Al. Block', 'Acrylic', 'Water'], ['Al. Block', 'Al. Block']),
        ] },
      ...['table', 'wall'].map(b => ({
        id: b, label: `${b === 'table' ? 'Table' : 'Wall'} bucky cells`, rowLabel: 'Cell', rows: fixed(['Left', 'Right', 'Center', 'All']),
        columns: [
          reading('mas', 'mAs', 'mAs', { demo: b === 'table' ? [12.1, 11.6, 12.4, 12.0] : [5.2, 5.4, 5.0, 5.3] }),
          calc('dev', 'Deviation', '%', `({mas} - {data.aec.${b === 'table' ? 'tMean' : 'wMean'}}) / {data.aec.${b === 'table' ? 'tMean' : 'wMean'}} times 100`, 1),
          calc('absDev', 'Deviation (absolute)', '%', 'abs({dev})', 1),
        ],
      })),
    ],
  },
  {
    id: 'lgm', name: 'LGM matching (CR only)', test: 'lgmMatching',
    cells: [cell('optTable', 'Optimal density step: table', '', 0), cell('optWall', 'Optimal density step: wall', '', 0)],
    tables: [{
      id: 'densities', label: 'Density steps', rowLabel: 'Density', rows: fixed(['-5', '-4', '-3', '-2', '-1', '0', '1', '2', '3', '4', '5']),
      columns: [
        reading('tMas', 'Table mAs', 'mAs'),
        choice('tDensity', 'Table density result', ['OK', 'Not OK']), choice('tEse', 'Table ESE result', ['OK', 'Not OK']),
        reading('wMas', 'Wall mAs', 'mAs'),
        choice('wDensity', 'Wall density result', ['OK', 'Not OK']), choice('wEse', 'Wall ESE result', ['OK', 'Not OK']),
      ],
    }],
  },
  {
    id: 'output', name: 'Tube output fitting curve',
    // The degree is a number the physicist enters (1 linear, 2 quadratic, 3 cubic, 4 quartic): a choice would need a
    // one-row table, and that table would need a reading column with nothing to read.
    cells: [cell('degree', 'Fit degree (1 linear, 2 quadratic, 3 cubic, 4 quartic)', '', 2)],
  },
  {
    id: 'eseAdult', name: 'Adult manual technique chart', test: 'eseAdult',
    tables: [{
      id: 'views', label: 'Adult views', rowLabel: 'Anatomy', rows: fixed(ADULT.map(r => r[0])),
      columns: [
        reading('sid', 'SID', 'in', { defaults: ADULT.map(r => r[1]) }),
        choice('bucky', 'Bucky', ['Table', 'Wall', 'Table Top'], ADULT.map(r => r[2])),
        calc('thick', 'Thickness', 'cm', rowLookup(ADULT.map(r => r[6])), 1),
        calc('sfS', 'Size factor small', '', rowLookup(ADULT.map(r => r[7])), 2),
        calc('sfL', 'Size factor large', '', rowLookup(ADULT.map(r => r[8])), 2),
        reading('kvS', 'Small kVp', 'kV', { defaults: ADULT.map(r => r[3]) }),
        reading('masS', 'Small mAs', 'mAs', { demo: ADULT.map(r => (r[2] === 'Table Top' ? 2 : 8)) }),
        reading('kv', 'Normal kVp', 'kV', { defaults: ADULT.map(r => r[4]) }),
        reading('mas', 'Normal mAs', 'mAs', { demo: ADULT.map(r => (r[2] === 'Table Top' ? 2.5 : 10)) }),
        reading('kvL', 'Large kVp', 'kV', { defaults: ADULT.map(r => r[5]) }),
        reading('masL', 'Large mAs', 'mAs', { demo: ADULT.map(r => (r[2] === 'Table Top' ? 3.2 : 12.5)) }),
        calc('eseS', 'ESE small', 'mGy', ese('{kvS}', '{masS}', '{thick} times {sfS}'), 3),
        calc('ese', 'ESE normal', 'mGy', ese('{kv}', '{mas}', '{thick}'), 3),
        calc('eseL', 'ESE large', 'mGy', ese('{kvL}', '{masL}', '{thick} times {sfL}'), 3),
      ],
    }],
  },
  ...[['esePeds', 'Pediatric (about 5 years) manual technique chart', PEDS_THICK], ['eseInfant', 'Infant manual technique chart', INFANT_THICK]]
    .map(([id, name, thick]) => ({
      id, name, test: id,
      tables: [{
        id: 'views', label: 'Views', rowLabel: 'Anatomy', rows: fixed(KIDS.map(r => r[0])),
        columns: [
          reading('sid', 'SID', 'in', { defaults: KIDS.map(r => r[1]) }),
          choice('bucky', 'Bucky', ['Table', 'Wall', 'Table Top'], KIDS.map(r => r[2])),
          calc('thick', 'Thickness', 'cm', rowLookup(thick), 2),
          reading('kv', 'kVp', 'kV', { demo: [70, 85, 75, 70, 70, 70] }),
          reading('mas', 'mAs', 'mAs', { demo: [1.6, 2, 2.5, 5, 4, 5] }),
          calc('ese', 'ESE', 'mGy', ese('{kv}', '{mas}', '{thick}'), 3),
        ],
      }],
    })),
  {
    id: 'meter', name: 'Survey meter constancy check',
    cells: [cell('expected', 'Expected measurement', 'mR/h', 1.2), cell('lower', 'Lower limit', 'mR/h', 1.0),
      cell('upper', 'Upper limit', 'mR/h', 1.4), cell('measured', 'Measured', 'mR/h', 1.18)],
  },
  {
    id: 'leakage', name: 'Leakage test', test: 'leakage',
    cells: [cell('bg', 'Background radiation', 'mR/h', 0.01), cell('kvp', 'kVp', 'kV', 150), cell('ma', 'mA', 'mA', 50),
      cell('time', 'Time', 's', 2), cell('maxCont', 'Max. continuous rated tube current', 'mA', 4)],
    tables: [{
      id: 'positions', label: 'Measurements at 1 m from the tube', rowLabel: 'Position',
      rows: fixed(['Front of tube', 'Left side of tube', 'Right side of tube', 'Behind tube', 'Above tube']),
      columns: [
        reading('measured', 'Measured exposure', 'mR', { demo: [0.08, 0.05, 0.06, 0.04, 0.07] }),
        calc('rate', 'Calculated exposure rate', 'mR/h',
          '({measured} - {data.leakage.bg} times {data.leakage.time} / 3600) / ({data.leakage.ma} times {data.leakage.time}) times {data.leakage.maxCont} times 3600', 2),
      ],
    }],
  },
  {
    id: 'scatter', name: 'Scatter test',
    tables: [
      oneRow('technique', 'Technique and workload', [
        reading('bg', 'Background radiation', 'mR', { demo: [0.001] }), reading('kvp', 'kVp', 'kV', { demo: [100] }),
        reading('ma', 'mA', 'mA', { demo: [200] }), reading('time', 'Time', 's', { demo: [1] }),
        reading('workload', 'Radiography workload', 'mAs/wk', { demo: [3000] }),
        reading('fluoroWorkload', 'Fluoroscopy workload', 'mA min/wk', { demo: [0] }),
        choice('fluoroUsed', 'Fluoroscopy used in this room?', ['Yes', 'No'], ['No']),
      ]),
      {
        // An open table: rows appear as the physicist fills them (up to 20, the spreadsheet's 10 locations × table and
        // wall), instead of 20 fixed rows of empty boxes.
        // An open table has numbered rows and no row label or column defaults.
        id: 'locations', label: 'Measurements and calculations',
        rows: { mode: 'open', start: 2, maxRows: 20 },
        columns: [
          text('where', 'Location'),
          choice('tube', 'Tube orientation', ['Table', 'Wall']),
          reading('radInt', 'Radiography integrated exposure', 'mR', { demo: [0.012, 0.006] }),
          reading('fluoroInt', 'Fluoroscopy integrated exposure', 'mR'),
          reading('occ', 'Occupancy factor', '', { demo: [1, 1] }),
          calc('radWk', 'Radiography', 'mR/wk', '({radInt} - {data.scatter.technique.bg.1}) times {data.scatter.technique.workload.1} / ({data.scatter.technique.ma.1} times {data.scatter.technique.time.1}) times {occ}', 2),
          calc('fluoroWk', 'Fluoroscopy', 'mR/wk', '({fluoroInt} - {data.scatter.technique.bg.1}) times {data.scatter.technique.fluoroWorkload.1} times 60 / ({data.scatter.technique.ma.1} times {data.scatter.technique.time.1}) times {occ}', 2),
          text('notes', 'Notes'),
        ],
      },
    ],
  },
  {
    id: 'qap', name: 'QAP testing',
    tables: [
      { id: 'uniformity', label: 'Uniformity: mean pixel value per ROI', rowLabel: 'Bucky', rows: fixed(['Table bucky', 'Wall bucky']),
        statColumns: ['c', 'ul', 'ur', 'll', 'lr'],
        columns: [
          reading('c', 'Center', '', { demo: [2010, 1995] }), reading('ul', 'Upper left', '', { demo: [1950, 1960] }),
          reading('ur', 'Upper right', '', { demo: [1940, 1975] }), reading('ll', 'Lower left', '', { demo: [1985, 1940] }),
          reading('lr', 'Lower right', '', { demo: [1990, 1955] }),
          calc('uni', 'Non-uniformity', '%', '({row.max} - {row.min}) / {row.mean} times 100', 1),
        ] },
      ...['table', 'wall'].map(b => ({
        id: `${b}Lin`, label: `${b === 'table' ? 'Table' : 'Wall'} bucky: pixel value linearity`, rowLabel: 'Exposure', rows: fixed(['1', '2', '3']),
        columns: [reading('kerma', 'Detector air kerma', 'µGy', { demo: [1, 2.5, 5] }), reading('ei', 'Exposure index', '', { demo: [102, 251, 497] })],
      })),
      { id: 'image', label: 'Image quality phantom', rowLabel: 'Bucky', rows: fixed(['Table bucky', 'Wall bucky']),
        columns: [reading('hc', 'High contrast resolution', 'lp/mm', { demo: [3.1, 3.1] }),
          reading('lc', 'Low contrast objects seen', '', { demo: [5, 5] }), reading('cnr', 'CNR', '', { demo: [4.2, 4.0] })] },
    ],
  },
];

// ---------------------------------------------------------------- tests
const check = 'Check: this value comes from the conversion, not from the spreadsheet. Confirm it before you publish.';
const t = (o) => ({ inputs: [], decimals: 2, ...o });
// Every test needs at least one walkthrough step (S411); a test with no own steps gets the general one.
const wt = (purpose, steps = [], notes = []) =>
  ({ walkthrough: { purpose, steps: steps.length ? steps : ['Enter the readings on the input page of this test, then check the result.'], notes } });
const items = list => list.map(([id, label]) => ({ id, label }));

const tube = 'X-Ray Tube Tests', coll = 'Collimation, Lightfield and PBL', aecS = 'Automatic Exposure Control',
  outS = 'Radiation Output and Tube Health', eseS = 'Estimated Skin Exposure', shield = 'Shielding',
  safety = 'Safety Regulation Compliance', qapS = 'QAP Testing';

const o = i => `{data.tube.masSteps.outMas.${i}}`;
const stepPairs = [1, 2, 3, 4, 5].map(i => `abs(${o(i)} - ${o(i + 1)}) / (${o(i)} + ${o(i + 1)})`).join(', ');
const healthTerms = KV.map((k, i) => `abs({data.tube.kvSweep.out40.${i + 1}} - {fleet.output${k}.mean}) / {fleet.output${k}.mean}`).join(', ');

const tests = [
  // X-ray tube tests
  t({ id: 'backupTimer', name: 'Backup timer', section: tube, formula: '{data.tube.backup.backupMas.1}', resultUnit: 'mAs', decimals: 0,
    limits: { max: '600' }, applies: '{data.tube.backup.hasAec.1} = "Yes"', reference: '21 CFR 1020.31(a)(3)(ii)', criteria: 'At most 600 mAs',
    ...wt('Check that the AEC backup timer ends the exposure.', ['Block the AEC cells with lead.', 'Make an AEC exposure.', 'Enter the backup timer mA and the cutoff time.']) }),
  t({ id: 'beamQuality', name: 'Beam quality (HVL)', section: tube, formula: 'min({data.tube.kvSweep.hvlMargin})', resultUnit: 'mm Al',
    limits: { min: '0' }, previousIds: ['hvl'], reference: '21 CFR 1020.30(m), Table 1', criteria: 'Every measured HVL at or above the chart minimum',
    ...wt('Check that the half-value layer is at least the 21 CFR 1020.30 minimum at each kVp.', ['Enter the measured HVL for each kVp sweep step.'],
      ['The result is the smallest margin above the chart minimum. Below 0 means at least one kVp fails.',
        'The chart column follows the unit manufacture date (Edit Unit > Manufacture Date). Without a date the test is Incomplete.']) }),
  t({ id: 'globalOutputLinearity', name: 'Global output linearity', section: tube, decimals: 3, previousIds: ['linearity'],
    formula: '(max({data.tube.masSteps.outMas}) - min({data.tube.masSteps.outMas})) / (max({data.tube.masSteps.outMas}) + min({data.tube.masSteps.outMas}))',
    limits: { max: '0.1' }, reference: '21 CFR 1020.31(c)', criteria: 'At most 0.10', ...wt('Output per mAs over all mAs steps at 80 kVp.', [], [check]) }),
  t({ id: 'kvpAccuracy', name: 'kVp accuracy', section: tube, decimals: 1, resultUnit: '%',
    formula: 'max({data.tube.kvSweep.kvAbs}, {data.tube.masSteps.kvAbs}, {data.tube.repeats.kvAbs})', limits: { max: '5' },
    reference: 'AAPM Report 74', criteria: 'Worst kVp error at most 5 %', ...wt('Worst absolute kVp error over all exposures.') }),
  t({ id: 'kvpReproducibility', name: 'kVp reproducibility', section: tube, decimals: 3, formula: 'cov({data.tube.repeats.kvMeas})',
    limits: { max: '0.02' }, criteria: 'Coefficient of variation at most 0.02', ...wt('Coefficient of variation of the measured kVp over the repeat exposures.', [], [check]) }),
  t({ id: 'outputReproducibility', name: 'Output reproducibility', section: tube, decimals: 3, formula: 'cov({data.tube.repeats.kerma})',
    limits: { max: '0.05' }, previousIds: ['reproducibility'], reference: '21 CFR 1020.31(b)(1)', criteria: 'Coefficient of variation at most 0.05',
    ...wt('Coefficient of variation of the air kerma over the repeat exposures.', ['Make 5 exposures at 80 kVp, 20 mAs, 100 ms.', 'Enter each one in the repeat exposures table.']) }),
  t({ id: 'stepOutputLinearity', name: 'Step output linearity', section: tube, decimals: 3, formula: `max(${stepPairs})`,
    limits: { max: '0.1' }, reference: '21 CFR 1020.31(c)', criteria: 'Each adjacent pair at most 0.10',
    ...wt('Worst adjacent pair of mAs steps.', [], ['The spreadsheet showed a limit of 100 %. The regulation value is 0.10.', check]) }),
  t({ id: 'timerReproducibility', name: 'Timer reproducibility', section: tube, decimals: 1, resultUnit: '%',
    formula: 'cov({data.tube.repeats.msMeas}) times 100', limits: { max: '5' }, criteria: 'At most 5 %',
    ...wt('Coefficient of variation of the measured time over the repeat exposures.') }),

  // Collimation, lightfield and PBL
  t({ id: 'centralBeam', name: 'Central beam alignment', section: coll, decimals: 1, resultUnit: 'deg',
    formula: '{data.collimation.geometry.bb.1} / 15.24 times 180 / {const.pi}', limits: { max: '2' }, criteria: 'At most 2 degrees',
    ...wt('Tilt of the central ray, from the BB offset of the beam alignment tool.', [],
      ['Small-angle form: the formula engine has no arctan. The error is below 0.1 degree up to 5 degrees. 15.24 cm is the height of the tool.', check]) }),
  t({ id: 'collimationError', name: 'Collimation error', section: coll, resultUnit: 'in', previousIds: ['collimation'],
    formula: 'max({data.collimation.edges.collErr.1} + {data.collimation.edges.collErr.2}, {data.collimation.edges.collErr.3} + {data.collimation.edges.collErr.4})',
    limits: { max: '0.02 times {data.collimation.geometry.sidMeas.1}' }, reference: '21 CFR 1020.31(e)(2)', criteria: 'Each axis at most 2 % of SID', ...wt('Indicated field size against the X-ray field, per axis.', [], [check]) }),
  t({ id: 'fieldToDetector', name: 'Field to detector alignment', section: coll, resultUnit: 'in', formula: '{data.collimation.geometry.xrayIrOffset.1}',
    limits: { max: '0.02 times {data.collimation.geometry.sidMeas.1}' }, reference: '21 CFR 1020.31(e)(2)', criteria: 'At most 2 % of SID', ...wt('Offset of the X-ray field center from the detector center.', [], [check]) }),
  t({ id: 'lightfieldAlignment', name: 'Lightfield alignment', section: coll, resultUnit: 'in',
    formula: 'max({data.collimation.edges.lightErr.1} + {data.collimation.edges.lightErr.2}, {data.collimation.edges.lightErr.3} + {data.collimation.edges.lightErr.4})',
    limits: { max: '0.02 times {data.collimation.geometry.sidMeas.1}' }, reference: '21 CFR 1020.31(d)(1)', criteria: 'Each axis at most 2 % of SID', ...wt('Light field against the X-ray field, per axis.', [], [check]) }),
  t({ id: 'lightfieldOutput', name: 'Lightfield output', section: coll, decimals: 0, resultUnit: 'lux', formula: '{data.collimation.fieldLux}',
    limits: { min: '160' }, reference: '21 CFR 1020.31(d)(2)', criteria: 'At least 160 lux', ...wt('Mean field luminance minus the ambient light.') }),
  t({ id: 'lightfieldUniformity', name: 'Lightfield uniformity', section: coll, decimals: 1, resultUnit: '%', formula: '{data.collimation.uniformity}',
    limits: { max: '25' }, criteria: 'At most 25 %', ...wt('Spread of the four quadrant readings.', [], [check]) }),
  t({ id: 'pblAxial', name: 'Positive beam limitation error: axial', section: coll, decimals: 1, resultUnit: '% SID',
    formula: 'max({data.collimation.pbl.pblErr})', limits: { max: '3' }, applies: '{data.collimation.geometry.hasPbl.1} = "Yes"',
    reference: '21 CFR 1020.31(g)(2)', criteria: 'Each axis at most 3 % of SID', ...wt('X-ray field size against the detector size, per axis.') }),
  t({ id: 'pblCombined', name: 'Positive beam limitation error: combined', section: coll, decimals: 1, resultUnit: '% SID',
    formula: '{data.collimation.pbl.pblErr.1} + {data.collimation.pbl.pblErr.2}', limits: { max: '4' }, applies: '{data.collimation.geometry.hasPbl.1} = "Yes"',
    reference: '21 CFR 1020.31(g)(2)', criteria: 'Sum at most 4 % of SID', ...wt('Sum of the two axis errors.') }),
  t({ id: 'sidAccuracy', name: 'SID accuracy', section: coll, decimals: 1, resultUnit: '%',
    formula: 'abs({data.collimation.geometry.sidMeas.1} - {data.collimation.geometry.sidNom.1}) / {data.collimation.geometry.sidNom.1} times 100', limits: { max: '2' },
    reference: '21 CFR 1020.31(e)(1)', criteria: 'At most 2 %', ...wt('Measured SID against the indicated SID.', [], [check]) }),

  // AEC
  t({ id: 'aecTable', name: 'AEC cells: table', section: aecS, decimals: 1, resultUnit: '%', formula: 'max({data.aec.table.absDev})',
    limits: { max: '20' }, when: '{unit.aecChambers} > 0', criteria: 'Manufacturer tolerance (make layers)',
    ...wt('Each AEC cell against the mean of left, right and center.', [], ['Base limit 20 % (Other/Unknown and AGFA). Make layers: Siemens 6 %, GE 10 %, Philips 10 %.']) }),
  t({ id: 'aecWall', name: 'AEC cells: wall', section: aecS, decimals: 1, resultUnit: '%', formula: 'max({data.aec.wall.absDev})',
    limits: { max: '20' }, when: '{unit.aecChambers} > 0', criteria: 'Manufacturer tolerance (make layers)', ...wt('Each AEC cell against the mean of left, right and center.') }),
  t({ id: 'lgmMatching', name: 'LGM matching (CR only)', section: aecS, kind: 'informational', decimals: 0, resultUnit: 'density step',
    formula: '{data.lgm.optTable}', when: '{unit.detectorType} = "CR"',
    ...wt('Record the optimal density step for the table; the wall step shows on the page.', [], ['How the predicted ESE column of the spreadsheet is worked out is still open.']) }),

  // Radiation output and tube health
  ...KV.map((k, i) => t({ id: `output${k}`, name: `Output at ${k} kVp`, section: outS, kind: 'informational', decimals: 3, resultUnit: 'mR/mAs at 40 in',
    formula: `{data.tube.kvSweep.out40.${i + 1}}`, ...wt('One test per kVp, so the fleet value can average it over all units of this make and model.') })),
  t({ id: 'outputFit', name: 'Tube output fitting curve', section: outS, kind: 'informational', decimals: 4, resultUnit: 'r²',
    formula: 'polyrsq({data.tube.kvSweep.kvNom}, {data.tube.kvSweep.out40}, {data.output.degree})',
    ...wt('How well the polynomial fits the output at 40 in against kVp. The ESE charts use the same fit.', ['Enter the fit degree on the page: 2 (quadratic) is the spreadsheet default.']) }),
  t({ id: 'tubeHealth', name: 'Estimated tube health', section: outS, kind: 'informational', decimals: 1, resultUnit: '% from fleet mean',
    formula: `max(${healthTerms}) times 100`,
    ...wt('Worst deviation of this tube output from the mean of the other units of the same make and model.', [],
      ['Incomplete until another unit of the same make and model has a Complete test session with output results.']) }),

  // Estimated skin exposure
  ...[['eseAdult', 'Adult technique chart'], ['esePeds', 'Pediatric technique chart'], ['eseInfant', 'Infant technique chart']].map(([id, name]) =>
    t({ id, name, section: eseS, kind: 'informational', decimals: 3, resultUnit: 'mGy (highest ESE)',
      formula: id === 'eseAdult' ? 'max({data.eseAdult.views.eseS}, {data.eseAdult.views.ese}, {data.eseAdult.views.eseL})' : `max({data.${id}.views.ese})`,
      ...wt('Record the ESE of each view of the clinic technique chart.',
        [id === 'eseAdult' ? 'Enter the small, normal and large mAs the clinic uses for each view.' : 'Enter the kVp and mAs the clinic uses for each view.'],
        ['The result is the highest ESE of the chart. Reading the ESE columns is also what makes the app calculate them.',
          'Pass/fail needs a lower and upper ESE limit per view; the spreadsheet has none yet, so the columns are left out.']) })),

  // Shielding
  t({ id: 'meterConstancy', name: 'Survey meter constancy', section: shield, resultUnit: 'mR/h', formula: '{data.meter.measured}',
    limits: { min: '{data.meter.lower}', max: '{data.meter.upper}' }, criteria: 'Inside the check source range',
    ...wt('Check the survey meter with its check source before the leakage and scatter tests.', [], ['Meter make, model, serial and calibration date go on the Test Equipment tab.']) }),
  t({ id: 'leakage', name: 'Shielding: leakage radiation', section: shield, decimals: 1, resultUnit: 'mR/h', formula: 'max({data.leakage.positions.rate})',
    limits: { max: '100' }, reference: '21 CFR 1020.30(k)', criteria: 'At most 100 mR/h at 1 m', ...wt('Tube housing leakage at 1 m, scaled to the maximum continuous rated current.') }),
  t({ id: 'scatterRad', name: 'Shielding: scattered radiation, radiography', section: shield, decimals: 1, resultUnit: 'mR/wk',
    formula: 'max({data.scatter.locations.radWk})', limits: { max: '100' }, criteria: 'At most 100 mR/wk',
    ...wt('Weekly exposure at each location, scaled by workload and occupancy.', [], [check]) }),
  t({ id: 'scatterFluoro', name: 'Shielding: scattered radiation, fluoroscopy', section: shield, decimals: 1, resultUnit: 'mR/wk',
    formula: 'max({data.scatter.locations.fluoroWk})', limits: { max: '100' }, applies: '{data.scatter.technique.fluoroUsed.1} = "Yes"', criteria: 'At most 100 mR/wk',
    ...wt('Weekly fluoroscopy exposure at each location.', [], ['The fluoroscopy workload unit (mA min per week) is still open.', check]) }),

  // Safety checklists
  { id: 'mechanical', name: 'Mechanical components', section: safety, kind: 'checklist', inputs: items([
    ['standLocks', 'Tube stand locks hold in all positions'], ['collimatorDetents', 'Collimator rotation detents work'],
    ['tableLocks', 'Table top locks and float work'], ['buckyTray', 'Bucky tray latches and moves freely'], ['wallBucky', 'Wall bucky locks hold'],
    ['indicators', 'SID and angulation indicators readable'], ['autoDrive', 'Auto-drive (tube tracking) works'], ['fieldCoversDetector', 'X-ray field covers the detector']]),
    ...wt('Mechanical safety of the room.', ['Check each item and mark it Pass, Fail or N/A.'], [check]) },
  { id: 'electrical', name: 'Electrical components', section: safety, kind: 'checklist', previousIds: ['safety'], inputs: items([
    ['deadMan', 'Exposure switch is dead-man type'], ['exposureIndicator', 'Exposure indicator light and sound work'],
    ['displays', 'kVp, mA and time displays work'], ['cables', 'High-voltage cables and grounds in good condition'],
    ['emergencyOff', 'Emergency off works'], ['interlocks', 'Door interlocks work (if fitted)']]),
    ...wt('Electrical safety of the room.', ['Check each item and mark it Pass, Fail or N/A.'], [check]) },
  { id: 'postings', name: 'Postings and warning signs', section: safety, kind: 'checklist', inputs: items([
    ['areaSign', 'Radiation area sign at the room entrance'], ['pregnancyNotice', 'Pregnancy notice posted'],
    ['techniqueChart', 'Technique chart posted at the console'], ['safetyRules', 'Operator safety rules posted'], ['safetyContact', 'Radiation safety contact posted']]),
    ...wt('Required postings.', ['Check each item and mark it Pass, Fail or N/A.'], [check]) },

  // QAP
  ...[['Table', 1, 'table'], ['Wall', 2, 'wall']].flatMap(([B, n, b]) => [
    t({ id: `uniformity${B}`, name: `${B} bucky: uniformity`, section: qapS, decimals: 1, resultUnit: '%', formula: `{data.qap.uniformity.uni.${n}}`,
      limits: { max: '10' }, criteria: 'At most 10 %', ...wt('Spread of the mean pixel value over five ROIs of a flat-field image.', [], [check]) }),
    t({ id: `pixelLinearity${B}`, name: `${B} bucky: pixel value linearity`, section: qapS, decimals: 3, resultUnit: 'r²',
      formula: `linfit({data.qap.${b}Lin.kerma}, {data.qap.${b}Lin.ei})_3`, limits: { min: '0.95' }, criteria: 'r² at least 0.95',
      ...wt('Exposure index against detector air kerma at three exposures.', [], [check]) }),
    t({ id: `highContrast${B}`, name: `${B} bucky: high contrast resolution`, section: qapS, decimals: 1, resultUnit: 'lp/mm',
      formula: `{data.qap.image.hc.${n}}`, limits: { min: '0.8 times 1000 / (2 times {unit.pixelPitch})' }, criteria: 'At least 80 % of the Nyquist frequency',
      ...wt('Line pairs resolved on the image quality phantom.', [], ['Needs the pixel pitch on the reference model.', check]) }),
    t({ id: `lowContrast${B}`, name: `${B} bucky: low contrast resolution`, section: qapS, decimals: 0, resultUnit: 'objects',
      formula: `{data.qap.image.lc.${n}}`, limits: { min: '{const.lowContrastMin}' }, criteria: 'At least the phantom baseline', ...wt('Low contrast objects seen.', [], [check]) }),
    t({ id: `cnr${B}`, name: `${B} bucky: contrast to noise ratio`, section: qapS, formula: `{data.qap.image.cnr.${n}}`,
      limits: { min: '{const.cnrMin}' }, criteria: 'At least the phantom baseline', ...wt('Contrast to noise ratio of the phantom insert.', [], [check]) }),
  ]),
];

// ---------------------------------------------------------------- suite file
const aecLayer = (make, max) => ({
  make, model: null, note: `${make} AEC tolerance ${max} %`,
  ops: ['aecTable', 'aecWall'].map(id => ({ op: 'patch', id, set: { limits: { max: String(max) } } })),
});

const file = {
  format: 'olympus-test-suite',
  schemaVersion: 4,
  app: 'docs/examples/xray-room-suite/build-suite.mjs',
  suite: { modality: 'X-Ray (Room)', name: 'X-Ray (Room)', description: 'Radiographic room survey, converted from the survey spreadsheet.' },
  version: { changeNote: 'Converted from the radiographic survey spreadsheet. Replaces the sample tests.' },
  definition: {
    equipment: ['Multi-function meter (kVp, air kerma, time, HVL)', 'Light meter', 'Beam alignment tool and collimator test plate',
      'Survey meter with check source', 'Image quality phantom'],
    generalNotes: ['Results are Pass/Fail against national limits. Local AFMPWG standards go in each test walkthrough.',
      'Tests with a "Check:" note use a value from the conversion. Confirm them before you publish.'],
    constants: [
      { id: 'hvlChartDate', value: 20060610, label: '21 CFR 1020.30 HVL chart change date (yyyymmdd)' },
      { id: 'lowContrastMin', value: 3, unit: 'objects', label: 'Low contrast baseline (placeholder)' },
      { id: 'cnrMin', value: 1, label: 'CNR baseline (placeholder)' },
    ],
    pages,
    tests,
    overrides: [aecLayer('Siemens', 6), aecLayer('GE', 10), aecLayer('Philips', 10)],
  },
};

const out = join(here, 'xray-room.olympus-suite.json');
writeFileSync(out, JSON.stringify(file, null, 2).replace(/\n/g, '\r\n') + '\r\n');
console.log(`Wrote ${out}: ${tests.length} tests, ${pages.length} input pages.`);
