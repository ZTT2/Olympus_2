# Code review notes: Views

Part of the [code review of 20 November 2026](README.md). Commit `0d8c37f`, version 2.9.3. Notes only: no code was changed.

Each finding: category, severity (P1 data loss or wrong regulated result or access failure; P2 wrong result or failed operation under stated conditions, or a significant maintainability or speed cost; P3 minor), where, evidence, why it matters, direction, confidence. A **Verification** line means a second, stronger model re-traced the claim against the code.

## A25: `Views`

Slice: 65 files under `Views/` (AdminView .. ReleaseNotesView). All files were read in full. Most files are thin
`.axaml` views with a trivial code-behind; the logic lives in the code-behind of DicomViewerView, DicomViewerWindow,
DocumentViewerView, InputPageEntryView, HomeView, DashboardView, MainWindow, QualityControlView and LoginView.

### A25-01 · BUG · P2 · DicomViewerView handles pointer and keys from dialogs hosted inside it (blackout editor changes the viewer's ActivePane, Escape/Delete swallowed)
- Where: `Views/DicomViewerView.axaml.cs:191-195` (`OnAnyPointerPressed`), `:202-227` (`OnKeyDown`), registered as Tunnel handlers at `:26-27`; dialog host at `Views/DicomViewerView.axaml:72`
- Evidence: `if (Vm is { } vm && (e.Source as Avalonia.Visual)?.FindAncestorOfType<DicomImageCanvas>(includeSelf: true) is { Pane: { } pane }) vm.ActivePane = pane;` and `if (Vm is not { } vm || e.Source is TextBox or Button or ListBoxItem or ComboBox or CheckBox or TabItem or NumericUpDown) return;` ... `case Key.Escape: vm.Tool = ViewerTool.Pointer; ... e.Handled = true;`
- Why it matters: `DicomViewerView` contains the viewer's `DialogHost` (`Manager="{Binding Dialog}"`), and `DicomViewerViewModel.SaveSeries` opens `SaveSeriesViewModel(Dialog, ...)` whose nested `InnerDialog` hosts `BlackoutEditorView` (`SaveSeriesViewModel.cs:102,239`). That editor contains its own focusable `DicomImageCanvas` with its own `BlackoutEditorViewModel.Pane`. Because the handlers are Tunnel handlers on the whole view and only exclude a short list of control types, (a) a click on the blackout canvas sets the viewer's `ActivePane` to the editor's pane (`OnActivePaneChanged` then re-attaches LUT handlers, flips `IsActive` off on the real pane); after the dialog closes the editor disposes that pane (`BlackoutEditorViewModel.cs:189-193`) but the viewer still points at it until the user clicks a real pane; (b) with the canvas focused, Up/Down/PageUp/PageDown/Space/Delete/Back/1-6 act on the viewer's active pane behind the modal dialog (steps its slice, deletes its selected annotation), and Escape is marked handled after switching tool, so the dialog's `DialogKeys` Escape-to-cancel binding (bubble phase) never runs. Space, T, Escape, Delete and Back also fire with Ctrl/Alt/Shift held because only the arrow/digit cases test `plain`.
- Direction: ignore events whose source is inside a `DialogHost` (`FindAncestorOfType<ShadUI.DialogHost>`), and in `OnAnyPointerPressed` only accept panes that are in `vm.Panes`. Apply `plain` to every shortcut case. A single `IsInsideDialog(Visual)` helper would also remove the "list of control types" guess.
- Confidence: medium. Traced the visual-tree placement and the VM wiring by reading; not run. Did not verify that the ShadUI `DialogHost` content stays a visual descendant of the host while open (assumed from standard ShadUI overlay design) nor whether focus can land on the blackout canvas other than by clicking it.
- **Verification:** CONFIRMED, severity P2. `Views/DicomViewerView.axaml.cs:25-26` registers `OnKeyDown` and `OnAnyPointerPressed` as Tunnel handlers on the whole view; `OnAnyPointerPressed` (:191-195) sets `vm.ActivePane` to the `Pane` of any `DicomImageCanvas` ancestor of the source, with no check against `vm.Panes`. The view's own `<shadUi:DialogHost Manager="{Binding Dialog}"/>` (`DicomViewerView.axaml:72`) hosts `SaveSeriesViewModel` (`DicomViewerViewModel.cs:436`), whose view has `<shadUi:DialogHost Manager="{Binding InnerDialog}"/>` (`SaveSeriesView.axaml:172`) hosting `BlackoutEditorView` with `<controls:DicomImageCanvas Pane="{Binding Pane}"/>` (`BlackoutEditorView.axaml:24`); `BlackoutEditorViewModel.Pane` is a separate `ViewerPaneViewModel` (:53,68) disposed on close (`SaveSeriesViewModel.cs:241-242`, `BlackoutEditorViewModel.Dispose`). `OnActivePaneChanged` (`DicomViewerViewModel.cs:131-142`) sets the real pane `IsActive=false` and rewires LUT/side-panel to the editor pane. Dialog content being a visual descendant of the host is what the project itself relies on (`QualityControlView.axaml.cs:99`, `TestSuitesView.axaml.cs:64` filter on `FindAncestorOfType<ShadUI.DialogHost>`), so the tunnel route reaches these handlers. **Correction:** part (b) is mis-stated: because the same click makes the editor pane the viewer's `ActivePane`, Up/Down/PageUp/Space/Delete/1-6 act on the editor's pane, not "the viewer's active pane behind the dialog" (they could reach a real pane only if focus lands on the editor canvas without a click). Tool keys and Escape do change the viewer's `Tool` behind the dialog. Escape being marked handled in tunnel suppressing the `DialogKeys` Escape KeyBinding (`DialogKeys.cs:67`) depends on Avalonia processing KeyBindings only for unhandled KeyDown (I believe so, not verifiable here). The missing `plain` check on Space/T/Escape/Delete/Back is real (:212-215). Fix direction (ignore sources inside a DialogHost, accept only `vm.Panes`) is right and matches existing project pattern.

### A25-02 · BUG · P2 · InputPageEntryView.OnCellKeyDown is `async void` with an awaited clipboard read and a table write, no try/catch
- Where: `Views/InputPageEntryView.axaml.cs:106` (signature), `:116-124` (paste branch)
- Evidence: `private async void OnCellKeyDown(object? sender, KeyEventArgs e)` ... `var text = await clipboard.TryGetTextAsync();` ... `if (table is not null) table.PasteText(text, key.Row!.Value, column); else page.PasteCellText(text, column);`
- Why it matters: any exception after the `await` (clipboard locked or unavailable by another process, `key.Row!.Value` on a table cell key without a row, `PageClipboard.ApplyTo`/`ApplyPaste` failing on unexpected clipboard text) has no awaiter and is rethrown on the UI synchronization context, which ends the app while the user is entering test results. This is a write path (paste edits stored test values) that bypasses the project's `Try`/`Attempt` convention for writes. `InputPageViewModel.ApplyPaste(result, null)` (`InputPageViewModel.cs:217`) also dereferences `table!` for page-cell pastes whose result carries `Drafts`, which would make a failure here plausible.
- Direction: split the paste branch into an `async Task PasteAsync(...)` wrapped in the VM's `TryAsync`/`AttemptAsync`-style helper (or a local try/catch that logs via `LogService.Error` and sets `page.Toast`); keep the handler itself synchronous and set `e.Handled` before launching it.
- Confidence: medium for the unguarded async-void; low that a concrete throwing input exists (did not trace `PageClipboard`).
- **Verification:** PLAUSIBLE, severity P3. `Views/InputPageEntryView.axaml.cs:106` is `async void OnCellKeyDown` (tunnel handler, :33); the Ctrl+V branch (:116-124) awaits `clipboard.TryGetTextAsync()` then calls `PasteText`/`PasteCellText` with no try/catch. But I found no concrete throwing input in the paste chain: table cell keys always carry a row; `column` comes from the definition so `PageClipboard.ApplyTo`'s `row<1||column<1` throw (`PageClipboard.cs:123,185`) is not hit; the page-cell overload (`:183-`) fills `CellDrafts`/`AmbiguousPageCells`, never `Drafts`/`AmbiguousCells`, so `ApplyPaste`'s `table!` (`InputPageViewModel.cs:217-219`) is never dereferenced on the page-cell path. What remains is whether Avalonia's clipboard read can throw (e.g. Windows clipboard held open by another process), which I cannot settle by reading. **Correction:** the exception would not "end the app": an `async void` continuation's exception goes to the UI dispatcher, where `Services/CrashHandler.cs:81-104` logs it, saves the open test draft (`TrySaveDraft`) and shows a generic message with `Handled = true`. The `table!` null-deref theory is refuted (see above). A local try/catch with a toast is still a reasonable hardening; severity P3.

### A25-03 · CONSISTENCY · P2 · The Site-details unit-count block and the whole unit-workspace markup are copy-pasted between EquipmentManagerView and ClientReportViewerView
- Where: `Views/EquipmentManagerView.axaml:62-143` vs `Views/ClientReportViewerView.axaml:64-145` (80 near-identical lines); unit header `EquipmentManagerView.axaml:302-336` vs `ClientReportViewerView.axaml:279-313`; picker/band blocks `:21-60` vs `:23-62`
- Evidence: both files contain the same 15 `<Grid Classes="CountRow">` rows bound to `XRayRoomCount`, `XRayPortableCount`, `FluoroRoomCount`, `FluoroCArmCount`, `FluoroMiniCArmCount`, `FluoroCathLabCount`, `CTCount`, `MRICount`, `UltrasoundCount`, `MammoRoomCount`, `MammoStereotacticCount`, `MammoMonitorCount`, `NMGammaCameraCount`, `NMPETCount`, plus `TotalUnitCount`.
- Why it matters: adding a modality or changing a label (for example "Cath Labs") must be made in two views and two view-model properties each, and a miss makes the read-only client page disagree with the physicist page. The ClientReportViewer comment itself says it is "the Equipment Manager's layout, read-only".
- Direction: extract a `SiteUnitCounts` UserControl (or a `ItemsControl` over a `ModalityCounts` collection with `Label`/`Count`/`Group`) and a `UnitHeader` control; the 15 parallel count properties would become rows built once in the shared base class both view models already inherit (they share `DesignsTabIndex` etc. overrides).
- Confidence: high for the markup duplication; did not diff the view-model count properties themselves.

### A25-04 · CONSISTENCY · P2 · ReferenceFieldEditor templates duplicated verbatim in two editor dialogs (and a subset in CtProtocolsView)
- Where: `Views/ReferenceComponentEditorView.axaml:14-99` and `Views/ReferenceModelEditorView.axaml:15-100`; subset at `Views/CtProtocolsView.axaml:79-100`
- Evidence: I diffed the two resource blocks (`diff <(sed -n 14,100p Component) <(sed -n 15,101p Model)`): identical, including `FieldTemplate`, the chip templates and `FieldSectionTemplate` (about 85 lines). The "Sections" ItemsControl and the "More details" Expander are also repeated (`:132-150` vs `:142-160`).
- Why it matters: a fix to field rendering (for example a new field kind or accessibility name) has to be applied in two or three places; the third copy (CtProtocols) already lacks the list/link kinds, so it has drifted.
- Direction: move `FieldTemplate` and `FieldSectionTemplate` into a shared `ResourceDictionary` (or a `ReferenceFieldSections` UserControl taking `Sections` and `MoreSections`) included by both editors; CtProtocolsView can reuse `FieldTemplate`.
- Confidence: high.

### A25-05 · CONSISTENCY · P2 · Status chips are built as four sibling Borders with an IsVisible each, repeated about 14 times (and built per row in the QC grid)
- Where: `Views/ClientReportViewerView.axaml:289-313`, `Views/EquipmentManagerView.axaml:312-336`, `Views/CtProtocolsView.axaml:54-76`, `Views/FollowUpsView.axaml:108-125`, `Views/QualityControlDetailView.axaml:100-125`, `Views/QualityControlGridView.axaml:72-97`, `:144-169`, `:212-237` (the last is inside the per-check row template)
- Evidence: e.g. `<Border Classes="StatusBadge Pass" IsVisible="{Binding IsDoneInLimit}">...<LucideIcon Kind="CircleCheck" />...</Border>` followed by Fail, Missed, Pending siblings, each repeating `StackPanel + LucideIcon + TextBlock`.
- Why it matters: the same chip is written in at least three different ways: this four-border pattern, class toggles on one border (`DashboardView.axaml:294-301` `Classes.Fail`/`Classes.Warning`; `PerformanceAveragesView.axaml:71-76`), and a single border with `Classes.Accent`. In the QC day grid every check row (units x checks, hundreds on a busy site) builds four borders with icons and text and hides three, which is the cost `PageCellTemplateSelector`'s own comment warns about. Keeping icon and colour in sync across the copies is manual (Warning icon for "out of limit" in QC detail vs Fail colour in grid).
- Direction: one `StatusChip` control (`Kind` enum Pass/Warning/Fail/Pending/Neutral, `Text`) that picks the icon and style class itself, bound to one state property per row; the VMs already expose the booleans, so a `Kind`-valued property per VM replaces four `IsX` flags.
- Confidence: high on duplication; medium on the performance claim (did not measure).

### A25-06 · CONSISTENCY · P3 · The XAML unit-workspace tab order is a hidden contract with `...TabIndex` constants in the view models
- Where: `Views/EquipmentManagerView.axaml:362-618` (tabs Details 0 .. Tasks 8, Components `IsVisible="{Binding Components.IsAvailable}"`), `Views/ClientReportViewerView.axaml:325-438` (Shielding Designs 4, Reports 5, Images 6)
- Evidence: the comment at `ClientReportViewerView.axaml:323-324` says "ClientReportViewerViewModel's tab indexes rely on it"; the VM side is `EquipmentManagerViewModel.ReportsAndDesigns.cs:25-40` (`ComponentsTabIndex => 7`, `TasksTabIndex => 8`, `ReportsTabIndex => 4`, `ServiceLogTabIndex => 6`) and `ClientReportViewerViewModel.cs:28-32` overriding them.
- Why it matters: inserting or reordering a `TabItem` silently makes `EnsureLoaded()` / `Load()` run for the wrong tab (data never loads, or loads for the wrong panel), with no compile-time or test-time signal in this file. The hidden Components tab keeps its index even when not available.
- Direction: key tabs by a name instead of an index (`TabItem Tag`/an enum bound through a converter) or load each tab from its own `TabItem.IsSelected` binding.
- Confidence: medium (matches checked; did not search for a test that pins the order).

### A25-07 · CONSISTENCY · P3 · DosimetryView re-implements DoseReportPanel's read-only report layout
- Where: `Views/DosimetryView.axaml:133-199` vs `Views/DoseReportPanel.axaml:11-63`
- Evidence: both lay out Results, Values used, Calculation and Notes lists from the same `DoseReportDisplay` (`Results`, `Inputs`, `Steps`, `HasNotes`, `Report.Notes`), each with its own `GroupLabel` and string `ItemsControl` templates.
- Why it matters: the two have already diverged (the page pane shows MRN, exam date, exam type and site; `DoseReportPanel`, used by the Client Report Viewer, shows a combined title/patient line and no site or exam date), so a client sees a different report from the physicist for the same record, and a change to the calculation display must be made twice.
- Direction: host `<views:DoseReportPanel DataContext="{Binding Selected}"/>` in DosimetryView and add the missing rows to the panel once.
- Confidence: high on the duplication; the intended difference between the two audiences was not verified.

### A25-08 · BUG · P3 · QualityControlView's Escape handler omits the dialog and Handled checks that its sibling pages use; `IsDialogOpen` is test-only here
- Where: `Views/QualityControlView.axaml.cs:37` (handler registered with `handledEventsToo: true`), `:86-88` (`IsDialogOpen`), `:90-102` (`OnKeyDown`); siblings `Views/TestSuitesView.axaml.cs:51-64` and `Views/ReportTemplatesView.axaml.cs:56-69`
- Evidence: QC: `if (source?.FindAncestorOfType<ShadUI.DialogHost>(includeSelf: true) is not null) return; page.ShowAllUnitsCommand.Execute(null); e.Handled = true;`. TestSuites: `if (e.Handled ...) return; if (IsDialogOpen() || (e.Source as Visual)?.FindAncestorOfType<ShadUI.DialogHost>(includeSelf: true) != null) return;`. I grepped `IsDialogOpen` over the repo: the QC method is called only from `Tests/.../QcPageLayoutTests.cs:140`.
- Why it matters: with a dialog open on the single-unit QC page (for example Edit check), Escape closes the dialog, and if the event source has already been detached from the host by the time the event bubbles to the `TopLevel` handler, the ancestor test returns null and the same keypress also exits the single-unit view. The handler deliberately ignores `Handled`, so it cannot tell that the dialog consumed the key. The page-level `IsDialogOpen` that should protect against this is dead in production.
- Direction: call `IsDialogOpen()` in `OnKeyDown` as the siblings do, and extract the "dialog overlay is showing" heuristic (three copies) into one helper on the shell or a `DialogHost` extension.
- Confidence: low-medium (depends on when ShadUI detaches the closing dialog; not run).

### A25-09 · SPAGHETTI · P3 · DashboardView code-behind performs shell navigation with its own page switch, parallel to the `OpenBoards` delegate
- Where: `Views/DashboardView.axaml.cs:33-50` (`OnOpenRequested`); compare `ViewModels/HomeViewModel.cs:131-135` (`dashboard.OpenBoards = GoToBoards`) and `:297-306` (`OpenSearchHit`)
- Evidence: `if (this.FindAncestorOfType<HomeView>()?.DataContext is not HomeViewModel home) return; switch (destination.Page) { case ApplicationPageNames.EquipmentManager: home.GoToEquipmentManager(); if (home.CurrentView is EquipmentManagerViewModel equipment) equipment.Reveal(...)`
- Why it matters: Dashboard needs "open Boards" through a delegate injected by the shell but "open Equipment Manager / Test Equipment / Follow-ups" through an event handled in the view that climbs to `HomeView`; the destination-to-command mapping is a third copy next to `OpenSearchHit`. It also calls the public method `GoToEquipmentManager()` for one case and `GoToTestEquipmentCommand.Execute(null)` for the others, and the view is the only thing between the page and the shell, so a Dashboard hosted anywhere other than under `HomeView` (tests) silently does nothing.
- Direction: add `HomeViewModel.OpenDestination(DashboardDestination)` (reusing `Reveal`) and give the dashboard one delegate, as with `OpenBoards`, so the view has no navigation code.
- Confidence: high on the description; consequence is maintainability only.

### A25-10 · PERF · P3 · HomeView rebuilds the global search index on every focus of the search box
- Where: `Views/HomeView.axaml.cs:56` (`OnSearchGotFocus` -> `RefreshSearchIndex()`), `:83` (`OnSearchListTapped`); the callee `Models/GlobalSearch.cs:41-100`
- Evidence: `private void OnSearchGotFocus(object? sender, FocusChangedEventArgs e) => ViewModel?.RefreshSearchIndex();`; `BuildIndex` reads all sites, all units and one query over every row of `TestSessions` (`SELECT ... FROM TestSessions ORDER BY TestDate DESC, ID DESC`).
- Why it matters: every Ctrl+K or click into the box re-reads the whole database (several years of generated demo results are mentioned in AdminView's text), even when nothing changed; it runs off-thread via `Loading.Run` so it does not freeze the UI, but it repeats the work and can flash the load-error banner on a transient failure. Separately `OnSearchListTapped` opens `SelectedHit` for any tap inside the list, including its scrollbar or padding, where the selection is whatever the arrow keys last left (initially the first result).
- Direction: keep the index until a data-changed signal (or a timestamp check) and rebuild lazily; tap handling should resolve the hit under the pointer (`(e.Source as Control)?.DataContext as SearchHit`).
- Confidence: medium (did not check whether `Loading.Run` coalesces repeated calls).

### A25-11 · PERF · P3 · DicomViewerView walks the ribbon's visual tree on every layout pass
- Where: `Views/DicomViewerView.axaml.cs:32` (`RibbonTabs.Ribbon.LayoutUpdated += ... UpdateStatusLineWidth()`), `:43-58`
- Evidence: `foreach (var tab in ribbon.GetVisualDescendants().OfType<TabItem>()) { ... tab.TranslatePoint(new Point(tab.Bounds.Width, 0), ribbon) ... }`
- Why it matters: `LayoutUpdated` is raised after each layout pass of the window, not only when the ribbon changes, so while a cine loop or a slider changes text in the viewer the whole ribbon tree is enumerated and transformed each frame, to recompute a width that only changes when the ribbon or the window size does. It is guarded against redundant property sets but not against the walk.
- Direction: recompute from `Ribbon.SizeChanged` and the ribbon tab selection/visibility change instead of `LayoutUpdated`, or cache the tab headers' `TabItem` list once.
- Confidence: medium (assumes Avalonia's `LayoutUpdated` semantics; not profiled).

### A25-12 · CONSISTENCY · P3 · DicomViewerWindow duplicates its size-cap maths and its "open in new window" preamble
- Where: `Views/DicomViewerWindow.axaml.cs:54-64` (`MinimumSize`) and `:108-118` (`InitialSize`); `:131-140` (`OpenAsync`) and `:149-155` (`OpenSimulatedAsync`)
- Evidence: both size functions end with `width = Math.Min(width, area.Width / scaling * 0.95); height = Math.Min(height, area.Height / scaling - 48);`; both open methods start with `if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return;` then `new DicomViewerViewModel(...)`, `Show(owner, vm)`.
- Why it matters: the 0.95 and 48 constants must stay equal for the minimum to never exceed the initial size; they are repeated literals.
- Direction: one `CapToScreen(width, height, workingArea, scaling)` and one private `OpenWindowAsync(Func<DicomViewerViewModel, Task> load, ViewerHostOptions options)`.
- Confidence: high.

### A25-13 · CONSISTENCY · P3 · InputPageEntryView shows the import preview through the ancestor `TestSessionEditorView`, catching an exception for a repeat registration
- Where: `Views/InputPageEntryView.axaml.cs:48-52` (`ExportAvailable` from the ancestor type), `:75-88` (`ShowImportPreview`), `:80-81`
- Evidence: `var owner = this.GetVisualAncestors().OfType<TestSessionEditorView>().FirstOrDefault()?.DataContext as TestSessionEditorViewModel; if (owner is null) return Task.FromResult(false);` and `try { dialog.Register<MeterImportPreviewView, MeterImportPreviewViewModel>(); } catch (ArgumentException) { /* The session can import more than one table. */ }`
- Why it matters: the reusable page-entry control is coupled to one specific host view; outside it (the designer preview or View Suite) the "Import Meter File..." button remains enabled when `CanImport` is true, but after the user picks a file the preview silently resolves to `false` and nothing happens, with no message. Using exceptions to detect an already-registered dialog hides real registration errors of the same type.
- Direction: let the host pass an `IMeterImportHost` (or have `PageTableViewModel.CanImport` be false when no host is wired) and register the dialog once when the session editor is created.
- Confidence: low-medium (did not check whether `_import` is ever non-null in the designer preview).

### A25-14 · PERF · P3 · InputPageEntryView recomputes navigation inputs and scans the visual tree per keypress
- Where: `Views/InputPageEntryView.axaml.cs:108-115` (per-key setup), `:144-149` (shape), `:156` and `:168-174` (`FocusCell`)
- Evidence: every KeyDown, including ordinary typing, runs `PageKeys.TryParse`, `Definition.Tables.FindIndex`, `page.Cells.ToList().IndexOf(cell)` before the key is classified; for a navigation key it calls `page.ToKeys()`, `PageRowRule.HighestStoredPosition(values, ...)` per table and builds a `PageNavigationShape` with LINQ; `FocusCell` runs `this.GetVisualDescendants().OfType<Control>().FirstOrDefault(...)` over the whole page.
- Why it matters: the pages are large (the `PageCellTemplateSelector` comment cites about 500 cells), so each Tab or Enter enumerates thousands of visuals and rebuilds the full key map; typing a character pays the `ToList()` of all page cells. It is a latency cost during data entry, not a correctness problem.
- Direction: classify the key first and return for non-navigation keys; keep a cell -> control map (the template could register the control in `PageCellViewModel`), and cache the `PageNavigationShape` until the page's row counts change.
- Confidence: medium (did not measure).

### A25-15 · DEAD · P3 · Unused names, and view-local helper types and constants
- Where: `Views/DashboardView.axaml:503` (`ScheduleBoardsLine`), `:505` (`BoardFilterBox`), `:619` (`ChartsButton`); `Views/MeterImportPreviewView.axaml:20` (`MappingList`); `Views/DocumentViewerView.axaml.cs:158-300` (`WordRenderer` declared in the view file) with `880`, `72,64` and `PdfPageWidth` repeated in `DocumentViewerView.axaml:86,96` and `.cs:27,163`
- Evidence: I grepped the repo (`grep -rn "ScheduleBoardsLine\|BoardFilterBox\|ChartsButton" --include=*.cs --include=*.axaml`): only the declarations match. `MappingList` has no match outside its declaration; `ChangesList` is used by `MeterImportPreviewViewTests.cs:29`. The page width 880 and padding 72 are written in the Word page markup, the PDF page markup, `PdfPageWidth` and `WordRenderer.PageContentWidth = 880 - 2 * 72`.
- Why it matters: the names create generated fields that nothing uses; the duplicated page geometry means a width change in XAML silently breaks `SetOpeningZoom`'s fit calculation and the Word content width.
- Direction: delete the unused names; move `WordRenderer` to `Services/` (or `Controls/`) beside `DocxDocument` and share one `PageWidth` constant.
- Confidence: high (grep covered .cs and .axaml across the repo; Tests included).

### A25-16 · CONSISTENCY · P3 · HomeView lists 14 sidebar items by hand with a repeated tooltip and visibility binding
- Where: `Views/HomeView.axaml:48-184`
- Evidence: each `<shadUi:SidebarItem Content="X" Route="X" Command="{Binding GoToXCommand}" ToolTip.Tip="X" ToolTip.ServiceEnabled="{Binding !$parent[shadUi:Sidebar].Expanded}">` with an icon in `Viewbox`; the page list, the route names (note `Route="Resource"` with `Content="Resources"`) and the access checks (`CanUsePhysicistApplications`/`IsAdministrator` here, `CanOpenPhysicistApplications`/`CanOpenAdmin` in `HomeViewModel`) exist in two places.
- Why it matters: adding a page needs edits in the view, `ApplicationPageNames`, `HomeViewModel` and the page factory, and the access rule has to be written both as a visibility binding and as a command guard; a mismatch shows a menu entry that does nothing, or hides one a user can use.
- Direction: a list of `NavItem(Label, Route, Icon, Command, Section, AudienceFlags)` in `HomeViewModel` rendered by one `ItemsControl`, with the same flag used for visibility and for the guard.
- Confidence: medium (the sidebar control may not support item templates; not checked).

### A25-17 · PERF · P3 · MainWindow re-detects and logs the UI scale on every client-size change
- Where: `Views/MainWindow.axaml.cs:59-66` (`OnPropertyChanged` -> `ApplyScale(true)`), `:121-130`
- Evidence: `if (change.Property == ClientSizeProperty && IsVisible) ApplyScale(useClientArea: true);` and `ApplyScale` calls `UiScaleService.Update(...)` (which formats the `LastDetection` string each time) and, when the scale differs by 0.001, `LogService.Info(...)` and raises `ScaleChanged` to the other windows.
- Why it matters: in windowed mode `ComputeScale` is continuous in the client size, so dragging the window edge produces a log line and a scale event per pixel step; the viewer and side-panel windows re-apply their transforms each time.
- Direction: debounce (apply on `Dispatcher.Post` with a short timer) or only log at the end of the resize.
- Confidence: medium (did not check whether `LogService.Info` writes synchronously).

#### Files with no findings
Views/AdminView.axaml, Views/AdminView.axaml.cs, Views/AuditLogView.axaml, Views/AuditLogView.axaml.cs, Views/BlackoutEditorView.axaml.cs, Views/ClientReportViewerView.axaml.cs, Views/CtProtocolsView.axaml.cs, Views/DicomViewerWindow.axaml, Views/DoseReportEditorView.axaml, Views/DoseReportEditorView.axaml.cs, Views/DoseReportPanel.axaml.cs, Views/DosimetryView.axaml.cs, Views/EquipmentManagerView.axaml.cs, Views/ExistingFilesView.axaml, Views/ExistingFilesView.axaml.cs, Views/FollowUpsView.axaml.cs, Views/ImageSeriesDetailsView.axaml, Views/ImageSeriesDetailsView.axaml.cs, Views/ImageSeriesLinkView.axaml, Views/ImageSeriesLinkView.axaml.cs, Views/InstrumentEditorView.axaml, Views/InstrumentEditorView.axaml.cs, Views/LoginView.axaml, Views/LoginView.axaml.cs, Views/MainWindow.axaml, Views/MeterImportPreviewView.axaml.cs, Views/PageCellTemplateSelector.cs, Views/PageConflictView.axaml, Views/PageConflictView.axaml.cs, Views/PerformanceAveragesView.axaml.cs, Views/QcCheckEditorView.axaml, Views/QcCheckEditorView.axaml.cs, Views/QualityControlDetailView.axaml.cs, Views/QualityControlGridView.axaml.cs, Views/ReferenceComponentEditorView.axaml.cs, Views/ReferenceModelEditorView.axaml.cs, Views/ReleaseNotesView.axaml, Views/ReleaseNotesView.axaml.cs

(Files whose only issues are covered by findings above, such as EquipmentManagerView.axaml, ClientReportViewerView.axaml, DocumentViewerView.*, are listed in those findings.)

#### Not covered
None. All 65 files in the slice were read in full.

## A26: `Views`

Slice: Views/ReportTemplatesView .. Views/UnitImagesPanel (26 views, axaml + code-behind). Read in full.

### A26-01 · CONSISTENCY · P3 · Barrier table column layout is copy-pasted between header grid and row template
- Where: `Views/ShieldingDesignEditorView.axaml:1064-1078` (header) and `:1100-1114` (row template)
- Evidence: both declare the same 13 `ColumnDefinition`s (`1.5*, 1*, 2*, 1.2*, 0.6*/MinWidth, 0.5*, 0.5*, 0.65*, 1.8*, 0.95*, 1.35*, 1.05*, Auto`) by hand.
- Why it matters: the header and rows only line up while both lists stay identical; adding or resizing a column in one place (e.g. the method column, which already hosts three overlapping cells in column 8) silently misaligns headings from values.
- Direction: define the column set once (a `ColumnDefinitions` string resource, `Grid.IsSharedSizeScope` with `SharedSizeGroup` on Auto columns, or a small `BarrierTableColumns` style) and reuse it in header and row.
- Confidence: medium (not verified in a running UI; star-sized grids in separate panels align only because widths are equal).

### A26-02 · CONSISTENCY · P3 · Grid-size flyout repeats six near-identical buttons and a long `#FloorplanEditor.((vm:...)DataContext)` path 16 times
- Where: `Views/ShieldingDesignEditorView.axaml:288-320` (also `:224,236`)
- Evidence: six `<Button ... Content="1 cm" ... Command="{Binding #FloorplanEditor.((vm:ShieldingDesignEditorViewModel)DataContext).SetGridSizeCommand}" CommandParameter="0.01" />` rows differing only in label and parameter.
- Why it matters: every flyout binding needs the long relative path because a Flyout is outside the page's visual tree; each copy is a chance for a typo and adding a size means editing three attributes. The parameter strings are invariant-culture decimals parsed in `SetGridSize`.
- Direction: bind an `ItemsControl` to a `GridSizeOptions` list (label + metres) in the VM, or set `DataContext` of the flyout content once (`DataContext="{Binding #FloorplanEditor.DataContext}"`) and use plain `{Binding ...}` inside.
- Confidence: high that it is duplicated; not verified that `Flyout.Content` DataContext cannot be set (it can in Avalonia).

### A26-03 · CONSISTENCY · P3 · Floorplan property panel binds `double` model properties straight to `TextBox.Text`, while the Details tab uses string `...Text` properties with VM-side parsing
- Where: `Views/ShieldingDesignEditorView.axaml:312,401-448,571-574,619-622,648-649,759-765` (e.g. `Text="{Binding SelectedWall.X1}"`, `Text="{Binding Floorplan.GridSize}"`) versus `:844,957,962,1128-1135` (`RevisionText`, `PatientsPerWeekText`, `DistanceText`, `OccupancyText`)
- Evidence: `FloorplanWall._x1`, `FloorplanModel._gridSize`, `FloorplanSource._activityMBq` are `double` `[ObservableProperty]` fields (`Models/Floorplan.cs:46,397,574`) bound directly.
- Why it matters: direct double-to-text bindings use Avalonia's default converter with the current culture and no VM-side validation or trimming; the app never sets a fixed culture (grep for `DefaultThreadCurrentCulture` found only tests). In a comma-decimal locale "0.3" may parse as 3 or fail, and a partially typed "1." produces a binding error state. The sibling fields were deliberately given `*Text` parsers, so the two halves of the same editor behave differently. Inferred, not traced through Avalonia's converter.
- Direction: give the selected-item numeric fields the same `*Text` parse/format pattern (or one shared invariant/locale-aware numeric converter) used by the Details tab.
- Confidence: low-medium (Avalonia conversion behaviour not verified here).

### A26-04 · CONSISTENCY · P3 · Verification editor tables hard-code pixel column lists twice (header and row) and several fixed pixel sizes
- Where: `Views/ShieldingVerificationEditorView.axaml:249` vs `:265` (9 columns), `:421` vs `:442` (13 columns), `:633` vs `:647` (6 columns); fixed `RowDefinitions="380,*" ColumnDefinitions="*,440"` at `:303`
- Evidence: `ColumnDefinitions="28,150,96,96,96,96,96,96,96,120,96,170,*"` appears verbatim in the header grid and in the per-row `Grid`.
- Why it matters: header and row alignment depends on two hand-synchronised strings in each of three tables; a column added to one place misaligns every heading. Fixed 380/440 px and fixed-width columns ignore the text-size/UI-scale setting the Settings page offers, whereas the rest of the file uses `DynamicResource` spacing tokens (this file also mixes both styles).
- Direction: define each column string once (resource or `SharedSizeGroup` with `Grid.IsSharedSizeScope`) and use it in both header and row; move the 380/440 literals to design tokens like `VerificationTabBodyHeight`.
- Confidence: medium (layout not run).

### A26-05 · CONSISTENCY · P3 · Shielding page builds its site band inline although the shared `SiteBand` control exists and two sibling pages use it
- Where: `Views/ShieldingView.axaml:52-119`
- Evidence: comment `Built inline for now; unify with Views/Shared/SiteBand later.` and a hand-built `Border Name="ShieldingSiteBand"` with back button, photo, site combo, address/contact grid; `<views:SiteBand` is used at `Views/EquipmentManagerView.axaml:37` and `Views/ClientReportViewerView.axaml:39` (grep over `*.axaml`).
- Why it matters: three copies of the same band must be changed together (site switcher, thumbnail sizes, trimming); the Shielding copy has already diverged (it adds a design-goals box). `Tests/.../ShieldingPageLayoutTests.cs:193,365` look it up by name `ShieldingSiteBand`, so a swap needs the tests updated too.
- Direction: use `views:SiteBand` with `Switcher`, `Details`, `Actions` slots, putting the design-goals box in `Actions`.
- Confidence: medium (SiteBand slot suitability not verified beyond its 99-line markup).

### A26-06 · CONSISTENCY · P3 · Site Visit dialog shows the "nothing due" sentence twice, with the 30-day horizon hard-coded in view and view model
- Where: `Views/SiteVisitView.axaml:22-23`; `ViewModels/SiteViewModels.cs:191-195` (outside slice, read for the check)
- Evidence: line 22 `Text="{Binding Summary}"`, line 23 `IsVisible="{Binding HasNoItems}" Text="Nothing is due at this site in the next 30 days."`; `Summary` returns the same sentence when `Items.Count == 0`.
- Why it matters: with an empty plan both TextBlocks render the identical sentence one under the other. The "30 days" literal also lives in two places (view text, `Summary`, and the planner horizon), so changing the horizon leaves stale text.
- Direction: delete the second TextBlock (or make `Summary` return only the count line and keep one empty-state text bound to a single VM string built from the horizon constant).
- Confidence: high (traced `Summary` and `HasNoItems`; did not check `SiteVisit.Plan`'s horizon constant).

### A26-07 · CONSISTENCY · P3 · `isPhoto` (lower-case) binding while every sibling view model uses `HasPhoto`
- Where: `Views/SiteEditorView.axaml:109,113,123`; `ViewModels/SiteEditorViewModel.cs:70,96`
- Evidence: `IsVisible="{Binding isPhoto}"` / `public bool isPhoto => Photo != null;`; `UnitEditorViewModel.cs:161` and `SiteCard.cs:36` declare `HasPhoto` for the same concept.
- Why it matters: one concept, two names; a `HasPhoto`-based style or test written for the other editors will miss this one.
- Direction: rename to `HasPhoto` in `SiteEditorViewModel` and the three bindings.
- Confidence: high.

### A26-08 · DEAD · P3 · Empty `UserControl.Styles` block and hard-coded pixel values in the Site Summary dialog
- Where: `Views/SiteSummaryView.axaml:16-17`, `:27,:36,:49,:60,:75,:84,:106`
- Evidence: `<UserControl.Styles>\n    </UserControl.Styles>`; `MinWidth="280"`, `Margin="0,80"`, `Margin="0,0,12,0"`, `Height="280"` on both charts, `UniformGrid Columns="5"`.
- Why it matters: the empty block is dead markup; the literals bypass the design tokens (`SpaceMd`, `DialogBody...`) used on the neighbouring lines, so UI-scale/density changes miss these spots. Same pattern in `Views/SiteVisitView.axaml:28` (`Margin="0,8"`), `Views/SiteContactsView.axaml:25,33` (`Height="380"`, `Size="12"`), `Views/TestSessionEditorView.axaml:335,394,461` (`Margin="0,8"` x3), `Views/TaskEditorView.axaml:36,53,145,150` (`MinHeight="72"`, `Size="16"`, `Width="128"`, `Height="92"`; seven `MaxDropDownHeight="280"`), `Views/UnitEditorView.axaml:72,119,141` (`Size="16"`, `MinHeight="96"`, `Size="48"`) and `Views/SiteEditorView.axaml:114` (`Size="48"`).
- Direction: remove the empty block; move the repeated sizes to named resources.
- Confidence: high.

### A26-09 · CONSISTENCY · P3 · The Pass/Fail/Recorded/Pending status chip is hand-copied in several views while other pages build the same chip with a converter
- Where: `Views/TestEntryCard.axaml:90-109`, `Views/TestSessionEditorView.axaml:345-364` and `:543-559` (overall result variant), `Views/TestSessionEditorView.axaml:401-423` (instrument status, 4 more badges); converter-based variants: `Views/ShieldingView.axaml:324-325` (`ShieldingViewModel.VerificationResultChip`) and `Views/TestEquipmentView.axaml:127` (`SelectedStatusChip`)
- Evidence: four stacked `<Border Classes="StatusBadge Pass|Fail|Neutral|Pending" IsVisible="{Binding IsPass|IsFail|IsRecorded|IsPending}">` blocks, each with its own icon and `Text="{Binding Status}"`, repeated verbatim.
- Why it matters: one concept (a status badge with icon) is implemented three ways (inline quadruple-border, per-VM converter, per-row `ContentControl`). A change of icon, wording or colour class must be made in every copy, and the inline versions need four visibility flags on every view model.
- Direction: one `StatusChip` control (or a single `IValueConverter`/template keyed on a status enum) used by all of them; the VM exposes one status enum instead of `IsPass/IsFail/IsRecorded/IsPending`.
- Confidence: high that it is duplicated; not checked how many other views outside this slice repeat it.

### A26-10 · BUG · P3 · Testing dialog attaches view-model callbacks in `OnDataContextChanged` but never detaches them when the view leaves the tree
- Where: `Views/TestSessionEditorView.axaml.cs:62-79` versus `:116-141`
- Evidence: `_viewModel.ScrollRequested += OnScrollRequested; _viewModel.PropertyChanged += OnViewModelPropertyChanged; _viewModel.FolderPicker = PickExportFolder; _viewModel.ExistingFilesChooser = ChooseExistingFiles;` are only undone for the two events and only when DataContext changes; window `Closing` and area `PropertyChanged` are correctly paired in attach/detach.
- Why it matters: the view model keeps the view alive through its event list and the two delegates for as long as the VM lives; if a VM outlives its dialog (for example kept by a page after the dialog closes) a later `ScrollRequested` or export call would run against a detached view (`TestsScroll`/`TopLevel.GetTopLevel(this)` null), and the picker delegates are never cleared on DataContext change. Inferred from reading; I did not trace whether the dialog manager disposes the VM at close.
- Direction: subscribe in `OnAttachedToVisualTree` and unsubscribe in `OnDetachedFromVisualTree` (as already done for the window), and null the delegates there.
- Confidence: low.

### A26-11 · CONSISTENCY · P2 · "Is a dialog open?" visual-tree heuristic, `Run(command)` and the file-picker helpers are copy-pasted across page views
- Where: `Views/ReportTemplatesView.axaml.cs:56-58,90-95,97-120`; `Views/TestSuitesView.axaml.cs:51-53,103-108,110-158`; also `Views/QualityControlView.axaml.cs:86` (outside slice)
- Evidence: identical body in all three: `DialogLayer.GetVisualDescendants().OfType<Border>().Count(b => b.IsEffectivelyVisible && b.Bounds.Width >= DialogLayer.Bounds.Width - 1 && DialogLayer.Bounds.Width > 0) > 1` (the third copy says "as TestSuitesView does"); `Run(IRelayCommand)` is the same two lines in both slice files; `PickSavePathAsync`/`PickOpenPathAsync` differ only in title, extension and file type (4 pickers in TestSuitesView, 2 in ReportTemplatesView). Grep `bool IsDialogOpen` over `*.cs` found exactly these three.
- Why it matters: the heuristic infers "a dialog is showing" from ShadUI template internals (a second full-width visible `Border`). If a ShadUI update changes its template, three places break independently, and the designer shortcuts (Ctrl+Z undo, Ctrl+S, Ctrl+P publish) then fire underneath an open dialog. The key-routing logic of both pages (tunnel handler, Ctrl+Z always handled) is also near-duplicate.
- Direction: one helper, e.g. `DialogHostExtensions.IsDialogOpen(this DialogHost)` plus a `FilePickers.SaveAsync(visual, title, ext, type, name)`/`OpenAsync(...)` and a shared `Commands.TryRun(IRelayCommand)`; ideally ask the page's `DialogManager` for an "is open" state instead of reading visuals.
- Confidence: high that the code is duplicated; medium on the ShadUI-change failure (not verified against ShadUI source).

### A26-12 · BUG · P3 · Unit image list aligns columns with `Auto` widths in separate per-row grids (no shared size scope), so columns drift between rows
- Where: `Views/UnitImagesPanel.axaml:82` (header) and `:96` (row template); same duplicated header/row column string in `Views/UnitComparisonPanel.axaml:64,79`
- Evidence: `ColumnDefinitions="Auto,3*,1.2*,Auto,Auto,2*,1.5*"` on the header grid and on every row grid; no `Grid.IsSharedSizeScope`/`SharedSizeGroup` anywhere in the file (contrast `Views/TestEntryCard.axaml:32-35`, which does it correctly).
- Why it matters: each ListBox row is its own Grid, so the three `Auto` columns (DATE, IMAGES, SIZE) take the width of that row's own text ("980 KB" vs "12.4 MB", "9" vs "120"), and the remaining star columns (TITLE, KIND, SESSION, BASELINE) start at different x positions in different rows and in the header. The headings then do not line up with the values. Inferred from Avalonia grid semantics; not run.
- Direction: put `Grid.IsSharedSizeScope="True"` on the container and `SharedSizeGroup` on the three Auto columns in header and row, or use fixed/star widths for all columns (then also define the column string once, as in finding 01). Same for `UnitComparisonPanel` (all-star there, so only the duplication applies).
- Confidence: medium.

### A26-13 · CONSISTENCY · P3 · Photo picker block and the "Add image series" menu are defined separately in several views with diverging icons and names
- Where: photo block `Views/SiteEditorView.axaml:96-125` vs `Views/UnitEditorView.axaml:123-152` (identical except labels and `isPhoto`/`HasPhoto`); Add-image-series menu `Views/UnitImagesPanel.axaml:13-24` vs `Views/TestSessionEditorView.axaml.cs:260-265` (`ImageSeriesMenu`)
- Evidence: both menus use the labels "Add image series from DICOM files or a ZIP…" and "…from a folder…" but the DICOM item uses `Kind="FileUp"` in `UnitImagesPanel` and `LucideIconKind.ImagePlus` in `ImageSeriesMenu`; `UnitImagesPanel` has no "from the unit library" item. The comment at `UnitImagesPanel.axaml:11` says "Labels match the testing dialog's Data menu".
- Why it matters: the labels, icons and parameter strings ("files", "folder") are kept in sync only by a comment; they have already drifted on the icon (contrary to the "one icon, one meaning" rule stated in `ShieldingView.axaml:21`). The two photo blocks will drift the same way.
- Direction: a `PhotoPickerField` control for the two editors; and one `ImageSeriesMenu` (code or XAML resource) reused by `UnitImagesPanel`, with the library item hidden where not applicable.
- Confidence: high (compared the literals).

### A26-14 · CONSISTENCY · P3 · One `MenuFlyout` resource instance is attached to two buttons
- Where: `Views/UnitImagesPanel.axaml:13,33,150`
- Evidence: `<MenuFlyout x:Key="AddSeriesMenu" ...>` in `UserControl.Resources` used by `Flyout="{StaticResource AddSeriesMenu}"` on `AddSeriesButton` and on the empty-state button.
- Why it matters: a flyout instance has one `Target`; both buttons can be visible at once (toolbar is shown whenever `UnitSelected && CanEdit`, the empty-state button when `ShowEmpty && CanEdit`), so the second use re-targets the same popup. It works only because the two are never open together. Its `{Binding AddImageSeriesCommand}` items also depend on flyout DataContext inheritance, which `TestSessionEditorView` avoids by creating items per menu ("A MenuItem belongs to one menu"). Not run; behaviour in Avalonia 12 not verified.
- Direction: mark the resource `x:Shared="False"` (one flyout per use) or define the menu once through the shared helper from finding 13.
- Confidence: low.

### A26-15 · CONSISTENCY · P3 · Resource page repeats the detail-section template and nests a redundant visibility check
- Where: `Views/ResourceView.axaml:186-214` vs `:251-279` (identical `DetailSection`/`DetailRow` item templates); `:349-358`
- Evidence: the footer `Border` is visible via `MultiBinding And(IsResourcesView, HasSelectedResource)` and its only child `StackPanel` again has `IsVisible="{Binding IsResourcesView}"`.
- Why it matters: the model and component detail panes need the same fix twice (row label width, wrapping, empty styling); the inner `IsVisible` can never differ from the outer one, so it is dead markup that suggests a condition that does not exist.
- Direction: hoist the `DetailSection` DataTemplate into `UserControl.DataTemplates` (or a `DetailSectionsView`), delete the inner `IsVisible`.
- Confidence: high.

#### Files with no findings
- `Views/ResourceEditorView.axaml`, `Views/ResourceEditorView.axaml.cs`
- `Views/ResourceView.axaml.cs`
- `Views/SaveSeriesView.axaml`, `Views/SaveSeriesView.axaml.cs`
- `Views/ServiceCallEditorView.axaml`, `Views/ServiceCallEditorView.axaml.cs`
- `Views/SetPasswordView.axaml`, `Views/SetPasswordView.axaml.cs`
- `Views/SettingsView.axaml`, `Views/SettingsView.axaml.cs`
- `Views/ShieldingDesignEditorView.axaml.cs`, `Views/ShieldingVerificationEditorView.axaml.cs`
- `Views/ShieldingVerificationStartView.axaml`, `Views/ShieldingVerificationStartView.axaml.cs`
- `Views/ShieldingView.axaml.cs`
- `Views/SignTestView.axaml`, `Views/SignTestView.axaml.cs`
- `Views/SiteContactsView.axaml.cs`, `Views/SiteEditorView.axaml.cs`, `Views/SiteSummaryView.axaml.cs`, `Views/SiteVisitView.axaml.cs`
- `Views/SuiteViewerView.axaml`, `Views/SuiteViewerView.axaml.cs`
- `Views/TaskEditorView.axaml.cs`
- `Views/TestEntryCard.axaml.cs`
- `Views/TestEquipmentView.axaml`, `Views/TestEquipmentView.axaml.cs`
- `Views/UnitComparisonPanel.axaml.cs`, `Views/UnitComponentEditorView.axaml`, `Views/UnitComponentEditorView.axaml.cs`, `Views/UnitEditorView.axaml.cs`, `Views/UnitImagesPanel.axaml.cs`
- `Views/ReportTemplatesView.axaml` (only the shared findings 11 touch its code-behind)

#### Not covered
None. All 52 files in the slice were read in full.

## A27: `Views/Designer`

Slice: 66 files under `Views/Designer/` (read in full). Method: read every file, then traced callers/VMs with grep in `/home/claude/oly/src` (cannot build or run).

### A27-01 · BUG · P2 · Suite import/export file pickers are assigned twice with different filters; the pane's copy can drop `.zip`
- Where: `Views/Designer/SuiteListPane.axaml.cs:21-24,53-62`; `Views/Designer/VersionListPane.axaml.cs:18-21,24-32`; competing assignment in `Views/TestSuitesView.axaml.cs:21,32-33,110-121,148-158` (outside the slice)
- Evidence: `if (DataContext is SuiteListViewModel vm) vm.PickOpenPath = PickAsync;` with `FileTypeFilter = new[] { new FilePickerFileType("Test suite files") { Patterns = new[] { "*.json" } } }`; the page sets `vm.List.PickOpenPath = PickOpenPathAsync` with `SuiteFile = { "*.json", "*.zip" }`. `VersionListPane` likewise overwrites `vm.List.PickSavePath` (no `FileTypeChoices`, no zip) over the page's `PickSavePathAsync`.
- Why it matters: `SuiteListViewModel` is the DataContext of both panes (`TestSuitesView.axaml:72-73`, `DataContext="{Binding List}"`), so `List.PickOpenPath` and `List.PickSavePath` have two writers and the last DataContextChanged wins. `SuiteListViewModel` exports a suite with step pictures as `*.olympus-suite.zip` (`ViewModels/Designer/SuiteListViewModel.cs:373-378`) and `SuiteJson.ReadFile` reads zip or json. If the pane's picker wins, the Import dialog only offers `*.json`, so an exported zip cannot be picked; the export dialog loses its file-type list. Whichever wins also depends on event order.
- Direction: one owner for the pickers. Put the picker functions (Title, `SuiteFile` json+zip filter) in one place (the page, which already has them) and delete the `PickAsync` copies and the `DataContextChanged` assignments in `SuiteListPane` and `VersionListPane`.
- Confidence: medium. Traced both assignments and the filters; did NOT verify Avalonia's event order (which assignment runs last) or that the page's handler is not later re-run.
- **Verification:** PLAUSIBLE, severity P2. the double assignment is real. `SuiteListPane.axaml.cs:21-24` sets `vm.PickOpenPath = PickAsync` (filter `*.json` only, :53-61) and `VersionListPane.axaml.cs:18-21` sets `vm.PickSavePath = PickAsync` (no `FileTypeChoices`, `DefaultExtension="json"`, :24-32), both on `DataContextChanged`; `TestSuitesView.axaml.cs:29-33` sets `vm.List.PickSavePath`/`PickOpenPath` to its own pickers using `SuiteFile` = `*.json`,`*.zip` (:21). Both panes get `DataContext="{Binding List}"` (`TestSuitesView.axaml:72-73`), so `SuiteListViewModel` has two writers per property. Export names zips `.olympus-suite.zip` (`SuiteListViewModel.cs:378`) and import goes through `PickOpenPath` (:398-399). Which writer runs last depends on Avalonia's DataContext propagation order (parent's DataContextChanged vs the child binding updating) — not settleable by reading. **Correction:** none on the mechanism; add that `ReportTemplatesView.axaml.cs:33-34` sets `vm.List.PickSavePath` too while `VersionListPane` also serves Report Templates, so the same race exists there. Fix (single owner: the page) is right.

### A27-02 · PERF · P3 · InputPagesScreen turns every list reset into SelectedPage=null, so a refresh runs the whole-suite validator up to three times
- Where: `Views/Designer/InputPagesScreen.axaml.cs:22-26`; `ViewModels/Designer/InputPagesCardViewModel.cs:186-204,111-129,233-238`
- Evidence: `card.SelectedPage = (e.AddedItems.Count > 0 ? e.AddedItems[0] as PageCardRow : null)?.Item;` and `Refresh()` does `Pages.Clear(); Rows.Clear(); ... Rows.Add(...) per item; SelectedPage = keep...; NotifyDetail();`
- Why it matters: `Rows.Clear()` removes the list selection, the view's handler writes `SelectedPage = null` (-> `OnSelectedPageChanged` -> `NotifyDetail()` -> `SuiteValidator.Validate(_definition)`), then Refresh restores the selection (second `NotifyDetail`), then calls `NotifyDetail` itself (third). Every Add, Duplicate, Remove, Make Shared and scope switch pays this on a big suite. `Rows` is also a plain `ObservableCollection` filled item by item instead of `BulkObservableCollection.ReplaceAll` (house convention), so the list gets one change per page.
- Direction: make `Rows` a `BulkObservableCollection<PageCardRow>` + `ReplaceAll`, and let the view ignore selection changes that are caused by a collection reset (or set the selection in the VM only). Validate once per `Refresh`, not per property change.
- Confidence: medium. Traced the VM path; assumed Avalonia raises `SelectionChanged` (with empty `AddedItems`) when the bound items are cleared. Did not measure.

### A27-03 · BUG · P3 · InputPagesScreen leaves a stale highlighted row when the view model clears the selection
- Where: `Views/Designer/InputPagesScreen.axaml.cs:29-34`; `ViewModels/Designer/InputPagesCardViewModel.cs:146-150`
- Evidence: `if (e.PropertyName != ... || _card is not { SelectedPage: { } selected } card) return;` (a null selection returns before touching `PageList`)
- Why it matters: `SelectPage(id)` with an id that is not in the scope sets `SelectedPage = null` while the list keeps the previously highlighted row; the right pane then shows "Pick a page" while one row looks selected, and the ribbon commands (bound to `SelectedPage`) are disabled although a row looks chosen.
- Direction: on a null `SelectedPage` set `PageList.SelectedItem = null` (under a re-entrancy guard), or bind `SelectedItem` to a `SelectedRow` property.
- Confidence: medium. Traced the handler; did not trace every caller of `SelectPage`.

### A27-04 · BUG · P3 · Emptying the page name leaves an empty box that disagrees with the stored name
- Where: `Views/Designer/PageEditorView.axaml.cs:21-25` (compare `35-40`); `Views/Designer/PageEditorView.axaml:39`
- Evidence: `if (sender is not TextBox box || Editor is not { } editor || box.Text is not { Length: > 0 } text || text == editor.Page.Name) return;`
- Why it matters: the page name box is bound `Mode=OneWay`; clearing it and tabbing away hits the early `return`, so the box stays empty while `Page.Name` is unchanged and nothing restores it (the property does not change, so the binding never re-pushes). The cell label handler right below restores the old text in the same case.
- Direction: share one commit helper for "name/label boxes": blank or unchanged text resets the box to the stored value, otherwise `Rename(...)` and reset on refusal.
- Confidence: high (traced). Not verified: whether `Rename` also handles whitespace-only names (only `Length > 0` is filtered here).

### A27-05 · CONSISTENCY · P3 · Page name and cell label commit on lost focus through `Rename`, table and column labels bind live two-way
- Where: `Views/Designer/PageEditorView.axaml:39,121,188,367`; `Views/Designer/PageEditorView.axaml.cs:21-40`
- Evidence: page name and cell label: `Text="{Binding ... Mode=OneWay}" LostFocus=...`; table label `<TextBox Text="{Binding Label}" />` (line 121); column label `<TextBox Text="{Binding Label}" />` (line 188)
- Why it matters: the same kind of edit (rename a label) has two behaviours: the table/column setters run (and mark the draft edited, `PageTableEditorViewModel.cs:42-48`) on every keystroke, the page/cell ones once. Undo granularity and refusal handling differ, and `Rename` (the one path that also rewrites ids/formulas) is bypassed for tables and columns.
- Direction: pick one rule for labels (commit on lost focus through one `PageEditorViewModel.Rename`/`SetLabel`) and use it for page, table, column and cell labels.
- Confidence: medium. Did not check whether live per-key commit is wanted for undo snapshots.

### A27-06 · CONSISTENCY · P3 · The press / threshold / `DoDragDropAsync` / drop-line / "index counts the dragged item" plumbing is copied per view
- Where: `Views/Designer/OutlinePane.axaml.cs:391-438,153-181,486-503`; `Views/Designer/WalkthroughStepsPanel.axaml.cs:203-241,270-300,302-313,341-359`; the same `DragThreshold.Exceeded` pattern is also in `Views/ViewerSeriesTab.axaml.cs`, `Views/Reporting/BlockPalettePane.axaml.cs`, `Controls/BoardView.axaml.cs` (grep `DragThreshold.Exceeded`; not read)
- Evidence: both files keep `_press`, `_pressAt`, `_pressStep/_pressTest`, `ClearPress()`, an `async void` pointer-move handler and a `DropLine`; both convert a drop slot into a move index with "minus one when moving down" (`MoveIndex`, `GroupMoveIndex`, `position > from ? position - 1 : position`).
- Why it matters: every drag fix (see A27-07, A27-17) must be made in each copy; the two copies already differ in which child elements may start a drag (the Steps panel excludes TextBox/Button/Image, the Outline pane does not).
- Direction: one `DragReorderBehavior` (or helper beside `Controls/DragThreshold.cs`) taking a "can start from" predicate, a data format and an "insertion index -> final index" function; keep the pure maths (`DropTargetFor`, `MoveIndex`) as static helpers.
- Confidence: medium. Compared the two slice files in detail; only grepped the other three.

### A27-07 · BUG · P3 · `async void` handlers and a fire-and-forget task with incomplete exception handling
- Where: `Views/Designer/OutlinePane.axaml.cs:414-429`; `Views/Designer/WalkthroughStepsPanel.axaml.cs:95-99,216-233,302-339`, and `_ = PastePictureAsync(...)` at `:185`
- Evidence: `await DragDrop.DoDragDropAsync(press, data, DragDropEffects.Move);` inside `try { } finally { }` (no catch); `OnPickPictureClick`: `if (await PickImageBytesAsync() is { } bytes) await step.SetImageFromBytesAsync(bytes);` with no try/catch; `ReadBytesAsync`/`PastePictureAsync` catch only a fixed list (`IOException`, `UnauthorizedAccessException`, `InvalidOperationException`, `NotSupportedException`, `COMException`)
- Why it matters: any other exception from the file picker, `SetImageFromBytesAsync`, `AddStepWithPictureAsync` or the drag call goes to the UI-thread unhandled handler (`Services/CrashHandler.cs:84-103`: logs, saves the draft, shows a crash message and closes after a burst) instead of an inline notice; in the `_ =` paste case the exception is only logged by `UnobservedTaskException` (`CrashHandler.cs:75-79`) and the user sees nothing.
- Direction: route these through the house `TryAsync`/`AttemptAsync` helpers (or one `SafeAsync` wrapper that logs and raises `UserNotices.Warn`), and await the paste task inside the key handler's own try.
- Confidence: medium. Which exceptions `SetImageFromBytesAsync`/`AddStepWithPictureAsync` can throw was not checked; the handlers already exist as a safety net.

### A27-08 · DEAD · P3 · Test-only wrappers on `WalkthroughEditorPane` duplicate `WalkthroughStepsPanel`
- Where: `Views/Designer/WalkthroughEditorPane.axaml.cs:19-24`; originals at `Views/Designer/WalkthroughStepsPanel.axaml.cs:83-93`
- Evidence: `public static bool IsImageFileName(string? name) => WalkthroughStepsPanel.IsImageFileName(name);` and `AddStepWithPictureAsync` with the same body as the Steps panel's.
- Why it matters: grep of the whole repo (`WalkthroughEditorPane\.`, `\.AddStepWithPictureAsync`, `IsImageFileName`, `--include=*.cs --include=*.axaml`) finds callers only in `Tests/Olympus_2.Tests/Views/WalkthroughEditorPaneTests.cs:478,488,513`; production uses the Steps panel's members. The extra copy must be kept in sync and is a second API for the same thing.
- Direction: point the tests at `WalkthroughStepsPanel` (or the view model) and delete the two members.
- Confidence: high for "no production callers" (grepped `src`); tests were not changed.

### A27-09 · DEAD · P3 · The outline's text filter is unreachable in production but still guards dragging; doc comments describe controls the pane no longer has
- Where: `Views/Designer/OutlinePane.axaml.cs:394` and class comment `:86-91`; `ViewModels/Designer/OutlineViewModel.cs:155,158,270,603`
- Evidence: `if (_vm == null || !string.IsNullOrWhiteSpace(_vm.Filter)) return;` and the comment "with a filter box, Add Test, Duplicate and Remove ... Dragging is off while a filter is typed". `OutlinePane.axaml` has no filter box or buttons; the filter lives on the Find Tests tab (`FindTestsPane.axaml:13` binds `FindFilter`, "Independent of Filter").
- Why it matters: grep `Filter =` finds only `Filter = string.Empty` in production (`OutlineViewModel.cs:480,507`, `LibraryViewModel.cs:394`, `TestSuitesViewModel.cs:518`); non-empty values are set only in tests (`Tests/.../OutlinePaneTests.cs:79`, `OutlineTests.cs:175`, ...). So `FilterActive`, the filtered `Sections` build and this guard are dead outside tests, and the comment misleads about what the pane offers.
- Direction: remove `OutlineViewModel.Filter`/`FilterActive` and the guard (the Find Tests table covers filtering), and fix the class summary.
- Confidence: medium-high. Grepped `src` for assignments and for XAML bindings; did not read all of `OutlineViewModel`.

### A27-10 · DEAD · P3 · Stale doc comments in code-behind
- Where: `Views/Designer/EditTestScreen.axaml.cs:5` ("Definition and Walkthrough tabs"; the XAML has a third Preview tab, `EditTestScreen.axaml:66-68`); `Views/Designer/WalkthroughStepsPanel.axaml.cs:37` (the converter is said to take "its stored image path" as second value; `WalkthroughStepsPanel.axaml:96-99` passes `ImageBytes`); `Views/Designer/SuiteDraftPane.axaml.cs:5` (says "the outline (full width) with the suite header editor in a side column ... and the live problems list"; the XAML has a 2*:* outline/side-column grid, a Find Tests tab and problem badges, no live problems list).
- Evidence: see the three quotes above.
- Why it matters: comments contradict the code (the brief asks for what the code does).
- Direction: rewrite the three summaries.
- Confidence: high.

### A27-11 · CONSISTENCY · P3 · Origin tint is implemented three ways, with two class names for one style
- Where: `Views/Designer/OutlinePane.axaml:55-56` and `OutlinePane.axaml.cs:44-48` (`IsMake`/`IsModel`); `Views/Designer/ScopePane.axaml:170-174` with `ScopePane.axaml.cs:12-15` (`IsMakeOrigin`/`IsModelOrigin`); `ViewModels/Designer/ScopeViewModel.cs:217-222` (`OriginClass`)
- Evidence: `Classes.Make="{Binding IsMake}" Classes.Model="{Binding IsModel}" Classes.origin-make="{Binding IsMake}" Classes.origin-model="{Binding IsModel}"` (the same four bindings in both panes).
- Why it matters: `Styles/Controls.axaml:1114-1118` styles only `.OriginRow.Make/.Model`; `origin-make`/`origin-model` exist "as test hooks" (`ScopePane.axaml:169`) so every tinted row sets four classes. `ScopeViewModel.OriginClass` is used only by `Tests/.../ScopeComparisonTests.cs:144-145` (grep). Comparison is case-sensitive here but the origins dictionary is case-insensitive (`OutlineViewModel.cs:352`).
- Direction: one row template/converter for origin tinting, one class pair (drop `origin-*` or `Make/Model`), delete the unused `OriginClass`.
- Confidence: high for duplication and dead helper (grepped); medium that no other production style uses `origin-*`.

### A27-12 · CONSISTENCY · P3 · "Back To Suite Home" and parent-command lookups are wired in several ways (and silently inert outside the page)
- Where: own view model: `Views/Designer/EditTestScreen.axaml:14`, `ProblemsScreen.axaml:10`, `InputPagesScreen.axaml:33` (command pushed into the card VM); ancestor lookup: `PublishSuiteView.axaml:12-13`, `ScopePane.axaml:13-14`, `SuiteDraftPane.axaml:13-14`, `SuiteHomeView.axaml:14,23,44`, `FindTestsPane.axaml:61`, `OutlinePane.axaml:65`, `LibraryPane.axaml:45`; `$parent[UserControl]` instead of `$parent[views:TestSuitesView]`: `ProblemsScreen.axaml:73,117`, `WalkthroughOverviewPanel.axaml:54-62`, `WalkthroughStepsPanel.axaml:116-132`
- Evidence: e.g. `Command="{Binding $parent[views:TestSuitesView].((vm:TestSuitesViewModel)DataContext).BackToSuiteCommand}"` vs `Command="{Binding BackToSuiteCommand}"`.
- Why it matters: a pane that reaches into `TestSuitesView` has a hidden dependency on its host (the binding resolves to null and the button is dead if hosted elsewhere, which the compiled binding cannot catch); `SuiteHomeView.axaml:23` even reads the suite name from the page's `List.SelectedSuite.Name` instead of its own view model. `$parent[UserControl]` is correct only while no other `UserControl` sits between row and screen.
- Direction: pick one rule (child VM exposes the commands it needs, set by the page, as `InputPagesCardViewModel` and `VersionListViewModel.BackCommand` already do) and use it for navigation buttons.
- Confidence: medium. Behaviour today is correct in the single host; this is about fragility and uniformity.

### A27-13 · CONSISTENCY · P3 · Copy-pasted XAML blocks that differ by a name
- Where: `ProblemsScreen.axaml:60-82` vs `104-126` (identical item templates except Primary vs Outline); `PageEditorView.axaml:67-108` vs `326-356` (table and cell card headers); six formula editor + "Edit in a Larger Window" blocks `TestCalculationPanel.axaml:44-47,105-108,115-118,125-128` and `TestIdentityPanel.axaml:93-96,105-108`; Equipment / Notes / Manufacturer notes blocks `WalkthroughOverviewPanel.axaml:29-80,87-137,146-197`; five remove-confirmation strips sharing `RemoveConfirmText` and `CancelRemoveCommand` (`WalkthroughOverviewPanel.axaml:72,129,189`, `WalkthroughStepsPanel.axaml:143,153`) driven by separate `IsConfirmingRemove*` flags; also `LibraryPane.axaml:53-61`, `InputPagesScreen.axaml:146-154`, `SuiteDraftPane.axaml:145-153`, `ReleasesPane.axaml:201-209` confirm callouts.
- Evidence: e.g. `<controls:FormulaEditor x:Name="LimitMinEditor" Text="{Binding LimitMin}" Context="{Binding LimitContext}" />` + `ExpandFormulaCommand` with `CommandParameter="LimitMin"` repeated six times.
- Why it matters: a change to one block (validation hint, tooltip, accessibility name) has to be made in 2-6 places; the five flag pairs are flag soup in `WalkthroughEditorViewModel` (not read).
- Direction: small reusable controls: `FormulaField` (Text, Context, ExpandKey, BaseText), `ConfirmStrip` (Text, ConfirmLabel, ConfirmCommand, CancelCommand), and a shared problem-row template resource; a single `PendingRemoval` state for the walkthrough lists.
- Confidence: high for the duplication; the VM side was not read.

### A27-14 · CONSISTENCY · P3 · The formula reference is rendered two different ways
- Where: `Views/Designer/TestCalculationPanel.axaml:29-35`; `Views/Designer/FormulaDialogView.axaml:43-58`
- Evidence: flyout: `<SelectableTextBlock Text="{Binding FormulaReferenceText}" ...>`; dialog: `ItemsControl ItemsSource="{Binding GuideSections}"`. Both come from `FormulaGuide.Markdown` (`TestEditorViewModel.cs:465`, `FormulaDialogViewModel.cs:52`).
- Why it matters: the flyout shows the raw markdown (fenced code, table pipes, headings) as one block, the dialog shows parsed sections; two ways to read one guide.
- Direction: reuse the parsed `GuideSections` list in the flyout (or open the dialog's reference), and drop `FormulaReferenceText`.
- Confidence: medium. Did not render it; the markdown content was not opened beyond `FormulaGuide.cs`.

### A27-15 · CONSISTENCY · P3 · Namespace split and mirrored negative properties
- Where: `LibraryPane.axaml:9`, `ReleasesPane.axaml:9`, `SuitePreviewPane.axaml:4` are `Olympus_2.Views.Designer`; the other 29 views in the folder are `Olympus_2.Views`. Mirror properties instead of `!`: `PreviewIsNotDraft`/`PreviewIsDraft` (`SuitePreviewPane.axaml:19,32`), `HasNoPreview`/`HasPreview`, `HasNoFindRows`, `HasNoProblems`, `HasNoPages` (`InputPagesScreen.axaml:103,125` uses both `!HasNoPages` and `HasNoPages`), `HasNoLayers`, `IsNoSuitesVisible`/`IsNoMatchVisible`, versus `{Binding !HasSelection}`, `!HasImage`, `!IsOpen` used elsewhere.
- Why it matters: one concept (negated visibility) has two idioms; a view's CLR namespace depends on who wrote it, so `xmlns:views` lookups differ (`LibraryPane` has to import `Olympus_2.Views` for `TestSuitesView`).
- Direction: choose `!` in XAML and drop the mirror properties from the view models; put all designer views in one namespace.
- Confidence: high for the inconsistency (read); no behavioural bug.

### A27-16 · BUG · P3 · Releases empty state and detail panel are keyed to "has a selection", not "has releases"
- Where: `Views/Designer/ReleasesPane.axaml:104,113`; `ViewModels/Designer/ReleasesViewModel.cs:149,178-188`
- Evidence: `<StackPanel Classes="EmptyState" IsVisible="{Binding !HasSelection}">` ("No releases yet...") and `<StackPanel Grid.Column="1" ... IsVisible="{Binding HasSelection}">`
- Why it matters: reload selects the first release (`ReleasesViewModel.cs:182`), so today it only misleads if the selection is cleared (e.g. a modifier-click deselect in the list); then the pane claims "No releases yet" on top of a populated list and hides the details and actions' context.
- Direction: add `HasReleases` (`Releases.Count > 0`) for the empty state.
- Confidence: low. Did not verify whether the Avalonia `ListBox` can deselect in single mode here.

### A27-17 · BUG · P3 · Outline buttons can start a drag, and the click is lost
- Where: `Views/Designer/OutlinePane.axaml.cs:391-412`; compare `Views/Designer/WalkthroughStepsPanel.axaml.cs:206-210`
- Evidence: the press handler only skips buttons for the focus move (`(e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) == null`, line 401); the drag candidate is recorded for any header row not being renamed and any test row (`_press = e; ... _pressTest = row.Test;`), including a press on the chevron, Rename Group or Edit Test button.
- Why it matters: pressing "Edit Test" (or the group chevron) and moving the pointer more than 4 px before releasing starts a drag of that test or group and cancels the button click; dropping on the same place is a no-op, so the user sees nothing happen. The Steps panel excludes text boxes, buttons and images for exactly this reason.
- Direction: return early when the press source is inside a `Button` (or use the shared drag helper from A27-06 with a "can start from" predicate).
- Confidence: medium. Traced the handler order (tunnel press, moved with `handledEventsToo`); not exercised.

### A27-18 · BUG · P3 · View code-behind subscribes to, or hands delegates to, longer-lived view models without removing them on detach
- Where: `Views/Designer/InputPagesScreen.axaml.cs:13-18` (and `OutlinePane.axaml.cs:183-198`) subscribe to view-model events and only unsubscribe on DataContext change; `Views/Designer/SuiteListPane.axaml.cs:21-24` and `Views/Designer/VersionListPane.axaml.cs:18-21` set `vm.PickOpenPath`/`vm.PickSavePath` to delegates that capture the view and never clear them
- Evidence: `_card.PropertyChanged += OnCardChanged;` and `vm.PickSavePath = PickAsync;` with no `DetachedFromVisualTree` cleanup.
- Why it matters: if a view is ever discarded while its view model lives on (screen rebuilt, page recreated), the view model keeps it alive and keeps calling into it (the old pane's `TopLevel` lookup returns null, so the picker silently returns null). With today's single long-lived views the impact is small.
- Direction: clear in `OnDetachedFromVisualTree` (or move the picker to the page, see A27-01).
- Confidence: low. Did not check how often these views are re-created.

#### Files with no findings
`Views/Designer/EditTestScreen.axaml`, `FindTestsPane.axaml`, `FindTestsPane.axaml.cs`, `FormulaDialogView.axaml`, `FormulaDialogView.axaml.cs`, `InputPagePanel.axaml`, `InputPagePanel.axaml.cs`, `LeaveScreenView.axaml`, `LeaveScreenView.axaml.cs`, `LibraryPane.axaml.cs`, `LivePreviewPane.axaml`, `LivePreviewPane.axaml.cs`, `NewTestPatternView.axaml`, `NewTestPatternView.axaml.cs`, `OutlinePane.axaml`, `PreviewScreen.axaml`, `PreviewScreen.axaml.cs`, `ProblemsScreen.axaml.cs`, `PublishSuiteView.axaml`, `PublishSuiteView.axaml.cs`, `ReleasesPane.axaml.cs`, `SuiteDiffView.axaml`, `SuiteDiffView.axaml.cs`, `SuiteHomeView.axaml.cs`, `SuitePreviewPane.axaml`, `SuitePreviewPane.axaml.cs`, `SuiteSeedBanner.axaml`, `SuiteSeedBanner.axaml.cs`, `TestCalculationPanel.axaml.cs`, `TestComparisonPane.axaml`, `TestComparisonPane.axaml.cs`, `TestEditorPane.axaml`, `TestEditorPane.axaml.cs`, `TestIdentityPanel.axaml.cs`, `TestInputPanel.axaml`, `TestInputPanel.axaml.cs`, `TryDraftView.axaml`, `TryDraftView.axaml.cs`, `WalkthroughEditorPane.axaml`, `WalkthroughOverviewPanel.axaml.cs`, `WalkthroughPreviewPanel.axaml`, `WalkthroughPreviewPanel.axaml.cs`, `ScopePane.axaml.cs` (only covered by A27-11). Several of these appear in cross-file findings above (A27-12, A27-13, A27-15) as locations but have no defect of their own.

#### Not covered
Nothing: all 66 files were read in full. View-model files were read only where needed to trace a finding (`InputPagesCardViewModel`, `OutlineViewModel` parts, `PageEditorViewModel.Rename`, `ReleasesViewModel`, `SuiteListViewModel` export/import, `TestSuitesView.axaml.cs` pickers, `CrashHandler`); they are outside this slice.

## A28: `Views/Simulation`, `Views/Simulation/Panels`, `Views/Simulation/Workspaces`, `Views/Simulation/Workspaces/Notebook`

Slice: 77 files under `Views/Simulation` (dialogs, tab views, `Panels/`, `Workspaces/`). All 77 read in full. Mostly markup, so findings are about duplication, hidden coupling and lifetime rather than computation. No P1 found.

### A28-01 · CONSISTENCY · P2 · The Set-up chrome (Preview controls, lock note, no-set-up text, estimate) is copy-pasted into four views and has already drifted
- Where: `Views/Simulation/Panels/SetupPanel.axaml:15-45,56-72`; `Panels/InstrumentConsole.axaml:21-50,154-170`; `Workspaces/Notebook/NotebookSetupCells.axaml:66-93,230-238`; `Workspaces/PipelineInspector.axaml:44-73`; `Workspaces/PipelineSetupParts.axaml:78-93`; `Workspaces/PipelineWorkspaceView.axaml:25-33`
- Evidence: the same Preview Image button + Auto Preview checkbox (tooltip "Runs Preview Image again 600 ms after each change (saved for your account)"), the same lock callout (`Lock` icon + `SetupLockText` + "Duplicate to Change…" button) and the same four-row Time / Raw data / Compute / Dose grid with the identical hint "Approximate: the time comes from a short benchmark of this computer; the dose is a simulated CTDIvol, not a measurement." appear 3-4 times each. The Physics hint sentences are also duplicated between `PhysicsSection.axaml:28-53` and `PipelineSetupParts.axaml:31-72`, and the unit dialog words the same things differently (`EditSimulatedUnitView.axaml:70` "removes scatter and some primary" vs `PhysicsSection.axaml:53` "removes most scatter and a little primary (approximate model)"). `SetupPanel.axaml:12` still says "the five sections" while it hosts six (`:48-53`).
- Why it matters: a wording or behaviour change to the lock note, estimate or a physics hint (for example a new row in the estimate, or a changed Auto Preview delay) has to be made in four to six places; one missed copy gives a workspace that shows a different message or tooltip than the others. The existing wording drift shows this already happens.
- Direction: extract small UserControls bound to `StudyScreenViewModel` / `StudySetupViewModel`: `SetupPreviewControls`, `SetupLockNote`, `SetupEstimate`, and have `PipelineSetupParts` reuse the per-switch hint strings from one place (static string constants on `StudySetupViewModel`, as `StudyScreenViewModel.NoSetupText` already is). The Notebook version needs only a different layout wrapper.
- Confidence: high (all copies read). Not verified: whether layout tests pin names inside these blocks (`PreviewControls`, `Estimate`, `SetupLockNote` are `x:Name`d and the tests in `Tests/.../LayoutParityTests*` look them up by name, so names must be preserved).

### A28-02 · CONSISTENCY · P3 · Side-panel tab numbers and Set-up section names are literals scattered through XAML and C# (only one tab has a constant)
- Where: `Panels/InstrumentDrawer.axaml:21,24,28`; `Workspaces/InstrumentWorkspaceView.axaml:66,73`; `Workspaces/RibbonWorkspaceView.axaml:43,49,128,228`; `Workspaces/NotebookWorkspaceView.axaml:138,140,142`; `Workspaces/PipelineInspector.axaml:109,140,147`; `Panels/InstrumentDrawer.axaml.cs:14`; `Workspaces/NotebookWorkspaceView.axaml.cs:57-63`
- Evidence: `Command="{Binding ShowSidePanelTabCommand}" CommandParameter="2"` (and "0", "1", "3") in 15 places; `public const int DetailsTab = 3;` declared on the view (`InstrumentDrawer.axaml.cs:14`) while `GroundTruthTab = 2` lives on the view model (`StudyScreenViewModel.Recon.cs:108`) and the command validates with `tab is < 0 or > 3` (`:345-350`); `TargetOfPanel` switches on 1/2/3. `RibbonWorkspaceView.axaml:94,100,106` and `NotebookWorkspaceView.axaml:133,135` pass `"Technique"`, `"Physics"`, `"Phantom"` instead of the `StudyStates.*Section` constants. (`PipelineWorkspaceViewModel.DrawerTab`, outside this slice, adds a "tab minus one" mapping of its own.)
- Why it matters: inserting or reordering a side-panel tab compiles cleanly and silently makes every ribbon/outline/drawer button open the wrong tab; the string section names break the same way if a `StudyStates` constant is renamed.
- Direction: one `enum SidePanelTab { SetUp, Reconstructions, GroundTruth, Details }` (or `public const int` set) on `StudyScreenViewModel`, referenced from XAML with `{x:Static}` (or dedicated commands `ShowGroundTruthCommand`, `ShowDetailsCommand`), and `{x:Static}` for the section names. `InstrumentDrawer.DetailsTab` moves to the view model.
- Confidence: high for the duplication (grepped `ShowSidePanelTabCommand` in `*.axaml`: 15 hits in this slice). No wrong behaviour today.

### A28-03 · CONSISTENCY · P3 · Identical item templates are repeated per view instead of shared
- Where: window presets: `Panels/GroundTruthPanel.axaml:32-45`, `Workspaces/InstrumentWorkspaceView.axaml:49-63`, `Workspaces/RibbonWorkspaceView.axaml:193-207`, `Workspaces/NotebookWorkspaceView.axaml:40-55`, `Workspaces/PipelineInspector.axaml:123-137`. Status chip (Border `StatusBadge` + five `Classes.X` bindings + icon + label): `StudiesTabView.axaml:76-84`, `StudyScreenView.axaml:52-60`, `Panels/StudyBrowser.axaml:44-52`, `Workspaces/PipelineInspector.axaml:26-34`, `Workspaces/PipelineWorkspaceView.axaml:69-76`. Unit-number field row (TextBox + hint + error, read-only from `IsLocked`): `Panels/DetectorSection.axaml:18-30`, `GeometrySection.axaml:18-35`, `PlacementSection.axaml:18-35`, `TechniqueSection.axaml:27-44` (and `EditSimulatedUnitView.axaml:44-51`). Label/value fact rows: `PhantomsTabView.axaml:133-142`, `SimulatedUnitsTabView.axaml:107-130`, `StudiesTabView.axaml:199-208`. Default-reconstruction star (`PathIcon` with the same `Data="M12,1 L15.1,8.3 …"`): `ReconstructionsPanel.axaml:59-62`, `ReconstructionFilmstrip.axaml:62-65`. "More actions" flyout: `StudiesTabView.axaml:237-254` and `StudyScreenView.axaml:158-175`.
- Evidence: e.g. `<Button Classes="Outline" Content="{Binding Text}" ToolTip.Tip="{Binding Name, StringFormat='{}{0} window (width / level, HU)'}"` appears five times; the chip's five `Classes.Neutral/Info/Pass/Warning/Fail` bindings six times.
- Why it matters: a new chip tone, a changed preset tooltip or a changed field layout must be applied in every copy; the `StatusBadge` class bindings in particular have to list every tone, so adding one is easy to miss in one place (GroundTruthPanel already lists only four).
- Direction: shared `DataTemplate`s in a resource dictionary keyed by `x:DataType` (`StudyStateChip`, `UnitNumberField`, `AcrWindow`, `StudyFact`), or small controls (`StatusChip`, `UnitFieldList`, `WindowPresetBar`). The star can be a `Geometry` resource.
- Confidence: high (read all copies). Whether compiled bindings allow the `$parent[UserControl]` command lookup in a shared template was not checked.

### A28-04 · CONSISTENCY · P3 · Locked Set-up controls block the mouse only; the keyboard can still change them and the view model snaps the value back
- Where: `Panels/PhysicsSection.axaml:20,31,42,46,49,52`; `Panels/PlacementSection.axaml:37`; `Panels/TechniqueSection.axaml:20,45-47`; `Panels/InstrumentConsole.axaml:69,91`; `Panels/SetupRibbonControls.axaml:23,35,44`; `Workspaces/PipelineSetupParts.axaml:23,33,46,56,58,70`
- Evidence: `IsHitTestVisible="{Binding IsEditable}"` on combo boxes, checkboxes and segmented radio buttons, versus the pickers, whose header comment (`KernelPicker.axaml:15-16`, `MethodPicker.axaml:13-15`) says a box "the keyboard could move" is never shown read-only (they swap to read-only text boxes).
- Why it matters: `IsHitTestVisible=false` does not stop focus: Tab to the Scatter combo of a Complete study and press Down. The set-up view model then runs its change handler; for a preset change `OnSelectedPresetChanged` rewrites nine fields and the method picker (`StudySetupViewModel.cs:280-304`) before `Changed()` sees `!IsEditable` and does a full `Load(...)` to put the shown values back (`:361-366`). Nothing is saved, but the UI flickers, a screen reader announces an editable control on a locked study, and the picker rule from review finding 1 of 6B is applied to two controls and not to the rest.
- Direction: bind `Focusable`/`IsTabStop` (and `IsHitTestVisible`) to `IsEditable` in one shared style on `.SetupLocked` (`Panel.SetupLocked ComboBox, CheckBox, RadioButton { IsTabStop=False; Focusable=False }`), so the lock is enforced in one place; keep the view-model revert as the backstop.
- Confidence: medium. Verified the XAML and the view model's revert path; did not run the UI to confirm that keyboard focus reaches a hit-test-disabled control (this is standard Avalonia behaviour) or that `Load(..., editable: false)` restores the kernel picker too.

### A28-05 · BUG · P3 · `SetupSectionScroller` re-scrolls to the last requested section every time the panel is re-attached
- Where: `Panels/SetupSectionScroller.cs:25-29` (and `:52`); `ViewModels/Simulation/StudyScreenViewModel.cs:213-214` (outside the slice)
- Evidence: `owner.AttachedToVisualTree += (_, _) => { Watch(...); if (_vm?.RequestedSetupSection is { } section) Post(section); };` while `RequestedSetupSection` is only ever set (`= null; = section;`) and never cleared (grepped `RequestedSetupSection` in `*.cs`/`*.axaml`: the only writer is `OpenSetupSection`).
- Why it matters: in the Ribbon workspace the Set-up panel sits in a `TabControl` tab (`RibbonWorkspaceView.axaml:268-272`). Click a recipe part ("120 kV") once, scroll Set-up elsewhere, switch to Reconstructions and back: the panel attaches again and jumps back to Technique, discarding the user's scroll position. The attach-time post exists on purpose (the tab is not attached yet when the request is made), but it never expires.
- Direction: have `OpenSetupSection` (or the scroller, after `ShowSection` succeeds) consume the request: set `RequestedSetupSection = null` after it is handled (the Notebook and Pipeline listeners already ignore null), or have the scroller remember the last handled request.
- Confidence: medium. Not verified: that Avalonia's `TabControl` detaches the inactive tab's content from the visual tree on every switch (I believe it replaces the presenter's child), and whether a test relies on the sticky value.

### A28-06 · CONSISTENCY · P3 · Three hand-written "follow the study only while on screen" implementations, and two different ways of finding a named control
- Where: `Panels/SetupSectionScroller.cs:22-48`; `Workspaces/NotebookWorkspaceView.axaml.cs:66-98`; `Workspaces/PipelineWorkspaceView.axaml.cs:36-60` (a fourth, TopLevel-based variant in `Panels/JobStrip.axaml.cs:37-56`)
- Evidence: each re-implements AttachedToVisualTree / DetachedFromVisualTree / DataContextChanged → `Watch(vm)` with a `ReferenceEquals` check and subscribe/unsubscribe. Scrolling to a named block: the scroller uses `_owner.FindControl<Control>(...)` while the Notebook uses `Target(name) => this.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == name)` (`NotebookWorkspaceView.axaml.cs:44`), a walk of the whole visual tree per request (needed there because the targets sit in a nested `UserControl` name scope, but undocumented).
- Why it matters: the 20-switch leak test exists because getting this wrong keeps views alive; each new workspace copies the pattern and can get one of the three events wrong. The tree walk costs a full traversal of a large page per outline click and per tab change.
- Direction: one helper (`OnScreenWatcher<TVm>` taking `attach(vm)`/`detach(vm)` callbacks, owned by a base class or attached behaviour) used by all three; for the Notebook, expose the target controls through the cell classes or cache name → control after first lookup.
- Confidence: high that they are duplicates; the performance cost is small in practice.

### A28-07 · DEAD · P3 · Unused namespace declarations, a redundant using and a stale comment
- Where: `Panels/DetailsPanel.axaml:6-8` (`truth`, `criteria`, `shadUi` unused); `Panels/ReconstructionsPanel.axaml:6-8` (`truth`, `criteria`, `shadUi`); `Panels/PreviewImageView.axaml:6` (`shadUi`); `Workspaces/PipelineInspector.axaml:10` (`shadUi`); `Panels/HostedViewerToolbar.axaml.cs:3` (`using Olympus_2.Views;`, the file's namespace `Olympus_2.Views.Simulation.Panels` already nests inside it); `Panels/SetupPanel.axaml:12` ("the five sections", six are hosted)
- Evidence: checked by script (each declared prefix counted against uses in the same file outside the declaration lines) for every `.axaml` in the slice; the four files above were the only ones with unused prefixes.
- Why it matters: noise that suggests these panels depend on the criteria and truth types; the stale count misleads whoever extends Set-up.
- Direction: delete the declarations and the using; change the comment to "the six sections".
- Confidence: high.

### A28-08 · BUG · P3 · Page-level shortcuts (Ctrl+N, F5) also fire for keys pressed inside an open dialog
- Where: `Views/Simulation/SimulationView.axaml.cs:18-29`; `SimulationView.axaml:54` (the `DialogHost` is a child of the view); `ViewModels/Simulation/SimulationViewModel.cs:97-110,123-127`
- Evidence: `AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble)` and `if (command && e.Key == Key.N) e.Handled = Run(vm.NewStudyFromKeysCommand);`; `NewStudyFromKeys` only checks `IsStudyOpen`.
- Why it matters: with the Edit Simulated Unit, Generator parameters or New Study dialog open on a tab (no study open) and focus in one of its boxes, Ctrl+N bubbles from the dialog up to this handler (text boxes do not handle it) and calls `NewStudy()` again, creating a second dialog request on the same `DialogManager`; F5 re-reads the tab's list underneath the dialog. Depending on how the ShadUI manager treats a second dialog, unsaved edits in the first could be lost or the dialogs stack. The class comment says the handler acts only on keys "nothing inside handled first", but the dialogs do not handle these keys.
- Direction: ignore the page keys while a dialog is showing (a `DialogManager`-open flag on `SimulationViewModel`, or check `e.Source` is inside the `DialogHost`), or add the guard to `NewStudyFromKeys`/`Refresh`.
- Confidence: low. Not verified: ShadUI's behaviour for a second `CreateDialog(...).Show()` and whether dialog content is actually parented under this view's visual tree (it is declared there, so I expect so).

### A28-09 · BUG · P3 · `StudyScreenView` never unsubscribes from the study view model when it leaves the screen, and tears down its workspace in two different ways
- Where: `Views/Simulation/StudyScreenView.axaml.cs:39-52` (subscribe), `:72-88` (`ShowWorkspace` clears `old.DataContext`), `:45` (`WorkspaceSlot.Child = null` without clearing the old workspace's `DataContext`)
- Evidence: `_vm.PropertyChanged += OnViewModelPropertyChanged;` is added in `OnDataContextChanged` and removed only when the data context changes again; there is no `OnDetachedFromVisualTree`. By contrast `SetupSectionScroller`, `NotebookWorkspaceView` and `PipelineWorkspaceView` all unsubscribe on detach, with comments about the 20-switch WeakReference test.
- Why it matters: if anything keeps the study view model alive after the page closes (a running job's callbacks, the jobs indicator), the view model's event list keeps this view, its workspace view and the hosted viewer (panes, bitmaps) alive. `SimulationViewModel.CloseStudy` disposes the study, which probably clears this in practice, so this is a latent leak, not a demonstrated one. The `DataContext = null` on the old workspace is done on workspace switch but not on study change.
- Direction: follow the same attach/detach pattern as the workspace views (subscribe on attach, unsubscribe on detach) and extract one `ReleaseWorkspace()` used by both paths.
- Confidence: low. Did not check `StudyScreenViewModel.Dispose` for event clearing, nor what else references the view model after close.

#### Files with no findings
`Views/Simulation/EditSimulatedUnitView.axaml.cs`, `GeneratorParametersView.axaml`, `GeneratorParametersView.axaml.cs`, `JobsFlyoutView.axaml`, `JobsFlyoutView.axaml.cs`, `NewStudyView.axaml`, `NewStudyView.axaml.cs`, `Panels/FailedReconstructionRow.axaml(.cs)`, `Panels/JobStrip.axaml(.cs)` (only mentioned in -06 as a comparison), `Panels/KernelPicker.axaml(.cs)`, `Panels/MethodPicker.axaml(.cs)`, `Panels/ReconstructionSection.axaml(.cs)`, and the logic-free `.axaml.cs` stubs of the other views (`PhantomsTabView`, `ReconstructView`, `SimulatedUnitsTabView`, `StudiesTabView`, `DetectorSection`, `GeometrySection`, `GroundTruthPanel`, `PhysicsSection`, `PlacementSection`, `PreviewImageView`, `ReconstructionFilmstrip`, `ReconstructionsPanel`, `SetupRibbonControls`, `StudyBrowser`, `TechniqueSection`, `DetailsPanel`, `InstrumentWorkspaceView`, `RibbonWorkspaceView`, `NotebookSetupCells`, `PipelineSetupParts`). Their markup appears above only where a finding names it.

#### Not covered
Nothing: every file in the bundle was read in full. Checked outside the slice only where noted (view-model guards, `StudyStates`, `ReadoutStepper.NumberText`, `AccessibleNames` which names icon-only buttons from their tooltips, so I raised no accessibility finding, and `DicomViewerView`).

