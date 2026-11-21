# Code review notes: View models

Part of the [code review of 20 November 2026](README.md). Commit `0d8c37f`, version 2.9.3. Notes only: no code was changed.

Each finding: category, severity (P1 data loss or wrong regulated result or access failure; P2 wrong result or failed operation under stated conditions, or a significant maintainability or speed cost; P3 minor), where, evidence, why it matters, direction, confidence. A **Verification** line means a second, stronger model re-traced the claim against the code.

## A17: `ViewModels`

### A17-01 · BUG · P2 · Transient IDisposable page view models are rooted by the DI root provider for the life of the process
- Where: `App.axaml.cs:38,59,78` (registration, resolution, `BuildServiceProvider()`); `ViewModels/HomeViewModel.cs:207` (manual Dispose); `ViewModels/DicomViewerViewModel.cs:67`, `ViewModels/AdminViewModel.PracticeBrand.cs:16` (both IDisposable).
- Evidence: `collection.AddTransient<AdminViewModel>();` ... `ApplicationPageNames.Admin => x.GetRequiredService<AdminViewModel>(),` where `x` is the root provider of the singleton factory; `var serviceProvider = collection.BuildServiceProvider();`. No `CreateScope` anywhere in non-test code (grepped `CreateScope|IServiceScope`).
- Why it matters: Microsoft.Extensions.DependencyInjection tracks every transient IDisposable it creates on the provider that resolved it and only releases it when that provider is disposed. HomeViewModel calls `Dispose()` when the user leaves the page, but the provider still holds a reference, so each visit to the DICOM Viewer or Admin page leaves a whole view model alive (for the viewer: all `ImportedSeries` headers, thumbnails, panes' collections, dialog manager). Memory grows with each visit in a long clinical session.
- Direction: resolve pages from a per-page `IServiceScope` that HomeViewModel disposes together with the page, or construct the IDisposable pages through a factory the container does not track (e.g. `ActivatorUtilities.CreateInstance` from the factory in `App.axaml.cs`).
- Confidence: medium (framework behaviour is well known; I did not run the app or check the `ServiceProviderOptions`/third-party container swap, and did not check every IDisposable VM in the repo).
- **Verification:** CONFIRMED, severity P3. App.axaml.cs:29-78 registers the pages as transients, and the page factory is a singleton lambda (`AddSingleton<Func<ApplicationPageNames, PageViewModel>>(x => ...)`). A singleton's factory receives the root provider, so every `x.GetRequiredService<...>()` resolves from the root. `collection.BuildServiceProvider()` uses default options, and there is no `CreateScope`/`IServiceScope`/`ActivatorUtilities` in non-test code (grepped). Microsoft.Extensions.DependencyInjection captures each transient `IDisposable` it creates in the resolving scope's disposables list until that scope is disposed, which for the root means process exit. Six pages implement IDisposable: AdminViewModel, TestSuitesViewModel, ReportTemplatesViewModel, SettingsViewModel, DicomViewerViewModel, SimulationViewModel. HomeViewModel.cs:207 disposes the old page, but the root keeps the reference. **Correction:** impact is overstated. `DicomViewerViewModel.Dispose` (ViewModels/DicomViewerViewModel.cs:525-545) clears the decoded frames (`SeriesPreloader.FramesOf(...).Clear()`), disposes panes and deletes temp folders, so what stays rooted is the VM graph (headers, thumbnails, collections), not the pixel data. This is a slow memory growth, not a wrong result or failed operation, so P3 rather than P2. The claim lists only two disposable VMs; there are six. The proposed fixes (per-page scope, or `ActivatorUtilities.CreateInstance`) are sound.

### A17-02 · PERF · P3 · Admin `Refresh()` re-walks the asset folders and reloads backup settings after every user edit, delete and manual backup
- Where: `ViewModels/AdminViewModel.cs:138-145` (Refresh), `:231` and `:262` (callers); `ViewModels/AdminViewModel.Backups.cs:74-89,124`; `ViewModels/AdminViewModel.AssetBackup.cs:85,95-103`.
- Evidence: `Refresh()` -> `LoadBackups()` -> `LoadAssetBackup()` -> `AssetStorageRefresh = RefreshAssetStorageAsync();` which runs `Directory.EnumerateFiles(..., SearchOption.AllDirectories)` three times (assets, simulation studies, simulation cache) plus `ImageSeriesManager.TotalSizeBytes()`.
- Why it matters: saving an account, deleting an account or pressing Back up now only needs the account list (or the backup list), but also triggers three recursive directory walks of what can be gigabytes of images and re-copies the backup settings over any state in the controls. On a large asset folder every account edit starts several seconds of disk IO.
- Direction: have `OpenEditor`/`DeleteUser` call `LoadAccounts()` (+ `LoadSystemInfo()` for the user count) and `BackupNow` call a `LoadBackupList()` split out of `LoadBackups`; keep the settings reload and the storage walk for page load and an explicit refresh.
- Confidence: high on the call chain (traced); impact depends on asset folder size (not measured).

### A17-03 · PERF · P3 · Database backup and restore run synchronously on the UI thread
- Where: `ViewModels/AdminViewModel.cs:295`; `ViewModels/AdminViewModel.Backups.cs:120,209`.
- Evidence: `_ = Try("Administration", () => BackupTo(path), ...)`; `Try("Backups", () => backup = BackupService.CreateBackup(...))`; `Try("Restore", () => BackupService.Restore(path, DateTime.Now), ...)`.
- Why it matters: SQLite online backup of a multi-hundred-MB database (and the safety copy + replace in Restore) freezes the window with no progress indication; the asset backup next to it correctly uses `AttemptAsync` with progress, so the two backup paths behave differently.
- Direction: use `TryAsync(... Task.Run(...))` for these three calls with an `IsBackingUp` flag that disables the buttons (as `IsAssetBackupRunning` does).
- Confidence: medium (did not measure; `BackupService` internals not read).

### A17-04 · CONSISTENCY · P3 · Backup helpers live in the demo-data partial; `BackupTo` is a pass-through used by one caller
- Where: `ViewModels/AdminViewModel.DemoData.cs:96-100`; caller `ViewModels/AdminViewModel.cs:289,295`.
- Evidence: `internal static string DefaultBackupName(DateTime now)` and `public static void BackupTo(string path) => BackupService.BackupTo(path);` sit under the "demonstration data" section.
- Why it matters: someone looking for backup behaviour reads `AdminViewModel.Backups.cs` and `AdminViewModel.AssetBackup.cs` and misses the manual "back up to file" logic, which is split across `AdminViewModel.cs` (command), `DemoData.cs` (name/wrapper) and `BackupService`.
- Direction: move `BackupDatabase`, `DefaultBackupName` into `AdminViewModel.Backups.cs` and call `BackupService.BackupTo` directly (tests call `AdminViewModel.BackupTo`; keep `DefaultBackupName` or move to `BackupService`).
- Confidence: high (grepped `BackupTo|DefaultBackupName` across the repo: only `AdminViewModel.cs`, tests and `BackupService`).

### A17-05 · DEAD · P3 · Copy-pasted `using` blocks in the Admin partials and `AdminRows.cs` reference namespaces they do not use
- Where: `ViewModels/AdminRows.cs:1-18`, `AdminViewModel.Backups.cs:1-19`, `AdminViewModel.DemoData.cs:1-18`, `AdminViewModel.cs:1-18`.
- Evidence: `AdminRows.cs` imports `Avalonia.Controls`, `Avalonia.Platform.Storage`, `Olympus_2.Views`, `ShadUI`, `System.IO` but contains only `SystemCount`, `SiteChoice`, `ModalityIntervalRow` (needs only `System`, `System.Collections.Generic`, `System.Linq`, the toolkit namespaces, `Olympus_2.Models`, `Olympus_2.Models.Testing`, `Olympus_2.Models` for Sites). `DemoData.cs` uses no `Avalonia.Platform.Storage`/`Avalonia.Controls.Templates`.
- Why it matters: signals which file owns which dependency is lost; makes the layering look wider than it is (a rows file "depending" on Views/ShadUI).
- Direction: remove unused usings (IDE0005) in these files.
- Confidence: medium (read by eye; did not compile).

### A17-06 · BUG · P3 · Black-out editor reports an unreadable file as "no ultrasound regions"
- Where: `ViewModels/BlackoutEditorViewModel.cs:130-145`
- Evidence: `catch (Exception e) when (e is IOException or DicomException or UnauthorizedAccessException) { rects = Array.Empty<BlackoutRect>(); }` then `StatusText = "This series has no ultrasound regions to suggest rectangles from.";`
- Why it matters: a missing/locked/corrupt file is swallowed without a log line and the user is told the series has no regions, so they may conclude nothing needs blacking out while burned-in text is still uncovered (the editor's purpose is de-identification). The editor is a `ViewModelBase`, so it has `Attempt`/`Try` which log and give a plain message.
- Direction: run the read through `Attempt` (or `Try`), and show "Could not read the image file" separately from "no regions".
- Confidence: high (traced; the final check is the user's "No identifying text remains" confirmation, so no silent data leak by itself).

### A17-07 · BUG · P3 · Barrier row display formatting `0.###` can silently round stored inputs when a design is edited and saved
- Where: `ViewModels/BarrierRowViewModel.cs:236-246` (`From`) and `:250-270` (`ToModel`); formatter at `ViewModels/ShieldingDesignEditorViewModel.cs:340` (outside this slice).
- Evidence: `DistanceText = ShieldingDesignEditorViewModel.Format(b.Distance)` where `Format` is `value?.ToString("0.###", CultureInfo.CurrentCulture)`; `ToModel` parses the text back with `ParseNumber`.
- Why it matters: a distance such as 2.4384 m (8 ft) or a design goal such as 0.0002 loaded from the database is shown as 2.438 / 0 and written back as the rounded value when the design is saved, changing a shielding-calculation input without the user touching it. A goal that formats to "0" would then be a 0 goal (calculator rejects `not > 0`). Most NCRP values (0.02, 0.125, 1) survive, so this only bites unusual inputs.
- Direction: format round-trippable text (`"R"`/`"G9"` or up to 6 significant digits) for the edit boxes, or keep the original double unless the text was edited.
- Confidence: low-medium (I did not trace the save path in the editor or the floorplan generation that sets distances).

### A17-08 · DEAD · P3 · `BarrierRowViewModel.IsReadOnly` raises change notifications for properties that no longer depend on it
- Where: `ViewModels/BarrierRowViewModel.cs:106-109,112,127`
- Evidence: `[NotifyPropertyChangedFor(nameof(IsEditable), nameof(CanRemove), nameof(UseFactorEditable), nameof(PreshieldingEditable), nameof(SecondaryKermaEditable))] private bool _isReadOnly;` but `PreshieldingEditable => IsPrimary && !IsSpecReadOnly;` and `SecondaryKermaEditable => IsSecondary && !IsSpecReadOnly;`.
- Why it matters: stale notification list implies the wrong rule (that a read-only row locks preshielding/K_sec); a later reader may "fix" the getters to match. `UseFactorEditable` still uses `IsReadOnly`, so the three "editable" flags follow two different rules.
- Direction: drop the two names from the attribute (or document in one place which fields follow `IsReadOnly` vs `IsSpecReadOnly`).
- Confidence: high (read).

### A17-09 · CONSISTENCY · P3 · The "month + week + day" reload triple is repeated four times instead of calling `RefreshSchedule()`
- Where: `ViewModels/DashboardViewModel.cs:462-467` (`RefreshSchedule`), `:540-546` (`TasksChanged`); `ViewModels/DashboardViewModel.Boards.cs:31-37,71-77`.
- Evidence: `BuildMonth(); BuildWeek(); RefreshTasks();` appears verbatim in `RefreshSchedule`, `TasksChanged`, `OnSelectedBoardFilterChanged` and `LoadBoardFilters`.
- Why it matters: any new part of the schedule (e.g. an agenda list) must be added in four places; `TasksChanged` -> `LoadBoardFilters` can reload the schedule twice when the selected board disappears (once in `TasksChanged`, once in the "board is gone" branch).
- Direction: call `RefreshSchedule()` from all four sites.
- Confidence: high.

### A17-10 · PERF · P3 · Dashboard `Refresh` reads units four times and sites three times, and rebuilds the worklist three times
- Where: `ViewModels/DashboardViewModel.cs:345,369,667,675` (reads), `:341,354,381` (`RebuildWorklist` calls); `ViewModels/DashboardViewModel.Worklist.cs:134-161`.
- Evidence: `EquipmentManager.GetUnits()` in "sites and units", "the dashboard charts", `LoadDueUnits` and `LoadQcAndFollowUps`; `EquipmentManager.GetSites()` in the first three; each of the three loaders that feed the worklist finishes with `RebuildWorklist()` (tile counts, LINQ regroup, six `OnPropertyChanged` calls).
- Why it matters: every dashboard open (ctor), refresh and (via the view) re-entry repeats several full-table reads plus three worklist rebuilds that each flicker the group list; cost grows with the number of units.
- Direction: one `Loading.Run("the dashboard", ...)` that reads sites/units once and passes them to `DashboardCharts.Load`, `TestSchedule.GetSchedule` and the follow-up unit lookup, or cache the unit/site lists for the duration of one `Refresh`; coalesce `RebuildWorklist` after the last loader.
- Confidence: high on the repeated reads (traced); did not measure.

### A17-11 · BUG · P3 · Selected-task attachments are read from the database inside a property-changed handler, bypassing `Loading.Run`
- Where: `ViewModels/DashboardViewModel.cs:449-453,548-559`
- Evidence: `partial void OnSelectedTaskChanged(...) { ...; LoadSelectedTaskAttachments(); }` and `foreach (var attachment in CalendarTaskRepository.GetAttachments(SelectedTask.Id))`.
- Why it matters: house convention is that page/tab loads go through `Loading.Run`. A locked or damaged database throws from inside a selection change (bound to the UI) instead of showing the page's load-error banner with Retry; with Loader inline this is an unhandled exception on the UI thread. It also reads twice per day change (selection cleared, then restored).
- Direction: `Loading.Run("the task's images", () => GetAttachments(id), list => SelectedTaskAttachments...)`.
- Confidence: medium (did not check whether `Db.Query` swallows errors).

### A17-12 · DEAD · P3 · Dashboard members used only by tests: `ChartDots`/`ChartDot`, `AttentionTile.StateWord`, `WorklistItems`
- Where: `ViewModels/DashboardViewModel.cs:28-33,85-86,205-208`; `ViewModels/DashboardWorklist.cs:87,108`; `ViewModels/DashboardViewModel.Worklist.cs:84,157`
- Evidence: grepped `ChartDot\b|ChartDots`, `StateWord`, `WorklistItems` across `*.cs`/`*.axaml`: no use in any view; `ChartDots` only in `Tests/.../WorkStateAndChartsTests.cs`, `WorklistItems` only in tests, `StateWord` nowhere except its declaration/notify attribute. The carousel was replaced by a dropdown (`ChartTitles`).
- Why it matters: `ShowChart` allocates a new `ChartDot` list with a `Label` string for every chart switch for nothing; `StateWord` returns "Due soon" for open follow-ups, which would be wrong if it were ever shown; `WorklistItems` is re-raised on every rebuild.
- Direction: delete `ChartDot`/`ChartDots`, `StateWord` and `WorklistItems` (update the tests), or keep with a note if a screen reader feature is planned.
- Confidence: high (grep across src incl. tests).

### A17-13 · BUG · P3 · Cancelling a DICOM import leaves the status line on "Reading files…"
- Where: `ViewModels/DicomViewerViewModel.cs:153,160-165,198-211,418-419`
- Evidence: `StatusText = "Reading files…";` ... `if (cts.IsCancellationRequested) { DeleteFolders(result.TempFolders); return; }` / `catch (OperationCanceledException) { // A newer import replaced this one. }` / `[RelayCommand] private void CancelImport() => _importCts?.Cancel();`
- Why it matters: after the user presses Cancel, `IsImporting` goes false but the status text still says "Reading files…", as if work continues; the cancel path never sets a message (only a newer import overwrites it).
- Direction: in both cancel paths set `StatusText = "Import cancelled."` when `ReferenceEquals(_importCts, cts)` (i.e. not replaced by a newer import).
- Confidence: high for the status text; did not check whether `ScanAsync` cleans extracted temp folders itself when it throws on cancel (the `OperationCanceledException` path does not call `DeleteFolders`).

### A17-14 · PERF · P3 · Viewer lists are `ObservableCollection`s refilled item by item instead of `BulkObservableCollection.ReplaceAll`
- Where: `ViewModels/DicomViewerViewModel.cs:179,346-360` (`Skipped`, `PickerRows`); `ViewModels/DicomViewerViewModel.Header.cs:215-224,260-262` (`HeaderRows`, `HeaderItems`)
- Evidence: `PickerRows.Clear(); foreach (var item in Series) { PickerRows.Add(...); ... }` runs on every `Series` change; `HeaderRows.Clear(); foreach ... HeaderRows.Add(r)` and `HeaderItems.Clear(); foreach (var i in items) HeaderItems.Add(i);` run on every filter keystroke.
- Why it matters: importing a study with N series rebuilds the picker N times with one change notification per row (O(N^2) notifications, each re-expanded series re-creates every slice row); typing in the tag filter on a CT header (hundreds to thousands of tags) raises one notification per tag twice (`HeaderRows` and `HeaderItems`). Convention says lists use `BulkObservableCollection<T>.ReplaceAll`.
- Direction: make these four `BulkObservableCollection<T>` and call `ReplaceAll` once per rebuild; in `ImportPathsAsync` rebuild the picker once after adding all series.
- Confidence: medium (not profiled; ItemsControl virtualisation may soften it).

### A17-15 · DEAD · P3 · `HeaderRows` is a second full copy of the filtered tag list that only feeds a count
- Where: `ViewModels/DicomViewerViewModel.Header.cs:47-52,89,215-224`; `ViewModels/DicomViewerViewModel.cs:77`
- Evidence: grepped `HeaderRows|HasNoHeaderRows` across views and code: no `.axaml` binding; used only by `HeaderCountText`, the `CollectionChanged` hook in the constructor, and tests. The UI binds `HeaderItems`.
- Why it matters: every keystroke refills a second ObservableCollection (see -14) and raises `HasNoHeaderRows` for a property nothing shows.
- Direction: compute the matching count in `ApplyHeaderFilter` (`_filteredCount`) and drop `HeaderRows`/`HasNoHeaderRows`.
- Confidence: high (grep across src and views).

### A17-16 · PERF · P3 · `OpenSavedAsync` loads every unit to title the window and checks every file with `File.Exists` on the UI thread
- Where: `ViewModels/DicomViewerViewModel.Saved.cs:136-138,183-188`
- Evidence: `EquipmentManager.GetUnits().FirstOrDefault(u => u.id == s.UnitId)` although `EquipmentManager.GetUnit(int unitId)` exists (`Models/EquipmentManager.cs:142`); `files.Count(f => !File.Exists(ImageSeriesManager.FullPath(f)))` runs before the `await`.
- Why it matters: opening a CT series with hundreds of slices on a network share does hundreds of synchronous stat calls before the first await, and every viewer open reads the whole Units table.
- Direction: use `GetUnit(s.UnitId)`; do the existence count inside the `Task.Run` of the scan (or reuse the scan's frame count against `files.Count`).
- Confidence: high (traced), impact not measured.

### A17-17 · BUG · P3 · Series thumbnails are replaced without disposing the previous bitmap
- Where: `ViewModels/DicomViewerViewModel.cs:251-257,307-314`
- Evidence: `item.Thumbnail = ToBitmap(frame.Width, frame.Height, bgra);` where `ToBitmap` makes a new `WriteableBitmap`; the old `Thumbnail` is neither disposed nor is `ImportedSeriesItem` disposable. `AdminViewModel.ShowLogo` does dispose the old bitmap, `Dispose()` here never touches thumbnails.
- Why it matters: each LUT change or pane/series switch calls `RefreshThumbnailsOf` -> a new native 64x64 bitmap per affected item; the old ones wait for the finalizer, so a session of LUT switching and repeated imports accumulates native memory (small each).
- Direction: dispose the previous `Thumbnail` after assigning the new one, and dispose all thumbnails in `Dispose()`.
- Confidence: medium (did not verify Avalonia's finalizer behaviour for `WriteableBitmap`).

### A17-18 · CONSISTENCY · P3 · The viewer view model hand-rolls try/catch and shows raw exception messages instead of `Attempt`/`Try`
- Where: `ViewModels/DicomViewerViewModel.cs:202-207`; `DicomViewerViewModel.Saved.cs:279-287,335-344`; `DicomViewerViewModel.Sync.cs:226-235`
- Evidence: `StatusText = "Could not save the measurements: " + e.Message;`, `StatusText = e.Message;` (SetBaseline), `StatusText = "Could not read the files: " + e.Message;`, each with its own filter list (`InvalidOperationException or UnauthorizedAccessException or SqliteException`).
- Why it matters: `ViewModelBase.Attempt` logs and maps the exception through `UserMessages.For`, so users get plain text; here a SQLite or IO message goes straight to the status line, and the filtered exception lists mean an unexpected type (e.g. `SqliteException` wrapped, `InvalidDataException`, `ArgumentException`) escapes the handler and crashes the UI thread from a debounced save.
- Direction: route these through `Attempt`/`AttemptAsync` and write the returned message to `StatusText` (it already returns the user-facing string).
- Confidence: medium (did not read `UserMessages.For`).

### A17-19 · BUG · P2 · Site picker card photos are cached by path for the page's lifetime, so a replaced site photo keeps showing the old image
- Where: `ViewModels/EquipmentManagerViewModel.SiteCards.cs:111,122,129,134-143`; cause in `ViewModels/SiteEditorViewModel.cs:130` and `Services/ImageService.cs:107-118`; same pattern copied in `ViewModels/ShieldingViewModel.SitePicker.cs:183-209`.
- Evidence: `private readonly Dictionary<string, Bitmap?> _cardPhotos = new(StringComparer.OrdinalIgnoreCase);` ... `if (site?.PhotoPath is not { Length: > 0 } path || _cardPhotos.ContainsKey(path)) continue;`. `SavePng` writes `GlobalConfig.SafeFileName($"{site.Name}_{site.State}") + ".png"`, i.e. the same file (and the same stored `PhotoPath`) when a site's photo is replaced. `_cardPhotos` is never cleared or invalidated (grepped `_cardPhotos`: only these two view models).
- Why it matters: edit a site, pick a new photo, save: the site band (`ShowSitePhotoAsync` -> `PhotoLoader`, whose cache key includes last-write time and length) shows the new photo, but the picker card keeps the old decoded bitmap until the page is recreated, because `ContainsKey(path)` is true. Users think the save failed.
- Direction: drop `_cardPhotos` and let `PhotoLoader` (already an LRU keyed by path + mtime + size + width) be the only cache: have `LoadCardPhotoAsync` call it directly and track in-flight loads with a per-site version like `_sitePhotoVersion`. If a page-level dictionary is kept, key it by path + file write time.
- Confidence: high (traced; did not run it).
- **Verification:** CONFIRMED, severity P3. `EquipmentManagerViewModel.SiteCards.cs:122` holds `_cardPhotos` keyed only by path; `LoadCardPhotos` (:129) skips any path already in it and `BuildCard` (:111) reads the cached bitmap. `SiteEditorViewModel.cs:128-130` saves through `ImageService.SavePng` (`Services/ImageService.cs:107-118`), which writes `SafeFileName("<Name>_<State>") + ".png"` and returns the same stored path, so a replaced photo of an unchanged name/state keeps its `PhotoPath`. After a successful edit `RefreshSites` (`EquipmentManagerViewModel.ReportsAndDesigns.cs:127-134`) calls `RebuildSiteGroups()` with the comment "the site picker's cards show the edited name, address and photo" - but the card goes through the stale dictionary, while the band (`EquipmentManagerViewModel.cs:522-527`) uses `PhotoLoader`, whose key includes LastWriteUtc and Length (`Services/PhotoLoader.cs:19`). Nothing ever clears `_cardPhotos` (grep: only the two declarations/uses). **Correction:** severity is display-only (database and file are correct, band shows the new photo; fixed by reopening the page), so P3 rather than P2. Also missing: a path whose load returned null is cached as null forever (:136-138), so a photo that failed to decode once is never retried on that page. Fix direction is fine.

### A17-20 · BUG · P3 · Closing the site-visit plan does not end the visit, so the plan pops up again after unrelated tests
- Where: `ViewModels/EquipmentManagerViewModel.SiteTools.cs:119-152` (esp. `:126`, `:137`, `:143-151`); `ViewModels/SiteViewModels.cs:228-233,278`; trigger `ViewModels/UnitTestingViewModel.cs:334-341`.
- Evidence: `_visitSiteId = site.SiteID;` set in `PlanSiteVisit`; the dialog is opened with `.WithCancelCallback(() => { })` and `SiteVisitViewModel.Close()` is `_dialog.Close(this)`; `_visitSiteId` is cleared only when `SiteVisit.Plan(...).Count == 0`. `Testing.Changed` is raised from `UnitTestingViewModel.Refresh()` after any session change.
- Why it matters: a user opens Plan Visit, closes it, and later saves a draft test or deletes a session (any unit, any site) on this page: `ContinueVisit` reopens the old site's plan over their work.
- Direction: clear `_visitSiteId` in the cancel callback / when the plan is closed without starting a test (set it only inside the `startTest` delegate path), and only continue when the changed session belongs to the visit site.
- Confidence: medium-high (traced `Testing.Changed` to `Refresh`; did not run).

### A17-21 · BUG · P3 · Saving a unit or site clears the unit selection and closes the unit workspace
- Where: `ViewModels/EquipmentManagerViewModel.cs:468-493` (esp. `:492-493`); callers `ViewModels/EquipmentManagerViewModel.ReportsAndDesigns.cs:127-146`.
- Evidence: `UpdateSelectedSite()` runs `SourceUnit.RowSelection?.Clear(); ApplyUnitFilter();` and `ApplyUnitFilter` then reads `var keep = SelectedUnitItem?.id;` (already null). `RefreshUnits`/`RefreshSites` end with `UpdateSelectedSite()`; the `keep` bookkeeping in `ApplyUnitFilter` and the comment "Re-reads units in place so the selected site stays selected" show the selection was meant to survive.
- Why it matters: after "Unit saved" the edited unit is deselected (`UpdateSelectedUnit` runs with null), so the tabs the user was on (Test Results, Images) disappear and they must find the unit again. Same for editing the site.
- Direction: in `UpdateSelectedSite`, capture `keep = SelectedUnitItem?.id` before `Clear()` (or skip the clear when the site did not change) and re-select it after the regroup.
- Confidence: medium (read; `RowSelection.Clear()` is assumed to raise `SelectionChanged`, and I did not run the page; no test asserts the selection is kept).

### A17-22 · PERF · P3 · Site picker cards recompute per-site unit lists and overdue chips on every filter keystroke and several times per load
- Where: `ViewModels/EquipmentManagerViewModel.SiteCards.cs:75-114,124-132`; `ViewModels/EquipmentManagerViewModel.cs:209-227,413`
- Evidence: `BuildCard` does `UnitList.Where(u => u.SiteID == s.SiteID).ToList()` and `TestSchedule.Evaluate(u, intervals, DateTime.Today)` for every unit of that site, for every shown site; the grid's "Units" column does `UnitList.Count(u => u.SiteID == s.SiteID)` per row; `LoadCardPhotos` does `SiteList.FirstOrDefault(s => s.SiteID == card.Id)` per card. `RebuildSiteGroups` runs on every `SiteFilterString`/state change and twice per load (`ShowLoaded`, then `LoadDueIntervals`).
- Why it matters: S sites x U units work per keystroke (e.g. 100 x 2,000 = 200k comparisons plus 2,000 `Evaluate` calls) in the UI thread; the result only changes when units, intervals or the date change.
- Direction: build an `ILookup<int?, Units>` (or per-site `(UnitCount, OverdueCount)` dictionary) in `ShowLoaded`/`LoadDueIntervals`/`RefreshUnits` and reuse it for cards, the Units column and filter changes.
- Confidence: high on the repeated work; not measured.

### A17-23 · PERF · P2 · Follow-ups page counts linked artifact records with one full query per unit (N+1)
- Where: `ViewModels/FollowUpViewModels.Images.cs:28-35`; caller `ViewModels/FollowUpViewModels.cs:147`
- Evidence: `foreach (var unitId in unitIds.Distinct()) foreach (var s in ImageSeriesManager.ForUnit(unitId)) if (s.TestIssueId is { } issueId) counts[issueId] = ...` where `ForUnit` is `Read("s.UnitID = $u", Newest, ...)` (`Models/Imaging/ImageSeriesManager.cs:192`), a full row read per unit.
- Why it matters: every load/refresh of the Follow-ups page runs one query per unit that has an open follow-up and materialises every image series of those units just to count rows with a non-null `TestIssueID`; cost grows with units times series (CT series with many rows).
- Direction: one query in `ImageSeriesManager` (`SELECT TestIssueID, COUNT(*) FROM ImageSeries WHERE TestIssueID IN (...) GROUP BY TestIssueID`, or all non-null) and call it from `ArtifactCounts`.
- Confidence: high (traced; `ImageSeriesManager.Read` internals not read, so per-row cost not confirmed).

### A17-24 · CONSISTENCY · P3 · Dose report export decides success vs failure by sniffing the message text, and the client viewer always shows failure style
- Where: `ViewModels/DosimetryViewModels.cs:244-268` (esp. `:248`); `ViewModels/ClientReportViewerViewModel.cs:98-103`
- Evidence: `await ExportDoseReport(anchor, d, m => NotifyUser("Dosimetry", m, !m.StartsWith("Could", StringComparison.Ordinal)));` versus `await DosimetryViewModel.ExportDoseReport(anchor, d, m => NotifyUser("Dosimetry", m, false));`; the callback is `Action<string>` with no success flag.
- Why it matters: the dosimetry page works only because the failure text happens to start with "Could"; reword it and failures look like successes. The client viewer passes `false` for every message, so "Report saved to ..." is shown as a non-success toast.
- Direction: change `ExportDoseReport` to take `Action<string, bool> notify` (or return the message and a bool) and use `TryAsync`-style handling so both callers share one rule.
- Confidence: high.

### A17-25 · CONSISTENCY · P3 · Fourteen per-modality count properties are kept in parallel with `Modalities`
- Where: `ViewModels/EquipmentManagerViewModel.cs:28-42,82-84,499-515`
- Evidence: `[ObservableProperty] private int _cTCount; ... _fluoroCArmCount; ... _nMPETCount;` and `UpdateSelectedSite` sets each one with `Count(Modalities.X)`.
- Why it matters: adding a modality means a new field, a new line in `UpdateSelectedSite` and a new binding in the view; the per-unit `Count` local re-scans the unit array once per modality (14 passes). Easy to forget one (silently a stale count).
- Direction: expose one `IReadOnlyList<(string Modality, int Count)>` (or a dictionary keyed by modality) built from `units.GroupBy(u => Modalities.Normalize(u.Modality))` and bind the view to it; check first whether the view binds these names individually (not verified).
- Confidence: medium.

### A17-26 · CONSISTENCY · P3 · Document viewer and dose report export show raw exception messages instead of using `Attempt`
- Where: `ViewModels/DocumentViewerViewModel.cs:199-203,229-233`; `ViewModels/DosimetryViewModels.cs:263-267`
- Evidence: `Message = $"The {KindText.ToLowerInvariant()} could not be shown: {e.Message}";`, `notify($"Could not export the report: {e.Message}");`
- Why it matters: `ViewModelBase.Attempt` logs and maps through `UserMessages.For`; these paths log but show framework text (file paths, PDFium/Open XML internals) to the user. `DrawingImportViewModel` shows that the same problem is solved with fixed sentences elsewhere in this slice.
- Direction: use `Attempt`/`AttemptAsync` (DocumentViewer is a `ViewModelBase`) and keep a fixed sentence or `UserMessages.For(e, fallback)`.
- Confidence: medium (did not read `UserMessages.For`).

### A17-27 · CONSISTENCY · P3 · Dose report editor repeats `DoseReports.Problem`'s rules to find which field to flag
- Where: `ViewModels/DosimetryViewModels.cs:449-464`; rules in `Models/Dosimetry/DoseReports.cs:80-89`
- Evidence: `if (string.IsNullOrWhiteSpace(report.PatientMrn) || report.PatientMrn.Trim().Length > 32) PatientMrnError = problem; ... if (report.ExamDate > DateTime.Today.AddDays(1)) ExamDateError = problem; else if (report.PatientDob is { } born && born > report.ExamDate)`
- Why it matters: the limits (32 characters, tomorrow) are duplicated in a view model; if `Problem` changes (a new rule or limit) the footer message and the highlighted field disagree, or the wrong field is flagged.
- Direction: have `DoseReports` return `(string Field, string Message)?` (or a `DoseReportProblem` record with the field key) and map it to the `*Error` properties.
- Confidence: high.

### A17-28 · BUG · P3 · Destructive Admin commands rely on the page being hidden; the services behind restore, demo data and backup only require "can edit"
- Where: `ViewModels/AdminViewModel.Backups.cs:130-211` (`RestoreSelectedBackup`, `RestoreFromFile`, `RestoreNow`), `ViewModels/AdminViewModel.DemoData.cs:33-94`, `ViewModels/AdminViewModel.cs:283-296`; services `Services/BackupService.cs:439`, `Services/DemoDataService.cs:111,209`, `Services/AssetBackupService.cs:39`
- Evidence: only `Refresh()` checks `IsAuthorised`; the commands do not. `BackupService.Restore` starts with `ClientAccess.EnsureCanEdit();` (physicists pass), whereas `PracticeBrandManager.Save/SetLogo/RemoveLogo` and `UserManager.DeleteUser` call `ClientAccess.EnsureAdministrator(...)`.
- Why it matters: replacing the whole database (and signing everyone out) or permanently deleting demo records is an administrator action, but the only guards are `HomeViewModel.CanOpenAdmin` when opening the page and `IsVisible="{Binding IsAuthorised}"` in the view. A physicist account reaching the view model another way (a future entry point, a test harness, a stale page after an account switch) could run them.
- Direction: add `if (!IsAuthorised) return;` to the destructive commands and `ClientAccess.EnsureAdministrator` to `BackupService.Restore` and `DemoDataService.Add/Remove`, as `PracticeBrandManager` does.
- Confidence: medium (I did not find another entry point to the page: `GoToAdmin` checks `CanOpenAdmin`; `AssetBackupService.systemTask` semantics not read; may be deliberate that physicists can back up).

#### Files with no findings
- `ViewModels/BulkObservableCollection.cs`
- `ViewModels/CalendarDayCell.cs`
- `ViewModels/CtProtocolsViewModel.cs`
- `ViewModels/DashboardViewModel.Calendar.cs`
- `ViewModels/DicomViewerViewModel.Host.cs`
- `ViewModels/DicomViewerViewModel.Panels.cs`
- `ViewModels/DicomViewerViewModel.Presets.cs`
- `ViewModels/DrawingImportViewModel.cs`
- `ViewModels/EquipmentManagerViewModel.UnitSelection.cs` (only context for -21)
- `ViewModels/ExistingFileChoice.cs`
- `ViewModels/ExistingFilesViewModel.cs`

#### Not covered
None. All 35 files in the slice were read in full. Not verified: nothing was compiled or run; callers outside the slice were only grepped.

## A18: `ViewModels`

### A18-01 · BUG · P2 · A page change deferred by the leave guard loses the Dashboard / Boards wiring (and the simulation study never opens)
- Where: `ViewModels/HomeViewModel.cs:83-90` (`Open`), `:130-152` (`GoToDashboard`, `GoToBoards`), `:39-49` (`OpenSimulationStudy`)
- Evidence: `Open` passes `() => Open(page, title)` as the retry; `GoToDashboard` then does `Open(...); if (CurrentView is DashboardViewModel dashboard) dashboard.OpenBoards = GoToBoards;` and `GoToBoards` sets `boards.OpenUnit` the same way.
- Why it matters: `ShieldingViewModel` is an `IPageLeaveGuard` (ViewModels/ShieldingViewModel.SitePicker.cs:20). With a design open and unsaved, the user clicks Dashboard or Boards; `Open` returns early (CurrentView is still Shielding, so the `is DashboardViewModel` check is false). When the user then chooses Save/Discard, the retry runs only `Open(page,title)`, which creates a fresh transient page (App.axaml.cs registers Dashboard/Boards as transient) with `OpenBoards` / `OpenUnit` still null, so "Open Boards" on the Dashboard and "open unit" on the pipeline do nothing. Same for `OpenSimulationStudy`: `GoToSimulation()` is deferred, `CurrentView is SimulationViewModel` is false, so the job-toast/flyout click never opens the study after the user confirms.
- Direction: make the retry re-run the whole `GoToX` command (or move the wiring into `Open` through a per-page "on opened" callback), so the post-navigation setup always runs.
- Confidence: high for Dashboard/Boards (traced; I did not verify how the Dashboard view reacts to a null `OpenBoards`); medium for the simulation case.
- **Verification:** CONFIRMED, severity P2. `HomeViewModel.cs:83-90` `Open` returns early when `MayLeaveCurrentPage` (:71-80) is false and passes only `() => Open(page, title)` as the retry. `ShieldingViewModel.SitePicker.cs:26-31` `TryLeave` returns false with unsaved design changes and hands the retry to `ShieldingDesignEditorViewModel.Page.cs:128-160` `RequestClose`, which runs it later from the Save/Discard dialog buttons (asynchronous, after `GoToDashboard` has already returned). `GoToDashboard` (:130-135) and `GoToBoards` (:142-152) set `OpenBoards`/`OpenUnit` only if `CurrentView` is already the new page right after `Open` returns, which it is not; Dashboard and Boards are transient (App.axaml.cs:34,48), so the retried `Open` creates new instances with null delegates. `DashboardViewModel.Boards.cs:54` `OpenBoards?.Invoke()` and `BoardsViewModel.cs:406` `OpenUnit?.Invoke(...)` then silently do nothing. `OpenSimulationStudy` (:39-49) likewise lands on the Simulation page without calling `page.Open(study.Id)`. **Correction:** none on the cause. For simulation, the Simulation page does open; only the requested study is not shown. Search hits (`HomeViewModel.cs:301`) retry the whole `OpenSearchHit`, so they are not affected.

### A18-02 · BUG · P3 · Search results can be listed twice when the index is built by the keystroke itself
- Where: `ViewModels/HomeViewModel.cs:244-254`, `:270-285`
- Evidence: `OnSearchTextChanged` calls `RefreshSearchIndex()` (when `_searchIndex is null`) and then `if (_searchIndex is not null) foreach (var hit in GlobalSearch.Find(...)) SearchResults.Add(hit);`; the apply lambda of `RefreshSearchIndex` itself calls `OnSearchTextChanged(SearchText)`.
- Why it matters: `Loader.RunInline` is true, so `Loading.Run` completes synchronously: the nested call already fills `SearchResults`, then the outer call adds the same hits again (up to 24 rows, duplicates). Only reachable when text is typed before the box got focus / after `ResetSearch` (the focus handler normally loads the index first, Views/HomeView.axaml.cs:56), so impact is small.
- Direction: after `RefreshSearchIndex()` in `OnSearchTextChanged`, return (the apply callback re-runs the search), or clear `SearchResults` again before the loop.
- Confidence: medium (traced the inline path; not run).

### A18-03 · BUG · P3 · Typing in the Follow-ups filter discards unsaved edits of the selected follow-up
- Where: `ViewModels/FollowUpViewModels.cs:98`, `:171-183`, `:128-136`
- Evidence: `OnFilterTextChanged` -> `ApplyFilter()` -> `Selected = null; ... GroupedRows.Select(...)`; `OnSelectedChanged` re-seeds `Severity`, `Responsible`, `NotifiedDate`, `Resolution` from the stored issue.
- Why it matters: a user who has typed a resolution (or changed severity) and then adjusts the filter box, or whose list refreshes, silently loses the typed text because the same row is deselected and reselected.
- Direction: in `ApplyFilter`, skip the deselect/reselect when the selected row is still among the filtered rows (re-select without touching the edit fields), or only re-seed the fields when the selected issue id changes.
- Confidence: medium (traced; did not run the grid selection events).

### A18-04 · PERF · P3 · Follow-ups load runs one `ImageSeriesManager.ForUnit` query per distinct unit
- Where: `ViewModels/FollowUpViewModels.Images.cs:28-35` (called from `FollowUpViewModels.cs:147`)
- Evidence: `foreach (var unitId in unitIds.Distinct()) foreach (var s in ImageSeriesManager.ForUnit(unitId)) if (s.TestIssueId is { } issueId) ...`
- Why it matters: N+1 on every Refresh (also after each Save / Resolve) just to count artifacts per issue; it also loads full series rows. With many open follow-ups across units this runs on the UI thread (inline loader).
- Direction: one `SELECT TestIssueId, COUNT(*) FROM ImageSeries WHERE TestIssueId IS NOT NULL GROUP BY TestIssueId` in `ImageSeriesManager` (not read here; table/column names are from `s.TestIssueId` use).
- Confidence: medium (did not read `ImageSeriesManager.ForUnit`).

### A18-05 · CONSISTENCY · P3 · `AuditLogViewModel` reads the audit trail synchronously in its constructor
- Where: `ViewModels/FollowUpViewModels.cs:245`
- Evidence: `Message = Attempt(() => _all = AuditTrail.Recent(2000), "Could not read the audit trail.");`
- Why it matters: house convention is `Loading.Run(what, read, apply)` for loads (gives IsLoading, Retry banner and superseding); this one bypasses it, so a failure shows a one-off message with no Retry.
- Direction: load with `Loading.Run("the audit trail", ...)` and call `ApplyFilter` in apply.
- Confidence: high.

### A18-06 · BUG · P3 · `InputPageViewModel.Edit` can throw for a page-level text cell
- Where: `ViewModels/InputPageViewModel.cs:90-97`
- Evidence: `k.Table == target.Table && Definition.Tables.First(t => t.Id == k.Table).Columns...`
- Why it matters: for a page-level cell (`target.Table == null`) with `Kind = "text"` and any other page-level value present, `k.Table == target.Table` is true and `First(t => t.Id == null)` throws `InvalidOperationException`. `PageCell.Kind` is a free string (Models/Testing/Suites/SuitePages.cs:59-68) documented as reading/calculated only, so this needs a suite definition that declares a text page cell (not verified whether suite validation rejects it).
- Direction: guard with `target.Table is not null`, or use `FirstOrDefault` and skip.
- Confidence: low.

### A18-07 · PERF · P3 · `ApplyPaste` stores row defaults for every known key; `Mark` builds a Regex each call
- Where: `ViewModels/InputPageViewModel.cs:213`, `:250`
- Evidence: `foreach (var key in _values.Keys.ToArray()) if (KnownKey(key)) StoreRowDefaults(key);` (while `ApplyImport` at :193 loops only the accepted keys); `Regex.Match(error.Message, @"[Rr]ow (\d+)")` per error.
- Why it matters: re-parses every stored key (and re-runs `Tables.First`) per paste; two paths for the same job behave differently (paste can also add defaults to rows the paste did not touch). Regex static-cache covers the pattern, so the Regex cost is minor; `int.Parse` of a huge row digit string would throw `OverflowException`.
- Direction: loop only over the keys written by the paste (as `ApplyImport` does) and share one helper for "apply entries + defaults".
- Confidence: medium.

### A18-08 · PERF · P2 · Every cell edit refreshes every cell of the page (about seven change notifications per cell)
- Where: `ViewModels/InputPageViewModel.cs:102,119-129`, `ViewModels/PageTableViewModel.cs:116-129`, `ViewModels/PageCellViewModel.cs:60-65`
- Evidence: `Edit` ends with `Refresh(); Changed?.Invoke();`; `InputPageViewModel.Refresh` calls `table.Refresh(count)` for all tables, which ends `foreach (var row in Rows) foreach (var cell in row.Cells) cell.Refresh();`; `PageCellViewModel.Refresh` raises Text, NotInList, ChoiceNotice, SelectedChoice, IsReadOnly, CanEdit.
- Why it matters: one committed value in a 50-row open table with ~8 columns raises roughly 2,400 PropertyChanged events plus the `_read()` lookups behind them (`NotInList` calls `_read()` twice), on every keystroke commit / Tab. `Changed` then makes the session recompute and call `Show`, which sets Error/CalculatedText per cell again. It runs on the UI thread and slows data entry on big pages.
- Direction: refresh only the edited cell (and the row's default-filled cells) in `Edit`; keep the whole-page `Refresh` for `SetContent`, `Replace`, undo and paste. Raise IsReadOnly/CanEdit only from `OnIsReadOnlyChanged`.
- Confidence: medium (traced; not profiled; did not read `TestSessionEditorViewModel` to see what `Changed` does).

### A18-09 · CONSISTENCY · P3 · Lists in this slice use plain `ObservableCollection` with item-by-item Add/Remove instead of `BulkObservableCollection.ReplaceAll`
- Where: `ViewModels/PageTableViewModel.cs:37,118-126` (`Rows`), `ViewModels/MeterImportPreviewViewModel.cs:66-67,84-91,100-104` (`Mappings`, `Changes`, `SortByColumn`), `ViewModels/HomeViewModel.cs:232,272-279` (`SearchResults`)
- Evidence: `Changes.Clear(); ... Changes.Add(row)` per planned change; `SortByColumn`: `Changes.Clear(); foreach (var row in sorted) Changes.Add(row);`
- Why it matters: a meter file with hundreds of changes raises one collection-changed event per row on every mapping change or tick-sort, and the UI relayouts each time. The house convention (`ReplaceAll`) avoids this.
- Direction: switch these to `BulkObservableCollection<T>` and `ReplaceAll`.
- Confidence: high.

### A18-10 · BUG · P3 · A busy/locked database at sign-in is reported as "Incorrect username or password"
- Where: `ViewModels/MainViewModel.cs:319-320,333`
- Evidence: `if (result == SignInResult.Succeeded && !UserAuthentication.CompleteSignIn(account!)) result = SignInResult.Failed;` then `default: LoginFailed("Incorrect username or password", 2);`
- Why it matters: `CompleteSignIn` returns false only when `RecordSignIn` threw a `SqliteException` (Models/UserAuthentication.cs:72-84). A user with correct credentials is told their password is wrong and may reset or retype it instead of retrying.
- Direction: show a distinct "Could not sign in right now. Try again." toast for that case.
- Confidence: high.

### A18-11 · BUG · P3 · The "stop simulation then sign out / exit" task is fire-and-forget, so a failure is silent
- Where: `ViewModels/MainViewModel.cs:191`, `:207-223`
- Evidence: `.WithPrimaryButton(SimulationJobs.CancelYes, () => _ = StopSimulationThen(proceed), ...)`; `StopSimulationThen` has `try { await Loader.Heavy(SimulationJobs.CancelAllAndWait); } finally {...}` and no catch.
- Why it matters: if `CancelAllAndWait` throws, the exception is on a discarded task (unobserved), `proceed` never runs and the user sees the "Stopping the simulation" toast followed by nothing: neither signed out nor told why.
- Direction: catch, log (`LogService.Error`) and show a toast, or use `TryAsync`/`AttemptAsync` per convention.
- Confidence: low (did not read `SimulationJobs.CancelAllAndWait` to see if it can throw).

### A18-12 · CONSISTENCY · P3 · Two Exit dialogs and a synchronous password change on the UI thread
- Where: `ViewModels/MainViewModel.cs:171-186` vs `:235-241`; `ViewModels/LoginViewModel.cs:76-116`
- Evidence: `Exit` (guards + simulation question + "Exit Olympus?") and `ExitApplicationDialog` ("Exiting Application" / "Are you sure...") both end in `ExitApplication`; `TryCompletePasswordChange` calls `UserAuthentication.CompletePasswordChange` synchronously while sign-in runs the same 600,000-round hash through `Loader.Heavy`.
- Why it matters: the only caller of `ExitApplicationDialog` is the login screen (Views/LoginView.axaml:16,79), where no page or simulation can exist, so it could use the same `Exit` command and wording. The password-change step freezes the window for the length of two hash checks (the comment calls this deliberate), unlike the sign-in step.
- Direction: bind the login screen to `Exit`; run the change through `Loader.Heavy` like `Login` does.
- Confidence: medium.

### A18-13 · DEAD · P3 · `MeterImportPreviewViewModel.Replan` passes a delimiter that is ignored
- Where: `ViewModels/MeterImportPreviewViewModel.cs:80`
- Evidence: `new TableImportMapping(Mappings.Select(...).ToList(), ',')`
- Why it matters: `MeterImport.ParseTable` re-detects the delimiter (`DetectDelimiter(lines[headerIndex])`, Services/MeterImport.Table.cs:22) and only reads `importMapping.Columns`, so the hard-coded `','` is misleading for tab- or semicolon-separated meter files.
- Direction: pass the parsed delimiter (`parsed.Mapping.Delimiter`) or drop the parameter from the record if nothing reads it.
- Confidence: medium (checked `ParseTable`; not every other reader of `TableImportMapping.Delimiter`).

### A18-14 · PERF · P2 · Recording one QC value re-reads the whole site, then re-reads the selected unit's checklist and all its image series
- Where: `ViewModels/QualityControlViewModels.cs:198-232` (`LoadUnits`/`ReadUnits`), `:254-286` (`LoadChecks`), `:288-314` (`LoadHistory`), `:345` (`RecordCheck` -> `LoadUnits`)
- Evidence: `ReadUnits` calls `EquipmentManager.GetUnits()` (all units, filtered by `SiteID` in memory) and, per unit, `QualityControl.DueFor(...)` and `QualityControl.OutOfLimit(...)`; `LoadChecks` then runs `QualityControl.DueFor(unitId, DateTime.Today)` again for the selected unit; `LoadHistory` runs `ImageSeriesManager.ForUnit(u).Where(s => s.QcRecordId is not null)`.
- Why it matters: every Record click (the page's main action, done daily per check) costs 2 queries per unit plus `DueFor`'s own per-check queries for every unit of the site, all on the UI thread (inline loader). The selected unit's `DueFor` result is already in `_unitItems` (Grid.cs:21,154), so the checklist query is repeated for nothing. `LoadHistory` fetches every series of the unit to keep the ones linked to QC records.
- Direction: build `Checks` from `_unitItems[unitId]` when the cached read is for today; after Record reload only the affected unit (refresh its `QcUnitData`); add an `ImageSeriesManager.ForQcCheck(checkId)` query; use `EquipmentManager` site filter if one exists.
- Confidence: medium (did not read `QualityControl.DueFor` internals beyond its per-check queries, or whether `ForQcCheck`-like queries exist).

### A18-15 · BUG · P3 · The QC check editor mutates the live `QcCheck` before validating and saving
- Where: `ViewModels/QualityControlViewModels.cs:456-476` (opened with `row.Check` at `:375`)
- Evidence: `_check.Name = ...; _check.Frequency = Frequency; _check.LowLimit = low; _check.HighLimit = high; _check.Units = Units;` then `QualityControl.Problem(_check)` / `Attempt(... UpdateCheck(_check))`.
- Why it matters: `EditCheck` passes `SelectedCheck.Check`, the object the checklist row displays. If validation or the database write fails and the user cancels, the row keeps the unsaved name, limits and units until the next reload: `RecordHint`, `ValuePlaceholder`, `HasLimits` (used by `RecordCheck` to decide whether a blank value is allowed, :331) then describe values that are not in the database. Example: clear both limits, leave the name empty (Problem fails), Cancel: the row now accepts "performed" without a value.
- Direction: edit a copy (`new QcCheck { ... }`) and copy it back, or reload the checklist on dialog cancel.
- Confidence: medium (`QualityControl.Record` re-reads the check from the database, so the stored status is still judged on the saved limits).

### A18-16 · BUG · P3 · "Add standard checks" is not atomic and does not reload after a partial failure
- Where: `ViewModels/QualityControlViewModels.cs:350-363`
- Evidence: `Try("QC", () => { foreach (var check in QualityControl.StandardChecks(unit.Modality)) { ...; QualityControl.AddCheck(check); } }, ...); if (added) LoadUnits();`
- Why it matters: `AddCheck` opens its own connection and transaction per check (Models/Qc/QualityControl.cs:155-169). If one insert fails after others succeeded (locked database), `Try` reports failure and nothing is reloaded; the page still shows an empty checklist (`CanAddStandard` stays true), so a second click inserts the first checks again as duplicates.
- Direction: add `QualityControl.AddChecks(IEnumerable<QcCheck>)` in one transaction (the manager owns the SQL), and reload units on failure too.
- Confidence: medium (not run; rare trigger).

### A18-17 · CONSISTENCY · P3 · The same check state is modelled twice (`QcCheckRow` and `QcGridRow`)
- Where: `ViewModels/QualityControlViewModels.cs:47-104` vs `ViewModels/QcGridRows.cs:25-75`; out-of-limit computed in `QualityControlViewModels.Grid.cs:201` and `:209-210`
- Evidence: both classes define `StateText` (via `QcDayGrid.StateText`), `IsDoneInLimit`, `IsDoneOutOfLimit`, `IsMissed`, `IsDue`, `IsOutOfLimit` from a `QcDueItem`; the out-of-limit rule is written in `BuildGridUnit` and again in `IsOutOfLimitNow`.
- Why it matters: any new status (or a change to what "out of limit" means) has to be made in four places or the grid and the detail pane disagree.
- Direction: one small `QcCheckStanding` (item + outOfLimit -> StateText and flags) used by both rows, and one `IsOutOfLimit(item)` helper.
- Confidence: medium.

### A18-18 · CONSISTENCY · P2 · The component editor and the reference-model editor are copies of each other
- Where: `ViewModels/ReferenceComponentEditorViewModel.cs:29-58,96-125` vs `ViewModels/ReferenceDataEditorViewModels.cs:75-109,193-236`
- Evidence: both build `Sections`/`MoreSections` with the same local `LinksFor` cache and `Build(Func<ReferenceField,bool> keep)` (`fields.Where(keep).GroupBy(f => f.Section).Select(g => new ReferenceFieldSection(...))`), both define an identical `SafeLinks` (catch `SqliteException`, `LogService.Warn`), the same Make/Model/Notes/ValidationMessage/MakeError/ModelError members, the same "Enter the make and model." check and the same field-validation loop.
- Why it matters: a change to field sections, link caching, validation wording or per-field errors has to be made twice, and the component editor already reaches into `ReferenceModelEditorViewModel.DefaultLinkSource` (a static of the other editor) for its links.
- Direction: extract a `ReferenceFieldForm` (fields + link source -> `Sections`, `MoreSections`, `Validate()`, `Apply(setter)`) used by both editors, and move `DefaultLinkSource` to `ReferenceComponentLinks` or a neutral `ReferenceLinkSource`.
- Confidence: high.

### A18-19 · BUG · P2 · Number lists split on "," and numbers are stored as typed, so decimal-comma input is corrupted
- Where: `ViewModels/ReferenceFieldEditors.cs:59,122,158` (uses `ReferenceModelSchema.SplitList`, Models/ReferenceData.cs:206-211)
- Evidence: `AddItem` does `foreach (var item in ReferenceModelSchema.SplitList(NewItem, Field.NumericItems))`; `SplitList(value, numeric: true)` uses separators `{ ';', '\n', '\r', ',' }`; `EffectiveValue` returns the trimmed typed text for Number fields.
- Why it matters: in a comma-decimal culture (de-DE, fr-FR) typing "0,625" into a numeric list field is split into the items "0" and "625" and stored. Plain number fields store the text as typed ("1,5"), which `TryParseNumber` (current culture, then invariant, `NumberStyles.Float`) reads correctly only on a machine with the same decimal separator; with multi-user sync a record entered in one locale is unreadable in another. Only affects non-English locales (not verified which locales are used).
- Direction: normalise number fields and number-list items to invariant text when building `EffectiveValue` (parse with current culture, format "R" invariant), and split number lists on ";" and newlines only (or on "," only when the current decimal separator is not ",").
- Confidence: medium (traced the editor and `SplitList`; did not trace all readers of these values).
- **Verification:** CONFIRMED, severity P2. `Models/ReferenceData.cs:205-211` `SplitList(value, numeric: true)` splits on `;`, CR, LF and `,` (deliberate per its own summary), and `ReferenceFieldEditors.cs:122` `AddItem` uses it, so "7,5" in a number-list field becomes two chips "7" and "5"; both pass `Validate` (`ReferenceData.cs:194-196`), so nothing warns. The app sets no fixed culture (grep for `DefaultThreadCurrentCulture`/`CurrentCulture =` outside Tests: none), and the project plans explicitly name a comma-decimal culture as supported (`docs/superpowers/plans/2026-11-09-test-suites-remaining-stages.md:33`). Real number-list fields hold decimals: `pulseRates` (hint "7.5; 3.75"), `magFactors` ("1.5; 1.8"), `crystalThickness` ("9.5; 15.9"), `focalSpots` (`Models/ReferenceModelFields.cs:83,104,195,230`). These feed test suites through `UnitAttributeReader.ValueOf` -> `NumbersOf` (`Models/Testing/Suites/UnitAttributeReader.cs:304`, `ReferenceData.cs:221-222`) and `ForEachExpander` (per-value test expansion). **Correction:** understated for plain Number fields. They are validated with current-culture-then-invariant `TryParseNumber` (`ReferenceData.cs:189,224-226`), so "1,5" is accepted on a de-DE machine, but the test-suite reader parses Number fields with `ReadingKeys.ParseNumber`, which is invariant only (`Models/Testing/Suites/ReadingKeys.cs:74-75`, called at `UnitAttributeReader.cs:302`): the value reads as missing even on the same machine, not only after sync to another locale. The fix direction (normalise to invariant on save, don't split numbers on ",") is right; also align the readers.

### A18-20 · BUG · P3 · `ResourceEditorViewModel.Save` copies the file into the library before the database write
- Where: `ViewModels/ReferenceDataEditorViewModels.cs:399-407`
- Evidence: inside `Attempt`: `item.FilePath = ... ReferenceDataManager.CopyIntoLibrary(NewFile, Modality) ...; if (item.Id is null) ReferenceDataManager.AddResource(item); else ... UpdateResource(item);`
- Why it matters: if `AddResource` / `UpdateResource` throws (locked database, access check), the copy stays in the Resources folder, and each retry copies again; when editing, the previously stored copy also stays (not checked whether `UpdateResource` removes it).
- Direction: write the row first and copy second (or delete the copy in a catch); let `ReferenceDataManager` own the copy+insert as one operation.
- Confidence: low (did not read `CopyIntoLibrary` or `UpdateResource`).

### A18-21 · SPAGHETTI · P2 · `ModalityResourcesViewModel` repeats a three-way `IsModelsView ? ... : IsComponentsView ? ... : ...` switch in about a dozen members
- Where: `ViewModels/ResourceViewModels.cs:125-142` (`Summary`, `ListTitle`, `CreateTip`, `EditTip`, `DeleteTip`, `FilterPlaceholder`, `CreateText`), `:161`, `:185-189`, `:288`, `:294`, `:308-316`, `:409-456` (`Create`, `Edit`, `Delete`); `ResourceViewModels.Components.cs:19-37`; `:116-118` (15 names in one `NotifyPropertyChangedFor`)
- Evidence: e.g. `public string CreateTip => (IsModelsView ? "Create a reference model" : IsComponentsView ? "Create a catalogue entry" : "Add a resource") + " (Ctrl+N)";`
- Why it matters: the tab is really three list pages (models, component catalogue, resources) sharing one class. Adding a kind or changing wording means touching every ternary; `BuildSections` and `BuildComponentSections` are also near-copies (header section, schema sections, "Other" section), and `ApplyFilters` refilters all three grids and `NoMatches` rescans the whole current list on every keystroke or count change even though only one list is visible.
- Direction: a small per-view descriptor (`ResourceListMode`: labels, tips, count, filter predicate, create / edit / delete delegates) selected by `SelectedView`, and one `BuildDetailSections(header, fields, values, ...)` helper.
- Confidence: high for the duplication; the perf cost is minor (lists are small).

### A18-22 · BUG · P2 · `SaveSeriesViewModel.Save` filters exceptions by type instead of using `AttemptAsync`
- Where: `ViewModels/SaveSeriesViewModel.cs:431-444`
- Evidence: `catch (Exception e) when (e is InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException or DicomException or Microsoft.Data.Sqlite.SqliteException)`; any other exception leaves the `try` (the `finally` resets `IsSaving`) and propagates out of the async `[RelayCommand]`.
- Why it matters: the house convention for writing commands is `Attempt`/`AttemptAsync`. Exceptions outside this list that the DICOM / zip / image code can raise (for example `InvalidDataException`, `NotSupportedException`, `KeyNotFoundException`, `FormatException`) are unhandled in an async command; the dialog stays open with no message and the app may report an unhandled exception. `e.Message` of the listed types is also shown verbatim to the user rather than through `UserMessages.For`.
- Direction: wrap the per-series save in `AttemptAsync` (or catch `Exception` apart from `OperationCanceledException`, log, and show `UserMessages.For(e, ...)`).
- Confidence: low-medium (did not read `SeriesSaver.SaveAsync` to list what it can throw, nor how `ViewModelBase`/`AsyncRelayCommand` surface unhandled exceptions).
- **Verification:** PLAUSIBLE, severity P3. `ViewModels/SaveSeriesViewModel.cs:432-439` does catch only `InvalidOperationException, ArgumentException, IOException, UnauthorizedAccessException, DicomException, SqliteException`; anything else leaves through the outer `finally` (:445-450, resets `IsSaving`, keeps `Result`) and out of the `[RelayCommand] async Task Save`. What `SeriesSaver.SaveAsync` (`Services/Imaging/SeriesSaver.cs:50-109`) can throw beyond that list depends on fo-dicom (`DicomFile.Open`, `DicomBlackout.Apply`, `DicomAnonymiser.Anonymise`, `DicomFile.Save` at :148-154) and on `ImageSeriesManager.Register`; I cannot settle from the source which other types they raise for corrupt or unusual files. Its own explicit throws (:52-61) are all in the list. **Correction:** "the dialog stays open with no message and the app may report an unhandled exception" overstates it: the crash handler shows a message and keeps the app running. Showing `e.Message` verbatim is mostly intended (the saver's messages are user text, e.g. :58,61); only raw `SqliteException`/IO text is unfriendly. Minor robustness/consistency issue, P3.

### A18-23 · DEAD · P3 · `Saved` flags that production code never reads
- Where: `ViewModels/ImageSeriesDetailsViewModel.cs:44,64`; `ViewModels/SetPasswordViewModel.cs:46,75`
- Evidence: `public bool Saved { get; private set; }` set to true before closing the dialog. `grep -rn "\.Saved\b"` over `--include=*.cs --include=*.axaml` outside `Tests/` finds no read of either property (callers use the dialog's success callback; `AccountsAndSettingsTests.cs:521` and the image-series test are the only readers).
- Why it matters: state kept only for tests invites divergence from the real success signal (the `CloseDialogOptions.Success` callback).
- Direction: assert on the dialog result in the tests and delete the properties.
- Confidence: medium (grep over the whole repo; `UnitImagesViewModel`/`AdminViewModel` not read in full).

### A18-24 · PERF · P3 · The save dialog reads the DICOM file and the database synchronously on the UI thread on every tick and unit change
- Where: `ViewModels/SaveSeriesViewModel.cs:269-301` (`OnSelectedUnitChanged`), `:345-366` (`UpdatePreview`)
- Evidence: `DicomFile.Open(header.FilePath, FileReadOption.SkipLargeTags)` runs from `OnRowChanged` on each Include toggle and from the constructor; `OnSelectedUnitChanged` runs `ImageSeriesManager.ForUnit`, `TestManager.GetSessions` and `TestIssues.Get` per selection change.
- Why it matters: ticking a series on a slow disk or network share, or a unit with many series, blocks the dialog briefly each time; `UpdatePreview` re-reads the same first file when only another series' tick changed.
- Direction: cache the preview per row (compute once, reuse by `Include` / kind) and read the unit's options through `Loading.Run`.
- Confidence: medium (not measured).

### A18-25 · BUG · P3 · A locked context whose unit no longer exists leaves the dialog with nothing selectable
- Where: `ViewModels/SaveSeriesViewModel.cs:114-129,152-154`
- Evidence: `unit = _allUnits.FirstOrDefault(u => u.id == context.UnitId); IsContextLocked = true;` and `CanChooseUnit => !IsContextLocked`.
- Why it matters: if the unit was deleted (another user, sync) while the page was open, `SelectedUnit` stays null, the unit drop-down is disabled, and every Save returns "Choose a unit." with no way out except Cancel (temp ZIP folders are then removed by the picker's cancel callback).
- Direction: when the context unit is not found, unlock the unit choice or refuse to open the dialog with a clear message.
- Confidence: medium (traced; edge case).

### A18-26 · CONSISTENCY · P3 · "Valid new password + matching confirmation" is written three times with different wording
- Where: `ViewModels/LoginViewModel.cs:81-91`, `ViewModels/SetPasswordViewModel.cs:59-69`, `ViewModels/SettingsViewModel.cs:289-299`
- Evidence: each does `if (UserManager.PasswordProblem(x) is { } problem) { ...; return; } if (x != Confirm) { message = "The new passwords don't match." / "The passwords don't match."; return; }`
- Why it matters: the rule and its messages drift (already two different mismatch texts), and the hashing that follows (`UserAuthentication.CompletePasswordChange`, `UserManager.SetPassword`, `UserManager.ChangePassword`) runs on the UI thread in all three, unlike the sign-in check (`Loader.Heavy`).
- Direction: one `UserManager.PasswordEntryProblem(newPassword, confirm)` returning the message (or field + message), and one awaited `Loader.Heavy` wrapper for the three writes.
- Confidence: medium (did not measure the hash time; `PasswordHasher` rounds taken from the comment in `MainViewModel.cs:300`).

### A18-27 · DEAD · P3 · `SettingsViewModel.ModeOptions` and `ColourOptions` are not bound anywhere
- Where: `ViewModels/SettingsViewModel.cs:48,50`
- Evidence: `grep -rnw "ModeOptions" --include=*.cs --include=*.axaml` outside `Tests/` finds only the declaration; `ColourOptions` (the view-model property; `ThemeService.ColourOptions` is separate and used at :80) has no `.axaml` / non-test use. Tests read them (`AccountsAndSettingsTests.cs:563-564`, `AdminTabsTests.cs:222`).
- Why it matters: leftovers of the old Mode/Colours drop-downs (the swatch cards and segment commands replaced them), kept alive by tests.
- Direction: delete both properties and point the tests at `ThemeService`.
- Confidence: medium.

### A18-28 · BUG · P2 · A failed write of the floorplan underlay is saved as "no underlay"
- Where: `ViewModels/ShieldingDesignEditorViewModel.FloorplanSync.cs:152-159` (called from `ShieldingDesignEditorViewModel.Exports.cs:188`, outside the `Attempt`)
- Evidence: `Floorplan.UnderlayPath = UnderlayImage is null ? null : ImageService.SavePng(UnderlayImage, GlobalConfig.assetPath_Shielding, ReuseName(...)); _underlayChanged = false;`
- Why it matters: `ImageService.SavePng` catches every exception and returns null (Services/ImageService.cs:120-124). If the PNG cannot be written (disk full, folder not writable, antivirus lock), `UnderlayPath` becomes null and `_underlayChanged` is cleared, so `FloorplanData` is saved without the traced architect's drawing, `Save` reports success and the editor closes: the underlay is lost without a message. Compare the floorplan image on the next lines, which does `?? _design.FloorplanImagePath`.
- Direction: treat a null result for a non-null `UnderlayImage` as a save failure (keep the old path, leave `_underlayChanged` true, return a message through `Attempt`), and run `SaveFloorplanFiles` inside the `Attempt`.
- Confidence: high (traced both files).
- **Verification:** CONFIRMED, severity P2. `ShieldingDesignEditorViewModel.FloorplanSync.cs:150-159` sets `Floorplan.UnderlayPath = UnderlayImage is null ? null : ImageService.SavePng(...)` with no `?? old` fallback and then clears `_underlayChanged`; `Services/ImageService.cs:107-124` returns null on any exception (logged only). The floorplan image on :162-165 keeps the old path with `?? _design.FloorplanImagePath`, the underlay does not. `:167` then stores `Floorplan.ToJson()` without the underlay path. The caller `ShieldingDesignEditorViewModel.Exports.cs:188` runs `SaveFloorplanFiles()` before and outside the `Attempt` (:190-196), so a successful DB write marks the design saved and closes the editor (:198-200) with no message. **Correction:** none of substance. Note the rendered `FloorplanImagePath` PNG may still show the drawing (it is rendered from the in-memory `UnderlayImage`), so the loss is of the editable underlay and of the reference, not necessarily of the printed preview - unless that write fails too, in which case the stale old preview is kept.

### A18-29 · CONSISTENCY · P2 · `Save` and `CurrentDesignSnapshot` are two copies of the design-field mapping
- Where: `ViewModels/ShieldingDesignEditorViewModel.Exports.cs:89-122` vs `:162-186`
- Evidence: both assign about 25 fields (`DesignType`, `CalculationMethod`, `Status`, `Designer`, `WorkloadDistribution`, `PatientsPerWeek`, `WorkloadPerPatient`, `BeamKvp`, `TubeOutput`, Head/Body procedures and DLP, `CtKvp`, `CtContrastRepeatPercent`, `NmHourlyCheck`, `OutsideDesigner/Company/ReportReference`, `Notes`, barriers) from the same editor fields, one onto a new `ShieldingDesign`, one onto `_design`.
- Why it matters: every new design field has to be added in both (and in `Validate`); forgetting `Save` loses the value silently, forgetting the snapshot makes the PDF report and the unsaved-changes comparison (`CurrentState`) wrong. The unsaved-changes check also depends on the snapshot, so a field missing there is never reported as changed.
- Direction: one `ApplyTo(ShieldingDesign target, validated numbers)` used by both (snapshot = apply onto a fresh instance).
- Confidence: high for the duplication; both lists matched today (compared by eye).

### A18-30 · SPAGHETTI · P3 · The "has unsaved changes" getter recalculates and rewrites the barrier rows
- Where: `ViewModels/ShieldingDesignEditorViewModel.Page.cs:118,206-212`, `Exports.cs:89-92`
- Evidence: `HasUnsavedChanges => ... _savedState != CurrentState();` `CurrentState()` -> `CurrentDesignSnapshot()` -> `if (!IsReadOnly) SyncBarriersFromFloorplan();` (which assigns every row and calls `Recalculate()`), then serialises the design and `Floorplan.ToJson()`.
- Why it matters: a read of a boolean property mutates barrier rows and runs the Archer / NCRP calculation for every barrier. It is read when the shell asks to leave (`ShieldingViewModel.TryLeave`, ViewModels/ShieldingViewModel.SitePicker.cs:28) and again in `RequestClose`, so each page change from the Shielding page does the work twice; `SyncBarriersFromFloorplan` runs here outside `_suppressSync`, unlike in `OnFloorplanChanged`, so row writes can feed back through `WriteBackToWall`.
- Direction: keep the barrier rows in sync only from the floorplan change event (already done) and let `CurrentDesignSnapshot` read the rows as they are; or keep a dirty flag set by change events.
- Confidence: medium (the feedback loop is inferred; values normally compare equal so no event fires).

### A18-31 · PERF · P2 · Every property change of the floorplan triggers a full barrier resync, recalculation and about 15 notifications
- Where: `ViewModels/ShieldingDesignEditorViewModel.FloorplanSync.cs:25-55,62-110`; source of events `Models/Floorplan.cs:323-367` (`FloorplanChangeTracker`)
- Evidence: `FloorplanChangeTracker.OnItemChanged` => `Changed?.Invoke()` for any `PropertyChanged` of any wall, zone, item or source; `OnFloorplanChanged` then runs `SyncLinkedSources`, `RebuildZoneChoices`, `SyncBarriersFromFloorplan` (per wall: `Barriers.FirstOrDefault`, `Floorplan.DistanceFor`, `AdjacentZoneFor`, then `Recalculate()` for all rows) and `RebuildWallSourceChoices`.
- Why it matters: moving or resizing a wall changes X1, Y1, X2, Y2 separately, and dragging a symbol changes X and Y on every pointer move, so one drag step runs the whole pipeline several times (O(walls^2) lookups plus geometry plus the shielding calculation for all barriers). On a floorplan with dozens of walls this makes dragging sluggish.
- Direction: coalesce events (set a dirty flag and sync once per UI tick / pointer-up), skip the sync for changes of items that do not feed barriers (symbols, text, underlay settings), and index rows by `WallId` in a dictionary.
- Confidence: medium (not measured; did not read how the canvas raises moves, e.g. whether it batches coordinate updates).

### A18-32 · BUG · P3 · An invalid source body transmission is silently replaced by the nuclide default
- Where: `ViewModels/ShieldingDesignEditorViewModel.CalculationMethod.cs:52-61`
- Evidence: `s.BodyTransmission = ParseNumber(value) is { } v and > 0 and <= 1 ? v : null; OnPropertyChanged();`
- Why it matters: a typo or a percentage (for example "64" instead of "0.64") is stored as null with no message and the text box then shows blank; the TG-108 calculation uses the default transmission instead of what the physicist meant.
- Direction: keep the text and show a field error for values outside (0, 1], or clamp with a message.
- Confidence: medium (the view's validation, if any, was not read).

#### Files with no findings
- `ViewModels/GridColumns.cs`
- `ViewModels/GroupedRows.cs`
- `ViewModels/IPageLeaveGuard.cs`
- `ViewModels/ImageSeriesPicker.cs`
- `ViewModels/LoadState.cs`
- `ViewModels/Loader.cs`
- `ViewModels/PageNavigation.cs`
- `ViewModels/PageRowViewModel.cs`
- `ViewModels/PerformanceAveragesViewModel.cs`
- `ViewModels/QualityControlViewModels.Images.cs`
- `ViewModels/ReferenceComponentLinks.cs`
- `ViewModels/ReleaseNotesViewModel.cs`
- `ViewModels/SelectedUnitDetails.cs`
- `ViewModels/SeriesPickerRow.cs`
- `ViewModels/SettingsViewModel.Compute.cs`
- `ViewModels/SettingsViewModel.Simulation.cs`
- `ViewModels/SettingsViewModel.SimulationStorage.cs`
- `ViewModels/ShieldingDesignEditorChoices.cs`

#### Not covered
None. All 43 files in the slice were read.

## A19: `ViewModels`

All 26 files of the slice were read in full. Greps over the whole repo were used for caller checks (stated per finding). Nothing was built or run.

### A19-01 · BUG · P2 · Task editor: pressing Save again after a failed card move re-inserts the attachments
- Where: `ViewModels/TaskEditorViewModel.cs:500-513` (callers' repository: `Models/CalendarTaskRepository.cs:361-376`)
- Evidence: `var addedAttachments = Attachments.Where(a => a.Id == 0).ToList(); ... SaveTask(_task, addedAttachments, ...)` then, for an existing task with a changed column, `MoveTask(...)` whose failure/refusal sets `ErrorMessage` ("The task was saved, but its card could not be moved.") and returns without closing the dialog.
- Why it matters: `SaveTask` inserts each new attachment but never writes the generated id back to the `TaskAttachment` (the INSERT loop at CalendarTaskRepository.cs:361-376 does not assign `attachment.Id`). The dialog stays open after the message, so the user fixes the column and presses Save again: `Attachments.Where(a => a.Id == 0)` still contains the same attachments, so every image is inserted a second time (and a second "Attachment added" audit row is written). `_removedAttachmentIds` is also replayed (harmless).
- Direction: after a successful `SaveTask`, either set `attachment.Id` from the insert (repository returns ids) or clear `addedAttachments`/mark them saved in the VM before attempting `MoveTask`; better, do the column move inside the same transaction as the save so there is no half-saved state.
- Confidence: medium. Traced the VM and the repository insert loop; did not check `MoveTask` for the cases in which it fails after the pre-check `PlanMove` passed (so how often the second Save happens is unverified).
- **Verification:** CONFIRMED, severity P3. `ViewModels/TaskEditorViewModel.cs:500-503` passes `Attachments.Where(a => a.Id == 0)` to `CalendarTaskRepository.SaveTask`; the insert loop `Models/CalendarTaskRepository.cs:361-376` never assigns `attachment.Id` (no `last_insert_rowid` for attachments) and commits with an "Attachment added" audit row each. If the later `MoveTask` (:506-512) throws or returns `Moved: false`, `ErrorMessage` is set and the dialog stays open; `columnBefore` is still the old column (the move did not happen), so a second Save re-runs `SaveTask` with the same `Id == 0` attachments and inserts them again with duplicate audit rows. **Correction:** the trigger is rarer than implied (needs a concurrent board change or a DB error), so P3. The fix direction is right; simplest is to write the generated ids back (or clear the added list) after `SaveTask` succeeds.

### A19-02 · BUG · P2 · Site photo file name is `<name>_<state>.png`: sites with the same name and state overwrite each other's photo
- Where: `ViewModels/SiteEditorViewModel.cs:129-131`; compare `ViewModels/UnitEditorViewModel.cs:315-345`
- Evidence: `site.PhotoPath = ImageService.SavePng(Photo, GlobalConfig.assetPath_Sites, $"{site.Name}_{site.State}") ?? site.PhotoPath;` (`SavePng` writes `SafeFileName(name) + ".png"` and overwrites).
- Why it matters: `Sites` has no unique constraint on (SiteName, State) (`Data/DatabaseSchema.cs:22-34`), so two sites such as "Main Campus" in the same state (different facilities) share one file: saving the second site's photo replaces the first site's picture on disk, and both cards then show the last photo. The file is also written before the DB save, so a failed save (`Attempt` error) leaves the overwritten file behind, and a rename leaves the old file orphaned (nothing calls `ImageService.DeleteStored`). The unit editor already fixed exactly this: a GUID suffix in the file name, rollback of `PhotoPath` and `DeleteStored(newPhoto)` on failure, and deletion of the replaced file when no other record uses it.
- Direction: copy the `UnitEditorViewModel` pattern (unique file name, restore/delete on failure, delete the replaced file when unused) into `SiteEditorViewModel.Save`, ideally as one shared helper (e.g. `ImageService.ReplaceStored(...)`).
- Confidence: high for the collision and the missing cleanup (traced `SavePng`, schema and the unit editor). Not verified: whether `EquipmentManager.DeleteSite` removes the photo file.
- **Verification:** CONFIRMED, severity P2. `ViewModels/SiteEditorViewModel.cs:128-130` writes `SafeFileName($"{site.Name}_{site.State}") + ".png"` (`Services/ImageService.cs:107-118`, overwrite, `Data/GlobalConfig.cs:197-207`) before the DB save at :132-137. The schema has no unique constraint on SiteName (`Data/DatabaseSchema.cs:21-35`), but `EquipmentManager.AddSite` refuses a duplicate name with `WHERE NOT EXISTS (SELECT 1 FROM Sites WHERE SiteName = $name)` (`Models/EquipmentManager.cs:57-61`) - so duplicate names cannot come from Add. They can come from `EditSite` (:73-102, no name check: renaming site B to A's name), from names differing only by case or by characters `SafeFileName` maps to `_` (same file on Windows' case-insensitive FS), or from older data/imports. No file cleanup exists: `ImageService.DeleteStored` is only called by `UnitEditorViewModel.cs:337,344`. **Correction:** the premise "no unique constraint, so two sites with the same name" is partly wrong (AddSite blocks it), but the collision is still reachable as above; the claim misses the ignored `AddSite` return (a false success message with no row added, P2 on its own). Fix: unique file name + rollback/cleanup as in `UnitEditorViewModel.cs:315-345`, and report the duplicate name as `UnitEditorViewModel` does for serial numbers.

### A19-03 · BUG · P2 · Edit dialogs write onto the live list object before saving; a failed or refused save leaves unsaved values in memory
- Where: `ViewModels/SiteEditorViewModel.cs:117-137` (called with the grid's selected `Sites`, `EquipmentManagerViewModel.cs:332`); `ViewModels/TaskEditorViewModel.cs:479-498,501-504`; `ViewModels/TestEquipmentViewModels.cs:429-448` (called with `Selected`, line 185). Contrast `TestEquipmentViewModel.ToggleRetired` (lines 201-206) which restores the value when the save fails.
- Evidence: `var site = _existing ?? new Sites(); site.Name = Name?.Trim(); ... ValidationMessage = Attempt(() => { ... EquipmentManager.EditSite(site); }, ...)`; `_task.Name = Name.Trim(); ... _task.StartAt = start; ... if (... refused) { ErrorMessage = refused.Refusal; return; }`.
- Why it matters: when `EditSite`/`SaveTask`/`InstrumentManager.Save` throws (or the task editor refuses the column move after `_task` was already filled in, line 493-498, although the comment says "refused before anything is saved"), the user sees an error, cancels, and the shared object that the page keeps showing (site band, task card, instrument detail pane, check source of a verification) now holds the unsaved values; the next successful edit of another field then persists them (the editors re-read from the same mutated object). The grid is not refreshed on cancel, so what is on screen and in the database disagree.
- Direction: build the changes on a copy (clone the model, or apply to a copy and assign back only after the save succeeded), as `ToggleRetired` does; in the task editor move the `PlanMove` refusal before the field assignments.
- Confidence: medium. Traced the mutation order in all three; did not run a failing save, and `UnitEditorViewModel` (not in the slice) has the same shape for fields other than the photo.
- **Verification:** CONFIRMED, severity P3. `ViewModels/SiteEditorViewModel.cs:117-130` assigns every field (and `PhotoPath`, after writing the file) onto `_existing`, which is the grid's selected `Sites` (`EquipmentManagerViewModel.cs:328-332`, `SelectedSite` = row item, :199), before `EditSite` inside `Attempt` (:132-137); on failure it only returns. `ViewModels/TestEquipmentViewModels.cs:428-448` does the same to `Selected` (:178,183-184), unlike `ToggleRetired` (:199-206) which reverts. `TaskEditorViewModel.cs:479-498` mutates `_task` (the live `SelectedTask` from `DashboardViewModel.cs:590-596` or a card's `Tag` in `UnitTasksViewModel.cs:146-152`) before the `PlanMove` refusal and before `SaveTask`. All refresh callbacks run only on success (`WithSuccessCallback`), so after an error + Cancel the in-memory object differs from the DB until the next reload; reopening the editor reads the unsaved values back, and saving another change then persists them. **Correction:** the task-editor comment "refused before anything is saved" is accurate about the database (nothing is written), only the in-memory object is changed. `Sites`, `Units` and `TestInstrument` are plain classes without change notification (`Models/Sites.cs:3`, `Models/Units.cs:3`, `Models/Testing/TestInstrument.cs:28`), so the visible grid/band keeps the old values; the divergence shows when the editor is reopened. Rare trigger and recoverable by reload, so P3 rather than P2. Direction (edit a clone, as `UserEditorViewModel.cs:202`) is right.

### A19-04 · CONSISTENCY · P2 · The whole site-picker/site-band logic is copy-pasted between the Shielding page and the Equipment Manager
- Where: `ViewModels/ShieldingViewModel.SitePicker.cs:121-142` (`SelectedSiteState`), `153-175` (`RebuildSiteCards` with the local `Shared()` function), `189-214` (`_cardPhotos`, `LoadCardPhotos`, `LoadCardPhotoAsync`), `261-285` (`OpenSelectedSite`, `ShowSitePicker`, `SwitcherSite`), `103-108` (`ClearSiteFilter`); copies in `ViewModels/EquipmentManagerViewModel.SiteCards.cs:29,75-95,120-142` and `ViewModels/EquipmentManagerViewModel.cs:269-300`.
- Evidence: `LoadCardPhotoAsync` is character-for-character the same in both files (`_cardPhotos[path] = null; // loading: not started twice; var photo = await PhotoLoader.LoadAsync(path, CardPhotoWidth); ... SiteCards[i] = SiteCards[i] with { Photo = photo };`). grep `void RebuildSiteCards|Task LoadCardPhotoAsync` over the repo: only these two view models.
- Why it matters: every fix (for example the photo cache never being retried after a failed load, or the filter rebuild cost in finding 08) must be made twice and the two copies have already started to diverge (`SwitcherSite` uses `Reveal` in one and `GroupedRows.Select` in the other). `_cardPhotos` also duplicates the 32-entry LRU already inside `PhotoLoader`.
- Direction: one `SitePickerState` (or base class/composition object) holding `SiteCards`, `SiteStates`, `SiteSummaryText`, state/text filter and the card photo loading, fed by a delegate that builds the per-page count text; drop `_cardPhotos` and rely on `PhotoLoader`'s cache.
- Confidence: high that the code is duplicated; the divergence of behaviour was seen only in `SwitcherSite`.

### A19-05 · PERF · P2 · The View Suite dialog analyses and builds every input page of the suite once per test
- Where: `ViewModels/SuiteViewerViewModel.cs:83-91` (inside `SuiteViewerTest`'s constructor), created per test at line 354
- Evidence: `var readers = PageReadAnalysis.Analyze(suite.Pages, suite.TestList); var pages = suite.Pages.Select(p => new InputPageViewModel(p, PageDemoData.Fill(p), true)).ToList(); ... PageEvaluator.Evaluate(slots, suite.TestList, suite.Constants); foreach (var page in pages) page.Show(...)` and then `Pages = pages.Where(p => p.Definition.Test == test.Id || ...)`.
- Why it matters: `suite` is always the whole resolved suite, so for T tests and P pages the dialog constructor does T analyses, T x P page view models, T full page evaluations, and throws away all pages that do not belong to the test. It runs on the UI thread when the dialog opens, so a suite with a few dozen tests and pages makes the dialog open noticeably slowly.
- Direction: do `Analyze`, page construction and `Evaluate` once in `SuiteViewerViewModel` (or a small factory) and pass the shared `readers`/evaluated slots in; build only the pages a test needs (`p.Definition.Test == id` or shared+read by it).
- Confidence: high on the structure (all three call sites read); the cost for real suites is unmeasured.

### A19-06 · PERF · P3 · Shielding page decodes full-size photos synchronously on the UI thread; the Equipment Manager uses the cached async `PhotoLoader`
- Where: `ViewModels/ShieldingViewModel.cs:354` (`SitePhoto`), `376` (`UnitPhoto`), `475` (`DesignFloorplan`)
- Evidence: `SitePhoto = ImageService.TryLoad(site?.PhotoPath);` vs `EquipmentManagerViewModel.cs:525` and `EquipmentManagerViewModel.UnitSelection.cs:144`: `var photo = await PhotoLoader.LoadAsync(path, PhotoWidth);`
- Why it matters: `ImageService.TryLoad` reads and decodes the whole file with `new Bitmap(stream)` on every site, unit and design selection (and every `LoadSource` reload that re-selects the site), uncached, and the previous bitmap is simply dropped. The same page already uses `PhotoLoader` for the picker cards, so selecting a site with a large photo stalls the UI where the Equipment Manager does not.
- Direction: load these three images through `PhotoLoader.LoadAsync` with the width the band needs (as `EquipmentManagerViewModel` does), keyed so a late result for a previous selection is dropped.
- Confidence: medium (the default loader is inline, so every `Loading.Run` here is also synchronous; I did not measure photo sizes). The floorplan image may legitimately need full size.

### A19-07 · PERF · P3 · Shielding page runs its load chains twice per selection change
- Where: `ViewModels/ShieldingViewModel.cs:344-370` (`UpdateSelectedSite`), `385-422` (`RefreshDesigns`), `424-429` (`UpdateSelectedDesign`), `480-509` (`RefreshVerifications`)
- Evidence: `UpdateSelectedSite` clears/selects rows (`SourceUnit.RowSelection?.Clear(); ... GroupedRows.Select(SourceUnit, ...)`, which raise `SelectionChanged` -> `UpdateSelectedUnit`) and then calls `UpdateSelectedUnit()` itself; `RefreshDesigns`' apply sets `SelectedIndex` (-> `UpdateSelectedDesign`) and then calls `UpdateSelectedDesign()` again. Each run reads `GetDesignsForUnit` + `GetForDesigns`, `GetDesign` and `GetForDesign`.
- Why it matters: a reload (`LoadSource`) or returning from the editor with a selected unit/design repeats identical queries (designs with all verifications, design detail, design verifications) on the UI thread; `RefreshVerifications` additionally re-reads the verifications that `GetForDesigns` returned a moment earlier (`loaded.Verifications` already holds them).
- Direction: let the selection handler be the only trigger (drop the explicit trailing calls) or guard with the "already loaded for this id" fields (`_designsUnitId`, `_detailDesignId`, `_verificationsDesignId`) before starting the `Loading.Run`; use `loaded.Verifications` to fill the list for the selected design.
- Confidence: medium. Inferred that `RowSelection.Clear()`/`SelectedIndex` raise `SelectionChanged` synchronously (the page subscribes at lines 322-324 and `RebuildSites` re-selects explicitly after `ReplaceAll`, which suggests it does); not run.

### A19-08 · PERF · P3 · Site filter typing rebuilds twice and rescans the site and unit lists per card
- Where: `ViewModels/ShieldingViewModel.SitePicker.cs:216-228` (`SiteFilterString`), `103-108` (`ClearSiteFilter`), `178-187` (`BuildCard`), `195-203` (`LoadCardPhotos`)
- Evidence: `RebuildSites();  NoSitesMatch = IsFiltering && !SiteList.Any(SiteIsShown);` (`RebuildSites` has just evaluated `SiteList.Where(SiteIsShown)` at line 238); `ClearSiteFilter` sets `SelectedSiteState = null` (whose setter re-runs `SiteFilterString`) and then sets `SiteFilterString` again; `BuildCard` does `UnitList.Where(u => u.SiteID == s.SiteID)` per site; `LoadCardPhotos` does `SiteList.FirstOrDefault(s => s.SiteID == card.Id)` per card.
- Why it matters: every keystroke re-filters the sites twice, rebuilds cards and grouped rows, and scans all units once per site; "Clear filter" with a state selected rebuilds everything twice. Quadratic in sites x units but small for typical data.
- Direction: have `RebuildSites` return the shown count (use it for `NoSitesMatch`), build one `ILookup<int?, Units>` of units per site for the card pass, carry the photo path on the card instead of looking the site up, and make `ClearSiteFilter` set both values behind a single rebuild.
- Confidence: high for the double evaluation; cost is small, so P3.

### A19-09 · BUG · P3 · Opening a verification rewrites stored values through a 4-decimal text round trip
- Where: `ViewModels/ShieldingVerificationRows.cs:75-83` with hooks at `157-163`; `ViewModels/ShieldingVerificationSections.cs:418-422` with hooks at `448-450`; `ViewModels/ShieldingVerificationEditorViewModel.cs:320-324` with `ShieldingVerificationEditorViewModel.Calculation.cs:40`
- Evidence: the constructor sets `OpenReadingText = VerificationText.Format(point.OpenReading)` (`"0.####"`), and `partial void OnOpenReadingTextChanged(string? value) { Point.OpenReading = VerificationText.Parse(value); Edited(); }` runs even while `_loading` (only the `_changed` call is guarded). Same for source/detector/open distance, shielded reading, point background, count time, void height and reading, and for `BackgroundText` -> `_v.Background` in `ApplySetup`.
- Why it matters: loading a saved verification replaces each model value with its value rounded to four decimals (a reading of 0.00004 mR/h becomes 0), and the next Save (Draft/Complete/Amendment) stores the rounded numbers, so the stored survey data changes without the user typing anything. Practical size is small for the supported units (µSv/h, µGy/h, mR/h, µR/h), hence P3; it also trims labels and notes the same way.
- Direction: do not write back from the change hooks while loading (`if (_loading) return;` at the top of each hook, or set the backing fields); format with `"R"`/more digits for editing, or keep the original double and only overwrite it when the text actually changed.
- Confidence: medium-high that the write-back happens (hooks read; `ObservableProperty` raises the hook for a null-to-text change); unverified: whether real surveys use values below 0.0001.

### A19-10 · BUG · P3 · Planner distance edits do not recalculate the void test, and the distances are parsed three different ways
- Where: `ViewModels/ShieldingVerificationEditorViewModel.Setup.cs:146-150`; `ViewModels/ShieldingVerificationEditorViewModel.Calculation.cs:96-97` vs `164-165`; `ViewModels/ShieldingVerificationEditorViewModel.SourcesAndPoints.cs:125-126`
- Evidence: `partial void OnPlannerSourceDistanceTextChanged(string? value) => UpdatePlanner();` (no `Recalculate`), while `Recalculate` feeds `(Parse(PlannerSourceDistanceText) ?? DefaultSourceDistance) + (Parse(PlannerDetectorDistanceText) ?? DefaultDetectorDistance)` to `EvaluateVoidTest`; `UpdatePlanner` instead requires `sd > 0` and `dd >= 0`; `AddPointTo` uses a third unguarded parse.
- Why it matters: changing the planner distance updates the planner table but the void-test expected/threshold values (which use that distance when no point has a shielded distance) stay stale until some other edit; and a zero or negative source distance gives the planner its default but gives the void test a different total distance (0 or negative + detector distance), and new points get a 0/negative distance.
- Direction: one `PlannerDistances()` helper returning the validated (source, detector) pair used by `Recalculate`, `UpdatePlanner` and `AddPointTo`; have the planner-text hooks call `Changed(setup: true)`-equivalent recalculation (or at least `Recalculate()`).
- Confidence: medium. Traced the three call sites; `EvaluateVoidTest` uses the value only as `defaultDistance` (`Services/ShieldingVerificationSections.cs:108,116`), so the effect is limited to barriers without point distances.

### A19-11 · PERF · P3 · One edit triggers several full recalculations in the verification editor
- Where: `ViewModels/ShieldingVerificationEditorViewModel.Calculation.cs:24-30,73-112,144-182`; `ViewModels/ShieldingVerificationEditorViewModel.Setup.cs:85-100`; `ViewModels/ShieldingVerificationSections.cs:557-568`
- Evidence: `Changed(setup: true)` runs `Recalculate()` (which calls `ApplySetup()` and evaluates every point and void test) and then `UpdatePlanner()` which calls `ApplySetup()` again; `OnMethodChanged` sets `ReadingUnit` (-> `OnReadingUnitChanged` -> `DetectionMode` change -> `Changed`) and then calls `Changed` itself (up to three recalculations); `BarrierVoidTestViewModel.AddVoid` changes `ResultChoice` (-> `Edited` -> `Changed`) and then calls `_context.Changed()`; `Recalculate` re-parses the two planner texts once per barrier inside the loop (lines 96-97).
- Why it matters: each keystroke in Setup or a reading runs the whole evaluation (all points, void tests, markers rebuild); switching method/unit/date runs it 2-3 times, with large surveys noticeably repeating work. Each `ApplySetup` also reallocates `_v.Points`/`InspectionItems`/`Voids`.
- Direction: coalesce (a `_pending` flag processed once per UI tick, or a `BeginChange()/EndChange()` scope around cascaded setters), hoist the planner distances out of the barrier loop, and make `UpdatePlanner` reuse the setup already applied.
- Confidence: medium (call chains traced; not profiled).

### A19-12 · CONSISTENCY · P3 · "Current culture, then invariant" number parsing is re-implemented many times
- Where: `ViewModels/ShieldingDesignEditorViewModel.cs:332-340` (`ParseNumber`/`Format` "0.###"), `ViewModels/ShieldingVerificationRows.cs:18-32` (`VerificationText.Parse`/`Format` "0.####"), `ViewModels/TestEquipmentViewModels.cs:463-465` (`TryParseNumber`, "0.######" in `NumberText`)
- Evidence: grep `NumberStyles.Float, CultureInfo.CurrentCulture` also finds `Models/ReferenceData.cs:225`, `Models/Dosimetry/DoseWorksheet.cs:237`, `ViewModels/Simulation/ReconstructViewModel.cs:157`, `ViewModels/Designer/PageCellEditorViewModel.cs:107`, `ViewModels/Reporting/PropertyFieldViewModel.cs:349`, `Services/PageCsvRows.cs:52`.
- Why it matters: the helpers differ in details (trimming, decimals, whether invalid is distinguishable from blank), which is exactly how finding 09 (precision) and silent acceptance of "1,234" style input diverge between screens.
- Direction: one `NumberInput.Parse(string?, out bool valid)` / `NumberInput.Format(double?, digits)` in `Services`, used by the editors listed.
- Confidence: high that the duplicates exist; whether each behaves differently was not compared line by line.

### A19-13 · CONSISTENCY · P3 · Several lists are rebuilt with Clear + Add loops instead of `BulkObservableCollection.ReplaceAll`
- Where: `ViewModels/ShieldingVerificationEditorViewModel.Setup.cs:142` and `Calculation.cs:147-171` (`PlannerRows`); `ViewModels/ShieldingVerificationSections.cs:510,614-624` (`Suggestions`); `ViewModels/ShieldingRows.cs:65,85-89` (`ShieldingDocumentRow.Children`); `ViewModels/TestSessionEditorViewModel.Groups.cs:19,52-54` (`TestGroups`); `ViewModels/TestSessionEditorViewModel.Images.cs:25,30,47-48` (`LinkedSeries`, `KeyImages`)
- Evidence: e.g. `PlannerRows.Clear(); ... PlannerRows.Add(PlannerRow.From(...))` inside `UpdatePlanner`, run on every setup keystroke.
- Why it matters: the house convention is `ReplaceAll` (one change notification); here a refresh raises N+1 collection events and re-layouts per row, notably for `PlannerRows`/`Suggestions`, which are rebuilt on every recalculation.
- Direction: switch those collections to `BulkObservableCollection<T>` and `ReplaceAll(list)`.
- Confidence: high for the deviation; `Children` is bound to a tree control, so check that the control accepts a reset before changing it.

### A19-14 · CONSISTENCY · P3 · Testing dialog's Images tab repeats one try/catch four times with raw exception text, instead of `Attempt`
- Where: `ViewModels/TestSessionEditorViewModel.Images.cs:52-70,96-105,118-126,168-176`
- Evidence: `catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or SqliteException) { ValidationMessage = e.Message; return false; }` (three times, plus a `SqliteException`-only variant in `RefreshImages`).
- Why it matters: house convention is that writes go through `Try`/`Attempt`, which log and turn the exception into a user message. Here the SQLite message text goes straight to the user, nothing is logged, and any other exception type (for example IOException from the viewer or an unexpected `ArgumentException`) escapes the command.
- Direction: wrap the four calls in `Attempt(...)` (one helper `TryLink(Action)`), keeping the "signed link needs a reason" message that `ImageSeriesManager` produces.
- Confidence: medium (did not check what exceptions `ImageSeriesManager` documents; `UserMessages.For` behaviour assumed from its use elsewhere).

### A19-15 · PERF · P3 · `RefreshImages` issues two queries per linked series
- Where: `ViewModels/TestSessionEditorViewModel.Images.cs:54-65`
- Evidence: `foreach (var s in ImageSeriesManager.ForSession(id)) { ... ImageSeriesManager.Annotations(s.Id) ... ImageSeriesManager.LinkedTests(s.Id) ... }`
- Why it matters: N+1 reads on the UI thread each time the Images tab refreshes (after every add/link/unlink/amend).
- Direction: add `ImageSeriesManager.AnnotationsForSession(id)` and `LinkedTestsForSession(id)` (one query each, grouped in memory).
- Confidence: medium (manager implementations not read).

### A19-16 · PERF · P3 · Design editor runs `Recalculate` for every property assignment and every added row while constructing
- Where: `ViewModels/ShieldingDesignEditorViewModel.State.cs:102-103,118,122-161,176-178`; hooks `ViewModels/ShieldingDesignEditorViewModel.Tools.cs:192-196`; `ViewModels/ShieldingDesignEditorViewModel.cs:297-313`
- Evidence: `Barriers.CollectionChanged += OnBarriersChanged;` is subscribed before `foreach (var b in design.Barriers) Barriers.Add(BarrierRowViewModel.From(b));`, and `OnBarriersChanged` ends in `Recalculate()`; the workload/kVp/tube-output/method-input assignments each call `Recalculate()` too, and a final `Recalculate()` follows at line 178.
- Why it matters: opening a design with N barriers recalculates 1+2+...+N rows (quadratic) plus about a dozen extra passes from the field assignments, all discarded by the last `Recalculate()`.
- Direction: set a `_constructing` flag (as `_suppressSync`) so hooks and `OnBarriersChanged` skip `Recalculate`, then calculate once.
- Confidence: high for the call pattern; absolute cost small.

### A19-17 · SPAGHETTI · P3 · `Recalculate` mixes four calculators through one nested ternary
- Where: `ViewModels/ShieldingDesignEditorViewModel.Tools.cs:257-275`
- Evidence: `var result = IsOutsideMethod ? OutsideDesign.RequirementFrom(...) : IsNmMethod ? CalculateNm(row, wall) : IsCtMethod ? CalculateCt(row, wall) : ArcherCalculator.Calculate(new BarrierInputs(... 13 arguments ...));`
- Why it matters: three methods have a `Calculate...(row, wall)` adapter next to `ParseNumber` plumbing, the Archer one is inlined, which makes the loop hard to read and each new method adds another ternary arm.
- Direction: add `CalculateArcher(row, wall, n, w)` and `CalculateOutside(row)` and dispatch through a `switch` on `EffectiveCalculationMethod`.
- Confidence: high; maintainability only.

### A19-18 · CONSISTENCY · P3 · Contact dialog: field error found by replaying `Problem` on partial contacts; contact deleted with no confirmation
- Where: `ViewModels/SiteViewModels.cs:125-132` and `145-155`
- Evidence: `if (SiteContacts.Problem(new SiteContact { Name = contact.Name }) is not null) NameError = problem; else if (SiteContacts.Problem(new SiteContact { Name = contact.Name, Email = contact.Email }) is not null) EmailError = problem; else PhoneError = problem;` and `Delete` calls `SiteContacts.Delete(id)` directly.
- Why it matters: the mapping silently breaks when `Problem`'s check order or rules change (a problem found on a field after the replayed ones lands on Phone). A single click on Delete permanently removes a contact (the page's other deletes - site, instrument, verification, design - all confirm).
- Direction: make `SiteContacts.Problem` return `(Field, Message)`; add a confirmation dialog to `Delete` as the other pages do.
- Confidence: medium for the field mapping, low-medium for the missing confirmation (I did not read the view for a separate confirm; `Views/SiteContactsView.axaml:87` binds `DeleteCommand` directly).

### A19-19 · DEAD · P3 · Site visit text hard-codes "30 days" while the plan window is `TestSchedule.DueSoonDays`
- Where: `ViewModels/SiteViewModels.cs:193` (and the class summary at 161-165)
- Evidence: `0 => "Nothing is due at this site in the next 30 days."`; `Models/SiteVisit.cs:17` uses `windowDays = TestSchedule.DueSoonDays` (30) and `SiteSummaryViewModel.cs:135` already uses `TestSchedule.DueSoonDays`.
- Why it matters: changing the constant leaves this message wrong.
- Direction: interpolate `TestSchedule.DueSoonDays`.
- Confidence: high; trivial.

### A19-20 · BUG · P3 · Test equipment page may lose the selection when the filter changes (selection restore only handles the already-cleared case)
- Where: `ViewModels/TestEquipmentViewModels.cs:52,73-78,166-171`
- Evidence: `OnFilterTextChanged` calls `BuildGroups()` (`Groups.ReplaceAll(...)`) and then only sets `Selected = null` when the instrument is no longer listed; unlike `Refresh`, it never calls `Select(...)` to re-select the row, and the `SelectionChanged` handler (line 52) copies the grid selection into `Selected`.
- Why it matters: if replacing the group rows clears the grid selection (the Shielding page re-selects explicitly after the same operation, `ShieldingViewModel.SitePicker.cs:245`), typing in the filter box deselects an instrument that still matches and empties the detail pane.
- Direction: remember `Selected?.Id` before `BuildGroups()` and call `Select(...)` afterwards when it is still present.
- Confidence: low (depends on TreeDataGrid behaviour; not run).

### A19-21 · CONSISTENCY · P3 · For-each header singularises the plural by trimming "s"
- Where: `ViewModels/TestSessionEditorViewModel.ForEach.cs:25`
- Evidence: `$"{baseName} — for each {ForEachKinds.Plural(test.ForEach!).TrimEnd('s')} ({count})"`
- Why it matters: works only because the three current kinds end in a single "s" ("X-ray detectors", "transducers", "collimators"); a kind such as "probes"/"matrices" or a changed plural silently produces wrong text, while `ForEachKinds.EachLabel(kind)` ("Each X-ray detector") already provides the singular noun in one place.
- Direction: add `ForEachKinds.Singular(kind)` (or reuse `EachLabel`) and use it.
- Confidence: high; minor.

#### Files with no findings
- `ViewModels/ShieldingMethodInputsViewModel.cs`
- `ViewModels/ShieldingVerificationEditorViewModel.Saving.cs`
- `ViewModels/ShieldingVerificationEditorViewModel.SourcesAndPoints.cs`
- `ViewModels/ShieldingVerificationStartViewModel.cs`
- `ViewModels/ShieldingViewModel.Verifications.cs`
- `ViewModels/SiteCard.cs`
- `ViewModels/SiteSummaryViewModel.cs`

#### Not covered
Nothing; all 26 files were read in full. Items I did not verify are named in each finding.

## A20: `ViewModels`

Slice: 26 files under `ViewModels/` (TestSessionEditorViewModel*, Trimmed/Unit*/User*/Viewer*/WeakThemeSubscription). All read in full.

### A20-01 · BUG · P2 · Failed unit save leaves the live, selected Units object edited
- Where: `ViewModels/UnitEditorViewModel.cs:301-314` (mutation), `:334-339` (failure path); caller `ViewModels/EquipmentManagerViewModel.ReportsAndDesigns.cs:84` passes the grid's own `Units`
- Evidence: `var unit = _existing ?? new Units { SiteID = _site.SiteID };` then `unit.Modality = Modality; unit.Make = ...; unit.SerialNumber = ...` ; on failure only `unit.PhotoPath = previousPhoto;` is restored
- Why it matters: editing a unit and hitting a save error (database busy, trigger refusal, sqlite error) leaves Modality/Make/Model/Serial/Room/Owner/interval of the object shown in the Equipment Manager list changed in memory though nothing was stored. After Cancel the page still shows, and later opens tests/reports with, the unsaved values (e.g. a test session started on the wrong serial/modality) until the list is reloaded. `UserEditorViewModel` does it right (`_existing?.Clone()`).
- Direction: work on a clone (`Units` copy) and copy back to `_existing` only after `EditUnit` succeeds, or restore all fields on failure.
- Confidence: high that the object is mutated before the save (traced); not verified how the list reacts visually (whether `Units` raises change notifications).
- **Verification:** CONFIRMED, severity P3. `ViewModels/UnitEditorViewModel.cs:301-313` writes Modality/Make/Model/ReferenceModelID/Serial/…/interval onto `_existing`, which is the grid's selected `Units` (`EquipmentManagerViewModel.ReportsAndDesigns.cs:65,74-79,84`); on failure (:333-338) only `PhotoPath` is restored. `RefreshUnits` runs only in the success callback (:87-91). `UserEditorViewModel.cs:202` uses `_existing?.Clone()` for contrast. **Correction:** duplicate of the unit half of A19_viewmodels_c-03 (same pattern, same fix). `Units` has no change notification (`Models/Units.cs:3`), so the list visibly keeps the old values. Failure is rare, P3.

### A20-02 · BUG · P2 · Editing a unit can create a duplicate serial number; only Add checks
- Where: `ViewModels/UnitEditorViewModel.cs:327-333`; `Models/EquipmentManager.cs:173-215` (AddUnit vs EditUnit)
- Evidence: `if (IsNew) duplicate = !EquipmentManager.AddUnit(unit); else EquipmentManager.EditUnit(unit);` - AddUnit inserts `WHERE NOT EXISTS (SELECT 1 FROM Units WHERE SerialNumber = $SerialNumber)`, EditUnit is a plain UPDATE
- Why it matters: change unit B's serial to unit A's serial: the save succeeds. The app treats serial number as the unit's identity on add (message "A unit with serial number X already exists."), and the comment at `UnitEditorViewModel.cs:316-317` even describes a duplicate-serial save failure on the edit path, which cannot happen. `Data/DatabaseSchema.cs:38-84` has no UNIQUE index on `Units.SerialNumber` (only `IX_Units_Site`, `IX_Units_Reference`), so nothing else stops it.
- Direction: add the same existence check (excluding the unit's own ID) inside `EquipmentManager.EditUnit` in the same transaction and return a bool like AddUnit, or add a unique index after a data check.
- Confidence: medium-high. Did not check import paths or whether duplicates are deliberately allowed across sites.
- **Verification:** CONFIRMED, severity P2. `Models/EquipmentManager.cs:173-193` AddUnit inserts only `WHERE NOT EXISTS (SELECT 1 FROM Units WHERE SerialNumber = $SerialNumber)`; `EditUnit` (:195-225) is a plain `UPDATE ... SerialNumber = $SerialNumber WHERE ID = $ID` with no existence check and returns void. `ViewModels/UnitEditorViewModel.cs:327-333` reports a duplicate only on the `IsNew` branch. `Data/DatabaseSchema.cs:44` declares `SerialNumber TEXT NOT NULL` with no UNIQUE constraint/index. CODEBASE.md:229 states "Serial numbers are unique (enforced in code)", so the edit path breaks a documented invariant. **Correction:** the comment at UnitEditorViewModel.cs:316-317 (and CODEBASE.md:185) also anticipates "a unit sharing another unit's serial number" (legacy/shared data), so duplicates may already exist in old databases - a unique index would need a data check/migration first; the in-transaction check excluding own ID is the safer fix.

### A20-03 · BUG · P2 · Account save is three separate writes; a failure after the first leaves a half-created account
- Where: `ViewModels/UserEditorViewModel.cs:213-229`
- Evidence: inside one `Attempt`: `UserManager.AddUser(user, Password!);` then `ClientAccess.SetSites(user.UserId, ...);` then `SaveReleasePin(user.UserId!.Value);`
- Why it matters: if `SetSites` or the pin write throws (busy database, constraint), the user row already exists but the dialog says "Could not save the account." and stays on `IsNew`. Pressing Save again runs `AddUser` for the same username and fails; the admin must discover the account exists. For a Client account the result is an account with no sites assigned (it sees nothing), for a client who was meant to see specific sites.
- Direction: do add/update, site list and pin in one transaction (a `UserManager.SaveWithAccess(user, password, siteIds, pinReleaseId)` taking one connection), or after `AddUser` succeeds switch the dialog to edit mode (set `_existing`/`UserId`) so a retry updates instead of re-adding.
- Confidence: medium (traced the sequence; did not read `UserManager.AddUser` / `ClientAccess.SetSites` to confirm they open separate transactions).
- **Verification:** CONFIRMED, severity P2. `ViewModels/UserEditorViewModel.cs:213-229` runs `UserManager.AddUser`, then `ClientAccess.SetSites`, then `SaveReleasePin` inside one `Attempt`, but each opens its own connection and transaction: `Models/UserManager.cs:136-160` (AddUser commits its own transaction), `Models/ClientAccess.cs:62-85` (SetSites: own `Db.Open()` + transaction), and `SaveReleasePin` (:124-135) calls `ReleaseManager.SetPin/ClearPin` separately. A throw after AddUser commits leaves the user row; `_existing` stays null so `IsNew` (:140) remains true and a retry calls AddUser again, which hits `EnsureUniqueUsername` and fails. **Correction:** the failure mode is fail-closed (a client with no sites sees nothing), not an access leak, so P2 not P1. The cheapest fix is setting `_existing`/user id after AddUser succeeds so a retry updates; a single-transaction save is the robust one.

### A20-04 · PERF · P2 · Every evaluation of a test rebuilds the page key dictionaries (parse + KnownKey scans) for every page it reads
- Where: `ViewModels/TestSessionEditorViewModel.cs:1282-1288` (`Values()`), `ViewModels/TestSessionEditorViewModel.Pages.cs:207-218` (`AppendPageValues`), `:170-178` (`PageTimerTick` evaluates every test), `:359-364` + `:350-351` (`RaisePageVisibility` / `RecordedPageData`); `ViewModels/InputPageViewModel.cs:49-58`
- Evidence: `foreach (var key in values.Keys.Where(page.KnownKey).ToArray()) values.Remove(key); foreach (var pair in page.ToKeys()) values[pair.Key] = pair.Value;` ; `foreach (var id in _graph.Order.Concat(_graph.Unordered)) EvaluateSuiteEntry(id);`
- Why it matters: `EvaluateSuiteEntry` calls `entry.Values()` which, for each page the entry reads, calls `page.ToKeys()` (parses every stored key with `PageKeys.TryParse` and runs `KnownKey`, which linearly scans cells/tables/columns) and `KnownKey` again over the existing keys. The evaluator is called with `evaluatePages: false` and `_pageSlots`, so the page keys in the dictionary are only needed for saving, not for evaluation. `PageTimerTick` does this for every test of the suite after each 100 ms-debounced page edit; a shared page with ~25 readers (the comment in Pages.cs:80 cites the X-ray kVp sweep) means ~25 full rebuilds per edit, and each reading keystroke repeats it for the affected tests. `RaisePageVisibility` additionally evaluates `RecordedPageData` three times per entry (`RecordedPageData`, `HasRecordedPageData`, `RecordedPageText`), each running `KnownKey` over all stored keys x pages, for every entry whenever a test is marked/unmarked Not performed.
- Direction: split `Values()` into `InputValues()` (readings and targets, used by evaluation, `CurrentState` stays on the full one) and `ValuesWithPages()` (used by `ToResult`/`CurrentState`); cache `page.ToKeys()` per page until the page raises `Changed`; compute `RecordedPageData` once per refresh.
- Confidence: medium. Not measured; `InputPageViewModel` internals beyond lines 49-69 not read, and the evaluator was not read to confirm it ignores the page keys in `entry.Values()` (it receives `_pageSlots`).

### A20-05 · PERF · P2 · Bulk fills (Start from previous, meter import) run a full re-evaluation per reading
- Where: `ViewModels/TestSessionEditorViewModel.cs:455-478` (`FillFromPrevious`), `:522-558` (`ApplyReadings`), `:1158-1181` (`FillFrom`), `:1544` (`OnValueChanged`), `:1458-1465` (`ReadingChanged`), `:268-274` (`ReevaluateFrom`)
- Evidence: `reading.Value = value;` / `target.Value = value.ToString(CultureInfo.CurrentCulture);` each trigger `Input.ReadingChanged` -> `_entry.Evaluate()` -> `_owner.ReevaluateFrom(this)` -> `EvaluateSuiteEntry` for all dependants + `UpdatePageDisplay()` + `UpdateSummary()` (which also calls `RefreshGroups`)
- Why it matters: copying a previous test of a large suite (hundreds of readings) re-evaluates the dependency chain, rebuilds the notice list and recounts all tests after every single reading: O(readings x tests). The UI freezes for the duration on the UI thread.
- Direction: add a `_bulk` depth counter on the owner (`BeginBulk()/EndBulk()`); while set, `Evaluate()`/`ReevaluateFrom` only mark entries dirty; on `EndBulk` evaluate each dirty entry and its dependants once (`_graph.AffectedBy` union), then one `UpdatePageDisplay`/`UpdateSummary`.
- Confidence: medium (call chain traced; no measurement).

### A20-06 · SPAGHETTI · P2 · TestSessionEditorViewModel.cs is a 2000-line, nine-type file with UI-toolkit work inside view models
- Where: `ViewModels/TestSessionEditorViewModel.cs` (whole file); UI types at `:490-498` (`Control`, `TopLevel.GetTopLevel`, `StorageProvider.OpenFilePickerAsync`), `:927-947` (`ExportPdf(Control?)`), `:1552-1642`/`:1823-1889` (`Bitmap` decoding, `Dispatcher.UIThread`, thread-pool image reads)
- Evidence: one file declares `TestSessionEditorViewModel`, `CarriedResultViewModel`, `TestEntryViewModel`, `TestInputViewModel`, `ReadingViewModel`, `WalkthroughStepDisplay`, `WalkthroughEntryViewModel`, `SuiteTestSymbols`, `InstrumentChoiceViewModel`; the editor itself is split over five partial files (Pages, Groups, ForEach, Images, main)
- Why it matters: dialog lifecycle, save/validation, formula evaluation, meter-file import, instrument calibration, walkthrough image loading/decoding and page conflict handling live in one class, coupled through `ReevaluateFrom` -> `UpdatePageDisplay` -> `UpdateSummary` -> `RefreshGroups` on every keystroke. Meter import and PDF export need Avalonia `Control`/`TopLevel` to show pickers (a view concern; the page-CSV export in the same class correctly uses `FolderPicker`/`ExistingFilesChooser` callbacks set by the view), which prevents testing them without Avalonia. Changing one area risks the others (see -04/-05).
- Direction: move each non-editor type to its own file (`TestEntryViewModel*.cs`, `WalkthroughEntryViewModel.cs`, `InstrumentChoiceViewModel.cs`); replace the `Control` parameters by the callback pattern already used for `FolderPicker`; move image reading/decoding into a small `StepImageLoader` service used by `WalkthroughEntryViewModel`.
- Confidence: high that the structure is as described; the refactor effort is a judgement.

### A20-07 · CONSISTENCY · P3 · Child view models hold their parent (deviation from the house convention)
- Where: `ViewModels/TestSessionEditorViewModel.cs:1092` (`TestEntryViewModel._owner`), `:1338` (`TestInputViewModel._entry`), `:1523` (`ReadingViewModel.Input`), `:1651` (`WalkthroughEntryViewModel._owner`), `:1937` (`InstrumentChoiceViewModel._owner`); `TestSessionEditorViewModel.Pages.cs:325`
- Evidence: `private readonly TestSessionEditorViewModel _owner;` and calls such as `_owner.RefreshAllPageVisibility()`, `_owner.UpdateSummary()`, `_owner.InstrumentsChanged()`
- Why it matters: the brief's convention is that children hold no reference to their parent; here a reading change reaches up through three levels to the editor, so none of the card/input/reading classes can be created or tested alone, and `Evaluate()` runs inside the constructor of `TestEntryViewModel` against a partly built owner (`TestEntryViewModel(...)` calls `Evaluate()` -> `_owner.UpdateSummary()` on the protocol path while the owner is still filling `Tests`).
- Direction: give the children a `Changed`/`NotPerformedChanged` event (like `InputPageViewModel.Changed`, already used in the same class) that the editor subscribes to when it creates them.
- Confidence: medium (convention reading from the brief; the aggregate may be deliberately tight).

### A20-08 · CONSISTENCY · P3 · Four copies of the "symbols for a typeset formula" implementation, and this one lacks the page (Data) kind
- Where: `ViewModels/TestSessionEditorViewModel.cs:1904-1932` (`SuiteTestSymbols`); copies in `ViewModels/SuiteViewerViewModel.cs:258-282` (`ViewerSymbols`, identical body), `ViewModels/Designer/TestEditorViewModel.cs:467-` (`SymbolSource`), `Services/Reporting/ReportContextBuilder.cs:476` (`ReportSymbols`)
- Evidence: all four implement `SymbolFor` with `_inputs.FirstOrDefault(i => i.Id == path.Id)?.Symbol` / `_constants.FirstOrDefault(c => c.Id == path.Id)?.Symbol` and `ValueTextFor` with `Nominal?.ToString("R", CultureInfo.InvariantCulture)`
- Why it matters: the doc comment on `SuiteTestSymbols` already admits "the designer keeps its own private copy". The designer version resolves `VariableKind.Data` (page cells/columns); `SuiteTestSymbols` returns null for it, so a walkthrough formula that reads a page cell shows the raw reference where the designer preview shows its symbol. A fix in one copy will not reach the others.
- Direction: one `SuiteFormulaSymbols(IReadOnlyList<SuiteInput>, IReadOnlyList<SuiteConstant>, IReadOnlyList<SuitePage>?)` in `Models/Testing/Suites/Formulas` used by the walkthrough, viewer and designer; `ReportSymbols` can wrap it.
- Confidence: high for the duplication; medium for the user-visible difference (did not render a formula with a page reference).

### A20-09 · CONSISTENCY · P3 · Five unit-tab view models repeat the same load/unit-switch block with small drifts
- Where: `UnitComponentsViewModel.cs:101-159`, `UnitDesignsViewModel.cs:81-122`, `UnitReportsViewModel.cs:67-108`, `UnitServiceLogViewModel.cs:66-107`, `UnitImagesViewModel.cs:114-191`
- Evidence: each has `SetUnit` (record unit, `IsLoaded=false`, clear rows when the unit id changed, `Loading.Forget(What)`), `Load`, `EnsureLoaded`, `Read` (`Loading.Run`), plus identical `NotifyUser` override, grid-selection hookup and remove-confirmation dialogs
- Why it matters: ~45 lines x 4 near-identical. They already drift: Images has a different shape (`Load(unit, site)` with an unused `site`, no `IsLoaded`), delete flows differ in order (Reports/Components/ServiceLog run the delete then `_dialog.Close(true)`; Images closes first then deletes), and each repeats `Loading.Forget(What)` twice when `unitId` is null. A fix to the stale-unit handling must be made five times.
- Direction: `UnitTabViewModel<TRow>` base with `Func<int, List<TRow>> read`, `Rows`, `IsLoaded`, `SetUnit/Load/EnsureLoaded`, and a shared `ConfirmDelete(title, text, Action delete, Action done)`.
- Confidence: high.

### A20-10 · CONSISTENCY · P3 · UnitTestingViewModel bypasses `Try`/`TryAsync` and the bulk collection
- Where: `UnitTestingViewModel.cs:137`, `:151`, `:352` (`Attempt(...)` + `_notify(...)`), `UnitTestingViewModel.Reports.cs:42-50`, `:66-72`, `:84-93` (`AttemptAsync` + `_notify`); `UnitTestingViewModel.cs:212-213` (`Sessions.Clear(); foreach (var s in sessions) Sessions.Add(s);`, `Sessions` is an `ObservableCollection<TestSession>`)
- Evidence: `if (Attempt(() => ReportDeliveries.MarkSent(id, DateTime.Today), "...") is { } problem) _notify("Testing", problem, false); else { Refresh(); _notify(...) }`
- Why it matters: the class overrides `NotifyUser` to `_notify`, so `Try("Testing", action, success, failure)` would give the same toasts; sibling tabs (Components, Reports, Service Log) use `Try`. House convention is `BulkObservableCollection<T>.ReplaceAll` for lists; here each session is added with its own collection-changed notification into a `FlatTreeDataGridSource`, which re-layouts per row.
- Direction: replace the six Attempt+notify blocks by `Try`/`TryAsync`; make `Sessions` a `BulkObservableCollection<TestSession>` and use `ReplaceAll`.
- Confidence: high (deviation), low severity.

### A20-11 · BUG · P3 · ExportReport reads the session outside the error guard
- Where: `ViewModels/UnitTestingViewModel.Reports.cs:60-62`
- Evidence: `var session = TestManager.GetSession(id); if (session is null) return;` placed before `await AttemptAsync(...)`
- Why it matters: `ViewReport` goes through `CreateReport` which wraps `GetSession` in `AttemptAsync` and says "The test no longer exists."; `ExportReport` calls it unguarded, so a locked/failed database read throws out of the async command (unhandled, crash handler) and a deleted session silently does nothing.
- Direction: move the read into the guarded lambda and reuse `CreateReport`'s "no longer exists" message; ideally one `LoadSelectedSessionAsync()` shared by both commands.
- Confidence: high.

### A20-12 · BUG · P3 · After any refresh the selected test and the Internal Copy tick are lost
- Where: `ViewModels/UnitTestingViewModel.cs:84` (`InternalCopy = false;` in `Load`), `:210-216` (`SelectedSession = null;` in the load callback), `:336-342` (`Refresh` calls `Load`); `UnitTestingViewModel.Reports.cs:27`
- Evidence: `Refresh()` -> `Load(unit, site)` -> `InternalCopy = false; ... LoadSessions()` -> callback `Sessions.Clear(); ... SelectedSession = null;`
- Why it matters: `Load` is meant for switching unit ("a tick never carries to another unit"), but `Refresh` after Mark Sent, Mark Acknowledged, Sign, an edit or a delete reuses it. A physicist who ticks Internal Copy and marks the report sent finds the tick off again; to Mark Acknowledged the user has to find and reselect the row. It also re-resolves the assignment, reloads the protocol and discards the analysis tab caches for a one-row change.
- Direction: `Refresh()` should only reload sessions (and rebuild analysis if shown), keeping `InternalCopy` and re-selecting by `Id`; keep the full `Load` for unit changes.
- Confidence: high for the code path; UX impact judged from reading.

### A20-13 · BUG · P3 · Theme change does not redraw the Reference Comparisons deviation chart
- Where: `ViewModels/UnitTestingViewModel.cs:56-61` (`RedrawChartsForTheme`), `:627-641` (`BuildDeviationChart`)
- Evidence: `BuildHistory(SelectedChartTest); BuildTrend(SelectedComparison); if (_performanceBuilt) BuildUnitPassRate(PerformanceTests);` - no call to `BuildDeviationChart()`
- Why it matters: the doc says the charts are rebuilt because colours are read from the theme when a chart is built (`ChartStyle.Rows` uses `ChartStyle.Primary` token colour). Switching light/dark while the comparison tab has been built leaves the deviation bars and axes in the old theme's colours until the unit is reopened.
- Direction: `if (_comparisonBuilt) BuildDeviationChart();`.
- Confidence: medium-high (did not run; `ChartStyle` tokens inferred from `Services/ChartStyle.cs:53-54, 130-134`).

### A20-14 · PERF · P3 · "Is there a completed test?" loads a whole session on the UI thread each time a unit is shown
- Where: `ViewModels/UnitTestingViewModel.Suites.cs:17-29` (`LoadAssignment`), `Models/Testing/TestManager.cs:159-164` (`GetLatestCompleted`)
- Evidence: `HasLastCompleted = _unit?.id is { } lastId && TestManager.GetLatestCompleted(lastId) is not null;`
- Why it matters: `GetLatestCompleted` runs an id query and then `GetSession(id)` (all results, inputs, instruments) only for a null check, synchronously inside `Load`, which also runs on every `Refresh` (see -12). `ReleaseManager.ResolveFor` just above is outside the `try` and also synchronous.
- Direction: a `TestManager.HasCompleted(unitId)` (`SELECT 1 ... LIMIT 1`), and put both reads inside the `Loading.Run("test sessions")` read.
- Confidence: medium (did not read `GetSession` cost).

### A20-15 · BUG · P3 · Resolving a page conflict unlocks the page without the other locks
- Where: `ViewModels/TestSessionEditorViewModel.Pages.cs:196-206` (line 200), compare `:219-226`
- Evidence: `page.IsReadOnly = IsReadOnly;` vs `RefreshPageLocks`: `IsReadOnly || _previewPagesReadOnly || ...Conflict || owner?.NotPerformed == true`
- Why it matters: after the user resolves a conflict on a page whose owner test is marked Not performed (or in a preview-read-only editor), the page becomes editable until the next Not performed toggle recalculates locks.
- Direction: call `RefreshPageLocks()` instead of assigning.
- Confidence: medium (conflict plus owner Not performed is a rare state; preview with conflicts probably impossible).

### A20-16 · BUG · P3 · Retest link is written after the session save in a separate transaction
- Where: `ViewModels/TestSessionEditorViewModel.cs:896-902`
- Evidence: `TestManager.SaveSession(session); RecordPageSave(session); _sessionId = session.Id; if (session.RetestOfSessionId is { } original && session.IsComplete) TestIssues.LinkRetest(original, session.Id!.Value);`
- Why it matters: if `LinkRetest` throws `SqliteException` the session is already stored as Complete, but the dialog reports "Could not save the test", `Result`/`_savedState` are not updated and the follow-up issues are not linked to the retest; the user's retry saves again (a signed/complete record rewritten) and the link may still fail.
- Direction: do the link inside `SaveSession`'s transaction (pass the original id) or make `LinkRetest` idempotent and run it from a `Try` after the commit with its own message.
- Confidence: medium (did not read `SaveSession`/`LinkRetest`).

### A20-17 · PERF · P3 · Baseline history is loaded twice after every reload of the Images tab
- Where: `ViewModels/UnitImagesViewModel.cs:188-189` and `:193`
- Evidence: `Selected = Rows.FirstOrDefault(r => r.Series.Id == chosen); RefreshBaselineHistory();` while `partial void OnSelectedChanged(...) => RefreshBaselineHistory();`
- Why it matters: when the selection changes (or is re-set by `ReplaceAll` binding behaviour) the setter already starts the `Loading.Run("baseline history")` query; the explicit call runs it a second time (and a third if the list binding resets `Selected` during `ReplaceAll`).
- Direction: drop the explicit call, or call it only when `Selected` did not change.
- Confidence: medium (an unchanged `Selected` does not raise `OnSelectedChanged`, so the explicit call is needed only then).

### A20-18 · PERF · P3 · Pane image text is rebuilt on each of ~6 property changes per slice step and ~12 per series load
- Where: `ViewModels/ViewerPaneViewModel.cs:73-84` (`OnPropertyChanged` override), `:87-113` (`BuildImageText`), `:240-263` (`ShowSlice`), `:194-230` (`Load`)
- Evidence: `case nameof(Series): case nameof(SliceIndex): case nameof(SliceCount): case nameof(SliceText): case nameof(PositionText): case nameof(Window): case nameof(Zoom): case nameof(IsKeyImage): ... ImageText = BuildImageText();`
- Why it matters: `ShowSlice` sets `SliceIndex`, `SliceText`, `IsKeyImage` (from `OnSliceIndexChanged`), then `ApplyFrame` sets `PositionText` and maybe `Window`; each rebuild allocates lists, loops the technique tags, formats strings, calls `Presets` and `Series.FrameAt`, and the intermediate texts are wrong (new index with the old slice text). Window drag rebuilds it per mouse move; cine at 10 fps does it ~60 times a second.
- Direction: mark the text dirty and build it once (for example on the next `FrameChanged`/dispatcher post), or batch through a `BeginUpdate/EndUpdate` pair around `Load`/`ShowSlice`.
- Confidence: medium (not measured).

### A20-19 · BUG · P3 · `ShowAsync` lets cancellation of a superseded request escape into `LoadTask`
- Where: `ViewModels/ViewerPaneViewModel.cs:265-272`; `Models/Imaging/FrameCache.cs` (`GetAsync` returns `Start(index).WaitAsync(ct)`)
- Evidence: `var (isCurrent, frame) = await _latest.Run(ct => cache.GetAsync(index, ct));` with no try/catch; `LoadTask = ShowAsync(index);`
- Why it matters: `LatestOnly.Run` cancels the previous token when a newer slice is requested, and `WaitAsync(ct)` then throws `OperationCanceledException` out of `ShowAsync` for every superseded scroll step. Nothing observes `LoadTask` in production (grep: only tests await it), so it is swallowed as an unobserved task exception, but each fast scroll step throws, and any caller that awaits `LoadTask` (tests, future code) gets a cancellation. `WalkthroughEntryViewModel.LoadImagesAsync` in the same slice catches the same exception from the same helper.
- Direction: `try { ... } catch (OperationCanceledException) { return; }` in `ShowAsync`, as in the walkthrough loader.
- Confidence: medium (traced `WaitAsync` semantics from docs; did not run).

### A20-20 · BUG · P3 · User-facing messages can show framework exception text
- Where: `ViewModels/UserMessages.cs:18`
- Evidence: `if (e is UnauthorizedAccessException or InvalidOperationException or ArgumentException) return e.Message;`
- Why it matters: the rule "our own exceptions carry a user message" holds for the app's throws, but .NET and Microsoft.Data.Sqlite also throw `InvalidOperationException`/`ArgumentException` with technical text (for example "Sequence contains no elements", "Collection was modified; enumeration operation may not execute", "Specified argument was out of the range of valid values. (Parameter 'versionIndex')"), which `Attempt` then shows in a toast or validation line instead of the friendly fallback.
- Direction: derive the app's user-facing errors from one `UserFacingException` (or mark with a `Data` key) and map only those; keep logging all.
- Confidence: low-medium (depends on what the callers throw; not searched).

### A20-21 · BUG · P3 · User editor reads the release pin synchronously in its constructor, outside the load convention
- Where: `ViewModels/UserEditorViewModel.cs:43` (call), `:102-121` (`LoadReleasePin`)
- Evidence: `LoadReleasePin(existing?.UserId);` runs `ReleaseManager.GetReleases()`, `GetPin`, `GetRelease` directly, while `LoadSiteChoices` right above uses `Loading.Run`
- Why it matters: a failed read throws from the dialog constructor (the dialog does not open, the crash handler gets it) instead of showing the `LoadErrorBanner`; the DB read blocks the UI thread. If it failed silently after `_loadedPinReleaseId` was set, saving would not clear a pin it never loaded.
- Direction: load the releases and pin inside the same `Loading.Run` as the site choices and apply them in its callback.
- Confidence: medium.

### A20-22 · CONSISTENCY · P3 · "Write a PDF to temp and show it" is written three ways, with fixed file names and no clean-up
- Where: `ViewModels/UnitTestingViewModel.Reports.cs:41-54`, `ViewModels/UnitDesignsViewModel.cs:136-141`, `ViewModels/ShieldingViewModel.Verifications.cs:83` (outside this slice, for comparison)
- Evidence: `Path.Combine(Path.GetTempPath(), "Olympus", "Reports", report.FileName)` then `File.WriteAllBytesAsync`; Shielding uses `$"shielding-preview-{Guid.NewGuid():N}.pdf"`
- Why it matters: viewing the same report twice reuses one file name; if the document viewer still holds the first copy open, the second write fails ("Could not create the report"). The files hold client report content and stay in `%TEMP%` indefinitely (no delete found in a grep for these paths; clean-up elsewhere not verified).
- Direction: one `TempReportFile.Write(name, bytes)` helper that adds a unique suffix and is purged at startup/exit; use it from all three.
- Confidence: low-medium (viewer file locking not verified).

### A20-23 · CONSISTENCY · P3 · The template-column-with-comparer block exists in four places
- Where: `ViewModels/TrimmedGridColumns.cs:49-62` (`WithItemTemplate`), `ViewModels/GridColumns.cs:66-83` (`WithItemTemplate`, same shape with optional sort), `ViewModels/UnitTestingViewModel.Columns.cs:54-69` (`AddChipColumn`), plus `WithItemTrimmedText`/`WithTrimmedText` in `TrimmedGridColumns.cs:25-82`
- Evidence: each defines a local `Compare` using `string.Compare(..., StringComparison.CurrentCultureIgnoreCase)` and builds `new TemplateColumn<...>(header, new FuncDataTemplate<...>(...), null!, width, new TemplateColumnOptions<...> { CanUserResizeColumn..., CompareAscending = Compare, CompareDescending = (l, r) => Compare(r, l) })`
- Why it matters: two public extension methods with the same name and nearly the same parameters in one namespace (`GridColumns.WithItemTemplate` / `TrimmedGridColumns.WithItemTemplate`) invite picking the wrong one; changing sort behaviour (e.g. culture or null ordering) needs four edits.
- Direction: one private `TemplateColumns.Build<TRow>(header, cell, sortText, width, resizable)` used by all; fold `AddChipColumn` into `FlatTreeDataGridSource` extension.
- Confidence: high.

### A20-24 · BUG · P3 · Replaced unit photo bitmaps are never disposed
- Where: `ViewModels/UnitEditorViewModel.cs:365-369` (`SetPhoto`), `:65` (`ImageService.TryLoad`)
- Evidence: `Photo = bitmap; _photoChanged = true;` - the previous `Bitmap` is dropped, and nothing disposes `Photo` when the dialog closes (`WalkthroughStepDisplay.ShowImage` in the same slice does dispose its old bitmap)
- Why it matters: each photo choice (and the loaded one) keeps decoded pixels until GC finalisation; a few large photos picked while editing is a small but unneeded memory spike.
- Direction: dispose the old `Photo` in `SetPhoto` and the current one after the dialog closes.
- Confidence: low-medium (Avalonia bitmaps have finalisers; the effect is memory only).

### A20-25 · DEAD · P3 · Members used only by tests or by nothing
- Where and evidence (each grepped over `/home/claude/oly/src` with `--include=*.cs --include=*.axaml`, excluding `Tests/`):
  - `TestSessionEditorViewModel.cs:563-595` `ActiveReadings`, `NextReading`, `NextInput`, `FirstEmptyReading()`, `FirstEmptyInput()` (the "keyboard entry" block): no production caller (only `Tests/.../MultiReadingDialogTests.cs`, `RoadmapScreenTests.cs`); the input-level `FirstEmptyReading` is used by `ApplyReadings`.
  - `UnitImagesViewModel.cs:59, 88, 169-181` `ImageSeriesGroup` / `Groups`: only tests read `Groups`; `Views/UnitImagesPanel.axaml:91` binds `Rows`.
  - `UnitImagesViewModel.cs:114` `Load(Units? unit, Sites? site)`: `site` is unused (caller `EquipmentManagerViewModel.UnitSelection.cs:130`).
  - `TestSessionEditorViewModel.Pages.cs:295-302` `PageConflictViewModel.ResolveConflictCommand`: only used as the pass-through for `PageConflictVersion`; the view binds `KeepCommand`.
  - `ViewerPaneViewModel.cs:250` `var header = Series.FrameAt(index).Header;` is assigned and never used.
  - `ViewerPaneViewModel.cs:326` `Math.Max(1, ...)` around the width duplicates the clamp in the `WindowLevel` constructor (`Models/Imaging/WindowLevel.cs:16`).
- Why it matters: dead code with tests that keep it alive; `Groups` builds a second list on every reload.
- Direction: delete (and their tests) or wire the Enter-key navigation if it was meant to exist.
- Confidence: high for the greps (searched `.cs` and `.axaml` outside Tests); medium that no reflection/binding by string uses them.

### A20-26 · SPAGHETTI · P3 · Misleading names hide side effects (`InitWalkthroughImages`, `ReleaseWalkthroughImages`)
- Where: `ViewModels/TestSessionEditorViewModel.cs:755` (`InitWalkthroughImages`), `:769-773` (`ReleaseWalkthroughImages`)
- Evidence: `private void InitWalkthroughImages() => InnerDialog.Register<Olympus_2.Views.DocumentViewerView, DocumentViewerViewModel>();` and `ReleaseWalkthroughImages() { StopPageTimer(); foreach (var entry in Walkthrough) entry.ReleaseImages(); }`
- Why it matters: the first loads nothing (it registers a dialog view, called twice from the two constructors); the second stops the page debounce timer, so `Save()` relies on an image-release method to stop the timer, while `CloseWithoutSaving` calls `StopPageTimer()` itself and then `ReleaseWalkthroughImages()` again (double stop). A future change to image handling can silently leave the timer running after the dialog closes.
- Direction: `RegisterDocumentViewer()` and a single `Close cleanup` method that stops the timer, unregisters the crash saver and releases images; call it from `Save` and `CloseWithoutSaving`.
- Confidence: high.

#### Files with no findings
- `ViewModels/TrimmedGridColumns.cs` (only the duplication in -23)
- `ViewModels/UnitComponentEditorViewModel.cs`
- `ViewModels/UnitReportEditorViewModel.cs`
- `ViewModels/UnitServiceLogViewModel.cs` (only the shared boilerplate in -09)
- `ViewModels/UnitDesignsViewModel.cs` (only -09 and -22)
- `ViewModels/UnitTestingViewModel.Columns.cs` (only -10/-23)
- `ViewModels/ViewModelBase.cs`
- `ViewModels/ViewerContextMenu.cs`
- `ViewModels/ViewerPaneViewModel.Annotations.cs`
- `ViewModels/ViewerPaneViewModel.Saved.cs`
- `ViewModels/ViewerPaneViewModel.Slider.cs`
- `ViewModels/ViewerRibbonLayout.cs`
- `ViewModels/ViewerShortcuts.cs`
- `ViewModels/WeakThemeSubscription.cs`

#### Not covered
- None. All 26 files were read in full. Not verified: `InputPageViewModel` beyond lines 49-69, `UserManager.AddUser`, `ClientAccess.SetSites`, `TestManager.SaveSession`, `LoadState.Run` (read via its test file only).

## A21: `ViewModels/Boards`, `ViewModels/Reporting`, `ViewModels/Simulation/Workspaces`

Slice: 19 files (ViewModels/Boards, ViewModels/Reporting, ViewModels/Simulation/Workspaces). All read in full.

### A21-01 · PERF · P2 · Properties pane reloads its whole form on every draft notification, several times per edit
- Where: `ViewModels/Reporting/BlockPropertiesViewModel.cs:158-163` (OnHostChanged), `:285-309` (Commit), `:223-233` (UpdateWhenProblem); trigger side `ViewModels/Reporting/TemplateDraftViewModel.cs:169-199`
- Evidence: `OnHostChanged` does `var force = e.PropertyName is ...TestChoices or ...SectionChoices; Reload(force);` for EVERY property name; `Commit` ends with `Message = string.Empty; Reload(); return true;`; `Reload` always ends in `UpdateWhenProblem()` which runs `FormulaValidator.ValidateBlockWhen(_when)`.
- Why it matters: one applied edit makes the draft raise IsDirty, CanUndo, (SelectedBlockId), HasErrors and Layout (`Core.Edited`, `SelectedBlockId = id`, `Revalidate`, `OnPropertyChanged(Layout)`), plus `EditProblem`/`SaveError` on other paths; each reaches `Reload`, and `Commit` adds one more. That is 5-6 reloads per edit, each re-finding the block, allocating `PageSource` JSON, refreshing every field (pickers rebuild `PickerOptionViewModel` lists) and re-parsing the block's `when` formula. The palette (`BlockPaletteViewModel.OnHostChanged`) and the preview (`ReportPreviewViewModel.OnHostChanged`) already filter by property name; this pane is the odd one out. Intermediate reloads also run against a half-updated host (e.g. `_layout` replaced but `SelectedBlockId` not yet cleared).
- Direction: in `OnHostChanged` react only to `Layout`, `SelectedBlockId`, `TestChoices`, `SectionChoices` (and CanEdit for the property), and drop the explicit `Reload()` at the end of `Commit` (the host's Layout notification already reloads). Run `UpdateWhenProblem` only when `_when` changes.
- Confidence: high for the call pattern (traced); medium for the exact count (did not run it; depends on `DraftEditorViewModel` raising IsDirty/CanUndo only when they flip).

### A21-02 · PERF · P2 · Pipeline canvas refreshes all nodes on every setup property change and parses the run fingerprint JSON three times per refresh
- Where: `ViewModels/Simulation/Workspaces/PipelineWorkspaceViewModel.cs:158` (OnSetupChanged), `:169-178` (Refresh), `:196-200` and `:206-212` (RunValues)
- Evidence: `private void OnSetupChanged(object? sender, PropertyChangedEventArgs e) => Refresh();` and `PipelineStage.Primary => RunValues().PrimaryText, ... RunValues().ScatterText(...), ... RunValues().NoiseText` where `RunValues()` calls `PipelineRunValues.FromFingerprint(Study.StoredFingerprintJson)` (a `JsonDocument.Parse`, verified in `PipelineRunValues.cs:59-64`) when the study is Complete.
- Why it matters: `Study.Setup` raises a change for every field (kV, mAs, kernel, sliders). Each one recomputes all eight nodes; for a Complete study that is three JSON parses plus `RecipeParts.FirstOrDefault` scans per notification; `JobPercent` changes also call `Refresh` while a job runs.
- Direction: compute `RunValues()` once per `Refresh` and pass it to `KeyValueOf`; filter `OnSetupChanged` to the properties the key values read (or coalesce on the dispatcher); cache the parsed fingerprint by the JSON string.
- Confidence: high for the repeated parse; medium for how often Setup raises changes (did not read StudySetupViewModel in full).

### A21-03 · BUG · P2 · Approving a task has no access check in the repository; the page's `IsAdmin` test is the only guard
- Where: `ViewModels/Boards/BoardsViewModel.cs:366-372`; `Models/CalendarTaskRepository.cs:486-505` (not in slice); other caller `ViewModels/DashboardViewModel.cs:655`
- Evidence: `if (!IsAdmin || card?.Tag is not CalendarTask task) return; ... CalendarTaskRepository.Approve(task.Id, CurrentUserId)`. `Approve(int taskId, int adminUserId)` takes an id, not a `User`, and its body has no `ClientAccess`/administrator check, unlike `MoveTask`/`SetSchedule` (take `User actor`) and `SaveDraft` (`EnsureAdministrator`). The comment on `ConfirmDelete` says "the repository checks again" for delete.
- Why it matters: approval is the sign-off on a physicist's work. Any caller that skips the view-model check (a second view, a future command, a sync path) can approve as a non-admin, and the audit entry then names whatever id was passed. Also a signed-out session gives `CurrentUserId = -1`, which `Approve` would store as `ApprovedByUserID`.
- Direction: change the signature to `Approve(int taskId, User actor)` with `ClientAccess.EnsureAdministrator(...)` inside, like the other board writes.
- Confidence: medium. Traced both callers; did not check whether the UI can ever expose Approve to a non-admin (TaskCards only offers it to administrators).
- **Verification:** REFUTED, severity P3. It is true that `Models/CalendarTaskRepository.cs:486-507` `Approve(int taskId, int adminUserId)` has no `ClientAccess` check, unlike other board writes. But both production callers gate on admin: `ViewModels/Boards/BoardsViewModel.cs:368` (`if (!IsAdmin ...) return;`, IsAdmin = `CurrentUser.IsAdministrator`, :75) and `ViewModels/DashboardViewModel.cs:651` (`CanApproveSelectedTask` = `IsAdmin && ...`, :422-423). No other caller exists (grep `.Approve(` outside Tests/, SyncService included). Signed out, `CurrentUser` is `new User()` whose `AccessLevel` is null, so `IsAdministrator` (`Models/User.cs:34`, Administrator = 0) is false and `-1` can never reach `Approve`. **Correction:** the claim that "the audit entry then names whatever id was passed" is wrong: `AuditTrail.Record` (Models/Audit/AuditTrail.cs:77-87) writes `CurrentUserName` from the session, not `adminUserId`; only `ApprovedByUserID` would carry the passed id. Adding `EnsureAdministrator` inside `Approve` is still a reasonable hardening (P3).

### A21-04 · BUG · P3 · "Approved" toast is shown even when nothing was approved
- Where: `ViewModels/Boards/BoardsViewModel.cs:369-370`
- Evidence: `if (!Try("Boards", () => CalendarTaskRepository.Approve(task.Id, CurrentUserId), ...)) return; NotifyUser("Boards", $"Approved. It stays in Done for ...");`
- Why it matters: `Approve` only updates `WHERE IsCompleted = 1 AND IsApproved = 0` and returns "is finished", not "was approved by me". If another user moved the card back to In progress (reopen) or approved it first, zero rows change, the VM still toasts success and reloads. (The Dashboard caller uses the return value.)
- Direction: have the repository return a result (approved / already approved / not completed) and toast the refusal.
- Confidence: medium (read the SQL; did not run a two-user case).

### A21-05 · BUG · P3 · The designer's refusal message is never cleared
- Where: `ViewModels/Reporting/ReportDesignerViewModel.cs:80` (Message), `:127` (AddPage); `ViewModels/Reporting/ReportTemplatesViewModel.cs:226` (ApplyBlockEdit); `Views/ReportTemplatesView.axaml.cs:49` (OnEditRefused); bound at `Views/ReportTemplatesView.axaml:193-194`
- Evidence: the only writes are `designer.Message = problem` / `Message = edit.Problem`; grep of `ViewModels/Reporting/*.cs` and `Views/ReportTemplatesView.axaml*` finds no `Message = string.Empty` for the designer (the properties pane and palette each clear their own).
- Why it matters: after one refused edit ("A page break can't be placed in the header") the red error line stays on screen through later successful edits, selections and undo until the designer is replaced by selecting another version.
- Direction: clear `Message` in `ReportDesignerViewModel.OnDraftChanged` on `Layout`/`SelectedBlockId` changes (and at the start of `AddPage`).
- Confidence: medium (searched the slice and the page code-behind only).

### A21-06 · CONSISTENCY · P3 · Publish paths catch a fixed list of exception types instead of `Attempt`/`Try`
- Where: `ViewModels/Reporting/PublishTemplateViewModel.cs:122-147` (Publish), `ViewModels/Reporting/ReportTemplatesViewModel.cs:273-292` (opening the dialog)
- Evidence: `catch (TemplateLifecycleException ...) ... catch (UnauthorizedAccessException ...) ... catch (System.Data.Common.DbException ...)`; the page does the same with `ArgumentException`, `TemplateLifecycleException`, `DbException`.
- Why it matters: house convention is that commands that write go through `Try`/`Attempt`, which log and show `UserMessages.For`. Any other exception from `ReportTemplateManager.Publish` or from the dialog constructor (`IOException` from the image store, `JsonException`/`InvalidOperationException` from layout/suite reads, `SqliteException` that is not a `DbException` subclass in a given path) escapes the RelayCommand. `ReportTemplatesViewModel.LoadDesigner` and `TemplateDraftViewModel` already use `Attempt` for the same kind of work.
- Direction: wrap both in `Attempt`, keep the lifecycle/unauthorized messages by letting `UserMessages.For` map them.
- Confidence: low-medium. Did not enumerate what `Publish` can throw, nor how the app's global handler treats an escaped exception.

### A21-07 · BUG · P3 · Re-opening an archived task reopens its closed board first and does not undo that when the move fails
- Where: `ViewModels/Boards/BoardsViewModel.cs:566-598`
- Evidence: `if (board is { IsClosed: true } closed && !Try(... SetClosed(closed.Id, false, ...))) return;` ... then `if (column is null) { NotifyUser("... has no To do column"); return; }` and `MoveTask` refusal `return`s.
- Why it matters: two separate writes without a transaction. If the board has no To do column, or `MoveTask` refuses/fails, the board stays reopened (visible again with its tab) while the task is still archived and the toast says the task could not be re-opened. The comment promises "a hidden board must hold nothing open", the reverse state is left behind. `Reload()` is also skipped on those paths, so the tab does not appear until the next reload.
- Direction: check the To do column before `SetClosed`; reopen the board only after `MoveTask` succeeds (or do both in one manager call/transaction); reload tabs after the board changed.
- Confidence: medium. Did not verify whether `ValidateColumns` guarantees a To do column (which would make the first path unreachable).

### A21-08 · CONSISTENCY · P3 · Card move and task-editor logic duplicated between the Boards page and the unit Tasks tab
- Where: `ViewModels/Boards/UnitTasksViewModel.cs:106-128` vs `ViewModels/Boards/BoardsViewModel.cs:330-363`; `UnitTasksViewModel.cs:150-162` vs `BoardsViewModel.cs:443-460`; `CurrentUser` getter at `UnitTasksViewModel.cs:29`, `BoardEditorViewModel.cs:50`, `BoardsViewModel.cs:72`
- Evidence: both `MoveCard`s do `TaskCards.TargetColumnId` -> "has no {column.Name} column" toast -> `Try(... MoveTask(task.Id, columnId, ..., CurrentUser) ...)` -> `result is not { Moved: true }` -> toast `result?.Refusal ?? "The task could not be moved."`; both `OpenEditor`s build a `TaskEditorViewModel`, `CreateDialog(editor).Dismissible().WithSuccessCallback(...)`. `private static User CurrentUser => GlobalConfig.currentUser ?? new User();` is repeated (5 times repo-wide).
- Why it matters: the refusal sentences and the "same stage" rule already differ slightly (Boards treats same-type drops on My tasks as no-ops via `column.Tag is BoardColumnType`; the unit tab compares ids only), so a rule change must be made twice.
- Direction: one `TaskMoves.TryMove(task, column, index, boards, user, notify)` next to `TaskCards.TargetColumnId`, returning moved/not; one `CurrentUser` accessor (e.g. on `ViewModelBase` or `GlobalConfig`).
- Confidence: high that it is duplicated; not a bug today.

### A21-09 · CONSISTENCY · P3 · Plain `ObservableCollection` cleared and refilled item by item where `BulkObservableCollection.ReplaceAll` is the convention
- Where: `ViewModels/Reporting/TemplateDraftViewModel.cs:107,249-251` (Problems); `ViewModels/Reporting/ReportPreviewViewModel.cs:109,223-224` (Sessions); `ViewModels/Reporting/TemplateListViewModel.cs:142,145,207-208,251-261` (Templates, Versions, Rows)
- Evidence: `Problems.Clear(); foreach (...) Problems.Add(p);` (twice, errors then warnings); `Templates.Clear(); foreach (var t in ...) Templates.Add(t);`; `Versions.Add(row); Rows.Add(row);`.
- Why it matters: each Add is its own CollectionChanged. In `TemplateListViewModel` every Add on `Templates`/`Versions` runs the handlers at `:110-120` that raise 2-3 PropertyChanged each, and `Problems` is rebuilt on every edit (`Revalidate`), so the list control re-renders N+1 times per edit.
- Direction: `BulkObservableCollection<T>` + `ReplaceAll` for these (the count handlers can then react to `Reset`).
- Confidence: high (verified `ReplaceAll` implementation).

### A21-10 · PERF · P3 · Release-usage count queries once per release on every version-list load
- Where: `ViewModels/Reporting/TemplateListViewModel.cs:255` and `:265-287` (CountReleaseUse)
- Evidence: `foreach (var release in ReleaseManager.GetReleases()) { var ids = ReleaseManager.GetItems(release.Id)... }`; `GetItems` is `SELECT ... FROM ReleaseItems WHERE ReleaseID = $r` (`Models/Testing/Suites/ReleaseManager.cs:74`) and opens its own connection.
- Why it matters: N+1 on the UI thread, repeated on every template selection and every `Reload` once the template has a non-draft version.
- Direction: one query `SELECT TemplateVersionID, COUNT(DISTINCT ReleaseID) ... GROUP BY TemplateVersionID` (plus a count for items with NULL template version) in `ReleaseManager`.
- Confidence: high for the pattern; the release count is probably small.

### A21-11 · CONSISTENCY · P3 · The template image folder literal is repeated and a new image store is built per use
- Where: `ViewModels/Reporting/TemplateDraftViewModel.cs:23`, `ViewModels/Reporting/BlockPropertiesViewModel.cs:151`, `ViewModels/Reporting/PublishTemplateViewModel.cs:49` (also `Models/Reporting/ReportTemplateManager.cs:112`, `Services/Reporting/ReportContextBuilder.cs:34`, grep of the repo)
- Evidence: `new ContentImageStore("ReportTemplates/images")` in each, while `TemplateExchange.ImageFolder = "ReportTemplates/images"` exists (`Models/Reporting/TemplateExchange.cs:75`).
- Why it matters: renaming the folder in one place silently splits where pictures are written and where they are checked (validation would report every picture missing). The designer holds two stores (draft and pane) for one folder.
- Direction: one shared `ReportTemplateImages.Store` built from `TemplateExchange.ImageFolder`, injected into the draft and the pane (the pane already takes an optional store).
- Confidence: high.

### A21-12 · DEAD · P3 · `TemplateDraftViewModel.EditProblem` is written but never shown
- Where: `ViewModels/Reporting/TemplateDraftViewModel.cs:113,174,179,182`
- Evidence: `[ObservableProperty] private string _editProblem` is assigned in `Apply`; `grep -rn EditProblem` over `*.cs`/`*.axaml` finds it only in this file and in `Tests/.../TemplateDraftTests.cs:429,436`.
- Why it matters: when `Apply` refuses (read-only draft, problem edit from the canvas) no UI reads the reason; each caller reports its own message instead. It also raises a PropertyChanged that makes the properties pane reload (see -01).
- Direction: remove it (and its test assertions) or bind it in place of the callers' own messages.
- Confidence: high (grep over the whole repo as stated).

### A21-13 · DEAD · P3 · `ReportDesignerViewModel.PageCount` has no consumer
- Where: `ViewModels/Reporting/ReportDesignerViewModel.cs:120` and `:177`
- Evidence: `public int PageCount => BodySheets.Split(Draft.Layout.Body).Count;` plus `OnPropertyChanged(nameof(PageCount))` on every Layout change; grep for `PageCount` in `*.axaml` and `Controls/` finds nothing that binds the designer's property (only unrelated `PreviewPageCount`, `PageMap.PageCount`).
- Why it matters: re-splits the whole body into sheets on any read and notifies on every edit for nothing.
- Direction: delete, or bind it where the canvas shows "page n of m".
- Confidence: medium-high (grep of axaml and Controls; did not inspect reflection-style bindings).

### A21-14 · DEAD · P3 · `TemplateDraftViewModel.Apply(edit, field)` never receives a field, so Undo coalescing is unused
- Where: `ViewModels/Reporting/TemplateDraftViewModel.cs:160,169-193`; interface `ILayoutHost.Apply(LayoutEdit)` has no field
- Evidence: `public bool Apply(LayoutEdit edit) => Apply(edit, null);` and `Core.Edited(field)`; grep for two-argument `Apply(` calls in non-test code finds none (callers: `BlockPropertiesViewModel.cs:300`, `ReportDesignerViewModel.cs:125`, `ReportTemplatesViewModel.cs:227`, `Controls/BlockCanvas.Input.cs:110`).
- Why it matters: `DraftEditorViewModel` merges same-field edits within one second into one undo step, but nothing uses it, so e.g. toggling or retyping one property creates several Undo entries and the doc comment promises behaviour that never happens.
- Direction: either pass a field key from `BlockPropertiesViewModel.CommitField` (e.g. "blockId:propName") through the host interface, or drop the parameter.
- Confidence: high for "never passed" (repo grep); whether coalescing is wanted is a product call.

### A21-15 · CONSISTENCY · P3 · `ResolveSuite` repeats the same catch block four times
- Where: `ViewModels/Reporting/TemplateDraftViewModel.cs:137-156`
- Evidence: four `catch (X e) { LogService.Warn("The suite of a report template's scope could not be resolved", e); return null; }` blocks for DbException, JsonException, InvalidOperationException, ArgumentException.
- Direction: one `catch (Exception e) when (e is DbException or JsonException or InvalidOperationException or ArgumentException)`.
- Confidence: high.

### A21-16 · CONSISTENCY · P3 · The same template problem is formatted four different ways
- Where: `ViewModels/Reporting/PublishTemplateViewModel.cs:43` (`{Code} {Path}: {Message}`), `:52` (`{Code}: {Message}` or `{Code} {BlockId}: {Message}`), `:128` (`{Code} {Message}`); `ViewModels/Reporting/ReportDesignerViewModel.cs:210` (`{BlockId}: {Message}`, no code)
- Why it matters: the dialog lists a problem as "R603 b4: ..." but the failure sentence after a refused publish drops the block id, and the designer's tooltip drops the code, so users cannot match one message to the other.
- Direction: one `ProblemText(TemplateProblem)` helper (or a method on `TemplateProblem`) used by all.
- Confidence: high.

### A21-17 · PERF · P3 · Synchronous database reads on the UI thread when opening the designer, the publish dialog and the preview
- Where: `ViewModels/Reporting/TemplateDraftViewModel.cs:38-39,54`; `PublishTemplateViewModel.cs:32-33,48,60`; `ReportPreviewViewModel.cs:105,212-226` (ListCompleteSessions) and `:454-461` (BuildContextFor, documented as UI thread); `TemplateListViewModel.cs:208,254` and `ReportTemplatesViewModel.cs:52` (page constructor)
- Evidence: constructors call `ReportTemplateManager.GetVersion/GetTemplate/GetVersions`, `SuiteManager`/`SuiteResolver` (full suite JSON parse), `Db.Query(...LIMIT 200...)` and `TestManager.GetSession`/`EquipmentManager.GetUnit` directly; selecting a session in the preview also builds a report context for the facts.
- Why it matters: house convention is `Loading.Run(what, read, apply)` for page and tab loads; these block the UI (and show no load/retry banner) on a slow or locked database.
- Direction: load through `Loading.Run`, or at least move `ResolveSuite` and the session list off the UI thread.
- Confidence: low (several are deliberate and documented as UI-thread so tests are simple; did not measure).

### A21-18 · BUG · P3 · After a refused save the designer and the version list can disagree
- Where: `ViewModels/Reporting/ReportTemplatesViewModel.cs:121-141` (LoadDesigner), `:74` (OpenState)
- Evidence: `var back = List.Versions.FirstOrDefault(v => v.Version.Id == open.Draft.VersionId); if (back is not null) { ...restore selection... } return;`
- Why it matters: if the user picks another template while the open draft cannot be saved, `OnSelectedTemplateChanged` has already replaced `Versions`, so `back` is null; the designer keeps showing the old template's draft while the list highlights a version of the new template and `OpenState` (read from `List.SelectedVersion`) reports that other version's state for the old draft.
- Direction: also restore `SelectedTemplate` (or store the open draft's row and select via template id), and take `OpenState` from the designer's draft.
- Confidence: low (traced from the code only; needs a failing save to reach).

### A21-19 · BUG · P3 · Template import reads the database and parses the file outside `Try`
- Where: `ViewModels/Reporting/TemplateListViewModel.cs:377-423`, notably `:392` (`TemplateExchange.Read`), `:399` (`GetTemplateByName`/`GetVersions`), `:406` (`ImagesOf`)
- Evidence: only the writes (`StoreImportedImages`, `ImportDraft`) are inside `Try(...)`; the lookups before them are plain calls inside an `[RelayCommand] async Task`.
- Why it matters: a database error (locked file) or an unexpected exception in the parser surfaces as an unhandled exception from an async command instead of the "Report Templates" failure toast/message.
- Direction: run the whole body in `TryAsync`, or move the pre-checks into the existing `Try` blocks.
- Confidence: low-medium (did not read `TemplateExchange.Read` to see whether it never throws).

### A21-20 · BUG · P3 · A failed stage-preview draw is never retried for the same study
- Where: `ViewModels/Simulation/Workspaces/PipelineWorkspaceViewModel.cs:228`, `:237-241`
- Evidence: `_previewKey = key;` is assigned before the awaits; `StartPreviews` is `_ = AttemptAsync(LoadPreviewsAsync, ...)`, which swallows a thrown exception after logging.
- Why it matters: after one failure (file locked, cache miss throwing) the key matches on every later call, so the previews stay blank until the study, state or default reconstruction changes; the user only sees the toast-less log entry.
- Direction: set `_previewKey` after the loop completes (or reset it in a catch), and show the `AttemptAsync` message.
- Confidence: medium (did not read `SimulationThumbnails.StagePreviewAsync` to see if it throws).

### A21-21 · DEAD · P3 · `UnitTasksViewModel.SetUnit` forgets the load state twice
- Where: `ViewModels/Boards/UnitTasksViewModel.cs:67-75`
- Evidence: `if (_tasksUnitId != unitId) { ...; Loading.Forget(What); }` then `if (unitId is null) Loading.Forget(What);`
- Why it matters: when the selection goes from a unit to none, `Forget` runs twice; the second call is redundant (and when the id did not change and is null it is the only call, which is the real case for it).
- Direction: drop the first call's duplicate or merge the two conditions.
- Confidence: high (trivial).

#### Files with no findings
- `ViewModels/Boards/BoardEditorViewModel.cs`
- `ViewModels/Boards/BoardViewModel.cs`
- `ViewModels/Boards/TaskCards.cs`
- `ViewModels/Reporting/BlockPaletteViewModel.cs`
- `ViewModels/Reporting/ILayoutHost.cs`
- `ViewModels/Reporting/PropertyFieldViewModel.cs`
- `ViewModels/Reporting/SheetZoom.cs`
- `ViewModels/Simulation/Workspaces/RibbonWorkspaceViewModel.cs`
- `ViewModels/Simulation/Workspaces/WorkspaceViewModel.cs`

#### Not covered
(none)

## A22: `ViewModels/Designer`

### A22-01 · BUG · P2 · SaveToLibrary ignores a failed Flush, then drops the unsaved library edit
- Where: `ViewModels/Designer/LibraryViewModel.cs:335` (+ `:359-360`, `:222-229`)
- Evidence: `Flush();` (result ignored) ... `_all = loaded; _editingEntry = null; Rebuild(id);`
- Why it matters: Refresh/RenameSelected-style paths guard on Flush, but SaveToLibrary does not. If the pending library edit could not be saved (DB error, non-admin), `_editingEntry` is cleared and Rebuild selects the new entry; `SelectionChanged` then sees `_editingEntry == null`, so its own Flush returns true (nothing to save) and a new editor replaces the old one: the unsaved edit is silently lost, and `_dirty` stays true (stale) so later `HasUnsavedChanges` is wrong. Same ignored-Flush pattern in `AddToSuite` (`:377`) and `RenameSelected` (`:417`, there Refresh re-checks, so safe).
- Direction: `if (!Flush()) { WarnUnsaved(); return null; }` like Refresh, or reset `_dirty` only when the edit is really discarded.
- Confidence: medium (traced statically; Attempt semantics read from usage, not its source).
- **Verification:** CONFIRMED, severity P2. `ViewModels/Designer/LibraryViewModel.cs:335` calls `Flush()` and ignores the result. `Flush` (:258-272) returns false and leaves `_dirty = true` when `TestLibrary.Update` throws. SaveToLibrary then saves the new entry, sets `_editingEntry = null` (:360) and calls `Rebuild(id)`, whose `SelectionChanged` (:220-238) sees `_editingEntry == null`, so its `Flush` returns true at :261 and a new `TestEditorViewModel` replaces the unsaved editor. The success `Notice` (:363) also overwrites the Flush error text, so the user gets no warning, and `_dirty`/`HasUnsavedChanges` stays true for an edit that no longer exists. **Correction:** "non-admin" is not a real trigger (Save fails too and returns before the selection is cleared). In `AddToSuite` (:377) the ignored Flush does not lose the edit (`_editingEntry` is kept and still dirty), so only the warning is missing. Fix as proposed: `if (!Flush()) { WarnUnsaved(); return null; }`.

### A22-02 · BUG · P3 · LibraryViewModel.Dispose leaves the current Editor (timers) alive
- Where: `ViewModels/Designer/LibraryViewModel.cs:316-322` (+ `:74`)
- Evidence: `Dispose()` flushes and unsubscribes `_timer.Tick` only; `Editor` is disposed only in `OnEditorChanging`. `TestEditorViewModel.Dispose` (TestEditorViewModel.cs:145) is what stops `ProblemsTimer`/`_previewTimer` and releases preview images.
- Why it matters: leaving the Test Suites page with a library test selected leaves the editor's problems/preview dispatcher timers ticking and bitmaps held after the page is gone (grepped `Library.Editor` and `Library.Dispose`: only `TestSuitesViewModel.Dispose:295` calls it, nothing disposes the editor).
- Direction: `Editor = null` (triggers OnEditorChanging) or `Editor?.Dispose()` at the end of `Dispose`.
- Confidence: medium (did not verify whether the page's Unloaded path disposes it elsewhere).

### A22-03 · PERF · P3 · InputPagesCard validates the whole suite twice per Refresh and re-runs read analysis in commands
- Where: `ViewModels/Designer/InputPagesCardViewModel.cs:111-129,186-204,213-218,233-238`
- Evidence: `Refresh()` sets `SelectedPage` (fires `OnSelectedPageChanged` -> `NotifyDetail` -> `SuiteValidator.Validate(_definition)`) and then calls `NotifyDetail()` again; `Readers()` re-runs `PageReadAnalysis.Analyze` although `Rows[].Readers` already holds the result.
- Why it matters: each Add/Duplicate/Remove/Make* triggers two full-suite validations plus a third when `Editor` changes; for a large suite this is noticeable UI-thread work. `Pages`/`Rows` are plain `ObservableCollection` cleared and refilled item by item (convention is `BulkObservableCollection.ReplaceAll`), producing one change notification per row.
- Direction: validate only once per refresh (skip NotifyDetail in OnSelectedPageChanged while refreshing), use `SelectedRow.Readers`, and switch Pages/Rows to `BulkObservableCollection`.
- Confidence: medium.

### A22-04 · DEAD · P3 · ManufacturerNoteRow suggestion API is unused in production; "All models" is defined twice
- Where: `ViewModels/Designer/ManufacturerNoteRowViewModel.cs:16,20,97-100,115-123,49,54` vs `ViewModels/Designer/MakeModelChoices.cs:16`
- Evidence: `MakeSuggestions`, `ModelSuggestions`, `_modelSuggestions`, `BuildModelSuggestions()`; `AllModelsText = "All models"` next to `MakeModelChoices.AllModels = "All models"`.
- Why it matters: `WalkthroughOverviewPanel.axaml:174-176` binds only `MakeChoices`/`ModelChoices`. I grepped the repo (`MakeSuggestions\|ModelSuggestions`): only the row itself and two test files use them, so the old suggestion path (and `WalkthroughEditorContext.KnownMakes/ModelsForMake` feeding it) is a second, superseded way to list makes and models, rebuilt on every Make edit. Two constants for the same sentinel can drift.
- Direction: delete the suggestion members (and their context inputs if nothing else needs them), and use `MakeModelChoices.AllModels` in the row.
- Confidence: medium (tests reference the dead members; did not read WalkthroughEditorViewModel beyond grep).

### A22-05 · BUG · P3 · Suggest From Pattern accepts a hand-typed test id that the validator will reject
- Where: `ViewModels/Designer/NewTestPatternViewModel.cs:258-334,343-344`
- Evidence: `TryBuildOptions` validates `InputId`/`SecondInputId` with `IdPattern` but never `TestId`; `Create()` uses `TestId.Trim()` as `baseId` unchanged.
- Why it matters: typing e.g. "My test" or "1abc" in the id box lets Create succeed and add a test whose id breaks `SuiteValidator.TestIdPattern` (`^[a-z][A-Za-z0-9]*$`, SuiteValidator.cs:135), so the new test arrives with an error. The automatically derived id is always valid.
- Direction: validate `TestId` (when manual) in `TryBuildOptions` with the validator's pattern and report it through `ValidationMessage`.
- Confidence: medium (confirmed `TestPatterns.Create` uses `options.Id.Trim()` as-is, TestPatterns.cs:132).

### A22-06 · PERF · P3 · Outline regroups the whole suite several times per edit and rebuilds Find rows even when that tab is hidden
- Where: `ViewModels/Designer/OutlineViewModel.cs:287,313-335,372-390,392-401,588-599`
- Evidence: `RebuildIfChanged()` runs `BuildSections()` (-> `Groups()`, O(tests x groups) via `FirstOrDefault`, plus allocating section view models) and `KeyOf(...)` string join on every test edit; `Rebuild()` then also calls `RebuildFindRows()` (another `Groups()` and a `FindTestRow` per test) and `GroupCount`/`CountText` call `Groups()` again.
- Why it matters: the doc says the test editor calls `RebuildIfChanged` after every edit; for a suite with hundreds of tests each keystroke allocates all section rows, a joined key string and group lists. No visible bug, only avoidable UI-thread work.
- Direction: compute the key from the definition without building view models, group with a dictionary, and cache `GroupCount`; rebuild Find rows lazily when the Find tab is shown.
- Confidence: medium (did not measure; did not read the caller to confirm frequency).

### A22-07 · CONSISTENCY · P3 · Two different "shared page" sets are passed to TestPageCopier.Copy
- Where: `ViewModels/Designer/OutlineViewModel.cs:494-496` vs `ViewModels/Designer/LibraryViewModel.cs:340-342`
- Evidence: Outline: `var shared = _definition.Pages.Where(p => !owned.Contains(p)).ToList();` Library: `def.Pages.Where(p => string.IsNullOrWhiteSpace(p.Test)).ToList();`
- Why it matters: Duplicate hands every page the test does not own (including pages owned by other tests) as "shared read" candidates; Save To Library only truly shared pages. A test that reads another test's owned page (itself a validator error, F221) is silently given an owned copy by Duplicate but not by Save To Library. The same intent is written twice with different predicates.
- Direction: one helper (for example `PageGuard.SharedPages(def)` or a `TestPageCopier.CopyFromDefinition(test, def)` overload) used by both.
- Confidence: medium.
- Also (same file, `OutlineViewModel.cs:121-127` vs `:561-575`): commands are built by hand in the constructor for some and by `[RelayCommand]` for Duplicate/Remove.

### A22-08 · PERF · P2 · Every page-editor keystroke runs a full-suite validation on the UI thread, bypassing the editor's own 300 ms debounce
- Where: `ViewModels/Designer/PageEditorViewModel.cs:317-325` (+ `InputPagesCardViewModel.cs:258` and `:220-227,111-129`)
- Evidence: `Edited()` calls `_changed?.Invoke()` and `ComputeUsedBy()` before arming the timer; InputPagesCard passes `() => Write(id, item.Page)`; `Write` -> `Refresh()` -> `SelectedPage` set + `NotifyDetail()` -> `SuiteValidator.Validate(_definition)`.
- Why it matters: PageEditorViewModel debounces its Problems/preview by 300 ms precisely because validation is costly, but the `changed` callback it fires on every Label/Unit/Formula edit makes the hosting card re-run `SuiteValidator.Validate` for the whole suite (twice, see -03) plus `PageReadAnalysis` (also in `ComputeUsedBy`, then again in `RefreshAll`), synchronously, per keystroke. On a suite with many tests typing in a page cell label can stutter.
- Direction: let the card's `Write` callback skip `Refresh`/`NotifyDetail` while an editor is open (refresh on editor close or after the debounce), and compute `UsedBy` only inside `RefreshAll`.
- Confidence: medium (traced the call chain; did not read `IPageScope.Write` implementations or measure).

### A22-09 · DEAD · P3 · The id-rename path of PageEditorViewModel.Rename is unreachable from the UI
- Where: `ViewModels/Designer/PageEditorViewModel.cs:251-298`, `IdPattern` `:39`, `PageIdTaken` `:429`, `RewriteDraft` `:477-496`, `RewriteColumnLocals` `:499-505`
- Evidence: the only non-test callers are `Views/Designer/PageEditorView.axaml.cs:24` (`Rename(null, null, null, text)`) and `:39` (`Rename(null, cell.Id, null, box.Text)`): `newId` is always null.
- Why it matters: roughly 120 lines (id validation, locked-id refusal, formula rewriting across tests/layers/pages) run only under tests, while the view shows "This id is in a published version, so it cannot change." for ids that have no edit box at all. Dead code that still has to be kept correct, and the lock hint misleads.
- Direction: either expose id editing in the UI or delete the `newId` branch and its helpers (keep `IsLocked` if the hint stays).
- Confidence: medium (grepped `\bRename(` over all .cs/.axaml outside Tests: no other callers; a table/column id edit could exist in a view I did not open).

### A22-10 · BUG · P2 · Calculated-column editor validates formulas without constants, other pages or unit attributes (false errors)
- Where: `ViewModels/Designer/PageTableEditorViewModel.cs:474-475` (+ `PageColumnEditorViewModel.cs:97-115,118-125`)
- Evidence: `new(column, Model, _owner.Page, publishedColumn: ..., changed: _owner.Edited)` - `pages`, `constants`, `tests` and `unitAttributes` stay null, so `FormulaContext` is built with `Array.Empty` constants, only this page, an empty tests/unit-attribute map.
- Why it matters: `FormulaValidator` allows `{const.x}`, `{unit.x}` and `{data.otherPage...}` in page-column formulas (FormulaValidator.cs:471) but reports F201 "Unknown variable" when the id is not in `ConstantIds` (:517). A calculated column that uses a suite constant therefore shows a red error under the formula (`FormulaProblemText`, PageEditorView.axaml:206) and in the Edit Formula dialog, while `PageEditorViewModel.RefreshProblems` (full-definition validation) finds nothing wrong. `PageColumnEditorViewModel`'s optional callbacks are only ever supplied by tests (grepped `PageColumnEditorViewModel(`: single production call site).
- Direction: build one `ValidationContext` factory in `PageEditorViewModel` (it already has `CellFormulaContext()` fed from the definition) and use it for columns too, with constants, pages, tests and unit attributes of `PageEditorContext.Modality`; pass it to `MakeColumn`.
- Confidence: medium-high (traced; did not run the app, unit-attribute behaviour with empty map not verified).
- **Verification:** CONFIRMED, severity P2. the only production construction is `ViewModels/Designer/PageTableEditorViewModel.cs:474-475` `new(column, Model, _owner.Page, publishedColumn: ..., changed: _owner.Edited)`, so `pages`, `constants`, `tests`, `unitAttributes` are null (ctor `PageColumnEditorViewModel.cs:31-39`). `FormulaContext` (:97-115) then uses only this page, no constant ids and an empty unit-attribute map. `FormulaValidator.cs:516-521` reports F201 for any non-built-in `{const.x}` not in `ConstantIds`, and :535-538 reports UnknownUnitAttribute for any `{unit.x}` when the map is empty. The full-draft check (`FormulaValidator.cs:767-768`, used by `PageEditorViewModel.RefreshProblems` :328-337) passes the definition's constants. The cell editor gets them through `PageEditorViewModel.CellFormulaContext()` (:151-160), which shows that leaving the column out was an oversight. **Correction:** the false errors are in the editor UI only; publishing/validation is unaffected, so this does not produce a wrong regulated result. I did not find a separate column "Edit Formula" dialog wired to this context, so that part of the claim is unverified. Note `CellFormulaContext` also passes no unit attributes or tests, so a shared factory should add those for both.

### A22-11 · BUG · P2 · Column formula error text is never refreshed after an edit
- Where: `ViewModels/Designer/PageColumnEditorViewModel.cs:90-94,118-125,337-340`
- Evidence: the `Formula` setter calls `Raise(nameof(Formula))` and `OnPropertyChanged(nameof(FormulaContext))`; `Raise` raises only the property, `BaseValueText` and `Notice`. `FormulaProblemText` is bound at PageEditorView.axaml:206 but nothing raises it (the cell editor's `Changed` does: PageCellEditorViewModel.cs:166).
- Why it matters: after typing or applying a formula in a calculated column the red message under it keeps the text it had when the card was first shown (a fixed formula keeps its error, a broken one shows none) until the card is rebuilt.
- Direction: raise `FormulaProblemText` in the `Formula` setter (as the cell editor does), and when the context changes.
- Confidence: medium (relied on the axaml binding; did not check whether `FormulaEditor` re-reads the text on its own).
- **Verification:** CONFIRMED, severity P3. `PageColumnEditorViewModel.cs:90-94`: the `Formula` setter raises `Formula` (through `Raise`, :337-340: the property, `BaseValueText`, `Notice`, `_changed`) and `FormulaContext`, never `FormulaProblemText` (:118-125). The only raise of `FormulaProblemText` is in the cell editor (`PageCellEditorViewModel.cs:166`). The owner's `Edited()` (`PageEditorViewModel.cs:317-324`) raises `string.Empty` on the page VM only, and `SetProblems`/`SetValidationProblems` (`PageTableEditorViewModel.cs:421-433`, `PageColumnEditorViewModel.cs:224-229`) raise only `HasValidationProblems`. So the TextBlock bound at `PageEditorView.axaml:206` keeps the text it had when the card was built. **Correction:** `SetFormula` (`PageTableEditorViewModel.cs:257-264`) writes `column.Formula` before assigning the VM property, so the VM setter sees no change and returns early. That path raises neither `Formula` nor `FormulaContext`, so it also needs a refresh. The FormulaEditor's own marks refresh when `Context` changes, so the stale part is the TextBlock. This is a display problem only (P3).

### A22-12 · BUG · P3 · W512 lines of the column editor can never appear: the "published column" passed in is the live column
- Where: `ViewModels/Designer/PageTableEditorViewModel.cs:475`, `ViewModels/Designer/PageColumnEditorViewModel.cs:206-217,199-204`
- Evidence: `publishedColumn: _owner.IsLocked(Model.Id, column.Id) ? column : null` and `Problems` compares `_published.Items` with `Items`; `SyncItems` does `_column.Items = Items.ToList()`.
- Why it matters: `_published` and `_column` are the same object, so `old` always equals the current items and `Problems` (bound at PageEditorView.axaml:229) is always empty; the "lost the item that the published version has" warning from the column editor is dead. (The suite-wide validator may still report W512 in the strip, but the card-level one is a no-op.) Only the unit test passes a separate published column.
- Direction: pass the matching column of the last published page (`PageEditorContext.Published` last version) instead of the live one, or drop `Problems` and rely on `ValidationProblems`.
- Confidence: medium-high.

### A22-13 · BUG · P3 · PageTableEditorViewModel.Refresh writes the display fallback (the id) back into columns that have no label
- Where: `ViewModels/Designer/PageTableEditorViewModel.cs:380-389` (+ `PageColumnEditorViewModel.cs:72-76`, `PageEditorViewModel.cs:466-474`)
- Evidence: `Columns[i].Label = Model.Columns[i].Label ?? Model.Columns[i].Id;` goes through the column editor's `Label` setter, which stores the trimmed value and calls `Raise` -> `_changed()` -> `PageEditorViewModel.Edited()`.
- Why it matters: for a column whose stored label is null (pages authored without labels, e.g. imported or seeded JSON), any `Rename` (a cell label edit calls `SyncMirrors`) or `IsReadOnly` change turns the null into `Label = <id>`, marks the draft edited, re-enters `Edited()` once per column, and in a layer flips that column's origin tag from Base to Changed (JSON no longer equals the base). The mirror refresh mutates the model it is supposed to only display.
- Direction: refresh by raising PropertyChanged (`OnPropertyChanged(nameof(Label))` on the column editor via an internal `Refresh()` like the cell editor has) rather than assigning through the setter.
- Confidence: medium (traced; relies on pages with null column labels existing - the editor itself always assigns "Column n").

### A22-14 · CONSISTENCY · P3 · Table/column editors carry a second, divergent set of operations that only tests call
- Where: `ViewModels/Designer/PageTableEditorViewModel.cs:251-264,297-308,310-325,362-377,95-103`; `PageColumnEditorViewModel.cs:48-56,180-197,286-301`; `PageCellEditorViewModel` n/a
- Evidence: `SetStatTick` (refuses unticking the last column, S415, normalises "all ticked" to null) vs `PageColumnEditorViewModel.StatTick` setter (used by the view, PageEditorView.axaml:238; allows an empty list and never normalises). Grep over non-test code finds no callers of `SetFormula`, `ColumnOffersFormula`, `OffersFormula`, `MoveColumn`, `SetStatTick`, `MoveRowLabel`, `ImportMapping` setter, `PasteItems`, `PasteDefaults`, `TrySetKind`, `CanChangeKind`, `MoveItem` (grepped `\b<name>\b` over *.cs and *.axaml excluding Tests; the only hits are unrelated Boards/Floorplan members).
- Why it matters: the user-facing path (checkbox -> column `StatTick`) lacks the S415 guard that the unused path has, so unticking every reading column writes `StatColumns = []`; and about a dozen public members are dead code that must be kept in sync.
- Direction: route the checkbox through one rule (`PageTableEditorViewModel.SetStatTick`) and delete or wire up the dead members (column reordering, paste, kind change).
- Confidence: medium (UI wiring in other views not read).

### A22-15 · BUG · P2 · Publish and Add To Release catch only some exceptions instead of using Try/Attempt
- Where: `ViewModels/Designer/PublishSuiteViewModel.cs:202-227` (Publish), `:299-338` (AddToRelease)
- Evidence: `catch (SuiteLifecycleException ...) ... catch (UnauthorizedAccessException ...)` (Publish) and the same plus `ArgumentException` (AddToRelease); no catch for `SqliteException`/`IOException`.
- Why it matters: house convention is that writing commands go through `Try`/`Attempt` (`ViewModelBase.Attempt` catches `Exception`, logs, returns a user message). With a locked/failed database during `SuiteManager.Publish` or `ReleaseManager.SaveDraftRelease` the exception escapes the relay command to the global handler instead of showing `ErrorMessage`/`ReleaseNotice`; for AddToRelease the release created a moment earlier (`CreateDraftRelease`) is also left behind because `DiscardCreated` only runs from the three caught types. Publishing is the regulated action of this screen.
- Direction: wrap the bodies in `Attempt(...)`, map known exception types to their messages (`UserMessages.For`), and always call `DiscardCreated` on failure.
- Confidence: medium-high (read ViewModelBase.Attempt; did not read `SuiteManager.Publish` to see which exceptions it wraps).
- **Verification:** CONFIRMED, severity P3. `ViewModels/Designer/PublishSuiteViewModel.cs:202-227` (Publish) catches only `SuiteLifecycleException` and `UnauthorizedAccessException`. `:291-334` (AddToRelease) catches those two plus `ArgumentException`. A `SqliteException`/`IOException` thrown from `SuiteManager.Publish` or `ReleaseManager.SaveDraftRelease` escapes the RelayCommand. `DiscardCreated(created)` (:337-342) runs only in the three catches, so a draft release made by `CreateDraftRelease` (ReleaseManager.cs:230) a moment earlier is left behind, empty. **Correction:** no regulated data is corrupted: `SuiteManager.Publish` runs in one transaction (`Db.Open` + `BeginTransaction` ... `Commit`), so a failed publish rolls back. The impact is a generic error instead of `ErrorMessage`/`ReleaseNotice`, plus a stray empty draft release, so P3, not P2. The fix as proposed: catch `Exception`, use `UserMessages.For`, and always call `DiscardCreated`.

### A22-16 · PERF · P3 · Publish dialog constructor reads the suite's versions twice and loads every suite to find one
- Where: `ViewModels/Designer/PublishSuiteViewModel.cs:98-113`
- Evidence: `SuiteManager.GetVersions(draft.SuiteId)` at `:101` and again at `:113`; `SuiteManager.GetSuites().FirstOrDefault(s => s.Id == draft.SuiteId)` at `:105`; `Errors` and `ErrorRows` are two projections of the same `problems.Where(p => p.IsError)`.
- Why it matters: about eight synchronous DB reads (plus deserialising each historic definition) run on the UI thread in the constructor; the duplicate reads are avoidable by reusing one list. Minor.
- Direction: read versions once, look the suite up by id, build `ErrorRows` once and derive `Errors` from it.
- Confidence: high on the duplication, low on user-visible cost.

### A22-17 · PERF · P2 · Releases tab loads the release items twice per refresh and issues per-modality / per-template queries each time
- Where: `ViewModels/Designer/ReleasesViewModel.cs:165-173,176-190,192-235`
- Evidence: `Refresh()` assigns `SelectedRelease` (the rows are always new objects, so `OnSelectedReleaseChanged` runs `LoadItems()`) and then calls `LoadItems()` again; `LoadItems` runs `ReportTemplateManager.GetTemplates()`, `GetVersions(t.Id)` for every template, and for every modality in `Modalities.All` `SuiteManager.GetSuiteByModality` + `SuiteManager.GetVersions(suite.Id)`.
- Why it matters: each selection change, save, publish, retire or refresh runs the whole N+1 set of synchronous DB reads twice on the UI thread (templates x versions plus all modalities); the release/template lists never change between the two calls. The same data does not depend on the selected release (only `chosen` does) and could be read once per refresh.
- Direction: drop the explicit `LoadItems()` after the selection assignment (or guard with a flag), and read templates/suite versions once into a lookup reused by every modality; load through `Loading.Run` like other tabs.
- Confidence: medium-high (traced; did not measure; `SelectedRelease` is a new row object after each `Releases.Clear()`/refill so the property always changes).

### A22-18 · CONSISTENCY · P2 · Releases tab bypasses Try/Attempt and its own `Run` lets database errors escape
- Where: `ViewModels/Designer/ReleasesViewModel.cs:108,176-190,252-279` (class derives `ObservableObject`, not `ViewModelBase`)
- Evidence: `Run` catches `SuiteLifecycleException`, `TemplateLifecycleException`, `UnauthorizedAccessException`, `ArgumentException` only; `Refresh()`/`LoadItems()` (called from the constructor and after every action) have no guard at all; bundle `Read`/`Import` are not wrapped for IO/zip errors beyond `Run`.
- Why it matters: a SQLite "database is locked" (multi-user sync), IO or corrupt-zip exception during New Draft / Save / Publish / Retire / Set Default / Import escapes the command to the global handler instead of showing `StatusMessage`; the tab constructor itself can throw when the page opens. The house convention (Loading.Run for loads, Try/Attempt for writes, logged and shown plainly) is not followed, so errors are also not logged via `LogService`.
- Direction: derive from `ViewModelBase`, run loads through `Loading.Run` and commands through `Try`/`Attempt`, keeping the lifecycle exception messages via `UserMessages.For`.
- Confidence: medium (did not read `ReleaseManager`/`ReleaseBundle` to see which exceptions they wrap; same pattern as -15).

### A22-19 · SPAGHETTI · P3 · Release Publish decides success by comparing the status message text
- Where: `ViewModels/Designer/ReleasesViewModel.cs:330-342` (+ `:309-317`)
- Evidence: `SaveDraft(); if (StatusMessage != "Saved the draft.") return;`
- Why it matters: control flow depends on a user-visible string that another command also writes (and that a previous successful save can leave in place); changing the wording of the save message silently stops Publish from ever running.
- Direction: extract `bool SaveDraftCore()` returning success and call it from both commands.
- Confidence: high.

### A22-20 · PERF · P2 · ScopeViewModel JSON-clones and re-resolves the whole layered suite on every keystroke and on every `Pages` read
- Where: `ViewModels/Designer/ScopeViewModel.cs:372-395` (`OnTestEdited` -> `RefreshOrigin`), `:328-350` (`Pages`), `:280-302`
- Evidence: `SuiteResolver.ResolveLayers` deep-clones every test and every page through `JsonSerializer` (SuiteResolver.cs:115-117); `RefreshOrigin` calls it after each edit, and `Pages` is a computed property that calls it on every get (InputPagesCard reads `Scope.Pages` in `Refresh`, `AddInputPage`, `Duplicate`, `Readers()`).
- Why it matters: typing in a layer test's field serialises/deserialises the entire suite (all tests and pages) per keystroke on the UI thread, in addition to `WriteOp`'s `changed()` (draft snapshot); the Input Pages card triggers further full resolutions per command. Cost grows with suite size and the number of layers.
- Direction: cache the resolved pages (invalidate in `WriteOp`/`Refresh`), and in `RefreshOrigin` only recompute the edited test's origin from the layer's ops (`layer.Ops.Any(o => Same(KeyOf(o), id))`) instead of re-resolving; debounce through the editor's timer.
- Confidence: medium (call chain traced; no measurement).

### A22-21 · BUG · P3 · The layer editor is not disposed when the scope or draft is closed
- Where: `ViewModels/Designer/ScopeViewModel.cs:74-77` (no `Dispose`), `ViewModels/Designer/TestSuitesViewModel.cs:203-206,455-461`
- Evidence: `OnEditorChanging` disposes only when the editor is replaced inside the scope; `TestSuitesViewModel.OnScopeChanging` just unhooks `PropertyChanged`, and `CloseDraft()` sets `Scope = null`. `TestEditorViewModel.Dispose` is what stops its problems/preview timers and releases images (TestEditorViewModel.cs:145-160).
- Why it matters: closing a draft (or the page) while a layer test is open leaves that editor's dispatcher timers and preview pictures alive; a pending tick later runs on a form nobody can see. Same pattern as the Library tab (-02).
- Direction: make `ScopeViewModel` `IDisposable` (`Editor = null`) and call it from `OnScopeChanging`/`CloseDraft`.
- Confidence: medium (did not check whether the page's Unloaded handler disposes it).

### A22-22 · BUG · P3 · Add layer with "Applies to: Model" and no model silently creates a make layer
- Where: `ViewModels/Designer/ScopeViewModel.cs:171-181,401-418`
- Evidence: `OnNewMakeChanged` sets `NewModel = MakeModelChoices.AllModels`; `AddLayer` maps blank or "All models" to `model = null`, and `CanAddLayer` only checks `NewMake`.
- Why it matters: choosing a make, switching Applies To to Model and pressing Add without picking a model creates a make-wide layer (affecting every model of the make) although the user asked for a model layer; no message says so.
- Direction: when `AppliesTo == AppliesToModel` require a concrete model in `CanAddLayer` (disable or explain).
- Confidence: medium (view enabling of the Model dropdown/validation not read).

### A22-23 · DEAD · P3 · Suite home "Input Pages unavailable" plumbing is a flag that is never turned off
- Where: `ViewModels/Designer/SuiteHomeViewModel.cs:28-29,75-98,91`, `SuiteHomeCardViewModel.cs:65-71` (`IsAvailable`, `UnavailableText`), plus `DiffLine` at `SuiteDiffViewModel.cs:11`
- Evidence: `InputPagesAvailable` defaults to true and non-test code only reads it (`TestSuitesViewModel.Preview.cs:158`, `TestSuitesViewModel.Navigation.cs:225`); grepped `InputPagesAvailable` over *.cs/*.axaml excluding Tests: no assignment. The card comment still says "(Input Pages until P6)" and `UnavailableText = "Coming with input pages"`.
- Why it matters: a feature-flag path (disabled card, hint text, conditional summary/count, `OnInputPagesAvailableChanged`) that cannot occur in the product and whose comments describe a phase that has shipped. Separately `DiffLine` lives in the Designer diff file but is only used by `ViewModels/Reporting/TemplateListViewModel.cs`.
- Direction: delete the flag and the unavailable state (keep `IsAvailable` only if another card needs it); move `DiffLine` next to the report-template diff.
- Confidence: medium (tests set the flag; confirmed no production setter by grep).

### A22-24 · PERF · P2 · Every test-form edit serialises the whole suite and re-validates it synchronously
- Where: `ViewModels/Designer/SuiteDraftViewModel.cs:437-467` (+ `DraftEditorViewModel.cs:114-137`, `TestEditorViewModel.cs:333-345`)
- Evidence: the form's `Edited()` calls `_changed()` (= `MarkChanged`) before its own debounced refresh; `MarkChanged` -> `MarkEdited` -> `Core.Edited` (`_snapshot(Working)` = `ToJson()` of the entire definition, compared to the previous string) -> `Revalidate()` (`SuiteValidator.Validate(...)` with `SuiteManager.StepImageExists` over all tests, then clears and refills `Problems` item by item and `Outline.SetProblems` -> `RebuildFindRows`) -> `Outline.RebuildIfChanged()`.
- Why it matters: the test form debounces its own Problems strip (300 ms timer) because validation is expensive, but the draft re-runs the full validator (formula parsing for every test, image checks) and a full JSON serialisation on each keystroke on the UI thread; with dozens of tests typing in a formula box lags, and `Problems.Clear()` + N `Add`s raises N collection notifications per keystroke.
- Direction: debounce `Revalidate` on the draft's timer (the Problems list is only read on other screens) and make `Core.Edited` cheap (dirty flag first, snapshot at most once per second/coalesce window); use a `BulkObservableCollection` for `Problems`.
- Confidence: medium (call chain traced end to end; did not profile).

### A22-25 · CONSISTENCY · P2 · "Add test" is implemented three times with different placement and filter behaviour; remove/move twice
- Where: `ViewModels/Designer/SuiteDraftViewModel.cs:469-482,562-593`, `OutlineViewModel.cs:470-485,518-557`, `LibraryViewModel.cs:385-396`
- Evidence: Ctrl+N runs `draft.Outline.AddTestCommand` (TestSuitesView.axaml.cs:85: inserts at the end of the selected test's section and clears a hiding filter) while the ribbon button binds `SuiteDraftViewModel.AddTestCommand` (SuiteDraftPane.axaml:75: inserts right after the selected test in the flat list, no filter handling); `Library.AddToSuite` re-does the insert by hand (`draft.Definition.Tests.Insert`, `draft.Tests.Insert`, `draft.Outline.Filter = ...`, `Rebuild`). `SuiteDraftViewModel.RemoveNow` duplicates `OutlineViewModel.RemoveSelected` (the outline only calls its own version when `RemoveRequested` has no subscriber, which the draft always provides, grepped); `MoveTestUp`/`MoveTestDown`/`Move` (flat-list move, ignores sections) have no UI binding at all (grepped axaml and *.cs outside Tests; the UI uses `Outline.MoveSelected` via Alt+Up/Down).
- Why it matters: the same action gives different results depending on how it is triggered: with a filter active the ribbon button adds a test that the outline then hides (and selects it anyway); a section whose tests are not contiguous in the list gets the new test in a different position. Three code paths must be kept equal for ids ("testN"), default name and section, and the draft/Library paths reach into `draft.Tests`/`Outline` internals (hidden coupling: `Tests` is a mirror the outline does not own).
- Direction: one `AddTest(section, after)` on the outline (or draft) used by the ribbon, Ctrl+N and `AddToSuite`; make `RemoveNow` call `Outline.RemoveSelected`; delete the unbound move commands.
- Confidence: medium-high (verified bindings by grep; did not run the UI).

### A22-26 · BUG · P2 · Equipment and general-notes boxes rewrite their text on every keystroke (probable lost spaces and new lines)
- Where: `ViewModels/Designer/SuiteDraftViewModel.cs:319-331` (+ `Views/Designer/SuiteDraftPane.axaml:218,222`)
- Evidence: `set { Definition.Equipment = Lines(value); OnPropertyChanged(); MarkEdited("Equipment"); }` where `Lines` trims every line and drops empty ones, and the getter re-joins the normalised list; the TextBoxes bind `Text="{Binding EquipmentText}"` with `AcceptsReturn` and no `UpdateSourceTrigger` (other boxes in this slice such as `Nominal` explicitly use `LostFocus`).
- Why it matters: if the binding updates the source on each keystroke, typing "Pump " (trailing space) or pressing Enter after a line is normalised away and `OnPropertyChanged()` writes the trimmed text back into the box, so spaces between words or blank lines cannot be typed; the Undo/validation also run for every key. Only confident about the code, not about Avalonia's feedback behaviour.
- Direction: bind with `UpdateSourceTrigger=LostFocus` (as for `Nominal`) or keep the raw text in a backing string and normalise only when saving.
- Confidence: low (inferred from the binding default; not run).

### A22-27 · CONSISTENCY · P3 · Collections are rebuilt item by item and JSON options are re-declared instead of the house helpers
- Where: `InputPagesCardViewModel.cs:189-200` (Pages/Rows), `LibraryViewModel.cs:207-209`, `ScopeViewModel.cs:298` (Tests), `ReleasesViewModel.cs:180-181,194`, `SuiteDraftViewModel.cs:264-267,457-458`, `PageEditorViewModel.cs:337-338`, `PageTableEditorViewModel.cs:243-244,431-432`; JSON options at `LibraryViewModel.cs:30`, `ScopeViewModel.cs:20,507`
- Evidence: `Entries.Clear(); foreach (var e in shown) Entries.Add(e);`, `Tests.Clear(); foreach ... Tests.Add(t);` on plain `ObservableCollection` (only `OutlineViewModel` uses `BulkObservableCollection.ReplaceAll`); `JsonSerializerOptions { PropertyNamingPolicy = CamelCase, DefaultIgnoreCondition = WhenWritingNull ... }` is declared again in Library and twice in ScopeViewModel (and a Clone/Copy helper in each: `LibraryViewModel.Clone`, `ScopeViewModel.Copy`, `TestPageCopier.Clone`, `SuiteResolver.Clone`).
- Why it matters: house convention is `BulkObservableCollection.ReplaceAll`; refilling one row at a time raises one change per row (list redraws and selection resets, which is why `_rebuilding` guards exist), and several slightly different deep-copy helpers/option sets can drift (for example `PropertyNameCaseInsensitive` is set in some and not others).
- Direction: switch those lists to `BulkObservableCollection<T>.ReplaceAll`; reuse one shared `SuiteJson`/`TestPageCopier.Clone` for deep copies.
- Confidence: high on the pattern, low on user-visible impact.

### A22-28 · PERF · P3 · LivePreview reads the unit list and reference models synchronously from a property getter and the constructor
- Where: `ViewModels/Designer/LivePreviewViewModel.cs:62,102-105,391-402`
- Evidence: `UnitChoices => _unitChoices ??= LoadUnitChoices();` (bound through `HasUnitChoices`) calls `EquipmentManager.GetUnits()` and the constructor calls `MakeModelChoices.ForModality(modality)` (DB reads) inside `Attempt`.
- Why it matters: opening a test in the designer runs these DB reads on the UI thread the first time a view binds the property, outside the `Loading.Run` convention for loads; `EquipmentManager.GetUnits()` returns every unit and is filtered in memory.
- Direction: load units/choices through `Loading.Run` (or once per page and pass them in) and query by modality.
- Confidence: medium (call site of the binding not traced; cost depends on unit count).

#### Files with no findings
- `ViewModels/Designer/BreadcrumbItem.cs`
- `ViewModels/Designer/DraftEditorViewModel.cs`
- `ViewModels/Designer/FormulaDialogViewModel.cs`
- `ViewModels/Designer/IPageScope.cs`
- `ViewModels/Designer/InputRowViewModel.cs`
- `ViewModels/Designer/LeaveChoice.cs`
- `ViewModels/Designer/LeaveScreenViewModel.cs`
- `ViewModels/Designer/LivePreviewViewModel.ForEach.cs`
- `ViewModels/Designer/MakeModelChoices.cs`
- `ViewModels/Designer/PageCellEditorViewModel.cs` (see -11/-13 for related problems in its siblings; none located in this file)
- `ViewModels/Designer/PageOrigin.cs`
- `ViewModels/Designer/SuiteEditSource.cs`
- `ViewModels/Designer/SuiteHomeCardViewModel.cs` (only the flag noted in -23)

#### Not covered
(none: all 28 files in the slice were read in full)

## A23: `ViewModels/Designer`

All 15 files of the slice were read in full. Paths are relative to /home/claude/oly/src.

### A23-01 · BUG · P2 · Open Suite and Edit Draft silently do nothing when the suite's draft is not the selected version
- Where: `ViewModels/Designer/TestSuitesViewModel.Navigation.cs:181-182` (guard before `enter`), `:245-255` (OpenSuiteAsync), `ViewModels/Designer/TestSuitesViewModel.Preview.cs:198-208` (EditDraftAsync)
- Evidence: `else if (NeedsDraft(target) && Draft is null && !library) return false;` runs BEFORE `if (enter is not null && !enter()) return false;`. Both callers pass an `enter` whose job is `List.SelectedVersion = draftRow;` (which is what makes `LoadDraft` create `Draft`).
- Why it matters: `LoadDraft` (TestSuitesViewModel.cs:394-398) closes the draft whenever the selected version is not a draft. If the suite has a draft but the user selected a published version (Versions screen, or a Reload that kept the published selection), `Draft` is null, so `RequestScreenAsync(Home/Outline, enter)` returns false at line 181 and the `enter` that would select the draft never runs. Double-click / Enter on the suite row, the preview's Open Suite and Edit Draft then do nothing and give no message. The existing tests (SuiteNavigationTests, SuiteScreensRedesignTests) only cover the default selection, where the draft row is first (`ORDER BY VersionNumber IS NOT NULL` puts drafts first) and already selected.
- Direction: run `enter` before the NeedsDraft check (or make the check `Draft is null && enter is null`), or have OpenSuiteAsync/EditDraftAsync select the draft row first and then call RequestScreenAsync without `enter`.
- Confidence: medium-high (traced; not run; I did not look for a UI test of "published version selected, then Open").
- **Verification:** CONFIRMED, severity P2. in `ViewModels/Designer/TestSuitesViewModel.Navigation.cs:180`, `else if (NeedsDraft(target) && Draft is null && !library) return false;` runs before `if (enter is not null && !enter())` at :181. `NeedsDraft` includes Home and Outline (:21-22). `LoadDraft` (`TestSuitesViewModel.cs:394-398`) calls `CloseDraft()` whenever `List.SelectedVersion` is not a draft, so `Draft` is null while a published row is selected. Both callers depend on `enter` to select the draft row: `OpenSuiteAsync` (Navigation.cs:245-255) and `EditDraftAsync` (`TestSuitesViewModel.Preview.cs:198-208`). They return false with no message. The preview buttons are keyed on the draft row existing (`PreviewIsDraft = draftRow is not null`, Preview.cs:142), not on the selection, so Open Suite and Edit Draft are shown and enabled but do nothing. **Correction:** none. The simplest fix is to run `enter` before the NeedsDraft check (it re-checks `Draft?.VersionId` itself).

### A23-02 · BUG · P2 · Import only handles IOException; permission errors and database errors escape the command (convention deviation)
- Where: `ViewModels/Designer/SuiteListViewModel.cs:401-410` (file read), `:411` (ReadFile), `:418-422` (GetSuiteByModality / GetDraft / AskAsync); related `ViewModels/Designer/SuiteSeedBannerViewModel.cs:53-55`
- Evidence: `try { fileBytes = await File.ReadAllBytesAsync(path); } catch (IOException e) { Message = ...; return; }` then `SuiteManager.GetSuiteByModality(read.Modality)` and `SuiteManager.GetDraft(suite.Id)` are called outside any Try.
- Why it matters: `UnauthorizedAccessException` (file the user may not read) is not an `IOException`, so it propagates out of the async RelayCommand and is unhandled (app-level crash/log instead of a toast). A SqliteException from the two lookups behaves the same. The house convention (`ViewModelBase.TryAsync/AttemptAsync`, ViewModelBase.cs:73-98) logs and toasts every exception; this method uses it only for the later writes. `SuiteSeedBannerViewModel.TryAgain` has the same shape: it catches only IOException/UnauthorizedAccessException while `SuiteSeeder.TryAgain` also writes AppSettings and a backup (a SqliteException would escape).
- Direction: wrap the whole body after the picker in `TryAsync(ActionTitle, ...)` (or `AttemptAsync` for the read, `Try` for the lookups), keeping the validation `Message`s; give the banner a single `catch (Exception)` that logs and shows `UserMessages.For(e, ...)`.
- Confidence: medium-high (traced; did not check the app-level unhandled-exception handler).
- **Verification:** CONFIRMED, severity P3. `ViewModels/Designer/SuiteListViewModel.cs:401-410` catches only `IOException` around `File.ReadAllBytesAsync`, so an `UnauthorizedAccessException` (not an IOException subclass) escapes. `SuiteManager.GetSuiteByModality` and `GetDraft` (:418-419) run outside any `Try`, while the later writes use `Try` (:430, :437). `SuiteSeedBannerViewModel.cs:50-57` `TryAgain` catches only IOException/UnauthorizedAccessException, so a SqliteException from the seeder escapes. **Correction:** "app-level crash" is overstated. The CrashHandler handles it, unless the burst limit is hit. For an async RelayCommand the routing to the UI-thread handler relies on CommunityToolkit's AsyncRelayCommand re-throwing on the synchronization context (its default), which I did not verify against the library source. P3 convention deviation.

### A23-03 · BUG · P2 · Editing the id of an unpublished test detaches its owned input page
- Where: `ViewModels/Designer/TestEditorViewModel.cs:364` (Id setter) versus `:727-729` (ApplyRename), `ViewModels/Designer/TestEditorViewModel.Pages.cs:34` (OwnedPage lookup)
- Evidence: `public string Id { get => Test.Id; set { if (!IsIdLocked) Set(Test.Id, value ?? string.Empty, v => Test.Id = v); } }` while ApplyRename also does `if (string.Equals(page.Test, old, ...)) page.Test = id;`
- Why it matters: an input page is owned by `page.Test == test.Id` (`PageGuard.OwnedBy`, case-insensitive match). The Id box of a test that was never published writes `Test.Id` directly (on every committed edit) and does not update the page's `Test`. The page stops being owned: the owned-page panel goes empty (`OwnedPage` null, `HasAnyPages` false), and the page becomes a shared page (or a validator problem), so the author's page is silently moved out of the test. Only the Rename… path (published tests) keeps pages in step. Overrides' AddPage ops are not touched on this path either.
- Direction: move the page/override re-pointing from ApplyRename into one `RetargetOwnedPages(old, new)` helper and call it from the Id setter as well (or route unpublished id edits through the same code).
- Confidence: medium-high (traced the three call sites; did not check whether the validator reports an orphaned owner as an error).
- **Verification:** CONFIRMED, severity P2. `ViewModels/Designer/TestEditorViewModel.cs:364` writes `Test.Id` directly for an unpublished test (`IsIdLocked` = `_context?.IsPublished(Test)`, :367) and touches nothing else; only `ApplyRename` (:714-735, reached only when `IsIdLocked`, :700/:694) re-points `definition.Pages` and override `AddPage` pages (:727-729). `OwnedPage` (`TestEditorViewModel.Pages.cs:34`) looks up `PageGuard.OwnedBy(d, Test.Id)`, so after an id edit the page is no longer found and the panel shows the empty state / `AddInputPageCommand` becomes available again. No other production code re-targets `page.Test` on an id change (grep of `.Test =` in non-test code: only TestPageCopier, OutlineViewModel copy, InputPagesCard make-shared/owned, PageEditorViewModel). **Correction:** the page is not lost: it stays in `definition.Pages` with `Test` = the old id, and `SuiteValidator.cs:450` reports it as S416 ("belongs to 'x', which is missing"), so it is visible in Problems and blocks publish; the user can repair it via Input Pages "make owned by". Retyping the old id (case-insensitive) re-attaches it. Existing test `SuiteDraftSaveTests.cs:279` edits `editor.Id` but has no page, so nothing covers this. Suggested fix (shared retarget helper called from the setter) is right; note it must run per committed value, and the setter fires per keystroke, so retargeting by "old Test.Id" each time works.

### A23-04 · BUG · P2 · New Draft From over an existing draft deletes the draft and creates the new one in two separate transactions
- Where: `ViewModels/Designer/VersionListViewModel.cs:196-201`; `ViewModels/Designer/SuiteListViewModel.cs:358-365`; `Models/Testing/Suites/SuiteManager.cs:154-157` (CreateDraft refuses when a draft exists)
- Evidence: `if (!Try(ActionTitle, DeleteOwnerDraft)) return;` then separately `if (Try(ActionTitle, () => CreateDraftFrom(row)))`.
- Why it matters: after the user confirmed "Replace Draft", the old draft is already committed as deleted. If the create then fails (database busy/locked, disk error, the source version was retired/removed in between) the suite ends with no draft and the user's unpublished work is gone, with only a failure toast. `SuiteManager.ImportDraft(..., replaceExistingDraft)` shows the safe pattern: one transaction.
- Direction: give `SuiteManager.CreateDraft` a `replaceExisting` flag that deletes and inserts in one transaction, and replace the DeleteOwnerDraft/CreateDraftFrom pair with one abstract `ReplaceDraftFrom(row)` (Report Templates has the same base class, so check its manager too).
- Confidence: medium (traced; the failure needs an error between two quick calls; did not check the Report Templates implementation).
- **Verification:** CONFIRMED, severity P3. `VersionListViewModel.cs:193-205` runs `Try(ActionTitle, DeleteOwnerDraft)` then a separate `Try(ActionTitle, () => CreateDraftFrom(row))`; `SuiteListViewModel.cs:357-365` maps them to `SuiteManager.DeleteDraft` and `SuiteManager.CreateDraft`, which opens its own connection/transaction (`SuiteManager.cs:154-175`). So the delete commits before the create runs, and a create failure leaves the suite without a draft. `ImportDraft(..., replaceExistingDraft)` (`SuiteManager.cs:303,320`) does show the single-transaction pattern. `TemplateListViewModel` overrides the same pair. **Correction:** "the user's unpublished work is gone" is overstated: the user has just confirmed "Delete it and start a new draft" (`SuiteListViewModel.cs:347-348`), so the old draft was going to be discarded anyway; the actual harm is ending with no draft and needing to retry (the source version is untouched). Hence P3, not P2. Fix direction is fine.

### A23-05 · BUG · P3 · Remove Input only checks the result formula, not the limits, Condition or Applies when
- Where: `ViewModels/Designer/TestEditorViewModel.cs:657-664` (FormulaInputIds / RemoveInputBlocker), `:522-532` (QuickFill writes `{input.target}` into the limits)
- Evidence: `FormulaParser.Parse(Test.Formula).Root is { } root ? FormulaWalker.InputIds(root) : ...` is the only reference scan.
- Why it matters: Quick-fill writes `-0.05 times {x.target}` into `Limits.Min/Max`. Removing input `x` is then allowed (the formula does not read it), leaving limits that name a missing input; the author only finds out from the Problems strip. The refusal message ("The formula reads x") promises a guarantee the code does not give.
- Direction: scan Formula, Limits.Min/Max/Pass, When and Applies with the same walker and name which field reads the input.
- Confidence: low-medium (I did not read FormulaWalker.InputIds; it may or may not see `{x.target}`; the validator likely reports the dangling reference afterwards).

### A23-06 · PERF · P2 · Every edit raises PropertyChanged("") on the test form, which rebuilds validation contexts and option lists many times
- Where: `ViewModels/Designer/TestEditorViewModel.cs:334-337` (Edited), `:442-459` (ContextFor), `:462` (FormulaSymbols), `:20-26` and `:420-427` (AppliesProblem/ConditionProblem); `ViewModels/Designer/TestEditorViewModel.ForEach.cs:25-47`; `TestEditorViewModel.Pages.cs:30-62`
- Evidence: `OnPropertyChanged(string.Empty);` in `Edited()`; `ConditionContext`, `AppliesContext`, `FormulaContext`, `LimitContext`, `LimitPassContext`, `FormulaSymbols` are computed properties that call `ContextFor`/`new SymbolSource` on every read.
- Why it matters: each keystroke that reaches a setter makes every bound property re-read: five contexts, each copying the test dictionary, the inputs, `PageContext.From(pages)`, `UnitAttributeReader.KeysFor`, `ForEachExpander.KeysFor/HybridKeys`; `ConditionProblem` and `AppliesProblem` each run `FormulaValidator.Validate`; `ForEachOptions` rebuilds its list three times (options, HasForEachOptions, SelectedForEach); `OwnedPage` and `SharedPagesRead` rescan the pages and do string searches over six formula texts. New value-identity contexts also make formula editors that bind them re-validate. Cost grows with the number of tests, pages and inputs.
- Direction: raise only the properties that depend on the edited field (the `LastEditedField` is already known), cache the ValidationContext/SymbolSource and invalidate it when inputs, constants, pages, modality or ForEach change, and cache `ForEachOptions`.
- Confidence: medium (traced; not measured; did not check how the views bind the contexts).

### A23-07 · PERF · P3 · Each test form validates the whole suite to keep only its own problems
- Where: `ViewModels/Designer/TestEditorViewModel.cs:296-308` (RefreshProblems), `:138` (ctor), `:310-316`; compare `ViewModels/Designer/TestSuitesViewModel.Problems.cs:66` and `SuiteDraftViewModel.Revalidate`
- Evidence: `var all = SuiteValidator.Validate(definition, null, null, _context.Modality, null, SuiteManager.StepImageExists);` then `.Where(p => ... p.TestId ... == Test.Id)`.
- Why it matters: opening a test (including Previous/Next) and every debounced edit run a full-suite validation (with an image-existence check per step image), although the draft view model already validates the same definition (`SuiteDraftViewModel.cs:453-455`, `MarkChanged` -> `Revalidate`) and holds `Problems`. Two full validations per edit, and the editor's copy passes null for basedOn/history, so its list can differ from the draft's.
- Direction: pass the draft's problems into the context (`Func<IReadOnlyList<SuiteProblem>>`) and filter by TestId; only validate itself for a library/layer form.
- Confidence: medium (did not read SuiteValidator cost or whether Revalidate is debounced).

### A23-08 · PERF · P2 · Test Suites page loads and selection changes do synchronous database reads on the UI thread, outside Loading.Run, with N+1 patterns
- Where: `ViewModels/Designer/SuiteListViewModel.cs:133-136, 281`; `ViewModels/Designer/TestSuitesViewModel.cs:258-279` (ctor), `:375-417`; `ViewModels/Designer/TestSuitesViewModel.Preview.cs:178-192`; `TestSuitesViewModel.Navigation.cs:47-63`
- Evidence: `Suites.Select(s => new SuiteListRow(s, SuiteManager.GetLatestPublished(s.Id), SuiteManager.GetDraft(s.Id) is not null))` (two queries per suite, each opening a connection); `ReleaseManager.GetReleases().Count(r => ... ReleaseManager.GetItems(r.Id).Any(...))` (one query per release); the page ctor calls `Reload`, `LoadDraft`, `RefreshPreview` directly.
- Why it matters: the house convention is `Loading.Run(what, read, apply)` for page/tab loads (68 uses in ViewModels, none here). With ~14 suites the list load is ~30 connections before the page shows; every selection change repeats `ReadUsedBy` (1 + releases queries) and `LoadDraft` re-reads versions. A slow or locked database freezes the page, and a non-Sqlite exception in the constructor fails page creation (only some readers catch SqliteException).
- Direction: one query for the list rows (latest published number + draft flag by SuiteID, `LEFT JOIN`/`GROUP BY`) and one for "releases per suite"; load through `Loading.Run`.
- Confidence: medium (traced; did not measure).

### A23-09 · SPAGHETTI · P2 · List.Reload fires the whole selection cascade several times and can open then close the draft editor
- Where: `ViewModels/Designer/SuiteListViewModel.cs:275-300`, `ViewModels/Designer/TestSuitesViewModel.cs:364-417`
- Evidence: `Reload` does `SelectedSuite = ...` (which runs `OnSelectedSuiteChanged`: `LoadVersions(); SelectedVersion = Versions.FirstOrDefault(); CompareWith = null;`), then `LoadVersions();` again, then `SelectedVersion = ... keepVersion ...`.
- Why it matters: because `Suites` is rebuilt, `SelectedSuite` is always a new instance, so the setter always fires; `Versions`/`Rows` are loaded twice (two queries and every JSON-free row rebuilt) and `SelectedVersion` is set to the first row and then to the kept row. The page listens to `SelectedVersion` (`OnListChanged` -> `LoadDraft`), so each step runs the draft logic: when a published version was selected and a draft exists (e.g. after Retire), the first assignment selects the draft row, `LoadDraft` builds a full `SuiteDraftViewModel` (parses JSON, validates, creates timers), and the second assignment makes `LoadDraft` flush and close it again. `RefreshPreview`/`RefreshBreadcrumbs` also run each time. `CompareWith` is also cleared on every Reload.
- Direction: in Reload suppress the change handlers while rebuilding (set `SelectedSuite` and `SelectedVersion` once, keeping ids), or load versions once and select the kept id before notifying.
- Confidence: medium (traced; did not run; the Flush may be a no-op when nothing changed).

### A23-10 · PERF · P3 · Draft open and refresh re-query data the list already holds
- Where: `ViewModels/Designer/TestSuitesViewModel.cs:401-403` (LoadDraft), `:440` and `:530` (ModalityOf use), `:534-545` (ModalityOf); `ViewModels/Designer/TestSuitesViewModel.Navigation.cs:60-61` (RefreshHome), called from `TestSuitesViewModel.cs:119-128, 354`, `Navigation.cs:197`
- Evidence: `SuiteManager.GetVersions(row.Version.SuiteId).Where(v => v.State != SuiteStates.Draft).Select(v => SuiteDefinition.FromJson(v.Definition))`; `SuiteManager.GetVersion(draft.VersionId)` then `SuiteManager.GetSuites().FirstOrDefault(s => s.Id == version.SuiteId)?.Modality`.
- Why it matters: `List.Versions` already has these rows (with their Definition JSON) and `List.SelectedSuite.Modality` is the modality; `ModalityOf` loads one version and every suite each time a scope is built (every DefinitionReplaced, e.g. Undo/Discard) and `RefreshHome` does two `GetVersion` calls and runs two or three times while a draft opens (OnDraftChanged and RebuildInputPages). `RefreshHome` has no SqliteException guard while its siblings `IsOpenDraft`/`ModalityOf` do.
- Direction: use `List.Versions` and `List.SelectedSuite.Modality`; refresh the home once per draft load.
- Confidence: medium.

### A23-11 · CONSISTENCY · P3 · Lists are refilled with Clear + Add loops instead of BulkObservableCollection.ReplaceAll
- Where: `ViewModels/Designer/SuiteListViewModel.cs:139-142, 156, 200, 233, 279-285, 313-318, 333-344`; `ViewModels/Designer/TestSuitesViewModel.Preview.cs:93, 118, 161-165`; `ViewModels/Designer/TryDraftViewModel.cs:94, 129-130`; `ViewModels/Designer/TestEditorViewModel.cs:287, 298-305`
- Evidence: `FilteredSuites.Clear(); ... foreach (var row in ...) FilteredSuites.Add(row);` (an `ObservableCollection<T>` with one notification per row)
- Why it matters: the convention is `BulkObservableCollection<T>.ReplaceAll` (ViewModels/BulkObservableCollection.cs). The suite filter box refills `FilteredSuites` on every keystroke (and `ModalityFilters`, `Versions`, `Rows` on each Reload) with one CollectionChanged per item, and the selection can flicker to null mid-refill.
- Direction: change these collections to `BulkObservableCollection<T>` and fill them with one `ReplaceAll`.
- Confidence: high that the convention is not followed; low on the visible impact.

### A23-12 · CONSISTENCY · P3 · SuiteListViewModel repeats the "Test Suites" toast title instead of using ActionTitle
- Where: `ViewModels/Designer/SuiteListViewModel.cs:218, 430, 438` versus `:266`
- Evidence: `Try("Test Suites", () => ...)` three times while `protected override string ActionTitle => "Test Suites";` is the base class's one place for it.
- Why it matters: renaming the title means editing four places; the base class actions already use `ActionTitle`.
- Direction: use `ActionTitle`.
- Confidence: high.

### A23-13 · DEAD · P3 · WalkthroughStepViewModel.ReadImageBytes is used only by tests and the class comment points at it
- Where: `ViewModels/Designer/WalkthroughStepViewModel.cs:13, 148`
- Evidence: `public byte[]? ReadImageBytes() => HasImage ? _store.ReadBytes(Step.Image) : null;` and the summary "the view loads the bitmap from <see cref="ReadImageBytes"/>".
- Why it matters: I grepped `ReadImageBytes` across the repo (`--include=*.cs --include=*.axaml`): the only callers are three assertions in `Tests/.../Designer/WalkthroughEditorTests.cs`. The views bind `ImageBytes` (WalkthroughStepsPanel.axaml:98, .axaml.cs:376), the pool-read path. The method is a synchronous disk read that invites UI-thread use, and the class summary is stale.
- Direction: delete it and assert on `ImageBytes`/`_store.ReadBytes` in the tests; fix the summary.
- Confidence: high.

### A23-14 · DEAD · P3 · TestEditorViewModel.IsChecklist (get/set) is unused
- Where: `ViewModels/Designer/TestEditorViewModel.cs:379-383`
- Evidence: `public bool IsChecklist { get => Test.IsChecklist; set => Set(Test.IsChecklist, value, v => Test.Kind = v ? SuiteTest.Checklist : SuiteTest.Numeric); }`
- Why it matters: I grepped `IsChecklist` in ViewModels/Designer, Views/Designer and Tests: no binding or caller uses the editor's property (the views use `Kind`, `IsNumeric`, `HasLimits`). The setter would also turn an Informational test into Numeric when set to false, a second way to change the kind that bypasses the `Kind` setter's rules (it does not clear the limits).
- Direction: delete the property.
- Confidence: medium-high (grepped Designer views, view models and tests, not the whole repo for dynamic bindings).

### A23-15 · CONSISTENCY · P3 · SuiteListViewModel keeps two parallel copies of the version rows
- Where: `ViewModels/Designer/SuiteListViewModel.cs:233, 333-344`
- Evidence: `Versions.Add(row); Rows.Add(row);` in `LoadVersions`; `SelectedVersion`/`CompareWith`/`Diff` are typed mirrors of the base `SelectedRow`/`CompareWithRow`/`DiffContent` with the OnXReplaced hooks.
- Why it matters: `Versions` and `Rows` always hold the same objects and must be cleared and filled together; the page reads `Versions` and the pane binds `Rows`. A change to one path (filter, ordering) can desynchronise them. The class summary already admits "the same rows as Rows".
- Direction: expose `Versions` as a cast/`OfType` view over `Rows`, or make the base list generic over the row type.
- Confidence: medium (did not check the pane's binding in the .axaml).

### A23-16 · BUG · P3 · async void event handlers on the page can throw into the UI thread
- Where: `ViewModels/Designer/TestSuitesViewModel.cs:146-155, 158-163`
- Evidence: `private async void OnEditSharedPageRequested(string pageId) { await RequestScreenAsync(...) }` and `private async void OnOwnedPageOpened(string testId)`.
- Why it matters: `RequestScreenAsync` can throw (a leave-check Save/Discard goes to the database, `ApplyScreen` -> `RefreshHome` calls `SuiteManager.GetVersion` unguarded, `DiscardToBaseline` rebuilds the definition); in an `async void` handler the exception is raised on the synchronization context and ends the app instead of showing a toast. The `[RelayCommand]` async commands share the same risk but at least flow through the toolkit's command path.
- Direction: make the handlers `async Task` run through `TryAsync`, or wrap the awaited call in try/catch that logs and toasts.
- Confidence: low-medium (inferred from the code path; did not check the app's global exception handler).

### A23-17 · CONSISTENCY · P3 · The Test Library page tab index is a magic 2 and breadcrumbs ignore their PageTab value
- Where: `ViewModels/Designer/TestSuitesViewModel.Navigation.cs:83, 293, 379, 384`
- Evidence: `new BreadcrumbItem("Test Library", null, 2)`; `if (crumb.PageTab is not null) return BackToLibraryAsync();`; `pageTab: 2` twice.
- Why it matters: the number appears in three places and `NavigateToCrumbAsync` treats any non-null `PageTab` as "the library", so a second crumb that targets another tab would navigate to the library.
- Direction: a named constant (or enum) for page tabs and `RequestScreenAsync(SuiteScreen.SuiteList, pageTab: crumb.PageTab)`.
- Confidence: high on the duplication; the misnavigation is hypothetical.

### A23-18 · BUG · P3 · Seed banner: Try Again can show with no matching message, and each Refresh opens up to three database connections
- Where: `ViewModels/Designer/SuiteSeedBannerViewModel.cs:34-46`
- Evidence: line 34 tests `PostponedReason is { Length: > 0 }` for the message but line 45 tests `PostponedReason is not null` for `CanTryAgain`; `SuiteSeeder.LastError` and `SuiteSeeder.Fallbacks` are each an `AppSettings.Get` (a new connection, Data/AppSettings.cs:27-31) and are read repeatedly.
- Why it matters: an empty (non-null) PostponedReason with only a fallback line gives a Try Again button for a state that has no seed error to retry; `LastError` is read twice and `Fallbacks` once per Refresh, on both Home and Admin.
- Direction: compute `postponed`, `error` once into locals and use the same predicate for message and CanTryAgain.
- Confidence: medium (an empty-string PostponedReason may never occur).

### A23-19 · PERF · P3 · Try-draft dialog loads every unit and site on the UI thread and filters by modality in memory
- Where: `ViewModels/Designer/TryDraftViewModel.cs:71-72`
- Evidence: `EquipmentManager.GetSites()...ToDictionary(...)` and `EquipmentManager.GetUnits().Where(u => Modalities.Normalize(u.Modality) == Modality)`
- Why it matters: opening the dialog reads the full Sites and Units tables synchronously in the constructor. `ToDictionary` on `SiteID` would throw on a duplicate key. The test form does a similar read through `UnitSource` (TestEditorViewModel.cs:231) with its own list.
- Direction: query units by modality and share one "units of a modality" function with the test editor's unit catalog.
- Confidence: medium (did not check for a by-modality overload; `EquipmentManager.GetUnits()` at Models/EquipmentManager.cs:140 has none).

### A23-20 · SPAGHETTI · P3 · TestEditorViewModel is one class for six unrelated jobs
- Where: `ViewModels/Designer/TestEditorViewModel.cs` (760 lines, plus .Pages.cs and .ForEach.cs)
- Evidence: the file holds field setters, formula validation contexts, quick-fill, the rename workflow, the input grid, the walkthrough preview (unit catalog, LazyList, make/model suggestions) and two timers.
- Why it matters: every concern shares `Edited()` and `OnPropertyChanged("")`, so a change to one (for example the preview debounce) alters the others; the preview unit catalog and the rename count have nothing to do with the test's fields.
- Direction: extract the walkthrough-preview/unit-suggestion part and the rename panel into child view models (children hold no parent reference, so pass them delegates).
- Confidence: medium (maintainability judgement).

#### Files with no findings
- `ViewModels/Designer/SuitePageScope.cs`
- `ViewModels/Designer/SuiteScreen.cs`
- `ViewModels/Designer/TestSuitesViewModel.Problems.cs`
- `ViewModels/Designer/WalkthroughEditorViewModel.cs`

#### Not covered
(none; all 15 files read in full)

## A24: `ViewModels/Simulation`, `ViewModels/Simulation/Workspaces`

### A24-01 · DEAD · P3 · `EditSimulatedUnitViewModel.IsCopy` is unused
- Where: `ViewModels/Simulation/EditSimulatedUnitViewModel.cs:140`
- Evidence: `public bool IsCopy => _saved is null;` with doc "Changing a built-in saves a copy: the dialog says so."
- Why it matters: dead public member; the view uses DialogTitle/Subtitle instead.
- Direction: delete it.
- Confidence: high (grep -rn "IsCopy" over src *.cs and *.axaml returned only the definition).

### A24-02 · PERF · P3 · Merged-ROI set rebuilt inside the per-test loop
- Where: `ViewModels/Simulation/GroundTruthLines.cs:93`
- Evidence: `var merged = metrics.Where(m => m.Group == TruthTest.CtNumber).Select(m => m.RoiId).ToHashSet();` inside `foreach` over `Order`
- Why it matters: loop-invariant work done 6 times; trivial cost but obscures that it is one set.
- Direction: hoist above the loop.
- Confidence: high.

### A24-03 · BUG · P3 · GeneratorParametersViewModel.Save has no empty-name check
- Where: `ViewModels/Simulation/GeneratorParametersViewModel.cs:143-161`
- Evidence: Save only checks field errors; Name goes straight into `_model.Build(values, Name, ...)` and `PhantomManager.Save`. EditSimulatedUnitViewModel checks `string.IsNullOrWhiteSpace(Name)` first.
- Why it matters: an empty name is only rejected if Build or the manager throws; inconsistent with the sibling dialog. Not traced into PhantomManager.Save (it probably validates, and Attempt would show the message).
- Direction: share the name check with the sibling dialog or rely on the manager message deliberately.
- Confidence: low (did not read PhantomManager).

### A24-04 · BUG · P3 · Retry after a failed re-measurement does nothing
- Where: `ViewModels/Simulation/GroundTruthTabViewModel.cs:160-165, 243-257, 127-130, 314-317`
- Evidence: `Retry` -> `LoadAsync` -> `LoadCoreAsync` runs only `if (_measured is not {} measured) {...}` and `if (_reference is null && ...)`.
- Why it matters: when `OnSelectedPresetChanged` (via `Guarded`) or the post-reference `MeasureAsync` throws, `Fail` shows the error with Retry. At that point `_measured` and (usually) `_reference` are set, so Retry clears `ErrorText`, runs neither branch and measures nothing. The error just disappears while the old/absent results remain.
- Direction: have Retry call `MeasureAsync` for the current preset when both volumes are present (or make `LoadCoreAsync` always end with a measurement when `_rows` do not match the current preset).
- Confidence: medium (traced; not run).

### A24-05 · CONSISTENCY · P3 · Ground truth CSV result section is not machine-readable and contradicts its doc comment
- Where: `ViewModels/Simulation/GroundTruthTabViewModel.cs:392-401`, `ViewModels/Simulation/GroundTruthLines.cs:147-151`
- Evidence: doc "The CSV text Export CSV… writes (invariant numbers, quoted text)"; result rows use `Q(line.MeasuredText), Q(line.TrueText), Q(line.DifferenceText)` where those are built with `CultureInfo.CurrentCulture` and a Unicode minus (`{m - t:+0.0#;−0.0#;0.0}`), unit text and "±".
- Why it matters: on a comma-decimal Windows locale the export holds "1,5 HU" and "−0,3 HU" strings; Excel/scripts cannot read them as numbers, and the same file mixes invariant numbers in the ROI section.
- Direction: for the CSV carry raw numeric values on `GroundTruthLine` (or format the Result section with the same invariant `F` helper) and keep the display strings for the UI only.
- Confidence: medium (did not open the exported file; the reading is from the code).

### A24-06 · CONSISTENCY · P3 · Ground truth lists are ObservableCollection with Clear plus per-item Add
- Where: `ViewModels/Simulation/GroundTruthTabViewModel.cs:92,95,366-372`
- Evidence: `Groups.Clear(); Lines.Clear(); foreach ... Groups.Add(group); foreach (var line in group.Lines) Lines.Add(line);`
- Why it matters: house convention is `BulkObservableCollection<T>.ReplaceAll`; here each Rejudge (every table/family change) raises one change per item, and Clear nulls the selection which then re-triggers `OnSelectedLineChanged`.
- Direction: use `BulkObservableCollection` for Groups and Lines with `ReplaceAll`.
- Confidence: high.

### A24-07 · PERF · P3 · Jobs flyout rows are rebuilt on every progress tick
- Where: `ViewModels/Simulation/JobsIndicatorViewModel.cs:82-98`
- Evidence: `Dispatcher.UIThread.Post(Refresh)` per `Changed`; `Jobs.ReplaceAll(jobs.Select(j => new JobRow(...StepsFor..., StageText, TimeText...)).ToList())`
- Why it matters: `SimulationJobs` raises `Changed` for progress at up to 10 Hz per job (ProgressIntervalMs=100); each tick allocates new JobRow/steps for all jobs and resets the list, which can drop hover/focus on the Cancel/Open buttons while the flyout is open.
- Direction: update existing rows in place (keyed by job Id) and only replace the list when the set of jobs changes.
- Confidence: medium (did not verify the Reset behaviour of ReplaceAll or the flyout view).

### A24-08 · CONSISTENCY · P3 · Limited-kernel sentence and the analytic calibration cache are duplicated
- Where: `ViewModels/Simulation/KernelPickerViewModel.Readouts.cs:174-176, 131-136, 37` vs `ViewModels/Simulation/KernelDetails.cs:21,34,52-53`
- Evidence: picker: `$"{s.Kernel.ShortName}: this unit reaches 50 % MTF at {rho50:0.0} lp/cm ({s.Kernel.ShortName} aims at {analytic.TargetRho50LpPerCm:0.0})"`; KernelDetails has `Sentence(shortName, reached50, target50)` with the same text.
- Why it matters: the wording lives twice; and each picker keeps its own `_analytic` dictionary (keyed by short name) while `KernelDetails.Analytic` is a static cache keyed by `KernelCalibrator.KeyText(kernel, system)`. Every new picker recomputes the analytic calibrations (`StudySetupViewModel.MakeKernelPicker` builds a new picker on every Set-up `Load`, i.e. on every study Load; the Reconstruct dialog builds another), including the descending scan in `LimitOf` (one calibration per index until an unlimited one is found).
- Direction: call `KernelDetails.Sentence(...)` and make `AnalyticOf` use one shared static cache keyed by `KeyText(kernel, _system)` (e.g. `KernelDetails.AnalyticFor(kernel, system)`).
- Confidence: medium (did not measure the cost of `KernelCalibrator.Analytic`; it runs on the UI thread in `Apply`).

### A24-09 · BUG · P3 · Picker can throw NullReferenceException for a unit that does not offer Br40f
- Where: `ViewModels/Simulation/KernelPickerViewModel.cs:260-265`
- Evidence: `var kernel = Resolve(kernelName, out var error) ?? Resolve(DefaultSiemensStyle, out _)!;` then `Apply(kernel, kernelName)`.
- Why it matters: `KernelCatalogue.For` allows a unit's `kernels.siemensStyle` list without "Br" (built-in `generic-ct-64.json` includes it, so the built-in path is safe). For such a unit, or a stored kernel that is not offered and no Br family, `Resolve` returns null, the `!` hides it and `Apply` dereferences `kernel` (`SimulationRequestMapper.StoredName(null)`).
- Direction: fall back to the catalogue's first generic or first offered Siemens kernel, and handle "nothing resolves".
- Confidence: low (traced to the call; did not check whether such units can be created in the UI: EditSimulatedUnit keeps the kernels list untouched).

### A24-10 · BUG · P2 · New Study dialog throws when a saved phantom or unit has a newer schema version
- Where: `ViewModels/Simulation/NewStudyViewModel.cs:236-252` (used at 211, 224-225, 86-87)
- Evidence: `Readable<T>` catches `InvalidDataException` and `JsonException` only; `PhantomsTabViewModel.Readable` (PhantomsTabViewModel.cs:96-111) also catches `SchemaVersionException`.
- Why it matters: `PhantomJson.Read` / `SimulatedUnitJson.Read` call `SimulationJson.CheckSchemaVersion`, which throws `SchemaVersionException : Exception` (not an InvalidDataException) for a newer schema. A saved phantom or unit written by a newer Olympus (shared DB, multi-user) makes the `NewStudyViewModel` constructor throw (it reads synchronously, outside `Loading.Run`), so New Study cannot be opened at all, while the Phantoms tab lists the rest and logs a warning. `SimulationViewModel.NewStudy()` (SimulationViewModel.cs:97-99) calls `new NewStudyViewModel(Dialog)` with no `Try`, so the exception escapes the command (Ctrl+N / New Study button) onto the UI thread.
- Direction: one shared "try read a saved definition" helper (used by both view models and the units tab) that catches all three exceptions and logs once; this also removes the duplicated "built-ins then saved" listing code in NewStudyViewModel.ReadPhantoms/ReadUnits and PhantomsTabViewModel.ReadPhantoms.
- Confidence: high for the exception-type mismatch (read SimulationJson.cs:25-35 and both Readable methods); not run.
- **Verification:** CONFIRMED, severity P2. `NewStudyViewModel.Readable<T>` (`ViewModels/Simulation/NewStudyViewModel.cs:~240-255`) catches only `InvalidDataException` and `JsonException`; `PhantomJson.Read` / `SimulatedUnitJson.Read` first call `SimulationJson.CheckSchemaVersion` (`Olympus.Simulation/Phantoms/SimulationJson.cs:24-35`), which throws `SchemaVersionException : Exception` (:9) for `found > current`. `ReadPhantoms`/`ReadUnits` run in the constructor (:84-87) synchronously; `SimulationViewModel.NewStudy()` (:97-99) constructs it with no Try. `PhantomsTabViewModel.Readable` (:96-111) and `SimulatedUnitsTabViewModel` do catch `SchemaVersionException`, which shows the case is anticipated. **Correction:** the exception does not end the app: `Services/CrashHandler.cs:81-104` handles `Dispatcher.UIThread.UnhandledException`, logs it, sets `Handled = true` and shows the generic "Olympus ran into a problem" message (only a burst of errors closes the app). Effect is "New Study cannot be opened, generic error box", not a crash.

### A24-11 · PERF · P3 · Saved unit JSON is parsed twice per unit when New Study opens
- Where: `ViewModels/Simulation/NewStudyViewModel.cs:224-225`
- Evidence: `.Where(u => Readable(u.ParametersJson, SimulatedUnitJson.Read)).Select(u => new UnitChoice(u.Name, ModalityName(SimulatedUnitJson.Read(u.ParametersJson).Modality), ...`
- Why it matters: each saved unit definition is deserialized and validated twice on the UI thread (and `PhantomJson.Write` re-serialises every built-in phantom each time).
- Direction: parse once (a helper returning the definition or null) and take the modality from it.
- Confidence: high.

### A24-12 · BUG · P3 · New Study phantom thumbnails are never disposed
- Where: `ViewModels/Simulation/NewStudyViewModel.cs:19-49, 254-262`
- Evidence: `phantom.Thumbnail = StudiesTabViewModel.LoadBitmap(path);` in `DrawThumbnailsAsync`; `PhantomChoice` and `NewStudyViewModel` are not IDisposable (compare `PhantomRow.Dispose`).
- Why it matters: each time the dialog opens it loads a Bitmap per phantom that is only reclaimed by the GC/finalizer; the background loop also keeps running and writing into a closed dialog's choices (the task is stored in `ThumbnailsTask`, which production code never observes, so an exception would also be lost).
- Direction: make the VM IDisposable (dialog close) and dispose bitmaps and stop the loop with a cancel flag, as `PhantomsTabViewModel` does.
- Confidence: medium (did not check how DialogManager disposes view models).

### A24-13 · CONSISTENCY · P3 · "Built-in"/"Mine" labels, modality names and the 2D-preview label are defined in several unrelated places
- Where: `ViewModels/Simulation/NewStudyViewModel.cs:38,67` (literals "Mine"/"Built-in"), `PhantomRow.cs:19-20` (constants), `SimulatedUnitRow.cs:39,41,83` (borrows `NewStudyViewModel.ModalityName`, `PhantomRow.BuiltInSource`, `EditSimulatedUnitViewModel.ScatterLabel`), `ReconstructionMethodViewModel.cs:43` vs `IterativeDetails.cs:17`
- Evidence: `public string Source => BuiltInKey is null ? "Mine" : "Built-in";` (twice in NewStudyViewModel) next to `PhantomRow.BuiltInSource`; `IrPreviewLabel = "IR preview (2D)"` and `Preview2DText = "IR preview (2D)"`.
- Why it matters: one concept, several definitions; row VMs depend on dialog VMs for formatting helpers, so a change of wording or enum member must be made in several files.
- Direction: a small `SimulationLabels` static (Source names, `ModalityName`, `ScatterLabel`, 2D-preview text) used by all rows and dialogs.
- Confidence: high.

### A24-14 · CONSISTENCY · P3 · Phantoms tab and Simulated Units tab are copy-pasted, and already differ (stale comment)
- Where: `ViewModels/Simulation/PhantomsTabViewModel.cs:94-134,139-186`, `ViewModels/Simulation/SimulatedUnitsTabViewModel.cs:83-117,122-180` (the Delete confirm block is a third/fourth/fifth copy in `StudiesTabViewModel.cs:232-250`, `StudyScreenViewModel.Actions.cs:181-190`, `StudyScreenViewModel.Recon.cs:309-317`)
- Evidence: near-identical `Readable`/`NotListed`, `ApplyX` (keep-selection tuple), `Select`, success-callback (`Reload(); Select(id); Saved?.Invoke`), `Delete` confirm dialog and `DeleteNow`. Units tab line 113: "The unit selected before, or the first one (as the Phantoms tab does)" but `PhantomsTabViewModel.ApplyPhantoms` (line 130) has no `?? rows.FirstOrDefault()`.
- Why it matters: the comment contradicts the code: with no prior selection the Phantoms tab shows an empty preview pane while the Units tab selects the first row. Every fix (e.g. the SchemaVersionException handling, finding 10) must be repeated in 3 places.
- Direction: a shared generic "saved-or-built-in list tab" base or helper (`SavedDefinitionList<TRow>`: read, keep selection, delete-with-confirm), and decide once whether the first row is auto-selected.
- Confidence: high.

### A24-15 · PERF · P2 · Studies list read does one reconstructions query (plus file checks) per study
- Where: `ViewModels/Simulation/StudiesTabViewModel.cs:113-129`
- Evidence: `foreach (var study in SimulationManager.All()) { var reconstructions = SimulationManager.Reconstructions(study.Id); ... Directory.Exists(folder) ... store.RawDataNotOnThisComputer(study.Uid)`
- Why it matters: N+1: one SELECT per study (each loading every reconstruction's `ParametersJson`) plus two filesystem probes per study, on every Reload (F5, Back to Studies, after each delete/duplicate/create). `Loader.RunInline` is true ("the app never sets it to false"), so all of it runs on the UI thread; the list stalls as studies accumulate. `SimulationManager` has no bulk reconstructions query (grep of `Models/Simulation/SimulationManager*.cs`).
- Direction: add `SimulationManager.ReconstructionsByStudy()` (one `SELECT ... ORDER BY StudyID`) grouped in memory (or a summary query with the default reconstruction and size sums only; the row needs the parameters only for the study screen), and do the folder checks lazily or on the thread pool.
- Confidence: medium (did not measure; SimulationManager.Reconstructions body not read beyond its signature).

### A24-16 · BUG · P2 · Delete cancels the pending notes and set-up autosaves before knowing the delete succeeded
- Where: `ViewModels/Simulation/StudyScreenViewModel.Actions.cs:193-201`
- Evidence: `_notesAutosave?.Cancel(); _setupAutosave?.Cancel(); _setupTimer?.Stop(); ... if (Try("Delete", () => SimulationManager.Delete(id), ...)) Back();`
- Why it matters: the pending (not yet saved, up to ~1 s old) notes and Set-up edits are discarded first. If `SimulationManager.Delete` then refuses or fails (the code comment names the delete-while-shared refusal, a client account, a locked DB), `Try` toasts and the screen stays open showing text that was never saved; leaving the screen later saves nothing for those edits.
- Direction: cancel the autosaves only inside the success path (after `Delete` returns, before `Back()`), or flush them first and let `Delete` decide.
- Confidence: medium (traced; did not read `DraftAutosave` or `SimulationManager.Delete`).
- **Verification:** CONFIRMED, severity P3. `StudyScreenViewModel.Actions.cs:193-201` (`DeleteNow`) calls `_notesAutosave?.Cancel()`, `_setupAutosave?.Cancel()`, `_setupTimer?.Stop()` before `Try("Delete", () => SimulationManager.Delete(id), ...)`; `DraftAutosave.Cancel` (`Models/Simulation/DraftAutosave.cs`) just drops `_pending`. `SimulationManager.Delete` (`Models/Simulation/SimulationManager.cs:242-254`) can throw: `ClientAccess.EnsureCanEdit`, `CanDelete` (:70-76, a physicist may delete only their own study, while `SaveDraft` :132-139 has no owner check, so a physicist can edit a colleague's Draft but not delete it), and `DeleteRefusal`. On failure the screen stays with the unsaved text and nothing re-queues it. **Correction:** the claim omits the confirmation dialog, which makes the window much smaller than "up to ~1 s old"; severity P3. Fix (cancel only after Delete succeeds, or Flush first) is fine; Flush-first is simplest and matches `Duplicate` (:154-155).

### A24-17 · BUG · P3 · StudyRow.DurationText can show "60 s"
- Where: `ViewModels/Simulation/StudyRow.cs:114-117`
- Evidence: `$"{Math.Floor(seconds / 60):0} min {seconds % 60:0} s"` (and `{seconds:0} s` below 60)
- Why it matters: 119.6 s renders "1 min 60 s" (the seconds field is rounded, the minutes are floored); 59.6 s renders "60 s". Shown in the Studies preview Facts.
- Direction: round to whole seconds first (`var total = (int)Math.Round(seconds)`) and derive minutes and seconds from it; better, use one shared duration formatter (see -18).
- Confidence: high.

### A24-18 · CONSISTENCY · P3 · Two duration formatters and two byte-size formatters for the same study data
- Where: `ViewModels/Simulation/StudyRow.cs:114-117,132-141` vs `Services/Simulation/SimulationEstimates.cs:178-195`; used by `StudyDetails.cs:42-43`
- Evidence: Studies preview shows `Duration` as "1 min 5 s" (StudyRow.DurationText) while the Details tab shows "Acquired in" as "about 1 min" (SimulationEstimates.DurationText) for the same `Study.DurationSeconds`; `SimulationSizes.Size` ("0.0"/"0.00" MB, GB) vs `SimulationEstimates.SizeText` ("0.#" MB, GB).
- Why it matters: the same value appears in two wordings and rounding rules; a fix such as -17 has to be made twice.
- Direction: one `SimulationFormat.Duration(seconds, approximate)` and one `Size(bytes)`.
- Confidence: high (did not grep all callers of the Services helpers).

### A24-19 · PERF · P2 · `StudyStates.RecipeOf` (run for every StudyRow and every Set-up edit) parses the phantom and unit snapshots about six times
- Where: `ViewModels/Simulation/StudyStates.cs:98-151`; callers `StudyRow.cs:26,105,111`, `StudyScreenViewModel.Setup.cs:103`, `StudyScreenViewModel.cs:174`, `StudyDetails.cs:27`
- Evidence: `RecipeOf` calls `NameIn(PhantomSnapshotJson)`, `NameIn(UnitSnapshotJson)` (full `JsonDocument.Parse` each), then `TechniqueOf(study)` = `SimulationRequestMapper.Settings(study)` (which does `Phantom(study)` = `PhantomJson.Read` + validation, `Unit(study)`, `StudySettings.Defaults`, `StudySettings.Read`), then `LimitedKernelOf(study)` calls `TechniqueOf` again plus `KernelDetails.LimitedSentenceIn` / `LimitedSentence` (unit, kernel catalogue, system MTF). `DetailOf` uses only `recipe[0]` and `recipe[1]` (the two names).
- Why it matters: `StudyRow`'s constructor runs this for every study on every Studies reload and (finding 24) for every study on every study-screen Load; `RecipeText`/`SubtitleText` redo it on each read; `OnSetupChanged` runs it on every Set-up keystroke. Cost grows with studies x phantom size (the ACR phantom has 100+ regions), all on the UI thread.
- Direction: `StudyStates.NamesOf(study)` (a `Utf8JsonReader` scan that stops at `name`, or the names stored in columns) for `DetailOf`; compute the technique parts once per study (lazy field on `StudyRow`, or one `StudySettings` passed in) and call `LimitedKernelOf` only for the study screen.
- Confidence: medium-high (traced every call in the chain through `SimulationRequestMapper.Settings`; not measured; `StudySettings.Defaults/Read` bodies not read).

### A24-20 · PERF · P2 · Every job progress tick re-raises ~20 property notifications and command re-evaluations on the study screen
- Where: `ViewModels/Simulation/StudyScreenViewModel.Job.cs:51,203-226`; `StudyScreenViewModel.Recon.cs:134-156,268`
- Evidence: `RefreshJob` does `Job = job;` with a fresh `SimulationJobInfo` each time; `SimulationJobInfo` is a record that includes `Progress`, so it differs on every report (`SimulationJobs.ProgressIntervalMs` = 100); `partial void OnJobChanged(SimulationJobInfo? value) => RaiseReconstructionState();` raises 14 `OnPropertyChanged` plus 5 `NotifyCanExecuteChanged` and sets `Viewer.EmptyPaneText`; `[NotifyPropertyChangedFor(HasJob, IsQueued, Chip, ShowsJobStrip, HasReconstructionJob)]` adds 5 more.
- Why it matters: while an acquisition or reconstruction runs, up to 10 times a second the whole study screen (chip, primary, missing-files text, Reconstruct/Retry/Acquire Again/Primary commands) is re-evaluated although only `Progress` changed; only Kind/State/Stage changes affect those properties.
- Direction: keep progress in its own properties (JobPercent already exists) and call `RaiseReconstructionState` only when the job's Kind or State (or its presence) changes; e.g. compare `(Kind, State)` in `OnJobChanged`.
- Confidence: medium (traced Job assignment and the record shape; did not profile).

### A24-21 · PERF · P3 · The fingerprint JSON of each reconstruction is parsed 6+ times per study read
- Where: `ViewModels/Simulation/StudyScreenViewModel.Recon.cs:163-169,204`; `StudyScreenViewModel.Kernel.cs:16-17`; `KernelDetails.cs:48,56`; `IterativeDetails.cs:20`; `StudyDetails.cs:48`
- Evidence: `ApplyReconstructions` calls `ReconstructionSettings.Read`, `FingerprintIn(r.ParametersJson)` and `KernelDetails.LimitedSentenceIn` (another parse) per row; `MeasuredKernels()` (called per Apply, per Setup and per dialog) calls `FingerprintIn` per row again plus `MeasuredFrom` parse; `RefreshDetails` then runs `StudyDetails.Fingerprint`, which parses and calls `KernelDetails.Rows` and `IterativeDetails.Rows`, each parsing the same JSON again.
- Why it matters: the fingerprint holds per-rotation arrays (`historiesPerView`, `sigmaBinsPerView`); every Load (after each job, Set as Default, Delete) re-parses it for every reconstruction on the UI thread.
- Direction: parse a fingerprint once into a small `FingerprintView` (kernel part, iterative part, measured kernel, stages) cached on the `ReconstructionRow`, and let KernelDetails/IterativeDetails/StudyDetails/MeasuredFrom read from it.
- Confidence: medium (did not measure sizes).

### A24-22 · BUG · P3 · Preview re-render is fire-and-forget and can show the wrong window
- Where: `ViewModels/Simulation/StudyScreenViewModel.Preview.cs:120,185-196`
- Evidence: `partial void OnSelectedPreviewWindowChanged(PreviewWindow value) => _ = RenderPreviewAsync();` and `RenderPreviewAsync` has no version token or try/catch.
- Why it matters: two quick window changes start two thread-pool renders; whichever finishes last sets `PreviewBitmap`, so the older window can win and the combo box disagrees with the image. An exception in `RenderPng` or `new Bitmap(stream)` is lost with the discarded task (the other caller, `RunPreviewAsync`, awaits it outside `TryAsync`).
- Direction: a render counter like `_previewVersion` in the sibling code, and run the call through `TryAsync`.
- Confidence: medium (not run).

### A24-23 · CONSISTENCY · P3 · Reconstruct dialog is the only dialog of the page not registered with `Dialog.Register`
- Where: `ViewModels/Simulation/SimulationViewModel.cs:30-32` vs `StudyScreenViewModel.Recon.cs:225`
- Evidence: the page registers NewStudyView, GeneratorParametersView and EditSimulatedUnitView; `_dialog.CreateDialog(dialog)` is called with a `ReconstructViewModel`, and `grep -rn "ReconstructViewModel>" src` finds no registration (all tests use `AnswerReconstructDialog`, never a DialogManager).
- Why it matters: if the ShadUI host needs a registration the Reconstruct… dialog cannot show; if it falls back to the app `ViewLocator` (which maps `...ViewModels.Simulation.ReconstructViewModel` to `...Views.Simulation.ReconstructView`) it works but is the one exception to the page's convention.
- Direction: add `Dialog.Register<ReconstructView, ReconstructViewModel>()` beside the others (and a test that opens it through a real `DialogManager`).
- Confidence: low (cannot see ShadUI's resolution rules; no dotnet/ShadUI sources here).

### A24-24 · PERF · P2 · The study screen re-reads every study in full (snapshots and fingerprints) on each Load, and builds a recipe for each
- Where: `ViewModels/Simulation/StudyScreenViewModel.cs:145-148`; `Models/Simulation/SimulationManager.cs:44-54` (Columns, `All()`); `StudyRow.cs:26`; `StudyStates.cs:147-151`
- Evidence: `var browser = SimulationManager.All().Select(StudyRow.From).ToList(); var study = SimulationManager.Get(id);`
- Why it matters: `Load()` runs after every acquisition/reconstruction end, Set as Default, Delete reconstruction, Acquire Again and F5. Each time it SELECTs every study including `PhantomSnapshotJson`, `UnitSnapshotJson`, `FingerprintJson`, `ParametersJson`, then `StudyRow` parses both snapshots of every study just to build "phantom · unit" for a rail that is collapsed by default (`IsStudyBrowserExpanded` starts false). The opened study is also read twice (inside `All()` and by `Get(id)`).
- Direction: a lightweight `SimulationManager.Summaries()` (Id, Uid, Name, State, phantom/unit display names stored or derived once) for the browser, read only when the browser is expanded; take the open study from one `Get`.
- Confidence: high for the queries and parse path (read `Columns`, `All()`, `StudyRow`, `RecipeOf`); not measured.

### A24-25 · PERF · P2 · Each Set-up edit re-parses and validates the phantom and unit snapshots (several times) on the UI thread
- Where: `ViewModels/Simulation/StudyScreenViewModel.Setup.cs:95-118`; `StudyScreenViewModel.Preview.cs:214-239`; `Services/Simulation/SimulationRequestMapper.cs:83-99`
- Evidence: `OnSetupChanged` -> `RefreshEstimate(settled:false)` -> `SimulationRequestMapper.Request(stored, settings)` which calls `Unit(study)` and `Phantom(study)` (`PhantomJson.Read` of the stored snapshot), then `StudyStates.RecipeOf(copy)` (finding 19: `Settings(study)` twice and more snapshot parses); `Setup.Current()` is built three times per edit (Setup.cs:99, Preview.cs:217, `CtdiFor`).
- Why it matters: `_unit` is already cached by `ApplySetup`, yet every keystroke in a Set-up field deserialises and validates the whole phantom (100+ regions) and unit definition again; typing a kV or mAs feels slow on large phantoms.
- Direction: cache the parsed `PhantomDefinition` and unit beside `_stored` (invalidate when the snapshot changes) and pass them to a `Request(study, phantom, unit, settings)` overload; compute `RecipeParts` names from the cached definitions; build `Setup.Current()` once per edit.
- Confidence: medium (did not read `Unit()`/`ReadOrBuiltIn`/`Setup.Current`; the repeated `Phantom(study)` parse is traced).

### A24-26 · DEAD · P3 · Test-only members on the study screen: `PrimaryRequested` and `CurrentSettings`
- Where: `ViewModels/Simulation/StudyScreenViewModel.cs:133,195`; `StudyScreenViewModel.Setup.cs:57`
- Evidence: `grep -rn "PrimaryRequested" src` shows only the declaration, the raise and `Tests/.../SimulationPageTests.cs:152`; `grep -rn "CurrentSettings" src` shows only the definition and `StudySetupTests.cs:73,90`. The `PrimaryRequested` doc says "the job steps handle it", but nothing subscribes.
- Why it matters: production API that exists for tests only and a stale comment.
- Direction: delete both (tests can use `Setup.Current()`; assert on the command effects instead of the event).
- Confidence: high (grep over *.cs and *.axaml).

### A24-27 · CONSISTENCY · P3 · "Copy to clipboard and toast" is written three times
- Where: `ViewModels/Simulation/StudyScreenViewModel.Job.cs:132-144`, `StudyScreenViewModel.ReconFailure.cs:60-76`, `StudyScreenViewModel.Recon.cs:353-364`
- Evidence: each ends with `TryAsync("Copy ...", async () => { await CopyToClipboard(text); NotifyUser(...); }, failure: "The details could not be copied.")`; two of them build the same "Study/Seed/Recipe" lines.
- Direction: `CopyAsync(title, text, success)` plus `StudySummaryLines()` for the shared header lines.
- Confidence: high.

### A24-28 · BUG · P3 · Choosing a scan preset while a Set-up field is invalid does nothing but still shows the preset as selected
- Where: `ViewModels/Simulation/StudySetupViewModel.cs:280-304`
- Evidence: `if (_loading || value?.Preset is not { } preset || Current() is not { } current) return;` (`Current()` is null while any field `HasErrors`)
- Why it matters: with a typo in, say, mAs, picking "Adult Head" returns silently: no values change, no message, and the ComboBox keeps showing the new preset (nothing calls `Refresh`, which would put the matching/Custom choice back). The user believes the preset was applied.
- Direction: when `Current()` is null, either start from `_loaded` with the invalid fields reset, or show "Correct the values marked in red first" and call `Refresh()` to restore the picker.
- Confidence: medium (traced; UI behaviour not run).

### A24-29 · PERF · P3 · `UnitNumberField.Error` builds the range string on every read, even when the value is valid
- Where: `ViewModels/Simulation/EditSimulatedUnitViewModel.cs:44-53`; callers `StudySetupViewModel.cs:88,194,259`
- Evidence: `var range = string.Create(CultureInfo.InvariantCulture, $"{Min:0.###} to {Max:0.###}") + ...` runs before the `if (double.IsNaN(v) ...)` test; `HasError => Error is not null`.
- Why it matters: `StudySetupViewModel.HasErrors`/`Current()` evaluate `HasError` of 15 fields through freshly allocated `AllFields` concatenations, and `Current()` runs about three times per edit (Set-up, `RefreshEstimate`, `CtdiFor`) plus the view's bindings; each call formats 15 strings and a re-parse of every field.
- Direction: test validity first and build the message only for an invalid value; cache the parsed value per `Text` change.
- Confidence: high (read the getter); impact small per call.

### A24-30 · CONSISTENCY · P3 · Number fields parse with the invariant culture in Set-up and Edit Simulated Unit, with the current culture in Reconstruct
- Where: `ViewModels/Simulation/EditSimulatedUnitViewModel.cs:42` (`UnitNumberField.Value`, used by `StudySetupViewModel`) vs `ViewModels/Simulation/ReconstructViewModel.cs:153-157` (`TryInt`/`TryDouble` with `CultureInfo.CurrentCulture`); `GroundTruth*`, `ReconstructViewModel` ctor format the start values with `CurrentCulture`
- Evidence: `double.TryParse(Text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, ...)` vs `double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value)`
- Why it matters: on a comma-decimal locale "0,5" is rejected in Set-up and the unit dialog ("must be a number") but accepted in Reconstruct; the same typed string means different things per dialog. (The invariant choice is right for stored values; the typed-input rule should still be one function.)
- Direction: one `NumberInput.TryParse(text, ...)` used by all dialogs, with the culture policy decided once (accept both separators or use the UI culture consistently).
- Confidence: medium (no locale test run).

### A24-31 · DEAD · P3 · `StudyStates.RawDataChip` is never used; `StudyRow.RecipeText` is test-only
- Where: `ViewModels/Simulation/StudyStates.cs:70`; `ViewModels/Simulation/StudyRow.cs:104-105`
- Evidence: `grep -rn "RawDataChip" src` finds the declaration, the view's `x:Name="RawDataChip"` and `ShowsRawDataChip` (a different member); `grep -rn "\bRecipeText\b" src` finds only the definition and `StudiesTabTests.cs:131`.
- Why it matters: unused public members (the chip is drawn from XAML text instead), plus `RecipeText` recomputes the recipe on each read.
- Direction: delete `RawDataChip` or use it for the chip so the wording lives once; delete `RecipeText` (use `RecipeParts`).
- Confidence: high (grep over *.cs and *.axaml).

#### Files with no findings
- ViewModels/Simulation/SimulationCommands.cs
- ViewModels/Simulation/IterativeDetails.cs
- ViewModels/Simulation/StudyScreenViewModel.Focus.cs
- ViewModels/Simulation/StudyScreenViewModel.Pipeline.cs
- ViewModels/Simulation/StudyScreenViewModel.Kernel.cs
- ViewModels/Simulation/ReconstructionRow.cs
- ViewModels/Simulation/Workspaces/InstrumentWorkspaceViewModel.cs (all step constants are used elsewhere)
- ViewModels/Simulation/Workspaces/NotebookWorkspaceViewModel.cs
- ViewModels/Simulation/Workspaces/PipelineNode.cs
- ViewModels/Simulation/Workspaces/PipelineRunValues.cs

#### Not covered
None. All 43 files in the slice were read in full.

