# Practice suites

Test suites and test report templates built from the practice's own Excel report templates
(`Olympus2_DataResources/ReportTemplates/Report Templates`). One folder per modality group; each holds
the scripts that write the files, the files themselves and the pictures the templates embed.

| Folder | Excel template | Suites | Report templates |
|---|---|---|---|
| `xray/` | Radiographic V21 Aug 2026 | X-Ray (Room) — 20 tests; X-Ray (Portable) — 16 tests | Radiographic; Radiographic (Portable) |
| `fluoro/` | Fluoroscopic V11, O-Arm V3 and Mini C-Arm V6 (Aug 2026) | Fluoroscopy (Room) — 11 tests; (C-Arm) — 26 tests, with a Medtronic O-arm layer and the O-arm radiographic mode; (Cath Lab) — 11 tests; (Mini C-Arm) — 10 tests | Fluoroscopic; (C-Arm); (Cath Lab); (Mini C-Arm) |
| `mri/` | MRI Siemens V4, GE V3, Siemens 0.55T V1 (Jun 2026) | MRI — 26 tests, 18 input pages (with MR Simulation geometric distortion), make and model layers (Siemens; Siemens Free.Max and Free.Star) | MRI |
| `us/` | Ultrasound V5 Aug 2026 | Ultrasound — 10 tests (per-transducer tests as a 12-row table) | Ultrasound |
| `mammo/` | Hologic Mammo V21 Jan 2026 (base); Siemens Mammo V2 Jan 2024 and GE Pristina 5845677-8EN Rev 5 V8 / 5762778-8EN Rev 6 V3 / SenoClaire V1 (override layers) | Mammography (Room) — 41 tests (Hologic base), Siemens and GE layers on top | Mammography (Hologic), Mammography (Siemens), Mammography (GE) |
| `monitors/` | Monitors ACR V1 (Jun 2024), Barco V9 (Feb 2026), Barco Oversight V6 (May 2025), DBI V4 (Jan 2026), Eizo V1 (Jun 2025), JVC V1 (Jan 2024) | Mammography (Monitor) — 17 tests (+6 added by vendor layers), 5 input pages, layers for Barco, Hologic, Double Black Imaging, Eizo, JVC and the Barco 12 MP models | Mammography Monitor Physics Evaluation; Mammography Monitor Physics Oversight |
| `nm/` | Gamma Camera Siemens/Philips V6, GE V3, CardioMD/c.cam V2, Digirad CZT V2, GE Cardiac CZT V2, GE MBI V1, D-SPECT V1; PET V2 (Apr 2025) | Gamma Camera — 37 tests, 19 input pages, make and model layers (Siemens; Philips; GE; CardioMD; c.cam; Digirad; cardiac CZT models; MBI; Spectrum Dynamics D-SPECT); PET — 13 tests, 12 pages | Gamma Camera; PET |
| `ct/` | CT Template Siemens V3 May 2026, GE V3 May 2026, Canon V1 Aug 2026, Philips V1 Jun 2026, Fuji V1 Jun 2026 | CT (ACR) — 26 tests, 7 input pages, override layers for GE, Canon, Philips, Fujifilm | CT Physics Evaluation (one template for every make) |
| `dexa/` | DEXA GE V5 Jul 2026, DEXA Hologic V6 Feb 2026 | Bone Densitometry (DEXA) — 2 generic tests (results, scatter) in the base; GE layer 5 tests (+ a Lunar iDXA layer), Hologic layer 6 tests | DEXA (GE); DEXA (Hologic) |
| `cabinet/` | Radiographic Cabinet V6 Jan 2026 (Faxitron BioVision, the base), Cabinet Brevera V1 Jan 2026 (layer), Baggage Scanner V1 Aug 2026 (selected by the Cabinet use field) | X-Ray (Cabinet) — 9 tests, 7 input pages, a Hologic Brevera layer | Cabinet X-Ray (one template for every cabinet) |
| `dental/` | Dental Dexcowin V2 (Jun 2026), KaVo V1 and MidmarkProgeny V1 (Aug 2026); the Alaska panoramic form (`Panorex-24.pdf`); the Carestream CS 8100 3D and iCAT FLX completed workbooks | Dental (Intraoral) — 8 tests, 2 input pages, make layers for Dexcowin and Progeny / Midmark; Dental (Panoramic) — 2 tests, 2 pages (Alaska checklist and exposure values); Dental (CBCT) — 20 tests, 8 pages, Carestream and iCAT tests gated by make | Dental (Intraoral), (Panoramic), (CBCT): one template per modality |
| `stereo/` | Stereo: Hologic Affirm Upright V10 (Jan 2026), Hologic Affirm Prone Biopsy V1 (Feb 2025), GE Serena V3 (Jan 2026) | Mammography (Stereotactic) — 71 tests, 20 input pages, with Hologic Prone and GE layers | Stereotactic |

## Use them

They are built into Olympus (2.16.0, architecture D140). The `*.olympus-suite.json` and `*.olympus-template.json` files are
embedded in the app, and once per database, after the suite seed, Olympus writes them in:

- each suite as a new **published version** of its modality's suite (version 2 on a new database; the old sample protocol stays as
  version 1, and every test session keeps the version it was stamped with), change note "Practice suite from the practice's …";
- each report template as a **published** template version (the template is created when missing);
- the published release **Practice defaults**, one item per modality, made the **practice default**. Release pins are left alone:
  a user pinned to another release keeps it until an administrator clears the pin.

An existing installation is backed up first (Admin › Backups, "Before upgrade"). A file already imported and published by hand
(same content hash) is reused, not added again. If the step fails, nothing is written, testing goes on with the current release,
and the banner on Home and Admin offers **Try Again**.

**A default template and templates for specific makes.** A release item carries a default template, checked (R603) against the
base suite, and any number of make templates, each checked against the suite with that make's layer; a unit gets the make template
of its brand ("GE" also matches "GE HealthCare"), else the default, else Standard (D141). "Practice defaults" maps:

| Modality | Default | Templates for specific makes |
|---|---|---|
| Mammography (Room) | Mammography (Hologic, the base) | Siemens → Mammography (Siemens); GE → Mammography (GE) |
| Bone Densitometry (DEXA) | none (Standard): both DEXA templates name one make's pages, so neither fits the base | GE → DEXA (GE); Hologic → DEXA (Hologic) |
| Mammography (Monitor) | the evaluation template | none: Oversight is a visit type, not a make, so Mammography (Monitor) Oversight is published only, for a release of its own |

The mapping is `PracticeDefaults.Files` (`Makes`: template file → make). A database that got the practice defaults from 2.16.0
(before make templates) gets them once at the next start: a published release never changes, so a new published release
"Practice defaults 2" (the same suite versions and default templates, plus the make templates) is made and becomes the practice
default when the default was still the unchanged "Practice defaults" that Olympus set (its newest audit row is the system's); when an
administrator chose the default (another release, or "Practice defaults" again) it is left alone and "Practice defaults 2" waits on
the Releases tab.

To change a suite or template after this: edit the script, run it (below), and **Import** the new file on the Test Suites or
Report Templates page; publish it and add it to a release as before. To ship the change as the new built-in default, the file in
this folder is what the app embeds, but the practice defaults run only once per database, so an existing database gets it only
by import.

Then fill in the **capability fields** on each X-ray reference model (below). Blank counts as "not set": the test shows a notice
instead of N/A.

## Shared kits (`common/`)

Every modality uses the same building blocks so the reports look alike:

- `common/report-kit.mjs` — `reportKit({ dir, title })` gives the block helpers (`heading`, `pageData`, `chart`, `results`, …),
  the running header and footer, `front()` (the cover and the summary page) and `back()` (the credentials last page), and
  `writeTemplate()`, which adds the content hash. A modality's script writes only its own test pages.
- `common/suite-kit.mjs` — column helpers (`reading`, `calc`, `choice`, `textCol`, `fixed`), population SD/COV
  (`popSd`, `popCovPct`, as Excel's STDEV.P) and `writeSuite()`.
- A `dataChart` series value may be a `;` list of one-number formulas (one point each; a failing part leaves its point out), for
  charts of chosen table rows (the X-ray shots).
- `common/images/` — the logo, cover artwork, QR codes and services banner. A modality's own `images/` folder wins for a file of the same name.

Golden tests use `Tests/Olympus_2.Tests/Suites/Practice/PracticeHarness.cs`: one fixture per folder,
`Fixtures/practice-<folder>-golden.json`, replayed against the suite and rendered with the template.

To change a suite or template, edit the script and run it with Node from its folder
(`node build-suites.mjs`, `node build-report.mjs`), then import again.

## Report templates

The Radiographic templates reproduce the printed report: the cover (the practice's Word cover artwork, `images/cover-artwork.png`,
with the site, physicist and date set on it in Montserrat), the summary page, the test pages, and the last page from the Excel's
Credentials sheet (credentials and calibration-certificate links with their QR codes and the Additional Services banner). Pages are
numbered from the summary page. Montserrat ships with Olympus (`ReportFonts/`), so reports print the same on every computer.

## Capability fields (replace the Excel's Yes/No macro cells)

| Excel Data Entry cell | Reference field | Tests that become N/A when No | Report sections hidden |
|---|---|---|---|
| N9 Wall AEC? | AEC on wall stand (`aecWall`, rooms only) | Wall AEC balance, reproducibility | Wall AEC |
| N10 Table AEC? | AEC on table (`aecTable`, rooms only) | Table AEC balance, reproducibility | Table AEC (whole AEC page when both are No) |
| N11 Small focal spot? | — (leave the small focal spot rows empty) | — | — |
| N12 Linearity (mAs) control? | Selectable mAs (`selectableMas`) | Exposure linearity | Exposure Linearity |
| N13 Timer control? | Selectable exposure time (`selectableTimer`) | Timer accuracy | Timer accuracy chart |
| Hologic Data Entry: DBT | Digital breast tomosynthesis (`dbt`, Mammography room) | Tomosynthesis collimation, AEC, BEE/AGD, combo, phantom | Tomosynthesis sections |
| Hologic Data Entry: CEDM | Contrast-enhanced mammography (`cedm`) | CEDM BEE/AGD | CEDM section |
| Hologic Data Entry: SmartCurve | SmartCurve paddle (`smartCurve`) | SmartCurve paddle alignment | SmartCurve table |
| Hologic Data Entry: magnification | Magnification mode (`magMode`) | Magnification AEC row | Magnification AEC table |
| Hologic Data Entry: film printer | Film printer (`filmPrinter`) | Printer QC | — |
| GE template revision (the V8 and V3 templates are different QC manuals) | GE QC manual (`qcManual`: `5845677-8EN Rev 5` or `5762778-8EN Rev 6`) | The tests that exist in only one manual (an unset field makes them Incomplete) | — |

A test the physicist marks Not performed hides its report section the same way (e.g. a handheld with no
collimator light).

## Where the suite deliberately differs from the Excel

The golden tests (`Tests/Olympus_2.Tests/Suites/Practice/`) replay 14 completed 2026 reports and must
reproduce the Excel's numbers and pass/fail, except for these template faults, which the suite fixes:

| Test | Excel behaviour | Suite |
|---|---|---|
| kVp and timer accuracy | Fails only a positive error (`AE5>=0.05`): −6 % passes | \|error\| ≤ 5 % |
| Timer accuracy N/A | Gated on the mAs flag (Summary U20) | Gated on Selectable exposure time |
| Table AEC reproducibility | Gated on the **wall** flag | Gated on AEC on table |
| AEC reproducibility | COV compared with an empty criteria cell: always Pass | COV ≤ 5 % per chamber (the printed criterion) |
| Siemens AEC balance | Prints "≤ 0.2 × Center" but computes (Max−Min) < 0.1 × Mean | Ysio Max / Multix Fusion Max / Multix M model layers use the printed criterion |
| Numerical indicator | Fails only when **both** errors are ≥ +0.8 in | Either \|error\| > 0.8 in |
| Light vs x-ray field | Signed comparison: negative errors never fail | Axis offset ≤ 0.8 in (covers horizontal and vertical) |
| kVp vs mR/mAs, Exposure Variability, ESE | Hard-coded "Pass" | Slope (informational), a checklist answer, and site ESD ≤ DRL per exam |
| HVL heading | "Half Value Later" | "Half-Value Layer" |

Kept as in the Excel: population standard deviation (STDEV.P) for every COV, HVL minimums by row
(1.5 / 2.9 / 3.6 / 4.3 mm Al), the 0.8 in collimation limit (2 % of 40 in), ESE from the mR/mAs-vs-kVp
fit with inverse square from 28 in and 0.0087 mGy/mR.

### The X-ray shot table

The Excel has four tables (kVp, time, output, HVL) that each repeat the four stations, but the RaySafe X2 reads kVp, time, exposure
and HVL off the same exposure. The suites' Data Entry (`technique` page) is therefore one fixed table `shots` of seven rows, following
the practice's technique: shot 1 is 60 kV at 40 mAs / 200 ms, shots 2 to 5 the four exposures at 80 kV at 20 mAs / 100 ms, shot 6
100 kV at 10 mAs / 50 ms, shot 7 120 kV at 5 mAs / 25 ms. Columns: `kvp`, `mas`, `ms` (Set kVp, Set mAs, Set Time: prefilled, the
indicated values: edit to 81 / 121 kV on Siemens units), `mkvp`, `mms`, `mr`, `hvl` (measured), and the calculated `mrPerMas`, `hvlMin`
(the minimum HVL at the row's set kV, `minHvl`) and `hvlMargin`. HVL is read once per station, on its first shot (1, 2, 6, 7); the HVL
of shots 3 to 5 may stay empty and no formula reads it. Shots 2 to 5 repeat shot 2's technique: the station uses shot 2's Set kVp and
Set Time, and the `mrPerMas` of shots 3 to 5 divides by shot 2's Set mAs (`{data.technique.shots.mas.2}`), so a technique is changed on
shot 2 only (the walkthroughs say so); the Set cells of shots 3 to 5 stay editable (a page has no read-only reading cell) but are not
read. The page also has calculated cells, folded under "Show calculated values" on Data Entry: `out1` to `out4` (the mR/mAs of the
four stations: shot 1, the mean of shots 2 to 5, shot 6, shot 7), `fitSlope` / `fitIntercept` (the least-squares line through them),
and per station (60, 80, 100, 120 kV) `kvpErr60`…, `msErr60`… (the % error of the station's measured kVp and time) and `hvlMargin60`…
(`hvlMargin` of the station's first shot). A station that was not measured (100 and 120 kV on a fixed-kV unit: the highest used shot
is below 6 or 7) repeats the 80 kV value, which the worst case already includes, so the tests read all four cells and give exactly
what the old per-station `cases` formulas gave. The shot columns carry demo readings (designer preview, demonstration sessions).

How the tests read it (`xray/shots.mjs`, shared by both scripts; the result values are the Excel's):

| Test | Reads |
|---|---|
| kVp / Timer / Exposure Reproducibility | COV of `mkvp` / `mms` / `mr` of shots 2 to 5 |
| kVp / Timer Accuracy | `max(abs({data.technique.kvpErr60}), …)` / the same over `msErr60`…: the worst \|error\| over the stations (shot 1, the mean of shots 2 to 5, shot 6, shot 7) |
| kVp vs. mR/mAs, Entrance Skin Exposure | `fitSlope` and `fitIntercept` (the ESE tests use both) |
| HVL | `min({data.technique.hvlMargin60}, …)`: the minimum `hvlMargin` of shots 1, 2, 6 and 7. Every measured station needs its HVL (an empty one is Incomplete): the formula language cannot test whether a cell is empty, so the test cannot skip a station without an HVL reading |

Cells are addressed by shot (`{data.technique.shots.mkvp.2}`), never by whole column, because an empty cell that a formula reads is an
error (E315) and the HVL of shots 3 to 5 is intentionally empty. `linfit` takes two columns and the formula language has no list
literal, so the fit is written out (n times the sum of x y minus the sums, over n times the sum of x squared minus the sum squared), which
is the same line to rounding error; the formula is near the 2000-character limit (F101), and `build-suites.mjs` stops if one goes over.
A unit measured at 60 and 80 kV only (a fixed-kV handheld, `rad-10`) has no used shot 6 and 7: every station formula is a `cases` on the
highest used shot (`{data.technique.shots.rows}`: 7 uses all four stations, 6 the first three, less the first two), so such a unit still
gets its results. A station missing inside that range (shot 6 empty but shot 7 entered) is an incomplete test.

The report prints the shots table (without Set Time when the unit has no selectable timer) and charts by station: % error against kVp
and time, mR/mAs against kVp with the fit (the same line as the test), and HVL against kVp with the minimum. A chart series may be
written as a `;` list of one-number formulas (`{data.technique.shots.kvp.1} ; {data.technique.shots.kvp.2} ; ...`), one point each: a
whole column cannot pick shots 1, 2, 6 and 7. A part that fails leaves its point out (and its pair).

Golden fixture: `practice-xray-golden.json` keeps the Excel's own layout (a table per quantity, a row per station);
`PracticeXRaySuiteTests.Entries` and `DemoData/build-readings.py` lay it out on the shots (a station's single reading goes on its first
shot, the four 80 kV exposures on shots 2 to 5). Existing databases get the new X-ray suite and report template versions in a new
"Practice defaults" release by the `PracticeShotTableCompleted` step of `PracticeDefaults`; sessions started earlier keep their version.

## Fluoroscopy (`fluoro/`)

Capability fields (Excel macros: the V11 template has none beyond a copy-from-previous-report macro; its Yes/No cells become fields):

| Excel cell | Reference field | Tests that become N/A / dropped | Report sections hidden |
|---|---|---|---|
| HLC rows N/A (Max Rate row 2, checklist) | High-level control (`hlc`, existing) | Maximum Exposure Rate (Boost/HLC) | HLC notification chart |
| Data Entry "System displays exposure rate?" | Displays dose rate (`rateDisplay`, new) | Entrance Skin Exposure | ESE page |
| Cine row N/A | Cine / record mode (`cine`, new) | — | Cine notification chart |
| O-arm 3D sheet | 3D / cone-beam CT (`cbct`, existing) | 3D image quality tests are left out when No | Image Quality - 3D |

Where the suite deliberately differs from the Excel:

| Test | Excel behaviour | Suite |
|---|---|---|
| kVp accuracy | Error divided by the measured kVp | Divided by the indicated kVp |
| Physical and Mechanical Checklist | Summary omits items 10-12 (light field, C-arm controls and motions) and one item has no ="Fail" | All 16 items count |
| Exposure Rate Accuracy at IRP | Summary row is a copy of the HVL check | Left out: the Entrance Skin Exposure test is the displayed-vs-measured comparison at the IRP |
| kVp vs. (mR/min)/mA, Mini and V11 | Hard-coded Pass | Informational slope |
| Minimum HVL (Mini) | Table steps at 49/50 kV | CFR 1020.30(m) steps at 50/51 kV, as V11 |
| Low contrast row 2 | Gated on row 1's cell | Each row on its own readings |
| Dose-rate units | Choosable (mGy/min, uGy/min, mR/min) | Fixed mGy/min |
| Minimum HVL | Table lookup by row | `minHvl()` in `common/suite-kit.mjs`: CFR 1020.30(m)(1) Table 1 (other x-ray systems column) with linear interpolation between kVp points; the X-ray suites use it too, so their minimums at 81 or 121 kV are slightly higher (2.93 and 4.34 rather than 2.9 and 4.3). Pass is `>=` (the Excel uses `>`) |
| Displayed rate vs measured (ESE) | Error divided by the displayed rate, every row judged | Divided by the measured rate; only rows with a measured rate of at least 6 mGy/min are judged (21 CFR 1020.32(k)(6)); decided by the practice, 2026-11-30 |
| Mini C-arm units | ESE columns follow the "Units used" cell (mGy/min, µGy/min, mR/min or µR/min; the completed Hologic workbooks say mGy/min or µGy/min); kVp output in mR/min; max rate displayed mGy/min and measured R/min | The practice confirmed (2026-11-30): kVp output readings in mR/min; ESE (Unfors and displayed) readings in mGy/min, the Unfors reading scaled from 40 cm to the 42.5 cm IRP; max rate prints in R/min and in mGy/min (x 8.7). Only rows at 6 mGy/min or more are judged (21 CFR 1020.32(k)(6)); the real mini cases (about 1.5 mGy/min) are below it |
| Entrance Skin Exposure inputs | Free rows | Fixed rows labelled 1 Normal to 8 Normal Child (Mini: 3 rows plus 3 additional), with default mode, phantom and field text |
| Measured dose rates | Part of the ESE sheet | Informational `doseRates` test, so the measured table, chart and notification page print even when the unit has no rate display |
| Checklists | Pre-answered | No default answers; only N/A defaults (C-Arm table, Mini HLC). HLC items on units without HLC are ignored by the test through a `{unit.hlc}` guard but print blank until the physicist answers N/A |
| Setup defaults | Typed | General / 30 cm from II / Continuous (Mini: None / 2.5 cm from II / N/A) |
| Max rate | Wrong references | 1020.32(d)(2)(ii) and (iii); two chart variants (with and without HLC) |
| 3D image quality | On every suite | Only in the C-Arm suite, and only when the unit has `cbct`. The tests carry the Gammex 464 criteria for every cone-beam C-arm, not just the O-arm |
| Report | Title Fluoroscopic Evaluation | Title "Fluoroscopic Physics Evaluation"; kVp accuracy chart removed; Checklists and Beam quality summaries added |
| Radiographic O-Arm V1 | Separate workbook | C-Arm suite, Medtronic only (`when: {unit.brand} = "Medtronic"`): 12 tests (kVp and timer repro and accuracy, kVp vs output, HVL, linearity, exposure repro, AEC balance, AEC repro, AEC test, ESE), printed in report sections gated on `performed()`. The four `rad*` input pages are unowned (a page with an owning test can only be read by that test, F221), so every C-Arm unit sees them but only Medtronic gets the tests |

The Radiographic O-Arm V1 template's HVL minimums come from the dental column of the table, not the other-systems column; the suite uses the correct column, so its margin (0.84 mm Al in the test case) differs from the Excel's 1.44.

Other differences, from reading the V11, Mini V6 and O-Arm sheets: the Mini and O-Arm summaries have typed values, and the Excel's Max Rate phantom on the O-Arm is 10x10 Pb with R/min displayed; the Mini has eight kV stations (the Excel six); the Mini ESE prints the raw rate for rows 2 and 3; some summary rows in the Excel link to the wrong cell; the radiographic ESE lumbar formula lacks the SDD factor (no numeric effect at 28 in); the radiographic template's kVp checks are one-sided (not reproduced); the radiographic image-quality row is not tested separately; the hidden collimator sheet is skipped.

Cleanup (engine features): the checklist, artifact and 3D artifact tables are choice-only (the spare "Findings noted" column is gone; a row is used when
an answer is entered) and the setup table's pulse rate is a text column. The kVp, HVL, ESE, maximum exposure rate and high and low contrast tables print the
Excel's per-row **Pass / Fail** as text (a `cases("Pass" ...)` calculated column; the numeric columns the tests read are not printed). A mini C-arm ESE row below
6 mGy/min prints N/A, as it is not judged. The maximum rate table prints the Pass Criteria (10 R/min Normal, 20 R/min HLC/Boost). Each section of the V11 and O-Arm
sheets that has a Comments box (the two checklists, kVp, HVL, ESE, maximum rate, image quality, 3D image quality) has a one-row `comments` text table on its input page and
a `notes` block (`source: "page"`) that prints it when filled; the Mini C-Arm template has none on its ESE sheet, so none there. The mini ESE headers are shortened
(units in a caption) so they do not wrap mid-word. Image-quality history years print as whole numbers (automatic).

Closed in 2.51.4: the physical checklist merges its repeated category cells (`mergeRepeated`); the kVp, ESE and image quality tables print the Excel's
"Pass Criteria" column (± 5 %, ± 35 %, ≥ 24 mesh, ≤ 3.1 mm: fixed-text columns); the kVp table has the tube current column (a new reading `generator.stations.cur`, not
read by any formula); a test not performed prints N/A in the section results; the Radiographic O-Arm tables print a Pass / Fail per row and each section has its Comments box.
Closed in 2.56.1: the notification values are gauges as in the Excel (a half dial per mode with bands to 2, 5 and 15 Gy, each labelled with the minutes to reach it;
chart kind `gauge`), and the body outline sits beside the ESE rate comparison chart, as on the Excel's ESE sheet. Kept on purpose: the Cine row of the
dose rate table prints only when it has readings (the Excel prints a blank row on a unit without cine).

## MRI (`mri/`)

One suite covers all three Excel templates. The Siemens layer changes the vendor coil QA wording (Ok / Not OK); the Siemens Free.Max and
Free.Star layers drop the Phantom Shim Check; GE units use the LV shim test (`when` on `{unit.brand}`) and the base Pass / Fail coil QA
wording. The MR Safety Program Assessment (the templates' Safety Program sheet) is a test, a page and a summary row. Limits follow the ACR
Large and Medium Phantom Test Guidance (rev. 10.19.2022, `Olympus2_DataResources/LargePhantomGuidance 2005.pdf` is the 2005 edition) where the Excel
differs.

| Excel setting | Reference field | Effect |
|---|---|---|
| Field strength (Summary) | Field strength (`fieldStrength`) | Low contrast criterion (7 / 30 and 25 / 37 spokes), PIU criterion, centre frequency limit; printed on the summary |
| Phantom Shim Check (Siemens) | Phantom Shim Check (`phantomShimCheck`, new) | Phantom Shim Check replaces the spectral peak homogeneity test and page |
| Make GE | Make / brand | LV shim replaces the spectral peak test |
| MRAP No. (Summary) | ACR MRAP number (`mrapNumber`, new text field) | Printed in the summary unit panel |
| Phantom Serial No. (Summary) | ACR phantom serial number (`phantomSerial`, new text field) | Printed in the summary unit panel |
| Surface coils / vendor QA list used | the physicist marks the test Not performed | Surface Coils or Vendor Coil Quality Assurance section hidden |

### Where the MRI suite differs from the Excel

| Item | Excel behaviour | Suite |
|---|---|---|
| Slice position accuracy | `AK89` compares half the bar length difference with 5 mm, so a 10 mm difference passes (all three templates) | Absolute bar length difference at most 7 mm (ACR Large and Medium Phantom Test Guidance 4.4: "5 mm or less, but up to 7 mm is acceptable"; the practice's decision, 2026-11-30, is to fail above 7 mm). The displacement (half the difference) is printed. A 10 mm difference fails; golden cases mri-01 (6.2, 5.9 mm) and mri-02 (5.7 mm) are Pass |
| PIU and ghosting | Computed Pass / Fail only for the two ACR head coil blocks; other volume coils typed | Judged on the ACR T1 and T2 head coil rows (rows 1 and 2) only; other volume coils are recorded |
| PIU limit | 85 % below 3 T and 80 % at 3 T (the 0.55 T template gives 80 % at 0.55 T: `AJ16 = IF(AL9 = 1.5, 85%, 80%)`) | 85 % from 1 T to below 3 T and 80 % at 3 T (guidance 5.4: fail below 85 % / 80 %). At 0.55 T (Siemens Free.Max, Free.Star) the practice's limit is 80 %, as its template has it (decision 2026-11-30); this is not a template fault |
| Percent signal ghosting | No criterion (only computed) | At most 3.0 % (guidance 6.4: fails above 0.030). The 2015 ACR QC manual says below 2.5 % |
| Low contrast T2 at 1.5 T to below 3 T | Siemens V4 uses 30 for every row; GE V3 and the completed Sola 2025 workbook use 25 for T2 | ACR table: below 1.5 T 7; 1.5 T to below 3 T 30 (T1) and 25 (T2); 3 T 37. Applied to the ACR and site rows alike |
| SNR | Typed Pass (a 56 % loss from baseline passed) | The physicist's Pass / Fail per ACR head coil row (no ACR limit on SNR); the largest change from baseline of any volume coil is a separate informational test |
| MR Safety Program Assessment | Sheet with 18 policy items and 3 ACR compliance items, every answer defaulting to Yes | Page, test and summary row; no default answer; fails on any policy answered No or any ACR criterion not Yes |
| Pass / Fail defaults | Checklist answers default to Pass | No default: an untouched session is Incomplete. Laser camera and Light boxes keep the Excel's N/A default |
| B11 (Y gradient) limit | `AJ82 = 7` (typo) | 0.7 ppm like A10 and A11 |
| Summary Pass / Fail | Typed by hand, can disagree with the data (a 440 Hz centre frequency change typed Pass) | Worked out from the readings and limits; golden case mri-05 is an expected Fail |
| Technologist QC limits | "148 ± 2 mm", "± 2 ppm", "≥ 6 (1.5 T) / 8" (the 0.55 T template has N/A for frequency and gain) | Kept as the ACR weekly QC action limits (they are the technologist's, not the physicist's ± 3 mm); fixed text for every unit |
| Low contrast (site protocols) | Row fails in the Excel | Informational (recorded, not judged) |
| Page Pass / Fail columns | Text Pass / Fail per row | Same: text Pass / Fail calculated columns (geometry, resolution, low contrast, frequency and gain, homogeneity, slice position and thickness), printed in the report |
| Review of MRI Protocols | Parameters down the rows, one column per protocol | Protocols down the rows, parameters across the columns |
| Coil descriptive columns | Description, selection, phantom, FOV, transmit gain beside each volume coil | A table holds at most 20 columns, so the volume coil table keeps coil, plane, frequency direction, readings and results (three tables, not one block per coil) |
| Percent change with no baseline | Prints N/A | 0, because a calculated column cannot print text next to numbers |
| Summary page | Technologist QC column, Film Printer row, Method of Testing under homogeneity, indented coil sub-rows | Not reproduced (the summary kit has one pass/fail list); ACR statement, MRAP No., phantom serial and field strength are printed |
| Technologist QC table | One Result column | A text result and a Pass / Fail answer (no reading column: a row counts as used when either has an entry) |
| Page comments | A Comments box on several pages | A one-row Comments table per section (protocols, technologist QC, volume coils, surface coils, Siemens checks, monitor, safety), printed under the section when filled in |
| Siemens Acceptance Checks sheet | System Status overview (13 items) and 19 Siemens QA checks with OK / Not OK, only in the Siemens V4 template (the 0.55 T template and the Sola 2025 workbook have no such sheet) | Page, section and informational test "Siemens System Status and QA Checks" (count of Not OK, not judged); dropped by the Free.Max and Free.Star layers and hidden for other brands. The sheet's Siemens "Run Siemens Checks" help panel (outside the print area) is not reproduced |

Golden cases `mri-06` (GE HealthCare SIGNA Artist, LV shim), `mri-07` (3 T Siemens MAGNETOM Vida with the Phantom Shim Check) and `mri-08`
(LV shim and safety program Fails) are synthetic and labelled as such: no completed GE, 3 T or Phantom Shim Check report exists in the data.

Decided by the practice (2026-11-30): ghosting limit 3.0 % (ACR 2022 guidance), slice position up to 7 mm, SNR per head coil answered Pass / Fail by the physicist, PIU 80 % at 0.55 T.

Shared change: unit attributes of the unit (reference model fields) can be printed in report text and summary rows as `{unit.<fieldKey>}`
(`ReportTokenNames`, `ReportTokens`); a unit without a value prints nothing.

## Ultrasound (`us/`)

The V5 template has no capability switches. Its Yes/No cells are only data-entry lists, and the macro that hides the unused transducer
blocks and inventory rows is not stored in the template. The one "switch" is the number of transducers tested: the suite's transducer
tables have 12 fixed rows (the template's maximum, Data Page rows 31-42) and the report prints only the rows that have readings.
No capability field is added. The template has no Doppler, elastography or contrast-imaging sections, so the reference model's `modes`,
`elastography` and `contrast` fields do not apply yet.

Per-transducer (for-each) tests exist in the app, but a for-each test cannot own an input page (S426) and the report needs the Excel's
tables, so the suite uses one test per measurement over a 12-row table. Row n of the "Transducer tests" table is transducer n of the
"Transducer inventory" table (a table holds at most 20 columns). The result is the worst transducer.

**Answers have no default.** Every Pass / Yes / None answer column starts empty (the Excel starts a new workbook with Pass or Yes everywhere). A transducer
test works over the rows that have readings; a used row with a missing answer, or a page with no transducer rows at all, leaves the test Incomplete, so an untouched
session is Incomplete, never Pass (a unit test pins it). The transducer inventory counts a row as used when its thermal or mechanical index is entered.

**USAP number.** The summary panel prints `{unit.usapNumber}` under the Excel's "USAP No." row: a new Ultrasound reference field `ACR USAP number` (`usapNumber`, text, optional)
that the physicist fills in on the unit. The summary statement is the Excel's own ("... in accordance with American College of Radiology (ACR) Ultrasound Accreditation Program Testing Instructions."),
not the generic regulatory sentence. (Shared change: report text tokens `{unit.<field>}` now print a unit's reference-field value; before, only the fixed unit tokens did.)
Phantom model and serial number (the Excel's two other panel rows) are not printed: the phantom is not a unit field.

Where the suite deliberately differs from the Excel (the template types most Pass/Fail cells by hand):

| Test | Excel behaviour | Suite |
|---|---|---|
| Summary Pass/Fail cells (mechanical inspection, transducer evaluation, uniformity, geometric accuracy, contrast, monitor, QC review) | Typed in by the physicist | Calculated: mechanical and QC review count items marked Fail; transducer evaluation counts transducers marked Fail; contrast counts Not seen answers |
| Mechanical inspection of each transducer | Printed per transducer, judged by nothing | A transducer marked Fail for its mechanical inspection fails the Transducer Evaluation test (ACR requires the physical and mechanical inspection of every transducer) |
| Geometric accuracy | Horizontal error is checked one-sided (`ABS(M<=5%)`): -10 % passes. Several transducer blocks read the wrong cells: block 3 prints block 2's thermal index (`AR48`), and the vertical error of blocks 7 to 12 reads other blocks' rows (`AE155 = ...S131`, `AE178 = ...S151`, `AE203 = ...S179`, `AE225 = ...S198`, `AE251 = ...S227`, `AE273 = ...S246`; their Pass/Fail cells test `M227` and `M246`) | Largest absolute horizontal or vertical error ≤ 5 % (`geoLimit`), checked on the error rounded to 2 decimals so that exactly 5 % passes (4.2 against 4.0 is 5.000000000000004 in floating point; a unit test pins it). The per-transducer column prints Yes / No (within the limit) |
| Resolution & Contrast Pass/Fail column (Data Page `BW`) | A second typed per-transducer "Overall" (Philips Room 1: Inventory = Fail, `BW32` = Pass) | The suite keeps one typed result per transducer (Inventory Pass / Fail). The report's column prints Pass / Fail (text calculated column) for "all targets observed" (1 mm targets and the grayscale targets), which is what Contrast Resolution judges |
| Uniformity and artifacts | Typed | Fails when any transducer's uniformity is Fail or its artifacts are Significant |
| System sensitivity, Spatial resolution | Typed Pass; no criterion in the template | The physicist's Pass / Fail per transducer (decision 2026-11-30), printed beside the depth of penetration and the cyst diameters; any Fail fails the test. No answer is defaulted: an unanswered used transducer leaves the test Incomplete |
| Depth of penetration | Text such as "16+" | A number in cm (enter 16 for 16+); no baseline comparison (the Excel has none) |
| Image display | Luminance max >= 90, min <= 1.2 Cd/m2 and uniformity deviation <= 30 % (kept) and typed visual checks | One test counts the failed checks. Max / Min luminance, Lmax / Lmin and the % deviation are page cells the report prints (calculated, as the Excel's Monitor sheet); the Pass / Fail cells print Yes / No |
| Image display layout | One sheet: SMPTE table with the chart beside it | One page: table and chart side by side, visual assessment beside the uniformity table. The chart is a line through the points; the Excel's Max / Min rows are table rows here too, not chart lines |
| Mechanical inspection comments | A Comments column per component | Printed as a Comments column |
| Column result prints | "Pass" / "Fail" text | Text calculated columns: the geometric accuracy, R&C and image display result columns print Pass / Fail under the "Within Limit" / "All Targets Observed" / "Within Limits" headers. The spare "Findings noted" columns of the choice tables are gone (a table of choices needs no reading column) |

Since 2.51.4 the report prints a block per transducer, as the Excel does: "Transducer n" with its inventory line, then its uniformity and sensitivity,
geometric accuracy, resolution and contrast rows and its Pass / Fail results (each table prints row n only, `pageData.row`; an unused transducer prints nothing),
and the summary prints the transducer tests as sub-rows of Transducer Evaluation (`indent`). Gaps against the Excel: the Pass/Fail printed per transducer in the inventory is its overall result; the monitor password note and the per-transducer
Comments boxes: the inventory box, the transducer evaluation box and the image display box are one-row Comments tables, printed under their sections when filled in (the inventory also prints its Comments column). The instruments panel lists the session's instruments (the Excel prints one fixed instrument line): it is the shared summary page.

## Mammography (`mammo/`): design and differences from the Excel

One Mammography (Room) suite with Hologic as the base; the DBT, CEDM, SmartCurve, magnification and printer macro switches become capability fields (see above), so one suite covers every Hologic configuration.

**Vendor layers.** Override layers patch, add and remove tests and pages by make and model: `Siemens` patches the Hologic base (it keeps the collimation, artifact, kVp, HVL, resolution and phantom pages, replaces some limits, removes the Hologic-only dose, AEC and SNR tests and adds the Siemens dose, AEC stability, SNR/CNR repeatability, uniformity and DBT tests); `GE` removes every Hologic test and page and adds the GE ones (collimation, CWC, artifacts, IQST, sub-system MTF, phantom, AOP/SNR, BEE/AGD, kVp, HVL, output, DBT, volume coverage, paddle deflection); `GE / SenoClaire` adds the MTD tests on top. The Rev 5 and Rev 6 GE manuals differ in a few tests, selected with the `qcManual` field and `when`. Because the report validator checks a template against one make's pages, there is one report template per vendor family (`mammography`, `mammography-siemens`, `mammography-ge`; the last two are the release item's make templates for Siemens and GE, D141); each hides its DBT, CEDM and magnification sections with `when` on the capability fields and its Not-performed sections with `{test.<id>.performed}`.

**Hologic Dimensions Upgrade V2 May 2025 (not built).** It is one customer's multi-room software-upgrade comparison (Post-Upgrade SNR Eval and Pre-Upgrade Accept Values sheets, many sites and rooms, engineer values), not an evaluation of one unit: it does not map to a suite or a test type, and its limits are simple (mAs and displayed dose of 2D and 3D at most 1.07 times the pre-upgrade values, CNR within 0.85 to 1.15 of the baseline). It holds site names, so it has no fixture. A software-upgrade acceptance would be a new test type with a before/after table if the practice wants it.

**Golden cases** (`Tests/Olympus_2.Tests/Fixtures/practice-mammo-golden.json`): `mam-01` Hologic Selenia Dimensions (all macro switches on), `mam-02` the same readings with DBT, CEDM, magnification, SmartCurve and film printer off (the tests become N/A and the report hides those sections: a render test asserts it), `mam-sie-01` Siemens Revelation (the V2 template holds one completed survey), `mam-ge-01` GE Pristina, Rev 6 (the readings the V3 template holds: collimation, kVp, HVL). Not covered: SmartCurve on, GE Rev 5 and SenoClaire (their templates hold no current readings), Siemens DBT collimation, CEDM and combo (no readings in the workbook). Only one completed Hologic report exists in the data. Two cases are SYNTHETIC (derived from `mam-01` / a GE manual, labelled in the fixture): `mam-03` (an equipment evaluation with a new generator, which covers the Fail paths: compression, collimator illumination, resolution, HVL, the CEDM displayed-AGD accuracy at 21.8 %) and `mam-ge-02` (GE Pristina Rev 5: the 25 % displayed-AGD limit the manual gives against the 20 % in the formula). The harness cannot feed checklist answers, so the assembly, technologist QC, RWS, MQSA-equipment and the other checklist tests are not replayed.

| Item | Excel behaviour | Suite |
|---|---|---|
| Hologic AGD dose conversion factor | BILINTERP VBA brackets the kVp in the wrong range (`Resize(nCol-1)` resizes rows), so the factor, the AGD and the accuracy that follow are a few percent off (e.g. 287.92 where the table gives 277.92); one table typo | Correct bilinear interpolation (linear in HVL, then kVp) of the tables in `mammo/dcf-hologic.json`, built as calculated page cells (`mammo/dcf.mjs`, shared with the Stereotactic suite). Past Hologic AGDs and accuracies from the Excel were therefore a few percent off; the golden case carries the corrected values (CEDM displayed-AGD error 26.9 %, Fail, at the template's 20 % limit). One typo fixed: W/Al 0.35 mm at 48 kV is 280, not 279 |
| CEDM displayed AGD limit | Template prints 20 % (formula one-sided) | 20 % absolute (a Hologic manual figure was not found); GE keeps the Rev 5 manual's 25 % although the template formula uses 0.2 |
| CEDM low-energy DCF | Reads the CEDM kVp | Uses the conventional kVp cell (the low-energy beam is a W/Rh technique); documented, not in the Excel |
| Survey type, new components, CNR baseline | Macro switches and a typed survey type | Survey page: survey type (annual or MEE) and four new-component switches (tube/filter, detector, generator, collimator) as data choices; they gate the MEE-only tests (compression, thickness indicator, light illumination, flat-field calibration, geometry calibration, printer QC, MQSA checklist) and the collimation tests; the CNR-change test is N/A when the baseline is reset (a Yes/No on the SNR page). No answer defaults to Pass |
| MQSA equipment requirements | Checklist on the ACR summary form | `mqsaEquipment` checklist test (22 FFDM items, MEE only) |
| Report: ACR/MQSA QC Test Summary form | Separate form pages | Reproduced as numbered sections after the app summary for Hologic (items 1 to 12, MEE items 13 to 17); Siemens and GE do not print it; the form's per-station kVp table, standard-deviation and per-row Pass/Fail columns are not reproduced |
| Phantom score minimums | Hologic: typed limits 4.5/4/3.5 (2D) and 4/3/3 (DBT) | Same limits: 2D uses margin over 4.5/4/3.5 (Hologic MAN-03706 Rev 011 Table 27; the 2D score steps by half points), DBT 4/3/3 inclusive (Table 28, ACR); Siemens uses the same scale |
| Limits one-sided in the Excel | kVp, displayed-AGD (Hologic, Siemens), SmartCurve and CNR-change formulas fail only a positive error | Absolute error against the printed limit |
| Light field / IR alignment left edge | Formula reads `ABS(S37)>0.2` for the first edge (typed 0.2, not 2 %) | 2 % of SID on every edge (21 CFR 900.12(e)(5)(vii)) |
| Siemens radiation output | mR/s against 309 mR/s | mGy/s against 2.7 mGy/s (309 mR/s at 0.00873 Gy/R); the sheet's reading is converted |
| AEC CNR factors | Typed per detector | Page defaults (`detDigit`, `swOld`) |
| Exposure compensation Allowed from / to | Sentinels 0.00 and 100.00 print on the two 0-step rows | Text columns print "-" for the two reference rows and the limits for the others, with a Pass / Fail text column; the numeric limits (0 and 100 sentinels) stay in the unprinted `lo` / `hi` columns the test reads |
| Limiting resolution limits | `> 7` and `> 3` (Hologic), `>= 6` and `> 3` (Siemens) | Strict limit (`> 0` margin) instead of the 0.0001 offset; Siemens has two tests, "Evaluation of System Resolution (Conventional)" (inclusive) and "(Tomosynthesis)" (strict, DBT units) |
| Page comments | A Comments box on the unit assembly, artifact, resolution, AEC, phantom, SNR/CNR and MEE sheets | A one-row Comments table on the artifact, resolution, AEC, phantom, SNR/CNR and equipment evaluation pages, printed under the section when filled in (Hologic and Siemens templates) |
| Hardware | One IR alignment table with four sizes | Four tables (24 x 29, 18 x 24 L/C/R); an unmeasured size does not print |
| kVp and BEE COV | STDEV.S | Sample standard deviation (`sd`) |
| Report layout | Excel print pages | Same sections, tables and headers; the Hologic Data Page (logins) is never copied; baseline/previous-visit layout and RWS detail are checklists only |
| Siemens mAs COV | Uses the SNR column of the table | mAs and entrance air kerma, as the printed criterion says |
| Siemens displayed AGD accuracy | Fails only a positive error | Absolute error ≤ 20 % |
| Siemens g, c, s factors | Looked up in the Excel's tables | Entered as readings on the dose page (no table copied) |
| Siemens CEDM, combo and magnification AEC | In the template | Not modelled (no readings to check against) |
| Siemens HVL | Several stations | Conventional station only |
| GE IQST and sub-system MTF | Results from vendor software | IQST entered as results, sub-system MTF computed from the ROI statistics; the Rev 5 limits are not checked against a completed case |
| GE compression paddle chest wall | Fixed scale factors in the formula | `cwScale` and `cwLimit` suite constants |
| Report: facility information page, Diagnostic Review Workstation pages | Printed after the summary and at the end | The summary page carries the facility panel; workstation QC is a checklist and the monitor tests belong to the Mammography (Monitor) report |
| Report: charts and pictures | The Excel prints no charts for mammography; its pictures are the logo, cover and credentials images | Same pictures through the shared kit; no chart blocks |
## Mammography monitors (`monitors/`)

One suite for the six Excel workbooks. The Barco, Hologic (SecurView, Barco hardware), Double Black Imaging, Eizo and JVC templates are **make layers**
(each patches the visual check list, limits and which tests exist). The **ACR** workbook is a different form (phantom, distance, test pattern, luminance
matching), not a vendor, so its ten tests carry `when: {unit.acrForm}` and print an "ACR workstation form" section; it can be used with any make (the sample
ACR report is a DBI monitor). **Barco Oversight** is the Barco workbook with the photometer set to "Oversight": the physicist reviews QAWeb results instead of
measuring. That is a visit type, not a unit property, so it is the data choice *Measurements made with* (Photometer / Oversight) on the Viewing Conditions
page; Oversight turns the illuminance, stability and temporal-response tests to N/A. A second report template only changes the title ("Physics Oversight").
Monitors are rows (monitor 2 is left empty on a single monitor); item lists carry a Monitor 1 and Monitor 2 column (monitor 2 defaults to N/A).

| Excel switch (no VBA except Eizo) | Where | Effect |
|---|---|---|
| Eizo macro `Hide_Unused_Cells` (Data Page R49 blank) | data choice *Uniformity assessed by* (Measured / Visual; Visual is the Eizo and JVC default) | Measured: five-point readings and MLD; Visual: TG18-UN80 pass/fail row |
| Single or Left/Right monitor (model lists) | monitor rows | row 2 empty = single monitor |
| Illuminance limit 40 lux for MDMC-12133 (Oversight list also MDNC-12130, MDMC-32133), else 20 | model layers for Barco and Hologic | limit patched to 40 |
| "Not required for MDNC-6121 & MDNG-6221" (temporal response) | `when` on the Barco and Hologic temporal test | test left out for those models |
| "Only performed on equipment greater than five years old" | choice *Performed (older than five years)?* | luminance check N/A unless Yes |
| Photometer = Oversight | *Measurements made with* | see above |
| ACR workbook | unit field `acrForm` (new, YesNo, Mammography (Monitor)) | the ten ACR tests and the ACR section |
| Hologic / Barco, DBI, Eizo: "room layout not required" note | report only | printed for Hologic, DBI, Eizo |

### Where the monitor suite differs from the Excel

| Item | Excel behaviour | Suite |
|---|---|---|
| White level, luminance response, DICOM deviation (Barco Oversight, JVC, DBI) | One-sided (`>` 6 % or 10 %): a negative error never fails | Absolute value |
| Eizo ΔL'max | Left column < 10 %, right column compares 6 % | 10 % for both monitors |
| Eizo MLD < 30 % | Left column compares the percentage with 0.3 (fails almost always), right with 30 | ≤ 30 % |
| Barco luminance check (> 5 years) | Fails only a positive error above 15 % | \|error\| ≤ 15 % |
| DBI deviation | Data Page divides by the measured white value, the printed row by the target | Divides by the measured value (as the Data Page and Barco) |
| ACR Lmin / Lmax vs manufacturer | #DIV/0! when the manufacturer value is blank | Falls back to the printed action limits (Lmin ≤ 1.5, Lmax ≥ 420 cd/m²); enter 0 when not available |
| ACR test pattern formula | Repeats the "alphanumerics" cell | Eight items, each counted once |
| Typed Pass/Fail cells (ACR overall, JVC and Eizo "Calibration", Eizo "Overall") | Typed | Left to the test statuses and the summary page |
| Visual checks and checklists (cleanliness, pattern assessment, TG18-UN80, temporal response, illuminance stable, ACR ambient / condition / phantom artifacts / GSDF / manufacturer tests / test pattern) | Pre-filled "Pass" / "Yes" (and a typed "Overall Pass") | No default: the test is Incomplete until answered; an untouched session passes nothing. Only monitor 2 defaults to N/A |
| Eizo L'max / L'min > 250, L'max > 450, Lamb < L'min / 1.5, white level and GSDF < 10 %, MLD < 30 %; DBI uniformity < 30 % | Strict: the exact limit fails (`<= 250`, `<= 450`, `>= 0.1`, `>= 30`, DBI `< 0.3`) | Strict limits (`minExclusive` / `maxExclusive`): the exact limit fails and the report prints "> 250", "< 10.00 %". DBI and Eizo have two uniformity tests: "Luminance Uniformity" (strict `< 30 %`, off the ACR workstation form) and "Luminance Uniformity" with id `uniformityAcr` (inclusive `≤ 30 %`, ACR form), selected by `when` on the unit's ACR form field; the 29.99 offset is gone |
| ACR luminance matching with no monitor entered | A blank workstation matches ("P") | Incomplete; a single monitor still passes |
| DBI calibration table on an ACR-only workstation | Prints the deviation as an error when the target is empty | The table prints only when the white level test was performed |
| Layout | One column per monitor, pattern names down the rows | Monitors down the rows in measurement tables |
| Comments boxes | Several per sheet | A one-row Comments table on the conditions, luminance, uniformity, image quality and ACR pages, printed under the matching sections when filled in |
| Not printed | The room-layout drawing, "Insert Room Layout drawing", Barco Oversight comment paragraph, workstation serial, QC software and manual lines, on-/off-site location | Use the session notes and the unit record |

Convention: the monitor suite keeps limits in suite constants (`{const.whiteLevelLimit}`) and vendor differences in layers (`when: {unit.acrForm}` only for the
ACR form); the mammography and stereotactic suites hard-code limits in the test. Manufacturer Lmin / Lmax use 0 for "not available" (an empty cell would raise
an error in the ACR calculation), so a 0 can print.

Golden cases: the Barco, Hologic and ACR cases carry readings from the workbooks (the `origin` of each case names the template version; the V9 case takes
its luminance readings from the V8 workbook because V9 leaves them blank). The DBI (V2 to V4), Eizo V1 and JVC V1 workbooks hold no readings at all, so their
numeric tests, the two-monitor workstation, the ACR matching test and every Fail and boundary value are covered by hand-built cases marked SYNTHETIC in `origin`,
with expected values worked out from the Excel's printed limits. `untouched-*` cases check that nothing passes with no entry.

Since 2.51.4 the item tables leave out the Monitor 2 column on a single-monitor workstation (every answer N/A or blank: `hideBlankColumns`).
## Nuclear Medicine (`nm/`)

Gamma camera: one suite, `nm-gamma-camera.olympus-suite.json` (37 tests, 19 input pages), built by `build-suites.mjs`; PET:
`nm-pet.olympus-suite.json` (13 tests, 12 pages), built by `build-pet-suite.mjs`. The report templates are written by hand in
`build-report.mjs` and `build-pet-report.mjs` (the Excel's printed pages in order: floods, spatial resolution, sensitivity, energy
resolution, count rate, video display, SPECT, head alignment, interlocks, dose calibrator and counting systems, technologist QC, the
Annual Performance Test Descriptions, references); one gamma camera template serves every make, and the `when` conditions on the unit's
brand (`{unit.brand}`: "GE HealthCare" is GE, "Spectrum Dynamics Medical" is Spectrum Dynamics) and model choose which columns and sections print (for example GE's six uniformity metrics against the Siemens four, the Digirad
third detector, the CZT module tables, the Siemens spectrum tables). Choice-only tables print all their rows, tables of readings print the
rows that were entered, and a section prints only when one of its tests was performed. No choice has a default: an untouched session is
Incomplete, never Pass. Page cells print (`k.pageCells`): the SPECT uniformity, noise, rods and spheres values, the sensitivity source data,
the spectrum values and the monitor Lmax, Lmin and deviation. A calculated cell whose input is not entered yet prints blank, not its E3xx code
(one change in `ReportPageData.CellText`).
Golden cases come from `tools/extract_ge.py` (the completed GE workbooks, 2026 and 2025 layouts), `tools/extract_templates.py` (the sample
readings saved in the Digirad, GE Cardiac CZT, GE MBI and D-SPECT templates) and `tools/synthesize_spectrum_cases.py` (Siemens / Philips
and CardioMD, whose templates hold no samples: synthetic readings recalculated by the Excel's own formulas in LibreOffice).

The layers do not give a clean split, so the gamma camera suite is a superset. A template may only name tests and sections that the base
suite has (the harness resolves it as Any make / Any model), so the dedicated systems' tests (cardiac CZT modules, MBI, D-SPECT) are in the
base with a `when` on the unit's make and model, and the layers remove the planar tests and pages that those systems do not have. The base
is the Siemens / Philips template. The GE layer swaps the uniformity formulas for GE's six metrics; the CardioMD (Philips) and c.cam (Siemens) layers keep the UFOV integral only; the Digirad layer drops the resolution
tests and uses three detectors, the Digirad uniformity steps and the Digirad count rate; the CZT (one per model), MBI and Spectrum Dynamics
layers drop the planar tests. The Gamma Camera QC .xlsx files are routine technologist forms and are not built. PET is one suite for every
vendor: the Excel's vendor choice only sets the sensitivity limits and only the GE range (0.8 to 1.5) is known: the GE layer judges the sensitivity correction factor, and for Siemens (ECAT calibration factor) and
Canon (Volume SUV Bias) it is recorded only until the practice supplies the limits.

| Excel setting | Reference field | Effect |
|---|---|---|
| SPECT capable (template choice) | SPECT (`spect`) | SPECT tests, head alignment and the SPECT page apply |
| Make / model of the dedicated systems | Make and Model | Cardiac CZT, MBI and D-SPECT tests apply; the planar tests are removed by the layer |
| Number of heads, SPECT/CT, collimator set | Heads (`heads`), CT option (`ctOption`) | Recorded only; the detector rows with no readings are skipped |
| PET/CT or PET/MR | Hybrid (`hybrid`) | CT number accuracy and PET/CT co-registration apply to PET/CT only |

### Where the Nuclear Medicine suites differ from the Excel

| Item | Excel behaviour | Suite |
|---|---|---|
| Summary Pass / Fail | Typed by hand | Worked out from the readings and limits; the typed items without criteria (SPECT uniformity and noise) are shown as recorded values |
| Detectors | One column per detector | One row per detector, so a single-head unit leaves rows empty |
| Energy resolution (Siemens, Philips) | 16-point spectrum: the last count below half maximum and the first above it on each side, linear interpolation | The same, from two 8-point tables (rising and falling edge) with `interpolate`, divided by 140 keV; the Excel divides by the Peak cell. CardioMD and c.cam enter the peak and energy resolution directly, as in the Excel |
| GE 2025: count rate | Series of 0 to 15 copper plates, the maximum of each detector is the result | `countRateSeries` test (the series table is only for the 2025 workbooks; the 2026 workbooks have the one maximum) |
| GE 2025: sensitivity | Surface and 10 cm in air placements | `sensitivityAir` test on its own table |
| GE: Left and Right video displays | Two monitor blocks | Two pages (`monitor`, `monitor2`) and the test `videoDisplayRight` |
| Intrinsic bars | One typed Pass | Split into the visualized bars and the FWHM from the bar pattern |
| Sensitivity times | Clock times | Decimal hours |
| Siemens interlock rows for the emergency stops | Category "Table" | Category "Emergency Stop" |
| GE extrinsic rods | Prints 6.4 mm but the formula checks 7.9 mm | 7.9 mm |
| GE CZT module FWHM | Compared with the uniformity limit (9 %) | 7.5 % |
| GE CZT sensitivity decay | 2^(-T/360) with T in days, effectively no decay correction | Decay over the elapsed minutes |
| GE MBI energy resolution | Prints 6.5 % but the formula uses 11 % | 6.5 % |
| Digirad count rate | Pass formula leaves out detector 2 | Every detector is checked |
| Hawkeye extrinsic limits | One site's hand-edited workbook | Not carried over: the GE V3 template limits apply to every GE model (the template wins over a hand-edited workbook) |
| GE V3 intrinsic bars | 4 / 3.5 / 3.18 / 2.5 mm, judged at 3 mm | The same |
| Choice defaults | Pass or Visualized typed in | No default; an unanswered row is Incomplete. Blank cells in a completed workbook are never read as Pass |
| Flood "Within limits" | Per-row Pass / Fail | A text calculated column (Pass / Fail) on each flood results table, printed with the criteria |
| Digirad flood limits | Set by the QC mode cell (O12) | A `mode` choice (Daily QC Results 3000 K, 6 % / 4 %; High Count NEMA 6000 K, 2 % / 1.5 %) |
| Time per projection | 20 M counts (CZT and Digirad) or 32 M over the rate and projections | The same, in the SPECT acquisition table |
| D-SPECT, MyoSPECT ES | Own templates | Spectrum Dynamics D-SPECT layer; MyoSPECT ES with the cardiac CZT models. NM/CT 670 and 870 CZT are not in the list (decision needed) |
| Second video display | Monitor (2) block | `monitor2` page and "Video Display - Right", printed when it was performed |
| Count rate (CZT) | Incident count rate and % error columns, chart | Not built (observed count rate per activity only) |
| Per-rod "Visualized" column (SPECT rods) | Printed per rod | Not printed: the smallest rods visible is the reading |
| 8 mm / background and 8 mm / 25 mm SUV ratios (PET) | Printed | Not calculated (the 8 mm row is recorded); a calculated cell over an unused row cannot print blank |
| PET count rate net trues | Total count rate only | Total counts, randoms and net trues removed; the total count rate is the reading |
| PET SUV limits | In the ACR PET phantom instructions | 25 mm cylinder max SUV above 1.8 and below 2.8, mean background 0.85 to 1.15, 16 mm / 25 mm ratio above 0.7 (ACR PET phantom instructions, Evaluation of SUV Analysis Worksheet) |
| PET activity correction factor | Not judged | `activityFactor` test, 2 to 12 |
| PET across-slice uniformity | Over three blank rows (H20:M22) | Over all slice rows; the uniformity result is the worse of within-slice and across-slice |
| PET V2 slice rows | Two slice magnitudes mixed in one sample | Recorded as is (decision needed) |
| PET image uniformity | Formula refers to AFA (a typo), so the centre ROI is left out | All five ROIs |
| PET sensitivity limits | Siemens and Canon cells read "INSERT ... VALUE" | The GE limits (0.8 to 1.5) for every vendor |

What the printed pages still differ in: since 2.56.1 the uniformity, sensitivity, energy resolution and count rate results print a metric per row and a
detector per column, as the Excel (`transpose`; the GE cardiac CZT module and MBI tables keep a row per detector); the Excel's pasted sample pictures (SMPTE pattern, phantom images) are not extracted: the picture slots are the
`keyImages` blocks ("Images", "Transaxial Images", "Fused Images"), which print the images the physicist attaches; the report prints
"Not performed" rows in the summary for tests that were not done (printed N/A); the Excel's per-section Comments boxes are one-row Comments tables on every page a test reads, printed under the first results table of the section when filled in (`nm/notes.mjs`). The spare "Findings noted" and "Weeks reviewed" columns are gone. PET image co-registration is two tests (gantry alignment answer; PET to CT distance, strict `< pixel size`, replacing the 0.0001 offset).
The 2025 GE workbooks have no System Interlocks section, so those cases mark `interlocks` not performed.

Golden cases (`Fixtures/practice-nm-golden.json`, all passing, built by `tools/build_golden.py`; every case asserts numeric values and statuses and says where it came from): 12 gamma camera cases and 6 PET cases, with at least one Fail in each suite.
Gamma: `nm-gc-01`, `-02` (GE Infinia Hawkeye 4 and NM/CT 850, 2026 workbooks), `-03`, `-04` (GE Hawkeye and NM/CT 850, 2025 workbooks with
the copper series and 10 cm in air), `-05` (Digirad Cardius, template sample), `-06` (GE MyoSPECT cardiac CZT, template sample), `-07`
(GE MBI Discovery NM 750b, template sample), `-08` (D-SPECT, template sample: the uniformity indices, the QC jig, dose calibrator and QC),
`-09` (Siemens, synthetic readings with a 16-point spectrum, expected energy resolution 9.86 %), `-10` (Philips CardioMD, synthetic).
PET (`tools/extract_pet.py`): `nm-pet-01` (GE Discovery ST, the completed 2019 workbook, read cell by cell), `-02` to `-04` (the V2 template's 12 sample slice rows: three, nine and all twelve, `-04` a Fail at 99.9), `-05` (synthetic failing GE case: sensitivity, activity factor, CT numbers, co-registration, SUV), `-06` (synthetic Siemens Biograph, ECAT factor informational).
Gamma `-11`, `-12` are the failing Siemens and CardioMD syntheses. Gamma brand names are tested with "GE HealthCare" and "Spectrum Dynamics Medical" units.
Excel faults met: the GE Cardiac CZT template decays the source with the elapsed time as a fraction of a day against a half-life in hours
(sensitivity 449.04 against 464.9 cps/MBq with the decay done correctly), so that case compares the Pass only; the Digirad template's
"Max Relative Sensitivity" is not the pairwise difference the suite uses, so its case compares the Fail only.
## CT (`ct/`)

One suite for every make and one report template. The Siemens workbook is the base; the other four vendors are override layers by brand
(`GE`, `Canon`, `Philips`, `Fujifilm`; "GE HealthCare", "Canon Medical Systems", "Toshiba" and "Siemens Healthineers" resolve to them, and a test
covers the catalogue's spellings). The report gates on `{unit.brand}`.

**Macro switches.** The five CT templates contain no VBA (olevba finds nothing), so there are no Yes/No macro cells and no capability
fields. What the Excel varies by vendor is done by hidden sheets and typed N/A cells, and by a few formulas and labels:

| Excel | Suite and template |
|---|---|
| GE: Ped Head, Ped Abd and Shielding sheets hidden | Rows left empty are not used, so their tests and tables drop out; the instruction is in the GE layer's note, not in the report |
| Canon: dosimetry measured helically (readings x a fixed factor, CTDIvol = CTDIw) | Not a Canon property: every dosimetry row has a Measurement choice (Axial or Helical); Helical uses reading x 0.00869 x correction factor and CTDIvol = CTDIw |
| Philips: internal alignment light only | Philips layer changes the alignment criteria text |
| GE, Canon, Philips, Fuji dose-reduction labels (noise index, SURE Exposure, IntelliEC, ASiR, mA range) | Layer patches of the three reference-setting column labels on `protocols.recon` |
| Pediatric low contrast `N/A`, high resolution chest `N/A` (Fuji) | A row with no readings is not used: the test judges the rows that have readings |
| Pediatric abdomen dosimetry sheet: "16 or 32 cm" phantom cell (`Ped Abd!Y4`) | A Phantom choice on the body dosimetry setup table (default 32 cm); the pediatric abdomen ACR limit and reference level and the SSDE follow it |

Test sections that the Excel types as Pass/Fail (protocol review, scout, alignment, table travel, artifacts, technologist QC, compliance,
shielding, scatter, dose benchmarking, display visual checks) are native checklist tests (Pass, Fail or N/A per item); an untouched item is
Incomplete, not Pass. The report prints them with the `readings` block. A test the physicist marks Not performed hides its report section.
Each dosimetry sheet (one page per protocol in the Excel) is a setup table and a readings-and-results table per phantom (the suite allows 20
columns per table), with a row per protocol.

Where the CT suite deliberately differs from the Excel. The golden tests replay the Alaska CT workbooks (Siemens, 2025 and 2026), the Cherry
Hill GE Revolution 2021 and Issaquah Philips Big Bore 2022 workbooks, the Canon, Fuji and Siemens template samples, and three synthetic cases:

| Test | Excel behaviour | Suite |
|---|---|---|
| Summary Pass/Fail | Typed by the physicist; nothing links it to the sheets | Calculated from the readings (formula tests) or answered per item (checklists) |
| CT number accuracy | Siemens: Pass/Fail per technique looks at water and air only; GE and Philips judge all five materials at 120 kVp. Teflon was out of range in "Pass" reports | The practice's decision (2026-11-30), following the ACR adult abdomen protocol (ACR CT Accreditation Program: water ±7 HU, polyethylene -107 to -84, acrylic 110 to 135, bone/Teflon 850 to 970, air -1005 to -970 HU): all five materials are judged for the Adult Abdomen technique (120 kVp); the other techniques judge water and air; water at every kVp entered (inclusive limits, as the other tests). Siemens goldens ct-02, ct-03, ct-05 and ct-13 change (polyethylene above -84 HU in the abdomen row) |
| CT number dependency on kVp | Fixed kVp rows per vendor (Siemens 80/100/140, GE 70/80/100/120/140, Philips 90/120/140) | Five rows with the kVp typed; strict `<` limits made inclusive |
| ACR acceptable CT numbers | Typed cells | Printed from the constants the test uses (page cells), not editable |
| Dosimetry difference | Pass is typed even when the sheet shows more than 20 % (Sim reports with leftover pediatric readings; the Siemens template sample) | max(difference) must be at most 20 %; those golden cases expect Fail |
| ACR dose limits | The compliance item "Is the CTDIvol to phantoms within dose limits?" is typed; "Radiation Dose Benchmarking" compares with the ACR reference levels | New test CTDIvol Within ACR Dose Limits against the ACR CT Accreditation Program pass/fail limits (adult head 80, adult abdomen 30, pediatric head 40 mGy; pediatric abdomen 10 mGy on the 32 cm phantom or 20 mGy on the 16 cm phantom; source: ACR accreditation support, "Radiation Dosimetry (CT)"). The 75, 25, 35 and 7.5 (15 for the 16 cm phantom) mGy reference levels are no longer a failure: benchmarking is a typed checklist, with the percent of the reference level printed |
| Dose benchmarking | Result typed by the physicist | Typed Pass/Fail checklist (the earlier suite failed a scanner over the reference level) |
| Beam width | `OR(\|%\| < 30 %, \|mm\| < 3)` on every filled row; unfilled rows show No / Fail | Used rows only; tolerance is the greater of 3 mm and 30 % of N x T (ACR); the result is how far within the limit the worst row is |
| Image thickness, uniformity, distance | Strict `<` limits | Inclusive `<=` limits |
| Distance percent variance | Fraction `1 - actual/measured` printed as a percentage | Same value times 100 |
| Display maximum luminance | Siemens sheet formula tests at least 90 Cd/m2; the Annual Tests text and the GE sheet say 100 | 100 (ACR CT Quality Control Manual 2017, annual display calibration: "maximum brightness should be greater than or equal to 100 cd/m2") |
| Canon dosimetry | Hand-typed `AF19 =AF18*0.00869` and helical CTDIvol on every Canon sheet; the pediatric head uses 0.00875 (centre) and 0.008675 (periphery) | One factor (0.00869) for every Helical row; the pediatric head factors are an Excel fault. The ct-08 pediatric head calculated cells are therefore not asserted |
| Pediatric abdomen effective dose factor | Template 0.015 mSv/mGy-cm (adult value); the 2021 GE workbook used 0.02 | 0.015 as the template. Open: AAPM Report 96 lists a higher factor for a 5 year old; the golden case does not assert it |
| Pitch | Typed pitch; table increment, beam width and effective mAs calculated | Same |
| Protocol names | Six user-defined protocols | Rows 1 to 4 keep the four dosimetry names; rows 5 and 6 are "Protocol 5" and "Protocol 6" with the typed Displayed Protocol Name printed beside them |
| Dose Reduction Techniques, Quality Reference mAs, SAFIRE setting | Text cells | Text columns, vendor labels in the layers |
| Benchmarking AD, DRL and ACR DIR values | Typed | Editable defaults on the benchmarking tables (published tables that change each year; a table cannot hold constant text, and the N/A cells print as empty) |

Report differences from the Excel's 21 printed pages (the report prints about 20). Not reproduced: the ACR Data Sheet check boxes
(geometry, kVp list, dose reduction options are text), the CT number linearity chart (needs the linear attenuation coefficient), the
shielding floor plan picture, the Technologist QC review dates and per-item comments, the Technologist QC test frequency and action-limit
columns (the suite needs a text-only table, which the validator does not allow), the artifact Present? and Description columns (the
description goes in the checklist notes), the Compliance Yes/No answers (a checklist prints Pass or Fail), the three-group summary list (the summary kit prints one list), the 4 by 6 protocol review grid
(24 one-line rows), the ACR Data Sheet protocol rows (mAs calculated, IEC pitch, notification value, name of the person providing the data),
CTAP No. and Phantom Serial No. in the summary panel (they are not unit fields), the italic method notes, and the chart series of the Excel (the displayed benchmarking chart shows this scanner's values against the ACR DIR mean without exam labels,
the luminance curve is points).
Cleanup (engine features): the phantom tables print the Excel's per-row **Pass / Fail** as text (image thickness, uniformity "Within 5 HU", low contrast, spatial resolution,
CT number accuracy and kVp dependency "Within ACR Values", distance, beam width); every Comments box of the Excel's Phantom, QC, Monitor, Compliance and Shielding sheets
is a text entry (the Monitor and Shielding pages have a `comments` table, the other sections are columns of the one-row `comments.sections` table on the "Section Comments" page,
since a page holds at most 10 tables) printed under the section when filled. The low contrast chart and the measured benchmarking chart (Adult / Pediatric, head against
body phantom) are grouped bars with category labels. Chart categories are by position and unused rows are skipped, so a grouped chart is only used where the rows are normally all
filled; the displayed benchmarking chart (eight exams, often partly filled) is left ungrouped for that reason. Empty text cells print as grey bars. Readings that the Excel pre-fills (chamber length 100 mm, correction factor 1,
actual distance 100 mm, SMPTE step values) are column defaults. The unused `smallBodyPhantom` unit field has been removed (a stored value stays readable as a retired key).

## Bone Densitometry (`dexa/`)

One suite, two make layers, two report templates. The GE V5 and Hologic V6 Excel templates have the same three sheets (Summary, Test Results,
Credentials), but their Test Results are different forms: they share only the DEXA Results Summary table (total area, BMC, BMD of a phantom scan) and the
Radiation Scatter Measurements table. So the base suite holds those two pages with a generic informational results test and the scatter test (any other
make), and the **GE** (Lunar) and **Hologic** layers each remove those two tests and add their whole test list in the order of that Excel's summary page
(so the summary and the testing order match). Each layer adds its own pages. A report template may only name pages of one make's resolved suite, so there is
one template per make: `dexa-ge.olympus-template.json` (QA summary, DEXA results, BMD calibration, composition calibration, scatter) and
`dexa-hologic.olympus-template.json` (trend, DEXA results, BMD change, body composition calibration, radiographic uniformity, scatter). Both are titled "DEXA Physics Evaluation",
and "Practice defaults" gives each to its make's units as a make template (D141); a unit of any other make gets Standard.

**Macro switches.** None. Both templates contain no VBA (olevba finds nothing). The only controls are Pass / Fail / N/A drop-downs (typed results), the physicist and instrument
pickers on the Summary sheet (the kit's summary page covers them) and the Hologic "Pass/Fail/N/A" on each control plot. So no capability fields were added and the existing DEXA
reference fields (`scannerType`, `scanModes`, ...) are not read by any test. A control plot or a result the survey did not use is marked N/A (trend rows) or the test Not performed,
and the report hides that section.

**Shielding / scatter survey.** Both templates end with *Radiation Scatter Measurements* (the highest rate in mR/hr at 1 m from the phantom, measured during the daily QC scan, and whether the
operator station is more than 1 m from the scanner). It is the suite's Radiation Scatter Measurements test. The separate "Mammo DEXA Shielding Design Template" (Shielding, marked Do Not Use) is a shielding
design calculation, not a survey, and is not built here.

**Answers have no default.** The QA, calibration, composition, uniformity, body composition and scatter answers start empty: an untouched session is Incomplete, not Pass (a unit test pins it for both makes).

**Golden cases** (`Fixtures/practice-dexa-golden.json`): the data resources hold two completed DEXA workbooks (a GE/Lunar and a Hologic Horizon survey, both 2021, in the state registration form that predates the current
templates) and no completed workbooks or PDFs of the V5/V6 templates, so the cases are those two reports plus the sample values stored in the templates and their previous versions: `dexa-ge-01` (GE V5 sample, same in V3/V4; its 25.3 mR/hr scatter rate is a template placeholder, not a measurement), `dexa-ge-02` (completed GE/Lunar),
`dexa-ge-03` (GE V1 sample: scatter only), `dexa-hologic-01` (completed Hologic Horizon), `dexa-hologic-02` (Hologic V6 sample: scatter only; same in V4/V5). Three cases are marked SYNTHETIC (one real case with one reading changed, to exercise a Fail): `dexa-ge-04` (a chamber 0.040 g/cm² from its expected BMD), `dexa-ge-05` (a Lunar iDXA with the operator station within 2 m), `dexa-hologic-03` (a phantom BMD 2.48 % above the reference mean).
The old Illinois form reports the Lunar tissue results as fractions (0.615 fat) and has no limits: they are entered x100 against the V5 limits.
The V6 template holds no trend readings and no DEXA results, so those tests are not compared in `dexa-hologic-02`. **Open:** no completed V5 or V6 report exists in the data resources; the DEXA suite stays unverified against current real reports until one is collected.

### Limits the suite adds (not in the Excel) and where they come from

| Limit | Source |
|---|---|
| Hologic BMD change: phantom BMD within ±1.5 % of the **reference mean** of the BMD control plot (`trendLimit`) | Hologic's own control-plot tolerance, printed on the same sheet (`Test Results!U3 "< ±1.5%"`, `U4 = IF(ABS((K4-P4)/P4)>0.015,"Fail","Pass")`, where P4 is the reference mean) and on the practice's 2021 Hologic form; ANZBMS DXA guide appendix 7 ("within the manufacturer's limits of ± 1.5% of mean BMD"). The change from the plot mean (the Excel's "baseline", cell A19) is still printed beside it |
| Hologic trend: plot mean within ±1.5 % of the reference mean | Same limit, applied to each control plot (BMD, BMC, Area) |
| GE DEXA Results: the BMD of each calibration block chamber (High, Medium, Low) within 0.030 g/cm² of its expected value (`geChamberTolerance`; nominal expected 1.500, 1.000, 0.500 g/cm² in `chamberHigh`, `chamberMedium`, `chamberLow`) | GE Lunar enCORE user manual, Daily Quality Assurance, "Precision and Accuracy": "the BMD for each chamber is measured and checked that it is within 0.030 g/cm2 of its expected value" (expected values approximately 0.500, 1.000 and 1.500 g/cm²). Verified in a web copy of the manual (pdfcoffee.com "enCORE PDF"; the revision of that copy is not stated; the v17 manual lists the same QA sections). The suite replaces the earlier ±1.5 % deviation, which is a Hologic convention (a Medium-chamber deviation of 2 % passes GE QA) |
| Operator station distance: 1 m (Prodigy and other GE models, Hologic), 2 m (GE Lunar iDXA layer) | GE Lunar enCORE user manual (v17 copy), Safety, Operator Safety: Prodigy "at least 3 feet (1 meter) away from the center of the scanner"; iDXA "at least 6 feet (2 meters)" |

### Where the DEXA suite differs from the Excel

| Item | Excel behaviour | Suite |
|---|---|---|
| Summary Pass / Fail for DEXA Results Summary (GE), BMD Change (Hologic) | Typed Pass; no criterion in the template | GE: each calibration chamber within 0.030 g/cm² of its expected BMD (the worst deviation is the result; the phantom scan values and the Medium chamber deviation % are recorded); Hologic: BMD vs. the reference mean within ±1.5 %. Both are the suite's, not the Excel's (see the limits table). The Hologic DEXA Results Summary row is informational (total BMD) |
| Hologic trend | The `< ±1.5%` column is computed but the summary Trend row uses only the typed Pass / Fail (`AE4:AI6`), so a plot 5 % off can pass | A plot fails when it is marked Fail or its plot mean differs from the reference mean by more than 1.5 %; N/A rows are left out. The CV is recorded, not judged (no vendor CV limit is in the template) |
| Hologic BMD change vs. baseline (V5) | The V5 "previous" is the hard-coded 0.888 in the formula; the baseline reads the BMD plot mean | "Previous" is a reading; the plot-mean baseline is printed as in V6 and the test judges the reference mean |
| Composition calibration (GE) | QC result typed; limits and mean printed | Fails when a mean is outside its lower/upper limits or the result is Fail |
| BMD calibration, QA summary, body composition calibration, radiographic uniformity | Typed Pass / Fail (the system's own QC result); the GE QA summary (`S19`), BMD calibration (`S21`) and composition (`S22`) summaries fail on any N/A (`IF(AND(O4="Pass",...),"Pass","Fail")`) | Answers per row (Pass, Fail, N/A); any Fail fails the test and an N/A is allowed (the suite lets a check that the unit does not have be N/A); the Mean and COV numbers are recorded |
| Scatter | Typed Pass; no limit on the rate (the GE sample reads 25.3 mR/hr and passes) | Fails when the operator station is within the operator distance (1 m; 2 m for a Lunar iDXA). The rate (measured at 1 m from the phantom) is recorded, not judged: GE publishes no operator-position scatter limit (only leakage < 0.4 mR/hr at 1 m, and an example of 0.18 mR/hr at 2 m for the iDXA) and Hologic's is a different distance (scatter < 0.01 mGy/h, about 1.1 mR/h, at 2 m from the centre of the beam or table, MAN-11124 section 4). **Open:** the physicist may set a site limit |
| "Starup Status" | Typo | "Startup Status" |
| Percentages | Stored as fractions formatted as % | Entered in % (0.95, not 0.0095) |
| Trend and calibration "< ±1.5%" / Pass columns | Text Pass / Fail | The trend table prints the calculated difference in %; Pass / Fail is the typed answer |

Cleanup: the choice-only tables (GE QA summary, Hologic body composition calibration) no longer carry a spare "Findings noted" column, and the Hologic trend table prints the Excel's "< ±1.5 %" column as a Pass / Fail text ("Within Limit"). Neither Test Results sheet has a Comments box (only the Summary, which the kit prints).

Gaps against the Excel: the Summary sheet's Unfors serial numbers come from the instruments list. Since 2.51.4 the sections print their tables only (no Test / Result / Limits / Status table, as the Excel), and the GE COV entered beside BMD High prints as one merged cell over the Medium and Low rows (`mergeBlanks`).
## Cabinet X-ray (`cabinet/`)

The three Excel templates have no macros and no Data Entry sheet: the only switches are hand-made. The Brevera template hides the tube
conditioning rows and the Phantom & Uniformity sheet and adds a gain calibration; the baggage scanner template has no conditioning, phantom or
uniformity sheets, fewer indicator lights and different survey settings. Baggage scanners come from many makes, so they are not a make layer.

| Excel difference | Reference field / layer | Effect |
|---|---|---|
| Baggage scanner template | Cabinet use (`cabinetUse`, existing) = Baggage / parcel inspection | Tube conditioning, ACR wax phantom (3 tests) and uniformity are Not performed; the report prints the baggage survey setup (kV, mA, background) and picture. Leave the other lights N/A by hand (a baggage scanner has Power, X-Ray On, Stop) |
| Brevera template | Make Hologic, model Brevera (suite layer) | Tube conditioning, ACR wax phantom and uniformity are Not performed (N/A, as the Excel summary); the Gain Calibration test is added; the report prints the Brevera picture and Gain Calibration |
| Faxitron BioVision (V6) | base | Nothing to switch; the Faxitron picture prints when Cabinet use is not Baggage and the model is not a Brevera |

Set **Cabinet use** on every cabinet model: with it blank the baggage switch cannot be evaluated, so the conditioning, phantom and uniformity
tests are kept with a notice and the report prints both the specimen and the baggage picture. The existing conveyor, interlocks, tunnel opening
and beam views fields are not used: none of the templates tests them (see the gaps below).

### Where the cabinet suite differs from the Excel

No completed cabinet, specimen or baggage reports exist in the data resources, so the golden cases are the sample data saved in the
templates (V6 Faxitron, V3 2023 Faxitron, Brevera V1, Baggage V1), an untouched case (`cab-09-untouched`: every answer left alone is Incomplete, never Pass) and five synthetic cases (`cab-05` to `cab-08`, `cab-10`) for the failing side. Layers and switches match by brand (`{unit.brand}`).

| Item | Excel behaviour | Suite |
|---|---|---|
| Every Pass / Fail on the summary and on the pages | Typed by hand | Worked out: any Fail answer fails the test; phantom and survey limits are computed |
| Radiation survey | One typed reading per location, two typed criteria (< 0.3 mR/hr at 5 cm, < 0.1 mR/hr at 10 cm) | Each location has a distance (5 or 10 cm, default 5); the result is the highest reading as a percentage of its limit (≤ 100 %). 21 CFR 1020.40 allows 0.5 mR in an hour at 5 cm; the practice's 0.3 and 0.1 are kept |
| ACR wax phantom | Three typed Pass cells; SNR and the two % differences computed | The three criteria are three tests (Mean % difference ≤ 5, SNR % difference ≤ 10, average SNR ≥ 50), so the summary lists three rows where the Excel lists one |
| System Cleaning / Maintenance | One summary row, "System Cleaning" | Two tests (cleaning, maintenance), so two summary rows |
| Gain Calibration (Brevera) | A Result cell on the Cleaning sheet that the summary does not list | A test, listed on the summary |
| Indicator lights | Rows deleted or N/A per template | Two tables: Power, X-Ray On and Stop (every cabinet); Standby, Door Open, Ready, X-Ray and Error (not a baggage scanner, where they are not counted). The physicist sets N/A for lights the unit lacks (the report prints the N/A rows, as the Brevera Excel does). Every answer starts empty: an untouched answer is Incomplete, not Pass |
| Brevera layer | Matched on make and model | Matched on brand (`{unit.brand}` = Hologic), the same field the report uses |
| Report statement | The Excel's cover wording | "... recommendations from the manufacturer's technical manual" (cabinet wording, passed to the shared front page) |
| Baggage survey picture | Readings typed over the picture | The picture's printed "0.02" values are blanked; readings are in the table below it (likewise the Faxitron and Brevera pictures, whose readings were text boxes) |
| Survey meter and background | Typed on the survey sheet | The Survey meter is a text column; the Excel's meter is also an instrument on the summary |

Cleanup: the cleaning, maintenance, lights, uniformity and gain tables are choice-only (no spare "Findings noted" column); the cleaning section has its Comments box (a one-row `cleaning.comments` text table); the phantom ROIs and the survey rows print a per-row Pass / Fail as text (the survey also prints its criterion, 0.3 or 0.1 mR/hr); the Excel has no survey Comments box.

Gaps against the Excel: per-section results tables are left off
the cleaning, lights and conditioning sections so the page matches the Excel's; 21 CFR 1020.40 interlock, warning-label and conveyor checks are not in any
of the three templates, so the suite has no such tests (the conveyor and interlocks reference fields exist for when they are added); layers match a
make and model only, so a layer for Brevera is a layer and a baggage scanner uses the Cabinet use field.
## Dental (`dental/`)

Three suites (`dental-intraoral`, `dental-panoramic`, `dental-cbct`) and three report templates (all titled "Dental Physics Evaluation"). Each is built from the
practice's own forms for that modality; nothing is shared between them except the report kit.

- **Intraoral** (`build-suites.mjs`, `build-report.mjs`): the Dexcowin V2, KaVo V1 and MidmarkProgeny V1 generator workbooks. They are intraoral-style forms (the Radiographic
  portable workbook cut down to the generator tests, with the AEC, ESE, collimator and kVp-vs-mR/mAs sheets hidden) and differ only in default stations and sample data.
- **Panoramic** (`build-panoramic.mjs`, `build-report-panoramic.mjs`): the Alaska "Dental Unit Evaluation" form (`Past Reports/Panorex-24.pdf`), the only panoramic form in the
  data: a state-regulation checklist and a table of exposure settings (kVp, mA, time, entrance exposure). The practice's decision (2026-11-30) adds, mirroring the intraoral suite:
  kVp accuracy and reproducibility, timer accuracy and reproducibility (seconds; accuracy only when `{unit.selectableTimer}`), HVL, exposure reproducibility, and the patient dose as
  recorded values (the DAP (KAP) the unit displays, not applied when `kapMeter` is None, and the exposure at the secondary slit). The suite has 10 tests. No panoramic completed report has these readings.
- **CBCT** (`build-cbct.mjs`, `build-report-cbct.mjs`): the Carestream CS 8100 3D workbook (`Pac Endo CBCT Nordstrom Tower 6_22_2020.xlsx`) and the iCAT FLX workbook
  (`SMG 600 Broadway Suite 460 5_7_2019.xlsx`). Manufacturer tests are gated by `{unit.brand}` (the Carestream image-quality tests, the iCAT CT-number, uniformity and artifact tests),
  so one template and one suite serve every make and validate for each. Tests that the workbook does not have show as Not performed on the summary.
- `hvl.mjs` holds the 21 CFR 1020.30(m)(1) Table 1 minimum HVL (checked against the Cornell LII copy of the eCFR; ecfr.gov itself blocks automated fetches). The dental
  (intraoral) column is 1.5 mm Al up to 70 kVp, then 2.1 at 71, 2.3 at 80, 2.5 at 90, 2.7 at 100, 3.0 at 110, 3.2 at 120, 3.5 at 130, 3.8 at 140 and 4.1 at 150; a kVp between rows is
  interpolated (the regulation allows it). The CBCT suite uses the "other systems made on or after 10 June 2006" column (2.9 mm Al at 80 kV).

The Excel macro (`HideSections`, on the Data Entry sheet) hides intraoral rows by Yes/No cells:

| Excel Data Entry cell | Reference field | Tests that become N/A when No | Report sections hidden |
|---|---|---|---|
| N9 Wall AEC? / N10 Table AEC? | none (dental units have no AEC; the sheet is hidden in all three templates) | no AEC tests are built | none |
| N11 Small focal spot? | none (leave the small focal spot rows empty) | none | none |
| N12 Linearity (mAs) control? | Selectable mAs (`selectableMas`) | Exposure Linearity | Exposure Linearity (table and chart) |
| N13 Timer control? | Selectable exposure time (`selectableTimer`) | Timer Accuracy | The timer heading and chart become "Timer Reproducibility" with the four readings only |

`maMode` is not used for linearity: a fixed-mA handheld (NOMAD Pro) steps the mAs by time, and the Excel still tests linearity on it. Make layers (`Dexcowin`, `Progeny` and `Midmark`,
which both name the Preva) patch the default stations and linearity steps; the Dexcowin layer also patches the kVp accuracy limit (below). KaVo is the base.

### Where the dental suites differ from the Excel and the forms

Intraoral:

| Item | Excel behaviour | Suite |
|---|---|---|
| kVp accuracy | One-sided (`AE<=0.05`): a -7 % error passes; Reproducibility and Accuracy summary rows are one AND of every row | Each row's absolute error within the printed limit: 10 % in the base (KaVo and MidmarkProgeny print "Error ≤ 10%"), 5 % in the Dexcowin layer (its template prints 5 %). Where a template's printed limit and its hand-edited formula disagree (the formula tests 5 %), the printed limit wins |
| kVp reproducibility | Same AND | COV of the four exposures at station 2 at most 5 % |
| Timer accuracy | `ABS(AE>0.1)` is the absolute value of a comparison: only a positive error over 10 % fails | Absolute error ≤ 10 % at every station |
| Timer reproducibility | COV compared with 0.1 although the page prints "COV ≤ 5%" | COV ≤ 5 % |
| Timer Accuracy N/A | Gated on the Linearity (mAs) flag, N12 | Gated on Selectable exposure time |
| Exposure Variability | Typed "Pass" | Checklist answered by the physicist; an unanswered row is Incomplete |
| HVL pass criteria | Strict `>` against a template table (60 kV 1.3, 70 kV 1.8, 80 kV 2.3, 100 kV 2.7, 120 kV 3.2 mm Al); the 1.3 and 1.8 are below the regulation | 21 CFR 1020.30(m)(1) Table 1, dental (intraoral) column, `≥`, interpolated between rows (60 kV 1.5, 70 kV 1.5, 80 kV 2.3, 100 kV 2.7, 120 kV 3.2). The test reports the margin above the minimum |
| kVp vs. mR/mAs | Typed "Pass"; sheet hidden; the fit is undefined when the four stations share one kV | Not built |
| Linearity rows | mR column links to station mR cells and mAs to mA × time | Entered directly |
| Exposure reproducibility mAs and kVp | Calculated from the technique cells | mAs entered (page cell); the kVp is not repeated |
| Wall / Table AEC, light field, alignment, brightness, ESE rows | Typed or gated "N/A" | Not listed: no such tests for dental units (the 2015 Swedish form's bitewing ESE against NCRP 172 DRLs is not in the three templates) |
| Credentials page | Hidden in KaVo and Midmark | Always printed (shared kit) |
| Comments boxes | A box after the kVp, timer, HVL and exposure reproducibility sections and after linearity ("None" printed when empty) | A one-row text table per section (`technique.commentsKvp`, `commentsTime`, `commentsHvl`, `commentsRepro`, `linearity.comments`); the box prints only when filled |
| Per-row Pass / Fail | Typed beside each row | Printed as text beside the kVp, timer and HVL rows (the same limits as the tests: the Dexcowin layer patches the kVp column to 5 %). The Excel's exposure variability check is a Pass / Fail answer; its spare "Findings noted" column is gone |

Panoramic (Alaska form):

| Item | Form behaviour | Suite |
|---|---|---|
| Checklist items (2)(A), (3) to (11) | Yes / No / N/A written by hand | A choice table; the test counts the "No" answers (limit 0). An unanswered item is Incomplete |
| Total filtration | Judged against the unit's kVp | A choice (above 70 kVp at least 2.5 mm Al, 70 kVp and below at least 1.5 mm Al) recorded with the checklist |
| Exposure values | Setting, kVp, mA, time and EAK written by hand | A table; the test is Recorded (the form has no limit) and reports the highest EAK |
| kVp, timer, HVL, exposure reproducibility, patient dose | Not on the form | Added by the practice's decision (2026-11-30), as the intraoral tests: kVp error ≤ 10 % and COV ≤ 5 %, timer error ≤ 10 % and COV ≤ 5 % (accuracy only for a selectable time), exposure reproducibility COV ≤ 5 %; HVL against the **other x-ray systems** column of 21 CFR 1020.30(m)(1) Table 1 (the dental intraoral column, 2.3 mm Al at 80 kV, does not apply to panoramic units; 2.9 mm Al at 80 kV), interpolated; patient dose is recorded only (DAP (KAP) displayed; exposure at the secondary slit), no limit |
| Exposure linearity | Not on the form | Not built (not requested) |

CBCT (Carestream and iCAT workbooks):

| Item | Workbook behaviour | Suite |
|---|---|---|
| kVp accuracy (CS 8100 3D) | Manufacturer range 76 to 84 kV at 80 kV | Mean within ± 5 % of the nominal (the same 76 to 84 kV) |
| kVp reproducibility | COV ≤ 1 % printed | COV ≤ 1 % |
| HVL | Compared with 2.3 mm Al at 80 kV (the intraoral column) | 21 CFR 1020.30(m)(1) "other systems" column: 2.9 mm Al at 80 kV. The CS 8100 sample (4.29 mm Al measured) passes either way; a 2.5 mm Al HVL passes the workbook and fails the regulation |
| CTDIw | Computed, no criterion | Recorded: (2/3 × 12 o'clock + 1/3 × isocenter) × 0.0087 mGy/mR |
| CTDIw year-to-year change | CS 8100 workbook has none printed; the iCAT workbook prints 10 % | ≤ 10 % |
| Acquisition display | Luminance deviation < 15 % and a visual checklist | Same, two tests |
| Dose at the receptor | Average < 12 mGy; COV ≤ 5 % | Same, two tests |
| SNR, homogeneity, contrast, resolution, position aid, distance | CS 8100 criteria printed beside each | The printed limits (SNR ≥ 10, homogeneity ≤ 0.1, contrast ≥ 3, resolution at 0.1 ≥ 1 lp/mm, position aid 10 ± 5 mm, distance within ± 2.5 %) |
| iCAT resolution | Observed group against last year, no absolute criterion | Not lower than last year |
| iCAT CT-number accuracy, uniformity | Typed Pass although the sample numbers fall outside the ACR ranges, and the workbook states the ACR criteria do not apply | Physicist's judgement (a Pass / Fail answer; unanswered is Incomplete). The ACR reference ranges and the variance from center are printed for guidance, with the amount outside the range; no limit is imposed |
| iCAT artifacts | Typed answers | A choice table; any Fail answer fails the test |

Golden cases: `Fixtures/practice-dental-golden.json`, 23 cases, each with a note on where it came from. Real: `dental-dex-2025` (completed Dexcowin Cocoon report), `dental-kavo-sample` and
`dental-midmark-sample` (the sample readings saved in the KaVo V1 and MidmarkProgeny V1 templates), `dental-nomad-2026` (completed NOMAD Pro report, timer not selectable),
`dental-pano-alaska-2024` (the Alaska panoramic form), `dental-cbct-cs8100-2020` and `dental-cbct-icat-flx-2019` (the completed workbooks). Synthetic: eight intraoral cases (failures and limit edges)
(kVp -12 %, -7 % at the 10 % and 5 % limits, timer -12 % and COV 8 %, HVL 1.40 at 60 kV, an interpolated HVL at 70.5 kV, linearity 20 % high), a dead-man switch that fails, a CBCT
with every limit missed, an iCAT with a lower resolution group, an artifact and failed CT numbers, and one untouched case per panoramic and CBCT suite (every answer left alone is Incomplete). Not used: the 2025 NOMAD report
(an older layout with a mistyped 50.87 kV reading) and the 2015 to 2020 Swedish Health Services workbooks (a different form: ±10 % kV, linearity ratio and a bitewing ESE). `tools/extend-golden.py`
extends the fixture (idempotent); `tools/extract-golden.py` rebuilds the original cases.

Cleanup: the panoramic kVp, timer and HVL tables print per-row Pass / Fail as the intraoral ones do; the checklist, filtration, program, CBCT visual, collimation, artifact and judgement tables are
choice or text only (no spare "Findings noted" column). The panoramic and CBCT forms have no Comments boxes (they are not Excel templates).

Gaps: the panoramic kV, timer, HVL, reproducibility and dose tests have no completed report: their golden cases are synthetic (`dental-pano-syn-pass`, `-limits-missed`, `-fixed-time`, derived from the real Alaska case); 21 CFR 1020.31 (radiographic) and 1020.33 (CT) are not tested beyond the HVL.

## Stereotactic breast biopsy (`stereo/`)

One suite, `stereo.olympus-suite.json`, for the three Excel templates. The base is the Hologic Affirm upright (the superset of the Hologic
pages) plus the GE-only tests and pages, each GE test gated with `when` on the make. Three layers sit on top:

- `Hologic` (make): drops the GE tests and the GE input pages.
- `Hologic` / `Affirm Prone Biopsy System` (model): the prone kVp stations (6), HVL, resolution, AEC CNR factors, the Ag filter default on the BEE page and the artifact defaults.
- `GE HealthCare` (make): drops the Hologic-only tests and pages (AEC, BEE and AGD, technologist QC, artifact and localization), and swaps the kVp, HVL and resolution stations, limits and collimation SID to the GE sheet's.

Why layers and not three suites: the three templates share the assembly, collimation, resolution, kVp, HVL, uniformity, phantom
and QC logic (about 40 of 71 tests); only the station tables, a few limits and the GE dose method differ. A suite can have at most 20 input
pages, so the GE pages are merged (flat field, artifact, BEE and AGD, needle holder and localization each one page with several tables). The
template is checked against the base suite, so every page and test it prints exists there; blocks for GE or Hologic-only sections are gated
with `performed(...)` and `{unit.make}`.

Capability fields (new, `Models/ReferenceModelFields.cs`, Stereotactic only). The three templates have no VBA switches beyond the
Yes/No cells on Data Entry, listed here:

| Excel Data Entry cell | Reference field | Tests that become N/A when No | Report sections hidden |
|---|---|---|---|
| AS11 CEDM option | Contrast-enhanced (CEDM/CESM) biopsy (`stxCedm`) | the eight CEDM tests | CEDM BEE and AGD page; CEDM rows of artifact |
| Tomosynthesis option (AS-block, same sheet) | Tomosynthesis-guided biopsy (`stxDbt`) | the tomosynthesis resolution, DCF, AGD, BEE, AEC and phantom tests | Tomosynthesis BEE page and phantom column |
| AS10 DICOM printer | DICOM printer in use (`stxPrinter`) | Hardcopy output quality (technologist QC) | its QC row prints Not performed |
| AS12 to AS17, J6/Q6, J7/Q7 | — | informational labels (site and unit text, previous-data headers); not tests | — |
| VBA `BILINTERP`, `PrepWorkbook`, `PrepHeaders` | — | the interpolation is replaced (below); the other two only format the workbook | — |

Where the suite deliberately differs from the Excel:

| Test | Excel behaviour | Suite |
|---|---|---|
| Dose conversion factor (all four tables) | VBA `BILINTERP` resizes by the column count (`Resize(nCol-1)` resizes rows), so the kVp bracket is searched in the wrong range (reproduced: 275.2, 254.88, 803.5 in the V10 sample) | True bilinear value (linear in HVL, then kVp) of the published tables, as calculated page cells shared with the Mammography suite (`mammo/dcf.mjs`, `mammo/dcf-hologic.json`); the cubic fit used earlier is gone. A kVp or HVL outside the table gives Incomplete. The golden case `stx-upright-01-dcf` expects 266.00 / 252.84 / 805.00 (Excel 266.16 / 252.73 / 805.25), `stx-synth-01` checks off-centre points independently |
| DCF table typos | Table entries off by a digit (e.g. Al 0.35 mm at 48 kV is 279) | Corrected to 280 (one verified entry); the stereo tables are copied from `mammo/dcf-hologic.json` |
| Prone: field to image receptor | The V1 formulas point at the wrong cells and always read 0.0 mm | Computed from the measured deviations; the golden case skips this test |
| Prone: AGD W/Ag | Uses the wrong table | Table by the chosen filter |
| kVp accuracy | One-sided error | \|error\| ≤ 5 % |
| Displayed AGD limit | Upright V10 25 %; Prone V1 20 %; GE `AJ300` formula 20 % (printed 25 %): an Excel fault | Upright 25 %, Prone layer 20 %, GE 25 % for AGD and ESE (GE QC limit; the practice's decision 2026-11-30, as the GE mammography layer); absolute error |
| Phantom image quality | Upright V10 types Pass; Prone V1 tests 5/4/4 (2D) and 4/3/3 (DBT, inclusive); no template has a Mini limit | Mammo phantom 5/4/4 and 4/3/3 (Prone template, Hologic MAN-03706 Rev 011 Table 28); Mini phantom 3/3/2.5 from ACR Stereotactic Breast Biopsy QC Manual Table 3 (these match the ACR table). The phantom type is a per-session choice (Mini or Mammo) with no default |
| GE receptor alignment | Fails when the chest-wall measured deviation is negative (`IF(T393<0,"Fail")`); first edge compares `ABS(T386)>0.2` (typo) | GE layer fails a negative chest-wall deviation (the test returns 100, golden `stx-ge-02`); every edge 2 % of SID |
| BEE reproducibility (`beeRepro`) | Same formula as `aecRepro` (duplicated in the Excel) | Kept as two tests with the same formula |
| Resolution | 7.05 / 3.05 / 5.05 limits | `> 7`, `> 3`, `> 5` lp/mm (strict limits, as the mammography suite now does) |
| HVL | kVp/100 + 0.03 mm Al (the + 0.03 is the manufacturer / ACR figure, the regulation is kVp/100) | Kept as in the Excel |
| Checklists | The Excel's cells are blank | No default answers (assembly, collimation window, technologist QC, artifacts, GE maps and needle checks, phantom type); the golden cases enter the answers (Pass; Mini phantom) |
| `stx-upright-02` | Partial sample | The dose-test skip is an extraction gap (V5 sheet lays the tomosynthesis phantom block out differently), not a suite fault |

Since 2.51.4 the test summary fits on one page (compact summary rows). Gaps against the Excel: the unit assembly and artifact sections have a one-row Comments table printed under them (the Phantom sheets' comments are the Comments column of their tables);
since 2.56.1 the tables print readings at their decimals (`readingDecimals`; collimation measurements at 0.1 mm, as the Excel's formats); the sample report is 17 pages (upright) against the Excel's 14 because the
equipment page and the summary break differently. The golden cases replay the V10 upright and V1 prone completed reports, the GE V3 sample and a V5 upright
(partial expectations). The DCF-dependent tests are checked in a second upright case against independently computed values, not the Excel's cached ones.
