# Practice suites

Test suites and test report templates built from the practice's own Excel report templates
(`Olympus2_DataResources/ReportTemplates/Report Templates`). One folder per modality group; each holds
the scripts that write the files, the files themselves and the pictures the templates embed.

| Folder | Excel template | Suites | Report templates |
|---|---|---|---|
| `xray/` | Radiographic V21 Aug 2026 | X-Ray (Room) — 20 tests; X-Ray (Portable) — 16 tests | Radiographic; Radiographic (Portable) |
| `fluoro/` | Fluoroscopic V11, O-Arm V3 and Mini C-Arm V6 (Aug 2026) | Fluoroscopy (Room), (C-Arm) with a Medtronic O-arm layer, (Cath Lab) — 13 tests each; (Mini C-Arm) — 9 tests | Fluoroscopic; (C-Arm); (Cath Lab); (Mini C-Arm) |
| `mri/` | MRI Siemens V4, GE V3, Siemens 0.55T V1 (Jun 2026) | MRI — 22 tests, 15 input pages, make and model layers (GE; Siemens; Siemens Free.Max and Free.Star) | MRI |
| `nm/` | Gamma Camera Siemens/Philips V6, GE V3, CardioMD/c.cam V2, Digirad CZT V2, GE Cardiac CZT V2, GE MBI V1, D-SPECT V1; PET V2 (Apr 2025) | Gamma Camera — 34 tests, 20 input pages, make and model layers (GE; Hawkeye; CardioMD; c.cam; Digirad; cardiac CZT models; MBI; Spectrum Dynamics); PET — 12 tests, 12 pages | Gamma Camera; PET |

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
## MRI (`mri/`)

One suite covers all three Excel templates. The GE layer changes the low contrast criteria; the Siemens layer changes the vendor coil QA
wording (Ok / Not OK); the Siemens Free.Max and Free.Star layers drop the Phantom Shim Check. MR Safety Program is a separate audit and is not
in the suite or the report.

| Excel setting | Reference field | Effect |
|---|---|---|
| Field strength (Summary) | Field strength (`fieldStrength`) | Low contrast criterion (30 below 3 T, 37 at 3 T), PIU criterion, centre frequency limit |
| Phantom Shim Check (Siemens) | Phantom Shim Check (`phantomShimCheck`, new) | Phantom Shim Check replaces the spectral peak homogeneity test and page |
| Make GE | Make | LV shim replaces the spectral peak test |
| Surface coils / vendor QA list used | the physicist marks the test Not performed | Surface Coils or Vendor Coil Quality Assurance section hidden |

### Where the MRI suite differs from the Excel

| Item | Excel behaviour | Suite |
|---|---|---|
| Summary Pass / Fail | Typed by hand, can disagree with the data (a 440 Hz centre frequency change typed Pass) | Worked out from the readings and limits |
| Page Pass / Fail columns | Text Pass / Fail per row | Calculated columns are numbers only, so rows show "Within Limit (1 = yes)" in the input page; the report shows each test's status instead |
| Review of MRI Protocols | Parameters down the rows, one column per protocol | Protocols down the rows, parameters across the columns |
| Coil descriptive columns | Description, selection, phantom, FOV, transmit gain beside each volume coil | A table holds at most 20 columns, so the volume coil table keeps coil, plane, frequency direction, readings and results |
| Percent change with no baseline | Prints N/A | 0, because a calculated column cannot print text next to numbers |
| Luminance and uniformity values (Lmax, Lmin, % deviation) | Printed beside the tables | Used by the test; page cells cannot be printed in a report block |
| Page comments | A Comments box on several pages | Not printed; the session notes on the summary page carry them |

Renderer and formula gaps found: report blocks cannot print page cells; calculated page cells cannot be text; test formulas cannot compare
text from calculated cells; a table cannot hold more than 20 columns; the golden harness did not store the unit attributes on the session, so
page columns reading `{unit.x}` showed an error code in rendered samples (fixed in `PracticeHarness.Render`).

## Nuclear Medicine (`nm/`)

Gamma camera: one suite, `nm-gamma-camera.olympus-suite.json`, built by `build-suites.mjs`; PET: `nm-pet.olympus-suite.json`, built by
`build-pet-suite.mjs`. The report templates come from `build-report.mjs` and `build-pet-report.mjs` (both use `report-from-suite.mjs`, which
prints every input page's tables, its sections' result tables and the test descriptions, gated on the tests having been performed).
`tools/extract_ge2026.py` reads the completed GE workbooks into golden cases.

The layers do not give a clean split, so the gamma camera suite is a superset. A template may only name tests and sections that the base
suite has (the harness resolves it as Any make / Any model), so the dedicated systems' tests (cardiac CZT modules, MBI, D-SPECT) are in the
base with a `when` on the unit's make and model, and the layers remove the planar tests and pages that those systems do not have. The base
is the Siemens / Philips template. The GE layer swaps the uniformity formulas for GE's six metrics; the Hawkeye layers set the Hawkeye system
uniformity limits; the CardioMD (Philips) and c.cam (Siemens) layers keep the UFOV integral only; the Digirad layer drops the resolution
tests and uses three detectors, the Digirad uniformity steps and the Digirad count rate; the CZT (one per model), MBI and Spectrum Dynamics
layers drop the planar tests. The Gamma Camera QC .xlsx files are routine technologist forms and are not built. PET is one suite for every
vendor: the Excel's vendor choice only sets the sensitivity limits and only the GE values exist.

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
| Energy resolution (Siemens) | 16-point spectrum with interpolation, formulas on offset ranges | Peak and energy resolution entered directly |
| Intrinsic bars | One typed Pass | Split into the visualized bars and the FWHM from the bar pattern |
| Sensitivity times | Clock times | Decimal hours |
| Siemens interlock rows for the emergency stops | Category "Table" | Category "Emergency Stop" |
| GE extrinsic rods | Prints 6.4 mm but the formula checks 7.9 mm | 7.9 mm |
| GE CZT module FWHM | Compared with the uniformity limit (9 %) | 7.5 % |
| GE CZT sensitivity decay | 2^(-T/360) with T in days, effectively no decay correction | Decay over the elapsed minutes |
| GE MBI energy resolution | Prints 6.5 % but the formula uses 11 % | 6.5 % |
| Digirad count rate | Pass formula leaves out detector 2 | Every detector is checked |
| Hawkeye extrinsic limits | Site-edited from the GE V3 defaults | Hawkeye model layers |
| PET image uniformity | Formula refers to AFA (a typo), so the centre ROI is left out | All five ROIs |
| PET sensitivity limits | Siemens and Canon cells read "INSERT ... VALUE" | The GE limits (0.8 to 1.5) for every vendor |
| Page cells (SPECT uniformity values, sensitivity draw time and activity) | Printed beside the tables | Used by the tests; page cells cannot be printed in a report block |

Not built: the second monitor (GE prints Left and Right), the count rate copper series of the 2025 GE layout, the Excel's pictures (SMPTE
pattern and phantom images) in the templates, and the 2025 GE workbooks as golden cases (older layout). Golden cases: two completed GE
gamma camera reports (Infinia Hawkeye 4, NM/CT 850; 2026) and one completed PET/CT report (GE Discovery ST, 2019 layout). The report
templates give every input page its own page, so reports are longer than the Excel's printed sheets.
