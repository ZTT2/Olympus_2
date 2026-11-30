# Practice suites

Test suites and test report templates built from the practice's own Excel report templates
(`Olympus2_DataResources/ReportTemplates/Report Templates`). One folder per modality group; each holds
the scripts that write the files, the files themselves and the pictures the templates embed.

| Folder | Excel template | Suites | Report templates |
|---|---|---|---|
| `xray/` | Radiographic V21 Aug 2026 | X-Ray (Room) — 20 tests; X-Ray (Portable) — 16 tests | Radiographic; Radiographic (Portable) |
| `mammo/` | Hologic Mammo V21 Jan 2026 (base); Siemens Mammo V2 Jan 2024 and GE Pristina 5845677-8EN Rev 5 V8 / 5762778-8EN Rev 6 V3 / SenoClaire V1 (override layers) | Mammography (Room) — 40 tests (Hologic base), Siemens and GE layers on top | Mammography (Hologic), Mammography (Siemens), Mammography (GE) |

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


## Mammography (`mammo/`): design and differences from the Excel

One Mammography (Room) suite with Hologic as the base; the DBT, CEDM, SmartCurve, magnification and printer macro switches become capability fields (see above), so one suite covers every Hologic configuration.

**Vendor layers.** Override layers patch, add and remove tests and pages by make and model: `Siemens` patches the Hologic base (it keeps the collimation, artifact, kVp, HVL, resolution and phantom pages, replaces some limits, removes the Hologic-only dose, AEC and SNR tests and adds the Siemens dose, AEC stability, SNR/CNR repeatability, uniformity and DBT tests); `GE` removes every Hologic test and page and adds the GE ones (collimation, CWC, artifacts, IQST, sub-system MTF, phantom, AOP/SNR, BEE/AGD, kVp, HVL, output, DBT, volume coverage, paddle deflection); `GE / SenoClaire` adds the MTD tests on top. The Rev 5 and Rev 6 GE manuals differ in a few tests, selected with the `qcManual` field and `when`. Because the report validator checks a template against one make's pages, there is one report template per vendor family (`mammography`, `mammography-siemens`, `mammography-ge`); each hides its DBT, CEDM and magnification sections with `when` on the capability fields and its Not-performed sections with `{test.<id>.performed}`.

**Hologic Dimensions Upgrade V2 May 2025 (not built).** It is one customer's multi-room software-upgrade comparison (Post-Upgrade SNR Eval and Pre-Upgrade Accept Values sheets, many sites and rooms, engineer values), not an evaluation of one unit: it does not map to a suite or a test type, and its limits are simple (mAs and displayed dose of 2D and 3D at most 1.07 times the pre-upgrade values, CNR within 0.85 to 1.15 of the baseline). It holds site names, so it has no fixture. A software-upgrade acceptance would be a new test type with a before/after table if the practice wants it.

**Golden cases** (`Tests/Olympus_2.Tests/Fixtures/practice-mammo-golden.json`): `mam-01` Hologic Selenia Dimensions (all macro switches on), `mam-02` the same readings with DBT, CEDM, magnification, SmartCurve and film printer off (the tests become N/A and the report hides those sections: a render test asserts it), `mam-sie-01` Siemens Revelation (the V2 template holds one completed survey), `mam-ge-01` GE Pristina, Rev 6 (the readings the V3 template holds: collimation, kVp, HVL). Not covered: SmartCurve on, GE Rev 5 and SenoClaire (their templates hold no current readings), Siemens DBT collimation, CEDM and combo (no readings in the workbook). Only one completed Hologic report exists in the data.

| Item | Excel behaviour | Suite |
|---|---|---|
| Hologic AGD dose conversion factor | BILINTERP VBA extrapolates incorrectly (e.g. 287.92 where the table gives 277.92); some table typos | Correct bilinear interpolation over HVL and kVp (tables in `dcf-hologic.json`); the golden case carries the corrected values. The CEDM low-energy displayed-AGD error is 26.9 % (Fail) where the Excel shows Pass |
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
