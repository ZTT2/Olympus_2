# DICOM Viewer: drag-and-drop, ribbon, side panel and window/level Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans (native) or superpowers:subagent-driven-development to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** In the DICOM Viewer: (1) drag a series from the series list onto a pane, (2) replace the toolbar with an Office-style ribbon whose Series group has a thumbnail dropdown with expandable slice lists, (3) let the side panel (Measurements, Profile) expand or pop out into a larger view, (4) rework window/level into a preset dropdown with custom presets and fine-tuning buttons, and (5) correct the ACR low contrast preset to W 100 / L 100.

**Architecture:** The drag carries the series item itself in an Avalonia in-process data format, so OS file drops keep their existing import path. The ribbon is a `TabControl` across the full page width with a fixed-height row of `RibbonGroup`s (no new NuGet package), hosting the existing commands. The side tabs move into one shared control that is docked, widened, or hosted in a separate window that never owns the view model. Custom presets are rows in a new database table, `WindowLevelPresets` (user's decision, 2026-11-08), one list per account (client accounts included), owned by a manager that caches them; the table is classified in the sync catalogue like every other record table.

**Tech Stack:** Avalonia 12.1.1, CommunityToolkit.Mvvm, LiveCharts2 (Profile chart), xUnit (`Tests/Olympus_2.Tests`).

**Spec:** None. This plan is the design proposal; the open decisions are at the end with their defaults.

## Global Constraints

- Build: `dotnet build Olympus_2.sln -nologo -v q --no-incremental` → 0 errors, 0 warnings. Tests: `dotnet test Olympus_2.sln --no-build -nologo --logger "console;verbosity=minimal"` → all pass. Report counts only.
- No new NuGet packages. No new sidebar page (`PageOpeningTests` untouched).
- **One schema change:** the new table `WindowLevelPresets` (Task 9). It is additive (`CREATE TABLE IF NOT EXISTS`; nothing existing is altered or dropped), follows `architecture.md` §5.3, and must be declared in `Olympus.Sync.Contracts/SyncSchema.cs`. A change with a schema migration is reviewed and merged by the user, not merged automatically (CLAUDE.md §4.2).
- Glossary terms: "pane" (never viewport), "imported series" / "series list", "image series" only for saved series, "window/level" (never contrast/brightness), "viewer window" means the existing saved-series window. New terms: **ribbon**, **ribbon group**, **side panel**, **side panel window**, **series picker**, **custom window/level preset**.
- Spacing only from the scale tokens (`SpaceXs` 4, `SpaceSm` 8, `SpaceMd` 12, `SpaceLg` 16, `SpaceXl` 24); dividers only `Rectangle.VDivider`. The toolbar's literal `Margin="4,4"` and its hand-made `Border Width="1"` divider (`DicomViewerView.axaml:102,117`) are not carried over.
- Only control types the theme already styles: `Button` (`Outline`, `IconButton`, `Segment` + `Active`), `ListBox`, `TabControl`, `NumericUpDown`, `CheckBox`, `TextBox`. `Styles/` has no rules for `RepeatButton`, `ToggleButton` or `FlyoutPresenter`, and `Button.Segment.Active` does not match a `ToggleButton`. The one new styled element is the dropdown surface (Task 7, Step 3).
- Icons: only Lucide kinds already used in `Views/` where one fits (verified in use: `MousePointer2`, `Hand`, `ZoomIn`, `Ruler`, `Square`, `Type`, `Activity`, `Shapes`, `Contrast`, `Maximize`, `Play`, `ChevronDown`, `ChevronLeft`, `ChevronRight`, `Check`, `Trash`, `ExternalLink`, `AppWindow`, `LayoutGrid`, `Layers`, `FilePlus`, `FolderOpen`, `Save`, `Columns2`, `Star`, `CircleCheck`, `ImageDown`). Kinds not yet used anywhere (`Triangle`, `Circle`, `PenLine`, `Crosshair`) must be confirmed to compile before use.
- Commit messages: `Area: one-line summary`, ending with the session's `Co-Authored-By` trailer. Files keep CRLF in the working copy.
- Tests use `SyntheticDicom` only.

## Review Focus

Conditions no happy-path test covers; each has a test in the task named.

1. **Explorer file drops still import** when a series drag format also exists (Task 3).
2. **A click or double-click on a series is not a drag** (Task 2).
3. **Dropping a series on a pane that is still decoding** shows the new series, never the old frame (Task 3).
4. **A stale drag item** (the series was re-imported during the drag, so its item was replaced) changes nothing (Task 3).
5. **Closing the page, or the hosting viewer window, while the side panel is popped out** closes the side panel window and disposes the view model once (Task 6).
6. **Custom presets and an older or changed database:** a database created before this change gets the table at start-up and loses nothing; two presets whose names differ only by case are refused by the database as well as by the manager; a restore or sync that changes the rows is picked up the next time a viewer opens (Task 9).
7. **A narrow window** (the hosted viewer window's minimum is 720 px): the ribbon keeps its height and scrolls sideways; the expanded side panel never squeezes the panes below 480 px and never gets narrower than its docked width (Tasks 5, 7).

## Current state (verified in the code)

- Series list: `ListBox` with `DoubleTapped` → `OpenInPane` (`DicomViewerView.axaml:45`, `DicomViewerViewModel.cs:203`). `OpenInPane(item, pane)` already takes a target pane, flushes annotations and makes the pane active.
- The page accepts OS file/folder drops (`DicomViewerView.axaml.cs:18–32`).
- Avalonia 12.1.1 (package XML docs): `DragDrop.DoDragDropAsync(PointerPressedEventArgs, IDataTransfer, DragDropEffects)` needs the *press* event; `DataFormat.CreateInProcessFormat<T>(string)`; `DataTransferItem.Create<T>(format, value)`; `TryGetValue<T>(format)`; `DragDrop.DragEnterEvent` / `DragLeaveEvent`.
- Toolbar: one `WrapPanel` in the panes column only (`DicomViewerView.axaml:88–194`); it wraps to more rows on narrow windows, which changes the pane height. No test or code-behind refers to the names `Toolbar`, `ToolList`, `SideTabs` or `SeriesList`.
- Side tabs: `TabControl` (Measurements, Profile, Header) at `SidePanelWidth` 360; the selected tab is not on the view model.
- Keyboard: `OnKeyDown` (`DicomViewerView.axaml.cs:54`) ignores keys whose source is `TextBox`, `Button`, `ListBoxItem`, `ComboBox` or `CheckBox` — not `TabItem`, so arrow keys on a focused tab header also step slices today.
- An empty pane shows "Double-click a series in the list to show it here." (`DicomImageCanvas.cs:158`); the active pane draws `OverlayPalette.ActivePaneBorder`.
- Hosted viewer window (`DicomViewerWindow`): `MinWidth="720"`, page margin 16; `IsHosted` hides the series list and import; `IsReadOnly` for client accounts; the window disposes its view model on close.
- Presets: `WindowPresets.For(modality)` → six CT presets; `ViewerPaneViewModel.Presets` is recomputed on every read; keys 1–6 index it. ACR low contrast is `new WindowLevel(0, 100)` (L 0 / W 100), asserted at `WindowLevelAndGeometryTests.cs:60`.
- **`AppSettings` is not usable for presets:** its table is created only by `SuiteSeeder.CreateSuiteSchema`, and the app starts with `DatabaseSchema.EnsureCreated()` (`App.axaml.cs:89`, suites off), so the table does not exist in the running app. Presets therefore get their own table.
- **How a table is added** (`Data/DatabaseSchema.cs:93–137`): each module has a static `CreateTables()` called from `EnsureCreated()` before `CalendarTaskRepository.EnsureTables()` and `SyncStore.EnsureSchema()`. `EnsureSchema` adds the `Uid` column, its unique index and the fill trigger to every table the catalogue lists as a record, so a manager does not declare `Uid` itself.
- **Sync catalogue** (`Olympus.Sync.Contracts/SyncSchema.cs`): every table and column must be declared with `Root(name, group, "columns…", natural: …)`; `SyncSchemaTests` fails for an unclassified table or column and pins the counts (40 tables, 15 children, 25 records, 23 `UidTables`) at `SyncSchemaTests.cs:67–70`. Audited entities are mapped to their tables in the same file (line ~147).
- **Write rule** (`ImageSeriesManager`): every write calls `ClientAccess.EnsureCanEdit()` and records an `AuditTrail.Record(transaction, entity, entityId, action, …)` in the same transaction.
- Test helpers that exist: `ViewerPolishTests.Viewer(TempFolder t, bool two = true)`, `.Show(vm)`, `.Press(target, key)`; `ViewerPaneTests.Series(t, slices)`, `.Loaded(t, slices)`, `.Host(pane)`; `DicomViewerViewModelTests.TwoSeriesAndJunk()`; `ClientImagesTests.AddClient(siteIds)`.

## File Structure

| File | Responsibility |
|---|---|
| Create `Controls/DragThreshold.cs` | `Exceeded(start, current)`: 4 px rule. Pure. |
| Create `Controls/SeriesDrag.cs` | The in-process `DataFormat<ImportedSeriesItem>`, `Create`, `TryGet`. |
| Create `Views/ViewerSidePanelView.axaml(.cs)` | The side panel: the three tabs and the Expand / Pop out buttons. |
| Create `Views/ViewerSidePanelWindow.axaml(.cs)` | Side panel window; never disposes the view model. |
| Create `Models/Imaging/SidePanelMode.cs` | `enum SidePanelMode`, and `SidePanelLayout.ExpandedWidth(total)`. Pure. |
| Create `Controls/RibbonGroup.cs` | A titled group for the ribbon row (templated `HeaderedContentControl`). |
| Create `ViewModels/ViewerRibbonLayout.cs` | Static tabs → groups → command names; drives the "nothing was lost" test. |
| Create `Controls/SeriesPicker.axaml(.cs)`, `ViewModels/SeriesPickerRow.cs` | Dropdown with one flat, virtualised list of series rows and slice rows. |
| Create `Models/Imaging/WindowPresetManager.cs` | Table `WindowLevelPresets`: per-account presets: create, read (cached), save, delete, forget a deleted account. |
| Modify `Data/DatabaseSchema.cs`, `Olympus.Sync.Contracts/SyncSchema.cs`, `Models/UserManager.cs` | Call `WindowPresetManager.CreateTables()`; declare the table in the catalogue; delete an account's presets with the account. |
| Modify `Models/Imaging/WindowLevel.cs` | ACR low contrast value; `WindowPreset.IsCustom`, `ValueText`. |
| Modify `Views/DicomViewerView.axaml(.cs)` | Page grid (ribbon row), drag source, drop routing, side panel host, keyboard list. |
| Modify `Controls/DicomImageCanvas.cs`, `Controls/OverlayPalette.cs` | Drop target, drop highlight, empty-pane hint. |
| Modify `Styles/Controls.axaml` | `RibbonGroup` template; dropdown surface style (`Border.DropdownSurface`). |
| Modify `ViewModels/DicomViewerViewModel.cs`, `.Panels.cs`, `ViewerPaneViewModel.cs` | Members listed per task. |
| Tests | New: `DragThresholdTests`, `WindowPresetManagerTests`; edit `Sync/SyncSchemaTests` (counts); `ViewerRibbonTests`, `SidePanelLayoutTests`. Additions: `ViewerPolishTests` (view-model + headless view tests, where `Viewer`/`Show`/`Press` live), `ViewerPaneTests`, `WindowLevelAndGeometryTests`, `DicomViewerWindowTests`. |
| Docs | `glossary.md`, `CODEBASE.md` §8.17 and §2.5 and §14.3, `architecture.md` §13 + two decision rows. |

All view-model tests below that need a loaded viewer go in `ViewerPolishTests` and start with `using var t = new TempFolder(); using var vm = await Viewer(t);` (two imported synthetic CT series, `vm.Series[0]` and `[1]`). Pane tests go in `ViewerPaneTests` and start with `var pane = await Loaded(t);`.

---

## Task 1: Correct the ACR low contrast preset

**Files:** Modify `Models/Imaging/WindowLevel.cs:71`; Test `Tests/Olympus_2.Tests/Imaging/WindowLevelAndGeometryTests.cs:60`.

- [ ] **Step 1:** Change the assertion at line 60 to `Assert.Equal(new WindowLevel(100, 100), p[5].Value);` (constructor order is centre, width).
- [ ] **Step 2:** Run `dotnet test --filter "FullyQualifiedName~Ct_presets_in_order"` → FAIL.
- [ ] **Step 3:** Change the preset to `new WindowPreset("ACR low contrast", new WindowLevel(100, 100))`.
- [ ] **Step 4:** Run the filter → PASS. `ViewerPolishTests.cs:253` reads the value from `Presets[5]`, so it needs no change.
- [ ] **Step 5:** Commit `Viewer: ACR low contrast preset is W 100 / L 100`.

## Task 2: Drag source on the series list

**Files:** Create `Controls/DragThreshold.cs`, `Controls/SeriesDrag.cs`; Modify `Views/DicomViewerView.axaml:45–65`, `Views/DicomViewerView.axaml.cs`; Test `Tests/Olympus_2.Tests/Imaging/DragThresholdTests.cs`.

**Interfaces — Produces:**
- `static class DragThreshold { public const double Pixels = 4; public static bool Exceeded(Point start, Point current); }`
- `static class SeriesDrag { public static readonly DataFormat<ImportedSeriesItem> Format = DataFormat.CreateInProcessFormat<ImportedSeriesItem>("olympus.imported-series"); public static DataTransfer Create(ImportedSeriesItem item); public static ImportedSeriesItem? TryGet(IDataTransfer data); }`

- [ ] **Step 1: Failing tests**

```csharp
[Fact] public void Small_movement_is_a_click_not_a_drag()
    => Assert.False(DragThreshold.Exceeded(new Point(10, 10), new Point(12, 11)));
[Fact] public void Movement_past_four_pixels_starts_a_drag()
    => Assert.True(DragThreshold.Exceeded(new Point(10, 10), new Point(15, 10)));
[Fact] public void A_series_drag_carries_the_item_itself()
{
    var item = new ImportedSeriesItem(SyntheticSeries());      // one synthetic series, as ViewerPaneTests.Series builds it
    Assert.Same(item, SeriesDrag.TryGet(SeriesDrag.Create(item)));
}
[Fact] public void Something_that_is_not_a_series_drag_gives_null()
    => Assert.Null(SeriesDrag.TryGet(new DataTransfer()));
```

- [ ] **Step 2:** Run `--filter "FullyQualifiedName~DragThresholdTests"` → FAIL.
- [ ] **Step 3: Implement.** On the series `ListBox`: `PointerPressed` (left button) keeps the `PointerPressedEventArgs`, its point and the item under the pointer; `PointerMoved`, once `DragThreshold.Exceeded`, calls `DragDrop.DoDragDropAsync(pressArgs, SeriesDrag.Create(item), DragDropEffects.Copy)` and clears the kept args; `PointerReleased` and `PointerCaptureLost` clear them too. Nothing is marked handled before the threshold, so selection and `DoubleTapped` are unchanged. Add the tooltip line "Drag onto a pane, or double-click" to the series rows (after the existing warning text, when there is one).
- [ ] **Step 4:** Filter → PASS.
- [ ] **Step 5:** Commit `Viewer: series list starts a drag after a 4 px threshold`.

## Task 3: Pane drop target

**Files:** Modify `Controls/DicomImageCanvas.cs`, `Controls/OverlayPalette.cs`, `Views/DicomViewerView.axaml.cs:23–32`, `ViewModels/DicomViewerViewModel.cs`; Test additions to `ViewerPolishTests.cs`, `ViewerPaneTests.cs`.

**Interfaces:**
- Consumes: `SeriesDrag.TryGet` (Task 2); existing `OpenInPane(ImportedSeriesItem, ViewerPaneViewModel?)`.
- Produces: `DicomViewerViewModel.DropSeries(ImportedSeriesItem item, ViewerPaneViewModel pane) : bool` — false and no change when `item` is no longer in `Series` or `pane` is not in `Panes`; otherwise `OpenInPane(item, pane)` and true. `DicomImageCanvas.IsDropTargetProperty` (styled, `AffectsRender`). `OverlayPalette.DropTargetBorder` (2 px accent pen), `DropTargetWash` (accent at ~20 % alpha) — fixed colours like the rest of the overlay palette, since the image area is black in both themes.

- [ ] **Step 1: Failing tests**

```csharp
[Fact]
public async Task Dropped_series_loads_into_the_target_pane_and_makes_it_active()
{
    using var t = new TempFolder(); using var vm = await Viewer(t);
    vm.SetLayoutCommand.Execute("2");
    Assert.True(vm.DropSeries(vm.Series[1], vm.Panes[1]));
    Assert.Same(vm.Series[1].Series, vm.Panes[1].Series);
    Assert.Same(vm.Panes[1], vm.ActivePane);
}

[Fact]
public async Task A_stale_item_changes_nothing()
{
    using var t = new TempFolder(); using var vm = await Viewer(t);
    var stale = vm.Series[1];
    vm.Series.RemoveAt(1);
    var before = vm.ActivePane.Series;
    Assert.False(vm.DropSeries(stale, vm.ActivePane));
    Assert.Same(before, vm.ActivePane.Series);
}

[Fact]   // ViewerPaneTests: series A with a loader that blocks on a TaskCompletionSource
public async Task Loading_a_second_series_never_shows_the_first_series_pending_frame()
{
    // pane.Load(a, slowLoader); pane.Load(b); release the slow loader; await pane.LoadTask;
    // Assert.Same(b, pane.Series); Assert.Equal(b's frame width, pane.Frame!.Width)  (a and b have different sizes)
}

[Fact]   // ViewerPolishTests
public async Task A_file_drop_still_imports()
{
    using var t = new TempFolder(); using var vm = new DicomViewerViewModel();
    await vm.ImportDroppedAsync(new[] { SyntheticFolder(t) });
    Assert.Single(vm.Series);
}
```

- [ ] **Step 2:** Run `--filter "FullyQualifiedName~ViewerPolishTests|FullyQualifiedName~ViewerPaneTests"` → new tests FAIL.
- [ ] **Step 3: Implement.**
  - `DicomImageCanvas`: `DragDrop.SetAllowDrop(this, true)`. `DragEnter`: `IsDropTarget = SeriesDrag.TryGet(e.DataTransfer) is not null`. `DragLeave`, `Drop`: `IsDropTarget = false`. `DragOver` only sets `e.DragEffects` (Copy for a series; untouched otherwise so the page's file handler decides) — it fires on every mouse move and must not invalidate the canvas. `Drop`: `vm.DropSeries(item, Pane)`, `e.Handled = true`, then `Focus()` so the wheel and keys act on the new series at once.
  - `Render`: when `IsDropTarget`, fill `DropTargetWash`, draw `DropTargetBorder` and the centred text "Drop to open here" with the existing `DrawCenteredMessage`. Drawn after the image and before the active-pane border.
  - Empty-pane hint becomes "Drag a series here, or double-click it in the list."
  - Page handlers in `DicomViewerView`: return at once when `SeriesDrag.TryGet` is not null; files continue to `ImportDroppedAsync`.
- [ ] **Step 4:** Filter → PASS. Manual: four panes, drag to pane 3; drag an Explorer folder onto the page.
- [ ] **Step 5:** Commit `Viewer: drop a series from the list onto a pane`.

## Task 4: Extract the side panel (no behaviour change)

**Files:** Create `Views/ViewerSidePanelView.axaml(.cs)`; Modify `Views/DicomViewerView.axaml:213–311`, `ViewModels/DicomViewerViewModel.Panels.cs`; Test addition to `ViewerPolishTests.cs`.

**Interfaces — Produces:** `ViewerSidePanelView : UserControl` (`x:DataType="vm:DicomViewerViewModel"`, inherits the page's `DataContext`); `DicomViewerViewModel.SelectedSideTab : int` (0 Measurements, 1 Profile, 2 Header).

- [ ] **Step 1: Failing test**

```csharp
[Fact]
public async Task The_side_panel_is_one_control_and_its_tab_is_kept_on_the_view_model()
{
    using var t = new TempFolder(); using var vm = await Viewer(t);
    var (window, view) = Show(vm);
    try
    {
        var panel = view.GetVisualDescendants().OfType<ViewerSidePanelView>().Single();
        vm.SelectedSideTab = 1;
        Assert.Equal(1, panel.GetVisualDescendants().OfType<TabControl>().First().SelectedIndex);
    }
    finally { window.Close(); }
}
```

- [ ] **Step 2:** Run → FAIL.
- [ ] **Step 3: Implement.** Move the `TabControl` (three tabs and its tab-strip style) unchanged; two-way bind `SelectedIndex` to `SelectedSideTab`. Bindings inside that reach the view model through `$parent[UserControl]` keep working because the new control is a `UserControl` with the same `DataContext`.
- [ ] **Step 4:** Run the `Imaging` and `Views` test folders → PASS.
- [ ] **Step 5:** Commit `Viewer: move the side tabs into ViewerSidePanelView`.

## Task 5: Expand the side panel in place

**Files:** Create `Models/Imaging/SidePanelMode.cs`; Modify `ViewModels/DicomViewerViewModel.Panels.cs`, `Views/DicomViewerView.axaml(.cs)`, `Views/ViewerSidePanelView.axaml`; Tests `SidePanelLayoutTests.cs`, addition to `ViewerPolishTests.cs`.

**Interfaces — Produces:**
- `enum SidePanelMode { Docked, Expanded, PoppedOut }`
- `static class SidePanelLayout { const double Docked = 360; const double MinPanes = 480; static double ExpandedWidth(double available); }` — `available` is the width shared by panes and side panel; result = 45 % of it, reduced so the panes keep `MinPanes`, never below `Docked`.
- `DicomViewerViewModel.SidePanelMode` (observable), `IsSidePanelExpanded`, `IsSidePanelPoppedOut`; `ToggleExpandSidePanelCommand` (Docked ↔ Expanded; no effect while PoppedOut).

- [ ] **Step 1: Failing tests**

```csharp
[Theory]
[InlineData(2000, 900)]     // 45 %
[InlineData(1000, 450)]     // 45 %, panes keep 550
[InlineData(900, 420)]      // panes keep 480
[InlineData(700, 360)]      // never narrower than docked
public void Expanded_width(double available, double expected)
    => Assert.Equal(expected, SidePanelLayout.ExpandedWidth(available), 3);

[Fact]
public void Expand_toggles_between_docked_and_expanded()
{
    using var vm = new DicomViewerViewModel();
    vm.ToggleExpandSidePanelCommand.Execute(null);
    Assert.Equal(SidePanelMode.Expanded, vm.SidePanelMode);
    vm.ToggleExpandSidePanelCommand.Execute(null);
    Assert.Equal(SidePanelMode.Docked, vm.SidePanelMode);
}
```

- [ ] **Step 2:** Run → FAIL.
- [ ] **Step 3: Implement.** The side column's width is set from code-behind: `Docked` when docked; `ExpandedWidth(available)` when expanded, recomputed on the page's size change. Applied in one step, **not animated** (each intermediate width would re-fit and redraw every pane). Two icon buttons at the right end of the side panel's tab strip: Expand (`ChevronLeft`, tooltip "Expand the panel"; while expanded `ChevronRight`, "Restore the panel width") and Pop out (`ExternalLink`, Task 6). `Maximize` is not used here: it already means "Reset view".
- [ ] **Step 4:** Run → PASS. Manual at 1366 px and 2200 px, and in a hosted viewer window at 720 px.
- [ ] **Step 5:** Commit `Viewer: expand the side panel in place`.

## Task 6: Pop the side panel out into its own window

**Files:** Create `Views/ViewerSidePanelWindow.axaml(.cs)`; Modify `ViewModels/DicomViewerViewModel.cs` (`Dispose`, `IsDisposed`), `.Panels.cs`, `Views/DicomViewerView.axaml(.cs)`; Test additions to `Tests/Olympus_2.Tests/Views/DicomViewerWindowTests.cs`.

**Interfaces — Produces:**
- `DicomViewerViewModel.PopOutSidePanelCommand`, `DockSidePanelCommand`; `event EventHandler? SidePanelWindowRequested`, `SidePanelWindowCloseRequested` (the view opens and closes the window; the view model never touches a `Window`); `IsDisposed : bool`; `SidePanelWindowTitle : string`.
- `ViewerSidePanelWindow.Show(Window owner, DicomViewerViewModel vm, Control panel) : ViewerSidePanelWindow`; `internal static PixelPoint ClampToWorkingArea(PixelPoint position, PixelSize size, PixelRect workingArea)`.

- [ ] **Step 1: Failing tests**

```csharp
[Fact]
public void Pop_out_and_dock_change_the_mode_and_keep_the_view_model()
{
    var vm = new DicomViewerViewModel();
    vm.PopOutSidePanelCommand.Execute(null);
    Assert.Equal(SidePanelMode.PoppedOut, vm.SidePanelMode);
    vm.DockSidePanelCommand.Execute(null);
    Assert.Equal(SidePanelMode.Docked, vm.SidePanelMode);
    Assert.False(vm.IsDisposed);
    vm.Dispose();
}

[Fact]
public void Disposing_the_page_asks_the_side_panel_window_to_close_once()
{
    var vm = new DicomViewerViewModel();
    var closes = 0;
    vm.SidePanelWindowCloseRequested += (_, _) => closes++;
    vm.PopOutSidePanelCommand.Execute(null);
    vm.Dispose(); vm.Dispose();
    Assert.Equal(1, closes);
    Assert.True(vm.IsDisposed);
}

[Fact]
public void A_window_position_off_screen_is_moved_into_the_working_area()
    => Assert.Equal(new PixelPoint(1120, 0),
        ViewerSidePanelWindow.ClampToWorkingArea(new PixelPoint(3000, -50), new PixelSize(800, 600), new PixelRect(0, 0, 1920, 1040)));
```

- [ ] **Step 2:** Run → FAIL.
- [ ] **Step 3: Implement.**
  - The view handles `SidePanelWindowRequested`: removes `ViewerSidePanelView` from the page (a control lives in one visual tree), sets the side column width to 0 so the panes take the space, and shows the window with `owner = TopLevel.GetTopLevel(this) as Window` (the main window, or the hosting viewer window).
  - Window: `Title="{Binding SidePanelWindowTitle}"` ("<series title> · Measurements and profile", following the active pane); background `WindowBackgroundColor` and content margin 16 as in `DicomViewerWindow.axaml`; initial 720 × 800 capped to the working area; `MinWidth="420" MinHeight="360"`; position clamped with `ClampToWorkingArea`; `ShowInTaskbar="False"`. The pop-out button is hidden inside the window; a "Dock back" button takes its place.
  - Closing the window (its X, or `DockSidePanelCommand`) puts the control back and sets `Docked`. The window never disposes the view model. `Dispose()` raises the close request first, guarded by `IsDisposed`. If the page's view is detached while the panel is out (navigation), the view also closes the window in `OnDetachedFromVisualTree`.
- [ ] **Step 4:** Run → PASS. Manual: pop out, move to a second monitor, draw an ROI and see the Measurements list update; switch page; repeat in a hosted viewer window and close that window.
- [ ] **Step 5:** Commit `Viewer: pop the side panel out to a window`.

## Task 7: Ribbon replaces the toolbar

**Files:** Create `Controls/RibbonGroup.cs`, `ViewModels/ViewerRibbonLayout.cs`; Modify `Views/DicomViewerView.axaml` (page grid and lines 88–194), `Views/DicomViewerView.axaml.cs:54`, `Styles/Controls.axaml`, `ViewModels/DicomViewerViewModel.cs`, `.Panels.cs` (`ToolOption.Icon`); Test `Tests/Olympus_2.Tests/ViewModels/ViewerRibbonTests.cs`, addition to `ViewerPolishTests.cs`.

**Interfaces:**
- Consumes: every existing toolbar command, unchanged; side panel commands (Tasks 5–6).
- Produces: `RibbonGroup : HeaderedContentControl` (header = title under the content); `sealed record ToolOption(ViewerTool Tool, string Label, string Tip, LucideIconKind Icon)`; `DicomViewerViewModel.SelectedRibbonTab : int`, `IsRibbonMinimised : bool`, `ToggleRibbonCommand`; `ViewerRibbonLayout.TabsFor(bool isHosted) : IReadOnlyList<RibbonTabInfo>` (`Name`, `Groups` each with `Title` and `CommandNames`), `AllCommandNames()`.

| Tab | Group | Contents |
|---|---|---|
| Home | Tools | Select, Pan, Zoom, Distance, Angle, Ellipse, Rectangle, Freehand, Profile, Probe, Text |
| Home | Window | preset dropdown, W and L with − / + (Task 10), Invert, Reset view, Cine |
| Series *(not when `IsHosted`)* | Import | Import files, Import folder |
| Series *(not when `IsHosted`)* | Series | series picker (Task 8) |
| Layout | Panes | 1 / 2 / 4, Sync slices, Sync W/L, Sync zoom |
| Layout | Side panel | Expand, Pop out, Dock back |
| Image | Saved image | Save to unit… *(not when `IsHosted`)*, Compare with baseline, Mark as key image, Mark as baseline, key-image badge |
| Image | Export | Export PNG |

- [ ] **Step 1: Failing tests**

```csharp
[Fact]
public void Ribbon_hosts_every_former_toolbar_command_exactly_once()
{
    var names = ViewerRibbonLayout.AllCommandNames();
    Assert.Equal(names.Count, names.Distinct().Count());
    foreach (var expected in new[] { "ApplyPresetCommand", "ToggleInvertCommand", "ResetViewCommand", "ToggleCineCommand",
                 "SetLayoutCommand", "SaveToUnitCommand", "CompareWithBaselineCommand", "MarkAsKeyImageCommand",
                 "MarkAsBaselineCommand", "ExportPngCommand", "ImportFilesCommand", "ImportFolderCommand" })
        Assert.Contains(expected, names);
}

[Fact]
public void Every_ribbon_command_name_is_a_real_command_on_the_view_model()
{
    foreach (var name in ViewerRibbonLayout.AllCommandNames())
        Assert.NotNull(typeof(DicomViewerViewModel).GetProperty(name));
}

[Fact]
public void Hosted_viewer_has_no_series_tab()
    => Assert.DoesNotContain(ViewerRibbonLayout.TabsFor(isHosted: true), t => t.Name == "Series");

[Fact]   // ViewerPolishTests: arrow keys on a focused ribbon tab don't step slices
public async Task Keys_on_a_ribbon_tab_are_not_pane_shortcuts()
{
    using var t = new TempFolder(); using var vm = await Viewer(t);
    var (window, view) = Show(vm);
    try
    {
        var tab = view.GetVisualDescendants().OfType<TabItem>().First();
        var before = vm.ActivePane.SliceIndex;
        Press(tab, Key.Down);
        Assert.Equal(before, vm.ActivePane.SliceIndex);
    }
    finally { window.Close(); }
}
```

- [ ] **Step 2:** Run `--filter "FullyQualifiedName~ViewerRibbonTests|FullyQualifiedName~ViewerPolishTests"` → FAIL.
- [ ] **Step 3: Implement.**
  - **Page layout.** The page grid becomes `RowDefinitions="Auto,*"`: the ribbon in row 0 **across the whole page** (series list, panes and side panel below it in row 1), inside one `Border Classes="Panel"`. Full width gives the groups room, so sideways scrolling is rare, and the three areas below share one top edge. The `DialogHost` spans both rows.
  - **Ribbon = `TabControl`** with the same tab-strip template as the side panel (move that style to `Styles/Controls.axaml` as `TabControl.Strip` and use it in both, so the two tab rows look identical). Each tab's content is a horizontal `ScrollViewer` (scroll bar hidden) holding a horizontal `StackPanel` of `RibbonGroup`s.
  - **Fixed height.** The tab content has `Height="72"`; nothing wraps, so switching tabs or resizing never changes the pane height or re-fits the images.
  - **Group look** (`RibbonGroup` template in `Styles/Controls.axaml`): content centred above, title below in `Hint` style, a `VDivider` after each group but the last, `SpaceSm` between controls, `SpaceMd` around the divider.
  - **Tools.** Keep the existing `ListBox` (`ToolOptions` / `SelectedToolOption`, so selection needs no new code), with an item template of icon above label (`ToolOption.Icon`; kinds: MousePointer2, Hand, ZoomIn, Ruler, Triangle\*, Circle\*, Square, PenLine\*, Activity, Crosshair\*, Type — \* confirm they compile, else Shapes). The selected item uses the `Segment.Active` colours (`AccentColor10` background, `AccentColor` border) so "selected" looks the same as the Panes 1/2/4 buttons. Thin `VDivider`s between the navigate (Select, Pan, Zoom), measure (Distance, Angle), region (Ellipse, Rectangle, Freehand) and other (Profile, Probe, Text) tools.
  - **Minimise.** A chevron button at the right of the tab strip (`ChevronDown`, tooltip "Hide the ribbon" / "Show the ribbon") toggles `IsRibbonMinimised`, which hides the 72 px content row. Selecting a tab while minimised shows it again.
  - **Dropdown surface.** Add `Border.DropdownSurface` to `Styles/Controls.axaml` (panel background, `BorderColor` 1 px, `SmCornerRadius`, `SpaceSm` padding) and give `FlyoutPresenter` transparent background and zero padding inside the viewer, so the two dropdowns (Tasks 8, 10) match the app's panels in both themes.
  - **Keyboard.** Add `TabItem` and `NumericUpDown` to the ignore list in `OnKeyDown`. After a tool is chosen, focus the active pane's canvas so arrows, wheel and 1–6 work without a second click.
  - Remove the old toolbar `WrapPanel`.
- [ ] **Step 4:** Run the `Imaging`, `Views` and `ViewModels` folders → PASS. Manual at 1000 px and 2200 px; light and dark theme; hosted viewer window at 720 px.
- [ ] **Step 5:** Commit `Viewer: ribbon replaces the toolbar`.

## Task 8: Series picker with thumbnails and expandable slices

**Files:** Create `Controls/SeriesPicker.axaml(.cs)`, `ViewModels/SeriesPickerRow.cs`; Modify `ViewModels/DicomViewerViewModel.cs`; Test additions to `ViewerPolishTests.cs`.

**Interfaces — Produces:**
- `abstract record SeriesPickerRow; sealed record SeriesRow(ImportedSeriesItem Item) : SeriesPickerRow; sealed record SliceRow(ImportedSeriesItem Item, int Index, string Label) : SeriesPickerRow;`
- `DicomViewerViewModel.PickerRows : ObservableCollection<SeriesPickerRow>` (kept in step with `Series`); `ToggleSeriesExpandedCommand(ImportedSeriesItem)`; `OpenSliceCommand(SliceRow)`; `ImportedSeriesItem.IsExpanded` (observable); `ActiveSeriesItem : ImportedSeriesItem?` (the item shown in the active pane).

- [ ] **Step 1: Failing tests**

```csharp
[Fact]
public async Task Expanding_a_series_lists_its_slices_under_it_and_collapsing_removes_them()
{
    using var t = new TempFolder(); using var vm = await Viewer(t);
    var n = vm.Series[0].Series.FrameCount;
    Assert.Equal(2, vm.PickerRows.Count);
    vm.ToggleSeriesExpandedCommand.Execute(vm.Series[0]);
    Assert.Equal(2 + n, vm.PickerRows.Count);
    Assert.StartsWith($"1 / {n}", ((SliceRow)vm.PickerRows[1]).Label);
    Assert.IsType<SeriesRow>(vm.PickerRows[1 + n]);
    vm.ToggleSeriesExpandedCommand.Execute(vm.Series[0]);
    Assert.Equal(2, vm.PickerRows.Count);
}

[Fact]
public async Task Choosing_a_slice_opens_that_series_at_that_slice()
{
    using var t = new TempFolder(); using var vm = await Viewer(t);
    vm.OpenSliceCommand.Execute(new SliceRow(vm.Series[1], 3, ""));
    Assert.Same(vm.Series[1].Series, vm.ActivePane.Series);
    Assert.Equal(3, vm.ActivePane.SliceIndex);
}

[Fact]
public async Task Re_importing_a_series_drops_its_slice_rows()
{
    using var t = new TempFolder(); using var vm = await Viewer(t);
    vm.ToggleSeriesExpandedCommand.Execute(vm.Series[0]);
    vm.Series[0] = new ImportedSeriesItem(vm.Series[0].Series);     // what a re-import does
    Assert.Equal(2, vm.PickerRows.Count);
}
```

- [ ] **Step 2:** Run → FAIL.
- [ ] **Step 3: Implement.**
  - Button (`Outline`, 260 px wide, 56 px high): the active pane's series thumbnail (40 px) + title and detail on two lines (trimmed with ellipsis) + `ChevronDown`; with nothing loaded: "No series loaded". A `Flyout` holding a `Border.DropdownSurface` 380 px wide, max height 480 px.
  - **One flat virtualised `ListBox`** of `PickerRows` with two data templates. A list nested in an `Expander` per series would lose virtualisation and create every row of a 300-slice series at once.
  - Series row: the same template as the series list (64 px thumbnail, title, detail, warning line) plus a chevron button (`ChevronRight` / `ChevronDown`) → `ToggleSeriesExpandedCommand`; the series in the active pane has the accent left edge; click → `OpenInPane`, close the flyout, focus the active pane. Share the row template with the series list through one `DataTemplate` resource so the two never drift.
  - Slice row: indented `SpaceXl`, 28 px high, text "n / N · position mm" using `ImageGeometry.SlicePosition` on the header already in memory (no file is read), or "n / N" when there is no position; the slice shown in the active pane is marked with `Check`; click → `OpenSliceCommand`, flyout stays open so several slices can be tried.
  - Slice rows are built only when a series is expanded and removed when it collapses, is replaced, or is removed. Opening the flyout scrolls the active series into view.
  - No dragging from the picker: a drag out of a light-dismiss flyout is unreliable; dragging stays on the series list.
- [ ] **Step 4:** Run → PASS. Manual: a 300-slice series expands without a pause; scrolling is smooth.
- [ ] **Step 5:** Commit `Viewer: series picker with thumbnails and expandable slices`.

## Task 9: Custom window/level presets (per-account table, manager, sync catalogue)

**Files:** Create `Models/Imaging/WindowPresetManager.cs`; Modify `Data/DatabaseSchema.cs:124` (after `ImageSeriesManager.CreateTables()`), `Olympus.Sync.Contracts/SyncSchema.cs` (group B list), `Models/UserManager.cs:263–266` (`DeleteUser`), `Models/Imaging/WindowLevel.cs` (`WindowPreset`), `ViewModels/ViewerPaneViewModel.cs:82`, `ViewModels/DicomViewerViewModel.cs` (subscribe / unsubscribe); Tests: create `Tests/Olympus_2.Tests/Imaging/WindowPresetManagerTests.cs`, edit `Tests/Olympus_2.Tests/Sync/SyncSchemaTests.cs:67–70`.

**Rules (user's decisions, 2026-11-08):**
- Presets are **per account**: each account sees, saves and deletes only its own.
- **Client accounts can define presets too.** This is the account's own display preference, not practice data, so the manager does **not** call `ClientAccess.EnsureCanEdit()`. It is a stated exception to "every write is refused for clients" and gets a decision row in `architecture.md` (Task 11). A client can never read or change another account's presets: every query is filtered by the signed-in account's id, taken from `GlobalConfig.currentUser`, never from a parameter.
- Not audited: like saved annotations ("working notes, not audited"), a personal preset is not a record. *(Default; say if preset changes should be in the audit trail.)*

**Table:**

```sql
CREATE TABLE IF NOT EXISTS WindowLevelPresets (
    ID        INTEGER PRIMARY KEY AUTOINCREMENT,
    UserID    INTEGER NOT NULL REFERENCES Users(ID),   -- the owning account
    Modality  TEXT NOT NULL,                           -- DICOM modality code, upper-case ("CT", "MR")
    Name      TEXT NOT NULL,                           -- trimmed, at most 40 characters
    Centre    REAL NOT NULL,                           -- window level
    Width     REAL NOT NULL,                           -- window width, >= 1
    CreatedAt TEXT NOT NULL);                          -- ISO 8601 UTC, as the other tables write it
CREATE UNIQUE INDEX IF NOT EXISTS UX_WindowLevelPresets_User_Modality_Name
    ON WindowLevelPresets (UserID, Modality, Name COLLATE NOCASE);
```

No `Uid` in this SQL: `SyncStore.EnsureSchema` adds the column, its unique index and the fill trigger once the table is in the catalogue.

**Catalogue entry** (group B; `UserID` is a link to `Users`, as `CalendarTasks.AssignedUserID` is; `clientPush: true` as on `Users`, because a client account writes its own rows):

```csharp
Root("WindowLevelPresets", B, "ID# UserID>Users Modality Name Centre Width CreatedAt", clientPush: true,
    note: "Custom window/level presets of the DICOM Viewer; each row belongs to one account (UserID) and is written by that account, client accounts included."),
```

Read the neighbouring `Root(...)` lines and `Every_table_is_declared_consistently` first and match their conventions. **Open point for sync, to state in the PR:** the catalogue filters what a client receives by site path, and this table has no site; the rule "a row goes only to its owner" belongs to the sync server stages (design OLY-19 §10.2) and is not built here. Until then nothing syncs, so nothing leaks; the note above records the intent.

**Interfaces — Produces:**
- `sealed record WindowPreset(string Name, WindowLevel Value, bool IsCustom = false)` with `string ValueText` → "W 400 · L 40" (invariant; decimals only when needed).
- `static class WindowPresetManager`:
  - `void CreateTables()`
  - `IReadOnlyList<WindowPreset> All(string modality)` — built-in presets, then the signed-in account's custom presets ordered by `ID`; with nobody signed in, built-in only. `Custom(string modality)`.
  - `string? Save(string modality, string name, WindowLevel value)` → null, or "Sign in to save a preset.", "Enter a name.", "The name can be at most 40 characters.", "A preset with this name already exists." (a built-in name or one of this account's, any case, trimmed)
  - `void Delete(string modality, string name)` — this account's preset only; a built-in or unknown name is ignored.
  - `void ForgetUser(SqliteTransaction transaction, int userId)` — deletes that account's presets; called from `UserManager.DeleteUser` in its transaction, next to `ClientAccess.ForgetUser` (there are no foreign-key cascades in this database).
  - `void Reload()`; `event EventHandler? Changed`
  - **Cached:** the signed-in account's rows are read once into a dictionary by modality, with the account id they were read for; `Save`, `Delete` and `Reload` refresh it, and a read for a different account id reloads. `Presets` is read on every binding refresh and every 1–6 key press, so it must not query the database each time. A missing table while reading answers "no custom presets" (`DatabaseSchema.IsMissingTable`).
- `ViewerPaneViewModel.RefreshPresets()` raises `PropertyChanged(nameof(Presets))`. `DicomViewerViewModel` calls `WindowPresetManager.Reload()` and subscribes to `Changed` in both constructors (a viewer always opens after sign-in, so this also picks up a restore or a sync), calls `RefreshPresets` on every pane when it fires, and unsubscribes in `Dispose` — a static event would otherwise keep closed viewers alive.

- [ ] **Step 1: Failing tests.** Set-up for each: `using var db = TestDatabase.Create(); TestDatabase.SkipAdminPasswordChange(); WindowPresetManager.Reload();` (Admin signed in). `SignInAs(user)` below sets `GlobalConfig.currentUser` and calls `Reload()`; the physicist and client users are created as `ClientImagesTests.AddClient` creates its client.

```csharp
[Fact]
public void Saved_preset_comes_after_the_built_in_ones_and_only_for_its_modality()
{
    Assert.Null(WindowPresetManager.Save("ct", " Liver ", new WindowLevel(60, 150)));
    var all = WindowPresetManager.All("CT");
    Assert.Equal("Soft tissue", all[0].Name);
    Assert.Equal(new WindowPreset("Liver", new WindowLevel(60, 150), IsCustom: true), all[6]);
    Assert.Empty(WindowPresetManager.Custom("MR"));
}

[Fact]
public void A_saved_preset_is_read_back_from_the_database()
{
    WindowPresetManager.Save("MR", "T1 phantom", new WindowLevel(500, 1000));
    WindowPresetManager.Reload();
    Assert.Equal(new WindowLevel(500, 1000), WindowPresetManager.Custom("MR").Single().Value);
}

[Fact]
public void Each_account_has_its_own_presets()
{
    WindowPresetManager.Save("CT", "Liver", new WindowLevel(60, 150));          // Admin
    SignInAs(physicist);
    Assert.Empty(WindowPresetManager.Custom("CT"));
    Assert.Null(WindowPresetManager.Save("CT", "Liver", new WindowLevel(70, 200)));   // same name, other account
    WindowPresetManager.Delete("CT", "Liver");
    SignInAs(admin);
    Assert.Equal(new WindowLevel(60, 150), WindowPresetManager.Custom("CT").Single().Value);   // untouched
}

[Fact]
public void A_client_account_can_save_and_delete_its_own_presets()
{
    SignInAs(client);
    Assert.Null(WindowPresetManager.Save("CT", "My window", new WindowLevel(50, 350)));
    Assert.Single(WindowPresetManager.Custom("CT"));
    WindowPresetManager.Delete("CT", "My window");
    Assert.Empty(WindowPresetManager.Custom("CT"));
}

[Fact]
public void Nobody_signed_in_sees_only_built_in_presets_and_cannot_save()
{
    GlobalConfig.currentUser = null; WindowPresetManager.Reload();
    Assert.Equal(6, WindowPresetManager.All("CT").Count);
    Assert.Equal("Sign in to save a preset.", WindowPresetManager.Save("CT", "Liver", new WindowLevel(60, 150)));
}

[Theory]
[InlineData("")] [InlineData("  ")] [InlineData("lung")] [InlineData("12345678901234567890123456789012345678901")]
public void Refuses_an_empty_duplicate_or_overlong_name(string name)
    => Assert.NotNull(WindowPresetManager.Save("CT", name, new WindowLevel(0, 100)));

[Fact]
public void The_same_name_in_another_case_is_refused_for_the_same_account_and_modality()
{
    WindowPresetManager.Save("CT", "Liver", new WindowLevel(60, 150));
    Assert.Equal("A preset with this name already exists.", WindowPresetManager.Save("CT", "LIVER", new WindowLevel(1, 2)));
    Assert.Null(WindowPresetManager.Save("MR", "Liver", new WindowLevel(1, 2)));
}

[Fact]
public void Delete_removes_only_a_custom_preset()
{
    WindowPresetManager.Save("CT", "Liver", new WindowLevel(60, 150));
    WindowPresetManager.Delete("CT", "Liver");
    WindowPresetManager.Delete("CT", "Lung");
    Assert.Equal(6, WindowPresetManager.All("CT").Count);
}

[Fact]
public void Deleting_an_account_deletes_its_presets()
{
    SignInAs(physicist);
    WindowPresetManager.Save("CT", "Liver", new WindowLevel(60, 150));
    SignInAs(admin);
    new UserManager().DeleteUser(physicist.UserId, admin.UserId);
    using var c = Db.Open();
    Assert.Equal(0L, Db.Command(c, "SELECT COUNT(*) FROM WindowLevelPresets").ExecuteScalar());
}

[Fact]
public void Changed_is_raised_on_save_and_delete()
{
    var n = 0; EventHandler h = (_, _) => n++;
    WindowPresetManager.Changed += h;
    try { WindowPresetManager.Save("CT", "Liver", new WindowLevel(60, 150)); WindowPresetManager.Delete("CT", "Liver"); }
    finally { WindowPresetManager.Changed -= h; }
    Assert.Equal(2, n);
}

[Fact]
public void The_table_has_a_uid_like_every_record_table()
{
    using var c = Db.Open();
    Assert.True(Db.HasColumn(c, "WindowLevelPresets", "Uid"));
}
```

In `SyncSchemaTests.cs:67–70` the counts become 41 tables, 15 children, 26 records, 24 `UidTables` (comment: "plus WindowLevelPresets (DICOM Viewer custom presets)").

- [ ] **Step 2:** Run `--filter "FullyQualifiedName~WindowPresetManagerTests|FullyQualifiedName~SyncSchemaTests"` → FAIL (type missing; once the table exists but before the catalogue entry, `Every_table_and_column_in_a_new_database_is_classified` fails — the check that the catalogue step was not skipped).
- [ ] **Step 3: Implement** the manager with the same `Db` helpers and transaction shape as `ImageSeriesManager`, minus the edit guard and the audit. Add `Models.Imaging.WindowPresetManager.CreateTables();` to `EnsureCreated()` directly after `ImageSeriesManager.CreateTables()`. Add the catalogue entry. Add `WindowPresetManager.ForgetUser(transaction, userId.Value);` to `DeleteUser` (and remove the duplicated `ReleaseManager.DeletePin` line there if it is still duplicated — report it, don't silently change behaviour). `ViewerPaneViewModel.Presets` becomes `WindowPresetManager.All(modality)`; built-in presets stay first, so keys 1–6 and `ApplyPreset(number)` are unchanged (custom presets get no key).
- [ ] **Step 4:** Run the filter plus the whole `Sync` folder (`UidMigrationTests` covers upgrading an existing database), `AccessGateTests`, `AccountsAndSettingsTests`, `ClientImagesTests`, `ViewerPaneTests`, `PaneSyncTests`, `ViewerPolishTests`, `BlackoutTests` → PASS.
- [ ] **Step 5:** Commit `Viewer: per-account custom window/level presets (WindowLevelPresets)`.

## Task 10: Window group — preset dropdown and fine-tuning buttons

**Files:** Modify `ViewModels/ViewerPaneViewModel.cs` (after `AdjustWindow`, line 230), `ViewModels/DicomViewerViewModel.cs:281–285`, `Views/DicomViewerView.axaml` (Home › Window group from Task 7); Test additions to `ViewerPaneTests.cs`, `ViewerPolishTests.cs`.

**Interfaces:**
- Consumes: `WindowPresetManager` (Task 9); `SetWindow(value, notify: true)` so Sync W/L follows.
- Produces:
  - `ViewerPaneViewModel.NudgeWindow(int widthSteps, int levelSteps)`: one step = 1 % of the current width, never less than 1; width never below 1; no effect with no series.
  - `DicomViewerViewModel.NudgeWindowCommand(string)`: `"W-"`, `"W+"`, `"L-"`, `"L+"`.
  - `CurrentPreset : WindowPreset?` — **computed**: the preset whose value equals the active pane's window, else null. Raised from `OnPaneViewChanged` / active-pane switch / store `Changed`. No stored selection to keep in step with sync, key presses and right-drag.
  - `PresetButtonText : string` — the current preset's name; "Custom" when the pane has a window that matches none; "Presets" with no series.
  - `SavePresetCommand` (CanExecute: a series in the active pane — **not** `CanEdit`: a client in a read-only viewer window may save its own presets), `DeletePresetCommand(WindowPreset)`, `NewPresetName : string`, `PresetError : string?`.

Window group, left to right: **preset dropdown** (160 px) · **W** `−` box `+` · **L** `−` box `+` · divider · Invert · Reset view · Cine.

- [ ] **Step 1: Failing tests**

```csharp
[Fact]   // ViewerPaneTests
public async Task Nudge_steps_by_one_percent_of_the_width_and_at_least_one()
{
    using var t = new TempFolder(); var pane = await Loaded(t);
    pane.SetWindow(new WindowLevel(40, 400), notify: true);
    pane.NudgeWindow(1, 0);
    Assert.Equal(new WindowLevel(40, 404), pane.Window);
    pane.NudgeWindow(0, -1);
    Assert.Equal(40 - 4.04, pane.Window.Centre, 3);
    pane.SetWindow(new WindowLevel(0, 50), notify: true);
    pane.NudgeWindow(1, 0);                                   // 1 % would be 0.5
    Assert.Equal(51, pane.Window.Width);
    pane.SetWindow(new WindowLevel(0, 1), notify: true);
    pane.NudgeWindow(-1, 0);
    Assert.Equal(1, pane.Window.Width);
}

[Fact]   // ViewerPaneTests
public void Nudging_an_empty_pane_does_nothing()
{
    var pane = new ViewerPaneViewModel();
    var before = pane.Window;
    pane.NudgeWindow(1, 1);
    Assert.Equal(before, pane.Window);
}

[Fact]   // ViewerPolishTests (each test starts with `using var db = TestDatabase.Create(); TestDatabase.SkipAdminPasswordChange(); WindowPresetManager.Reload();`)
public async Task Saving_the_current_window_adds_a_custom_preset_and_it_becomes_current()
{
    using var t = new TempFolder(); using var vm = await Viewer(t);
    vm.ActivePane.SetWindow(new WindowLevel(60, 150), notify: true);
    Assert.Null(vm.CurrentPreset);
    Assert.Equal("Custom", vm.PresetButtonText);
    vm.NewPresetName = "Liver";
    vm.SavePresetCommand.Execute(null);
    Assert.Null(vm.PresetError);
    Assert.Equal("", vm.NewPresetName);
    Assert.Equal("Liver", vm.CurrentPreset?.Name);
}

[Fact]   // ViewerPolishTests
public async Task Changing_the_window_by_hand_leaves_no_current_preset()
{
    using var t = new TempFolder(); using var vm = await Viewer(t);
    vm.ApplyPresetCommand.Execute(vm.ActivePane.Presets[1]);
    Assert.Equal("Lung", vm.CurrentPreset?.Name);
    vm.NudgeWindowCommand.Execute("W+");
    Assert.Null(vm.CurrentPreset);
}

[Fact]   // ViewerPolishTests: with Sync W/L on, a nudge reaches the other pane
public async Task A_nudge_follows_window_sync()
{
    using var t = new TempFolder(); using var vm = await Viewer(t);
    vm.SetLayoutCommand.Execute("2"); vm.OpenInPane(vm.Series[1], vm.Panes[1]); vm.ActivePane = vm.Panes[0];
    vm.SyncWindow = true;
    vm.NudgeWindowCommand.Execute("L+");
    Assert.Equal(vm.Panes[0].Window, vm.Panes[1].Window);
}
```

- [ ] **Step 2:** Run → FAIL.
- [ ] **Step 3: Implement.**
  - Dropdown: an `Outline` button (`PresetButtonText` + `ChevronDown`) with a `Flyout` holding a `Border.DropdownSurface`, 280 px wide. Rows, each 32 px: built-in presets with their key ("1"–"6") in `Hint` style at the left, name, `ValueText` right-aligned in `Secondary` style; a divider; custom presets with name, `ValueText` and a `Trash` icon button; a divider; a name box (placeholder "Name for the current window", `MaxLength="40"`) with **Save** (Enter saves), `PresetError` under it in `WarningForegroundColor`. The current preset shows `Check`. Choosing a preset closes the flyout and focuses the active pane; saving or deleting keeps it open. With no built-in presets (MR, CR …) and no custom ones, a `Hint` line: "No presets for this modality yet. Set the window, then save it here."
  - W and L: the `NumericUpDown` boxes stay for typing, `Width="76"` with `ShowButtonSpinner="False"` (their own spinner would duplicate the new buttons); each has an `Outline IconButton` `−` before and `+` after (`Minus` / `Plus`; `Plus` is in use, `Minus` to confirm, else the text "−"). Tooltips: "Narrower window (1 %)", "Wider window (1 %)", "Lower level (1 % of the width)", "Higher level (1 % of the width)". Larger changes stay on right-drag over the image and on typing.
  - With no series in the active pane the dropdown, boxes and buttons are disabled.
  - Remove the preset button row (`DicomViewerView.axaml:103–116`).
- [ ] **Step 4:** Run → PASS. Manual: keys 1–6; click + on W with Sync W/L on; save "Liver", open a saved series in a viewer window and find it there; sign in as `client.pic`, open a series from the Client Report Viewer, save a preset and confirm it is there after signing in again but not for `test.physicist`; an MR series shows the empty hint.
- [ ] **Step 5:** Commit `Viewer: preset dropdown with custom presets and window fine-tuning`.

## Task 11: Documentation and final checks

- [ ] **Step 1: `glossary.md`** — add rows: ribbon, ribbon group, side panel, side panel window, series picker, custom window/level preset. Edit rows: "Window/level preset" (label "toolbar buttons" → "Presets dropdown"), "Imported series" (drag onto a pane), "Pane" (drop target). "Overloaded words" › window: add "side panel window"; › series: unchanged.
- [ ] **Step 2: `CODEBASE.md`** — §8.17: rows for `RibbonGroup` / `ViewerRibbonLayout`, `SeriesPicker`, `ViewerSidePanelView` / `ViewerSidePanelWindow`, `WindowPresetManager`, `SeriesDrag`; fix the `DicomViewerViewModel` row ("tools" → "ribbon") and the `WindowPresets` row (ACR low contrast W 100 / L 100, custom presets). §3.3: add the `WindowLevelPresets` table. §3.2: add `WindowPresetManager.CreateTables` to step 5. §14.3: `DoDragDropAsync` needs the press event args; `Button.Segment.Active` does not match `ToggleButton`; `AppSettings` has no table unless the suite schema ran.
- [ ] **Step 3: `architecture.md`** — §13: ribbon and side panel window placement. Decision record: "A side panel window shares the page's view model and never disposes it; the page closes it" and "Custom window/level presets are rows of `WindowLevelPresets`, one list per account; any signed-in account, client accounts included, writes its own rows (an exception to the client write refusal, because a preset is the account's display preference and no query can reach another account's rows); not audited; deleted with the account; group B in the sync catalogue with client push". Also §7 (access): list this exception beside the client's own-account changes. §5.3 and D36: the record-table count goes from 25 to 26.
- [ ] **Step 4:** `dotnet build Olympus_2.sln -nologo -v q --no-incremental` → 0 errors, 0 warnings.
- [ ] **Step 5:** Full `dotnet test` → all pass; report counts.
- [ ] **Step 6:** Run the app once (Rider's Run button): light and dark theme, 1366 px and full width, a hosted viewer window at its minimum size, a client account. Check the log for new `[ERROR]` lines. Delete the presets saved while testing (they are in the dev database) unless the user wants to keep them.
- [ ] **Step 7:** Commit `Docs: viewer ribbon, drag-and-drop, side panel window, custom presets`.

---

## Decisions (defaults in brackets)

- **D1 Series list:** keep the left series list (drag source) as well as the ribbon's series picker. [keep both]
- **D2 Expanded width:** [45 % of the space shared with the panes; panes never below 480 px; never narrower than docked; not animated]
- **D3 Slice rows:** [text only — number, count and position; no per-slice thumbnails, which would decode every slice]
- **D4 Ribbon:** [a `TabControl` across the full page width; fixed 72 px content row, scrolls sideways when narrow, can be hidden]
- **D5 What expands and pops out:** [the whole side panel, so the Header tab moves with Measurements and Profile and the selected tab is kept]
- **D6 Where custom presets live:** decided by the user: **the database, per account, client accounts included**. A new table `WindowLevelPresets` with the owning account on each row; in database backups; declared for sync; deleted with the account. Default still open: preset changes are **not** written to the audit trail [not audited].
- **D7 Fine-tuning step:** [1 % of the width per click, at least 1; larger changes by right-drag or typing]
- **D8 Presets per modality:** [a custom preset is offered only for the modality it was saved on]

## Review log

| # | Pass | What changed |
|---|---|---|
| 1 | Requirements | Goal lists all five requests. D5 contradicted Task 4: now the whole side panel moves. ACR fix became its own first task using the existing assertion. |
| 2 | Names and types | One name per thing: `SidePanelMode`, `ViewerSidePanelWindow`, `SeriesRow` / `SliceRow`, `OpenSliceCommand(SliceRow)`, `ViewerRibbonLayout`, `IsDisposed`. |
| 3 | Code and API facts | Avalonia 12.1.1 in-process data format carries the item: the Guid id, the encode/decode class and `LoadSeriesIntoPane` were removed. `DoDragDropAsync` needs the press args. Write guard is `ClientAccess.EnsureCanEdit()`. |
| 4 | Task order | Side panel buttons no longer go into a ribbon that doesn't exist yet; Window group comes after the ribbon and the store. |
| 5 | Hosted viewer window and client accounts | Series tab and *Save to unit…* hidden when hosted; side panel window owned by the hosting window; preset Save / delete hidden and refused for clients. |
| 6 | Appearance | Spacing tokens and one divider style; drop highlight; presets show W / L and key; "Custom" label; a popped-out panel gives its column back to the panes. |
| 7 | Performance | Fixed-height ribbon; no width animation; flat virtualised picker; cached presets; `DragOver` does no work. |
| 8 | Edge cases | Review Focus recounted: stale drag item, narrow window, hosted window closing with the panel out. Controls disabled on an empty pane. |
| 9 | Simplification | Removed hover thumbnails, dragging from the picker flyout, a stored "selected preset", the `SidePanelState` class. |
| 10 | Tests, docs, conventions | Client-account test for presets; CLAUDE.md commands; glossary "window" overload; final manual checks. |
| 11 | Storage fact check | **`AppSettings` has no table in the running app** (`App.axaml.cs:89` starts without the suite schema), so saving a preset would have failed. Presets moved to `viewer-window-presets.json`, the `display-settings.json` pattern. D6 rewritten with the backup / sync consequence stated. |
| 12 | Test helpers | The plan used helpers that don't exist (`LoadedCtPane`, `ViewerWithTwoSeries`, `NewViewerWithImportedSeries`). Tests now use the real ones (`Viewer`, `Show`, `Press`, `Loaded`) and live in the files that own them. The note about tests finding `Toolbar` by name was wrong (none do) and is gone. |
| 13 | Theme coverage | `Styles/` has no rules for `RepeatButton`, `ToggleButton` or `FlyoutPresenter`, and `Button.Segment.Active` can't match a `ToggleButton`. Tools stay the existing `ListBox` with an icon template; nudge buttons are plain `Outline IconButton`s (hold-to-repeat dropped); one `DropdownSurface` style added for the two dropdowns. |
| 14 | Reuse over new controls | The custom `RibbonView` control is gone: the ribbon is a `TabControl` sharing the side panel's tab-strip style (moved to `Styles/Controls.axaml`), so both tab rows look the same. Only `RibbonGroup` is new. Series rows in the picker and the list share one template. |
| 15 | Page layout | The ribbon spans the whole page above the series list, panes and side panel, as in Office, in place of sitting over the panes only: more room for groups, one shared top edge. |
| 16 | Keyboard and focus | `TabItem` and `NumericUpDown` added to the shortcut ignore list (arrow keys on a tab header also stepped slices — an existing fault the ribbon would have made more visible). After choosing a tool, preset or series, focus returns to the active pane. |
| 17 | Icons | Tool and button icons limited to kinds already used in the app; the four unused kinds are marked to confirm. `Maximize` is not reused for Expand because it already means Reset view. |
| 18 | Canvas details | Empty-pane hint now mentions dragging. Drop colours go in `OverlayPalette` (fixed, like the other overlay colours, because the image area is black in both themes). `IsDropTarget` is a styled property with `AffectsRender`. |
| 19 | Narrow windows | The hosted viewer window can be 720 px wide, where "45 % and panes ≥ 480" can't both hold. Width rule moved to a pure, tested `SidePanelLayout.ExpandedWidth` with a stated order of priorities. Side panel window got minimum sizes. |
| 20 | Scope and wording | Shift "coarse" nudge removed (it needed key-state tracking in the view for little gain; right-drag already does large changes). Exact sizes given for every new control (button 260 × 56, flyouts 380 / 280, rows 28 / 32, boxes 76) so the result is predictable. Empty-state text for modalities with no presets. More tests: persistence across reload, `Changed` event, sync on nudge, re-import drops slice rows, every ribbon command name exists. |
| 21 | Storage decision (user) | Presets move from the settings file to the database. Grounded in how tables are added here: a manager with `CreateTables()` called from `EnsureCreated()`, the sync catalogue entry that `SyncSchemaTests` enforces (counts 40→41, 25→26, 23→24), `Uid` added by `SyncStore.EnsureSchema`, guarded and audited writes, a case-insensitive unique index. Store renamed `WindowPresetManager` to match the other table owners. |
| 22 | Ownership decision (user) | Presets are per account and client accounts can define them. `UserID` column and a unique index per account, modality and name; every query filtered by the signed-in account; no client write refusal for this table (recorded as an architecture exception); the audit default changed to "not audited" because a personal preference is not a record; `UserManager.DeleteUser` removes the account's presets, since this database has no cascades; Save and delete are shown in the read-only viewer window too. Sync note: delivering rows only to their owner is a sync-server rule not built yet. |

## Execution

Every task edits `Views/DicomViewerView.axaml`, so the tasks run in order on one branch. Tasks 1, 2–3, 4–6 and 9 are each shippable on their own; 7, 8 and 10 depend on earlier ones as stated. Recommended: native execution in one session.
