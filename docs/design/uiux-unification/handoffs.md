# UI/UX unification: handoff notes

One section per worktree. A worker that stops before its page is finished writes here: what is done, what is half-done, the exact next step, and any trap. The next worker reads its section first.

## uix-dicom-viewer (DICOM Viewer, DCM-01..10)

Done: DCM-01..10 except the Site Workspace hand-off parts below (see items.md).

Left for the Site Workspace hand-off (SWS, built in parallel), DCM-04 and the toast part of DCM-02:
- **Open in Site Workspace** beside the scope chip (`DicomViewerViewModel.SavedScope`, shown by the page header in a viewer window with a saved series): opens the unit's Images tab with the series selected. Add it as a `PageHeader.Secondary` button bound to a new command once the hub exposes its open-a-unit-tab entry point.
- The save toast's next action ("Saved 2 series to CT 2 · Open in Site Workspace"): `DicomViewerViewModel.OpenSaveSheet`'s close callback sets `StatusText = "Saved N series to the unit."`, which `ViewerNotices` turns into a toast; make it `NotifyUser(title, message, "Open in Site Workspace", action)` with the saved unit (`SaveSeriesViewModel.SelectedUnit`).
- Opened from the hub, Save series pre-selects that site and unit: pass a unit to `OpenSaveSheet` and on to `SaveSeriesViewModel` (its `SaveSeriesContext` locks the unit; a softer pre-select needs a new optional parameter).
Traps: Ctrl+S on the page is the viewer's own key (`KeyMap.ViewerSaveSeries`) and is left to the sheet while it is open (`RunsPageKey`); the viewer stays out of `IKeptPage`.
