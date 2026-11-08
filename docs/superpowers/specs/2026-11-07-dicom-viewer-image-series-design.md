# DICOM Viewer, image series and automatic phantom analysis — design

Status: **design agreed in chat 2026-11-07, awaiting review of this written spec.** Nothing is built.
The repo's `CLAUDE.md`, `architecture.md` and `glossary.md` rules apply to every phase.
Companion plan: `claude/dicom-import-plan.md` (DICOM header/RDSR value import), which this spec
shares code with (§9).

## 1. Purpose and success criteria

**Goal.** Let the physicist view DICOM image series in Olympus, measure on them, keep phantom
series with each unit's tests (one per scan setting, e.g. each ACR CT acquisition), compare them
with a baseline, and analyse ACR CT, water and ACR MRI phantom series automatically into the test
readings.

**What the user asked for:** a DICOM Viewer page; series import; window width/level; DICOM header
display; Osirix-like measurements; saving series to unit testing for later recall and analysis;
automatic analysis of ACR CT and MRI series.

**Decisions made with the user (2026-11-07)**

| # | Decision |
|---|---|
| U1 | Patient series may be **viewed** freely; a clinical series is **saved only anonymised, and only as an artifact / image quality record**. |
| U2 | Anonymisation **keeps technique and study dates**; burned-in text has a **black-out** editor. |
| U3 | Series belong to a **unit's image library** (Images tab); a test series can link to a test session and its tests; an artifact record can link to a follow-up. |
| U4 | Original DICOM files are kept in the asset folder; a separate **incremental asset backup** (also covering photos and attached reports). Automatic database backups stay database-only. |
| U5 | Clients **view** their own sites' series and can **download the DICOM as a ZIP**; no other actions. |
| U6 | Viewer v1 as in §4, **including side-by-side comparison** (2–4 synchronised panes). MPR and 3D are later. |
| U7 | **Baseline per unit and scan setting**, set by hand, history kept. |
| U8 | Analysis **proposes readings; the physicist reviews and accepts**. Protocol tests map to analysis outputs through an optional `analysis` key in the protocol JSON. |
| U9 | Phantoms: **ACR CT 464, uniform water (CT), ACR MRI large and medium**. |
| U10 | No real phantom images yet: **synthetic series** for development and tests, plus an **Admin › Analysis Validation** tool for real images later. |
| U11 | **Demonstration Data** adds and removes synthetic series too. |
| U12 | Technical approach: **fo-dicom + fo-dicom.Codecs**, own rendering and analysis in C# (no Python, no own DICOM parser). |
| U13 | Shared DICOM reading code with `dicom-import-plan.md`; that plan's phase 1 is built first (§9). |

**Success criteria**
- A 600-slice CT series opens without freezing the UI; memory stays flat while scrolling.
- An unreadable file is skipped with a reason; the app never crashes on import.
- No saved series contains patient identifiers (checked by tests), and backups contain no patient data.
- Each analysis recovers the known values of its synthetic phantoms within tolerance, including a
  tilted/offset and a noisy case; each phantom shows its validation status honestly.
- Build at 0 warnings; full suite green after every batch.

## 2. Sub-projects and order

| # | Sub-project | Depends on |
|---|---|---|
| 0 | `dicom-import-plan.md` **phase 1**: fo-dicom, `DicomFileReader`, `DicomHeader`, `DicomTagMap` | — |
| A | Viewer page: import, panes, window/level, header, measurements, comparison, PNG export | 0 |
| B | Image series: storage, save dialog, anonymisation, black-out, Images tab, testing/follow-up/QC links, baselines, key images in the test report, client access, asset backup, demonstration data | A |
| C | Analysis framework, synthetic phantoms, ACR CT + water, analysis window, accept into readings and QC, Admin › Analysis Validation | B |
| D | ACR MRI large and medium analyses | C |

The rest of `dicom-import-plan.md` (phases 2–5) can be built before, between or after A–D.

## 3. Glossary terms (added in the change that introduces them)

| Term | Definition | On screen | Code |
|---|---|---|---|
| Image series | One saved DICOM series belonging to a unit. *Avoid:* study, scan (alone), images (alone). | Images tab | `ImageSeries`, `ImageSeriesManager`; table `ImageSeries`; `Assets/Images/` |
| Series kind | Test series or artifact record (plus *Validation* for Admin validation cases, never shown in a unit's library). | Kind | `ImageSeries.Kind` |
| Test series | An image series of a phantom/QA acquisition, optionally linked to a test session and tests. | Test series | `Kind = "Test"` |
| Artifact record | An anonymised clinical or QA series kept as evidence of an artifact or image quality problem, optionally linked to a follow-up. | Artifact record | `Kind = "Artifact"` |
| Scan setting | Label for what was acquired, e.g. "ACR – Adult abdomen", "Daily water". Not a test protocol or CT default protocol. | Scan setting | `ImageSeries.ScanSetting` |
| Baseline series | The series marked as the reference for a unit and scan setting. | Baseline | `IsBaseline`, `BaselineSince`, `BaselineUntil` |
| Annotation | A saved measurement or text note on an image series. | Measurements | `ImageAnnotation`; table `ImageAnnotations` |
| Key image | A slice with its window/level and chosen annotations, marked for the test report. | Key image | `ImageAnnotations.IsKeyImage` |
| Analysis | Automatic phantom analysis of an image series. *Avoid:* auto-test. | Analyse series… | `IPhantomAnalysis` |
| Analysis output | One named value an analysis produces, keyed e.g. `acrCt.ctNumber.water`. | | `AnalysisOutput.Key` |
| Analysis run | One stored analysis of a series: outputs, ROI positions, algorithm version, what was accepted. | | table `ImageAnalyses` |
| Validation case | A real series plus reference values and tolerances used to check an analysis. | Analysis Validation | table `AnalysisValidationCases` |
| Black-out | Pixels covered before saving to remove burned-in text. | Black-out | `BlackoutRegion` |
| Asset backup | Incremental copy of the asset folder to a chosen destination. | Back up assets | `AssetBackupService` |

Overloaded-word rows to add: **series** (image series; never a test session); **baseline**
(baseline series; a reference model is a "baseline specification" — keep them distinct);
**analysis** (automatic phantom analysis; statistics on the Performance tab are "averages").
Labels must not collide with the import plan's *Import values from DICOM…*; this feature uses
*Add image series…*.

## 4. Viewer (sub-project A)

**Entry points.** Sidebar page **DICOM Viewer** (Administrator, Physicist). *Open* from a unit's
Images tab, the testing dialog, a follow-up or a QC record opens it with that series loaded.
Clients get the same view read-only from the Client Report Viewer (§8).

**Layout**
- Left: series browser — imported (unsaved) series grouped patient → study → series, and the
  selected unit's saved series; thumbnail, description, image count, kind, baseline and
  *not anonymised* badges.
- Centre: 1, 2 or 4 panes. Corner overlays: slice n/N, position (mm), W/L, zoom, key technique.
- Right tabs: *Measurements* (list, select to jump, rename, delete), *Header* (searchable tag list
  with a technique summary on top), *Profile* (plot of the selected line, FWHM).
- Toolbar: pointer/W-L, pan, zoom, distance, angle, ellipse, rectangle, freehand, profile, probe,
  text; W/L presets; invert; reset; sync (slices / W-L / zoom); *Compare with baseline*;
  *Save to unit…*; *Mark as key image*; *Export PNG*.

**Input (Osirix-like).** Left: current tool. Right-drag: W/L. Middle-drag: pan. Ctrl+wheel: zoom.
Wheel or ↑/↓: slice. Page Up/Down: ±10 slices. Space: cine. Esc: pointer. Delete: remove the
selected measurement. 1–5: W/L presets.

**Import.** Files, a folder (recursive), a ZIP or a DICOMDIR. Grouped by Series Instance UID,
sorted by Image Position (Patient) along the slice normal, falling back to Instance Number.
Multi-frame objects supported. Files are read in place; nothing is copied until saved.

**Window/level presets.** CT: soft tissue (400/40), lung (1500/−600), bone (2000/400), brain
(80/40), ACR phantom (400/0 and 100/0 for low contrast). MRI and others: from the header's
window centre/width, else the 1st–99th percentile of the slice.

**Measurements.** Distance (mm from Pixel Spacing; *pixels* shown when spacing is absent);
angle; ellipse, rectangle and freehand ROIs (mean, SD, min, max, area mm², pixel count; values
in modality units, HU on CT); probe; line profile with FWHM; text. Calibrated values use the
Modality LUT (Rescale Slope/Intercept).

**Comparison.** Panes sync by slice **position**, so series with different spacing align; W/L and
zoom sync optional. An ROI drawn with sync on is mirrored into the other panes at the same
physical position, each pane showing its values and the difference from the first pane.
*Compare with baseline* opens the unit's baseline for the same scan setting beside the series.

**Performance and stability.** Decoding off the UI thread with progress and Cancel; a per-pane
cache of slices around the current one (about 40 MB); W/L drag redraws only the visible pane.
Unreadable files go to a *Skipped* list with the reason.

**Code**
- `Services/Dicom/` (shared with the import plan): reader, header, tag map; this feature adds
  `DicomPixelLoader` (frames → `ImageFrame`) and `DicomSeriesLoader` (grouping, sorting).
- `Models/Imaging/` (pure, unit-tested): `ImageFrame` (float pixels in modality units, spacing,
  position, orientation), `WindowLevel`, `RoiStatistics`, `LineProfile` (+ FWHM), `ImageGeometry`
  (pixel ↔ patient mm), `Annotation` shapes.
- `Services/Imaging/ImageRenderer`: frame + W/L + annotations → RGBA bitmap (SkiaSharp), shared by
  the viewer, PNG export and the PDF.
- `Controls/DicomImageCanvas`: drawing and input (pattern: `FloorplanCanvas`).
- `ViewModels/DicomViewerViewModel` (page) and `ViewerPaneViewModel` (one per pane).

## 5. Data model and storage (sub-project B)

Manager `Models/Imaging/ImageSeriesManager` (static, stateless; owns the tables below;
`CreateTables` called from `DatabaseSchema.EnsureCreated`; additive migrations; a migration test
per table).

| Table | Columns |
|---|---|
| `ImageSeries` | ID, UnitID, Kind, ScanSetting, Modality, SeriesDescription, AcquisitionDate, TechniqueJson (kVp, mA/mAs, exposure, CTDIvol, DLP, kernel, slice thickness/spacing, pitch, FOV, matrix, TR/TE/TI, flip angle, sequence, coil, field strength), Manufacturer, Model, DeviceSerial, StationName, ImageCount, SizeBytes, Folder (relative), Anonymised (0/1), BlackedOut (0/1), SourceUidHash, IsBaseline, BaselineSince, BaselineUntil, TestSessionID (nullable), TestIssueID (nullable), QcRecordID (nullable), Description, Notes, CreatedBy, CreatedAt, ModifiedAt |
| `ImageSeriesTests` | ImageSeriesID, TestSessionID, TestId |
| `ImageAnnotations` | ID, ImageSeriesID, SliceIndex, Kind, GeometryJson, Label, WindowCentre, WindowWidth, IsKeyImage, ShowInReport, CreatedBy, CreatedAt |
| `ImageAnalyses` | ID, ImageSeriesID, AnalysisId, AnalysisVersion, Status, OutputsJson, RoisJson, WarningsJson, Adjusted (0/1), AcceptedJson, TestSessionID, QcRecordID, RunBy, RunAt |
| `AnalysisValidationCases` | ID, Name, AnalysisId, ImageSeriesID, ReferenceJson (key → value, tolerance, source), Notes, LastRunVersion, LastRunAt, LastRunPassed |

Validation series are stored like other image series but with Kind `Validation` and no unit
(UnitID 0), so they never appear in a unit's library.

**Files.** `Assets/Images/<unitId>/<seriesId>/0001.dcm …`, stored relative
(`GlobalConfig.ToStoredAssetPath`). Files never change after saving; black-out and anonymisation
happen first; a correction is a new series. A missing file is shown as missing, never crashes.

**Lifecycle**
- A series linked to a **signed** test session cannot be deleted or unlinked (amendments can,
  with a reason, as for readings).
- Deleting a unit deletes its series, annotations, analysis runs and files.
- Deleting a **draft** test session unlinks its series and keeps them.
- Marking a baseline sets `BaselineUntil` on the previous one; nothing is deleted.
- Re-importing a series whose `SourceUidHash` is already saved for the unit shows where it is
  instead of saving a duplicate.

**Asset backup** (`Services/AssetBackupService`). Admin › Backups: destination folder, *Back up
assets now*, optional run after each automatic backup. Copies new or changed files under
`Assets/` (size + modified time), never deletes at the destination, runs off the UI thread with
progress, logs a summary. Storage used is shown per unit and in Admin.

## 6. Saving, anonymisation and black-out (sub-project B)

**Save to unit… dialog**
1. Unit — pre-selected by device serial → station name match against units, else chosen.
2. Kind — *Test series* requires ticking **"This is a phantom / QA acquisition"**; *Artifact record*
   requires a description and can link to an existing follow-up or open a new one.
3. Scan setting (list + free text; CT offers the four CT default protocol names) and *Baseline*
   (shows the baseline it replaces).
4. Links — test session (drafts and latest first) and tests within it; or a QC record.
5. Anonymisation preview — fields removed/replaced and kept; leftover-text hits; black-out state.

**Anonymisation (every saved series).** fo-dicom's anonymiser, DICOM PS3.15 basic profile, with:
- **Kept:** study/series/acquisition/content dates and times; technique attributes listed in
  `ImageSeries.TechniqueJson`; Manufacturer, Model, Software Versions, Device Serial Number,
  Station Name; geometry (pixel spacing, positions, orientation, slice thickness).
- **Removed or replaced:** Patient Name (→ `PHANTOM` for test series, `ANON` for artifacts),
  Patient ID, Birth Date, Sex, Age, Weight; Accession Number; Referring/Performing physicians;
  Operators; Institution Name/Address/Department; Request and procedure free text; all private tags.
- **UIDs** replaced consistently within the series (Study, Series, SOP, Frame of Reference).
- **Leftover check:** every remaining text value is searched for the original patient name parts
  and ID; hits are removed and listed in the preview.
- The original Series Instance UID is kept only as a SHA-256 hash (`SourceUidHash`).

**Black-out.** Required (Save disabled until reviewed) when Burned In Annotation is YES; or it is absent and
the modality is US, XA, RF, SC or OT; or the SOP class is Secondary Capture, Image Type
contains SECONDARY/SCREEN, or the modality is US. Editor: rectangles on the current slice/frame or
all of them, preview, confirm *"No identifying text remains"*. For ultrasound the Sequence of
Ultrasound Regions suggests rectangles outside the image region. Pixels under the rectangles are
set to the minimum stored value in the **saved copy**; Burned In Annotation is set to NO. Compressed
input is saved uncompressed (explicit VR little endian) after black-out.

**Privacy.** The audit trail never contains removed patient values (D12). The architecture
statement "patient data only in dose reports" stays true. Imported but unsaved series exist only
in memory.

## 7. Integration (sub-project B)

**Unit › Images tab** (`UnitImagesViewModel`, child of the Equipment Manager like
`UnitTestingViewModel`): groups by scan setting, artifact records last; columns date, kind,
images, size, test session, baseline. Actions: *Open*, *Compare with baseline*, *Mark as
baseline*, *Edit details*, *Delete*, *Download DICOM (ZIP)*. Baseline history per scan setting.
Footer: storage used.

**Testing dialog.** New **Images** tab: linked series with *Add image series…* (save dialog with
unit, kind and session pre-filled), *Add from unit library…*, *Unlink*, *Analyse series…*. Tests
linked to a series show an image chip that opens the series at the linked slice. Signed sessions
lock the links; amendments may add/unlink with a reason and version bump.

**Test report.** Optional **Images** section: key images and accepted analysis module images, each
with a caption (scan setting, slice position, values), rendered at PDF time by `ImageRenderer`.

**Follow-ups.** A follow-up lists linked artifact records with *Open*; a retest session's series
give the before/after pair.

**Daily QC.** A QC record can link a water series (`QcRecordID`) and accept analysis outputs into
QC items that carry an `analysis` key.

**Demonstration Data.** *Add* generates synthetic series for DEMO-CT-401, DEMO-CT-402,
DEMO-CT-904 (ACR CT and water, linked to their sessions, one baseline, one later year with drift)
and DEMO-MR-501 (ACR MRI large T1 and T2), plus one artifact record (synthetic CT ring artifact)
linked to a follow-up. *Remove* deletes exactly those series, rows and files. Generated by the same
code as the unit tests; series kept small (≤ 12 slices, 256–512 matrix).

## 8. Access and audit

- DICOM Viewer page, saving, editing, analysis and validation: Administrator and Physicist.
- Clients: Client Report Viewer › **Images** tab for their sites' units only — artifact records
  and test series whose test session is Complete (or unlinked). View, measure (not saved), header,
  *Download DICOM (ZIP)*. No save, edit, delete or analysis.
- `ImageSeriesManager`: every write calls `ClientAccess.EnsureCanEdit()`; reads, file paths and
  ZIP export are filtered to the client's sites **in the manager**.
- Audit (same transaction): series saved, edited, deleted, linked, unlinked; baseline changes;
  analysis accepted (outputs, adjusted ROIs); validation case created/run; asset backup run.
  Client ZIP downloads are written to the app log. No patient values anywhere.

## 9. Shared work with `dicom-import-plan.md`

| Topic | Resolution |
|---|---|
| Library | Import plan adds fo-dicom core; this spec adds **fo-dicom.Codecs** (native: Windows x64/arm64, Linux, macOS; Windows needs the VC++ v14 runtime; Linux needs glibc ≥ 2.27). Note in `CROSS_PLATFORM.md`. |
| Decision numbers | `architecture.md` already uses **D19** and **D20** (shielding). The import plan's "D20" must take the next free number when built; this spec's decisions follow it. |
| Storing files | Import plan decision 6 ("files are never stored") is narrowed: *files used to import values are never stored; image series are stored only after anonymisation (and black-out where required).* New decision row. Backups remain free of patient data. |
| Reading code | One `DicomFileReader` / `DicomHeader` / `DicomTagMap` in `Services/Dicom/`; this feature adds pixel loading. The import plan's `FilePath`/`FrameCount` hooks are used. |
| Labels | *Import values from DICOM…* (values) vs *Add image series…* (images). |
| Listener | Series received by the C-STORE listener can open in the viewer (inbox lifecycle unchanged) — after both exist. |

## 10. Automatic analysis (sub-projects C and D)

**Framework** (`Models/Imaging/Analysis/`, pure C#, off the UI thread)
- `IPhantomAnalysis`: `Id`, `Version`, `Name`, accepted modalities, `Outputs` (key, name, unit,
  decimals, `NeedsReview`), `Analyse(series, options) → AnalysisResult`.
- `AnalysisResult`: status (*Analysed*, *Analysed with warnings*, *Failed* + reason), outputs,
  ROI/line geometry per module slice, warnings (tilt, offset, module found by spacing, …).
- Steps: validate series (modality, slice count/spacing, pixel spacing) → locate phantom
  (threshold, centroid, radius, rotation from fiducials) → find module slices from geometry
  → place ROIs → compute. Rotation tolerance and limits documented per analysis.
- Shared helpers: `PhantomLocator`, ROI statistics on rotated/translated geometry, ramp FWHM,
  edge and BB detection, MTF-style bar-pattern contrast.

**Outputs**

| Analysis | Outputs (review = proposed, must be confirmed) |
|---|---|
| ACR CT 464 (`acrCt`) | M1: CT number water, air, polyethylene, acrylic, bone; slice thickness (wire ramps); positioning (BB alignment). M2: low-contrast CNR. M3: uniformity (centre vs 4 edge ROIs), noise (centre SD), distance accuracy (100 mm BBs). M4: highest lp/cm resolved (**review**). |
| Water, CT (`waterCt`) | CT number (centre), noise, uniformity (worst edge − centre). |
| ACR MRI large (`acrMriLarge`) | Geometric accuracy (slices 1, 5, sagittal localiser); slice thickness; slice position (slices 1 and 11); PIU and percent signal ghosting (slice 7); high-contrast resolution (**review**); low-contrast spokes slices 8–11 (**review**). |
| ACR MRI medium (`acrMriMedium`) | Same tests with medium-phantom geometry from the ACR guidance; no reference implementation exists. |

References: ACR CT and MRI accreditation phantom testing documents; pylinac's documented ACR
approach as a cross-check of method (no code copied; licence not relied on).

**Analysis window** (from the testing dialog, a series, or a QC record)
- Module images with ROIs drawn; results table: value, limit, pass/fail, baseline value, change.
- ROIs can be dragged; values recalculate; moved ROIs marked *adjusted*.
- Review items: zoomed panel with *Confirm / Change*.
- **Accept:** protocol tests (and QC items) with an `analysis` key get the matching output. Empty
  readings are filled; filled ones are listed *"replace X with Y"* with tick boxes (unticked by
  default). Unmatched outputs are listed. Draft sessions only; signed sessions refuse.
- Stored as an analysis run; filled readings carry a *from analysis* marker linking to it;
  module images available to the report.

**Protocol mapping.** `TestInput` gains optional `"analysis": "<output key>"`; `TestProtocol.Validate`
rejects unknown keys. Sample `ct.json`/`mri.json` get mappings and a `version` bump.

**Validation** (Admin › Analysis Validation). Create a case: import a real series (anonymised as
usual), choose the analysis, enter reference values with source (manual Osirix, pylinac, other)
and tolerance (defaults per output, editable: e.g. CT number ±2 HU, noise ±0.5 HU, slice thickness
±0.5 mm, MRI geometry ±1 mm, PIU ±2 %). *Run* / *Run all* → table of reference, analysis,
difference, agree. Status per analysis: **Validated (vN)** / **Not validated for this version** /
**No cases**, shown in Admin and as a banner in the analysis window. Raising `Version` resets status.

**Synthetic phantoms** (`Services/Imaging/SyntheticPhantoms`). Generate ACR CT, water and ACR MRI
large/medium series as real DICOM datasets with known truth: insert HU values, ramp-encoded slice
thickness, noise SD, non-uniformity, BB spacing, bar patterns, spoke contrast, optional tilt
(≤ 2°), offset and noise level. Used by unit tests and Demonstration Data.

## 11. Errors and edge cases

- Not DICOM / truncated / unsupported transfer syntax → *Skipped* with reason.
- Missing Pixel Spacing → measurements in pixels, analysis refused with a reason.
- Mixed series in one folder → grouped; inconsistent orientation within a series → sorted by
  instance number with a warning.
- Huge series → loading cancellable; cache bounded.
- Missing files of a saved series → listed as missing; viewer shows the slices it has.
- Asset backup destination unavailable → message, nothing partial marked as complete.
- Analysis cannot locate the phantom → *Failed* with reason, never partial readings.
- Codecs native library missing → compressed series skipped with "codec not available" and logged.

## 12. Testing

- **Unit (pure):** W/L, modality LUT, ROI statistics (ellipse/rectangle/freehand edge pixels),
  distances with anisotropic spacing, profile FWHM, slice sorting, anonymisation (every listed
  field gone, kept fields intact, UIDs consistent, leftover check), black-out pixel values, each
  analysis on synthetic phantoms (nominal, tilted/offset, noisy, failure cases).
- **Integration (real database, serial):** migrations for each table; save → files + rows + audit;
  duplicate detection; signed-session locks; draft-session delete keeps series; unit delete removes
  files; baseline history; client site filtering and write refusal; analysis accept fills readings
  through the existing apply path; Demonstration Data add/remove exact; asset backup incremental copy.
- **View models / views:** viewer opens, panes sync by position, page added to
  `PageOpeningTests`; Images tab and dialogs open without crashing (`CODEBASE.md` §14.3).
- Estimated new tests: A ≈ 35, B ≈ 45, C ≈ 40, D ≈ 25.

## 13. Phases and build batches

Build (`--no-incremental` for the last check) and run the full suite after every batch; commit on
`master` after each green build; `CODEBASE.md` §15 row per sub-project.

| Batch | Work |
|---|---|
| 0 | Import plan phase 1 (shared reader, header, tag map, fo-dicom) |
| A1 | fo-dicom.Codecs; `DicomPixelLoader`, `DicomSeriesLoader`; `Models/Imaging` core (frame, W/L, geometry, ROI stats, profile) |
| A2 | `ImageRenderer`, `DicomImageCanvas`, viewer page with one pane, header tab, W/L, navigation |
| A3 | Measurement tools, profile tab, 2–4 panes with sync, PNG export |
| B1 | Tables + `ImageSeriesManager` + migrations; anonymiser; save dialog; asset files — **done** (plan B, 2026-11-07) |
| B2 | Black-out editor; Images tab; baselines; comparison with baseline — **done** (plan B, 2026-11-07) |
| B3 | Testing dialog Images tab, follow-up and QC links, key images in the PDF, client Images tab + ZIP — **done** (plan B, 2026-11-07) |
| B4 | Asset backup; Demonstration Data series; glossary/architecture/CODEBASE updates — **done** (plan B, 2026-11-07) |
| C1 | Analysis framework, synthetic phantom generator, water analysis |
| C2 | ACR CT analysis |
| C3 | Analysis window, accept into readings/QC, protocol `analysis` keys, report images |
| C4 | Analysis Validation in Admin |
| D1 | ACR MRI large |
| D2 | ACR MRI medium |

Sub-agents per `CLAUDE.md`: mechanical pieces (migrations, glossary rows, fixtures) to a cheaper
model with tight briefs; the canvas, anonymiser and analysis algorithms stay with the lead or an
Opus-class agent. The lead reviews, builds and tests every batch.

## 14. Architecture changes (recorded when built)

- Feature module row: *Imaging* — `Models/Imaging/*`, `ImageSeriesManager`; tables `ImageSeries`,
  `ImageSeriesTests`, `ImageAnnotations`, `ImageAnalyses`, `AnalysisValidationCases`; view models
  `DicomViewerViewModel`, `ViewerPaneViewModel`, `UnitImagesViewModel`, save/black-out/analysis/
  validation dialogs; services `Services/Dicom/*`, `ImageRenderer`, `SyntheticPhantoms`,
  `AssetBackupService`.
- §5.1 storage: `Assets/Images/`. §6.6: asset backup. §1 system context: "Patient data only in dose
  reports" kept, with the anonymisation rule stated.
- Decisions (next free numbers): image series stored anonymised in the asset folder (narrowing the
  import plan's decision 6); fo-dicom.Codecs native dependency; analysis proposes, physicist
  accepts, with version and validation status; baseline per unit and scan setting.
- Threading: first feature doing heavy work off the UI thread; database writes stay on the UI
  thread.

## 15. Risks

1. **Analysis robustness on real scanners** with only synthetic data — mitigated by the validation
   tool, warnings, review items and the *not validated* banner.
2. **MRI low-contrast and high-contrast scoring** — always review items.
3. **ACR MRI medium phantom** — no reference implementation; depends on validation cases.
4. **Native codecs** on three platforms — graceful skip when missing; checked on Windows first.
5. **Anonymisation gaps** (vendor text in odd fields, burned-in text) — leftover check, black-out
   rules, all private tags removed, tests.
6. **Canvas performance** in Avalonia — bounded cache, render only the visible pane, measure early (A2).
7. **Storage growth** — sizes shown, asset backup incremental.
