# Worked example: an X-ray room test suite from a survey spreadsheet

This folder shows, step by step, how the radiographic room survey spreadsheet became the
**X-Ray (Room)** test suite in Olympus. Use it as a pattern when you convert another
spreadsheet or paper form into a suite.

| File | What it is |
|---|---|
| `README.md` | This guide. |
| `xray-room.olympus-suite.json` | The suite file. Import it on the Test Suites page (step 9). |
| `build-suite.mjs` | The script that writes the suite file. Edit the data in it and run it again to change the suite. |
| `Tests/Olympus_2.Tests/Suites/XRayRoomExampleSuiteTests.cs` | The unit test that reads the file, validates it and runs it with demonstration values. |

The result: **53 tests** in 8 groups, **13 input pages**, 3 suite constants and 3 make
override layers.

---

## Step 1. Read the spreadsheet

Look at each tab and write down three things for every cell: is it typed in, looked up or
calculated? The spreadsheet used a colour rule:

| Spreadsheet colour | Meaning | Becomes in Olympus |
|---|---|---|
| White | The tester types a value | A **reading** column or page cell (white on the input page) |
| Blue | Fed from a reference table or another tab | A column **default**, a **suite constant**, a **unit attribute**, or a formula that reads another page |
| Gray | Calculated | A **calculated** column or cell, or the **formula** of a test |

The tabs and what each one holds:

| Tab | Parts |
|---|---|
| X-Ray Tube Tests | 20 exposures free in air (kVp, mAs, time, air kerma, HVL), backup timer, the 21 CFR 1020.30 HVL chart, 8 results |
| Collimation, Lightfield and PBL | SID, lightfield intensity, edge alignment, BB tool, PBL, 9 results |
| Automatic Exposure Control | Table and wall cells, tolerance by brand, LGM matching (CR only) |
| Radiation Output and Tube Health | Output profile 40–140 kVp, polynomial fit, comparison band, tube health |
| Estimated Skin Exposure | Adult (31 views), pediatric and infant technique charts, size factors, anatomic fractions |
| Leakage and Scatter | Leakage at 5 positions, scatter at 10 locations, meter constancy, room diagram |
| Reference Information | Point of contact, unit, dosimetry equipment, surveyors, scoring notation, standards |
| Summary | Results of all tests, QAP testing, corrective actions, sign-off |

## Step 2. Decide what the suite does

Write the decisions down before you build. These were the answers for this suite:

| Question | Decision |
|---|---|
| What happens to the sample tests already in the X-Ray (Room) suite? | Replaced. Old ids that match stay linked through **previous ids** (step 6). |
| Which tabs go in? | All of them. |
| MLS / DNMLS / Marginal / Pass w/ Conditions? | Results are Pass/Fail against the national limit only. Local standards go in each test's walkthrough notes. |
| Blank limits? | Regulation values (21 CFR 1020.30/31, AAPM), marked "Check:" in the walkthrough. |
| HVL chart column (before or after June 2006)? | Chosen from a new unit field, **Manufacture date**. |
| AEC tolerance by brand? | Make **override layers** (Siemens 6 %, GE 10 %, Philips 10 %; AGFA and others use the base 20 %). |
| mGy or mR? | Enter air kerma in mGy. Exposure in mR is calculated (1 mR = 0.00877 mGy). |
| Output fit? | Polynomial of degree 1 to 4, as the spreadsheet. |
| Tube health band? | The mean of the other units of the same make and model (**fleet value**). Recorded only. |
| ESE charts? | Full calculation per view. |

## Step 3. Map every part to an Olympus concept

Not everything belongs in the suite. The app already keeps some of it elsewhere.

| Spreadsheet part | Where it goes |
|---|---|
| Measurements and their calculations | Input pages (tables and cells) |
| Each result row of an "Analysis" block | One suite test |
| Point of contact, base information | The site record and its site contacts |
| Rad unit information (make, model, serial, room, CR reader) | The unit record and its reference model |
| Dosimetry equipment and survey meter (ECN, serials, calibration dates) | The **Test Equipment** tab of the testing dialog |
| Surveyor information | The signature on the test session |
| Scoring notation | Result statuses: Pass, Fail, Incomplete, Not performed, Recorded |
| Reference standards | Resources page, X-Ray tab |
| Corrective action summary | Follow-ups (one per failed test) |
| Summary page layout | The test report template (report designer); not part of this example |
| Room diagram | A step image on the scatter walkthrough, and the Images tab of a session |

## Step 4. Add what the app could not do yet

Three parts of the spreadsheet needed something the formula language did not have. They
were added to the app in the same branch:

| Need | Added | How a formula uses it |
|---|---|---|
| HVL chart by manufacture date | **Manufacture Date** on Add/Edit Unit (`Units.ManufactureDate`) | `{unit.manufactureDate}`, a number yyyymmdd |
| Polynomial output fit (LINEST in the spreadsheet) | `polyval`, `polyrsq`, `polycoef` | `polyval({xs}, {ys}, 2, 85)` is the quadratic fit at 85 |
| Output band from other units of the same model | Fleet values | `{fleet.output80.mean}` (also `.min`, `.max`, `.count`) |

The mock-up named the fit function `polyfit`. The app has three number functions instead,
so a formula never has to pick an item out of a list.

## Step 5. Build the input pages

An input page is the screen the physicist types into. The 13 pages:

| Page id | Name | Read by |
|---|---|---|
| `setup` | System setup | ESE charts, output at 40 in |
| `tube` | Measurements conducted free in air | Tube tests, output tests, fit, ESE charts |
| `collimation` | Collimation, lightfield and PBL | Collimation tests |
| `aec` | AEC cell testing | AEC tests |
| `lgm` | LGM matching (CR only) | `lgmMatching` (owned) |
| `output` | Tube output fitting curve | Fit, ESE charts |
| `eseAdult`, `esePeds`, `eseInfant` | Technique charts | The chart test of the same id (owned) |
| `meter` | Survey meter constancy check | `meterConstancy` |
| `leakage` | Leakage test | `leakage` (owned) |
| `scatter` | Scatter test | Scatter tests |
| `qap` | QAP testing | The 10 QAP tests |

Rules the validator enforced, and how this suite follows them:

1. **A page cell takes no default and no choice.** A yes/no question ("System has AEC?")
   or a value with a usual setting goes in a **one-row table** with a choice column, next to
   readings of the same subject. Example: table `backup` on page `tube` holds
   *System has AEC?*, mA, cutoff time and the calculated mAs.
2. **Every table needs at least one reading column** (S415). That is why the yes/no
   choices are not in a table of their own.
3. **A page owned by one test can't be read by another test** (F221). The fit page is read
   by the fit test and all three ESE charts, so it is a shared page.
4. **A row counts only when it has a reading that is not its default** ("used row"). The
   kVp, mAs and time of each exposure are defaults (blue). The row counts once the measured
   values are entered. A formula that reads one cell (`{…kvSweep.out40.5}`) of a row with
   no readings is Incomplete with "Row 5 … has no readings entered".
5. **A choice is read by row number** (`{data.tube.backup.hasAec.1} = "Yes"`), with or
   without readings in that row.
6. **The app calculates only what a test reads.** A calculated column or cell that no test
   formula reads (directly or through another calculated item) stays blank in the testing
   dialog. `count(...)` does not count as reading values. That is why:
   - the ESE chart tests record the highest ESE (`max(...)`), which makes the app calculate
     the ESE columns;
   - the fit type is a number the physicist enters (1 to 4, the spreadsheet default is 2),
     not a choice with display-only coefficient cells;
   - the LGM % change columns, the scatter total column and the mR column of the mAs-step
     and repeat tables were left out.

   The check test fails when a calculated item stays blank, so this can't come back unseen.
7. **Keep the number of entry boxes down.** Each entry box costs time when the testing
   dialog opens. A first version of this suite froze the dialog for over 30 s (see step 10).
   So:
   - reference data that the physicist does not change (thickness and size factors of the
     ESE charts) is a calculated column that looks the value up by row,
     `cases(23 "if" {row.n} = 1, 30 "if" {row.n} = 2, …)`, not an entry column with defaults;
   - the scatter table is an **open** table (rows appear as you fill them, up to 20) with a
     *Tube orientation* choice, not 20 fixed rows. An open table takes no row label and no
     defaults;
   - columns with no values and no reader (the ESE lower and upper limits) are left out
     until there is something to put in them.

The 20-row exposure table of the spreadsheet became **three tables**, so each test reads
exactly the rows it needs:

| Table | Spreadsheet rows | Used by |
|---|---|---|
| `kvSweep` (40–140 kVp, 11 rows) | 1–4, 7, 15–20 | kVp accuracy, HVL, output per kVp, fit |
| `masSteps` (2.5–80 mAs at 80 kVp) | 5–10 | Global and step output linearity |
| `repeats` (5 × 80 kVp, 20 mAs, 100 ms) | 7, 11–14 | kVp, output and timer reproducibility |

This adds one exposure per survey: the 80 kVp / 20 mAs shot is taken once for the mAs
steps and once more in the repeats.

Calculated columns of `kvSweep`, as an example of how the gray cells became formulas:

```
mR        {kerma} / 0.00877
kvErr     ({kvMeas} - {kvNom}) / {kvNom} times 100
hvlOld    cases(0.4 "if" {kvNom} = 40, 0.5 "if" {kvNom} = 50, 1.3 "if" {kvNom} = 60, …)
hvlNew    cases(0.4 "if" {kvNom} = 40, 0.5 "if" {kvNom} = 50, 1.5 "if" {kvNom} = 60, …)
hvlMin    cases({hvlNew} "if" {unit.manufactureDate} >= {const.hvlChartDate}, {hvlOld} "otherwise")
hvlMargin {hvl} - {hvlMin}
out40     {mR} / {mas} times ({data.setup.geometry.scd.1} / 40)^2
```

The ESE of each view (the spreadsheet's "Table Quad Fit" and "Wall Quad Fit" in one
formula, in mGy):

```
0.0087 times {mas} times polyval({data.tube.kvSweep.kvNom}, {data.tube.kvSweep.out40}, {data.output.degree}, {kv})
  times (40 / ({sid} - {thick} / 2.54 - (cases({data.setup.geometry.ttird.1} "if" {bucky} = "Table",
  {data.setup.geometry.wbird.1} "if" {bucky} = "Wall", 0 "otherwise"))))^2 times {data.setup.geometry.eseFactor.1}
```

Small and large ESE use the same formula with the thickness times the view's size factor.

## Step 6. Write the tests

Each result row of the spreadsheet became one suite test. Its **group** is the spreadsheet
tab. A test has a formula (what the result is), limits (pass when inside), an optional
**applies** condition (Not performed when false) or **when** condition (left out of the
suite for that unit), and a walkthrough (purpose, at least one step, notes).

Examples of each kind:

| Test | Formula | Limit | Why this shape |
|---|---|---|---|
| Beam quality (HVL) | `min({data.tube.kvSweep.hvlMargin})` | min `0` | One result for all kVp steps: the smallest margin. Below 0 fails. |
| Output reproducibility | `cov({data.tube.repeats.kerma})` | max `0.05` | A coefficient of variation over the repeat table. |
| Collimation error | worst axis of `collErr` | max `0.02 times {…sidMeas.1}` | A limit can be a formula. |
| Backup timer | `{data.tube.backup.backupMas.1}` | max `600` | Applies when `{data.tube.backup.hasAec.1} = "Yes"`. |
| AEC cells: table | `max({data.aec.table.absDev})` | max `20` | When `{unit.aecChambers} > 0`; make layers change the limit. |
| Output at 80 kVp | `{data.tube.kvSweep.out40.5}` | none (informational) | One test per kVp, so the fleet value can average it. |
| Estimated tube health | worst of `abs(out40 − {fleet.output80.mean}) / {fleet.output80.mean}` over 11 kVp, × 100 | none | Recorded only. Incomplete until another unit of the model has results. |
| Mechanical components | (checklist items) | none | Passes when no item is Fail. |

Old sample tests kept linked through **previous ids**:

| Old id | New test |
|---|---|
| `kvpAccuracy` | `kvpAccuracy` (same id) |
| `reproducibility` | `outputReproducibility` |
| `linearity` | `globalOutputLinearity` |
| `hvl` | `beamQuality` |
| `collimation` | `collimationError` |
| `safety` | `electrical` |

`timerAccuracy`, `aecReproducibility` and `entranceDose` have no new test. Their old results
stay in the old sessions.

All 53 tests:

#### X-Ray Tube Tests

| Id | Test | Kind | Result | Limits | Source |
|---|---|---|---|---|---|
| `backupTimer` | Backup timer | numeric | mAs | max `600` | 21 CFR 1020.31(a)(3)(ii) |
| `beamQuality` | Beam quality (HVL) | numeric | mm Al | min `0` | 21 CFR 1020.30(m), Table 1 |
| `globalOutputLinearity` | Global output linearity | numeric | — | max `0.1` | 21 CFR 1020.31(c) |
| `kvpAccuracy` | kVp accuracy | numeric | % | max `5` | AAPM Report 74 |
| `kvpReproducibility` | kVp reproducibility | numeric | — | max `0.02` | Conversion (check) |
| `outputReproducibility` | Output reproducibility | numeric | — | max `0.05` | 21 CFR 1020.31(b)(1) |
| `stepOutputLinearity` | Step output linearity | numeric | — | max `0.1` | 21 CFR 1020.31(c) |
| `timerReproducibility` | Timer reproducibility | numeric | % | max `5` | Spreadsheet |

#### Collimation, Lightfield and PBL

| Id | Test | Kind | Result | Limits | Source |
|---|---|---|---|---|---|
| `centralBeam` | Central beam alignment | numeric | deg | max `2` | Spreadsheet (formula: check) |
| `collimationError` | Collimation error | numeric | in | max `0.02 × measured SID` | 21 CFR 1020.31(e)(2) |
| `fieldToDetector` | Field to detector alignment | numeric | in | max `0.02 × measured SID` | 21 CFR 1020.31(e)(2) |
| `lightfieldAlignment` | Lightfield alignment | numeric | in | max `0.02 × measured SID` | 21 CFR 1020.31(d)(1) |
| `lightfieldOutput` | Lightfield output | numeric | lux | min `160` | 21 CFR 1020.31(d)(2) |
| `lightfieldUniformity` | Lightfield uniformity | numeric | % | max `25` | Conversion (check) |
| `pblAxial` | Positive beam limitation error: axial | numeric | % SID | max `3` | 21 CFR 1020.31(g)(2) |
| `pblCombined` | Positive beam limitation error: combined | numeric | % SID | max `4` | 21 CFR 1020.31(g)(2) |
| `sidAccuracy` | SID accuracy | numeric | % | max `2` | 21 CFR 1020.31(e)(1) |

#### Automatic Exposure Control

| Id | Test | Kind | Result | Limits | Source |
|---|---|---|---|---|---|
| `aecTable` | AEC cells: table | numeric | % | max `20` (layers: 6 / 10 / 10) | Spreadsheet brand table |
| `aecWall` | AEC cells: wall | numeric | % | max `20` (layers: 6 / 10 / 10) | Spreadsheet brand table |
| `lgmMatching` | LGM matching (CR only) | informational | density step | — | Spreadsheet |

#### Radiation Output and Tube Health

| Id | Test | Kind | Result | Limits | Source |
|---|---|---|---|---|---|
| `output40` … `output140` | Output at 40 … 140 kVp (11 tests) | informational | mR/mAs at 40 in | — | Spreadsheet |
| `outputFit` | Tube output fitting curve | informational | r² | — | Spreadsheet |
| `tubeHealth` | Estimated tube health | informational | % from fleet mean | — | Spreadsheet |

#### Estimated Skin Exposure

| Id | Test | Kind | Result | Limits | Source |
|---|---|---|---|---|---|
| `eseAdult` | Adult technique chart | informational | mGy (highest ESE of small, normal, large) | — | Spreadsheet |
| `esePeds` | Pediatric technique chart | informational | mGy (highest ESE) | — | Spreadsheet |
| `eseInfant` | Infant technique chart | informational | mGy (highest ESE) | — | Spreadsheet |

#### Shielding

| Id | Test | Kind | Result | Limits | Source |
|---|---|---|---|---|---|
| `meterConstancy` | Survey meter constancy | numeric | mR/h | between the page's lower and upper limit | Spreadsheet |
| `leakage` | Shielding: leakage radiation | numeric | mR/h | max `100` | 21 CFR 1020.30(k) |
| `scatterRad` | Shielding: scattered radiation, radiography | numeric | mR/wk | max `100` | Spreadsheet (check) |
| `scatterFluoro` | Shielding: scattered radiation, fluoroscopy | numeric | mR/wk | max `100` | Spreadsheet (check) |

#### Safety Regulation Compliance

| Id | Test | Kind | Result | Limits | Source |
|---|---|---|---|---|---|
| `mechanical` | Mechanical components (8 items) | checklist | Pass/Fail | — | Conversion (check) |
| `electrical` | Electrical components (6 items) | checklist | Pass/Fail | — | Conversion (check) |
| `postings` | Postings and warning signs (5 items) | checklist | Pass/Fail | — | Conversion (check) |

#### QAP Testing (table bucky and wall bucky, 5 tests each)

| Id | Test | Kind | Result | Limits | Source |
|---|---|---|---|---|---|
| `uniformityTable`, `uniformityWall` | Uniformity | numeric | % | max `10` | Conversion (check) |
| `pixelLinearityTable`, `pixelLinearityWall` | Pixel value linearity | numeric | r² | min `0.95` | Conversion (check) |
| `highContrastTable`, `highContrastWall` | High contrast resolution | numeric | lp/mm | min 80 % of Nyquist, from `{unit.pixelPitch}` | Conversion (check) |
| `lowContrastTable`, `lowContrastWall` | Low contrast resolution | numeric | objects | min `{const.lowContrastMin}` | Conversion (check) |
| `cnrTable`, `cnrWall` | Contrast to noise ratio | numeric | — | min `{const.cnrMin}` | Conversion (check) |

**Check every CFR section number before you publish.** The citations were written during
the conversion, not copied from a source document.

## Step 7. Add the make layers and constants

| Layer (make) | Change |
|---|---|
| Siemens | `aecTable`, `aecWall`: max `6` |
| GE | `aecTable`, `aecWall`: max `10` |
| Philips | `aecTable`, `aecWall`: max `10` |

AGFA and every other make use the base limit of 20 %, so they need no layer.

| Constant | Value | Use |
|---|---|---|
| `hvlChartDate` | 20060610 | The date the 21 CFR 1020.30 HVL chart changed |
| `lowContrastMin` | 3 | Low contrast baseline (placeholder) |
| `cnrMin` | 1 | CNR baseline (placeholder) |

## Step 8. Check the file before you import it

1. Run the script: `node docs/examples/xray-room-suite/build-suite.mjs`.
2. Run the check test:
   `dotnet test Olympus_2.sln --filter "FullyQualifiedName~XRayRoomExampleSuite"`.
   It checks three things:
   - the file reads and the validator finds **no error**;
   - each make layer gives the right AEC limit;
   - with the demonstration values, every test (except the checklists and the fluoroscopy
     scatter test, which does not apply) gives a result, beam quality and kVp accuracy
     pass, and no calculated column or cell stays blank.

Warnings are expected. In the app this suite shows **0 errors and 16 warnings**:

| Code | Count | What it means here |
|---|---|---|
| W510 | 15 | A reading kept only for the record: nominal and measured time, nominal mAs, AEC technique (kVp, mA, SID), LGM mAs and optimal wall step, meter expected value, leakage and scatter kVp. |
| W511 | 1 | Page `meter` is read by one test only. It stays shared so a second meter check can read it later. |

Acknowledge them on the Publish screen.

## Step 9. Import the suite in the app

1. Sign in as an administrator.
2. In the sidebar, click **Physics Tools › Test Suites**. The **Suites** tab opens.
3. Click **Import Suite…** and pick `xray-room.olympus-suite.json`.
4. The X-Ray (Room) suite already has a draft? The app asks "This test suite already has a
   draft. Replace it with the imported file?". Click **Yes** only if that draft holds
   nothing you need. (In this practice the existing draft held the same tests and text as
   published version 1, only saved in the newer file format, so nothing was lost.)
5. The message "Imported as a draft." shows. The X-Ray (Room) row shows **Draft**.
6. The suite keeps its name ("Radiographic room annual survey (sample)"): an import changes
   the draft, not the suite name.

Expected on the suite home after the import: **53** tests in 8 groups, **13** input pages,
**3** override layers, **0 errors, 16 warnings**.

**Use a build that has this branch's features.** An older build (2.2.0 or earlier) does not
know `polyval`, `polyrsq`, `{fleet.…}` or `{unit.manufactureDate}`. It shows about 30 errors
("is not supported in this version", "Unknown variable", F215) for the same file. The fix is
the build, not the suite.

The import changes only the draft. Units keep using the published version until you
publish and add the new version to a release (step 11).

## Step 10. Check the draft in the app

1. Click the X-Ray (Room) row to select it, then click its **Open**. The suite home opens.
   (Open on another row with a different row selected can open the selected suite.)
2. **Problems** card: expect 0 errors and 16 warnings (step 8).
3. **Input Pages** card: open each page and compare it with the spreadsheet tab.
4. **Tests and Outline**: expect 8 groups and 53 tests.
5. **Scope**: pick Siemens and check that the AEC tests show max 6.
6. Select a unit of modality X-Ray (Room) in the Equipment Manager and click **Edit**. In
   the Edit Unit dialog, set **Manufacture Date**. Without it, beam quality is Incomplete.
7. Back on the suite, use **Try This Draft On Unit…** and pick that unit. The testing dialog
   opens as "Trial run: nothing is saved". Type a few readings and check the results.

What the testing dialog does with a suite of this size (changed in 2.3.0, after the first
version of this suite froze the dialog for over 30 s and then crashed it):

- **A shared page is drawn once**, on its *page home*: the first test that reads it, or the
  next one if that test is marked Not performed. The other tests that read it show one line,
  "Readings on "…" are entered under "…"", with **Go To**. The kVp sweep page has about 25
  readers; before, every one of them drew it.
- **Input pages fill in after the dialog opens.** The test cards show first, then each page
  is built; a page shows "Loading…" for a moment.
- **An input cell builds only the controls of its kind** (entry box, drop-down, text or
  calculated value), not all of them.

## Step 11. Publish

1. Confirm every "Check:" note (open the walkthrough of each test) and change the values
   in `build-suite.mjs` or in the designer.
2. On the suite home, click **Publish**. Acknowledge the warnings and type a change note.
3. On the **Releases** tab, add the new version to a release and publish the release.

## Open points

| Point | Where |
|---|---|
| Every "Check:" value and CFR citation | Walkthrough notes of the tests |
| LGM matching: how the predicted ESE and the density and ESE results are worked out | `lgm` page, `lgmMatching` |
| ESE lower and upper limit per view (the columns are left out until there are values), and whether the anatomic fractions change the formula | ESE pages |
| Infant chart: 4 views have no thickness in the spreadsheet, so those rows show "No case applies" and the infant chart test is Incomplete | `eseInfant`, `INFANT_THICK` in the script |
| Fluoroscopy scatter workload unit and formula | `scatter` page |
| QAP inputs and limits, safety checklist items | QAP and safety tests |
| Summary page and corrective action layout | Test report template (report designer) |

## Doing the same for another spreadsheet

1. List every cell as entry, reference or calculated (step 1).
2. Write the decisions down (step 2). Ask about statuses, blank limits and units early.
3. Map each part: input page, test, unit record, test equipment, follow-up or report (step 3).
4. Find what the formula language can't do yet (step 4). Check `docs/formula-language.md`.
5. Build the pages, then the tests (steps 5 and 6). Run the validator often.
6. Check with demonstration values, import, try on a unit, publish (steps 8 to 11).
