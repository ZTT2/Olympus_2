# Practice suites

Test suites and test report templates built from the practice's own Excel report templates
(`Olympus2_DataResources/ReportTemplates/Report Templates`). One folder per modality group; each holds
the scripts that write the files, the files themselves and the pictures the templates embed.

| Folder | Excel template | Suites | Report templates |
|---|---|---|---|
| `xray/` | Radiographic V21 Aug 2026 | X-Ray (Room) — 20 tests; X-Ray (Portable) — 16 tests | Radiographic; Radiographic (Portable) |
| `fluoro/` | Fluoroscopic V11, O-Arm V3 and Mini C-Arm V6 (Aug 2026) | Fluoroscopy (Room), (C-Arm) with a Medtronic O-arm layer, (Cath Lab) — 13 tests each; (Mini C-Arm) — 9 tests | Fluoroscopic; (C-Arm); (Cath Lab); (Mini C-Arm) |
| `stereo/` | Stereo: Hologic Affirm Upright V10 (Jan 2026), Hologic Affirm Prone Biopsy V1 (Feb 2025), GE Serena V3 (Jan 2026) | Mammography (Stereotactic) — 71 tests, 20 input pages, with Hologic Prone and GE layers | Stereotactic |

## Use them

1. Test Suites page › Suites › **Import** each `*.olympus-suite.json` (it arrives as a draft).
2. Report Templates page › **Import** each `*.olympus-template.json`.
3. Review, publish both, then add them to a release on the Releases tab (nothing changes for anyone
   until that release is published and made the practice default).
4. Fill in the **capability fields** on each X-ray reference model (below). Blank counts as "not set":
   the test shows a notice instead of N/A.

## Shared kits (`common/`)

Every modality uses the same building blocks so the reports look alike:

- `common/report-kit.mjs` — `reportKit({ dir, title })` gives the block helpers (`heading`, `pageData`, `chart`, `results`, …),
  the running header and footer, `front()` (the cover and the summary page) and `back()` (the credentials last page), and
  `writeTemplate()`, which adds the content hash. A modality's script writes only its own test pages.
- `common/suite-kit.mjs` — column helpers (`reading`, `calc`, `choice`, `textCol`, `fixed`), population SD/COV
  (`popSd`, `popCovPct`, as Excel's STDEV.P) and `writeSuite()`.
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

Gaps against the Excel: the notification-value gauges are bar charts (minutes to 2, 5, 15 Gy); per-section Comments boxes are not
printed (use the report notes); merged category cells in the physical checklist repeat per row; the Cine row prints only when it has readings;
the Radiographic O-Arm V1 template is a separate radiographic evaluation (completed Medtronic O-arm reports are fluoroscopy only),
so it is not folded in. Choice-only tables carry a spare "Findings noted" reading column because a table needs one reading column.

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
| Dose conversion factor (all four tables) | VBA `BILINTERP` resizes by the column count (`Resize(nCol-1)` resizes rows), so the kVp bracket is searched in the wrong range and kVp is extrapolated from the first two columns (reproduced: 275.2, 254.88, 803.5 in the V10 sample) | True bilinear value approximated by a cubic polynomial in kVp and HVL per table (a formula is limited to 2000 characters, so the full table cannot be embedded). Largest fit error 0.66 % (Rh), 0.39 % (Ag), 1.35 % (Al, irregular table), 0.46 % (Cu). A kVp or HVL outside the table gives Incomplete |
| DCF table typos | Eight entries are off by a digit (e.g. Rh 0.325 mm at 24 kV is 1674, Al 0.35 at 48 kV is 2850) | Corrected to the neighbouring trend (listed in `dcf-tables.mjs`) |
| Prone: field to image receptor | The V1 formulas point at the wrong cells and always read 0.0 mm | Computed from the measured deviations; the golden case skips this test |
| Prone: AGD W/Ag | Uses the wrong table | Table by the chosen filter |
| kVp accuracy | One-sided error | \|error\| ≤ 5 % |
| AGD limits | Hard-coded Pass | ≤ 3 mGy and the displayed value within 25 % |

Gaps against the Excel: the test summary runs onto a second page (about 37 rows); the per-section Comments boxes are not printed (use the report notes);
page readings carry no display decimals, so a table prints what was typed; the sample report is 17 pages (upright) against the Excel's 14 because the
equipment page and the summary break differently. The golden cases replay the V10 upright and V1 prone completed reports, the GE V3 sample and a V5 upright
(partial expectations). The DCF-dependent tests are checked in a second upright case against independently computed values, not the Excel's cached ones.
