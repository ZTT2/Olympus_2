# UI/UX unification: handoff notes

One section per worktree. A worker that stops before its page is finished writes here: what is done, what is half-done, the exact next step, and any trap. The next worker reads its section first.


## uix-site-workspace (Site Workspace, SWS-01..10)

Stopped at a green commit (f8e1742b) to keep context. State per item is in items.md.

**Done:** SWS-05 hand-off API (`Services/SiteWorkspaceNavigator.cs`: `SiteWorkspaceRequest` factories, `Open(request)`; `HomeViewModel.OpenSiteWorkspace(request)` sets the return chip; `SiteWorkspaceViewModel.HandOff.cs`; documented in foundation-usage.md "Hub hand-off"), SWS-06 tabs (one row in a ScrollViewer, fixed order, Visits tab in `.Visits.cs`, Documents absorbs Attached Reports on a site, `TabFor` maps Reports/Documents), SWS-09 rail (`.Rail.cs`, Ctrl+B, never hides), SWS-10 setup card (`.Setup.cs`) and the record skeleton, P4 (`Services/SitesAndUnits.cs`, reused by `SiteWorkspaceData.ReadRecord`). KeyMap: StartVisit, StartTest, ToggleSitesTree are no longer reserved; the code-behind binds them (`SiteWorkspaceView.axaml.cs HubKey`).

**Half-done:**
- SWS-03/04: Start Test (Ctrl+T) and Start Visit (Ctrl+Shift+V, now the site primary; Add Unit is secondary) still go through `OpenElsewhere` to the Equipment Manager. Next: host `TestSessionEditorView` (and `SiteSurveyView`) inside the hub's record area under a "Back to <unit>" crumb, returning to the same unit and tab; add the "Draft in progress" strip to a unit Overview (`OpenDrafts.For` filtered by unit). Remove `SiteVisitView` only after the survey's Choose units step exists (EQM owns that dialog today; coordinate).
- SWS-07: done the 150 ms selection pause (`TimerFactory`, null in tests) and P4 reuse. Next: make each list tab a `LazyTab<T>` (FND-06) and read per kind for the whole site in one query instead of per unit (`SiteWorkspaceData.ReadRecord` loops `TestManager.GetSessions`, `TestIssues.Get`, `UnitReportManager.GetReports`, shielding and deliveries per unit).
- SWS-08: done the 200 ms filter pause. Next: replace `Grid.IsSharedSizeScope` / `SharedSizeGroup="RowActions"` in the list tab (header and rows) with a fixed-width action column (a VM width that is 0 when no row has actions); the floor plan is `Controls/RoomFloorPlan` (shared with QC: change only with the QC worker).

**Not started:**
- SWS-01 side sheets: use FND-03 `SideSheetState<T>` + `controls:SideSheet` (example: Test Equipment). Existing editors are `SiteEditorViewModel`, `UnitEditorViewModel` (laid out at 1280 x 800: needs a sheet layout), `SiteContactsViewModel`, `SiteDocumentEditorViewModel`; follow-up details come from `FollowUpViewModels.cs`. When the sheet exists, make `Show(SiteWorkspaceRequest)` open the row's sheet (callers need no change) and drop the details panes' Open in Follow-ups / Dosimetry / Shielding buttons (`SiteWorkspaceViewModel.Details.cs:150, 187, 211`).
- SWS-02 unit tabs: host the Equipment Manager's unit tab views by reference (do NOT move or edit EQM files; another worker owns them). EQM's unit tabs are `UnitTabViewModel`s loaded through `EnsureLoaded` (`EquipmentManagerViewModel.UnitSelection.cs:37-46`); the hub needs a way to build those tab view models for one unit without the whole EQM page. Then "Open in Equipment Manager" leaves the unit's ⋯ menu.
- QC tab (SWS-06): no site-scoped QC view exists; add it with the QC wave (wave 3) as a hand-off target or hosted view.

**For the Equipment Manager page (EQM, later):** once SWS-02 hosts the unit tabs in the hub, EQM can drop its own unit page tabs and Plan Visit (the hub's Start Visit replaces it), and its "Open in Site Workspace" should use `SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.Unit(...))`.

**Traps:** tests that write per-account settings need the AppSettings table made first (see `SiteWorkspaceHubTests.The_tree_folds_...`). `SiteWorkspaceNavigator.OpenHandler` is now `Action<SiteWorkspaceRequest>`. Row keys live in `SiteWorkspaceRequest` (`UnitKey`, `IssueKey`, ...): build hub rows with them so hand-offs find their row. The Follow-ups tab lists open follow-ups only, so a hand-off to a resolved one lands on the tab without a selection.
## Hub round 3 (uix-r3-hub: SWS-04 rest, EQM-04, DCM-04, DOS-06, SWS-07 reads)

**Done:** SWS-04 Choose units + SiteVisitView removed (1f50c92e), EQM-04 (623a84b2), DCM-04 (fe9205bd), DOS-06 (5597a6aa), SWS-07 site-level reports/shielding reads (e52f7f5e). Tests written, not run (Zack's instruction); build 0/0 with -warnaserror.

**Decisions:**
- Skipped units are not stored (no table, no sync change): unticked due units show Skipped "Not chosen for this visit" in the survey; the Visits tab still lists tested units only.
- A supervised trainee (D306, no hub) keeps a minimal unit testing view on the Equipment Manager (register → unit → UnitTestingPanel, All Units back).
- Moved from the EQM site view to the hub: Comparisons unit tab; ⋯ Site Summary, QR Labels, Export Test Results, Delete Site (`SiteWorkspaceViewModel.SiteTools.cs`); Add Report / Delete on a unit's Documents tab.
- Dose editor is hosted in the record area (`HostInRecord(..., ownBack: true)`, editor `HostClose`/`HostBackText`), not a side sheet: it is a full-size editor frame.

**Left:**
- `EquipmentManagerViewModel` members only the Client Report Viewer binds now (band, units pane, contacts, exports, unit tabs) stay in the shared base; prune with proof of deadness.
- SWS-07 `LazyTab<T>` for the list tabs; SWS-08 floor-plan ItemsRepeater (`Controls/RoomFloorPlan`, shared with QC: coordinate with the QC owner).
- DCM: Save series opened from the hub does not pre-select the unit yet.
- Hub Delete Site re-reads the record during the Undo window and may still show the site until Undo expires.

## Hub round 2 (uix-r2-hub: SWS-01..04, 07, 08, FUP-04 hub side)

**Done:** SWS-01 (ee1c86d5), SWS-02 (80284aa6), SWS-03 and the in-hub survey of SWS-04 (b4ec7a61), SWS-07/08 (6afe715a). Tests were written but not run (lead's instruction); build is 0/0 with -warnaserror.

**For DOS-06 (dose sheet):**
- A side sheet: build a `WorkspaceSheet(editor, title, lead, primaryText, primary, cancel, fields, message, menu)` (`ViewModels/SiteWorkspaceSheet.cs`) and call `OpenSheet(...)` from a partial of `SiteWorkspaceViewModel` (see `SiteWorkspaceViewModel.Sheet.cs`, e.g. `OpenDocumentEditor`). Add a DataTemplate for the editor type in `Views/SiteWorkspaceSheetBody.axaml`. The editor closes through a `public Action<bool>? SheetClose` hook (Save → true, Cancel → false); `fields` are the property names that make the sheet dirty. `WhenSheetFree` asks Discard/Keep Editing before replacing a dirty sheet. `OpenRowSheet(key)` maps a row key to its sheet: add the dose row there and F2 / hand-off `OpensSheet` work for it.
- A full-size screen in the record area: `SiteWorkspaceViewModel.HostInRecord(editor, backText, back)` shows any view model (ViewLocator picks the view) under a Back crumb, hides the tabs and disables the tree; call `EndHosting()` when it closes. The Dosimetry details pane still has **Open in Dosimetry**; drop it when the sheet exists.

**For EQM-04 (remove the old site view):** the hub now has every unit tab (`SiteWorkspaceUnitTabs` builds Testing, Images, Service Log, Components, Tasks, Protocols for one unit), runs tests in place (`UnitTestingViewModel.EditorHost`, `TestSessionEditorViewModel.ShowInPage`) and the survey (`SiteSurveyViewModel.PageClose`). Delete the old site view and its guide sections; replace EQM's inline Service Log / Components / Tasks XAML with `Views/UnitServiceLogPanel`, `UnitComponentsPanel`, `UnitTasksPanel` (copies made for the hub). F2 in the register can open the hub on the unit with `SiteWorkspaceRequest.Unit(...)`; the unit editor sheet opens with F2 there. `UnitServiceLogViewModel.EditorHost` and the editors' `SheetClose` are null in EQM, so its dialogs are unchanged.

**For DCM-04 (pre-select an image series):** no factory yet. Add a `SiteWorkspaceRequest` with `Tab = Images` and a row key for the series, then in `SiteWorkspaceViewModel.ShowTab` pass it to `UnitTabs.Images` (UnitImagesViewModel needs a select-by-id).

**Left:**
- SWS-04: the survey's Choose units step and skipped units; then remove `SiteVisitView` (EQM owns that dialog).
- SWS-07: `LazyTab<T>` for the list tabs; reports and shielding are still read per unit in `SiteWorkspaceData.ReadRecord`.
- SWS-08: floor plan ItemsRepeater (`Controls/RoomFloorPlan`, shared with QC).
- Shielding and dose details panes keep **Open in Shielding** / **Open in Dosimetry** until their sheets exist.

**Traps:** Enter on a row opens the details pane; F2 opens the sheet. Esc closes the details pane only when no sheet or hosted screen is open. `IsOverview`/`IsList`/`IsQc`/... are all false while `IsHostingEditor`. The row-actions column width is `RowActionsWidth` (0 when no row has actions), bound from the rows through `$parent[ListBox]`.

## Equipment Manager (uix-equipment-manager)
- Done: EQM-01/02/03/05/06/08/09/10 (unit register, filter bar, bulk changes, status words, footer order, Ctrl+N); EQM-07 in round 2 (uix-r2-misc: Walkthrough and Summary lists virtual). Left: EQM-04 blocked on the hub; measure the testing screen's time to first input on the ACR CT suite when the app can be run.
- Hand-off: register rows call the existing `SiteWorkspaceNavigator.Open(siteId, unitId)` (no stub). The lead rewires it to the hub's "Open in Site Workspace" API (tab/row/sheet + return chip) in one place: `IEquipmentRegisterHost.OpenInSiteWorkspace` in `ViewModels/EquipmentManagerViewModel.Register.cs`.
- Older site view (site band, units pane, unit tabs, testing dialog) is untouched and reachable via the row menu "Show Unit Tabs" / All Sites returns to the register. Delete it (and the guide's site-view sections) once the hub has SWS-02..04 (EQM-04).
- F2 opens the old unit editor dialog; swap to the hub's unit side sheet when it exists. Ctrl+Enter (open site in hub) not bound: `KeyMap.OpenInHubOrConfirm` is still reserved.
- `UnitStatusWord` (Models/Testing) is meant to be shared by the hub and Dashboard lists (S5 words).
## uix-dicom-viewer (DICOM Viewer, DCM-01..10)

Done: DCM-01..10 except the Site Workspace hand-off parts below (see items.md).

Left for the Site Workspace hand-off (SWS, built in parallel), DCM-04 and the toast part of DCM-02:
- **Open in Site Workspace** beside the scope chip (`DicomViewerViewModel.SavedScope`, shown by the page header in a viewer window with a saved series): opens the unit's Images tab with the series selected. Add it as a `PageHeader.Secondary` button bound to a new command once the hub exposes its open-a-unit-tab entry point.
- The save toast's next action ("Saved 2 series to CT 2 · Open in Site Workspace"): `DicomViewerViewModel.OpenSaveSheet`'s close callback sets `StatusText = "Saved N series to the unit."`, which `ViewerNotices` turns into a toast; make it `NotifyUser(title, message, "Open in Site Workspace", action)` with the saved unit (`SaveSeriesViewModel.SelectedUnit`).
- Opened from the hub, Save series pre-selects that site and unit: pass a unit to `OpenSaveSheet` and on to `SaveSeriesViewModel` (its `SaveSeriesContext` locks the unit; a softer pre-select needs a new optional parameter).
Traps: Ctrl+S on the page is the viewer's own key (`KeyMap.ViewerSaveSeries`) and is left to the sheet while it is open (`RunsPageKey`); the viewer stays out of `IKeptPage`.
## uix-resources (Resources, RES-01..10)

- **Done** (branch `claude/uix-resources`): RES-01, 04, 05, 06, 07, 08, 09, 10. See items.md for hashes and notes. Tests: `Tests/Olympus_2.Tests/ViewModels/ResourceUnificationTests.cs`.
- **Left: RES-02 (one S2 filter bar).** Today the filters are: the Library rail (search box, scope chips All/Reference Models/Components/Documents, Manufacturer and Product Line combos, Needs specs chip) and the Simple view row (category segments, filter box, document type combo, Manufacturer/Product Line combos, Needs specs chip). Site is already the header's scope picker. Next step: one `FilterBar` under the header (`ResourceView.axaml` row 0 of `ScreenBody`, where the count line and the Library/Simple switch sit now): `FilterBarState` with a Kind choice (the scope), Manufacturer and Product line choices, a Type choice (documents), a Needs specs toggle, the Library/Simple switch as `SetViewModes`, `ResultText` at the end. Trap: Manufacturer and Product Line are remembered per tab (`ResourceLibraryViewModel.Filters.cs`, `RecallFilter`), the choice lists change with the tab, and saved views keep `Scope`/`Search`/`Site` (`ResourceViewModel.ListView.cs`); the Library search is already debounced and indexed (`ResourceLibraryViewModel.Search.cs`), so feed `Filters.Search` into `Library.SearchText` rather than filtering twice. `ResourceLibraryFilterTests` and `ResourceLibraryFilterViewTests` find the combos by `AutomationProperties.Name`.
- **Done in round 2** (branch `claude/uix-r2-reports`): RES-03 (6209a533: the three editors in `SideSheet`s, `ResourceViewModel.Sheets.cs`, `ResourceEditorsInSheet.cs`, `Views/SheetFrame.cs`; tests `ResourceSheetTests.cs`) and the rest of RES-07 (2bd59b63: lazy page strip, `DocumentViewerViewModel.Strip.cs`; the toolbar is `Views/ViewerToolbar`, shared with the Report Templates preview). RES-02 is still left as described above (not started in round 2: it rewires both views' filters and the tests that find the combos by name, too risky without running the tests).
- **Smaller leftovers:** RES-09's due-status pill per linked unit waits for the hub's shared sites and units (P4); the site's Open in Site Workspace uses `SiteWorkspaceNavigator.Open(siteId)`. In a sheet the model editor keeps its own Basic Details / Performance Averages tabs inside the sheet body; a later pass could lift them into the sheet header.
## uix-test-suites (Test Suites)

- **TST-09, left for the Site Workspace hand-off.** The Try draft on unit side sheet is done (scope chip, modality only, recent first). Not done: after the trial run, name the unit with **Open in Site Workspace** (S9). Next step once the SWS hand-off exists: in `SuiteDraftViewModel.CloseTrySheet` (`ViewModels/Designer/SuiteDraftViewModel.TryOnUnit.cs`) keep the chosen `Units` and, when the trial dialog closes, offer a toast or a line in the frame's message with the hand-off command for that unit.
- **TST-05, done in round 2 (uix-r2-misc)** for the sample chips (`SuiteDraftViewModel.Samples.cs`). Per-test validation left: SuiteValidator would need a per-test entry point (most checks are per test, but S403/S408/W503 and layer checks compare tests). History: Partial re-evaluation. Today every edit re-validates the whole draft after 300 ms (`SuiteDraftViewModel` validation pause) and recomputes every test's sample (`SuiteSampleResults`). Next step: use `SuiteFormulaGraph` to find the edited test and its readers, recompute only those samples, validate the edited test at once and the whole suite on save and publish (Publish already calls `EnsureValidated`), and show a "checking" pill on outline rows still waiting. Trap: `EnsureValidated` is relied on before every screen change (D129), so whole-suite validation must still run there.
## Report Templates (uix-report-templates)

Done in 93c5e2ab: RPT-01 (EditorFrame round the unchanged designer), RPT-02 (grouped list, `TemplateListViewModel.Groups.cs`), RPT-03 (toasts, read-only Banner), RPT-07 (one Sample select, `ReportDesignerViewModel.Sample.cs`), RPT-10 (New template SideSheet, `NewTemplateEditorViewModel`), RPT-09 half (Used by release names on version rows).

Round 2 (branch `claude/uix-r2-reports`): RPT-04/05/06 (c62610b9: sessions and context off the UI thread, `ReportContextBuilder.CreateInBackgroundAsync` (formula pictures still typeset on the UI thread), skeleton, search box and scope chip by the session picker, last used session first, dimmed old PDF, "Out of date" pill, shared `Views/ViewerToolbar`, canvas page count and Fit width), RPT-09 (50b2a65a: "Where it is used" in Publish and the Retire question, Open in Site Workspace on the preview header via `SiteWorkspaceNavigator` and `SiteWorkspaceRequest.Test`), RPT-08 (175e9e22: fields grouped under headings, a refused value's message under its field). Tests: `ReportDesigner/PreviewPickerTests.cs`, `BlockPropertiesTests.cs`, `ReportTemplatesListTests.cs` (not run in round 2: build gate only).

Still left:
- The canvas bar shows the page count ("2 pages"), not "page n of N": the WYSIWYG canvas shows every sheet at once and stays unchanged (Zack's rule).
- RPT-08's Internal pill on a canvas block (`Controls/BlockCanvas*`) was skipped for the same rule.
- Report Templates is not an `IKeptPage` (leaving saves and closes the draft), so Back from the Site Workspace lands on the template list, not the open designer.
Traps: the page's list is built with `autoSelectFirst: false`; tests that open a version use `page.OpenVersionCommand` or set `List.SelectedTemplate` then `List.SelectedVersion`. `ReportDesignerTests.cs` is over 800 lines already (ratchet allows it); add new tests to `ReportTemplatesListTests.cs`.
## uix-qc (QC, QC-01..10)

Round 1 (6bfdb987): QC-01 lens, QC-02 hub QC tab, QC-03 Awaiting review tab, QC-10 chips on the lens, half of QC-09. Round 2 (claude/uix-r2-qc, 24513e35..7d68773f): QC-04, 06, 07, 08, the rest of QC-09, and the QC page's parts of DQC-03..06, 08, 09. Tests written, not run (Zack: build gate only): `QcRecordInPlaceTests`, `QcSheetTests`, `QcRecordDueSheetTests`, `QcViewSwitchTests`, `QcVirtualisationTests`, `QcPlainWordsTests`; updated `QualityControlListTests`, `QcPageLayoutTests`, `QcFloorPlanTests`, `QcDetailPaneTests`, `DialogAnatomyTests`, `QcCheckEditorWorkingDaysTests`, `Wp50A18Tests`.

**Where things are:** the write and the one-unit re-read are in `ViewModels/QualityControlViewModels.Write.cs` (`RecordCheckAsync`, `RefreshUnitAsync`, `ApplyUnitRead`); the check editor is `QcCheckEditorViewModel.cs` in `CheckSheet` with fields in `Views/QcCheckEditorFields.axaml`; Record due checks is `QcDueSheetViewModel.cs` in `DueSheet` with `Views/QcDueSheetFields.axaml`; staff/technologist words and the live pill are `ViewModels/QcWords.cs`; the review dot is drawn in `Controls/QcDayStrip.Render`. `RoomFloorPlan.IsVirtualizing` is opt-in (only the QC page sets it).

**Blocked:** QC-05 (Open follow-up from an out-of-limit value) needs `TestIssues.QcRecordID` (a synced column, SyncSchema bump) and a QC-record path in the `TestIssues` sync site rule; both are sync changes a page worker may not make. Lead decides; the UI part is a Banner in the due sheet and the detail pane after a Fail.

**Next steps:** QC-10 rest (the lens's chips on the hub's floor plan); QC-03 rest (the Awaiting review count in the sidebar, a shell file; Undo needs an inverse of `ReviewAll`). Optional: the rejected-value banner on the QC page for technologists (Daily QC has it).

**Traps:** the hosted view's window-level key handler (`QualityControlView.axaml.cs`) now returns while a sheet is open or the key comes from inside a SideSheet; keep that when adding keys. The Week/Month calendars stay empty until a tab is first opened (`_calendarOpened`), so tests must select WeekTab before reading them. The sheets reuse the page's own `QcCheckRow`s: a Record from the sheet updates the detail pane too. The site cards (`SiteCards`) are still in the view model for tests but not drawn.

## uix-follow-ups (Follow-ups, FUP-01..10)

Done in 1a9b7bde plus the build fix commit: header, one filter bar, sortable table, one side sheet with one Save, Site Workspace hand-off, bulk actions, Open Failed Test, row patching, debounced search and virtualised timeline, insights strip.

Left:
- **FUP-07 rest:** start the retest from the follow-up itself (today Open Failed Test lands on the hub Tests tab, where Retest Failed runs) and offer the retest on the Boards plan. Next step: `FollowUpViewModels.Sheet.cs` hand-off section (~line 285).
- FUP-08 writes off the UI thread, the By site view and Export List… done in round 2 (uix-r2-misc; `FollowUpViewModels.ListTools.cs`, `WriteWithUndoAsync` in the Sheet partial).
Traps: tests were not run on this branch (lead runs tools/Run-Tests.ps1); `FollowUpsRedesignTests.cs` was rewritten in the WIP commit and may need fixes.

## Shielding (uix-shielding, SHD-01..10)

- Done: SHD-01, 02, 04, 05, 07, 09, 10 (lens side) in 9706ec2b; SHD-03 (both editors in `Controls/EditorFrame`, `*EditorViewModel.Frame.cs`) and SHD-06 (barriers grid in `VirtualItemsControl`, method sections built on demand) in 4b4a3b5a. Tests not run this pass (lead's call): build is 0/0 with tests compiling; run the Shielding*, DebtRatchet and Glossary filters before merge.
- SHD-08 start sheet done in round 2 (uix-r2-misc: `ShieldingVerificationStartViewModel.Instruments.cs`, `Views/ShieldingVerificationStartFields`, `ShieldingViewModel.StartSheet`; the old dialog view hosts the same fields). History: The verifications list is done; Start Verification still opens the old `ShieldingVerificationStartViewModel` dialog. A half-written VM change was set aside as a patch at `D:\Olympus\Olympus_2\.claude\worktrees\uix-shielding-startsheet.patch` (outside the repo): optional `IReadOnlyList<TestInstrument>` inventory, `FillInstruments()` on date change (calibration pill on the survey date), `MeterProblem()` check in Start, and `Sheet.Close(...)` when hosted in a sheet. Next: add `SideSheetState<ShieldingVerificationStartViewModel>? Sheet { get; init; }` (copy `InstrumentEditorViewModel` in TestEquipmentViewModels.cs), a page-level `SideSheetState` on `ShieldingViewModel` with a `controls:SideSheet` in ShieldingView.axaml, write the Instruments partial (method, check source, meter pickers with calibration pills), and switch `NewVerification` (ShieldingViewModel.Verifications.cs) from `Dialog.CreateDialog(start)` to the sheet, passing the chosen method/source/meter into the editor.
- Trap: the design editor's Back/Esc run `CancelCommand`, which asks Save/Discard itself, so the frame's `IsDirty` stays off on purpose (same for the verification editor's `CloseCommand`).
## Dosimetry (uix-dosimetry)
- Done: DOS-01, 02, 04, 05, 07, 08, 09, 10. Skipped: DOS-03. Blocked: DOS-06.
- DOS-03 (side sheet) conflicts with standards S11 and FND-08, which name the dose report editor as a large editor in the EditorFrame (it is the frame's worked example, sized to the page in three columns so the Result stays beside the worksheet). A 640 px S4 sheet would stack the three columns and push the Result below the worksheet. Needs Zack's call: keep S11 (close DOS-03) or move the editor into a wide sheet (then `DosimetryViewModel.Open` uses `SideSheetState<DoseReportEditorViewModel>` and the editor closes through the sheet instead of `DialogManager`).
- DOS-06 (hub side) needs the hub's side sheet (SWS-01, not started): the hub's Dose Reports tab should open the same detail and edit in place, and New Dose Report on the tab should start one for the site (`DoseReportEditorViewModel` takes the site and its units; give it `ProtocolsOf = ClinicalProtocols.GetForUnit`). Until then the hub detail (`SiteWorkspaceViewModel.Details.cs` `DoseDetail`) has Open in Dosimetry, which opens the page at the site without selecting the report; it does not show the new Follow-up plan yet (add a "Follow-up plan" section from `d.FollowUpPlan`).
- Sync: `DoseReports.FollowUpPlan` is local only (like Notes) but is in the catalogue column list, so `SyncSchema.Version` is 30 (the catalogue rule: change it when a column is added; local-only columns D137 and D270 also raised it). Test Equipment's branch also raises it to 30: the lead renumbers one of them to 31.
- DOS-10's Protocol box is a plain ComboBox (virtualised, no search box); add search if units carry many protocols.

## uix-test-equipment (Test Equipment, TEQ-01..10)
- Done: TEQ-01..10 (258cd384, on top of the WIP save dc4695de). Build -warnaserror 0/0; tests not run by the worker (Zack: the lead runs tools/Run-Tests.ps1). Trap for the merge: SyncSchema 29 -> 30 for the new synced table InstrumentCalibrations (SyncSchemaTests table count 79); reconcile with other bumps. The Kits dialog (InstrumentKitsView / InstrumentKitsViewModel) is gone: kits are a view of the page.

## Dashboard (uix-dashboard, DSH-01..30; round 2 in uix-r2-dashboard)
- Done: all of DSH-01..30 (d6bdddbe, 3324872d, round 2 96b35b9a). Build -warnaserror 0/0; tests written and compiling, not run (Zack: build gate only). Run the Dashboard*, Calendar*, LeaveGuard, ListViewPage, HomeDashboardNavigation, PlanWeekAndWorkload, ScheduleAndEquipment, WorkStateAndCharts, KeyMap, HelpAndShortcuts, DebtRatchet and Glossary filters first.
- Round 2: the view now shows the chart detail (range, comparison, Chart/Table), Customise (header ⋯), tile sparklines and month deltas, the snapshot note and a 10-minute refresh while shown, per-card errors with Retry (`LoadState.HasFailed`, new) and the keys (arrows, Space, Esc, F5; a Dashboard area in `KeyboardShortcuts`). Plan Week, Open Boards, a horizon week and the This week strip (day or task) go to Boards through `BoardsNavigator` and hide while it is unavailable.
- Removed: the Dashboard's Today panel state, worklist, tile filter, board filter, Schedule-a-test and add/edit/delete/complete/approve task code (`DashboardViewModel.Calendar.cs`, `.Worklist.cs`, `.Boards.cs`, `ReadWeekPlanInput`) and their tests (`DashboardScheduleDialogTests.cs`, the Dashboard parts of `CalendarTests`, `DashboardRedesignTests`, `DashboardLoadFailureTests`, `DashboardDocumentExpiryTests`, `ApproveRefusalReloadTests`, and one Dashboard-filter test in `BoardsPageTests`). The search action New task now opens Boards and runs its Add task.
- Kept on purpose: the exports stay in the Dashboard header's ⋯ (their home per DSH-15); Physicist Workload (with Reassign) stays a Dashboard dialog until the Site Workspace's site overflow has Reassign primary physicist; client requests keep Schedule and Decline on the row's right-click menu. Not built: the detail's own filter chips (the page's scope chip is the filter).
- Left over, small: `AttentionTile` and `AttentionKind` in `DashboardWorklist.cs` are only used by `WorkItem` rows (client requests, notifications) now; `WorkAction.Schedule` has no Dashboard caller.

## uix-boards (Boards, BRD-01..10)

All ten items done (round 2: 2ad1d9ad BRD-02, 79a89ef8 the rest). Tests written in `Tests/Olympus_2.Tests/ViewModels/BoardsRound2Tests.cs` and `BoardsPageTests.cs` updated, **not run** (build gate only, by Zack's instruction). Run BoardsPage, BoardsPlanning, BoardsRound2, LeaveGuard, SyncSchema and CalendarTaskStoredBytes tests before merging.

**Entry points for other pages (`Services/BoardsNavigator.cs`):** `BoardsNavigator.OpenWeek(DateTime day)`, `BoardsNavigator.PlanWeek(DateTime? day = null)`, `BoardsNavigator.OpenTask(int taskId)`, or `BoardsNavigator.Open(BoardsRequest)`. Hide the link while `BoardsNavigator.IsAvailable` is false.

**Schema:** SyncSchema **32**: `CalendarTasks.Kind` (client-hidden) and a new child table `CalendarTaskUnits` (TaskID, UnitID; the unit link is optional so it never blocks deleting a unit); CalendarTasks minimum push version 32. The education worker also claimed 32; the merge lead must reconcile (one of us becomes 33, and the SyncSchemaTests table count follows). `CalendarTaskStoredBytesTests` goldens gained a `Kind=null:NULL` line.

**Hub overlap:** `SiteWorkspaceRequest` gained `BoardTaskId` and `StartWork`; `SiteWorkspaceViewModel.FromBoards.cs` (new) and a `FromBoardsBand` banner in row 0 of `SiteWorkspaceView.axaml`; `Show(request)` in `SiteWorkspaceViewModel.HandOff.cs` calls `ShowBoardTask`. The uix-r2-hub worker claims these files too: small additive edits, check when merging.

**DSH-15 Boards side done:** Plan Week stays in the header; Workload… (admins) in the header menu opens the Workload dialog, where Reassign stays. The calendar and billing exports are not on Boards per findings/boards.md; their home is the Dashboard worker's call. The Dashboard links still need to point at `BoardsNavigator`.

**Product choices to confirm:** "New ▾" (Visit, Retest, Test due, Task) sits beside the "New task" primary; planning-tray Undo of a created task is admin-only (only admins may delete), others get a toast; Group by labels are "No lanes / By site / By person"; reassigning by dragging across person lanes is admin-only.

**Traps:** filtering toggles `Card.IsShown`, it does not rebuild columns, so the drop index counts shown cards only (`BoardView.InsertionIndex`). Moves are optimistic (`BoardsViewModel.Moves.cs`, `Loader.Heavy`, inline in tests) and revert on a failed write. A visit's tested count = units with a non-Draft TestSession on or after the visit date.

## uix-sim-rad (Sim Rad, SRD-01..10)

- **Done** (branch `claude/uix-sim-rad`): SRD-01..07. Tests: `Tests/Olympus_2.Tests/Simulation/SimRadListTests.cs`, `SimRadStudyHeaderTests.cs`, `SimRadSideSheetTests.cs` (written, not run: this wave's gate was the build).
- **SRD-08 left** (GPU-aware estimate, job queue): `SimulationEstimates` still times stages on the CPU. Next: record each finished job's stage seconds per device (SimulationJobs.Lifecycle has the timings) in a small per-computer table or AppSettings, estimate from it, show a GPU/CPU pill per stage in `Panels/JobStrip.axaml` (warn tone when the GPU fell back), and give `JobsFlyoutView` queue position, time left and Move to top (SimulationJobs has one queue; Move to top needs a reorder there).
- **SRD-09 left** (Acquire a series): needs a study-set grouping. `StudyGroupKind` already exists in `SimulationRecords.cs`; check whether a group kind fits "series" before adding a column. Then a one-question dialog from the study ⋯ (parameter + values), `SimulationManager.Duplicate` per value with the set-up changed, and queue them in order.
- **SRD-10 blocked**: Add to CBT needs CBT-06 (side sheets) and CBT-10 (Exercise items that open Sim Rad) from the CBT wave.
- **Traps**: the units and phantoms forms close through `CloseSheet` when shown in the sheet, through the dialog otherwise. Leaving the page with a dirty sheet now asks Discard / Keep Editing (`SimulationViewModel.LeaveGuard.cs`, round 2 uix-r2-misc; test `SimRadLeaveGuardTests`). Unit list group headings ("Built-in (n)") belong to the first row of each group, so a filter that hides that row hides the heading. The study screen's Workspace stays a menu, not a segmented switch (it carries each workspace's description).
- **Round 2 (uix-r2-education, branch `claude/uix-r2-education`):** SRD-08 (24eaacae), SRD-09 (0b61bc10), SRD-10 (db277529) done. Tests `SimRadJobQueueTests.cs`, `AcquireSeriesTests.cs`, `AddToCbtTests.cs` (written, not run). Choices: one GPU/CPU pill per job (not per stage), the rate is the median of the last 5 runs per computer (`simulation-rates.json`); a series keeps the source study and makes 2-8 Drafts with its seed, shown with a "Series · 80 kV" pill (not a collapsible set); Add to CBT needs the images open for Picture (the hosted viewer's `BuildPng`, stamped SIMULATED), and an Exercise opens the study only on the computer that has it (SimulatedStudies are local, D90).
- **Traps**: the units and phantoms forms close through `CloseSheet` when shown in the sheet, through the dialog otherwise. Leaving the page with a dirty sheet does not warn (same follow-up as Test Equipment). Unit list group headings ("Built-in (n)") belong to the first row of each group, so a filter that hides that row hides the heading. The study screen's Workspace stays a menu, not a segmented switch (it carries each workspace's description).
## Sim Med (uix-sim-med)

Done: SMD-01, 02, 05, 06, 08 (68010dd2), SMD-04 part and SMD-10 (b832090c), SMD-07 part (7caffd5f), SMD-03 verbs. Tests in `Tests/Olympus_2.Tests/SimMed/SimMedHeaderTests.cs` (not run in this wave: build gate only).

Next steps:
- **SMD-09, not started.** End-of-run side sheet: make `EndAndSaveRun` (`ViewModels/SimMedViewModel.Console.cs`) open a `SideSheet` with duration, expectations as pills (`SimRunReview.Expectations`), team, trainees and notes (today in Plan › Runs), then Debrief PDF and Events CSV (`ExportDebriefCommand`, CSV command in `SimMedViewModel.Review.cs`). "Link CBT reading…" needs a stored link from a saved run to a CBT section: a new column or table beside `SimMedRuns` (synced, so SyncSchema bump) — a product and schema decision for the lead.
- **SMD-03 rest:** one shared control for the decision chips (Run, rail, Assess), the imaging order row (Treat, Imaging, bay) and the pump row; the verbs are already unified.
- **SMD-04 rest:** all six workspaces are still built and only hidden (`Views/SimMedView.axaml`); build each on first open (one ContentControl driven by `Workspace`) and gate `RefreshTreat`/`RefreshAssess` in `Tick` by what is on screen. Trap: `RefreshTreat` also feeds the rhythm pill, blood loss and the bay's pumps, and the rail uses the Assess finding rows; tests call `Tick()` with Run on screen and read Treat rows.
- **SMD-07 rest:** a `FilterBar` over the scenario list (search, Built-in, Mine, chips by system) and row-end actions (Start, Edit or Edit a Copy, ⋯ Export / Delete).
- **Round 2 (uix-r2-education):** SMD-09 done (26e7dfd2; readings in the client-hidden child table `SimMedRunReadings`, SyncSchema 32; notes stay editable in Review only) and SMD-07 rest done (516a9acd; no chips by body system: scenarios have no system field). Tests `SimMedRunSummaryTests.cs`, `SimMedScenarioListTests.cs`, `Integration/CbtExerciseTests.cs` (Sim Med part), written, not run. **Still left: SMD-03 rest and SMD-04 rest** as described above (not attempted: both change the live console's refresh and shared controls and need the Sim Med tests run, which this build-only round could not).
- **SMD-05/10 small:** "N new events" pill when scrolled down; the monitor copy in the bay's Monitor item.

## uix-cbt (CBT, CBT-01..10)
- Done: CBT-01..08 (9d81f062, 4f0f3f43). Tests in Tests/Olympus_2.Tests/Integration/CbtUnifiedPageTests.cs were written to compile but not run (Zack: build-only gate); run them with the existing Cbt* tests first. KeyboardShortcuts.cs got six CBT rows (run KeyMapTests and HelpAndShortcutsTests).
- Left in CBT-06: Source/Preview as S6 tabs in the text editor (the Edit Source toggle stays) and the dashed "New text lands here" line for Add. Left in CBT-05: a virtualising panel for the block list.
- CBT-09 (Done marks and progress): needs a new per-account synced table (e.g. CbtProgress: UserID, NodeID, DoneAt, LastVisit) registered like CbtNodes for sync (SyncSchema.Version 30), Mark as Done on each block, a progress bar and "8 of 12 done" on section rows and library cards, a New pill from the account's last visit; the video player would report 90 % watched. Product call: whether New counts per account across computers.
- CBT-10 (Exercise kind): a new CbtKinds value with a brief and a link to a Sim Rad study (read-only or a Draft copy) or a Sim Med scenario in Prepare; wait for SRD-10 / SMD-09 to define the hand-off on those pages.
- **Round 2 (uix-r2-education):** CBT-09 (9fbf9c17), CBT-10 (809f9a00) and the CBT-06 dashed "lands here" line (344e868f) done. CBT-09: table `CbtProgress` (root, group B, staff only, SyncSchema 32; the Boards worker may also have used 32, the merge lead reconciles); New is per account per computer (last visit in local AppSettings), nothing is New on the first visit or for your own blocks; progress counts content blocks only; a video marks itself Done at 90 %. CBT-10: kind Exercise, Url `simrad:<study Uid>` or `simmed:<scenario name>`; no Draft-copy option (opens the study; trainees see others' studies read-only by Sim Rad rules). Older app versions do not know the Exercise kind: ship with the CBT reader update. Tests `Integration/CbtProgressTests.cs`, `CbtExerciseTests.cs` (written, not run). **Still left:** CBT-06 Source/Preview as S6 tabs and the CBT-05 virtualising panel.
- Traps: a focused row Button takes Enter/F2/Delete before ListShortcuts, hence CbtView.OnRowKeyDown; the editor view in the sheet drops its card frame and DialogKeys in UseSheetFrame (else Esc would skip the sheet's unsaved-changes check).

## Client Dashboard (uix-client-dashboard)
Done: CDB-01..08 and CDB-10 (d5312f0f, 22a52682). Left: CDB-09 (blocked); the QC part of CDB-02 is done (7d68773f).
- CDB-09 Undo after Acknowledge and Withdraw: a client may set `ReportDeliveries.AcknowledgedDate` and move a request Open to Withdrawn, but `ClientWrites.Rules` (sync allow-list) refuses the inverse, and changing it is out of bounds for page workers. The route that needs no rule change is a deferred write: add an optional `done` message to `PendingDeletes.Schedule` / `PendingDelete` / `PendingDeleteUndo.Message` (shared file; the edit was refused to this worker), then in `ClientDashboardViewModel.AcknowledgeReport` / `WithdrawRequest` schedule the write (table `ReportDeliveries` id SessionId, table `ClientRequests` id Id) and show the row as done while `PendingDeletes.Current.IsPending` says it waits. Lead decides.
- CDB-02 QC today row: done in round 2 (7d68773f, `ClientDashboardViewModel.DailyQc.cs`): one row per site with checks left or a value outside range, for Daily QC accounts; Open Daily QC goes through `OpenDailyQc` (set by HomeViewModel and the pop-out).
Done: CDB-01..08 and CDB-10 (d5312f0f, 22a52682); CDB-09 in round 2 (uix-r2-misc: held write, `ViewModels/ClientHeldWrites.cs`). Left: the QC part of CDB-02.
- CDB-09 (done, history) Undo after Acknowledge and Withdraw: a client may set `ReportDeliveries.AcknowledgedDate` and move a request Open to Withdrawn, but `ClientWrites.Rules` (sync allow-list) refuses the inverse, and changing it is out of bounds for page workers. The route that needs no rule change is a deferred write: add an optional `done` message to `PendingDeletes.Schedule` / `PendingDelete` / `PendingDeleteUndo.Message` (shared file; the edit was refused to this worker), then in `ClientDashboardViewModel.AcknowledgeReport` / `WithdrawRequest` schedule the write (table `ReportDeliveries` id SessionId, table `ClientRequests` id Id) and show the row as done while `PendingDeletes.Current.IsPending` says it waits. Lead decides.
- CDB-02 QC checks due today (Daily QC accounts) belongs to DQC-10: add `ClientTodoKind` value and rows in `ClientDashboardViewModel.ShowWaiting`.
Traps: Waiting on you, Respond and the counts read from `_data` (the picked site); `Refresh` reads every site, the site chip never reads. Tour steps target `WaitingPanel` and `Tabs` in ClientDashboardView.

## uix-client-report-viewer (Client Report Viewer, CRV-01..10)
All ten items built (ef655ea5); tests were written but not run (Zack: build gate only). For the next pass:
- Run `ClientReportViewer`, `ClientDashboardTests`, `RoadmapScreenTests`, `UnitTestingPanelTests`, `EquipmentManagerStructureTests`, `EquipmentManagerLoadFailureTests`, `ListViewPageTests` and `RedesignScreenshotTests`: the page now opens the only (or last) site at once and its tab indexes changed (Documents = 2), so older tests that expect the picker or tabs 4/5 may need the same update as `ClientReportViewerLayoutTests`.
- Not built: counts on Documents and Images and greyed empty unit tabs (they would read every tab up front, against CRV-06); Respond to a follow-up from Overview (Respond lives on the Client Dashboard, CDB-08); the ticked follow-up goes into the request note, not a link column (no schema or sync change).
- Base hooks added to the Equipment Manager for this page only: `UnitPassesPageFilter`, `HasPageUnitFilter`, `AddUnitColumns`, `LoadsUnitTabsWhenOpened` / `IsTestingTab` / `ImagesTabIndex` / `TestingTabFor`, `OnUnitSelected`, `DueOf`; `SelectedUnitItem` is protected.

## Daily QC (uix-daily-qc)

Done at 660e3e8a: a new technologist page (`DailyQcViewModel`, `Views/DailyQcView.axaml`, `Models/Qc/QcToday.cs`, route `ApplicationPageNames.DailyQc`) built beside the QC page, because the QC page's files were reworked on `claude/uix-qc` (not touched here). Tests written, not run (Zack: build gate only): `ViewModels/DailyQcTests.cs` (6), plus DailyQc added to PageOpeningTests, ShellPageLifetimeTests and `SearchActions.Pages`.

**QC page parts:** done in round 2 on claude/uix-r2-qc (24513e35, 02a03080, 8709d26c): Record re-reads one unit, grid virtualised, `QcWords` for technologists, one tone per meaning, review pills and a corner dot, Ask my physicist on a unit with no checks.

**Client Dashboard (CDB-02):** done (7d68773f), see the Client Dashboard section.

**Traps:** Tell my physicist and Ask my physicist construct `ClientRequestViewModel(Dialog, siteId, siteName, unit)` and set `PreferredFrom`/`Note`; if CRV-08 changes that view model into a side sheet editor, update `DailyQcViewModel.TellPhysicist` / `AskForChecks`. The cursor move after Enter is in `DailyQcView.axaml.cs` (`TextBox.QcValue`, posted at Background priority).

## uix-settings (Settings, SET-01..10)
- Done: SET-01..10 in 72b62952 (see items.md). Tests in `Tests/Olympus_2.Tests/ViewModels/SettingsSectionsTests.cs`; existing Settings tests now call `ShowSection(...)` first (sections are read on first show). Tests were not run (build-only gate).
- Left: SET-08 pins. The "Pinned in the sidebar" list (reorder, unpin, Pin a site or unit) belongs with the sidebar site switcher (SHL-01, App shell); add it as a list under Settings › Start page once SHL-01 stores pins. "Site Workspace" as a start page opens the hub as the sidebar does (no "last site you had open" yet: the hub would need to remember it).
- Shared files touched (small, for the lead to merge): `ViewModels/HomeViewModel.cs` (`ShowStartPage` → `GoToChosenStartPage`), `Views/HomeView.axaml` + `.axaml.cs` (Ctrl+, on the account menu's Settings), `ViewModels/KeyMap.cs` + `KeyboardShortcuts.cs` (`OpenSettings`, "," parses as OemComma), `ViewModels/Notifications/NotificationCentreViewModel.cs` + `Services/Notifications/NotificationStateStore.cs` (per-kind bell and summary filter), `Services/UiStyleService.cs` (`IsTonedDown`).
- Product choices: Notifications, Start page and the sync connection carry the chip "Your account, this computer" (they are kept per account in the data folder, not synced); notification choices reach the bell on its next read (a page opening). The live preview is real controls in the app's current look, scaled by the pending Text size.

## uix-administration (Administration, ADM-01..10)

- Tests written (AdminRedesignTests plus updated admin tests) but not run, per Zack; the lead's full run may surface failures.
- AuditLogView/AuditLogViewModel deleted in round 2 (uix-r2-misc) with their DialogAnatomyTests entries.
- Choices: header Primary is Add Account on Accounts and Back Up Now on Backups, none elsewhere; recovery key on Security plus a tile; restore question has no computer name (not stored with backups); 90+ days unsigned-in and backups older than 7 days are warnings; audit trail opens only Site and Unit entries.
- The page is not an IKeptPage; tabs reload on open.

## App shell and sign-in (uix-app-shell)
- Done: SHL-01, 03, 04, 05, 06, 07, 10 and the sign-in skeleton (122650ea, 0dee410b). Tests written (Tests/Olympus_2.Tests/Shell/), not run (build-only gate).
- For Settings (SET-08): pins live in `ShellPlacesStore` (`Services/ShellPlaces.cs`, `shell-places.json`, per account, `ShellPlacesState.Pinned` in pin order, `TogglePin`). Manage/reorder them there; the sidebar switcher reads them on each page change (`ShellPlacesViewModel.Follow`), so call `HomeViewModel.Places` or reload after a change if the switcher must update at once.
- Round 2 (uix-r2-misc) built: the status pill on pinned units (`PinnedUnitStatus`, read when the switcher opens: `ShellPlacesViewModel.RefreshPinnedStatusAsync`); the bell reads again 3 s after the last audited save (`AuditTrail.EntryWritten` -> `HomeView` posts once per burst -> `NotificationCentreViewModel.Saved`, its own `afterSave` timer); Cancel after 10 s on the sync sign-in check (`LoginViewModel.BeginSyncCheck`, Cancel replaces Exit). Tests in `ShellHeaderTests` and `ShellSignInTests`. Trap: `AuditTrail.EntryWritten` fires inside the writer's transaction on any thread: handlers must not touch the database.
- Left: a Recent test opens on the Equipment Manager's Test Results tab like a search hit (not the hub's Tests tab); the lock card says "Open page: X, with any unsaved changes" for pages that guard leaving, not which draft (needs a page-side summary interface).
- Traps: the search waits only when the view gives a timer (`UseSearchTimer`); `HomeSidebarTests`/`AccountsAndSettingsTests` now expect the WORK / ACROSS ALL SITES labels. `LastSignIn.FilePath` is static: tests point it at a temp file (`ShellSignInTests.OwnLastSignIn`).
