# Code review, 20 November 2026

Whole-repository review of Olympus at commit `0d8c37f` (version 2.9.3): 1,714 source files, about 277,000 lines of C#, XAML and WGSL across the desktop app, the simulation libraries, the sync service, the tools and the three test projects.

**Notes only.** No application code, tests or settings were changed. Nothing was built or run: every finding comes from reading and tracing the code, so each carries a confidence level and what was not checked.

## Summary

**Two P1 bugs, both confirmed three times over:**

- **A14-21, shielding lead equivalent.** For a non-lead primary barrier with *Custom* preshielding, the custom value (typed in mm of the barrier material) is subtracted from the lead thickness as if it were mm of lead (`Services/ShieldingConstants.cs:524-531`). 30 mm of concrete preshielding is credited as 30 mm Pb. The understated value is stored as the required lead equivalent and is what shielding verification compares against, so a barrier that is too thin can pass.
- **A14-01, manual database backup.** Admin › Back up database deletes the chosen file first, with no check that it is not the live database (`Services/BackupService.cs:161-164`; `Restore` has the check). Picking `Olympus2.db` in the data folder on macOS or Linux unlinks the open database: the app keeps writing to a file that no longer has a name, and the data is gone at the next start.

**The pattern behind most of the P2 bugs** is one of five things:

1. **Regulated records changed with a thin audit line**: amended shielding verifications (A04-17), key images of a signed test (A04-23), shielding design inputs (A05-02).
2. **Checks that live only in the view model**: duplicate serial on unit edit (A20-02), task approval (A05-01, A21-03), restore and demonstration data (A17-28).
3. **Several writes that should be one transaction**: account save (A20-03), New Draft From (A23-04), task save then card move (A19-01).
4. **Editors that change the live list object before the save succeeds**: unit, site and others (A19-03, A20-01).
5. **Numbers and culture**: decimal-comma input split or stored as typed (A18-19, A05-04), meter units dropped (A14-15).

**Speed.** The biggest wins are in test entry and the test designer: formulas are re-lexed and re-parsed on every evaluation (A07-01), the page dependency graph is rebuilt on every call (A07-02, A20-04), bulk fills re-evaluate the whole suite once per reading (A20-05), and every designer edit re-validates or JSON-clones the whole suite on the UI thread (A22-24 and neighbours). Elsewhere: N+1 queries on the QC and Follow-ups pages (A04-11, A17-23, A18-14), photos decoded on the UI thread (A14-18), and the floorplan recomputing every barrier outline on each pointer move (A02-26, A18-31).

**Simplification.** The same code exists in several copies in a few places that are worth one shared piece each: the drag-start gesture (six views, A02-04), the site picker (Shielding and Equipment Manager, A19-04), the component and reference-model editors (A18-18), the photon-transport loop (scatter and dose, A13-03), the per-`PropertyKind` rules (three validators that already disagree, A06-03), and the QC "done / missed / out of limit" rule (three versions, A04-12).

**One thing to decide rather than fix:** `GlobalConfig.appState` is never set to `"Prod"`, so every installation uses `Olympus2_Test.db` (A01-01). It is consistent, so no data is at risk, but the Prod path is dead code and the sync design assumes it.

## How it was done

1. The repository was split into 36 slices. One reviewer read every file of a slice in full and wrote findings with file and line, evidence, a failure scenario and a direction.
2. Every finding first rated as a P2 bug in application code (61) was then re-traced from scratch by a second, stronger model that was told to try to refute it. Its verdict is recorded with the finding as a **Verification** line.
3. The lead reviewer read the two findings raised to P1 against the code again.

Verification changed a lot: of 61 claims, 44 were confirmed, 9 depend on runtime behaviour that reading cannot settle, 8 were refuted or by design, and many were lowered to P3. **P3 findings and all non-bug findings were not verified a second time**: treat them as leads.

## Counts

| Category | P1 | P2 | P3 | Total |
|---|---|---|---|---|
| BUG | 2 | 36 | 242 | 280 |
| PERF | 0 | 29 | 106 | 135 |
| CONSISTENCY | 0 | 16 | 182 | 198 |
| SPAGHETTI | 0 | 3 | 18 | 21 |
| DEAD | 0 | 0 | 71 | 71 |
| **Total** | 2 | 84 | 619 | 705 |

Severities are after verification; fully refuted claims are left out of the counts but stay in the notes with their verdict. BUG = wrong result, crash, data loss, leak or race. PERF = repeated or avoidable work. CONSISTENCY = one thing done several ways, or near-duplicate code that should be one function. SPAGHETTI = tangled or oversized code. DEAD = unused code and stale comments.

## Where the notes are

| File | Area | Findings |
|---|---|---|
| [01-app-shell-data-controls.md](01-app-shell-data-controls.md) | Application shell, data layer, styles, controls | 71 |
| [02-models.md](02-models.md) | Models and managers | 138 |
| [03-services.md](03-services.md) | Services | 73 |
| [04-viewmodels.md](04-viewmodels.md) | View models | 207 |
| [05-views.md](05-views.md) | Views | 59 |
| [06-simulation.md](06-simulation.md) | Simulation libraries | 85 |
| [07-tests.md](07-tests.md) | Test projects | 75 |

## 1. Bugs

### 1.1 Confirmed, P1 and P2

Fix these first. The two P1 items were read a third time by the lead.

| Finding | Severity | Verdict | What | Where |
|---|---|---|---|---|
| [A14-01](03-services.md#a14-01--bug--p2--manual-back-up-database-can-delete-the-live-database-when-the-picked-file-is-the-live-db) | P1 | CONFIRMED | Manual "Back up database" can delete the live database when the picked file is the live DB | `Services/BackupService.cs:161-164` (`BackupTo`); caller `ViewModels/AdminViewModel.cs:295` (via … |
| [A14-21](03-services.md#a14-21--bug--p2--lead-equivalent-subtracts-the-custom-preshielding-typed-in-mm-of-the-barrier-material-as-if-it-were-mm-of-lead) | P1 | CONFIRMED | Lead equivalent subtracts the "custom preshielding" typed in mm of the barrier material as if it were mm of lead | `Services/ShieldingConstants.cs:524-531` (call at `:528`), `PreshieldingAmount` at `:545-549` |
| [A04-17](02-models.md#a04-17--bug--p2--amending-a-signed-verification-overwrites-the-readings-and-the-audit-trail-records-only-counts-and-a-few-header-fields) | P2 | CONFIRMED | Amending a signed verification overwrites the readings, and the audit trail records only counts and a few header fields | `Models/Shielding/ShieldingVerificationManager.cs:404` (`DeleteRows` then re-insert), `:498-525` (audited fields) |
| [A04-23](02-models.md#a04-23--bug--p2--saveannotations-lets-a-signed-tests-key-images-be-edited-without-an-amendment-reason) | P2 | CONFIRMED | SaveAnnotations lets a signed test's key images be edited without an amendment reason | `Models/Imaging/ImageSeriesManager.cs:534-538` (guard), `:541-551` (delete and re-insert), `:552-554` (audit) |
| [A05-02](02-models.md#a05-02--bug--p2--shielding-design-audit-trail-omits-the-inputs-that-decide-required-thickness) | P2 | CONFIRMED | Shielding design audit trail omits the inputs that decide required thickness | `Models/ShieldingManager.cs:268-280` (`UpdateDesign`), barrier rewrite at `:259-267` |
| [A08-01](02-models.md#a08-01--bug--p2--library-add-to-suite-gives-the-copied-test-an-id-with-an-underscore-which-the-id-rule-rejects) | P2 | CONFIRMED | Library "Add to suite" gives the copied test an id with an underscore, which the id rule rejects | `Models/Testing/Suites/TestPageCopier.cs:12-18` (`Unique`), `:22` (`copy.Id = Unique(...)`); consumer … |
| [A09-01](02-models.md#a09-01--bug--p2--start-from-last-copies-from-a-partial-retest-session-so-most-tests-start-blank) | P2 | CONFIRMED | "Start from last" copies from a partial retest session, so most tests start blank | `Models/Testing/TestManager.cs:159-164` (GetLatestCompleted), `Models/Testing/TestSessionFactory.cs:107-128` … |
| [A09-02](02-models.md#a09-02--bug--p2--sync-service-sign-in-and-password-endpoints-have-no-throttling-or-lockout) | P2 | CONFIRMED | Sync service sign-in and password endpoints have no throttling or lockout | `Olympus.SyncService/Endpoints/SyncEndpoints.cs:38-61` (`/auth/login`, `/auth/password`), … |
| [A09-03](02-models.md#a09-03--bug--p2--backupjob-can-stop-the-whole-service-on-a-file-permission-error) | P2 | CONFIRMED | BackupJob can stop the whole service on a file-permission error | `Olympus.SyncService/BackupJob.cs:47-54` and `:34-35` |
| [A11-01](06-simulation.md#a11-01--bug--p2--iterative-safireadmire-style-result-is-served-from-cache-after-an-mas-change-when-quantum-noise-is-off) | P2 | CONFIRMED | Iterative (SAFIRE/ADMIRE-style) result is served from cache after an mAs change when quantum noise is off | `Olympus.Simulation/Pipeline/CtAcquisitionPipeline.cs:134-143` (noise key), `:153-155` (reconstruct key); … |
| [A13-01](06-simulation.md#a13-01--bug--p2--admire-style-reconstruction-aborts-on-any-slice-that-contains-no-object-ray) | P2 | CONFIRMED | ADMIRE-style reconstruction aborts on any slice that contains no object ray | `Olympus.Simulation/Physics/Ct/SiemensStyleIr.Admire.cs:106` (thrown); reached from … |
| [A14-15](03-services.md#a14-15--bug--p2--meter-csv-import-drops-each-readings-unit-so-a-mgy-file-fills-a-ugy-field-unchanged) | P2 | CONFIRMED | Meter CSV import drops each reading's unit, so a mGy file fills a uGy field unchanged | `Services/MeterImport.cs:64,74-75` (unit read into `MeterReading.Unit`); consumer … |
| [A14-22](03-services.md#a14-22--bug--p2--a-malformed-radionuclide-datajson-silently-reverts-all-expert-overrides-to-the-built-in-table) | P2 | CONFIRMED | A malformed `radionuclide-data.json` silently reverts all expert overrides to the built-in table | `Services/RadionuclideData.cs:311-337` (`ReadFile`), consumed at `:236-295` (`Load`) |
| [A15-02](03-services.md#a15-02--bug--p2--thicknessparser-ignores-trailing-text-and-decides-lead-equivalent-from-any-leadpb-substring-of-the-whole-string) | P2 | CONFIRMED (partly by-design) | ThicknessParser ignores trailing text and decides "lead equivalent" from any "lead"/"Pb" substring of the whole string | `Services/ThicknessParser.cs:14` (no `$` anchor), `:51-53` |
| [A15-20](03-services.md#a15-20--bug--p2--one-undecodable-key-image-drops-every-key-image-from-the-test-report) | P2 | CONFIRMED | One undecodable key image drops every key image from the test report | `Services/Imaging/ReportImages.cs:93-98` (catch list), `:69`; caller `Services/Reporting/ReportContextBuilder.cs:66-70` |
| [A16-09](03-services.md#a16-09--bug--p2--phantom-materialsjson-overrides-d19-are-never-applied-phantommaterialoverrides-has-no-production-caller) | P2 | CONFIRMED | phantom-materials.json overrides (D19) are never applied: `PhantomMaterialOverrides` has no production caller | `Services/Simulation/PhantomMaterialOverrides.cs:103-145` (`Current`, `Load`, `Reload`, `Apply`); consumers that use … |
| [A16-10](03-services.md#a16-10--bug--p2--reconstruct-writes-dicom-without-the-dose-tags-image-comments-and-iterative-private-block-that-an-acquisition-writes) | P2 | CONFIRMED | Reconstruct... writes DICOM without the dose tags, Image Comments and iterative private block that an acquisition writes | `Services/Simulation/SimulationJobs.Reconstruction.cs:91-92` vs … |
| [A18-01](04-viewmodels.md#a18-01--bug--p2--a-page-change-deferred-by-the-leave-guard-loses-the-dashboard--boards-wiring-and-the-simulation-study-never-opens) | P2 | CONFIRMED | A page change deferred by the leave guard loses the Dashboard / Boards wiring (and the simulation study never opens) | `ViewModels/HomeViewModel.cs:83-90` (`Open`), `:130-152` (`GoToDashboard`, `GoToBoards`), `:39-49` … |
| [A18-19](04-viewmodels.md#a18-19--bug--p2--number-lists-split-on--and-numbers-are-stored-as-typed-so-decimal-comma-input-is-corrupted) | P2 | CONFIRMED | Number lists split on "," and numbers are stored as typed, so decimal-comma input is corrupted | `ViewModels/ReferenceFieldEditors.cs:59,122,158` (uses `ReferenceModelSchema.SplitList`, … |
| [A18-28](04-viewmodels.md#a18-28--bug--p2--a-failed-write-of-the-floorplan-underlay-is-saved-as-no-underlay) | P2 | CONFIRMED | A failed write of the floorplan underlay is saved as "no underlay" | `ViewModels/ShieldingDesignEditorViewModel.FloorplanSync.cs:152-159` (called from … |
| [A19-02](04-viewmodels.md#a19-02--bug--p2--site-photo-file-name-is-namestatepng-sites-with-the-same-name-and-state-overwrite-each-others-photo) | P2 | CONFIRMED | Site photo file name is `<name>_<state>.png`: sites with the same name and state overwrite each other's photo | `ViewModels/SiteEditorViewModel.cs:129-131`; compare `ViewModels/UnitEditorViewModel.cs:315-345` |
| [A20-02](04-viewmodels.md#a20-02--bug--p2--editing-a-unit-can-create-a-duplicate-serial-number-only-add-checks) | P2 | CONFIRMED | Editing a unit can create a duplicate serial number; only Add checks | `ViewModels/UnitEditorViewModel.cs:327-333`; `Models/EquipmentManager.cs:173-215` (AddUnit vs EditUnit) |
| [A20-03](04-viewmodels.md#a20-03--bug--p2--account-save-is-three-separate-writes-a-failure-after-the-first-leaves-a-half-created-account) | P2 | CONFIRMED | Account save is three separate writes; a failure after the first leaves a half-created account | `ViewModels/UserEditorViewModel.cs:213-229` |
| [A22-01](04-viewmodels.md#a22-01--bug--p2--savetolibrary-ignores-a-failed-flush-then-drops-the-unsaved-library-edit) | P2 | CONFIRMED | SaveToLibrary ignores a failed Flush, then drops the unsaved library edit | `ViewModels/Designer/LibraryViewModel.cs:335` (+ `:359-360`, `:222-229`) |
| [A22-10](04-viewmodels.md#a22-10--bug--p2--calculated-column-editor-validates-formulas-without-constants-other-pages-or-unit-attributes-false-errors) | P2 | CONFIRMED | Calculated-column editor validates formulas without constants, other pages or unit attributes (false errors) | `ViewModels/Designer/PageTableEditorViewModel.cs:474-475` (+ `PageColumnEditorViewModel.cs:97-115,118-125`) |
| [A23-01](04-viewmodels.md#a23-01--bug--p2--open-suite-and-edit-draft-silently-do-nothing-when-the-suites-draft-is-not-the-selected-version) | P2 | CONFIRMED | Open Suite and Edit Draft silently do nothing when the suite's draft is not the selected version | `ViewModels/Designer/TestSuitesViewModel.Navigation.cs:181-182` (guard before `enter`), `:245-255` (OpenSuiteAsync), … |
| [A23-03](04-viewmodels.md#a23-03--bug--p2--editing-the-id-of-an-unpublished-test-detaches-its-owned-input-page) | P2 | CONFIRMED | Editing the id of an unpublished test detaches its owned input page | `ViewModels/Designer/TestEditorViewModel.cs:364` (Id setter) versus `:727-729` (ApplyRename), … |
| [A24-10](04-viewmodels.md#a24-10--bug--p2--new-study-dialog-throws-when-a-saved-phantom-or-unit-has-a-newer-schema-version) | P2 | CONFIRMED | New Study dialog throws when a saved phantom or unit has a newer schema version | `ViewModels/Simulation/NewStudyViewModel.cs:236-252` (used at 211, 224-225, 86-87) |
| [A25-01](05-views.md#a25-01--bug--p2--dicomviewerview-handles-pointer-and-keys-from-dialogs-hosted-inside-it-blackout-editor-changes-the-viewers-activepane-escapedelete-swallowed) | P2 | CONFIRMED | DicomViewerView handles pointer and keys from dialogs hosted inside it (blackout editor changes the viewer's ActivePane, Escape/Delete swallowed) | `Views/DicomViewerView.axaml.cs:191-195` (`OnAnyPointerPressed`), `:202-227` (`OnKeyDown`), registered as Tunnel … |

### 1.2 Confirmed, lowered to P3

Real, but the effect is small, the trigger is rare, or an upstream guard limits it.

| Finding | Severity | Verdict | What | Where |
|---|---|---|---|---|
| [A01-01](01-app-shell-data-controls.md#a01-01--bug--p2--the-shipped-app-can-only-ever-open-olympus2testdb-the-prod-database-path-is-unreachable) | P3 | CONFIRMED | The shipped app can only ever open Olympus2_Test.db; the Prod database path is unreachable | `Data/GlobalConfig.cs:22,55-58`, `ViewModels/AdminViewModel.cs:131` |
| [A02-32](01-app-shell-data-controls.md#a02-32--bug--p2--listshortcuts-steals-enter--delete--f2-from-buttons-and-combo-boxes-inside-the-panel) | P3 | CONFIRMED | ListShortcuts steals Enter / Delete / F2 from buttons and combo boxes inside the panel | `Controls/ListShortcuts.cs:79,108-121` (key path) vs `132-141` (double-tap path) |
| [A05-01](02-models.md#a05-01--bug--p2--calendartaskrepositoryapprove-has-no-actor-and-no-administrator-check) | P3 | CONFIRMED | `CalendarTaskRepository.Approve` has no actor and no administrator check | `Models/CalendarTaskRepository.cs:486-507` (`Approve(int taskId, int adminUserId)`); callers … |
| [A11-02](06-simulation.md#a11-02--bug--p2--cached-volume-can-carry-a-stale-slicethickness-written-to-dicom-because-the-reconstruct-key-omits-outputslicethicknessmm) | P3 | CONFIRMED | Cached volume can carry a stale SliceThickness (written to DICOM) because the reconstruct key omits OutputSliceThicknessMm | `Olympus.Simulation/Pipeline/CtAcquisitionPipeline.cs:153-155` and `:210`; `CtAcquisitionPipeline.Scatter.cs:100-101` … |
| [A14-12](03-services.md#a14-12--bug--p2--open-hands-any-file-type-to-the-os-shell-so-an-attached-exebatlnk-runs) | P3 | CONFIRMED | "Open" hands any file type to the OS shell, so an attached `.exe`/`.bat`/`.lnk` runs | `Services/LauncherService.cs:14-21,57-62`; callers `ViewModels/ResourceViewModels.cs:461`, … |
| [A17-01](04-viewmodels.md#a17-01--bug--p2--transient-idisposable-page-view-models-are-rooted-by-the-di-root-provider-for-the-life-of-the-process) | P3 | CONFIRMED | Transient IDisposable page view models are rooted by the DI root provider for the life of the process | `App.axaml.cs:38,59,78` (registration, resolution, `BuildServiceProvider()`); `ViewModels/HomeViewModel.cs:207` … |
| [A17-19](04-viewmodels.md#a17-19--bug--p2--site-picker-card-photos-are-cached-by-path-for-the-pages-lifetime-so-a-replaced-site-photo-keeps-showing-the-old-image) | P3 | CONFIRMED | Site picker card photos are cached by path for the page's lifetime, so a replaced site photo keeps showing the old image | `ViewModels/EquipmentManagerViewModel.SiteCards.cs:111,122,129,134-143`; cause in … |
| [A19-01](04-viewmodels.md#a19-01--bug--p2--task-editor-pressing-save-again-after-a-failed-card-move-re-inserts-the-attachments) | P3 | CONFIRMED | Task editor: pressing Save again after a failed card move re-inserts the attachments | `ViewModels/TaskEditorViewModel.cs:500-513` (callers' repository: `Models/CalendarTaskRepository.cs:361-376`) |
| [A19-03](04-viewmodels.md#a19-03--bug--p2--edit-dialogs-write-onto-the-live-list-object-before-saving-a-failed-or-refused-save-leaves-unsaved-values-in-memory) | P3 | CONFIRMED | Edit dialogs write onto the live list object before saving; a failed or refused save leaves unsaved values in memory | `ViewModels/SiteEditorViewModel.cs:117-137` (called with the grid's selected `Sites`, … |
| [A20-01](04-viewmodels.md#a20-01--bug--p2--failed-unit-save-leaves-the-live-selected-units-object-edited) | P3 | CONFIRMED | Failed unit save leaves the live, selected Units object edited | `ViewModels/UnitEditorViewModel.cs:301-314` (mutation), `:334-339` (failure path); caller … |
| [A22-11](04-viewmodels.md#a22-11--bug--p2--column-formula-error-text-is-never-refreshed-after-an-edit) | P3 | CONFIRMED | Column formula error text is never refreshed after an edit | `ViewModels/Designer/PageColumnEditorViewModel.cs:90-94,118-125,337-340` |
| [A22-15](04-viewmodels.md#a22-15--bug--p2--publish-and-add-to-release-catch-only-some-exceptions-instead-of-using-tryattempt) | P3 | CONFIRMED | Publish and Add To Release catch only some exceptions instead of using Try/Attempt | `ViewModels/Designer/PublishSuiteViewModel.cs:202-227` (Publish), `:299-338` (AddToRelease) |
| [A23-02](04-viewmodels.md#a23-02--bug--p2--import-only-handles-ioexception-permission-errors-and-database-errors-escape-the-command-convention-deviation) | P3 | CONFIRMED | Import only handles IOException; permission errors and database errors escape the command (convention deviation) | `ViewModels/Designer/SuiteListViewModel.cs:401-410` (file read), `:411` (ReadFile), `:418-422` (GetSuiteByModality / … |
| [A23-04](04-viewmodels.md#a23-04--bug--p2--new-draft-from-over-an-existing-draft-deletes-the-draft-and-creates-the-new-one-in-two-separate-transactions) | P3 | CONFIRMED | New Draft From over an existing draft deletes the draft and creates the new one in two separate transactions | `ViewModels/Designer/VersionListViewModel.cs:196-201`; `ViewModels/Designer/SuiteListViewModel.cs:358-365`; … |
| [A24-16](04-viewmodels.md#a24-16--bug--p2--delete-cancels-the-pending-notes-and-set-up-autosaves-before-knowing-the-delete-succeeded) | P3 | CONFIRMED | Delete cancels the pending notes and set-up autosaves before knowing the delete succeeded | `ViewModels/Simulation/StudyScreenViewModel.Actions.cs:193-201` |

### 1.3 Plausible: needs a run to settle

The code is consistent with the claim, but it depends on Avalonia, .NET, fo-dicom or operating-system behaviour that could not be checked by reading.

| Finding | Severity | Verdict | What | Where |
|---|---|---|---|---|
| [A15-13](03-services.md#a15-13--bug--p2--a-folder-or-dicomdir-import-aborts-completely-when-any-subfolder-is-inaccessible) | P2 | PLAUSIBLE | A folder or DICOMDIR import aborts completely when any subfolder is inaccessible | `Services/Dicom/DicomSeriesLoader.cs:100-103` |
| [A27-01](05-views.md#a27-01--bug--p2--suite-importexport-file-pickers-are-assigned-twice-with-different-filters-the-panes-copy-can-drop-zip) | P2 | PLAUSIBLE | Suite import/export file pickers are assigned twice with different filters; the pane's copy can drop `.zip` | `Views/Designer/SuiteListPane.axaml.cs:21-24,53-62`; `Views/Designer/VersionListPane.axaml.cs:18-21,24-32`; competing … |
| [A02-11](01-app-shell-data-controls.md#a02-11--bug--p2--losing-pointer-capture-mid-tool-leaves-a-measurement-drag-or-shape-stuck-to-the-pointer) | P3 | PLAUSIBLE | Losing pointer capture mid-tool leaves a measurement drag or shape "stuck" to the pointer | `Controls/DicomImageCanvas.cs:516-520` (reset) vs `Controls/DicomImageCanvas.Tools.cs:15-19,30-55,57-76` |
| [A02-17](01-app-shell-data-controls.md#a02-17--bug--p2--capture-loss-during-a-newwall--newzone-drag-leaves-a-zero-size-barrier-or-zone-in-the-shielding-model) | P3 | PLAUSIBLE | Capture loss during a NewWall / NewZone drag leaves a zero-size barrier or zone in the shielding model | `Controls/FloorplanCanvas.Input.cs:60-92` (add on press), `450-466` (remove on release), `468-475` (capture lost) |
| [A10-01](06-simulation.md#a10-01--bug--p2--deviceproberun-deletes-its-sentinel-with-a-plain-filedelete-after-the-device-is-already-open) | P3 | PLAUSIBLE | DeviceProbe.Run deletes its sentinel with a plain File.Delete after the device is already open | `Olympus.Simulation.Gpu/DeviceProbe.cs:98` (compare `DeleteSentinel` at :135-150); caller … |
| [A11-04](06-simulation.md#a11-04--bug--p2--cnr-not-measurable-without-noise-test-uses-the-roi-sd-of-the-image-which-is-never-0-on-a-real-noise-free-reconstruction) | P3 | PLAUSIBLE | CNR "not measurable without noise" test uses the ROI SD of the image, which is never ~0 on a real noise-free reconstruction | `Olympus.Simulation/Truth/AcrCtMetrics.cs:66-67` (`NoNoiseSdHu = 1e-6`) and `:136-138`; compare … |
| [A14-17](03-services.md#a14-17--bug--p2--pdftextpagetexts-calls-pdfium-without-the-global-lock-that-every-other-pdf-call-takes) | P3 | PLAUSIBLE | `PdfText.PageTexts` calls PDFium without the global lock that every other PDF call takes | `Services/PdfText.cs:14-20`; lock defined `Services/DocumentReaders.cs:77`; caller … |
| [A18-22](04-viewmodels.md#a18-22--bug--p2--saveseriesviewmodelsave-filters-exceptions-by-type-instead-of-using-attemptasync) | P3 | PLAUSIBLE | `SaveSeriesViewModel.Save` filters exceptions by type instead of using `AttemptAsync` | `ViewModels/SaveSeriesViewModel.cs:431-444` |
| [A25-02](05-views.md#a25-02--bug--p2--inputpageentryviewoncellkeydown-is-async-void-with-an-awaited-clipboard-read-and-a-table-write-no-trycatch) | P3 | PLAUSIBLE | InputPageEntryView.OnCellKeyDown is `async void` with an awaited clipboard read and a table write, no try/catch | `Views/InputPageEntryView.axaml.cs:106` (signature), `:116-124` (paste branch) |

### 1.4 Refuted or by design

Kept so nobody re-reports them. The verification line in the notes names the guard or the decision.

| Finding | Severity | Verdict | What | Where |
|---|---|---|---|---|
| [A02-02](01-app-shell-data-controls.md#a02-02--bug--p2--async-void-onpointermoved-a-failed-drag-drop-call-is-unobserved) | P3 | REFUTED | async void OnPointerMoved: a failed drag-drop call is unobserved | `Controls/BlockCanvas.Input.cs:192-206` |
| [A04-24](02-models.md#a04-24--bug--p2--a-series-with-an-empty-or-escaping-folder-deletes-the-assets-root-recursively) | P3 | REFUTED | A series with an empty or escaping Folder deletes the assets root recursively | `Models/Imaging/ImageSeriesManager.cs:181-182` (`FullFolder`), `:454` and `:465-472` (`Delete`/`DeleteFolder`) |
| [A10-02](06-simulation.md#a10-02--bug--p2--any-exception-inside-a-gpu-call-including-callervalidation-errors-turns-the-gpu-off-for-the-whole-session) | none | REFUTED | Any exception inside a GPU call, including caller/validation errors, turns the GPU off for the whole session | `Olympus.Simulation.Gpu/Operators/GpuOperator.cs:91-95`; `Operators/TransportGpu.cs:46-52`; (verified outside slice) … |
| [A11-03](06-simulation.md#a11-03--bug--p2--invalid-recipekernel-combinations-are-rejected-only-after-the-expensive-stages-have-run) | none | REFUTED | Invalid recipe/kernel combinations are rejected only after the expensive stages have run | `CtAcquisitionPipeline.cs:147` (`KernelWindow(run)`), `:151` (`PlanIterative(run)`); … |
| [A13-02](06-simulation.md#a13-02--bug--p2--cpu-scatter-run-ignores-the-thread-cap-for-the-number-of-concurrently-running-views) | none | REFUTED | CPU scatter run ignores the thread cap for the number of concurrently running views | `Olympus.Simulation/Physics/Transport/ScatterBatchRunner.cs:36`; used at … |
| [A15-01](03-services.md#a15-01--bug--p2--a-barrier-with-only-an-inspection-or-void-test-no-thickness-points-can-pass-and-the-verification-then-reports-every-barrier-meets-its-specification-at-) | P3 | BY-DESIGN | A barrier with only an inspection or void test (no thickness points) can Pass, and the verification then reports "Every barrier meets its specification at ." | `Services/ShieldingVerificationCalculator.cs:326-347` and `:362-377`; … |
| [A15-14](03-services.md#a15-14--bug--p2--simulated-series-write-can-throw-after-the-whole-simulation-ran-when-a-name-is-longer-than-dicom-allows) | P3 | REFUTED (throw) / PLAUSIBLE (non-conformant tags) | Simulated-series write can throw after the whole simulation ran when a name is longer than DICOM allows | `Services/Dicom/DicomSimulationWriter.cs:239-241` (and `Validate` :189-206) |
| [A21-03](04-viewmodels.md#a21-03--bug--p2--approving-a-task-has-no-access-check-in-the-repository-the-pages-isadmin-test-is-the-only-guard) | P3 | REFUTED | Approving a task has no access check in the repository; the page's `IsAdmin` test is the only guard | `ViewModels/Boards/BoardsViewModel.cs:366-372`; `Models/CalendarTaskRepository.cs:486-505` (not in slice); other … |

### 1.5 P2 bug claims not verified a second time

In the test projects, plus one late application finding.

| Finding | What | Where | Confidence |
|---|---|---|---|
| [A22-26](04-viewmodels.md#a22-26--bug--p2--equipment-and-general-notes-boxes-rewrite-their-text-on-every-keystroke-probable-lost-spaces-and-new-lines) | Equipment and general-notes boxes rewrite their text on every keystroke (probable lost spaces and new lines) | `ViewModels/Designer/SuiteDraftViewModel.cs:319-331` (+ `Views/Designer/SuiteDraftPane.axaml:218,222`) | low |
| [T02-03](07-tests.md#t02-03--bug--p2--overlappingfoldersarefound-uses-windows-only-path-strings-but-the-test-project-is-plain-net100) | `Overlapping_folders_are_found` uses Windows-only path strings but the test project is plain `net10.0` | `Tests/Olympus_2.Tests/Imaging/AssetBackupTests.cs:128-138` | medium |
| [T03-01](07-tests.md#t03-01--bug--p2--exit-backup-test-wipes-the-backup-folder-and-leaves-backup-settings-changed) | Exit-backup test wipes the backup folder and leaves backup settings changed | `Tests/Olympus_2.Tests/Integration/SaveFailureRecoveryTests.cs:29-33` | medium |
| [T03-02](07-tests.md#t03-02--bug--p2--abandoned-loads-test-only-checks-an-upper-bound) | Abandoned-loads test only checks an upper bound | `Tests/Olympus_2.Tests/Imaging/ReviewFixTests.cs:87` (blocking gate at line 28) | medium |
| [T03-04](07-tests.md#t03-04--bug--p2--viewer-tests-use-the-real-tempolympus-folders) | Viewer tests use the real %TEMP%/Olympus folders | `Tests/Olympus_2.Tests/Imaging/ViewerPolishTests.cs:49`; `Tests/Olympus_2.Tests/Imaging/NativePixelReaderTests.cs:243` | medium |
| [T07-01](07-tests.md#t07-01--bug--p2--viewsuitecommand-test-ends-in-an-unasserted-execute) | View_Suite_command test ends in an unasserted Execute | Tests/Olympus_2.Tests/ViewModels/SuiteViewerTests.cs:158 | high |
| [T08-02](07-tests.md#t08-02--bug--p2--trial-run-test-asserts-wall-clock-budgets-so-it-can-fail-on-a-slow-or-loaded-ci-machine) | Trial-run test asserts wall-clock budgets, so it can fail on a slow or loaded CI machine | `Tests/Olympus_2.Tests/ViewModels/XRayRoomTrialRunTests.cs:~72` | medium |

### 1.6 P3 bug claims

215 more bug claims were rated P3 by their reviewer and not verified. They are in the area files.

## 2. Speed: repeated and avoidable work

These are from reading, not from a profiler. Measure before and after each change (`PagePerfTests` and `PageEvaluatorPerfTests` exist for this).

### 2.1 P2 findings

| Finding | What | Where |
|---|---|---|
| [A02-26](01-app-shell-data-controls.md#a02-26--perf--p2--every-redraw-recomputes-all-barrier-outlines-owalls2-and-rebuilds-pensdash-styles-redraws-happen-on-every-pointer-move) | Every redraw recomputes all barrier outlines (O(walls^2)) and rebuilds pens/dash styles; redraws happen on every pointer move | `Controls/FloorplanRenderer.cs:114,347-362,382-392,426-442,453-495`; invalidation from `Controls/FloorplanCanvas.Input.cs:446-447` |
| [A04-11](02-models.md#a04-11--perf--p2--qc-page-load-issues-several-connection-opens-and-queries-per-check) | QC page load issues several connection opens and queries per check | `Models/Qc/QualityControl.cs:257-286` (`DueFor`), `:352-367` (`LastPerformed`, `RecordCount`); caller … |
| [A06-01](02-models.md#a06-01--perf--p2--phantom-solids-are-rebuilt-on-every-studysettingsdefaultssettingsstudy-call-which-the-study-list-and-the-set-up-screen-make-several-times-per-study) | Phantom solids are rebuilt on every `StudySettings.Defaults`/`Settings(study)` call, which the study list and the set-up screen make several times per study | `Models/Simulation/StudySettings.cs:122-137` (`ModuleCentresZMm`), `:108-116` (`WithModuleSlices`), `:85-99` (`Defaults`); cost … |
| [A07-01](02-models.md#a07-01--perf--p2--no-parse-cache-every-evaluation-re-lexes-and-re-parses-the-same-formula-text-several-times) | No parse cache: every evaluation re-lexes and re-parses the same formula text several times | `Models/Testing/Suites/Formulas/SuiteTestEvaluator.cs:271,276-281,330,340,351`; `FormulaEvaluator.cs:49`; … |
| [A07-02](02-models.md#a07-02--perf--p2--pageevaluatorevaluate-rebuilds-the-whole-test--page-dependency-graph-and-read-analysis-on-every-call) | PageEvaluator.Evaluate rebuilds the whole test + page dependency graph and read analysis on every call | `Models/Testing/Suites/Formulas/PageEvaluator.cs:16`; `SuiteDependencyGraph.cs:91-118`; `SuiteTestEvaluator.cs:158-159`; caller … |
| [A08-10](02-models.md#a08-10--perf--p2--releasemanagerresolvefor-does-about-a-dozen-connection-opens-parses-and-clones-the-whole-suite-and-is-called-synchronously-when-a-unit-is-selected) | `ReleaseManager.ResolveFor` does about a dozen connection opens, parses and clones the whole suite, and is called synchronously when a unit is selected | `Models/Testing/Suites/ReleaseManager.cs:129-195` (also `SuiteResolver.cs:113-143`, `UnitAttributeReader.cs:224-239`); caller … |
| [A14-18](03-services.md#a14-18--perf--p2--photoloaderloadasync-decodes-photos-synchronously-on-the-ui-thread-in-a-loop-over-every-site-card) | `PhotoLoader.LoadAsync` decodes photos synchronously on the UI thread, in a loop over every site card | `Services/PhotoLoader.cs:44,124-126`; callers `ViewModels/EquipmentManagerViewModel.SiteCards.cs:123-139`, … |
| [A17-23](04-viewmodels.md#a17-23--perf--p2--follow-ups-page-counts-linked-artifact-records-with-one-full-query-per-unit-n1) | Follow-ups page counts linked artifact records with one full query per unit (N+1) | `ViewModels/FollowUpViewModels.Images.cs:28-35`; caller `ViewModels/FollowUpViewModels.cs:147` |
| [A18-08](04-viewmodels.md#a18-08--perf--p2--every-cell-edit-refreshes-every-cell-of-the-page-about-seven-change-notifications-per-cell) | Every cell edit refreshes every cell of the page (about seven change notifications per cell) | `ViewModels/InputPageViewModel.cs:102,119-129`, `ViewModels/PageTableViewModel.cs:116-129`, … |
| [A18-14](04-viewmodels.md#a18-14--perf--p2--recording-one-qc-value-re-reads-the-whole-site-then-re-reads-the-selected-units-checklist-and-all-its-image-series) | Recording one QC value re-reads the whole site, then re-reads the selected unit's checklist and all its image series | `ViewModels/QualityControlViewModels.cs:198-232` (`LoadUnits`/`ReadUnits`), `:254-286` (`LoadChecks`), `:288-314` … |
| [A18-31](04-viewmodels.md#a18-31--perf--p2--every-property-change-of-the-floorplan-triggers-a-full-barrier-resync-recalculation-and-about-15-notifications) | Every property change of the floorplan triggers a full barrier resync, recalculation and about 15 notifications | `ViewModels/ShieldingDesignEditorViewModel.FloorplanSync.cs:25-55,62-110`; source of events `Models/Floorplan.cs:323-367` … |
| [A19-05](04-viewmodels.md#a19-05--perf--p2--the-view-suite-dialog-analyses-and-builds-every-input-page-of-the-suite-once-per-test) | The View Suite dialog analyses and builds every input page of the suite once per test | `ViewModels/SuiteViewerViewModel.cs:83-91` (inside `SuiteViewerTest`'s constructor), created per test at line 354 |
| [A20-04](04-viewmodels.md#a20-04--perf--p2--every-evaluation-of-a-test-rebuilds-the-page-key-dictionaries-parse--knownkey-scans-for-every-page-it-reads) | Every evaluation of a test rebuilds the page key dictionaries (parse + KnownKey scans) for every page it reads | `ViewModels/TestSessionEditorViewModel.cs:1282-1288` (`Values()`), `ViewModels/TestSessionEditorViewModel.Pages.cs:207-218` … |
| [A20-05](04-viewmodels.md#a20-05--perf--p2--bulk-fills-start-from-previous-meter-import-run-a-full-re-evaluation-per-reading) | Bulk fills (Start from previous, meter import) run a full re-evaluation per reading | `ViewModels/TestSessionEditorViewModel.cs:455-478` (`FillFromPrevious`), `:522-558` (`ApplyReadings`), `:1158-1181` … |
| [A21-01](04-viewmodels.md#a21-01--perf--p2--properties-pane-reloads-its-whole-form-on-every-draft-notification-several-times-per-edit) | Properties pane reloads its whole form on every draft notification, several times per edit | `ViewModels/Reporting/BlockPropertiesViewModel.cs:158-163` (OnHostChanged), `:285-309` (Commit), `:223-233` (UpdateWhenProblem); … |
| [A21-02](04-viewmodels.md#a21-02--perf--p2--pipeline-canvas-refreshes-all-nodes-on-every-setup-property-change-and-parses-the-run-fingerprint-json-three-times-per-refresh) | Pipeline canvas refreshes all nodes on every setup property change and parses the run fingerprint JSON three times per refresh | `ViewModels/Simulation/Workspaces/PipelineWorkspaceViewModel.cs:158` (OnSetupChanged), `:169-178` (Refresh), `:196-200` and … |
| [A22-08](04-viewmodels.md#a22-08--perf--p2--every-page-editor-keystroke-runs-a-full-suite-validation-on-the-ui-thread-bypassing-the-editors-own-300-ms-debounce) | Every page-editor keystroke runs a full-suite validation on the UI thread, bypassing the editor's own 300 ms debounce | `ViewModels/Designer/PageEditorViewModel.cs:317-325` (+ `InputPagesCardViewModel.cs:258` and `:220-227,111-129`) |
| [A22-17](04-viewmodels.md#a22-17--perf--p2--releases-tab-loads-the-release-items-twice-per-refresh-and-issues-per-modality--per-template-queries-each-time) | Releases tab loads the release items twice per refresh and issues per-modality / per-template queries each time | `ViewModels/Designer/ReleasesViewModel.cs:165-173,176-190,192-235` |
| [A22-20](04-viewmodels.md#a22-20--perf--p2--scopeviewmodel-json-clones-and-re-resolves-the-whole-layered-suite-on-every-keystroke-and-on-every-pages-read) | ScopeViewModel JSON-clones and re-resolves the whole layered suite on every keystroke and on every `Pages` read | `ViewModels/Designer/ScopeViewModel.cs:372-395` (`OnTestEdited` -> `RefreshOrigin`), `:328-350` (`Pages`), `:280-302` |
| [A22-24](04-viewmodels.md#a22-24--perf--p2--every-test-form-edit-serialises-the-whole-suite-and-re-validates-it-synchronously) | Every test-form edit serialises the whole suite and re-validates it synchronously | `ViewModels/Designer/SuiteDraftViewModel.cs:437-467` (+ `DraftEditorViewModel.cs:114-137`, `TestEditorViewModel.cs:333-345`) |
| [A23-06](04-viewmodels.md#a23-06--perf--p2--every-edit-raises-propertychanged-on-the-test-form-which-rebuilds-validation-contexts-and-option-lists-many-times) | Every edit raises PropertyChanged("") on the test form, which rebuilds validation contexts and option lists many times | `ViewModels/Designer/TestEditorViewModel.cs:334-337` (Edited), `:442-459` (ContextFor), `:462` (FormulaSymbols), `:20-26` and … |
| [A23-08](04-viewmodels.md#a23-08--perf--p2--test-suites-page-loads-and-selection-changes-do-synchronous-database-reads-on-the-ui-thread-outside-loadingrun-with-n1-patterns) | Test Suites page loads and selection changes do synchronous database reads on the UI thread, outside Loading.Run, with N+1 patterns | `ViewModels/Designer/SuiteListViewModel.cs:133-136, 281`; `ViewModels/Designer/TestSuitesViewModel.cs:258-279` (ctor), … |
| [A24-15](04-viewmodels.md#a24-15--perf--p2--studies-list-read-does-one-reconstructions-query-plus-file-checks-per-study) | Studies list read does one reconstructions query (plus file checks) per study | `ViewModels/Simulation/StudiesTabViewModel.cs:113-129` |
| [A24-19](04-viewmodels.md#a24-19--perf--p2--studystatesrecipeof-run-for-every-studyrow-and-every-set-up-edit-parses-the-phantom-and-unit-snapshots-about-six-times) | `StudyStates.RecipeOf` (run for every StudyRow and every Set-up edit) parses the phantom and unit snapshots about six times | `ViewModels/Simulation/StudyStates.cs:98-151`; callers `StudyRow.cs:26,105,111`, `StudyScreenViewModel.Setup.cs:103`, … |
| [A24-20](04-viewmodels.md#a24-20--perf--p2--every-job-progress-tick-re-raises-20-property-notifications-and-command-re-evaluations-on-the-study-screen) | Every job progress tick re-raises ~20 property notifications and command re-evaluations on the study screen | `ViewModels/Simulation/StudyScreenViewModel.Job.cs:51,203-226`; `StudyScreenViewModel.Recon.cs:134-156,268` |
| [A24-24](04-viewmodels.md#a24-24--perf--p2--the-study-screen-re-reads-every-study-in-full-snapshots-and-fingerprints-on-each-load-and-builds-a-recipe-for-each) | The study screen re-reads every study in full (snapshots and fingerprints) on each Load, and builds a recipe for each | `ViewModels/Simulation/StudyScreenViewModel.cs:145-148`; `Models/Simulation/SimulationManager.cs:44-54` (Columns, `All()`); … |
| [A24-25](04-viewmodels.md#a24-25--perf--p2--each-set-up-edit-re-parses-and-validates-the-phantom-and-unit-snapshots-several-times-on-the-ui-thread) | Each Set-up edit re-parses and validates the phantom and unit snapshots (several times) on the UI thread | `ViewModels/Simulation/StudyScreenViewModel.Setup.cs:95-118`; `StudyScreenViewModel.Preview.cs:214-239`; … |
| [A10-08](06-simulation.md#a10-08--perf--p2--ffttransform-recomputes-the-twiddle-table-and-inversereal-copies-both-arrays-on-every-call-and-the-callers-call-it-per-detector-row) | Fft.Transform recomputes the twiddle table and InverseReal copies both arrays on every call, and the callers call it per detector row | `Olympus.Simulation/Numerics/Fft.cs:26-34` (table), `:81-84` (copies); callers (outside slice) `Physics/Ct/FbpFilter.cs:70-72`, … |
| [A10-09](06-simulation.md#a10-09--perf--p2--csg-solids-allocate-two-listinterval-per-node-per-ray-bypassing-the-pooled-hit-list-the-projector-passes-in) | CSG solids allocate two List<Interval> per node per ray, bypassing the pooled hit list the projector passes in | `Olympus.Simulation/Geometry/Csg.cs:68-74`, `:91-97`, `:114-120`; pooled caller `Physics/Ct/AnalyticProjector.Trace.cs:22` … |

### 2.2 P3 findings

106 more, in the area files.

## 3. Simplification and internal consistency

Near-duplicate code that should be one parameterised function or one shared control, and one concept computed several ways.

### 3.1 P2 findings

| Finding | What | Where |
|---|---|---|
| [A02-04](01-app-shell-data-controls.md#a02-04--consistency--p2--press--drag-threshold--async-void-drag-start-is-hand-copied-in-six-views) | Press / drag-threshold / async-void drag start is hand-copied in six views | `Controls/BlockCanvas.Input.cs:17-26,172-226`, `Controls/BoardView.axaml.cs:21-25,122-161`; also … |
| [A04-12](02-models.md#a04-12--consistency--p2--done--missed--out-of-limit-is-computed-three-different-ways) | "Done / missed / out of limit" is computed three different ways | `Models/Qc/QualityControl.cs:257-286` (`DueFor`), `:292-325` (`Summary`), `:348-350` (`OutOfLimit`); … |
| [A06-03](02-models.md#a06-03--consistency--p2--three-parallel-per-propertykind-validators-and-two-parallel-placement-rule-sets-already-disagree) | Three parallel per-`PropertyKind` validators and two parallel placement rule sets already disagree | `Models/Reporting/LayoutEditor.cs:453-505` (`CheckValue`) and `:348-420` (`Place`, `CheckSubtree`, `ColumnLevels`); … |
| [A18-18](04-viewmodels.md#a18-18--consistency--p2--the-component-editor-and-the-reference-model-editor-are-copies-of-each-other) | The component editor and the reference-model editor are copies of each other | `ViewModels/ReferenceComponentEditorViewModel.cs:29-58,96-125` vs `ViewModels/ReferenceDataEditorViewModels.cs:75-109,193-236` |
| [A18-29](04-viewmodels.md#a18-29--consistency--p2--save-and-currentdesignsnapshot-are-two-copies-of-the-design-field-mapping) | `Save` and `CurrentDesignSnapshot` are two copies of the design-field mapping | `ViewModels/ShieldingDesignEditorViewModel.Exports.cs:89-122` vs `:162-186` |
| [A19-04](04-viewmodels.md#a19-04--consistency--p2--the-whole-site-pickersite-band-logic-is-copy-pasted-between-the-shielding-page-and-the-equipment-manager) | The whole site-picker/site-band logic is copy-pasted between the Shielding page and the Equipment Manager | `ViewModels/ShieldingViewModel.SitePicker.cs:121-142` (`SelectedSiteState`), `153-175` (`RebuildSiteCards` with the local … |
| [A22-18](04-viewmodels.md#a22-18--consistency--p2--releases-tab-bypasses-tryattempt-and-its-own-run-lets-database-errors-escape) | Releases tab bypasses Try/Attempt and its own `Run` lets database errors escape | `ViewModels/Designer/ReleasesViewModel.cs:108,176-190,252-279` (class derives `ObservableObject`, not `ViewModelBase`) |
| [A22-25](04-viewmodels.md#a22-25--consistency--p2--add-test-is-implemented-three-times-with-different-placement-and-filter-behaviour-removemove-twice) | "Add test" is implemented three times with different placement and filter behaviour; remove/move twice | `ViewModels/Designer/SuiteDraftViewModel.cs:469-482,562-593`, `OutlineViewModel.cs:470-485,518-557`, `LibraryViewModel.cs:385-396` |
| [A25-03](05-views.md#a25-03--consistency--p2--the-site-details-unit-count-block-and-the-whole-unit-workspace-markup-are-copy-pasted-between-equipmentmanagerview-and-clientreportviewerview) | The Site-details unit-count block and the whole unit-workspace markup are copy-pasted between EquipmentManagerView and ClientReportViewerView | `Views/EquipmentManagerView.axaml:62-143` vs `Views/ClientReportViewerView.axaml:64-145` (80 near-identical lines); unit header … |
| [A25-04](05-views.md#a25-04--consistency--p2--referencefieldeditor-templates-duplicated-verbatim-in-two-editor-dialogs-and-a-subset-in-ctprotocolsview) | ReferenceFieldEditor templates duplicated verbatim in two editor dialogs (and a subset in CtProtocolsView) | `Views/ReferenceComponentEditorView.axaml:14-99` and `Views/ReferenceModelEditorView.axaml:15-100`; subset at … |
| [A25-05](05-views.md#a25-05--consistency--p2--status-chips-are-built-as-four-sibling-borders-with-an-isvisible-each-repeated-about-14-times-and-built-per-row-in-the-qc-grid) | Status chips are built as four sibling Borders with an IsVisible each, repeated about 14 times (and built per row in the QC grid) | `Views/ClientReportViewerView.axaml:289-313`, `Views/EquipmentManagerView.axaml:312-336`, `Views/CtProtocolsView.axaml:54-76`, … |
| [A26-11](05-views.md#a26-11--consistency--p2--is-a-dialog-open-visual-tree-heuristic-runcommand-and-the-file-picker-helpers-are-copy-pasted-across-page-views) | "Is a dialog open?" visual-tree heuristic, `Run(command)` and the file-picker helpers are copy-pasted across page views | `Views/ReportTemplatesView.axaml.cs:56-58,90-95,97-120`; `Views/TestSuitesView.axaml.cs:51-53,103-108,110-158`; also … |
| [A28-01](05-views.md#a28-01--consistency--p2--the-set-up-chrome-preview-controls-lock-note-no-set-up-text-estimate-is-copy-pasted-into-four-views-and-has-already-drifted) | The Set-up chrome (Preview controls, lock note, no-set-up text, estimate) is copy-pasted into four views and has already drifted | `Views/Simulation/Panels/SetupPanel.axaml:15-45,56-72`; `Panels/InstrumentConsole.axaml:21-50,154-170`; … |
| [A13-03](06-simulation.md#a13-03--consistency--p2--the-photon-transport-loop-is-duplicated-between-the-scatter-and-dose-simulations-and-their-options) | The photon-transport loop is duplicated between the scatter and dose simulations (and their options) | `Physics/Transport/MonteCarloScatter.History.cs:50-119` vs `Physics/Transport/DoseSimulation.cs:143-223`; also … |
| [T05-04](07-tests.md#t05-04--consistency--p2--the-same-user-sign-in-wrapper-and-window-helpers-are-copy-pasted-across-many-simulation-test-files) | The same user, sign-in wrapper and window helpers are copy-pasted across many Simulation test files | `static readonly User Pat` in 13 files (`IterativeMethodTests`, `PhantomsTabTests`, `PipelineNodeValuesTests`, … |
| [T08-01](07-tests.md#t08-01--consistency--p2--suiteassignmentsetup-helpers-copy-pasted-across-many-testing-dialog-test-files) | SuiteAssignment/Setup helpers copy-pasted across many testing-dialog test files | `Tests/Olympus_2.Tests/ViewModels/TestSessionEditorSuiteTests.cs:36`, … |

### 3.2 P3 findings

182 more, in the area files.

## 4. Tangled or oversized code



### 4.1 P2 findings

| Finding | What | Where |
|---|---|---|
| [A18-21](04-viewmodels.md#a18-21--spaghetti--p2--modalityresourcesviewmodel-repeats-a-three-way-ismodelsview----iscomponentsview-----switch-in-about-a-dozen-members) | `ModalityResourcesViewModel` repeats a three-way `IsModelsView ? ... : IsComponentsView ? ... : ...` switch in about a dozen members | `ViewModels/ResourceViewModels.cs:125-142` (`Summary`, `ListTitle`, `CreateTip`, `EditTip`, `DeleteTip`, `FilterPlaceholder`, … |
| [A20-06](04-viewmodels.md#a20-06--spaghetti--p2--testsessioneditorviewmodelcs-is-a-2000-line-nine-type-file-with-ui-toolkit-work-inside-view-models) | TestSessionEditorViewModel.cs is a 2000-line, nine-type file with UI-toolkit work inside view models | `ViewModels/TestSessionEditorViewModel.cs` (whole file); UI types at `:490-498` (`Control`, `TopLevel.GetTopLevel`, … |
| [A23-09](04-viewmodels.md#a23-09--spaghetti--p2--listreload-fires-the-whole-selection-cascade-several-times-and-can-open-then-close-the-draft-editor) | List.Reload fires the whole selection cascade several times and can open then close the draft editor | `ViewModels/Designer/SuiteListViewModel.cs:275-300`, `ViewModels/Designer/TestSuitesViewModel.cs:364-417` |

### 4.2 P3 findings

18 more, in the area files.

## 5. Dead code and stale comments

71 findings, all P3, in the area files. Each names the grep that showed no production caller; check again before deleting, because tests and XAML bindings also count as callers.

## 6. Test projects

Reviewed lightly (file by file, not line by line): about 75 findings in [07-tests.md](07-tests.md), nearly all P3. The themes:

- **Copy-pasted helpers**: seven `FakeTimer` classes, several `FakeHost` and fake-operator copies, `RepoRoot` per class, suite set-up helpers repeated across many files. One shared `TestSupport` folder per project would remove them.
- **Clock and machine dependence**: wall-clock budgets and `Thread.Sleep` polling, one Windows-only path theory, regexes that assume a decimal point.
- **Tests that cannot fail or assert the wrong thing**: a test that ends on an unasserted command, one that passes on any exception, one whose name contradicts its body.
- **State left behind**: the exit-backup test changes static backup settings and wipes the backup folder; viewer tests write to the real temp folder.

## 7. Suggested order of work

1. The two P1 bugs (A14-21, A14-01). Both are small, local fixes with an obvious test.
2. The audit and access group (A04-17, A04-23, A05-02, A20-02, A05-01).
3. The culture and unit group (A18-19, A14-15), with tests run under a decimal-comma culture.
4. The parse cache and dependency-graph cache for formulas (A07-01, A07-02, A20-04, A20-05): one change that speeds up test entry, the designer and the View Suite dialog together.
5. The duplicated pieces listed under Simplification, one per change, each behind its existing tests.
6. Decide the `appState` question (A01-01) before the sync client is built.

## Limits of this review

- Nothing was compiled or run. Layout findings in XAML, Avalonia event-order claims and library behaviour are marked low or medium confidence.
- Physics and clinical correctness were checked only where a reviewer could compare the code with a published table or with itself. This is not a validation of the shielding, dosimetry or simulation methods.
- Third-party packages, packaging scripts and deployed services were not audited.
- The file and function reference written alongside this review is in [`docs/architecture/`](../architecture/README.md).
