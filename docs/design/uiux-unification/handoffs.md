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
## Equipment Manager (uix-equipment-manager)
- Done: EQM-01/02/03/05/06/08/09/10 (unit register, filter bar, bulk changes, status words, footer order, Ctrl+N). Left: EQM-07 (testing screen virtualisation), EQM-04 blocked on the hub.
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
