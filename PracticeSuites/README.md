# Practice suites

Test suites and test report templates built from the practice's own Excel report templates
(`Olympus2_DataResources/ReportTemplates/Report Templates`). One folder per modality group; each holds
the scripts that write the files, the files themselves and the pictures the templates embed.

| Folder | Excel template | Suites | Report templates |
|---|---|---|---|
| `xray/` | Radiographic V21 Aug 2026 | X-Ray (Room) — 20 tests; X-Ray (Portable) — 16 tests | Radiographic; Radiographic (Portable) |
| `ct/` | CT Template Siemens V3 May 2026, GE V3 May 2026, Canon V1 Aug 2026, Philips V1 Jun 2026, Fuji V1 Jun 2026 | CT (ACR) — 25 tests, 7 input pages, override layers for GE, Canon, Philips, Fujifilm | CT Physics Evaluation (one template for every make) |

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

## CT (`ct/`)

One suite for every make and one report template. The Siemens workbook is the base; the other four vendors are override layers by make
(`GE`, `Canon`, `Philips`, `Fujifilm`).

**Macro switches.** The five CT templates contain no VBA (olevba finds nothing), so there are no Yes/No macro cells and no capability
fields. What the Excel varies by vendor is done by hidden sheets and typed N/A cells, and by a few formulas and labels:

| Excel | Suite and template |
|---|---|
| GE: Ped Head, Ped Abd and Shielding sheets hidden | Rows left empty are not used, so their tests and tables drop out; a GE note under Dosimetry |
| Canon: Shielding hidden; dosimetry readings converted with fixed mR to mGy factors; CTDIvol = CTDIw; 135 kVp | Canon layer: formula patches on `dosimetry.head/body` (`canonKHead` 0.00869, pediatric head 0.00875 centre and 0.008675 periphery), 135 kVp row label |
| Philips: internal alignment light only | Philips layer changes the alignment criteria text |
| GE, Canon, Philips, Fuji dose-reduction labels (noise index, SURE Exposure, IntelliEC, ASiR, mA range) | Layer patches of the three reference-setting column labels on `protocols.recon` |
| Pediatric low contrast `N/A`, high resolution chest `N/A` (Fuji) | A row with no readings is not used: the test judges the rows that have readings |

Test sections that the Excel types as Pass/Fail (protocol review, scout, alignment, table travel, artifacts, technologist QC, compliance,
shielding, scatter, display visual checks) are native checklist tests (Pass, Fail or N/A per item). The report prints them with the
`readings` block. A test the physicist marks Not performed hides its report section.

Where the CT suite deliberately differs from the Excel. The golden tests replay the Alaska CT workbooks (Siemens, 2025 and 2026) and the
Canon, Fuji and Siemens template samples and compare the Excel's typed Pass/Fail with the suite's:

| Test | Excel behaviour | Suite |
|---|---|---|
| Summary Pass/Fail | Typed by the physicist; nothing links it to the sheets | Calculated from the readings (formula tests) or answered per item (checklists) |
| CT number accuracy | Pass/Fail per technique looks at water and air only; Teflon, polyethylene and acrylic are not judged (Teflon was out of range in a "Pass" report) | Same (water and air in range, plus water at the other kVp settings); the other materials are printed but not judged. Golden cases where the physicist typed Pass over the Excel's own Fail are skipped |
| Dosimetry difference | Pass is typed even when the sheet shows more than 20 % (Sim reports with leftover pediatric readings; the Siemens template sample) | max(difference) must be at most 20 % (ACR); those cases are skipped in the golden test |
| Beam width | `OR(\|%\| < 30 %, \|mm\| < 3)` on every filled row; unfilled rows show No / Fail | Used rows only; tolerance is the greater of 3 mm and 30 % of N x T (ACR); the limit is the amount over it |
| Image thickness, uniformity, distance | Strict `<` limits | Inclusive `<=` limits |
| Distance percent variance | Fraction `1 - actual/measured` printed as a percentage | Same value times 100 |
| Display | Annual Tests text says maximum brightness must be at least 100 Cd/m2, the sheet tests at least 90 | 90 (the sheet and the ACR manual); the printed description says 90 |
| Pitch | Typed pitch; table increment, beam width and effective mAs calculated | Same |
| Dose Reduction Techniques, Quality Reference mAs, SAFIRE setting | Text cells | Text columns, vendor labels in the layers |
| Benchmarking | This Scanner values typed as pasted averages | Measured benchmarks come from the dosimetry tables (CTDIvol and its percent of the ACR reference level); the displayed-exam table is typed |

Report differences from the Excel's 21 printed pages (the report prints about 22). Not reproduced: the ACR Data Sheet check boxes
(geometry, kVp list, dose reduction options are text), the CT number linearity chart (needs the linear attenuation coefficient), the
shielding floor plan picture, the Technologist QC review dates and per-item comments, and the per-section Comments boxes (the summary page
Comments carry them). Each dosimetry sheet (one page per protocol in the Excel) is three compact tables per phantom with a row per protocol.
Readings that the Excel pre-fills (chamber length 100 mm, correction factor 1, actual distance 100 mm, SMPTE step values) are column defaults.
