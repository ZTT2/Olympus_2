# Code review notes: Services

Part of the [code review of 20 November 2026](README.md). Commit `0d8c37f`, version 2.9.3. Notes only: no code was changed.

Each finding: category, severity (P1 data loss or wrong regulated result or access failure; P2 wrong result or failed operation under stated conditions, or a significant maintainability or speed cost; P3 minor), where, evidence, why it matters, direction, confidence. A **Verification** line means a second, stronger model re-traced the claim against the code.

## A14: `Services`

### A14-01 · BUG · P2 · Manual "Back up database" can delete the live database when the picked file is the live DB
- Where: `Services/BackupService.cs:161-164` (`BackupTo`); caller `ViewModels/AdminViewModel.cs:295` (via `AdminViewModel.DemoData.cs:100`)
- Evidence: `public static void BackupTo(string path) { ... if (File.Exists(path)) File.Delete(path);` then `source.BackupDatabase(target)`. No comparison with `GlobalConfig.currentDBPath`.
- Why it matters: the Admin command lets the user pick any `.db` path in a save dialog. Choosing the live Olympus database file (the save dialog shows it in the data folder and only asks "replace?") makes `BackupTo` delete the live file, then back up from a pooled connection onto it (and delete/recreate `<name> assets.zip` beside it). Best case the DB is replaced by a copy of an already-open file, worst case data is lost. `Restore` has the equivalent guard ("That is the database Olympus is using now") but the backup path does not.
- Direction: in `BackupTo` (or the Admin command) compare `Path.GetFullPath(path)` with `Path.GetFullPath(GlobalConfig.currentDBPath)` (ignore case) and throw `InvalidOperationException` with a user sentence, same as `Restore`; better still back up to a temp file and `File.Move` it over the target so a failed backup never leaves the previous file deleted.
- Confidence: medium. Traced `BackupTo` and the Admin caller; did not run the file picker or check whether the current DB sits in a folder the picker starts in.
- **Verification:** CONFIRMED, severity P1. `BackupService.BackupTo` (`Services/BackupService.cs:161-171`) does `if (File.Exists(path)) File.Delete(path);` and then opens a source connection on `GlobalConfig.ConnectionString` (pooled; built at `Data/GlobalConfig.cs:64-75` without `Pooling=false`) and a target on `path`, with no comparison to `GlobalConfig.currentDBPath`. `Restore` has exactly that guard (`BackupService.cs:442-443`). The only caller is `AdminViewModel.BackupDatabase` (`ViewModels/AdminViewModel.cs:283-296`, via `AdminViewModel.DemoData.cs:100`), a plain `SaveFilePickerAsync` with `*.db` and no path check; the live DB is `appFolder/Olympus2.db` (`GlobalConfig.cs:55-58`), a `.db` the picker can select. **Correction:** Raise to P1 (whole-database loss, though it needs a deliberate wrong pick). Fix as proposed: refuse when `Path.GetFullPath(path)` equals the live DB path (ignore case), and also when the path is the live DB's `-wal`/`-shm`, and write to a temp file then move it over the target so a failed backup never leaves the old file deleted.

### A14-02 · BUG · P3 · Manual database backup bypasses `BackupGate`, so it can read the DB while a restore replaces it
- Where: `Services/BackupService.cs:161` (`BackupTo`, public, no lock) vs `:92`, `:249`, `:450`; caller `ViewModels/AdminViewModel.cs:295`
- Evidence: `BackupGate` is documented "No backup may read the database while it is being replaced", and `CreateBackup`/`RunScheduledBackup`/`RunExitBackup`/`Restore` all take it, but the Admin "Back up the database" command calls `BackupTo` directly (grep for `BackupTo(` callers: only `CreateBackup` and `AdminViewModel`).
- Why it matters: a manual backup started during the scheduled backup or a restore runs unserialised; during `RestoreLocked` it can read a half-copied database and silently produce a bad backup file.
- Direction: take `BackupGate` inside `BackupTo`'s public wrapper (it is re-entrant, so `CreateBackup` is unaffected) or route the Admin command through `Serialised`.
- Confidence: medium. Did not verify that the Admin page blocks the button during a restore.

### A14-03 · CONSISTENCY · P3 · ChartStyle: unused palette/colour members and a second, private copy of the series-colour lookup in DashboardViewModel
- Where: `Services/ChartStyle.cs:53-74` (`Pass`, `Label`/`Secondary`, `Palette`, `PaletteColor`, `Blend`); duplicate in `ViewModels/DashboardViewModel.cs:37-47`
- Evidence: grep of `ChartStyle.(Pass|Palette|PaletteColor|Blend)` over all `.cs`/`.axaml` outside `Tests/`: no hits (only `ChartThemeTests`/`ThemeServiceTests`). `Label` and `Secondary` are the same token `MutedColor`. `DashboardViewModel` does its own `app.TryGetResource("ChartSeries" + ...)` with a grey fallback ramp.
- Why it matters: the documented single source for chart colours is bypassed by the one view that cycles series colours, so the two can drift (different fallbacks), and four public members exist only for tests. `PaletteColor` also repeats the modulo expression twice and `Palette` resolves eight resources per access.
- Direction: have `DashboardViewModel` call `ChartStyle.PaletteColor(i)` (one fallback palette) and delete `Pass`, `Palette`, `Blend` (or the tests that pin them) and fold `Label` into `Secondary`; compute the wrapped index once in `PaletteColor`.
- Confidence: high for "no non-test callers" (full-repo grep); medium that DashboardViewModel's differing fallback is intentional.

### A14-04 · CONSISTENCY · P3 · CtShieldingCalculator repeats the weekly-kerma formula and hard-codes the constants in the step text
- Where: `Services/CtShieldingCalculator.cs:48-58` vs `:93-110`; text at `:99`, `:106`
- Evidence: `WeeklyKermaAt1m` computes `head*HeadKermaPerProcedure + body*BodyKermaPerProcedure` times `ContrastFactor`; `Calculate` recomputes the same sum with its own `k1Week` loop. Step strings contain literals `"9×10⁻⁵ cm⁻¹"`, `"3×10⁻⁴"` and `"1.2"` although `NcrpCtData.KappaHead/KappaBody/BodyFactor` exist.
- Why it matters: the number shown in the shielding method-inputs panel and the report (`WeeklyKermaAt1m`) and the number used in the calculation can diverge if one is edited; the printed derivation would keep the old constants if `NcrpCtData` is corrected (the file's own header says the values are still "to be confirmed").
- Direction: have `Calculate` call `WeeklyKermaAt1m` (keeping the per-region steps by formatting `NcrpCtData.KappaHead` etc. into the strings).
- Confidence: high that the logic is duplicated; I did not find a numeric divergence today.

### A14-05 · BUG · P3 · Asset backup copies in-flight `.tmp` files of ContentImageStore and never removes them from the backup
- Where: `Services/AssetBackupService.cs:134-139`; temp naming at `Services/ContentImageStore.cs:220`
- Evidence: `Directory.EnumerateFiles(source, "*", AllDirectories)` skips only `Images/.staging/`; `ContentImageStore.Write` creates `<name>.<guid>.tmp` in `TestSuites/images` for a moment before the move.
- Why it matters: a run that overlaps an image add copies the temp file; since nothing at the destination is ever deleted it stays in the backup forever (harmless size, confusing file list, and counts as "copied" each such run).
- Direction: skip `*.tmp` (and `*.partial`) in the file filter next to `IsStaging`.
- Confidence: low-medium; the window is small and I did not check other writers' temp names.

### A14-06 · DEAD · P3 · Orphaned XML doc on `MakeInputs` (two stacked summaries; the first documents nothing)
- Where: `Services/DemoDataService.cs:419-427`
- Evidence: `/// <summary> The made-up readings of one suite test ... </summary>` is immediately followed by `/// <summary>The number of sample readings ... </summary>` and `internal const int OpenReadingSamples = 3;`; `MakeInputs` itself (line 427) has no doc.
- Why it matters: the description of the sample-style rules is attached to a constant and lost for the method; IntelliSense shows the wrong text.
- Direction: move the first summary down to `MakeInputs`.
- Confidence: high.

### A14-07 · CONSISTENCY · P3 · `DemoDataService.Remove` deletes in many separate autocommit statements; a failure part-way leaves a half-removed demo set
- Where: `Services/DemoDataService.cs:207-236`, `Services/DemoDataService.Records.cs:505-576`
- Evidence: `PrepareDemoRecordsForUnitRemoval` commits its own transaction (un-signing demo tests), then `RemoveUnitRecords` runs five `Db.Execute` calls, then a per-unit `EquipmentManager.DeleteUnit` loop, per-model deletes and per-instrument deletes, each on its own connection.
- Why it matters: if `DeleteUnit` throws on unit N (locked file, constraint), the earlier units are gone, the survivors' signatures are already cleared and follow-ups/QC deleted; "Remove" then reports a failure but the data is in a mixed state. Demo-only, so low impact.
- Direction: acceptable to leave; if wanted, do the un-sign + record deletes in one transaction with the unit delete or make `Remove` idempotent (it already is by marker) and say "run Remove again" in the failure text.
- Confidence: low-medium (did not read `EquipmentManager.DeleteUnit`).

### A14-08 · CONSISTENCY · P3 · Barrier-input construction for the three shielding calculators is copy-pasted in four places
- Where: `Services/DemoDataService.Shielding.cs:88-93,117-119,151-152`; same shape in `Services/ShieldingReportService.cs:155-175`, `ViewModels/ShieldingDesignEditorViewModel.cs:317-328`, `ViewModels/ShieldingDesignEditorViewModel.Tools.cs:261`
- Evidence: grep `new BarrierInputs(|new CtBarrierInputs(|new NmBarrierInputs(` across `src` (non-test): 9 construction sites, each mapping a design/wall/zone to the calculator record by hand (the demo and the report even re-derive `UseFactor`, `Preshielding`, `Sources`).
- Why it matters: a new design field (for example a changed preshielding rule) must be added to every site or the demo, the printed report and the editor disagree on the required thickness for the same barrier.
- Direction: one `ShieldingBarrierCalculator.Calculate(design, barrier|wall, zone, distance)` that selects the method and builds the inputs; the demo, report and editor call it.
- Confidence: medium. I only read the demo and report sides in my slice; the editor sites were grepped, not read in full.

### A14-09 · BUG · P3 · Dose report PDF prints stored results beside steps recalculated from today's worksheet
- Where: `Services/DoseReportService.cs:26-28`
- Evidence: `var calc = DoseWorksheet.Calculate(report.ExamType, report.Method, report.Inputs); Steps = calc.Steps; Results = report.Results.Where(...)` - results come from the stored row, steps from a fresh calculation.
- Why it matters: `DoseWorksheet`'s own header promises "what the client reads is exactly what was calculated". If a later release changes a factor or formula in the worksheet, an old report's "Results" (stored) and "Calculation" (recomputed) disagree on the same page of a patient-dose document, with nothing marking which is right.
- Direction: either print results from `calc.Results` (and flag when they differ from the stored ones) or store the steps with the report; at minimum compare and warn.
- Confidence: medium. I did not read the rest of `DoseWorksheet`, so I did not verify that results and steps could diverge today, only that the code allows it.

### A14-10 · CONSISTENCY · P3 · Report colours and header constants are repeated in four report files, and `DoseReportDisplay.Title` formats the date with the current culture
- Where: `Services/DoseReportService.cs:54-56`, `Services/ShieldingReportService.cs:51-52`, `Services/ShieldingVerificationReportService.cs:88,157`, `Services/ReportLetterhead.cs:22,72,74`; `Services/DoseReportService.cs:43` vs `:42`
- Evidence: the literals `"#111113"`, `"#5F5F66"`, `"#D4D4D8"` are redeclared as private constants/literals in each file (grep over `src`). `Title => $"{Report.ExamType} · {Report.ExamDate:yyyy-MM-dd}"` uses the current culture while `ExamDateText` on line 42 uses `InvariantCulture`.
- Why it matters: re-skinning the reports means editing four files; and on a machine whose culture uses a non-Gregorian calendar (th-TH, ar-SA) `yyyy` in `Title` prints a different year in the PDF title/header than `ExamDateText` shows in the list.
- Direction: one `ReportPalette` (Ink, Muted, Rule) used by all report builders; format `Title` with `ExamDateText`.
- Confidence: high for the duplication; medium for the culture effect (not run).

### A14-11 · PERF · P3 · Drawing import parses the same PDF three times (and twice per page render)
- Where: `Services/DocumentReaders.cs:145-151` (`PageCount`), `:163-186` (`RenderPage`); callers `ViewModels/DrawingImportViewModel.cs:125,159`
- Evidence: `PageCount` calls `DocLib.Instance.GetDocReader(pdf, ...)`; `RenderPage` calls it twice (a probe reader at scale 1.0, then a second at the computed scale), all under the global PDFium lock. A 24x36 in architect's sheet is parsed for each.
- Why it matters: for large drawing PDFs every page change blocks all other PDF rendering (document viewer) for three full parses and the lock is held across all of them.
- Direction: keep one reader per imported PDF (e.g. a small `PdfDrawingSession` that holds the reader, exposes `PageCount` and `Size(index)`, and renders with a scale chosen from the cached size), or at least reuse the probe's page size via `PageDimensions` once.
- Confidence: medium (Docnet's per-call cost not measured).

### A14-12 · BUG · P2 · "Open" hands any file type to the OS shell, so an attached `.exe`/`.bat`/`.lnk` runs
- Where: `Services/LauncherService.cs:14-21,57-62`; callers `ViewModels/ResourceViewModels.cs:461`, `ViewModels/DocumentViewerViewModel.cs:272`, `ViewModels/ShieldingVerificationSections.cs:216`
- Evidence: `OpenFileAsync` checks only `File.Exists(path)`, then `launcher.LaunchFileInfoAsync(...)` or `Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })`. (grep for `LauncherService.OpenFileAsync` callers: the three above; I saw no extension filtering in them.)
- Why it matters: the Resources library accepts arbitrary files; clicking "Open" on an executable, script or shortcut starts it with the user's rights. If resources are shared between users or machines (the repo has a sync service) one user's upload can run on another's PC. The built-in viewer already knows which kinds are safe to show (`DocumentTypes.KindOf`).
- Direction: in `OpenFileAsync` refuse (return false with a clear message) extensions on a deny-list (.exe .com .bat .cmd .msi .ps1 .vbs .js .hta .lnk .scr .jar and shell-script/app-bundle equivalents) or open only known document/image/text types and offer "show in folder" for the rest.
- Confidence: low-medium. Traced the launcher and its three callers; did not check whether the Resources library syncs between users or whether upload already restricts types.
- **Verification:** CONFIRMED, severity P3. `LauncherService.OpenFileAsync` (`Services/LauncherService.cs:14-21`) checks only `File.Exists`, then calls Avalonia's `LaunchFileInfoAsync` or `Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })` (:57-62), with no type filter. The three callers (`ResourceViewModels.cs:461`, `DocumentViewerViewModel.cs:272`, `ShieldingVerificationSections.cs:216`) add none. The resource editor's picker offers "Documents", images and `FilePickerFileTypes.All` (`ViewModels/ReferenceDataEditorViewModels.cs:337-348`), so any file, executables included, can be attached and then started by "Open". **Correction:** Locally, the user only runs a file they chose themselves, so this is hardening (P3), not P2, unless synced resource files are delivered to other installations. Deny-list or "show in folder" for executable types is a reasonable fix.

### A14-13 · BUG · P3 · `ContentImageStore` ignores EXIF orientation, so phone photos are stored rotated
- Where: `Services/ContentImageStore.cs:166-191` (`DecodeScaleAndEncode`)
- Evidence: `using var decoded = SKBitmap.Decode(source);` ... `image.Encode(SKEncodedImageFormat.Png, 100)`; no `SKCodec.EncodedOrigin` is read anywhere in the file (grep `EncodedOrigin` in my slice: none).
- Why it matters: a JPEG photo whose rotation is carried only in EXIF (typical phone camera) is decoded unrotated and then stored as a PNG with the EXIF dropped, so the walkthrough step image shows sideways for ever after. Step images are mostly screenshots, so this is occasional.
- Direction: create an `SKCodec`, read `EncodedOrigin`, and draw the decoded bitmap onto a rotated/flipped canvas before scaling.
- Confidence: low-medium; based on SkiaSharp's documented decode behaviour, not run.

### A14-14 · CONSISTENCY · P3 · Three different ways to find a window for pickers/launchers (one falls back to the main window, two silently do nothing)
- Where: `Services/ExportService.cs:75-79` (anchor, else main window, else throws) vs `Services/ImageService.cs:44-46,74-76` (anchor null returns null) vs `Services/LauncherService.cs:17,28,38` (null launcher falls back to shell)
- Evidence: `ExportService.SaveAsync` comment: "Menus open in their own popup, so a command from one may have no anchor: use the main window then." `PickImageAsync`/`PickPdfAsync` do `var topLevel = anchor is null ? null : TopLevel.GetTopLevel(anchor); if (topLevel is null) return null;`.
- Why it matters: the same "command invoked from a menu with no anchor" case that `SaveAsync` handles makes "Choose image..." / "Choose PDF..." do nothing at all, with no message, indistinguishable from the user cancelling.
- Direction: one `WindowLocator.TopLevelFor(Control?)` (anchor, else main window) used by the three services.
- Confidence: medium; I did not check whether any caller of the pick methods can pass a null anchor.

### A14-15 · BUG · P2 · Meter CSV import drops each reading's unit, so a mGy file fills a uGy field unchanged
- Where: `Services/MeterImport.cs:64,74-75` (unit read into `MeterReading.Unit`); consumer `ViewModels/TestSessionEditorViewModel.cs:528-556` (`ApplyReadings`)
- Evidence: `Parse` stores `new MeterReading(name, value, unit)`; `ApplyReadings` ends with `target.Value = value.ToString(CultureInfo.CurrentCulture)` and never reads `reading.Unit` or compares it with the input's `Unit` (grep `reading.Unit` in `src`: no hits). The table importer (`MeterImport.Table.cs:105`) only strips a unit suffix, also without converting.
- Why it matters: the import brags that units are kept "as the meter wrote them", but a file exporting 0.052 mGy (or 52 uGy) into a field defined in the other unit is accepted silently, off by 1000, and then evaluated against tolerance. That is a wrong recorded test result with no warning.
- Direction: after matching a reading to an input compare units (normalised, case-insensitive); when both are known and differ either convert through a small unit table (uGy/mGy/Gy, uSv/mSv, mR...) or skip the reading and add a warning to the `Not matched` list.
- Confidence: medium. Traced `Parse` and the only non-test consumer; the input's `Unit` is always set only where the suite defines it, and I did not check whether exports in practice always match the field units.
- **Verification:** CONFIRMED, severity P2. `MeterImport.Parse` stores the unit (`Services/MeterImport.cs:64,74-75`), but the only production consumer of the CSV path, `TestSessionEditorViewModel.ImportMeterFile` -> `ApplyReadings` (`ViewModels/TestSessionEditorViewModel.cs:489-506,522-558`), matches by label/test name and writes `target.Value = value.ToString(CultureInfo.CurrentCulture)` (:553) without ever reading `reading.Unit` or comparing it with the input's `Unit`; `MeterImport.Apply` (:85-105) ignores it too. Tests pass units ("mGy", "mm Al") and assert only the fill (`Tests/Olympus_2.Tests/ViewModels/MultiReadingDialogTests.cs:263,282`), so no test pins down unit handling either way. **Correction:** The table importer remark is overstated: `MeterImport.Table.cs:101-106` strips only the column's own unit, so a cell with a different suffix ("52 uGy" in a mGy column) fails the number regex and is not imported (not silently wrong). The CSV path is the real bug. Arguably P1 under the brief (wrong recorded QC result); I keep P2 because a 1000x error usually trips the tolerance check visibly, but it is a silent wrong value when it does not.

### A14-16 · DEAD · P3 · `MeterImport.Apply(TestSession, ...)` has only test callers and duplicates (worse) `TestSessionEditorViewModel.ApplyReadings`
- Where: `Services/MeterImport.cs:85-105`
- Evidence: `grep -rn "MeterImport.Apply(" src --include=*.cs` - non-test hits are only the plan overload (`MeterImportPreviewViewModel.cs:107`); the session overload is called from `Tests/.../RoadmapFeatureTests.cs:521` only. It matches by "name contains" and takes the first hit.
- Why it matters: a second, looser matcher (a reading "Output" silently lands on whichever result's name comes first and contains it, units ignored) lives next to the real path and could be picked up by mistake; it also keeps `TestSession`/`Models.Testing` dependencies in the importer.
- Direction: delete it and its test (or move the real matching rules from the view model into `MeterImport` and test those).
- Confidence: high (full-repo grep).

### A14-17 · BUG · P2 · `PdfText.PageTexts` calls PDFium without the global lock that every other PDF call takes
- Where: `Services/PdfText.cs:14-20`; lock defined `Services/DocumentReaders.cs:77`; caller `ViewModels/Reporting/ReportPreviewViewModel.cs:100,387`
- Evidence: `PdfRenderer.Gate` is documented "PDFium is not thread-safe; every call goes through this lock" and is taken by `PdfRenderer` and `PdfDrawingImporter`; `PdfText.PageTexts` does `DocLib.Instance.GetDocReader(pdf, ...)`, `GetPageReader`, `GetText` with no lock. Grep `DocLib.` over `src`: these are the only unlocked uses. `ReportPreviewViewModel` uses it in production (not just tests) via `_pageTexts`.
- Why it matters: opening a report preview while the document viewer or drawing importer renders a PDF on a background thread runs two PDFium calls at once, which can crash the process (native access violation, not catchable) or corrupt a render.
- Direction: wrap the body in `lock (PdfRenderer.Gate)` (or move the Docnet access behind one `PdfiumGate` helper used by all three).
- Confidence: medium. Traced all `DocLib` uses; whether the preview and a viewer can really overlap depends on the dialogs being modal, which I did not check.
- **Verification:** PLAUSIBLE, severity P3. `PdfText.PageTexts` (`Services/PdfText.cs:12-23`) calls `DocLib.Instance.GetDocReader`/`GetPageReader`/`GetText` with no lock, while `PdfRenderer` (`Services/DocumentReaders.cs:76-77,87-131`) and `PdfDrawingImporter` (:147,167) take `PdfRenderer.Gate` ("PDFium is not thread-safe; every call goes through this lock"). In production `ReportPreviewViewModel` uses `PdfText.PageTexts` (:100) on a thread-pool thread (`Task.Run(() => (ReadPageMap(bytes, layout), ...))` at :252, `ReadPageMap` at :384-389), and the same preview embeds a `DocumentViewerViewModel` (:101,161) that renders pages with `Task.Run(() => ToBitmap(pdf.RenderPage(index)))` (`DocumentViewerViewModel.cs:218`). So a refresh while the viewer is still rendering can overlap the two calls. What I cannot settle: whether Docnet.Core 2.6.0 (`Directory.Packages.props:14`, source not available here) serialises PDFium calls itself with its own global lock; if it does, the overlap is harmless and the app's gate is belt-and-braces. **Correction:** The overlap does not depend on modal dialogs as the claim guessed: it happens inside one preview (refresh plus its own viewer). Wrapping the body in `lock (PdfRenderer.Gate)` is cheap and consistent; severity depends on Docnet's internal locking.

### A14-18 · PERF · P2 · `PhotoLoader.LoadAsync` decodes photos synchronously on the UI thread, in a loop over every site card
- Where: `Services/PhotoLoader.cs:44,124-126`; callers `ViewModels/EquipmentManagerViewModel.SiteCards.cs:123-139`, `EquipmentManagerViewModel.cs:525`, `EquipmentManagerViewModel.UnitSelection.cs:144`, `ViewModels/ShieldingViewModel.SitePicker.cs:208`
- Evidence: `private static Task<T> Run<T>(Func<T> work) => Task.FromResult(work());` makes `await PhotoLoader.LoadAsync(...)` complete synchronously; `LoadCardPhotos` runs `foreach card ... _ = LoadCardPhotoAsync(...)` so every uncached card photo is file-read and decoded before the loop returns.
- Why it matters: opening the equipment page with N sites with photos (each a multi-megapixel JPEG decoded with `DecodeToWidth`) blocks the UI thread for the sum of the decodes; subsequent visits are only fast within the 32-entry cache. This is the synchronous file IO on the UI thread the house conventions avoid (`Loading.Run`).
- Direction: make `Run` use `Task.Run(work)` (the file's own comment names this as the one place to change) and keep the cache lock as is; the callers already await and apply on the UI thread, and `LoadCardPhotoAsync` already guards re-entry.
- Confidence: medium-high that decoding happens on the caller's thread; the cost depends on photo sizes and I did not measure it.

### A14-19 · SPAGHETTI · P3 · `Services/PageCsvRows` depends on view models, against the layering `PhotoLoader` documents
- Where: `Services/PageCsvRows.cs:6,17,36,48`
- Evidence: `using Olympus_2.ViewModels;` and parameters `PageTableViewModel table`, `InputPageViewModel page`, `PageCellViewModel cell`. It is the only file in `Services/*.cs` that imports `Olympus_2.ViewModels` (grep); `PhotoLoader.cs:124` states "Services must not depend on the view models' Loader (architecture.md §2.1)".
- Why it matters: the export logic cannot be tested or reused without constructing page view models, and a service now changes whenever those view models do.
- Direction: take a plain DTO (header, rows with already-formatted cell text, decimals) built by the view model, or move `PageCsvRows` next to the page view models.
- Confidence: high for the dependency; low on severity.

### A14-20 · BUG · P3 · `ReportLetterhead` caches a QuestPDF `Image` it never disposes, and the record's equality includes the cache fields
- Where: `Services/ReportLetterhead.cs:14,24-25,34-47`
- Evidence: `private Image? _image; private bool _imageTried;` inside `public sealed record ReportLetterhead(...)`; `_image = Image.FromBinaryData(Logo)` and no `IDisposable`; the QuestPDF package is `2026.9.1` (Directory.Packages.props).
- Why it matters: (1) newer QuestPDF `Image` objects own decoded resources and are meant to be disposed after the document is generated; each report would leak one logo image until finalisation. (2) Positional-record `Equals`/`GetHashCode` also compare the private fields, so two letterheads with identical data compare unequal after one has been composed (and `Logo` is compared by array reference anyway), which can defeat a "did the brand change" check.
- Direction: make the letterhead a plain record of data and have the report builder own the `Image` (create it per document, dispose after `GeneratePdf`), or implement `IDisposable`.
- Confidence: low. Not verified that `Image` is `IDisposable` in this QuestPDF version, nor that any caller compares letterheads.

### A14-21 · BUG · P2 · Lead equivalent subtracts the "custom preshielding" typed in mm of the barrier material as if it were mm of lead
- Where: `Services/ShieldingConstants.cs:524-531` (call at `:528`), `PreshieldingAmount` at `:545-549`
- Evidence: `if (i.IsPrimary) PreshieldingAmount(i.Preshielding, i.CustomPreshielding, "Lead", out prePb); leadEq = Math.Max(0, xl - prePb);` For the custom option `PreshieldingAmount` returns `amount = custom` whatever the `material` argument is. `BarrierRowViewModel.cs:85` documents the field as "Custom x_pre (mm of the barrier material)".
- Why it matters: primary barrier, Concrete, custom x_pre = 30 mm, kVp fit gives Pb equivalent xl = 1.2 mm: the reported lead equivalent becomes max(0, 1.2 - 30) = 0 mm Pb (and "Lead equivalent: 0 mm Pb" in the steps), i.e. the equivalent thickness is understated by the whole preshielding (30 mm of concrete is about 0.3-0.5 mm Pb, not 30). Non-conservative number in a design report. Table-based options are unaffected because `PreshieldingFor(option, "Lead")` is looked up per material.
- Direction: for the Custom option do not reuse the typed mm for another material: either convert it to a lead equivalent through the fit (Pb thickness giving the transmission of `custom` mm of the barrier material) or take no preshielding credit in the lead-equivalent line.
- Confidence: high. Traced `FromKerma`/`PreshieldingAmount`; did not run it.
- **Verification:** CONFIRMED, severity P1. For a non-lead primary barrier `Services/ShieldingConstants.cs:524-530` computes the lead thickness `xl` from the lead fit and subtracts `prePb` from `PreshieldingAmount(i.Preshielding, i.CustomPreshielding, "Lead", out prePb)` (:528). For the Custom option `PreshieldingAmount` returns `amount = custom` whatever `material` is (:545-548), and the custom value is documented as "Custom x_pre (mm of the barrier material)" (`ViewModels/BarrierRowViewModel.cs:85`). So 30 mm of concrete preshielding is credited as 30 mm Pb and the lead equivalent collapses to max(0, xl - 30). Table options look up the value per material (:551), so they are correct. **Correction:** Raise to P1: besides the design report's number, it feeds the pass/fail of shielding verification (non-conservative regulated result). Fix as proposed: convert the custom mm of barrier material to lead through the fits (or give no credit in the lead line), and add a test for the custom option.

### A14-22 · BUG · P2 · A malformed `radionuclide-data.json` silently reverts all expert overrides to the built-in table
- Where: `Services/RadionuclideData.cs:311-337` (`ReadFile`), consumed at `:236-295` (`Load`)
- Evidence: `catch (Exception e) { LogService.Warn($"Could not read {FilePath}. Using the built-in radionuclide data only.", e); return new RadionuclideDataFile(); }` - nothing is surfaced to the user; `HasUserEnteredValues` is then false for every nuclide, so no calculation or report flags "user-entered" data. (`ShieldingConstantsService.Load` handles the same case differently: it returns an empty template so the calculation visibly fails with "Missing alpha/beta/gamma".)
- Why it matters: an expert who corrected a half-life, dose-rate constant or transmission fit and made a JSON typo gets thicknesses computed from the uncorrected built-in values, with no message in the UI or on the printed report; the only trace is a log line. Related: `Lead` layers and `DoseRateConstant` from the file are not range-checked (zero or non-increasing HVL..MVL gives NaN/Infinity in `LayerTransmission`), only `Fits` are partly validated (`a == 0 || g == 0`).
- Direction: remember the load problem in a `RadionuclideDataService.LoadProblem` string shown on the NM shielding screens/reports (or fail the NM calculation), validate lead layers (>0, strictly increasing) and constants when merging.
- Confidence: medium. Traced the loader; did not check whether any screen already shows a data-file warning.
- **Verification:** CONFIRMED, severity P2. `Services/RadionuclideData.cs:311-337` `ReadFile` catches every exception (JSON syntax error included), logs `LogService.Warn(...)` and returns an empty `RadionuclideDataFile`; `Load` (:236-295) then merges nothing, so every nuclide gets built-in values and `HasUserEnteredValues = false` (:248-249). A grep for `RadionuclideData.`/`radionuclide-data`/`LoadProblem` outside Tests finds no UI or report code that surfaces a load failure; the only mentions are hint strings (ShieldingDesignEditorViewModel.Tools.cs:212, ShieldingReportService.cs:607). `ShieldingConstants.cs:134-136` does fall back to an empty template, so the contrast drawn in the claim holds. The side note is also right: `Lead = o?.Lead ?? e.Lead` (:256) takes file layers unchecked, and `LayerTransmission`/`LayerThickness` (:154-171) divide by `xs[i]-xs[i-1]`, so equal or zero layers give NaN/Infinity; only fits get the `a == 0 || g == 0` filter (:301). **Correction:** none on the mechanism. On severity: the fallback is to published, cited values, not garbage. The harm is that a deliberate correction is lost without notice, which is P2, not P1. The file is also re-read only on `Reload()`/first access, so a mid-session fix is not seen either, which matches the "restart" note.

### A14-23 · CONSISTENCY · P3 · The "failed barrier result" factory and the common input checks are copy-pasted in six calculators
- Where: `Services/ShieldingConstants.cs:345,461,488` (3 local `Fail`), `Services/CtShieldingCalculator.cs:63`, `Services/NmShieldingCalculator.cs:46`, `Services/OutsideDesign.cs:21`; checks `ShieldingConstants.cs:351-356`, `CtShieldingCalculator.cs:75-80`, `NmShieldingCalculator.cs:50-55`; mammography note text at `ShieldingConstants.cs:384` and `:478`
- Evidence: each defines `BarrierResult Fail(string problem) => new(null, null, null, null, 0, problem, problem);` and repeats `i.Occupancy is not > 0` -> "Enter the occupancy factor T", `i.DesignGoal is not > 0` -> "Enter the design goal P", and the `CalculationMaterials.Contains` check with the same wording.
- Why it matters: message wording and rules drift (they already differ in distance/source checks), and a new field of `BarrierResult` needs six edits.
- Direction: `BarrierResult.Failed(string problem)` next to the record plus one `BarrierChecks.Common(occupancy, goal, material)` returning the first problem; a `const` for the mammography note.
- Confidence: high.

### A14-24 · PERF · P3 · Multi-source barrier calculation runs the whole calculation (fit, thickness, lead equivalent) once per source just to read its kerma; lead-layer lookups allocate per call
- Where: `Services/ShieldingConstants.cs:466-476` (`CalculateCombined` calling `Calculate`), `Services/RadionuclideData.cs:152,156,165` (`LayerX` returns a new array on every `LayerTransmission`/`LayerThickness`)
- Evidence: `var part = Calculate(i with { Sources = null, ... })` returns a full `BarrierResult` through `FromKerma`, of which only `UnshieldedKerma` is used; `NmShieldingCalculator.Solve` evaluates `Transmission` ~40-60 times per solve and 2-4 solves per barrier, each allocating a 6-element array.
- Why it matters: the design editor recalculates every barrier on each edit; the extra work is small per call but scales with walls x sources x iterations. Also, a source whose fit is missing reports the fit problem prefixed with the source label, which is fine but costs the same.
- Direction: split `Calculate` into `UnshieldedKerma(i, out steps)` + `FromKerma` and sum kerma directly; cache `LayerX` per `LeadLayers` (compute in the `Radionuclide` constructor).
- Confidence: medium (not profiled).

### A14-25 · DEAD · P3 · Unused members in the radionuclide and shielding-constants services
- Where: `Services/RadionuclideData.cs:40` (`DoseRateConstantSource`), `:139` (`LeadEquivalent`), `:234` (`RadionuclideDataService.Reload`)
- Evidence: grep over `src` (`*.cs`, `*.axaml`) excluding `Tests/` and the defining files: `DoseRateConstantSource` 0 hits (it is computed and set for every nuclide but never read), `.LeadEquivalent(` 0 hits outside `LeadEquivalentOf` itself, `RadionuclideDataService.Reload` 0 hits.
- Why it matters: `DoseRateConstantSource` looks like it documents where the NM dose-rate constant came from in reports, but nothing prints it, so a user-entered constant is not disclosed on the NM report.
- Direction: either print `DoseRateConstantSource` in the NM step text (`NmShieldingCalculator` step line) or delete it; delete the other two or add the restart-free reload to the Admin page.
- Confidence: high for "no callers" (grep stated above).

### A14-26 · SPAGHETTI · P3 · ShieldingReportService switches on the design method (outside / NM / CT / radiographic) in eight separate places
- Where: `Services/ShieldingReportService.cs:142-195` (`Calculate`, four branches each repeating the `AdditionalNeeded` call), `:289-348` (`InfoPanels`), `:387-389` and `:410-420` (`ResultsTable`: nested 4-level ternary for the preshield column), `:223` (`Footer` method name), `:632` (`MethodSection`)
- Evidence: `d.IsOutside`/`d.IsNm`/`d.IsCt` are tested in each of those spots; `ResultsTable` is ~100 lines with the conditional chain `design.IsOutside ? ... : design.IsNm ? ... : design.IsCt ? ... : primary ? PreshieldLabel(b) : NcrpTable47.Normalize(...)`.
- Why it matters: adding a fifth method (or changing a label) means touching all eight; it is easy to update the table and forget the footer or the method bullets. The same dispatch also exists in the design editor and demo data (see -08).
- Direction: one small `IShieldingMethodReport` per method (Calculate, InfoPanel rows, preshield/K column text, method bullets, footer name) selected once from the design; `ResultsTable` and `CalculationDetails` then stay method-agnostic.
- Confidence: high for the structure; low severity.

### A14-27 · BUG · P3 · `CreateData` never disposes the bitmaps it loads (large imported drawings stay in memory until the GC finalises them)
- Where: `Services/ShieldingReportService.cs:41-43`
- Evidence: `var underlay = ImageService.TryLoad(floorplan.UnderlayPath);` is passed to `RenderFloorplanPng` (which disposes only its own rendered bitmap); the fallback `ExportService.ToPng(ImageService.TryLoad(design.FloorplanImagePath))` also drops the loaded `Bitmap`. `PdfDrawingImporter` produces underlays up to 6000 px on the long side (about 100 MB as BGRA).
- Why it matters: every report (and every preview regeneration) leaves one or two large unmanaged bitmaps to be reclaimed whenever a finalizer happens to run; repeated previews of a big drawing can balloon memory.
- Direction: `using var underlay = ImageService.TryLoad(...)` and `using var stored = ...` around the calls.
- Confidence: medium. Not verified that Avalonia's Skia bitmap holds the pixels unmanaged in this version, nor whether `RenderToBitmap` takes ownership of the underlay.

### A14-28 · CONSISTENCY · P3 · QuestPDF licence/glyph configuration is repeated in three report services, and the shielding report's own copy is the reference for the other
- Where: `Services/ShieldingReportService.cs:58-70`, `Services/TestReportService.cs:80-87` (comment "Community licence: see ShieldingReportService"), `Services/ShieldingVerificationReportService.cs:81-82`; `DoseReportService.cs:64` calls `TestReportService.Configure()`
- Evidence: each sets `Settings.License = LicenseType.Community; Settings.ThrowOnMissingTextGlyphs = false;` behind its own `_configured` flag.
- Why it matters: the licence decision (which has a revenue condition, see the comment) lives in three places; a change to one (for example registering a font) silently misses the other generators.
- Direction: one `PdfSettings.EnsureConfigured()` used by all four report builders.
- Confidence: high.

### A14-29 · BUG · P3 · Reprinting an approved shielding design recalculates from today's constants, with no record of which data produced the stored numbers
- Where: `Services/ShieldingReportService.cs:28-31,84,138-196`
- Evidence: `Generate` does `data.Design.Barriers.Select(b => Calculate(data.Design, b, data.Floorplan))`; the stored `RequiredThickness`/`RequiredLeadEquivalent` that `DemoDataService.SaveDesign` writes into each `ShieldingBarrier` are not used by the report.
- Why it matters: the result depends on `shielding-constants.json`, `radionuclide-data.json` and the built-in tables at print time. After an expert edits a fit or the app is upgraded with corrected tables, an old "Approved" design's reprinted PDF can show different required thicknesses than the version that was signed off, with nothing on the page saying so.
- Direction: print the stored values and flag a mismatch ("recalculated with current data: x mm"), or record a data-version stamp on the design when it is approved and show it in the footer.
- Confidence: low-medium. This is a documented design choice ("always shows the working"), and I did not read where the editor stores/uses the saved barrier results.

### A14-30 · DEAD · P3 · Stale comments about what backups include
- Where: `Services/BackupService.cs:157-160,188-191`, `Services/AssetBackupService.cs:21-22`
- Evidence: the XML docs say database backups carry "the verification photos" only ("Folders under Assets ... shielding verification photos"; "the database and verification photos only"), but `IncludedAssetFolders` is `{ VerificationPhotoStore.AssetSubfolder, PracticeBrandManager.AssetSubfolder }`; `BackupService.cs:188` also says staging folders start with `_`, while `AssetBackupService` skips `Images/.staging`.
- Why it matters: someone sizing backups or checking what a restore returns (practice logo and letterhead are restored too) is misled by the comments.
- Direction: update the three comments to name both folders.
- Confidence: high.

#### Files with no findings
- `Services/AccessibleNames.cs`
- `Services/ColorParser.cs` (a bare 3/6/8-digit decimal such as "255" is read as hex before the rgb rule; judged by design for a colour box, not filed)
- `Services/CrashHandler.cs`
- `Services/CsvWriter.cs`
- `Services/LengthParser.cs`
- `Services/LogService.cs`
- `Services/MeterImport.Apply.cs`
- `Services/MeterImport.Table.cs`
- `Services/OutsideDesign.cs` (only appears as an example location in -23)
- `Services/PageCsvFiles.cs`
- `Services/PageCsvText.cs`
- `Services/ReferenceTimes.cs`
- `Services/DemoDataService.Records.cs` (only -07 touches it)

#### Not covered
(none) All 34 files in the bundle were read in full.

## A15: `Services`, `Services/Dicom`, `Services/Imaging`

Slice: Services/ShieldingVerification*, StartupTasks, SurveyPlanner, TableImportTypes, TestReportService, ThemeService, ThicknessParser, UiScaleService, UserNotices, VerificationPhotoStore, Services/Dicom/*, Services/Imaging/*.

### A15-01 · BUG · P2 · A barrier with only an inspection or void test (no thickness points) can Pass, and the verification then reports "Every barrier meets its specification at ."
- Where: `Services/ShieldingVerificationCalculator.cs:326-347` and `:362-377`; `Services/ShieldingVerificationSections.cs:191-203`
- Evidence: `if (points.Count == 0) thickness = new SectionResult(VerificationResults.NotTested, ...)` then `Combine(...)` returns `worst.S` when `tested.Count == 1`; `v.Result = governing.Result` and `$"Every barrier meets its specification at {energy?.Label}."`
- Why it matters: a barrier whose checklist is all Pass (or whose void test is Pass) but where no shielded reading was taken is given Result = Pass, because Combine only looks at the tested sections. If every barrier is like that the whole verification is Pass with the reason "Every barrier meets its specification at ." (energy is null when no nuclide or kVp was entered, so the label is empty). A reported Pass on a regulated verification that never measured transmission.
- Direction: treat Thickness NotTested as Incomplete for the barrier result (or require thickness tested for Pass), and build the Pass reason without `energy?.Label` when it is null.
- Confidence: medium (traced the code; I did not check whether the editor or IsComplete gating prevents saving such a state, nor the design doc D27 for whether Pass-without-thickness is intended).
- **Verification:** BY-DESIGN, severity P3. `ShieldingVerificationSections.Combine` (Services/ShieldingVerificationSections.cs ~:191-203) returns the worst *tested* section, and `ShieldingVerificationCalculator.Evaluate` (:326-347) sets a barrier with no points to Thickness = NotTested, so an inspection-only barrier passes. This is the documented rule in architecture.md D27 ("the barrier result is the worst of its *tested* sections"). It is also asserted in Tests/Olympus_2.Tests/Calculation/VerificationSectionsTests.cs:129-131 (`inspectedOnly` → Pass) and :150 (`v.Barriers[1].Result` Pass "inspected only", `v.Result` Pass). One part is real: the Pass reason `$"Every barrier meets its specification at {energy?.Label}."` (ShieldingVerificationCalculator.cs ~:371). `EnergyFor` (:111-130) returns null when there is no kVp or nuclide, and with no points nothing else needs the energy, so the text can end in "at .". **Correction:** the "regulated Pass that never measured transmission" is a deliberate design decision (D27 + tests), not a bug. If it is to change, change D27. What is left is a P3 wording fix: leave out "at {label}" when `energy` is null.

### A15-02 · BUG · P2 · ThicknessParser ignores trailing text and decides "lead equivalent" from any "lead"/"Pb" substring of the whole string
- Where: `Services/ThicknessParser.cs:14` (no `$` anchor), `:51-53`
- Evidence: `isLeadEquivalent = m.Groups["pb"].Success || text.Contains("Pb", StringComparison.Ordinal) || text.Contains("lead", StringComparison.OrdinalIgnoreCase);`
- Why it matters: the regex only matches a prefix, so "2 in gypsum, lead-lined door" parses as 50.8 mm and, because the text contains "lead", as 50.8 mm of LEAD equivalent. Callers (SurveyPlanner:208, ShieldingVerificationCalculator:261, Sections:94, ShieldingDesign:210, BarrierRowViewModel, OutsideDesign) then treat it as a huge lead equivalent, so a Pass or a wrong "additional shielding needed" can follow from a free-text field. Likewise "1.5 mm; 2 mm" silently ignores the "2 mm".
- Direction: anchor the pattern (`\s*$`) so unrecognised trailing text returns false (or flag as ambiguous), and take isLeadEquivalent only from the `pb` group.
- Confidence: medium (traced the regex by reading; did not run it; field is free text so how often such strings occur is unknown).
- **Verification:** CONFIRMED (partly by-design), severity P2. the pattern at `Services/ThicknessParser.cs:14` is anchored only at `^`, and `:51-53` sets `isLeadEquivalent` from the `pb` group OR any "Pb" (ordinal) / "lead" (case-insensitive) anywhere in the text. Tracing "2 in gypsum, lead-lined door" by hand: num=2, unit="in", match succeeds, 50.8 mm, isLead=true. In `AdditionalNeeded` (:73-74), a lead-equivalent value on a non-lead barrier gives `max(0, requiredLead - 50.8)` = 0. So the design screen and report (Models/ShieldingDesign.cs:210, BarrierRowViewModel.cs:160, ShieldingReportService.cs:146-193) would say no additional shielding is needed. That is the harmful direction. In the verification (ShieldingVerificationCalculator.cs:261-264) a too-large specified Pb makes a Fail more likely, not a Pass. **Correction:** the claim's "ignores trailing text" part is intended. Tests/Olympus_2.Tests/Services/ParserTests.cs:17 asserts `"6 in concrete"` → 152.4 mm, so adding `\s*$` as the claim proposes would break a deliberate test. Better fix: take lead only from the `pb` group, or from "Pb"/"lead" immediately after the unit, and reject trailing text that holds another number ("1.5 mm; 2 mm"). Missed by the claim: the unit alternative `m` has no word boundary, so "6 masonry" or "2 mortar" parses as metres (6000 mm, 2000 mm).

### A15-03 · CONSISTENCY · P3 · QuestPDF licence and glyph settings configured in three different ways
- Where: `Services/TestReportService.cs:80-87`, `Services/ShieldingVerificationReportService.cs:81-82`, `Services/ShieldingReportService.cs:62-70` (outside slice)
- Evidence: each sets `Settings.License = LicenseType.Community; Settings.ThrowOnMissingTextGlyphs = false;` once-guarded (`_configured`) in two classes and unguarded on every call in the verification report; the TestReportService comment says "see ShieldingReportService".
- Why it matters: the next report service will copy one of three variants; the `_configured` flag is a non-volatile static written from pool threads.
- Direction: one `PdfSetup.Configure()` called by all renderers.
- Confidence: high.

### A15-04 · CONSISTENCY · P3 · Decay-corrected activity computed twice, and three different number formatters for result messages
- Where: `Services/ShieldingVerificationCalculator.cs:133-142` vs `Services/SurveyPlanner.cs:24-30`; formatters `ShieldingVerificationCalculator.cs:383`, `SurveyPlanner.cs:272`, `ShieldingVerificationSections.cs:209-217`
- Evidence: Calculator: `v.SourceReferenceTime is not null && v.SurveyTime is not null ? n.ActivityAt(...) : n.ActivityAtDay(...)`; Planner: `ReferenceTime is null || !hasSurveyTime ? n.ActivityAtDay(...) : n.ActivityAt(...)`
- Why it matters: the same time/day-only rule lives in two places, so a fix to one (e.g. the day-only fallback) leaves the planner and the verification disagreeing about the expected reading. The messages stored in `ShieldingVerificationPoint.ResultReason` use `Fmt` with "0.#"/"0.##" in the calculator but three significant figures in the sections, so one reason string mixes both styles.
- Direction: `DecayCorrectedActivityMBq(v)` => `PlannerSource.From(v).ActivityMBqOn(v.SurveyMoment, v.SurveyTime is not null)`; one shared `VerificationTextFormat.Show`.
- Confidence: high.

### A15-05 · CONSISTENCY · P3 · "Is this lead" tested three different ways
- Where: `Services/ThicknessParser.cs:70,73,76` (`material == "Lead"`, ordinal), `Services/ShieldingVerificationCalculator.cs:75` (OrdinalIgnoreCase), `Services/SurveyPlanner.cs:212` and `Services/ShieldingVerificationSections.cs:95` (`isLead ? "Lead" : barrier.Material`)
- Evidence: `new Additional(Math.Max(0, req), material == "Lead")`
- Why it matters: a material stored as "lead" (user data or import) is treated as lead by the verification and as non-lead by AdditionalNeeded, so "additional needed" would be returned in mm of concrete-style material instead of mm Pb.
- Direction: one `ShieldingMaterials.IsLead(string?)` used everywhere.
- Confidence: medium (did not check whether material names are constrained to a fixed list).

### A15-06 · BUG · P3 · Verification report prints date-only fields with a time and omits the reference/survey time the decay used
- Where: `Services/ShieldingVerificationReportService.cs:64-70` (`DateTime d => d.ToString("g")`), `:107,109,113`
- Evidence: `DateTime date => date.ToString("g", CultureInfo.CurrentCulture)`; `Calibration due {Text(v.MeterCalibrationDue)}`, `at {Text(v.SourceReferenceDate)}`
- Why it matters: `MeterCalibrationDue`, `SourceCalibrationDue`, `SourceReferenceDate` are `DateTime?` date-only values, so the PDF shows "11/20/2026 12:00 AM". The check-source line shows the reference date but not `SourceReferenceTime`, nor the survey time (`v.Date:d` only), although the expected-reading cross-check decays between those moments, so a reader cannot reproduce it. Booleans and `PassFraction` are printed raw ("True").
- Direction: a `Date` format for date-only fields and print the times; format bools as Yes/No.
- Confidence: high for the format; medium for "date-only" (inferred from names).

### A15-07 · BUG · P3 · `UiScaleService.EnvironmentOverridesScale` is true for an unusable OLYMPUS_UI_SCALE
- Where: `Services/UiScaleService.cs:98-99` vs `:215-221`
- Evidence: `!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OLYMPUS_UI_SCALE"))` vs `double.TryParse(...) && envScale > 0`
- Why it matters: with `OLYMPUS_UI_SCALE=abc` (or 0) the Settings page (`SettingsViewModel.cs:164`) says the environment variable overrides the settings, while `GetForcedScale` ignores it and the saved scale applies.
- Direction: `EnvironmentOverridesScale => TryGetEnvScale(out _)` sharing the parse with `GetForcedScale`.
- Confidence: high.

### A15-08 · BUG · P3 · Start-up asset backup is fire-and-forget and only catches IO exceptions
- Where: `Services/StartupTasks.cs:65`
- Evidence: `_ = AssetBackupService.RunAfterAutomaticBackupAsync(CancellationToken.None, systemTask: true);` (the callee catches only `IOException or UnauthorizedAccessException or InvalidOperationException`, AssetBackupService.cs:66)
- Why it matters: any other exception (e.g. SqliteException while recording the audit entry, ArgumentException on a bad folder path) is never observed: no log line, no notice.
- Direction: wrap in `Task.Run(...).ContinueWith(log on fault)` or catch broadly inside the callee.
- Confidence: low (did not trace AssetBackupService.RunAsync for what else it can throw).

### A15-09 · BUG · P3 · One unreadable user theme file stops all later user themes loading
- Where: `Services/ThemeService.cs:112-121`
- Evidence: `try { foreach (var file in Directory.EnumerateFiles(UserFolder, "*.json").Order()) Add(themes, Parse(File.ReadAllText(file), file)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException)`
- Why it matters: the try wraps the whole loop, so a locked or permission-denied file aborts the remaining files; the user's other themes vanish from Settings with only a log entry.
- Direction: move the try inside the loop, per file.
- Confidence: high.

### A15-10 · BUG · P3 · Staged verification photo is moved before its new path is persisted
- Where: `Services/VerificationPhotoStore.cs:76-85`; caller `Models/Shielding/ShieldingVerificationManager.cs:574-581`
- Evidence: `File.Move(current, target); photo.FilePath = GlobalConfig.ToStoredAssetPath(target);` and the caller then runs `UPDATE ShieldingVerificationPhotos SET FilePath` in a separate transaction without a try
- Why it matters: if that UPDATE throws after the move, the DB still points at the staging path, the file is gone from it, and the photo is unreachable (the report prints "Photograph unavailable").
- Direction: move after the DB update commits, or move back on failure.
- Confidence: low (did not check the editor's handling of a thrown exception from PlacePhotos).

### A15-11 · DEAD · P3 · DicomHeader.Dlp and DicomHeader.Kar are never set or read
- Where: `Services/Dicom/DicomHeader.cs:55,57` (and `Services/Dicom/DicomTagMap.cs:19,45-46`: the "DLP" and "Ka,r" quantities always return null; `DicomTagMap.Quantities` is read only by a test)
- Evidence: `public double? Dlp { get; init; }` / `public double? Kar { get; init; }`; `DicomFileReader.BuildHeader` (DicomFileReader.cs:150-190) sets Kvp, Mas, ExposureTimeMs, Ctdivol, Kap, OrganDose, EntranceDose but neither of these
- Why it matters: they look like dose fields the import supports but are always null (grep of `\.Dlp\b|\.Kar\b|Dlp =|Kar =` across src, excluding tests, found only the declarations and unrelated shielding/worksheet names).
- Direction: delete them, or populate them from the RDSR / DicomTagMap.
- Confidence: high (grep over whole repo; tests included in the check).

### A15-12 · BUG · P3 · De-identification leftover check ignores name parts shorter than 3 characters
- Where: `Services/Dicom/DicomAnonymiser.cs:184`
- Evidence: `name.Split(new[] { '^', ' ', '=', ',' }, ...).Where(p => p.Length >= 3)`
- Why it matters: a patient named "Li^Wu" or "Ng^Xu" has no searchable name part, so a SeriesDescription (kept from the source) or another free-text element containing it survives anonymisation without a leftover hit; for "Wu^Chen" only "Chen" is searched.
- Direction: for short parts match whole-word only (word-boundary compare) instead of dropping them, or report that short names could not be checked.
- Confidence: medium (documented threshold; privacy impact depends on what free text the series carries).

### A15-13 · BUG · P2 · A folder or DICOMDIR import aborts completely when any subfolder is inaccessible
- Where: `Services/Dicom/DicomSeriesLoader.cs:100-103`
- Evidence: `files.AddRange(Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories));` (also the DICOMDIR branch at :103 and the ZIP branch at :112)
- Why it matters: the `SearchOption` overload throws `UnauthorizedAccessException` at the first directory it cannot read (for example `System Volume Information` when the user picks a USB or CD root, the usual place for a DICOMDIR). The exception escapes `Scan` (the catch in `Scan` rethrows), so the whole import fails with "Could not read the files: Access to the path ... is denied" (DicomViewerViewModel.cs:204) although the class contract says it "never throws for bad files". Nothing already read is shown.
- Direction: enumerate with `new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }` (and record a SkippedFile for the folder if wanted).
- Confidence: medium (traced the call; behaviour of the SearchOption overload on a protected folder is from .NET knowledge, not run here).
- **Verification:** PLAUSIBLE, severity P2. `Services/Dicom/DicomSeriesLoader.cs` `ScanInto` uses `Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)` for a folder and for the DICOMDIR parent, with no try/catch around either. `Scan` catches everything only to delete temps and then `throw;`s. The caller at ViewModels/DicomViewerViewModel.cs:202-205 catches the exception and shows `"Could not read the files: " + e.Message`, keeping only what was imported before. So the whole pick fails if enumeration throws. The one link I cannot settle by reading is the .NET behaviour: per the runtime source, the `SearchOption` overload maps to `EnumerationOptions` with `IgnoreInaccessible = false` (unlike `new EnumerationOptions()`, where it defaults to true), so an unreadable subfolder should throw `UnauthorizedAccessException` lazily while the list is built. **Correction:** the ZIP branch is not affected. It enumerates our own temp extraction folder, and its catch already includes `UnauthorizedAccessException` (it records a SkippedFile). The proposed fix (`EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }`) is right.

### A15-14 · BUG · P2 · Simulated-series write can throw after the whole simulation ran when a name is longer than DICOM allows
- Where: `Services/Dicom/DicomSimulationWriter.cs:239-241` (and `Validate` :189-206)
- Evidence: `ds.AddOrUpdate(DicomTag.StudyDescription, r.StudyDescription); ds.AddOrUpdate(DicomTag.SeriesDescription, r.SeriesDescription); ds.AddOrUpdate(DicomTag.ManufacturerModelName, "Simulated " + r.UnitModelName);` while `Validate` only length- and ASCII-checks Kernel, ImageComments and Reconstruction
- Why it matters: those three tags are LO (max 64 characters). The simulation study name may be 120 characters (`SimulationManager.MaxNameLength = 120`), the unit name 80 (`SimulatedUnitManager.MaxNameLength = 80`, plus the 10-character "Simulated " prefix). fo-dicom validates LO length when the element is created, so such a name should throw a `DicomValidationException` inside `BuildSlice`, after the acquisition and reconstruction have been computed; the job is then marked Failed (SimulationJobs.Acquisition.cs:117-122). The writer also sets no Specific Character Set, so non-ASCII letters in those names (accents, µ) are not representable (the comment at :199 says they must be ASCII but only the kernel and comments are checked).
- Direction: validate (or truncate and transliterate) StudyDescription, SeriesDescription and UnitModelName in `Validate` before any slice is built, or reject over-long names at entry.
- Confidence: low-medium (read the code and the name limits; did not run fo-dicom to confirm it validates on `AddOrUpdate`, and there is no test with a long name).
- **Verification:** REFUTED (throw) / PLAUSIBLE (non-conformant tags), severity P3. `DicomSimulationWriter.WriteAsync` (Services/Dicom/DicomSimulationWriter.cs ~:160-163) calls `DicomSetup.EnsureInitialised()` before any `BuildSlice`. EnsureInitialised (Services/Dicom/DicomSetup.cs:31-43) builds fo-dicom with `.SkipValidation()` on both the codec and the fallback path. In fo-dicom 5.x (5.2.6 here, Directory.Packages.props:15) that turns off `DicomValidation.AutoValidation`, so `AddOrUpdate` of a >64-character LO does not raise a `DicomValidationException`. The claimed "job fails after the whole simulation ran" therefore does not happen. The lengths are real: SimulationManager.MaxNameLength = 120 (Models/Simulation/SimulationManager.cs:32) and SimulatedUnitManager 80 (+ "Simulated "). `Validate` (:189-206) checks only Kernel, ImageComments and Reconstruction, so over-long StudyDescription/SeriesDescription/ManufacturerModelName are written as they are, which is non-conformant LO. **Correction:** the cause is wrong: there is no throw, because validation is globally skipped. The real issue is the silent output of non-conformant LO / unencoded non-ASCII values. Fix: truncate/transliterate (or validate) those three values in `Validate`, or cap the names at entry.

### A15-15 · PERF · P3 · Preload hand-off calls `FrameAt` per frame, which walks the slice list each time
- Where: `Services/Dicom/DicomSeriesLoader.cs:174-175`, `:40-50`; same pattern in `Services/Dicom/SeriesPreloader.cs:63` (`item.Series.FrameAt(item.Index)` per work item)
- Evidence: `for (var i = 0; i < s.FrameCount; i++) if (frames.TryGetValue(s.FrameAt(i).Header, out var frame)) store.Set(i, frame);`
- Why it matters: `FrameAt` is O(number of slices), so the loop is O(n^2) per series (a 3000-slice series is about 4.5 million steps, on the thread that finishes the scan).
- Direction: walk `s.Slices` once keeping a running frame index.
- Confidence: high for the complexity; low for the user-visible cost.

### A15-16 · BUG · P3 · DicomSetup double-checked lock reads a non-volatile flag
- Where: `Services/Dicom/DicomSetup.cs:18,25-28`
- Evidence: `private static bool _initialised; ... if (_initialised) return;` outside the lock, `CodecsAvailable` written before `_initialised = true`
- Why it matters: on weakly ordered CPUs a thread that reads `_initialised == true` without acquire semantics may still read `CodecsAvailable == false`, so compressed images would be reported as "Codec not available" until another thread's write becomes visible. Low probability.
- Direction: mark `_initialised` volatile (or use `Lazy<T>`/`LazyInitializer`).
- Confidence: low (theoretical; x64 is unaffected).

### A15-17 · PERF · P3 · fo-dicom fallback decodes greyscale pixel by pixel with division and modulo per pixel
- Where: `Services/Dicom/DicomPixelLoader.cs:138-139` (and :127-132 for colour)
- Evidence: `values[i] = (float)(pixels.GetPixel(i % w, i / w) * slope + intercept);`
- Why it matters: every compressed greyscale frame (JPEG lossless mammography or DX frames of 20 million pixels) pays one virtual `GetPixel` call, a division and a modulo per pixel on each frame load, while the native path was written specifically to avoid per-pixel calls.
- Direction: iterate y then x (no div/mod) or read the decoded frame buffer through `pixels`' typed arrays once.
- Confidence: medium (cost not measured).

### A15-18 · CONSISTENCY · P3 · Technique names, tags, units and captions live in four parallel tables keyed by string literals
- Where: `Services/Dicom/DicomFileReader.cs:250-267` (`TechniqueTags`), `Services/Dicom/TechniqueFormat.cs:16-20` (`CornerOrder`), `:23-34` (`Unit` switch), `:76-82` (`Corner` caption switch), `Services/Dicom/DicomHeaderSummary.cs:92` (`"CTDIvol"` literal)
- Evidence: `("Exposure (mAs)", DicomTag.Exposure)` here, `"Exposure (mAs)" => "mAs"` and `"kVp" or "mA" or "Exposure (mAs)" or ... => null` there
- Why it matters: adding or renaming one technique value (say "Echo train") means editing four places by matching strings; a miss gives a value with no unit, no corner position (it sorts last in the summary) or a wrong caption, with no compile error. `DicomAnonymiser.Kept` also derives from `TechniqueTags`.
- Direction: one `TechniqueField(Name, Tag, Unit, CornerCaption, CornerRank)` table that all four read.
- Confidence: high.

### A15-19 · BUG · P3 · Fast reader's simulation check on a Contributing Equipment Sequence is case-sensitive but `SimulationMarkers.IsSimulated` is not
- Where: `Services/Dicom/FastHeaderReader.cs:61,183,194`; `Services/Dicom/SimulationMarkers.cs:55-56`
- Evidence: `data.Slice(start, (int)length).IndexOf(SimulationManufacturerBytes) >= 0` (byte-exact "Olympus simulation") vs `string.Equals(Text(item, DicomTag.Manufacturer), Manufacturer, StringComparison.OrdinalIgnoreCase)`
- Why it matters: a file whose only remaining simulation marker is a Contributing Equipment item written in another case (a re-export that changed case, "OLYMPUS SIMULATION") is not sent to fo-dicom by the fast reader, so `IsSimulated` is false and the series can be imported or saved as a real record. The class comment promises any one marker is enough.
- Direction: search the bytes case-insensitively (`IndexOf` with an ASCII case-insensitive comparison) or always hand files with a Contributing Equipment Sequence to fo-dicom.
- Confidence: low (only affects files re-written by third-party tools; other markers usually survive).

### A15-20 · BUG · P2 · One undecodable key image drops every key image from the test report
- Where: `Services/Imaging/ReportImages.cs:93-98` (catch list), `:69`; caller `Services/Reporting/ReportContextBuilder.cs:66-70`
- Evidence: `catch (Exception e) when (e is IOException or InvalidOperationException or ArgumentException or NotSupportedException or FellowOakDicom.DicomException)` around `DicomPixelLoader.Load(header, index)`, which throws `DicomPixelException : Exception` (DicomPixelLoader.cs:11)
- Why it matters: `Render` is documented to return null (so the report shows "Image file missing: ...") when a file can't be read, but the pixel loader's own exception type is not in the filter. A compressed key image on a machine without the native codec ("Codec not available for ..."), a corrupt frame or a missing frame number throws out of `Task.Run`, out of `ForSessionAsync`, and `ReportContextBuilder` catches it generally and sets `keyImages` to empty: every key image of the session, including the good ones, is left out of the PDF with only a log warning.
- Direction: add `DicomPixelException` to the filter (or catch `Exception` except cancellation, as `ReadWithFoDicom` does) so only the bad image becomes the "missing" placeholder.
- Confidence: high (traced `DicomPixelLoader.Load` -> `LoadWithFoDicom` throws and the catch list; did not run it).
- **Verification:** CONFIRMED, severity P2. `DicomPixelException` is declared `: Exception` (Services/Dicom/DicomPixelLoader.cs:11). `Load`/`LoadWithFoDicom` (:44-117) throw it for no image, unreadable file (wrapping IOException/DicomException/UnauthorizedAccess at :72-74), missing codec (:83/:94/:99), decode failure (:103/:117) and a missing frame (:111). The filter in `ReportImages.Render` (Services/Imaging/ReportImages.cs ~:93-94) lists only IOException, InvalidOperationException, ArgumentException, NotSupportedException and DicomException. The exception therefore escapes `Task.Run` and `ForSessionAsync` (:69). At Services/Reporting/ReportContextBuilder.cs:64-70 it is caught generally, and `keyImages` stays empty, so all key images are dropped with only a log warning. **Correction:** none. Note that wrapping makes even the "file missing/locked" case, which the filter was meant to handle, fall through. Adding `DicomPixelException` to the filter is the minimal fix.

### A15-21 · PERF · P3 · Every report rescans the whole series folder to render a few key images
- Where: `Services/Imaging/ReportImages.cs:53-57`
- Evidence: `var scan = await DicomSeriesLoader.ScanAsync(new[] { w.Folder }, null, ct)` once per series with key images, then `series.FrameAt(scannedIndex)` per key image
- Why it matters: a saved 500-slice CT series has every header parsed (on all cores) each time the report is generated, to render one or two images; the registered `ImageSeriesFile` rows already give each file's name, index and frame count.
- Direction: read headers only for the files that hold the key slices (map saved index to file through `ImageSeriesFile.FrameCount`), or cache the scan per series for the duration of the report.
- Confidence: medium (cost not measured).

### A15-22 · BUG · P3 · Image-save staging folders left by a crash are never cleaned up
- Where: `Services/Imaging/SeriesSaver.cs:64,106-109`
- Evidence: `var staging = Path.Combine(GlobalConfig.assetPath_Images, ".staging", uid); ... finally { if (!moved) DeleteFolder(staging); }`
- Why it matters: the `finally` only runs when the process survives. A crash, power loss or kill during a save leaves `Images/.staging/<uid>` holding a full anonymised copy of the series, forever (the asset backup skips it, `AssetBackupService.cs:110`, and a grep of the repo finds no other reference to `.staging` under Images). Compare `VerificationPhotoStore.CleanStaleStaging`, which exists for the same situation.
- Direction: delete `Images/.staging/*` older than a day at start-up (no row can refer to them: rows are registered only after staging is complete and before the move, so check no `ImageSeries.Folder` matches).
- Confidence: medium (searched the repo for `.staging` cleanup; could be done through a path I did not grep, e.g. a generic temp sweep).

### A15-23 · SPAGHETTI · P3 · Test-only DICOM builders ship in the application assembly
- Where: `Services/Imaging/SyntheticDicom.cs:34,182,202,227,243,275`
- Evidence: grep of the repo: `CtSlice`, `MonoSlice`, `RgbSlice`, `MultiFrame`, `UltrasoundSlice`, `UndecodableSlice` have 0 production callers and 34/16/8/8/11/4 test callers; only `WriteCtSeries`, `WriteMrSeries`, `Disc` and `RingArtifact` are used by production code (warm-up, demo data)
- Why it matters: about 200 lines of fixture code (including an "undecodable JPEG 2000" slice) are compiled into the product and reachable by anything.
- Direction: move the test-only builders into the test project (or an internal test-support file) and keep the series writers the product uses.
- Confidence: high for the call counts; low that it matters.

### A15-24 · BUG · P3 · Fast header reader swallows a shorter list of exceptions than the fo-dicom path
- Where: `Services/Dicom/FastHeaderReader.cs:102-108` vs `Services/Dicom/DicomFileReader.cs:103-118`
- Evidence: fast: `catch (Exception e) when (e is IOException or UnauthorizedAccessException or DicomException or FormatException or ArgumentException or InvalidOperationException or OverflowException)`; fo-dicom path: `catch (Exception e)` around the same `BuildHeader`
- Why it matters: `FastHeaderReader.TryRead` calls the shared `DicomFileReader.BuildHeader`. An exception of another type (InvalidCastException, NullReferenceException, KeyNotFoundException from a malformed file) leaves the fast path as-is, escapes `Parallel.For` in `DicomSeriesLoader.ScanInto` as an AggregateException and fails the whole import, whereas the same bad file read by fo-dicom would just be skipped with "File is truncated or unreadable". The class contract is "never throws for bad files".
- Direction: catch `Exception` (excluding OutOfMemory) in `TryRead` and return null so fo-dicom decides, as the comment there already says.
- Confidence: low (no concrete input found that raises such an exception; asymmetry traced by reading).

#### Files with no findings
- `Services/TableImportTypes.cs`
- `Services/UserNotices.cs`
- `Services/Dicom/DicomBlackout.cs`
- `Services/Dicom/DicomHeaderSummary.cs`
- `Services/Dicom/DicomImportWarmUp.cs`
- `Services/Dicom/NativePixelReader.cs`
- `Services/Dicom/PrivateReconstruction.cs`
- `Services/Dicom/SimulatedSeriesGuard.cs`
- `Services/Imaging/ImageRenderer.cs`
- `Services/Imaging/LutFiles.cs`
- `Services/Imaging/OverlayColors.cs`
- `Services/Imaging/SavedSliceMap.cs`
- `Services/Imaging/SeriesZipExporter.cs`

#### Not covered
Nothing: all 38 files in the slice were read in full. Not verified: nothing was built or run (no dotnet); fo-dicom, QuestPDF and Avalonia behaviour mentioned in findings 13, 14 and 16 is from knowledge of the libraries, not from running them.

## A16: `Services/Reporting`, `Services/Reporting/Blocks`, `Services/Simulation`

Slice: Services/Reporting (15 files) and Services/Simulation (20 files), commit 0d8c37f.

### A16-01 · BUG · P3 · PageMap.From drops the "page break before" mark when an unmarked block sits between the break and the next marked block
- Where: `Services/Reporting/PageMap.cs:58-77` (compare `Services/Reporting/PageOverflow.cs:34-39`)
- Evidence: in `From`, `breakSeen = false;` is executed after every block with a usable id, including blocks whose marker was not found (`if (found.Count > 0) {...}` then `breakSeen = false;`). `PageOverflow.Compute` does `if (... map.FirstPage(block.Id) is not { } start) continue;` before it resets `breakSince`, so it keeps the break across an unmarked block.
- Why it matters: layout `A, pageBreak, B(hidden by its when/client copy/hide-when-empty), C` - C is not recorded in `_breakBefore`, so `LastPage(A)` returns C's page (taken as "A runs onto that page") instead of `C-1`; `SpansPages(A)` is then true and the designer canvas shows "continues on page N" for a block that ended on purpose. `PageOverflow` for the same layout correctly treats the break as belonging to A, so the two disagree.
- Direction: reset `breakSeen` only inside the `found.Count > 0` branch (same rule as `PageOverflow`), or compute both from one shared helper that yields (block, breakBefore) pairs.
- Confidence: medium (traced the code; did not run the designer or check how the canvas consumes `LastPage`).

### A16-02 · CONSISTENCY · P3 · Page geometry (paper size, orientation, margin clamp) is worked out three different ways
- Where: `Services/Reporting/Blocks/ReportStyle.cs:44-50`, `Services/Reporting/Blocks/TableBlocks.cs:309-316`, `Services/Reporting/ReportRenderer.cs:208-221`
- Evidence: `ContentSize` clamps margins to 0..200; `ReadingsBlock.PageContentWidth` clamps to 18..72; `ConfigurePage` uses the raw `settings.Margins` (clamp 18..72 only in the fallback pass). The A4/Letter + landscape lines are copied into all three.
- Why it matters: a template margin outside 18..72 (the designer limits to 18..72, but a hand-edited or imported layout is only checked by the validator) gives a picture estimate (`PictureBox`/`PageCapHeight`) and a page-table width (`Plan`) that differ from the real page, so a picture may overflow or a page table be planned for the wrong width. Any change to page-size handling must be made in three places.
- Direction: one `PageGeometry.ContentSize(PageSettings, clamp)` used by `ConfigurePage`, `PictureBox` and the readings block.
- Confidence: high for the duplication; low for real-world impact (did not check how out-of-range margins reach the renderer).

### A16-03 · CONSISTENCY · P3 · Formula/work picture drawing is duplicated between the formula block and the readings block
- Where: `Services/Reporting/Blocks/LayoutBlocks.cs:49-69`, `Services/Reporting/Blocks/TableBlocks.cs:104-105,366-369`
- Evidence: `FormulaBlockRenderer` calls `ReportStyle.PictureBox(c, bmp, context, 60, 200)` with its own constants `FormulaPercent`/`PictureMaxHeight`; `TableBlocks.LimitedImage` is the same call (percent 60/50, max 200 hard-coded).
- Why it matters: the 60 percent / 200 pt policy lives in two places and in two forms (constants vs literals).
- Direction: have `FormulaBlockRenderer` call `TableBlocks.LimitedImage` (or move both to `ReportStyle` with named constants).
- Confidence: high.

### A16-04 · DEAD · P3 · `ReportFollowUp.DueDate` is always null, so the due-date branch of the follow-ups block never runs
- Where: `Services/Reporting/ReportContextBuilder.cs:161`, `Services/Reporting/ReportContext.cs:12`, `Services/Reporting/Blocks/SessionBlocks.cs:156`
- Evidence: `new ReportFollowUp(..., i.Severity, i.IsOpen, null)` is the only construction (grep `ReportFollowUp(` over the repo: only this one).
- Why it matters: `FollowUpsBlock` formats " · Due <date>" for a value that is never supplied; a reader of the renderer assumes due dates print.
- Direction: either fill it from the issue's due date (if `TestIssues` has one) or drop the field and the branch.
- Confidence: high (grep done); did not check whether `TestIssue` carries a due date.

### A16-05 · DEAD · P3 · No-op `try/catch { throw; }` and a pass-through `StatusText`
- Where: `Services/Reporting/ReportRenderer.cs:331-339`, `Services/Reporting/Blocks/TableBlocks.cs:26`
- Evidence: `try { renderer.Compose(...); } catch { // Rethrown ... throw; }`; `internal static string StatusText(TestResult r) => r.Status;`
- Why it matters: noise that suggests behaviour (wrapping, translation of "Recorded") that does not exist.
- Direction: delete the try/catch; replace `StatusText(r)` by `r.Status` (3 call sites in TableBlocks.cs).
- Confidence: high.

### A16-06 · PERF · P3 · The suite assignment is resolved twice per report
- Where: `Services/Reporting/ReportContextBuilder.cs:47` and `:100` (`TestReportService.ProtocolFor` -> `ReleaseManager.AssignmentFor`, `Services/TestReportService.cs:34`)
- Evidence: `suite = ReleaseManager.AssignmentFor(session)?.Resolved;` then `Protocol = Optional("the protocol", () => TestReportService.ProtocolFor(session))`, which calls `AssignmentFor(session)` again.
- Why it matters: `AssignmentFor` reads the version, parses the stored definition, resolves and for-each expands it and lists all suites; doing it twice per report doubles that cost (more for combined reports of many sessions).
- Direction: build the protocol from the already resolved suite (`TestReportService` already has `ProtocolOf(resolved, session)`; expose it) and only fall back to `ProtocolFor` when `suite` is null.
- Confidence: medium (read `AssignmentFor`; did not measure).

### A16-07 · PERF · P3 · Formula and shown-work pictures are typeset for every suite test in range, whether or not it will print
- Where: `Services/Reporting/ReportContextBuilder.cs:427-441`
- Evidence: `foreach (var resolved in suite.Tests) { ... if (block.Flag("showFormula")) AddFormula(...); if (block.Flag("showWork")) AddFormula(..., work: true); ...}`
- Why it matters: the readings block only prints results that have inputs or notes (`ReadingsBlock.Entries`), and skips Not-performed ones with `skipNotPerformed`; typesetting runs MathRenderer on the UI thread for all the tests of a large suite (and for each for-each instance) anyway.
- Direction: restrict to the test ids in `session.Results` that pass the same filter (share `Entries` logic) before calling `AddFormula`.
- Confidence: medium (not measured).

### A16-08 · PERF · P3 · `when` conditions rebuild the formula scope and are evaluated again in the probing pass
- Where: `Services/Reporting/ReportRenderer.cs:271-304` (`LeftOut`, `WhenHolds`, `SessionScope`)
- Evidence: `WhenHolds` calls `SessionScope(context)` (several LINQ counts over `session.Results`) per block that has a `when`; `LeftOut` runs again for every block in the probing and fallback passes and for blocks inside columns.
- Why it matters: small, but a report with many conditional blocks that falls back to probing evaluates each condition up to three times.
- Direction: build the `FormulaScope` once per context (cache on the render, e.g. a `Lazy<FormulaScope>` next to the thread-static state).
- Confidence: medium.

### A16-09 · BUG · P2 · phantom-materials.json overrides (D19) are never applied: `PhantomMaterialOverrides` has no production caller
- Where: `Services/Simulation/PhantomMaterialOverrides.cs:103-145` (`Current`, `Load`, `Reload`, `Apply`); consumers that use the built-in library instead: `Services/Simulation/SimulationThumbnails.cs:293`, `Services/Simulation/SimulationThumbnails.Slices.cs:79`, `Olympus.Simulation/Pipeline/SimulationRecipe.cs:167` (`Materials { get; init; } = PhantomMaterialLibrary.BuiltIn`)
- Evidence: `grep -rn "PhantomMaterialOverrid\|phantom-materials.json" /home/claude/oly/src --include=*.cs --include=*.axaml` matches only the class itself and `Tests/Olympus_2.Tests/Simulation/PhantomMaterialOverridesTests.cs`. `SimulationRequestMapper.Request` never sets `Recipe.Materials`. `architecture.md:202,546` say the file "overrides cited material values (D19)".
- Why it matters: a physicist who edits phantom-materials.json (density, mass fractions, MR/acoustic values) and restarts as the template instructs gets no change in any simulated image, thumbnail or dose run, and nothing is marked "user-entered" anywhere; the template file is not even written, because `Load` is never called. A documented, traceability-motivated feature silently does nothing.
- Direction: either wire it (`SimulationRequestMapper.Request` sets `Recipe = recipe with { Materials = PhantomMaterialOverrides.Current.Library }`, thumbnails/GeneratorParametersViewModel use the same library, Settings shows `Problems`/`SourceNotes`), or delete the class, its tests and the D19 claim.
- Confidence: high that nothing in src calls it (grep done over .cs and .axaml); not checked: reflection or a non-src consumer.
- **Verification:** CONFIRMED, severity P2. grepping `PhantomMaterialOverrides` over .cs/.axaml outside Tests/ matches only Services/Simulation/PhantomMaterialOverrides.cs itself. `Current` (~:103-114), `Load` (~:120-144) and `Reload` (~:117) have no production caller. Every consumer uses the built-in library: Olympus.Simulation/Pipeline/SimulationRecipe.cs:167 (default `Materials = PhantomMaterialLibrary.BuiltIn`), SimulationThumbnails.cs:293, SimulationThumbnails.Slices.cs:79, ViewModels/Simulation/GeneratorParametersViewModel.cs:89. The claim also missed Olympus.Simulation/Physics/Ct/Dose.cs:224 and :264. No `with { Materials = ... }` appears in SimulationRequestMapper (its only `Recipe with` at :123 sets Matrix/Method/OsSart). Since `Load` is never called, the template file is never written either. architecture.md:202 and glossary.md:553 describe the override as working, and D19 (architecture.md:546) is the general rule it implements. **Correction:** add the two Dose.cs call sites, which hard-code `PhantomMaterialLibrary.BuiltIn` and would not pick up a recipe-level library even once the mapper is wired. Also, the file does not exist for users to find, so the "edits and restarts as the template instructs" scenario requires creating it by hand. The harm is documentation/traceability more than wrong output; P2 stands.

### A16-10 · BUG · P2 · Reconstruct... writes DICOM without the dose tags, Image Comments and iterative private block that an acquisition writes
- Where: `Services/Simulation/SimulationJobs.Reconstruction.cs:91-92` vs `Services/Simulation/SimulationJobs.Acquisition.cs:95-99`
- Evidence: acquisition: `new SimulationDicomRequest(...){ Dose = dose, ImageComments = ImageComments(result.Fingerprint), Reconstruction = ReconstructionInfo(result.Fingerprint.Iterative) }`; reconstruction job: `new SimulationDicomRequest(result.Volume, ..., reconstruction.Name, fingerprint, folder);` (no initialiser, no `job.Runner.Dose(...)` call).
- Why it matters: a reconstruction made with Reconstruct... (which may choose SAFIRE-/ADMIRE-style, `SimulationRequestMapper.WithReconstruction`) has no CTDIvol, tube current, exposure time or collimation tags, no "limited kernel" Image Comments note and no Olympus reconstruction private block (method, profile, strength), so exported DICOM of the same study differs by series and an iterative series is not identifiable from its tags. The runner used (`_acquisitionRunner`) already carries the CTDI cache, so the data are available.
- Direction: extract one `WriteSeries(job, result, reconstruction, folder)` used by both run methods (they also duplicate the progress mapping, FileCount/SizeBytes sums and publish/undo), and pass the same Dose/ImageComments/Reconstruction fields.
- Confidence: medium (traced both request constructions; not checked whether omitting them is a deliberate decision recorded in a plan doc, nor the writer's behaviour with null `Dose`).
- **Verification:** CONFIRMED, severity P2. Services/Simulation/SimulationJobs.Reconstruction.cs:91-92 builds `new SimulationDicomRequest(...)` with no object initialiser, so `Dose`, `ImageComments` and `Reconstruction` stay null. Services/Simulation/SimulationJobs.Acquisition.cs:83 computes `job.Runner.Dose(...)` and :95-98 sets `Dose = dose, ImageComments = ImageComments(result.Fingerprint), Reconstruction = ReconstructionInfo(result.Fingerprint.Iterative)`. The writer only adds dose when `r.Dose is { }` (DicomSimulationWriter.cs ~:257), so null is handled and the result is simply missing tags. `ImageComments`/`ReconstructionInfo` (Acquisition.cs:180-189) are pure functions of the fingerprint, which the reconstruction job already has (`result.Fingerprint`, :88). The job is created with `_acquisitionRunner(store)` (Reconstruction.cs ~:57), so `Dose` is callable. No test covers the reconstruction job's DICOM content, and I found no plan or architecture note making the omission deliberate. **Correction:** none on the facts. Severity: the missing iterative private block and limited-kernel note make the series mislabelled relative to plan step 5.9g (P2). The missing dose tags alone would be P3, since a reconstruction does not change dose. Copying the acquisition's stored dose (or recomputing it) is a design choice. ImageComments and Reconstruction can be added without extra computation.

### A16-11 · BUG · P3 · A failure after the rows commit can leave a Complete study whose files were discarded
- Where: `Services/Simulation/SimulationJobs.Acquisition.cs:108-124` (also `Services/Simulation/SimulationJobs.Reconstruction.cs:102-126`)
- Evidence: `CompleteAcquisition(...)` commits Complete; then `WritePreviews(...)` (catches only IOException/UnauthorizedAccess/Argument) and `Publish(...)` (same narrow list). Any other exception reaches `catch (Exception e) { store.DiscardStaged(...); TryWrite(job, "mark the study Failed", () => SimulationManager.Fail(...)) }`; `SimulationManager.Fail` does `RequireState(..., Running)` (`Models/Simulation/SimulationManager.cs:218`) and throws because the study is already Complete, which `TryWrite` only logs.
- Why it matters: the user is told "Simulation failed" while the database says Complete with a reconstruction row whose staged DICOM and raw data were just deleted (and `UndoCompletion` was not run). The reconstruction job has the same shape: `AddReconstruction` committed, `PublishStaged` throws something else, the row stays, files are discarded.
- Direction: after the commit treat every exception as a publish failure (catch `Exception` in `Publish` and in the post-commit part of the reconstruction job, run `UndoCompletion`/`UndoReconstruction`), and make `WritePreviews` best-effort with a broad catch.
- Confidence: medium (traced; which non-listed exception types can really occur here - e.g. from SkiaSharp or a path - is unverified).

### A16-12 · BUG · P3 · The free-disk-space estimate ignores ADMIRE-style sub-slices that the raw data and the time estimate include
- Where: `Services/Simulation/SimulationJobs.Acquisition.cs:49-56` (`EstimatedBytes`) vs `Services/Simulation/SimulationEstimates.cs:155-161` (`RawBytes`, `SubSlicesOf`)
- Evidence: `long sinogram = (long)request.Recipe.Views * slices * channels * sizeof(float);` has no `SubSlicesOf(request)` factor; `RawBytes` multiplies by it and says "as the job writes it".
- Why it matters: an ADMIRE-style 3D acquisition with 5 mm slices writes about 4x (10 mm: 8x) more projection rows than `EnsureFreeSpace` budgets for (5 sinogram copies), so the 2 GB margin check passes and the job can run out of disk mid-run.
- Direction: compute the sinogram bytes once (`SimulationEstimates.RawBytes(request)`) and let `EstimatedBytes` use it.
- Confidence: medium (relies on `RawBytes`' claim that sub-slices are in the written sinogram; did not read the pipeline).

### A16-13 · BUG · P3 · A failed benchmark is saved as if it were a measurement and never repeated
- Where: `Services/Simulation/SimulationEstimates.cs:218-226` (`LoadOrMeasure`), `:258-276` (`Measure`)
- Evidence: `Measure()` returns `FallbackSecondsPerWork` in its catch; `LoadOrMeasure` does `var result = stored ?? Measure(); ... if (stored is null) Save(path, result);`
- Why it matters: one failed benchmark (any of the four caught exception types) writes the 2e-9 default into simulation-benchmark.json with the current version and processor count, so later starts load it as a valid result and the set-up's "about N min" is wrong until the file is deleted or the CPU count changes. Exceptions outside the caught four fault `_benchmark`, which `EnsureBenchmarkAsync` caches (`_benchmark ??= Task.Run(...)`) and keeps returning.
- Direction: have `Measure` return `double?` and save only a real measurement; clear `_benchmark` when the task faults.
- Confidence: high for the save path (traced); medium for the faulted-task part (not run).

### A16-14 · PERF · P3 · The instant CTDIvol recomputes the same cache keys and re-reads the tables from disk on each edit
- Where: `Services/Simulation/SimulationDoseTables.cs:96-105,146-154` (`CachedNormalised`, `EnsureAsync`), called from `ViewModels/Simulation/StudyScreenViewModel.Dose.cs:51,60,73`
- Evidence: per set-up edit, `CtdiFor` calls `Cached` (EntryKey + `cache.TryGet` per grid kV), then builds `GridKvs(...).Select(EntryKey)` again, and `EnsureAsync` evaluates `cache.TryGet(EntryKey(...)) is null` and then `EntryKey` again in the lock loop. `DirectoryNormalisedCtdiCache.TryGet` reads and deserialises the whole table JSON just to answer "exists".
- Why it matters: each key hashes the unit (`CtAcquisitionPipeline.UnitHash`) and the scattering table payload; with one or two grid voltages this is 4-8 key builds and up to 4 file parses per keystroke on the view model's path.
- Direction: compute the grid keys once per request and pass them down; memoise the (unit hash, kV, bowtie) -> key map and cache found tables in memory (or add an `Exists(key)` to `INormalisedCtdiCache`).
- Confidence: medium (not measured; did not check the thread the view model's call runs on).

### A16-15 · PERF · P3 · `QuotaWarning` walks the whole simulation cache three times
- Where: `Services/Simulation/SimulationStore.cs:224-232,234-235`
- Evidence: `CacheSizeBytes()` (recursive over `CacheRoot`), then `StagesSizeBytes()` and `ScatterKernelsSizeBytes()` (recursive over subfolders of the same tree), each with one `FileInfo` per file.
- Why it matters: with many large stage files the Studies tab warning does three directory walks of a multi-GB cache (`ClearCache` does two more) for a text line.
- Direction: one enumeration that totals by top-level folder.
- Confidence: medium (the callers' thread was not checked).

### A16-16 · BUG · P3 · The compute probe and the stage cache writer catch too narrow a set of exceptions for their "best effort" contract
- Where: `Services/Simulation/ComputeSetup.cs:214-250` (`RunProbe`), `Services/Simulation/DiskStageCache.cs:320-335` (`Write`)
- Evidence: `RunProbe`: `catch (Exception e) when (e is IOException or UnauthorizedAccessException)` around `DeviceProbe.Run`; `_probing = null` is only reset after that. `Write`: `catch (Exception e) when (e is IOException or UnauthorizedAccessException or OsimFormatException)` and the class comment says "Writing is best effort: a failure is logged and the pipeline goes on."
- Why it matters: any other exception type from `DeviceProbe.Run` leaves `_probing` as a faulted task and `_state` at Checking forever, and `WaitForGpu` (`probing.Wait()`) then throws AggregateException on every acquisition. Any other exception type in `Write` (e.g. a serializer `NotSupportedException`) aborts the pipeline stage and leaves the `.tmp` file until the next start-up sweep.
- Direction: in `RunProbe` use try/finally to clear `_probing` and set Unavailable on any exception; in `Write` catch `Exception` (log, delete the temp) except `OperationCanceledException`.
- Confidence: low (inferred; `DeviceProbe.Run` itself catches errors from the device factory, so the trigger would be an unusual exception from sentinel handling or `Dispose`).

### A16-17 · BUG · P3 · A hand-edited phantom-materials.json with JSON nulls crashes instead of being reported
- Where: `Services/Simulation/PhantomMaterialOverrides.cs:120-145,156,226`
- Evidence: `Load` converts only IO/JSON/NotSupported exceptions to a problem; `Apply` does `file.Materials.Count` (null for `"Materials": null`) and `foreach (var o in e.MrRelaxation ?? [])` then `o.FieldStrengthTesla` (null element for `"MrRelaxation": [null]`).
- Why it matters: a NullReferenceException escapes `Current`, contradicting "A file that can't be read is reported and the built-ins are used". (Moot while finding 09 stands.)
- Direction: guard null list and null elements (add a problem and skip), or wrap `Apply` in the same catch.
- Confidence: medium (System.Text.Json assigns null to a non-nullable property by default; not run).

### A16-18 · CONSISTENCY · P3 · The phantom slice sampler is copied for the axial and the coronal/sagittal planes
- Where: `Services/Simulation/SimulationThumbnails.cs:127-151` (`PhantomAxialSlice`), `Services/Simulation/SimulationThumbnails.Slices.cs:32-62` (`PhantomSlice`)
- Evidence: both compile the phantom, take `Bounds(...)`, build the same `density` array (`materials.Resolve(l.MaterialKey).DensityGPerCm3.Value * l.DensityScale`) and run the same size x size loop with `compiled.LabelAt(p)`; only the plane mapping differs.
- Why it matters: a change to the density mapping or the margin has to be made twice; the axial path is reached through `PhantomSlice(Axial)` and also directly from `PhantomPng`.
- Direction: one `PhantomSlice(orientation)` with a plane-to-point function; `PhantomAxialSlice` becomes the Axial case.
- Confidence: high.

### A16-19 · PERF · P3 · `GridKvs` rebuilds the kV grid and copies it to a list on every call
- Where: `Services/Simulation/SimulationDoseTables.cs:50-69`
- Evidence: `GridKvs` calls `KvsOf(unit)` (allocates a list), then `grid.ToList().IndexOf(above)` (second copy) on each call; `GridKvs` is called from `CachedNormalised`, `Normalised`, `EnsureAsync` and from the view model per edit.
- Why it matters: small allocations repeated on a per-edit path; also an `IReadOnlyList` search could be a single loop returning the bracketing pair.
- Direction: one loop over the grid returning the bracketing voltages.
- Confidence: high for the code; impact is minor.

#### Files with no findings
- `Services/Reporting/BlockRenderers.cs`
- `Services/Reporting/IBlockRenderer.cs`
- `Services/Reporting/PageOverflow.cs`
- `Services/Reporting/Blocks/PageTableLayout.cs`
- `Services/Reporting/Blocks/PanelBlocks.cs`
- `Services/Reporting/Blocks/SimpleBlocks.cs`
- `Services/Simulation/ExportSimulationStudy.cs`
- `Services/Simulation/SimulationDose.cs`
- `Services/Simulation/SimulationJobRecords.cs`
- `Services/Simulation/SimulationJobs.Background.cs`
- `Services/Simulation/SimulationJobs.Lifecycle.cs`
- `Services/Simulation/SimulationJobs.cs`
- `Services/Simulation/SimulationNavigator.cs`
- `Services/Simulation/SimulationRequestMapper.cs`
- `Services/Simulation/SimulationStorageSettings.cs`
- `Services/Simulation/SimulationVolumeReader.cs`

#### Not covered
(none - all 35 files read in full)

