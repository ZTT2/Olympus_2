# Image Series (sub-project B) + Viewer Polish Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Fix the 13 deferred minor findings of the DICOM Viewer review, then let physicists save anonymised image series to units (test series and artifact records), see them on a unit's Images tab, link them to test sessions, tests, follow-ups and QC records, keep baselines, put key images in test reports, back up the asset folder incrementally, and show series read-only to clients.

**Architecture:** `Models/Imaging/ImageSeriesManager` (static, owns `ImageSeries`, `ImageSeriesFiles`, `ImageSeriesTests`, `ImageAnnotations`) with `EnsureCanEdit`, audit in the same transaction and client site filtering. `Services/Dicom/DicomAnonymiser` and `DicomBlackout` change copies only; `Services/Imaging/SeriesSaver` writes to a staging folder, hashes, inserts rows, then moves the folder into `Assets/Images/<unitId>/<seriesUid>/`. The DICOM Viewer gains a read-only host window (`DicomViewerWindow`) so the Equipment Manager, testing dialog, follow-ups, Daily QC and the Client Report Viewer open saved series in the same viewer.

**Tech Stack:** as plan A (.NET 10, Avalonia 12.1.1, ShadUI, CommunityToolkit.Mvvm, fo-dicom 5.2.6 + Codecs 5.16.7, SkiaSharp, QuestPDF, xUnit v3 + Avalonia.Headless).

**Spec:** `docs/superpowers/specs/2026-11-07-dicom-viewer-image-series-design.md` §3, §5–§9, §11–§14 (sub-project B and batches B1–B4). Review findings: plan A ledger (final review, items 8–20).

## Global Constraints

- Same build, test and commit rules as plan A: `dotnet build Olympus_2.sln -nologo -v q` (final `--no-incremental`) at **0 warnings**, `dotnet test Olympus_2.sln --no-build -nologo` green, after every 2–3 tasks (⏹); commit on `master` after each green build; CRLF working copy; close Olympus first. If another chat is committing to `master`, work in a worktree **outside** the repo folder and fast-forward (plan A ledger ruling).
- **Never store a non-anonymised series.** Every saved file passes `DicomAnonymiser`; black-out first when required. Tests use `SyntheticDicom` only (fake patient `TEST^PHANTOM`, `SYN-0001`, `Synthetic Hospital`).
- Anonymisation keeps: study/series/acquisition/content dates and times; technique (`DicomImageInfo.Technique` keys + exposure, DLP, pitch, matrix); Manufacturer, Model, Software Versions, Device Serial Number, Station Name; geometry. Removes/replaces: Patient Name (`PHANTOM` for test series, `ANON` for artifact records), Patient ID, Birth Date, Sex, Age, Weight, Accession Number, Referring/Performing Physician, Operators, Institution Name/Address/Department, request/procedure free text, all private tags. UIDs replaced consistently within a series.
- Black-out required when Burned In Annotation = `YES`; or absent and modality is `US`, `XA`, `RF`, `SC` or `OT`; or SOP class is Secondary Capture (`1.2.840.10008.5.1.4.1.1.7*`); or Image Type contains `SECONDARY` or `SCREEN`.
- Every new table has `ID INTEGER PK AUTOINCREMENT` **and `Uid TEXT NOT NULL UNIQUE`** (multi-user plan §2). Files are registered with relative path + SHA-256 + size (the multi-user `Attachments` shape).
- Every write calls `ClientAccess.EnsureCanEdit()` and records `AuditTrail` entries in the same transaction (pattern: `QualityControl.AddCheck`). Entity names: `ImageSeries`, `ImageAnnotation`. No patient values in audit or logs.
- Reads for client accounts are filtered in the manager by `ClientAccess.VisibleSiteIds(GlobalConfig.currentUser)`; clients see artifact records and test series whose test session is Complete or that have no session.
- Labels: *Add image series…* (testing dialog), *Save to unit…* (viewer), *Images* (unit tab), *Compare with baseline*, *Mark as baseline*, *Mark as key image*, *Download DICOM (ZIP)*, *Back up assets now*. Never "study", never "protocol" alone, "scan setting" for the label.
- Decision rows: next free numbers in `architecture.md` (D23 is the last used on 2026-11-07; the phantom simulation plan's planned D21–D24 must also take free numbers when built).
- Heavy work (anonymise, black-out, copy, hash, ZIP, asset backup, report image rendering) off the UI thread with progress; database writes on the UI thread through the manager.

## Review Focus

1. **A save that fails half-way** (disk full, DB error, cancel) leaves no rows and no files under `Assets/Images/` (staging folder deleted). → Task B4 `Failed_save_leaves_nothing_behind`.
2. **Patient text in unexpected fields** (name in Study Description, ID in Image Comments, private tags) never reaches a saved file. → Task B2 `Leftover_patient_text_is_removed`, `Private_tags_are_removed`.
3. **A client account** never sees another site's series, can't save, edit, delete or link, and the ZIP export refuses other sites. → Task B11 `Clients_see_only_their_sites_series`, `Client_writes_are_refused`.
4. **Deleting a unit or a draft session** with linked series: unit delete removes rows and files; draft delete unlinks and keeps; signed links can't be removed without an amendment reason. → Task B1 tests.
5. **Asset backup to an unavailable or full destination** reports the failure and never marks a partial run complete; it never deletes anything at the destination. → Task B13 `Unavailable_destination_is_reported`, `Nothing_is_deleted_at_the_destination`.

---

## File Structure

| File | Responsibility |
|---|---|
| `Models/Imaging/ImageSeries.cs` | `ImageSeries` record, `SeriesKinds`, `ImageSeriesFile`, `SavedAnnotation`. |
| `Models/Imaging/ImageSeriesManager.cs` | Tables, migrations, CRUD, links, baselines, annotations, access, audit, unit/session cleanup hooks. |
| `Services/Dicom/DicomAnonymiser.cs` | Profile, leftover check, UID mapping, source-UID hash, preview list. |
| `Services/Dicom/DicomBlackout.cs` | `RequiresBlackout`, apply rectangles to pixel data (uncompressed copy). |
| `Services/Imaging/SeriesSaver.cs` | Staging, anonymise, black-out, write, hash, register, move; progress and cancel. |
| `Services/Imaging/SeriesZipExporter.cs` | Download DICOM (ZIP) for a saved series. |
| `Services/Imaging/ReportImages.cs` | Key images and captions → PNG bytes for the test report. |
| `Services/AssetBackupService.cs` | Incremental copy of `Assets/`. |
| `ViewModels/SaveSeriesViewModel.cs`, `Views/SaveSeriesView.axaml(.cs)` | *Save to unit…* / *Add image series…* dialog. |
| `ViewModels/BlackoutEditorViewModel.cs`, `Views/BlackoutEditorView.axaml(.cs)` | Black-out rectangles. |
| `ViewModels/UnitImagesViewModel.cs`, `Views/UnitImagesPanel.axaml(.cs)` | Images tab (Equipment Manager and Client Report Viewer). |
| `Views/DicomViewerWindow.axaml(.cs)` | Window hosting `DicomViewerView` for saved series (read-only mode for clients). |
| Modified | `DicomViewerViewModel*`, `ViewerPaneViewModel*`, `DicomImageCanvas*`, `DicomViewerView.axaml(.cs)`, `ImageGeometry.cs`, `FrameCache.cs`, `Annotation.cs`, `DicomPixelLoader.cs`, `DicomSeriesLoader.cs`, `EquipmentManagerViewModel.cs` + view, `ClientReportViewerView.axaml`, `TestSessionEditorViewModel.cs` + view, `TestEntryViewModel` (in the editor file), `FollowUpViewModels.cs` + view, `QualityControlViewModels.cs` + view, `UnitTestingViewModel.cs`, `TestReportService.cs`, `BackupService.cs`, `AdminViewModels.cs` + `AdminView.axaml`, `DemoDataService.cs`, `EquipmentManager.cs` (`DeleteUnit`), `TestManager.cs` (`DeleteSession`), `DatabaseSchema.cs`, `GlobalConfig.cs` (`assetPath_Images`), docs. |
| Tests | `Tests/Olympus_2.Tests/Imaging/ViewerPolishTests.cs`, `ImageSeriesManagerTests.cs`, `AnonymiserTests.cs`, `BlackoutTests.cs`, `SeriesSaverTests.cs`, `SaveSeriesDialogTests.cs`, `UnitImagesTests.cs`, `ImageLinksTests.cs`, `ClientImagesTests.cs`, `ReportImagesTests.cs`, `AssetBackupTests.cs`, `DemoImagesTests.cs`. |

---

## Part 1 — Viewer polish (deferred minor findings)

### Task M1: Loading and decoding details (#8, #15, #17, #20)

**Files:** `Services/Dicom/DicomPixelLoader.cs`, `Services/Dicom/DicomSeriesLoader.cs`, `Models/Imaging/FrameCache.cs`, `Controls/DicomImageCanvas.cs`, `ViewModels/DicomViewerViewModel.cs`; Test `Imaging/ViewerPolishTests.cs`

**Interfaces:**
- `DicomPixelLoader`: when the syntax is encapsulated and `!DicomSetup.CodecsAvailable`, or the transcoder throws `DicomCodecException` whose message mentions no registered codec, throw `DicomPixelException("Codec not available for <syntax name>")`. Add `internal static Func<bool> CodecsAvailableProbe = () => DicomSetup.CodecsAvailable;` for the test.
- `DicomSeriesLoader.ScanAsync`: create and register each ZIP temp folder in the result **before** extracting; on `OperationCanceledException` or extraction failure delete the folders it created, then rethrow / report. `DicomViewerViewModel.ImportPathsAsync` deletes folders of a cancelled scan.
- `FrameCache.Dispose`: cancel, dispose `_life` and `_slots` after pending loads finish (`Task.WhenAll(pending).ContinueWith(dispose)`), and a load that completes after dispose doesn't add to `_frames` (`_disposed` flag checked under the lock).
- `DicomImageCanvas.Render`: `BitmapInterpolationMode.None` when `Scale >= 1`, `HighQuality` when `Scale < 1`.

- [ ] **Step 1: Failing tests:** `Missing_codec_says_codec_not_available` (probe returns false, `UndecodableSlice` → message starts `"Codec not available for"`); `Cancelled_zip_import_leaves_no_temp_folder` (cancel during scan of a ZIP → no folder under `%TEMP%/Olympus/ViewerImport` created by the test remains); `Frame_loaded_after_dispose_is_not_kept` (slow loader, dispose, release → `CachedBytes == 0`).
- [ ] **Step 2–4:** FAIL → implement → PASS (`--filter "FullyQualifiedName~ViewerPolishTests"`).

### Task M2: Geometry, labels and ROI text (#11, #12, #19)

**Files:** `Models/Imaging/ImageGeometry.cs`, `ViewModels/ViewerPaneViewModel.cs`, `Models/Imaging/Annotation.cs`; Test `ViewerPolishTests.cs`

**Interfaces:**
- `ImageGeometry.ToPatient` uses pixel centre `(p.X − 0.5, p.Y − 0.5)` × spacing (Image Position is the centre of pixel (0,0)); `FromPatient` adds 0.5 back. Existing round-trip test still passes; update `Patient_round_trip` expectations by −0.5 px.
- `ViewerPaneViewModel.PositionText`: axis letter from the dominant component of the normal: `"x = …"`, `"y = …"` or `"z = …"`; `"pos = …"` when no component exceeds 0.8.
- `Annotation.DetailText` (new, observable): for ROIs `"Min −998.0  Max 102.0  Pixels 78"`; empty otherwise. Measurements tab shows it under `ValueText`. `ValueText` unchanged (keeps PNG labels short).

- [ ] **Step 1: Failing tests:** `Patient_position_of_pixel_centre_zero_is_image_position` (`ToPatient(f, (0.5,0.5))` = Position); `Mirror_between_different_spacings_is_centred` (series A 0.5 mm, B 1.0 mm, same FOV: ROI centre maps to the same mm); `Coronal_position_text_uses_y`; `Roi_detail_text_has_min_max_pixels`.
- [ ] **Step 2–4:** FAIL → implement → PASS.

### Task M3: Interaction (#9, #10, #13, #14, #16, #18)

**Files:** `ViewModels/ViewerPaneViewModel*.cs`, `ViewModels/DicomViewerViewModel*.cs`, `Controls/DicomImageCanvas*.cs`, `Views/DicomViewerView.axaml(.cs)`, `Services/Imaging/ImageRenderer.cs`; Test `ViewerPolishTests.cs`

**Interfaces:**
- **Drop to import (#9):** `DicomViewerView` sets `DragDrop.AllowDrop`; `Drop` with files/folders → `ImportPathsAsync(paths)`; `DragOver` shows copy effect. Empty-pane text: "Drop DICOM files or folders here, or double-click a series in the list." VM method `Task ImportDroppedAsync(IEnumerable<string>)` (same as import; testable).
- **Pan sync (#10):** `ViewChangeKind.Pan`; pane `Pan(double dx, double dy, bool notify)` used by the canvas; sync copies `PanX/PanY` when `SyncZoom` is on.
- **Pending angle (#13):** `ViewerPaneViewModel.CancelPendingShape()` removes a two-point angle; called on slice change, `Load`, and when the page's `Tool` changes.
- **Keyboard (#14):** shortcuts apply only when focus is in a `DicomImageCanvas` or nowhere in an input control: skip when `e.Source` is `TextBox`, `Button`, `ListBoxItem`, `ComboBox`, `CheckBox`. Keys 1–6 map to presets 1–6.
- **Mirrors on reload (#16):** `Load` raises `AnnotationRemoved` for every annotation it clears (so other panes drop their mirrors).
- **Window LUT (#18):** `ImageRenderer.ToBgra` builds a 65 536-entry LUT when every value of the frame is an integer in [−32768, 32767] (flag computed once per frame, cached on `ImageFrame.IsIntegerValued`); otherwise maps directly. Output identical to the direct mapping.

- [ ] **Step 1: Failing tests:** `Dropped_folder_is_imported`; `Pan_syncs_when_sync_zoom_is_on`; `Pending_angle_is_removed_on_slice_change`; `Keys_are_ignored_when_a_button_has_focus` (headless: focus a toolbar button, press Space → cine not started); `Key_6_applies_sixth_preset`; `Loading_another_series_removes_its_mirrors`; `Lut_mapping_equals_direct_mapping` (random integer frame, 3 windows, byte-identical).
- [ ] **Step 2–4:** FAIL → implement → PASS.

⏹ **Build and full suite; commit** `DICOM Viewer: polish from the review (codec message, temp folders, geometry, keyboard, drop, LUT)`.

---

## Part 2 — Image series

### Task B1: Tables, manager, cleanup hooks

**Files:** Create `Models/Imaging/ImageSeries.cs`, `Models/Imaging/ImageSeriesManager.cs`; Modify `Data/DatabaseSchema.cs` (call after `InstrumentManager.CreateTables()`), `Data/GlobalConfig.cs` (`assetPath_Images` = `Assets/Images`, created in `EnsureFolders`, added to `AssetSubfolders`), `Models/EquipmentManager.cs` (`DeleteUnit` calls `ImageSeriesManager.DeleteForUnit(tx-less, unitId)` before its transaction, like reports), `Models/Testing/TestManager.cs` (`DeleteSession` calls `ImageSeriesManager.UnlinkSession(transaction, sessionId)` inside its transaction); Test `Imaging/ImageSeriesManagerTests.cs`

**Interfaces:**
- `public static class SeriesKinds { public const string Test = "Test"; public const string Artifact = "Artifact"; }`
- `public sealed record ImageSeries` (init properties): `int Id`, `string Uid`, `int UnitId`, `string Kind`, `string ScanSetting`, `string Modality`, `string? SeriesDescription`, `DateTime? AcquisitionDate`, `IReadOnlyDictionary<string,string> Technique`, `string? Manufacturer`, `string? Model`, `string? DeviceSerial`, `string? StationName`, `int ImageCount`, `long SizeBytes`, `string Folder` (relative), `bool Anonymised`, `bool BlackedOut`, `string SourceUidHash`, `bool IsBaseline`, `DateTime? BaselineSince`, `DateTime? BaselineUntil`, `int? TestSessionId`, `int? TestIssueId`, `int? QcRecordId`, `string? Description`, `string? Notes`, `string CreatedBy`, `DateTime CreatedAt`, `DateTime ModifiedAt`; computed `string KindText` ("Test series" / "Artifact record"), `string SizeText`, `bool FilesMissing` (set by manager on read when the folder is absent).
- `public sealed record ImageSeriesFile(int Id, string Uid, int SeriesId, int Index, string RelativePath, string Sha256, long SizeBytes)`.
- `public sealed record SavedAnnotation(int Id, string Uid, int SeriesId, int SliceIndex, string Kind, string GeometryJson, string Label, double? WindowCentre, double? WindowWidth, bool IsKeyImage)`.
- Tables: `ImageSeries` (columns as the record; `TechniqueJson`; indexes on `UnitID`, `(UnitID, ScanSetting)`, `TestSessionID`), `ImageSeriesFiles`, `ImageSeriesTests (ID, Uid, ImageSeriesID, TestSessionID, TestID, UNIQUE(ImageSeriesID, TestID))`, `ImageAnnotations`. All with `Uid`.
- `ImageSeriesManager` (static): `CreateTables()`; `int Register(ImageSeries s, IReadOnlyList<ImageSeriesFile> files, IReadOnlyList<string> testIds)` (one transaction, audit `Created` "Kind"/"ScanSetting"/"ImageCount"; returns id; `IsBaseline` handled as `SetBaseline`); `ImageSeries? Get(int id)`; `List<ImageSeries> ForUnit(int unitId)` (newest first; filtered for clients); `List<ImageSeries> ForSession(int sessionId)`; `List<ImageSeries> ForIssue(int issueId)`; `List<ImageSeries> ForQcRecord(int recordId)`; `List<ImageSeriesFile> Files(int seriesId)`; `IReadOnlyList<string> LinkedTests(int seriesId)`; `ImageSeries? FindBySourceHash(int unitId, string hash)`; `void UpdateDetails(int id, string scanSetting, string? description, string? notes)` (RecordChanges); `void LinkSession(int id, int? sessionId, IReadOnlyList<string> testIds, string? amendmentReason)` — refused (`InvalidOperationException` "This test is signed. Enter an amendment reason to change its images.") when the old or new session is signed and the reason is blank; with a reason audits `Amended` "Images" and bumps nothing else (the session's version is bumped by the next `SaveSession` amendment — the testing dialog saves both together); `void LinkIssue(int id, int? issueId)`; `void LinkQcRecord(int id, int? recordId)`; `void SetBaseline(int id, DateTime now)` (closes the previous baseline for the same unit + scan setting: `IsBaseline=0`, `BaselineUntil=now`; audit both); `List<ImageSeries> BaselineHistory(int unitId, string scanSetting)`; `ImageSeries? BaselineFor(int unitId, string scanSetting)`; `void Delete(int id)` — refused when linked to a signed session (message "Images linked to a signed test can't be deleted."); deletes rows, then files (folder) after commit; audit `Deleted` with `"Unit {u}, {kind}, {scan setting}, {n} images"`; `internal static void DeleteForUnit(int unitId)` (no signed check, rows + folders; used by `DeleteUnit` and demo removal); `internal static void UnlinkSession(SqliteTransaction tx, int sessionId)` (sets `TestSessionID` null, deletes `ImageSeriesTests` rows; audit `Changed` "TestSession"); `List<SavedAnnotation> Annotations(int seriesId)`; `void SaveAnnotations(int seriesId, int sliceIndex, IReadOnlyList<SavedAnnotation> annotations)` (replaces that slice's rows; refused for clients; not audited — working notes, like the viewer's measurements; key images audited `Changed` "KeyImage"); `long TotalSizeBytes()`, `long SizeForUnit(int unitId)`.
- Client filtering: every `For*` read joins `Units` and keeps rows whose `SiteID` is in `VisibleSiteIds`; for clients also drops test series linked to a non-Complete session.

- [ ] **Step 1: Failing tests:** `Tables_are_created_and_migration_is_idempotent` (old DB without the tables → `EnsureCreated` twice); `Register_inserts_rows_files_tests_and_audit`; `Setting_a_baseline_closes_the_previous_one`; `Baseline_history_keeps_every_baseline`; `Signed_session_links_need_an_amendment_reason`; `Series_linked_to_a_signed_test_cannot_be_deleted`; `Deleting_a_draft_session_unlinks_and_keeps_series`; `Deleting_a_unit_deletes_its_series_rows_and_folders`; `Duplicate_source_hash_is_found_per_unit`; `Annotations_round_trip_per_slice`; `Missing_folder_is_flagged_not_thrown`.
- [ ] **Step 2–4:** FAIL → implement → PASS (`--filter "FullyQualifiedName~ImageSeriesManagerTests"`).

### Task B2: `DicomAnonymiser`

**Files:** Create `Services/Dicom/DicomAnonymiser.cs`; Test `Imaging/AnonymiserTests.cs`

**Interfaces:**
- `public sealed record AnonymisationPreview(IReadOnlyList<(string Field, string Action)> Changes, IReadOnlyList<string> LeftoverHits)` — `Action` is `"Removed"`, `"Replaced with PHANTOM"`, `"New UID"`, `"Kept"`.
- `public sealed class DicomAnonymiser` — `DicomAnonymiser(string patientNameReplacement)`; `AnonymisationPreview Preview(DicomDataset sample)`; `DicomDataset Anonymise(DicomDataset source)` (clone; fo-dicom `DicomAnonymizer` with `SecurityProfileOptions.BasicProfile | RetainLongFullDates | RetainDeviceIdent`, one instance per series so UID replacement is consistent; afterwards re-add kept technique tags if the profile removed any, set Patient Name/ID (`PHANTOM`/`ANON`, ID = `OLY-<first 8 of new Study UID hash>`), remove every private tag, set `PatientIdentityRemoved = YES`, `DeidentificationMethod = "Olympus basic profile; dates and technique kept"`); `static string SourceUidHash(string seriesInstanceUid)` (SHA-256 hex, lower case).
- **Leftover check:** collect name parts (split Patient Name on `^`/space, parts ≥ 3 chars) and Patient ID from the source; after anonymising, scan every remaining string element (`DicomVR.IsString`) case-insensitively; remove matching elements and list them in `LeftoverHits` as `"(0008,1030) Study Description"`.

- [ ] **Step 1: Failing tests:** `Identifying_fields_are_removed_or_replaced` (each listed field); `Dates_and_technique_are_kept` (StudyDate, AcquisitionDate, kVp, CTDIvol, ConvolutionKernel, SliceThickness, PixelSpacing, ImagePositionPatient, Manufacturer, DeviceSerialNumber, StationName); `Uids_are_consistent_within_a_series` (two slices → same new Series/Study/FrameOfReference UID, distinct SOP UIDs, none equal to the source); `Leftover_patient_text_is_removed` (`StudyDescription = "CT for TEST PHANTOM"`, `ImageComments = "SYN-0001"`); `Private_tags_are_removed`; `Test_series_name_is_PHANTOM_and_artifact_is_ANON`; `Preview_lists_changes`; `Source_hash_is_stable_sha256`.
- [ ] **Step 2–4:** FAIL → implement → PASS.

### Task B3: `DicomBlackout`

**Files:** Create `Services/Dicom/DicomBlackout.cs`; Modify `Services/Imaging/SyntheticDicom.cs` (add `UltrasoundSlice(burnedIn: "YES"|null, withRegions: bool)` with a Sequence of Ultrasound Regions); Test `Imaging/BlackoutTests.cs`

**Interfaces:**
- `public readonly record struct BlackoutRect(int X, int Y, int Width, int Height)`; `public sealed record BlackoutPlan(IReadOnlyList<BlackoutRect> AllFrames, IReadOnlyDictionary<int, IReadOnlyList<BlackoutRect>> PerFrame)` (frame index across the series).
- `static class DicomBlackout`: `bool RequiresBlackout(DicomHeader h)` (Global Constraints rule); `IReadOnlyList<BlackoutRect> SuggestFromUltrasoundRegions(DicomDataset ds)` (rectangles covering everything outside the union of `RegionLocationMinX0/MinY0/MaxX1/MaxY1`); `DicomDataset Apply(DicomDataset source, int firstFrameIndex, BlackoutPlan plan)` — decodes to Explicit VR Little Endian if encapsulated, sets every sample inside the rectangles to the minimum stored value (0 for unsigned; −2^(bits−1) for signed; 0 for each RGB channel), clamps rectangles to the image, sets `BurnedInAnnotation = NO`, returns a new dataset.

- [ ] **Step 1: Failing tests:** `Rule_requires_blackout_for_us_secondary_capture_and_yes`; `Rule_does_not_require_for_ct_with_no`; `Pixels_inside_rectangles_are_zeroed_outside_unchanged`; `Signed_pixels_use_the_minimum`; `Rgb_channels_are_zeroed`; `Per_frame_rectangles_apply_to_their_frame_only` (multi-frame); `Burned_in_flag_becomes_NO`; `Ultrasound_regions_suggest_outside_rectangles`; `Rectangles_outside_the_image_are_clamped`.
- [ ] **Step 2–4:** FAIL → implement → PASS.

⏹ **Build and full suite; commit** `Image series: tables and manager, anonymiser and black-out`. Glossary rows (spec §3: image series, series kind, test series, artifact record, scan setting, baseline series, annotation (saved), key image, black-out) and overloaded rows *series*, *baseline* updated in this commit.

### Task B4: `SeriesSaver`

**Files:** Create `Services/Imaging/SeriesSaver.cs`; Test `Imaging/SeriesSaverTests.cs`

**Interfaces:**
- `public sealed record SaveSeriesRequest(ImportedSeries Series, int UnitId, string Kind, string ScanSetting, bool MarkBaseline, int? TestSessionId, IReadOnlyList<string> TestIds, int? TestIssueId, int? QcRecordId, string? Description, string? Notes, BlackoutPlan? Blackout, string? AmendmentReason)`.
- `public sealed record SaveSeriesResult(int SeriesId, int Files, long Bytes, IReadOnlyList<string> LeftoverHits)`.
- `static class SeriesSaver`: `Task<SaveSeriesResult> SaveAsync(SaveSeriesRequest r, IProgress<int>? filesDone, CancellationToken ct, DateTime? now = null)`:
  1. Refuse (`InvalidOperationException`) when `Kind == Test` is requested for a series the caller didn't confirm as phantom (the dialog enforces; the saver checks `r.Kind` is a known kind), when black-out is required and `Blackout` is null ("Black out burned-in text before saving."), or when `FindBySourceHash` finds the series on this unit ("Already saved to <unit> on <date>.").
  2. Off the UI thread: staging folder `Assets/Images/.staging/<guid>`; for each frame source file in slice order: read full dataset, black-out (if planned), anonymise (one `DicomAnonymiser` for the series), write `0001.dcm…` (keep the source transfer syntax unless black-out decoded it), SHA-256 + size; report progress; honour `ct`.
  3. On the UI thread: `ImageSeriesManager.Register(…)` with folder `Images/<unitId>/<seriesUid>` and files; then `Directory.Move(staging, final)`; if the move fails, delete the rows (`ImageSeriesManager.DeleteForSeries` internal) and the staging folder and rethrow.
  4. Any failure or cancel: delete the staging folder; no rows.
  - Technique, device and acquisition date come from the first slice's `DicomHeader`; `ImageCount` = frames.

- [ ] **Step 1: Failing tests:** `Saved_files_are_anonymised_and_registered` (re-read saved files: no `TEST^PHANTOM`, `SYN-0001`, `Synthetic Hospital`; hashes match file contents); `Kept_compression_without_blackout` (RLE source stays RLE); `Blackout_series_is_saved_uncompressed_with_flag_NO`; `Blackout_required_but_missing_is_refused`; `Duplicate_is_refused_with_where_it_is`; `Cancel_leaves_nothing_behind`; `Failed_save_leaves_nothing_behind` (make the final `Assets/Images/<unitId>` path an existing *file* so the move fails after the rows are written → no rows, no staging folder); `Baseline_and_links_are_applied`.
- [ ] **Step 2–4:** FAIL → implement → PASS.

### Task B5: *Save to unit…* / *Add image series…* dialog

**Files:** Create `ViewModels/SaveSeriesViewModel.cs`, `Views/SaveSeriesView.axaml(.cs)`; Modify `ViewModels/DicomViewerViewModel.cs` (+ `Save to unit…` toolbar button, `Dialog` manager on the page, registration), `Views/DicomViewerView.axaml`; Test `Imaging/SaveSeriesDialogTests.cs`

**Interfaces:**
- `public sealed partial class SaveSeriesViewModel : ViewModelBase` — ctor `(DialogManager dialog, IReadOnlyList<ImportedSeries> series, SaveSeriesContext? context = null)` where `public sealed record SaveSeriesContext(int UnitId, int? TestSessionId, string? Kind)` pre-fills and locks unit/session/kind (testing dialog, Daily QC).
- Properties: `Sites`, `SelectedSite`, `Units` (of site), `SelectedUnit` (pre-selected by `DeviceSerial` = unit serial, then `StationName` = unit serial/room, else none); `Rows` (one `SaveSeriesRow` per series: `Include`, `Title`, `ScanSetting` editable combo, `MarkBaseline`, `ReplacesBaselineText`, `NeedsBlackout`, `BlackoutDone`, `Status`); `Kind` (`Test`/`Artifact`); `IsPhantomConfirmed` (required for Test); `Description` (required for Artifact); `ScanSettingOptions` (existing scan settings of the unit + for CT the four CT default protocol names from `CtProtocols` + "Daily water"); `Sessions` (unit's sessions, drafts first then latest 10; "None"); `SelectedSession`; `Tests` (`SelectableTest(Id, Name, IsSelected)` from the protocol, when a session is chosen); `Issues` (open follow-ups of the unit; "None"); `SelectedIssue`; `AmendmentReason` (visible when the session is signed); `PreviewText` (from `DicomAnonymiser.Preview` of the first row); `CanSave`; `ValidationMessage`; `Progress`; commands `BlackOut(row)` (opens `BlackoutEditorViewModel`), `Save`, `Cancel`. `Result`: list of saved ids.
- Validation messages (exact): "Choose a unit.", "Tick “This is a phantom / QA acquisition” to save a test series.", "Describe the artifact or image quality problem.", "Black out burned-in text first: <series>.", "Enter an amendment reason: this test is signed."

- [ ] **Step 1: Failing tests:** `Unit_is_preselected_by_device_serial`; `Test_series_needs_phantom_tick`; `Artifact_needs_description`; `Blackout_required_blocks_save`; `Baseline_tick_shows_the_one_it_replaces`; `Ct_unit_offers_ct_default_protocol_names`; `Signed_session_needs_amendment_reason`; `Save_registers_each_included_series` (integration, real DB); `Context_locks_unit_session_and_kind`.
- [ ] **Step 2–4:** FAIL → implement → PASS.

⏹ **Build and full suite; commit** `Image series: saver and save dialog`.

### Task B6: Black-out editor

**Files:** Create `ViewModels/BlackoutEditorViewModel.cs`, `Views/BlackoutEditorView.axaml(.cs)`; Modify `Controls/DicomImageCanvas.Tools.cs` (rectangle tool reused in a `BlackoutMode`); Test `Imaging/BlackoutTests.cs`

**Interfaces:**
- `public sealed partial class BlackoutEditorViewModel : ViewModelBase` — ctor `(DialogManager dialog, ImportedSeries series)`; embeds one `ViewerPaneViewModel` (`Pane`); `ObservableCollection<BlackoutRegionItem> Regions` (`Rect`, `AllFrames` bool, `FrameIndex`); `SuggestFromRegions` command (ultrasound); `ApplyToAll` toggle for new rectangles; `PreviewBlackout` bool (pane renders black boxes); `IsConfirmed` ("No identifying text remains") required; `Result` → `BlackoutPlan`.
- Canvas: when `Pane.BlackoutPreview` (new, `IReadOnlyList<BlackoutRect>?`) is set, the renderer fills those rectangles black after window/level.

- [ ] **Step 1: Failing tests:** `Suggested_regions_cover_outside_the_ultrasound_region`; `Drawn_rectangle_becomes_plan_entry` (pane API `BeginShape(Rectangle…)` in blackout mode → region); `Confirm_is_required`; `Preview_hides_pixels` (headless render, rectangle area black).
- [ ] **Step 2–4:** FAIL → implement → PASS.

### Task B7: Saved series in the viewer

**Files:** Create `Views/DicomViewerWindow.axaml(.cs)`; Modify `ViewModels/DicomViewerViewModel*.cs`, `ViewModels/ViewerPaneViewModel*.cs`, `Views/DicomViewerView.axaml`; Test `Imaging/UnitImagesTests.cs`

**Interfaces:**
- `DicomViewerViewModel` ctor overload `(ViewerHostOptions options)` with `public sealed record ViewerHostOptions(bool ReadOnly, bool SaveAnnotations)`; `ReadOnly` hides import, *Save to unit…*, *Mark as key image*, *Mark as baseline*; clients: `ReadOnly = true, SaveAnnotations = false`.
- `Task OpenSavedAsync(ImageSeries s, ViewerPaneViewModel? pane = null)` — scans the series folder (`DicomSeriesLoader`), loads into the pane, sets `pane.SavedSeries = s`, restores `SavedAnnotation`s per slice (geometry JSON = kind + points); missing files → `StatusText` "Some files of this series are missing." and shows what exists.
- Annotation persistence: when `SaveAnnotations` and `pane.SavedSeries` is set, the page saves the slice's non-mirror annotations through `ImageSeriesManager.SaveAnnotations` 500 ms after the last change (completed/moved/removed/label), and on `Dispose`.
- *Compare with baseline* (page command, enabled when the active pane has a saved test series): `Layout = 2` if 1; opens `BaselineFor(unit, scanSetting)` in the other pane; sync slices on; status "No baseline for <scan setting> yet." when none.
- *Mark as key image* (page command): saves a `SavedAnnotation` with `Kind = "KeyImage"`, current slice and window; toggles off if one exists for the slice.
- `DicomViewerWindow` — `static void Show(Window owner, DicomViewerViewModel vm)`; title "<unit label> · <scan setting>"; size 80 % of owner; disposes the VM on close.

- [ ] **Step 1: Failing tests:** `Open_saved_series_restores_its_annotations`; `Annotations_are_saved_after_a_change` (await debounce); `Read_only_viewer_hides_editing_commands`; `Compare_with_baseline_opens_it_beside`; `No_baseline_message`; `Key_image_toggles`; `Missing_files_are_reported`.
- [ ] **Step 2–4:** FAIL → implement → PASS.

⏹ **Build and full suite; commit** `Image series: black-out editor and saved series in the viewer`.

### Task B8: Unit › Images tab

**Files:** Create `ViewModels/UnitImagesViewModel.cs`, `Views/UnitImagesPanel.axaml(.cs)`, `Services/Imaging/SeriesZipExporter.cs`; Modify `ViewModels/EquipmentManagerViewModel.cs` (child `Images`, loaded beside `Testing.Load`, new tab **appended after Reports**, index 5), `Views/EquipmentManagerView.axaml`; Test `Imaging/UnitImagesTests.cs`

**Interfaces:**
- `public sealed partial class UnitImagesViewModel : ViewModelBase` — ctor `(DialogManager dialog, bool readOnly, Action<string,string,bool> notify)`; `Load(Units? unit, Sites? site)`; `Groups` (`ImageSeriesGroup(ScanSetting, Items)`, artifact records last under "Artifact records"); `Selected`; `BaselineHistory` (for the selected item's scan setting); `StorageText` ("This unit's images use 1.2 GB"); commands `Open`, `CompareWithBaseline`, `MarkAsBaseline`, `EditDetails` (small dialog: scan setting, description, notes), `Delete` (confirm; signed refusal shown as toast), `DownloadZip`, `AddImageSeries` (pick files/folder → scan → `SaveSeriesViewModel` with context unit).
- `SeriesZipExporter.ExportAsync(ImageSeries s, Stream destination, IProgress<int>?, CancellationToken)` — entries `<scan setting>/<0001.dcm>…` + `README.txt` ("Anonymised by Olympus <date>; dates and technique kept."); refused for series outside `VisibleSiteIds`.

- [ ] **Step 1: Failing tests:** `Groups_by_scan_setting_with_artifacts_last`; `Mark_as_baseline_updates_badge_and_history`; `Delete_refused_for_signed_link_shows_message`; `Zip_contains_all_files_and_readme`; `Storage_text_sums_sizes`; page-open test: `EquipmentManagerViewModel` still opens (existing `PageOpeningTests`).
- [ ] **Step 2–4:** FAIL → implement → PASS.

### Task B9: Testing dialog › Images tab

**Files:** Modify `ViewModels/TestSessionEditorViewModel.cs` (+ `TestEntryViewModel`), `Views/TestSessionEditorView.axaml`, `ViewModels/UnitTestingViewModel.cs`; Test `Imaging/ImageLinksTests.cs`

**Interfaces:**
- Editor: `ImagesTab = 4` (after Test Equipment); `ObservableCollection<ImageSeries> LinkedSeries`; commands `AddImageSeries` (picker → scan → `SaveSeriesViewModel` with `SaveSeriesContext(unit, session, Test)`; a new unsaved session is saved as Draft first, with the message "Saved as a draft so the images can be linked."), `AddFromUnitLibrary` (pick from `ForUnit` not linked), `Unlink`, `OpenSeries` (viewer window, test's linked slice if any). Signed session: unlink/add require `AmendmentReason` (existing field) and call `LinkSession(…, reason)`; the amendment is completed by the existing *Save Amendment*.
- `TestEntryViewModel.ImageCount`, `HasImages`, `OpenImagesCommand` — chip "🖼 n" beside the test name opens the first linked series.

- [ ] **Step 1: Failing tests:** `Images_tab_lists_linked_series`; `Add_from_library_links_series_and_tests`; `Unlink_on_signed_test_needs_reason`; `New_test_is_saved_as_draft_before_linking`; `Test_entry_shows_image_count`.
- [ ] **Step 2–4:** FAIL → implement → PASS.

⏹ **Build and full suite; commit** `Image series: Images tab and testing dialog links`.

### Task B10: Follow-ups and Daily QC links

**Files:** Modify `ViewModels/FollowUpViewModels.cs` + `Views/FollowUpsView.axaml`, `ViewModels/QualityControlViewModels.cs` + `Views/QualityControlView.axaml`, `ViewModels/SaveSeriesViewModel.cs` (QC context); Test `Imaging/ImageLinksTests.cs`

**Interfaces:**
- Follow-ups: each row shows `ArtifactCount`; detail panel lists `ImageSeriesManager.ForIssue(id)` with *Open*; command *Link artifact record…* (choose from the unit's artifact records). An artifact record is linked to an **existing** follow-up only (follow-ups are created from failed test results; `TestIssues.SessionID` is required) — see Ruling R1.
- Daily QC history row: *Attach image series…* (picker → scan → save dialog with `SaveSeriesContext(unit, null, Test)` and `QcRecordId`), *Open images* when `ForQcRecord` is not empty.

- [ ] **Step 1: Failing tests:** `Follow_up_lists_linked_artifact_records`; `Link_artifact_record_to_follow_up_is_audited`; `Qc_record_attach_links_series`; `Qc_row_shows_open_images_when_linked`.
- [ ] **Step 2–4:** FAIL → implement → PASS.

### Task B11: Client Report Viewer › Images tab

**Files:** Modify `Views/ClientReportViewerView.axaml` (tab appended after Reports, index 6), `ViewModels/ClientReportViewerViewModel.cs` (child `Images` read-only via the inherited wiring), `ViewModels/EquipmentManagerViewModel.cs` (create `Images` with `IsReadOnly`); Test `Imaging/ClientImagesTests.cs`

**Interfaces:** `UnitImagesViewModel` read-only: only *Open* (viewer with `ReadOnly = true, SaveAnnotations = false`) and *Download DICOM (ZIP)*. ZIP downloads by clients are written to the app log (`LogService.Info("[Olympus] Client <user> downloaded series <uid>")`).

- [ ] **Step 1: Failing tests:** `Clients_see_only_their_sites_series`; `Clients_do_not_see_test_series_of_draft_sessions`; `Client_writes_are_refused` (Register, UpdateDetails, LinkSession, SetBaseline, Delete, SaveAnnotations → `UnauthorizedAccessException`); `Client_zip_of_other_site_is_refused`; `Client_viewer_is_read_only`.
- [ ] **Step 2–4:** FAIL → implement → PASS.

⏹ **Build and full suite; commit** `Image series: follow-ups, Daily QC and client access`.

### Task B12: Key images in the test report

**Files:** Create `Services/Imaging/ReportImages.cs`; Modify `Services/TestReportService.cs` (`TestReportData` gains `IReadOnlyList<ReportImage> Images` with default empty; new `Images` section after `Readings`, two per row, caption under each), `ViewModels/UnitTestingViewModel.cs` (`ViewReport`/`ExportReport` build images off the UI thread), `Views/TestSessionEditorView.axaml` (Images tab: *Show in report* tick per key image); Test `Imaging/ReportImagesTests.cs`

**Interfaces:**
- `public sealed record ReportImage(byte[] Png, string Caption)`.
- `static class ReportImages`: `Task<IReadOnlyList<ReportImage>> ForSessionAsync(int sessionId, CancellationToken ct)` — for each series linked to the session, each `KeyImage` annotation: load the slice (`DicomPixelLoader`), render with `ImageRenderer.RenderPng(frame, window, false, slice annotations, corners, scale: 1)`, cap width at 1024 px; caption `"<scan setting> · slice n/N · <position> · <ROI values>"`. Missing files → skipped with a caption "Image file missing: <scan setting> slice n".

- [ ] **Step 1: Failing tests:** `Key_images_render_with_captions`; `Report_pdf_contains_images_section` (no new dependency: `GeneratePdf` succeeds and its length grows by more than half the PNG bytes compared with the same report without images); `Missing_file_gives_a_caption_not_an_exception`; `No_key_images_no_section`.
- [ ] **Step 2–4:** FAIL → implement → PASS.

### Task B13: Asset backup

**Files:** Create `Services/AssetBackupService.cs`; Modify `Services/BackupService.cs` (`BackupSettings.AssetBackupFolder` string?, `AssetBackupAfterAutomatic` bool, `LastAssetBackup` DateTime?), `ViewModels/AdminViewModels.cs`, `Views/AdminView.axaml` (Backups panel: "Asset backup" group with folder picker, *Back up assets now*, tick "after each automatic backup", last-run text, storage used: `ImageSeriesManager.TotalSizeBytes()` and the whole `Assets/` size), `App.axaml.cs` (after `RunScheduledBackup`/`RunExitBackup`, run asset backup when ticked, off the UI thread, logged); Test `Imaging/AssetBackupTests.cs`

**Interfaces:**
- `public sealed record AssetBackupResult(int Copied, int Skipped, long Bytes, IReadOnlyList<string> Errors, bool Completed)`.
- `static class AssetBackupService`: `Task<AssetBackupResult> RunAsync(string destination, IProgress<(int Done, int Total)>? progress, CancellationToken ct)` — walks `GlobalConfig.assetsRoot` (skips `Images/.staging`), copies a file when the destination copy is missing or differs in size or last-write time (copies to `<name>.partial` then renames; sets last-write time); never deletes; destination missing/unwritable → `Completed=false`, error "The backup folder isn't available: <path>"; `Settings.LastAssetBackup` set only when `Completed`.

- [ ] **Step 1: Failing tests:** `First_run_copies_everything`; `Second_run_copies_only_changed_files`; `Nothing_is_deleted_at_the_destination`; `Unavailable_destination_is_reported`; `Staging_folder_is_skipped`; `Partial_files_never_remain_after_success`.
- [ ] **Step 2–4:** FAIL → implement → PASS.

⏹ **Build and full suite; commit** `Image series: key images in reports and asset backup`.

### Task B14: Demonstration data

**Files:** Modify `Services/DemoDataService.cs`, `Services/Imaging/SyntheticDicom.cs` (`RingArtifact` HU function), `Models/Imaging/ImageSeriesManager.cs` (`DeleteForUnit` already used by `DeleteUnit`); Test `Imaging/DemoImagesTests.cs`

**Interfaces:** `DemoDataResult` gains `int ImageSeries`. `Add` (after sessions): for DEMO-CT-401, -402, -904: per year's session, synthetic CT series "ACR – Adult abdomen" (8 slices, 256 matrix) and "Daily water" (4 slices), linked to that session; the first year's marked baseline; DEMO-CT-401's latest year has +6 HU drift in the disc; DEMO-MR-501: "ACR – T1" and "ACR – T2" MR series (`MonoSlice` grid-based) per year; one artifact record on DEMO-CT-402 (ring artifact, description "Ring artifact at the isocentre", linked to an open follow-up if DEMO-CT-402 has one). All saved through `SeriesSaver` (so they are anonymised like real data). `Remove` is unchanged in shape: `DeleteUnit` → `DeleteForUnit` removes rows and folders. Ruling R2: ACR-geometry phantoms arrive with sub-project C; B uses the existing disc phantom labelled with ACR scan settings.

- [ ] **Step 1: Failing tests:** `Demo_add_creates_series_and_baselines`; `Demo_remove_deletes_series_rows_and_folders`; `Demo_series_are_anonymised`; extend existing `Demonstration_data_is_added_once_and_removed_cleanly` to assert `ImageSeries` count returns to 0 and `Assets/Images/<unit>` folders are gone.
- [ ] **Step 2–4:** FAIL → implement → PASS.

### Task B15: Documentation and final checks

- [ ] `glossary.md`: spec §3 rows not yet added; Known drift: none expected.
- [ ] `architecture.md`: decision rows (next free numbers): *image series stored anonymised in the asset folder; files registered with SHA-256 (narrows the DICOM import plan's decision 6)*; *baseline per unit and scan setting, history kept*; *incremental asset backup, never deletes at the destination*. §1 system context: patient-data line states the anonymisation rule. §3 module row *Imaging*: add tables and view models. §5.1 storage: `Assets/Images/`. §6.6: asset backup. §12 debt: new row "`DeleteUnit`/`DeleteSession` don't remove `TestIssues`, `QcChecks`, `QcRecords`, dose reports or shielding designs of the unit" (found while planning; not fixed here).
- [ ] `CODEBASE.md`: §8.17 extended (saving, anonymisation, black-out, Images tab, links, key images, asset backup), §15 row; spec §13 batches B1–B4 marked done.
- [ ] `--no-incremental` build 0 warnings; full suite green; check `Logs/olympus-<today>.log` for new `[ERROR]` lines if the app was run; delete temp folders created by tests.
- [ ] **Commit** `Image series: documentation`. Update `claude/dicom-import-plan.md` shared section (decision 6 narrowing recorded as Dn).

---

## Rulings in this plan (for the user to confirm)

- **R1 — Artifact records link to existing follow-ups only.** Follow-ups are created from failed test results (`TestIssues.SessionID` is required and SQLite can't relax a NOT NULL column in place). Opening a new follow-up from an artifact needs a follow-up without a test session: a separate change to `TestIssues` (new table shape or a placeholder session). Cost if you want it now: one more task (table rebuild migration + Follow-ups page changes).
- **R2 — Demonstration series use the existing synthetic disc phantom** with ACR scan-setting labels; real ACR geometry comes with sub-project C (or from the phantom simulation plan's S4 CT simulator, which can produce ACR-like series once built — worth deciding before C).
- **R3 — Saved measurements are working notes, not audited** (like the viewer's), except key-image changes, which affect reports and are audited.
- **R4 — Viewer for saved series opens in its own window** (`DicomViewerWindow`) rather than navigating to the DICOM Viewer page, so clients (who can't open that page) and the testing dialog can use it without losing their place.
