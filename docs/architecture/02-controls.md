# Custom controls

Part of the [Olympus architecture](../../architecture.md) file and function reference (§14). Written from the source at commit `0d8c37f` (version 2.9.3) on 20 November 2026.

Reusable Avalonia controls: the floorplan canvas and renderer, DICOM image canvas, formula editor and math renderer, block canvas, board view, ribbon groups, pickers, banners and attached behaviours.

Every file has an overview and a table of its members with inputs, outputs and behaviour. Views (`.axaml`) list their regions and controls instead.

## Contents

- [Controls](#controls) (58 files)
- [Controls (Sim Med)](#controls-sim-med) (2 files)

## Controls

| File | Lines |
|---|---|
| [BlockCanvas.cs](#blockcanvascs) | 359 |
| [BlockCanvas.Input.cs](#blockcanvasinputcs) | 319 |
| [BlockCanvas.Sheets.cs](#blockcanvassheetscs) | 218 |
| [BlockDrag.cs](#blockdragcs) | 28 |
| [BoardCardDrag.cs](#boardcarddragcs) | 25 |
| [BoardDragGhost.cs](#boarddragghostcs) | 113 |
| [BoardView.axaml](#boardviewaxaml) | 105 |
| [BoardView.axaml.cs](#boardviewaxamlcs) | 228 |
| [ColorPickerButton.cs](#colorpickerbuttoncs) | 270 |
| [ColourBar.cs](#colourbarcs) | 96 |
| [DateField.cs](#datefieldcs) | 225 |
| [DeferredContentControl.cs](#deferredcontentcontrolcs) | 49 |
| [DialogFooter.cs](#dialogfootercs) | 107 |
| [DialogHeader.cs](#dialogheadercs) | 104 |
| [DialogKeys.cs](#dialogkeyscs) | 191 |
| [DicomImageCanvas.cs](#dicomimagecanvascs) | 553 |
| [DicomImageCanvas.Menu.cs](#dicomimagecanvasmenucs) | 72 |
| [DicomImageCanvas.Tools.cs](#dicomimagecanvastoolscs) | 163 |
| [DispatcherDraftTimer.cs](#dispatcherdrafttimercs) | 31 |
| [DragStart.cs](#dragstartcs) | 31 |
| [DragThreshold.cs](#dragthresholdcs) | 21 |
| [FloorplanCanvas.cs](#floorplancanvascs) | 568 |
| [FloorplanCanvas.Input.cs](#floorplancanvasinputcs) | 609 |
| [FloorplanItemRenderer.cs](#floorplanitemrenderercs) | 460 |
| [FloorplanMarkers.cs](#floorplanmarkerscs) | 132 |
| [FloorplanPalette.cs](#floorplanpalettecs) | 127 |
| [FloorplanRenderer.cs](#floorplanrenderercs) | 666 |
| [FormulaEditor.axaml](#formulaeditoraxaml) | 148 |
| [FormulaEditor.cs](#formulaeditorcs) | 620 |
| [GantrySchematic.cs](#gantryschematiccs) | 287 |
| [GroupHeaderCell.cs](#groupheadercellcs) | 49 |
| [ListShortcuts.cs](#listshortcutscs) | 175 |
| [LoadErrorBanner.axaml](#loaderrorbanneraxaml) | 26 |
| [LoadErrorBanner.axaml.cs](#loaderrorbanneraxamlcs) | 12 |
| [MathBlock.cs](#mathblockcs) | 168 |
| [MathRenderer.cs](#mathrenderercs) | 661 |
| [MiddleDragPan.cs](#middledragpancs) | 70 |
| [NodeSlider.cs](#nodeslidercs) | 59 |
| [NotebookCell.cs](#notebookcellcs) | 100 |
| [OverlayPalette.cs](#overlaypalettecs) | 75 |
| [QcDayHeader.cs](#qcdayheadercs) | 87 |
| [QcDayStrip.cs](#qcdaystripcs) | 205 |
| [QcMarks.cs](#qcmarkscs) | 190 |
| [QcTrendChart.cs](#qctrendchartcs) | 148 |
| [ReadoutStepper.axaml](#readoutstepperaxaml) | 53 |
| [ReadoutStepper.axaml.cs](#readoutstepperaxamlcs) | 237 |
| [RibbonGroup.cs](#ribbongroupcs) | 13 |
| [SentenceEditor.cs](#sentenceeditorcs) | 226 |
| [SentenceToken.cs](#sentencetokencs) | 105 |
| [SeriesDrag.cs](#seriesdragcs) | 24 |
| [SeriesPicker.axaml](#seriespickeraxaml) | 79 |
| [SeriesPicker.axaml.cs](#seriespickeraxamlcs) | 77 |
| [StageGraph.cs](#stagegraphcs) | 69 |
| [StageStepper.cs](#stagesteppercs) | 111 |
| [StatusBadge.cs](#statusbadgecs) | 60 |
| [StatusBadgeCell.cs](#statusbadgecellcs) | 64 |
| [ViewerImportButtons.axaml](#viewerimportbuttonsaxaml) | 36 |
| [ViewerImportButtons.axaml.cs](#viewerimportbuttonsaxamlcs) | 13 |
| [WorkspaceGlyph.cs](#workspaceglyphcs) | 89 |

### BlockCanvas.cs

`Controls/BlockCanvas.cs` · 359 lines

The main part of `BlockCanvas : Decorator`, the report designer canvas. Declares styled properties `Host` (ILayoutHost), `Facts` (SampleFacts), `PageMap`, `MarkersStale`, `Zoom` (two-way, clamped by `SheetZoom`), the layout tree of scroller/scaler/regions/overlay, and the card builders. It subscribes to the host's `PropertyChanged` only while attached to the visual tree (unsubscribed on detach). Cards are Borders tagged with the block id; columns blocks draw their columns side by side with nested cards.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BlockCanvas` (class) | - | - | Report designer canvas control. |
| `DropList` (record) | `Region`, `ParentColumnsId`, `Column`, `Container`, `Cards`, `Depth`, `Offset`, `EndsWithBreak` | - | One droppable list (a region list or one column) with its drawn cards. |
| `BlockCanvas()` ctor | - | - | Builds the scroller/scaler/regions/drop-line overlay, enables drop, wires drag handlers and a tunnelled wheel handler, then calls `Rebuild`. |
| Properties | - | - | `Host`, `Facts`, `PageMap`, `MarkersStale`, `Zoom` wrappers over styled properties; `CardIds` (reading-order ids); `CanEdit` (host editable). |
| `BlockCanvas.EditRefused` | event Action<string> | - | Raised with the problem text when an edit is refused. |
| `BlockCanvas.OnPropertyChanged` | `change` | void | Host change: re-hook (only if attached) and rebuild; Zoom: `ApplyZoom`; Facts/PageMap/MarkersStale: rebuild. |
| `BlockCanvas.OnAttachedToVisualTree` / `OnDetachedFromVisualTree` | event args | void | Attach: mark attached, hook host, rebuild. Detach: unhook host, clear pending press. |
| `BlockCanvas.Hook` | `host` | void | Moves the `PropertyChanged` subscription from the previous host to the new one. |
| `BlockCanvas.OnHostPropertyChanged` | `sender`, `e` | void | SelectedBlockId: `UpdateSelection`; null/empty name, Layout or CanEdit: `Rebuild`. |
| `BlockCanvas.BuildCard` | `block`; `region`; `depth` | Border | Registers the id in `_cardIds`, builds the card (catalogue icon, ellipsised `BlockSummaries.Summarize` text, Internal/tag/When badges, nested columns for a columns block) and records it in `_cards`. |
| `BlockCanvas.BuildColumns` | `block`; `columns`; `region`; `depth` | Grid | One star-width column per entry (widths from `Props["widths"]`, default 1 when missing/invalid/non-positive), each a bordered list registered as a `DropList` with its cards. |
| `BlockCanvas.Caption` / `Hint` | `text` | TextBlock | Themed muted caption / centred hint text. |
| `BlockCanvas.UpdateSelection` | - | void | Sets border thickness, border and background brushes on every card depending on whether its id is selected. |
| `BlockCanvas.Themed<T>` | `control`; `property`; `key`; `convert` | T | Binds a property to a theme resource observable. |
| `BlockCanvas.Ink` | `text`; `brushKey`; `sizeKey` | TextBlock | Themes foreground and font size. |
| `BlockCanvas.OrTransparent` / `ToThickness` | `value` | object? | Converters: brush or transparent; double/Thickness to Thickness. |
| `BlockCanvas.ReadNumber` | `node` (JsonNode?) | `double?` | Finite invariant-culture number from a JSON number node, null otherwise (exceptions swallowed). |
| `BlockCanvas.IconKind` | `name` (string?) | LucideIconKind | Converts a kebab-case catalogue icon name to the enum; Square for blank/unknown. |

### BlockCanvas.Input.cs

`Controls/BlockCanvas.Input.cs` · 319 lines

Partial class `BlockCanvas` (the report designer's block canvas): the gesture half. It owns the drop logic (hit-testing the drawn lists to find a `BlockTarget`), the drop indicator line, drag-over/drop handlers, pointer handling (select on press, start a drag past the threshold) and the keyboard (Delete, Alt+Up/Down, Ctrl+D, Up/Down). All edits are computed by `LayoutEditor`/`BlockPresets` and applied through `ILayoutHost.Apply`; refused edits raise `EditRefused`. UI-thread only; no persistence of its own.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `_press`, `_pressAt`, `_pressBlockId` | - | - | Left press kept until the pointer passes the drag threshold or is released. |
| `BlockCanvas.DropTargetAt` | `position` (Point) - canvas coordinates | `BlockTarget?` - region/parent columns/column/position, or null over no list | Public testable wrapper over `FindDrop`. |
| `BlockCanvas.Drop` | `item` (BlockDragItem) - dragged block id or palette entry; `position` (Point) - canvas coordinates | bool - true when the layout changed | Requires an editable host and a target. For a block id: when source and target are the same list it returns false if dropped where it is, otherwise shifts the position down by one when moving downwards (`LayoutEditor.Move` counts without the dragged block), then `LayoutEditor.Move`. For a palette entry: `BlockPresets.Insert`. Applies via `ApplyEdit` and selects the resulting block. |
| `BlockCanvas.SameList` | `at` (BlockLocation), `target` (BlockTarget) | bool | Same region and same parent columns block (and same column when nested). |
| `DropFound` (record) | `Target`, `List` | - | A computed target plus the drawn list that produced it. |
| `BlockCanvas.FindDrop` | `position` (Point) | `DropFound?` | Picks the deepest drop list whose container bounds contain the point; counts cards whose vertical middle is above the point to get the place; for a sheet ending in a Page Break clamps so a drop below the break lands before it; adds the list's `Offset`. |
| `BlockCanvas.BoundsIn` | `control` (Control); `rect` (out Rect) | bool - false when invisible or not under the canvas | Control bounds mapped to canvas coordinates through the visual transform (sheets are scaled). |
| `BlockCanvas.ApplyEdit` | `host` (ILayoutHost); `edit` (LayoutEdit); `select` (string?) - block to select | bool | If the edit is not Ok raises `EditRefused` with the problem and returns false; else `host.Apply(edit)` and selects `select` when non-null. |
| `BlockCanvas.ShowDropLine` | `found` (DropFound) | void | Positions the accent line in the overlay: at list centre when empty, above the card at the target index, below the last card otherwise; width is the list's width. |
| `BlockCanvas.HideDropLine` | - | void | Hides the line (null-safe, because it can be called from the constructor path). |
| `BlockCanvas.OnDragOver` | `sender`, `e` (DragEventArgs) | void | Hides the line and sets effect None unless the data is a block drag, the host can edit and the point is over a list; otherwise Move for a block id / Copy for a palette entry, marks handled and shows the line. |
| `BlockCanvas.OnDragLeave` | `sender`, `e` | void | Hides the line. |
| `BlockCanvas.OnDropEvent` | `sender`, `e` | void | Hides the line; for a block drag marks handled and calls `Drop` at the pointer position. |
| `BlockCanvas.CardOf` | `source` (object?) - event source | `Border?` | Innermost ancestor-or-self border carrying the card style class. |
| `BlockCanvas.OnPointerPressed` | `e` (PointerPressedEventArgs) | void | Clears any prior press; ignores non-left presses, scrollbars and buttons (Add Page); focuses the canvas; selects the card under the pointer (or clears the selection over empty canvas); when the host can edit remembers the press for a drag. |
| `BlockCanvas.OnPointerMoved` | `e` (PointerEventArgs) - async void | void | When a press is pending and the drag threshold is exceeded, clears it and awaits `DragDrop.DoDragDropAsync` with a Move-only block drag; hides the drop line in `finally`. |
| `BlockCanvas.OnPointerReleased` / `OnPointerCaptureLost` | event args | void | Clear the pending press. |
| `BlockCanvas.ClearPress` | - | void | Resets the stored press and block id. |
| `BlockCanvas.OnKeyDown` | `e` (KeyEventArgs) | void | Unless handled, passes the key to `HandleKey` and records whether it was used. |
| `BlockCanvas.HandleKey` | `host`; `key` (Key); `modifiers` (KeyModifiers) | bool - key used | Plain Up/Down move the selection (always, even read-only). With an editable host and a selection: Delete removes the block and selects the next sibling (else previous); Alt+Up/Down moves one place via `BlockTargets.Step` + `LayoutEditor.Move`; Ctrl/Cmd+D duplicates via `LayoutEditor.Duplicate` and selects the copy. |
| `BlockCanvas.SelectNeighbour` | `host`; `step` (int) +1/-1 | bool | Selects the next/previous id in `_cardIds` reading order (first/last when nothing is selected), clamped at the ends; false when no cards. |
| `BlockCanvas.SiblingId` | `layout`; `at` (BlockLocation); `index` (int) | `string?` | Id of the block at `index` in the same list as `at` (top-level region list or a column of a parent columns block found by id); null when out of range or parent missing. |
| `BlockCanvas.Subtree` | `block` | `IEnumerable<ReportBlock>` | The block and all blocks nested in its columns, depth-first reading order. |

### BlockCanvas.Sheets.cs

`Controls/BlockCanvas.Sheets.cs` · 218 lines

Partial class `BlockCanvas`: sheet drawing and zoom. The body is split into one paper "sheet" per page (after each Page Break block) by `BodySheets.Split`; header and footer repeat on every sheet (editable copy on the first/last sheet, dimmed read-only ghost elsewhere); dashed markers show where the real PDF breaks pages (from `PageMap` via `PageOverflow.Compute`); an Add Page button follows the last sheet when editable. Zoom scales the whole sheet stack through a `LayoutTransformControl`. All brushes/sizes are bound to theme resources.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `_scale`, `SheetScale` | - | double | Current applied scale factor (internal getter for tests). |
| `BlockCanvas.AddPage` | - | bool | When the host can edit, applies `LayoutEditor.AddPage` and selects the new Page Break; false otherwise or when refused. |
| `BlockCanvas.ApplyZoom` | - | void | Converts `Zoom` percent to a factor; when it differs by more than 0.0005 sets a `ScaleTransform` on the scaler. |
| `BlockCanvas.OnWheel` | `sender`, `e` (PointerWheelEventArgs) | void | Tunnel handler: marks handled when `ZoomByWheel` zoomed. |
| `BlockCanvas.ZoomByWheel` | `wheelDelta` (double); `modifiers` (KeyModifiers) | bool | With Ctrl or Cmd held and a non-zero delta, sets `Zoom` one `SheetZoom` step in (delta > 0) or out; false otherwise so the wheel scrolls. |
| `BlockCanvas.Rebuild` | - | void | Hides the drop line, clears card maps/drop lists/sheets, then (if a layout exists) builds one sheet per body sheet plus the Add Page button when editable, and refreshes selection. |
| `BlockCanvas.BuildSheet` | `layout`; `sheet` (BodySheet); `last` (bool); `ends` (ILookup of PDF page ends by block id) | Control | One labelled paper: grid of header / body / footer rows; real regions on first (header) and last (footer) sheet, ghosts otherwise; paper min height follows the page ratio; label "Page N" greyed when markers are stale. |
| `BlockCanvas.PaperRatio` | `page` (PageSettings) | double - height/width | A4 297/210 else Letter 11/8.5; inverted for landscape. |
| `Border_Bottom`, `Border_Top` | - | const int | Edge selector for `Ghost`. |
| `BlockCanvas.Ghost` | `blocks`; `label`; `edge` (int) | Control | Dimmed, non-hit-testable list of one-line summaries labelled "(repeats on every page)". |
| `BlockCanvas.BuildRegion` | `blocks`; `region` (string); `label`; `offset` (int); `endsWithBreak` (bool); `ends` | Control | Builds a region section, registers a `DropList` for it, adds a "Drop blocks here" hint when empty, one card per block, and a PDF page-end line after blocks listed in `ends`. |
| `BlockCanvas.PdfPageEndLine` | `page` (int) | Control | Dashed accent line plus "Page N ends here in the PDF" text, non-hit-testable, faded when stale. |
| `BlockCanvas.BuildAddPage` | - | Control | Outline button (plus icon, "Add Page") whose click calls `AddPage`. |

### BlockDrag.cs

`Controls/BlockDrag.cs` · 28 lines

Defines the in-process drag payload shared by the block palette and the block canvas.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BlockDragItem` (record) | `PaletteEntry` (string? block type or "preset:" key), `BlockId` (string? existing block to move) | - | What is being dragged. |
| `BlockDrag.Format` | - | `DataFormat<BlockDragItem>` | In-process format "olympus.report-block". |
| `BlockDrag.Create` | `item` | `DataTransfer` | Wraps the item for `DragDrop.DoDragDropAsync`. |
| `BlockDrag.TryGet` | `data` (IDataTransfer) | `BlockDragItem?` | The item, or null for foreign data. |

### BoardCardDrag.cs

`Controls/BoardCardDrag.cs` · 25 lines

In-process drag format for Kanban board cards; carries the `BoardCardViewModel` itself.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BoardCardDrag.Format` | - | `DataFormat<BoardCardViewModel>` | In-process format "olympus.board-card". |
| `BoardCardDrag.Create` | `card` | `DataTransfer` | Wraps a card for a drag. |
| `BoardCardDrag.TryGet` | `data` | `BoardCardViewModel?` | The card or null. |

### BoardDragGhost.cs

`Controls/BoardDragGhost.cs` · 113 lines

`BoardDragGhost : IDisposable` draws a picture of a Kanban card that follows the pointer during a drag-and-drop (Avalonia draws nothing itself). `Show` renders the card to a `RenderTargetBitmap` and puts an `Image` on the window's overlay layer (or the outermost plain Panel/Grid when no overlay exists), dims the source card, and makes the `TopLevel` accept drags everywhere (restoring the old AllowDrop on dispose) so the ghost keeps following over non-targets, which still refuse the drop. Used by `BoardView`; the caller must dispose it when the drag ends.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BoardDragGhost` (class) | - | - | Drag picture owner; implements `IDisposable`. |
| `BoardDragGhost` private ctor | `topLevel`; `layer` (Panel); `source` (Visual); `grab` (Point); `picture` (RenderTargetBitmap) | - | Creates the Image (card size, 0.9 opacity, hit-test invisible, translate transform, top Z, spanning all grid cells), adds it to the layer, dims the source to 0.35 remembering its opacity, enables AllowDrop on the top level and hooks a bubble DragOver handler (handled events too). |
| `BoardDragGhost.Image` | - | Image | The ghost picture control. |
| `BoardDragGhost.Position` | - | Point | Top-left of the picture in window coordinates (layer point translated to the top level; default when untranslatable). |
| `BoardDragGhost.LayerFor` | `card` (Visual) | `Panel?` | Overlay layer of the card, else the outermost ancestor whose type is exactly Panel or Grid. |
| `BoardDragGhost.Show` | `card` (Visual); `grab` (Point) - grab point inside the card; `pointer` (Point) - window coordinates | `BoardDragGhost?` | Null when the card has no top level/layer or is smaller than 1x1. Renders the card at the window's render scaling, creates the ghost and moves it to the pointer. |
| `BoardDragGhost.MoveTo` | `pointer` (Point) - window coordinates | void | Sets the translate transform so the grab point sits under the pointer. |
| `BoardDragGhost.OnDragOver` | `sender`, `e` (DragEventArgs) | void | Follows the pointer; when no drop target handled the event sets effect None (refuses the drop). |
| `BoardDragGhost.Dispose` | - | void | Unhooks the handler, restores AllowDrop, removes the image, restores the source opacity and disposes the bitmap. |

### BoardView.axaml

`Controls/BoardView.axaml` · 105 lines

The Kanban board view bound to `BoardViewModel`. A horizontally scrolling `ScrollViewer` holds an `ItemsControl` (horizontal StackPanel) of columns. Each column is a "BoardColumn" Border (width from `BoardView.ColumnWidth`, drop-target highlight class, AllowDrop) with a header (column name, task count or a warning badge when the limit is reached, kind badge), a single-selection `ListBox` of cards and an optional add button. Each card shows title, detail, a chip, a flag badge (Fail/Warning/Pass/Neutral variants by flag kind), an assignee avatar with initials, a footnote and an optional action button.

| Region / control | Bound to | Purpose |
|---|---|---|
| `ColumnList` ItemsControl | `Columns` | One templated column per `BoardColumnViewModel`, laid out horizontally. |
| Column Border `BoardColumn` | `IsDropTarget`, `AccessibleName`, `$parent[BoardView].ColumnWidth` | Column frame, drop highlight, screen-reader name, shared width. |
| Header title / count | `Name`, `CountText`, `LimitReached` | Column name; plain count, or warning badge with tooltip when the limit is reached. |
| Kind badge | `HasKind`, `Kind` | Column kind label. |
| Card ListBox `BoardCards` | `Cards` | Cards of the column (single selection, no horizontal scroll). |
| Card template | `Title`, `Detail`/`HasDetail`, `Chip`/`HasChip`, `Flag` with `FlagIsFail`/`FlagIsWarning`/`FlagIsPass`/`FlagIsNeutral`, `HasPerson`/`Initials`/`PersonName`, `Footnote`/`HasFootnote`, `AccessibleName` | Card body: text, status chips, avatar, footnote. |
| Card action button | `HasAction`, `ActionCommand`, `ActionText` | Per-card outline button; the card is the command parameter. |
| Add button | `HasAdd`, `AddCommand`, `AddText` | Ghost button at the bottom of a column to add a card; the column is the command parameter. |

### BoardView.axaml.cs

`Controls/BoardView.axaml.cs` · 213 lines

Code-behind of `BoardView`: pointer and keyboard work only. Starts a card drag past the threshold (with a `BoardDragGhost`), marks the column under the pointer as the drop target, computes the insertion index of a drop, opens a card on tap/Enter/Space and moves it between columns with Ctrl+Left/Right. All decisions (`CanDrop`, `Drop`, `MoveSideways`, `ClearDropTargets`) are the view model's. Subscribes to the board's `Columns.CollectionChanged` while it is the data context.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BoardView()` ctor | - | - | Initialises the view and registers tunnel handlers for press/move/release, direct capture-lost, tapped, key down and drag over/leave/drop. |
| `ColumnWidthProperty` / `ColumnWidth` | double (default 420), private setter | double | Shared width of every column. |
| `BoardView.Board` | - | `BoardViewModel?` | DataContext as board. |
| `BoardView.OnDataContextChanged` | `e` | void | Moves the `Columns.CollectionChanged` subscription to the new board (only while the view is on screen) and recomputes the width. |
| `BoardView.OnAttachedToVisualTree` / `OnDetachedFromVisualTree` | `e` | void | Subscribe to the board's columns when the view is shown (and recompute the width); unsubscribe when it is removed, so a board that outlives its view does not keep it alive. |
| `BoardView.Watch` | `board` (BoardViewModel?) | void | Replaces the watched board's `Columns.CollectionChanged` subscription. |
| `BoardView.OnSizeChanged` | `e` | void | Recomputes the column width. |
| `BoardView.OnColumnsChanged` | `sender`, `e` | void | Recomputes the column width. |
| `BoardView.Token` | `key` (string) - resource key; `fallback` (double) | double | Numeric theme resource for the current theme variant or the fallback. |
| `BoardView.UpdateColumnWidth` | - | void | Does nothing without columns or width; else shares the width (minus gaps of `SpaceMd`) equally, floored, clamped between `BoardColumnMinWidth` (290) and `BoardColumnWidth` (480). |
| `BoardView.CardOf` | `source` (object?) | `BoardCardViewModel?` | Data context of the enclosing ListBoxItem. |
| `BoardView.ColumnBorderOf` | `source` | `Border?` | Enclosing border with the `BoardColumn` class. |
| `BoardView.ColumnOf` | `source` | `BoardColumnViewModel?` | Data context of that border. |
| `BoardView.IsInButton` | `source` | bool | True when the source is inside a Button (card action, add). |
| `BoardView.OnTapped` | `sender`, `e` (TappedEventArgs) | void | Outside buttons, executes the card's `OpenCommand` when it can execute. |
| `BoardView.OnKeyDown` | `sender`, `e` (KeyEventArgs) | void | On a card (not in a button): Enter/Space without modifiers opens it; Ctrl+Left/Right calls `board.MoveSideways(card, -1/+1)`; both mark handled. |
| `BoardView.OnCardPointerPressed` | `sender`, `e` | void | For a writable board and a left press on a movable card outside buttons, remembers the press, position, card, list item and the grab point inside the item. |
| `BoardView.OnCardPointerMoved` | `sender`, `e` - async void | void | After the drag threshold shows the ghost (when item and top level exist), clears the press, awaits `DragDrop.DoDragDropAsync` with a Move drag of the card, and in `finally` disposes the ghost and clears the drop targets. |
| `BoardView.OnPointerEnded` / `ClearPress` | event args | void | Reset the pending press state. |
| `BoardView.OnDragOver` | `sender`, `e` | void | For a card drag, flags only the hovered column as drop target when `CanDrop`, sets Move/None accordingly and marks handled. |
| `BoardView.OnDragLeave` | `sender`, `e` | void | `Board.ClearDropTargets()`. |
| `BoardView.OnDrop` | `sender`, `e` | void | Clears targets, calls `DropAt` at the pointer, marks handled. |
| `BoardView.DropAt` | `card`; `point` (Point) - board coordinates | bool | Hit-tests the point for a column and asks `board.Drop(card, column, InsertionIndex(...))`; false over no column or when refused. |
| `BoardView.InsertionIndex` | `columnBorder`; `column`; `dragged`; `point` | int | Index among the column's other cards of the first realised card whose middle is below the point; -1 (end) when none. |

### ColorPickerButton.cs

`Controls/ColorPickerButton.cs` · 258 lines

`ColorPickerButton : UserControl`, a code-built swatch button that opens a flyout with 18 basic colours (static `BasicColors`), a "Default" reset button and a text box accepting hex, rgb() or hsl() (parsed by `Services.ColorParser`) with live preview and hex/rgb/hsl readouts. `Color` (string, two-way) holds the normalised hex or null for the default; `DefaultLabel` is the label shown for null. Used wherever a template or UI colour is chosen.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ColorPickerButton` (class) | - | - | Colour selector control. |
| `BasicColors` | - | `(string Name, string Hex)[]` | The 18 swatch colours. |
| `ColorPickerButton()` ctor | - | - | Builds the swatch button, the popup (UniformGrid of 26px border swatches that choose on left-release with hover outline, Default button, entry with Enter-to-apply and live preview, Apply button, error text, readouts), creates the flyout (refreshes the entry and preview on open) and sets the initial swatch. |
| `Color`, `DefaultLabel` | string?, string | - | Styled properties (Color two-way; label default "Default"). |
| `ColorPickerButton.OnPropertyChanged` | `change` | void | Refreshes the swatch when Color or DefaultLabel changes. |
| `ColorPickerButton.Readout` | - | TextBlock | Small monospace readout text block. |
| `ColorPickerButton.Choose` | `hex` (string) | void | Sets `Color` and hides the flyout. |
| `ColorPickerButton.Apply` | - | void | Blank entry clears the colour and closes; parsable entry chooses its normalised hex; otherwise shows the red error text and keeps the flyout open. |
| `ColorPickerButton.Preview` | - | void | Hides the error, parses the entry (or current Color when blank) and updates the preview swatch and HEX/RGB/HSL readouts, dashes when unparsable. |
| `ColorPickerButton.UpdateSwatch` | - | void | Parsable Color: solid swatch and hex label; otherwise a diagonal "no colour" gradient and `DefaultLabel`. |

### ColourBar.cs

`Controls/ColourBar.cs` · 96 lines

`ColourBar : TemplatedControl`, the colour legend of an A - B difference map: a gradient strip (template part `PART_Bar`, style `controls|ColourBar` in Styles/DesktopControls.axaml) from the theme resources `DivergingLowColor` through `DivergingMidColor` to `DivergingHighColor`, with three caption labels. It redraws on theme-variant change and on `ThemeService.Changed` (subscribed only while attached).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ColourBar` (class) | - | - | Templated legend control. |
| `LowKey`, `MidKey`, `HighKey` | - | const string | Resource keys of the three colours. |
| `ColourBar()` ctor | - | - | Subscribes to its own `ActualThemeVariantChanged` to redraw the gradient. |
| `LowLabel`, `MidLabel`, `HighLabel` | string? | - | Styled label properties. |
| `Gradient` | - | `LinearGradientBrush?` | The strip's current brush (tests read it). |
| `ColourBar.OnApplyTemplate` | `e` | void | Finds `PART_Bar` and draws the gradient. |
| `ColourBar.OnAttachedToVisualTree` / `OnDetachedFromVisualTree` | event args | void | Attach: subscribe to `ThemeService.Changed` and redraw. Detach: unsubscribe. |
| `ColourBar.OnPropertyChanged` | `change` | void | When a label changes sets the automation name "Colour scale: {low} blue, {mid} white, {high} orange". |
| `ColourBar.UpdateGradient` | - | void | Builds a new horizontal three-stop gradient (0, 0.5, 1) from the theme colours and assigns it to the bar background. |
| `ColourBar.Colour` | `key` (string) | Color | Colour resource for the current theme variant, transparent when missing or not a Color. |

### DateField.cs

`Controls/DateField.cs` · 225 lines

`DateField : TemplatedControl` (partial), the app's single date input: a label, a ShadUI-themed `CalendarDatePicker` (template part `PART_Picker`) that also accepts typed dates in `yyyy-MM-dd`, and an error line. A complete typed date is applied immediately; other text is resolved by the picker on Enter/blur or by `CommitPending` (called by Ctrl+S in `DialogKeys`). It exposes `ShownError` (the VM's `Error`, else the "not a date" message) and adds the `Error` class to the picker. UI-thread only; the date is `DateTime?` at 00:00.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DateField` (class) | - | - | Templated date input. |
| `DateFormat`, `NotADateMessage` | - | const string | Typed format and message text. |
| Styled properties | - | - | `Label`, `SelectedDate` (two-way), `Error`, `PlaceholderText` (default "yyyy-mm-dd"), `IsReadOnly`; direct property `ShownError` (private setter). |
| `DateField.ParseTyped` | `text` (string?) | `DateTime?` | Trims and requires exactly `dddd-dd-dd` (generated regex), then `TryParseExact` with invariant culture; returns the date or null. |
| `DateField.CompleteDate` | - | Regex (generated) | `^\d{4}-\d{2}-\d{2}$`. |
| `DateField.OnApplyTemplate` | `e` | void | Detaches handlers from a previous picker, finds `PART_Picker`, subscribes to `DateValidationError`, `TemplateApplied` and `GotFocus`, refreshes the error line. |
| `DateField.OnPropertyChanged` | `change` | void | Error: refresh shown error. SelectedDate: clear the typed error and refresh. |
| `DateField.OnPickerTemplateApplied` | `sender`, `e` | void | Finds the picker's `PART_TextBox` and watches it. |
| `DateField.SetTextBox` | `textBox` | void | Swaps the `PropertyChanged` subscription to the new text box. |
| `DateField.OnTextBoxPropertyChanged` | `sender`, `e` | void | When the text changes to a complete valid date different from the picker's date (and not read-only) sets the picker's SelectedDate at once. |
| `DateField.CommitPending()` | - | bool | Applies text still in the box as leaving the box would: blank clears the date; text parsed by `ParseTyped` else `DateTime.TryParse` with the current culture sets the date; unparsable text sets the typed error and returns false. Read-only or no template: true. |
| `DateField.CommitPending(Control)` | `owner` | bool | Runs the above on every `DateField` in the owner's visual tree; false if any fails (no short-circuit). |
| `DateField.OnDateValidationError` | `sender`, `e` | void | Picker rejected the text: sets the typed error. |
| `DateField.OnPickerGotFocus` | `sender`, `e` | void | Clears the typed error. |
| `DateField.UpdateShownError` | - | void | Sets `ShownError` (Error else typed error) and adds/removes the `Error` class on the picker. |

### DeferredContentControl.cs

`Controls/DeferredContentControl.cs` · 49 lines

`DeferredContentControl : ContentControl` that shows its `Item` one dispatcher turn (Background priority) after first being attached, so large content (hundreds of input cells) builds after the window has drawn. Until then it shows a "Loading…" hint text; afterwards `Content` follows `Item` directly.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DeferredContentControl` (class) | - | - | Deferred content host. |
| `Item` / `ItemProperty` | object? | - | Content to show once ready. |
| `_ready`, `_queued` | - | bool | Deferral passed / post pending. |
| `DeferredContentControl.OnAttachedToVisualTree` | `e` | void | First attach only: sets the placeholder and posts a Background action that marks ready and sets `Content = Item`. |
| `DeferredContentControl.OnPropertyChanged` | `change` | void | After ready, an `Item` change sets `Content` immediately. |

### DialogFooter.cs

`Controls/DialogFooter.cs` · 107 lines

`DialogFooter : TemplatedControl`, the standard dialog footer (look in `controls|DialogFooter`, Styles/DesktopControls.axaml): status/validation message at the left, optional "Ctrl+S"/"Esc" hints, the Cancel/Close button (`PART_CancelButton`) and the Primary button (`PART_PrimaryButton`). Its XML doc is the dialog anatomy checklist (DialogWidth tokens, DialogHeader, DialogKeys, error properties). Only styled properties, no logic.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DialogFooter` (class) | - | - | Footer control. |
| State properties | - | - | `Message` (status text), `CancelText` ("Cancel" default), `CancelCommand`, `PrimaryText`, `PrimaryIcon` (Save default), `PrimaryCommand` (none hides the Primary button), `IsPrimaryEnabled` (true), `ShowKeyHints` (true). |

### DialogHeader.cs

`Controls/DialogHeader.cs` · 104 lines

`DialogHeader : TemplatedControl`: title, one-line lead, optional "* required" legend and a Close (X) button running `CloseCommand`. While attached it adds the class `HasDialogHeader` to its ShadUI `DialogHost` and hides and disables the host's own `PART_CloseButton` (local values, cleared again on detach) so there is only one close path through the dialog's Cancel command.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DialogHeader` (class) | - | - | Dialog header control. |
| `HostClass` | - | const string | "HasDialogHeader". |
| State properties | - | - | `Title`, `Lead`, `CloseCommand`, `ShowRequiredLegend`. |
| `DialogHeader.OnAttachedToVisualTree` | `e` | void | Finds the ancestor `DialogHost`, adds the host class and hides the host's close button. |
| `DialogHeader.SetHostCloseButton` | `hidden` (bool) | void | Finds the host's template-owned `PART_CloseButton`; sets IsVisible/IsEnabled false locally, or clears both local values. |
| `DialogHeader.OnDetachedFromVisualTree` | `e` | void | Restores the close button, removes the host class and forgets the host. |

### DialogKeys.cs

`Controls/DialogKeys.cs` · 191 lines

Static attached-property helper (`DialogKeys : AvaloniaObject`, private ctor) giving every dialog root Ctrl/Cmd+S (`SaveCommand`), Esc (`CancelCommand`) and Enter (runs the footer Primary button) behaviour. Setting either command installs key bindings on the root (replacing earlier ones) and, once, a Loaded handler that focuses the dialog and a bubble KeyDown handler for Enter. Handles nesting: the "innermost dialog" is the nearest ancestor flagged with the private `IsHooked` property. Nested private commands `SaveKeyCommand` and `EscapeCommand` implement `ICommand`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DialogKeys` (class) | - | - | Attached-behaviour holder. |
| `SaveCommandProperty`, `CancelCommandProperty` | - | AttachedProperty<ICommand?> | Public attached commands. `AddedBindingsProperty`, `IsHookedProperty` are private bookkeeping. |
| `DialogKeys()` static ctor | - | - | Calls `Apply` when either command changes. |
| `GetSaveCommand` / `SetSaveCommand` / `GetCancelCommand` / `SetCancelCommand` | `owner` (Control), `value` | ICommand? / void | Attached property accessors. |
| `DialogKeys.Apply` | `owner` | void | Removes previously added key bindings; adds Ctrl+S and Meta+S (to `SaveKeyCommand`) and Esc (to `EscapeCommand`) as set; on first call sets IsHooked and hooks `Loaded` and KeyDown. |
| `DialogKeys.OnLoaded` | `sender`, `e` | void | Calls `FocusFirst` on the owner. |
| `DialogKeys.OnKeyDown` | `sender`, `e` | void | For unhandled, unmodified Enter/Return and no open drop-down: marks the key handled, then executes the own footer's Primary button command if that button is visible, enabled and the command can execute. |
| `DialogKeys.PrimaryButton` | `owner` | `Button?` | `PART_PrimaryButton` of the footer(s) with a PrimaryCommand whose `DialogRoot` is the owner (not nested dialogs). |
| `DialogKeys.CancelButton` | `owner` | `Button?` | Same for `PART_CancelButton`. |
| `DialogKeys.DialogRoot` | `visual` | `Control?` | Nearest ancestor flagged IsHooked. |
| `DialogKeys.FocusFirst` | `owner` | void | Unless focus is already inside, focuses the first visible/enabled/editable TextBox, else the enabled Primary button, else Cancel/Close button, else makes the owner focusable and focuses it. |
| `DialogKeys.HasOpenDropDown` | `owner` | bool | True when any descendant ComboBox, AutoCompleteBox, CalendarDatePicker drop-down or any Popup is open. |
| `SaveKeyCommand` | `owner`, `save` | ICommand | `CanExecute` always true (swallows the key). `Execute`: returns if the footer Primary button is disabled; returns if `DateField.CommitPending(owner)` fails; else runs `save` when it can execute. |
| `EscapeCommand` | `owner`, `cancel` | ICommand | `CanExecute` = no open drop-down and `cancel.CanExecute`; forwards `CanExecuteChanged`; `Execute` runs cancel. |

### DicomImageCanvas.cs

`Controls/DicomImageCanvas.cs` · 527 lines

`DicomImageCanvas : Control` (partial) draws one DICOM viewer pane with custom rendering: window/levelled frame bitmap fitted to the pane times zoom and pan, black-out preview rectangles, annotations, "Loading slice…"/error/empty messages, the image text plan (corner text, orientation letters, scale bar, colour bar, measurement labels with leaders), a drop-target wash and an active-pane border. Input: wheel = slice step, Ctrl+wheel = zoom about the cursor (swapped when a host disables wheel-steps), middle-drag = window/level, right-drag = pan, right click = menu, left = current tool. It is also a drop target for series dragged from the series list (`SeriesDrag`), opened via the ancestor `DicomViewerViewModel`. The `WriteableBitmap` is cached and rewritten only when the frame, window, invert or LUT changes.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DicomImageCanvas` (class) | - | - | Viewer pane drawing/input control. |
| Styled/attached properties | - | - | `Pane` (ViewerPaneViewModel), `Tool` (ViewerTool), `IsDropTarget`, `ShowImageText` (default true), attached `WheelStepsSlices` (default true) with `GetWheelStepsSlices`/`SetWheelStepsSlices`. |
| `DicomImageCanvas.WheelStepsSlicesAt` | `control` | bool | False when the control or any ancestor sets WheelStepsSlices false. |
| Static ctor | - | - | Redraws when `IsDropTarget` or `ShowImageText` changes. |
| `DicomImageCanvas()` ctor | - | - | Focusable, clips to bounds, enables drop and registers series drag enter/over/leave/drop handlers. |
| `DicomImageCanvas.OnPropertyChanged` | `change` | void | Pane change: moves the PropertyChanged subscription (only while attached), rewatches annotations, marks the bitmap stale and redraws. |
| `DicomImageCanvas.OnAttachedToVisualTree` / `OnDetachedFromVisualTree` | `e` | void | Listen to the pane (PropertyChanged, AnnotationsChanged) only while on screen; on detach also drop the cached bitmap. |
| `DicomImageCanvas.Watch` | `pane`, `listen` | void | Adds or removes the pane subscriptions. |
| `DicomImageCanvas.OnPanePropertyChanged` | `sender`, `e` | void | Frame/Window/Invert/Lut: stale bitmap and redraw; EmptyText, Zoom, Pan, FrameError, SliceText, IsActive, Annotations, IsFrameCurrent, ImageText, BlackoutPreview, BlackoutFill: redraw. |
| `Scale` | - | double | Screen pixels per image pixel: fit-to-bounds times pane zoom; 1 with no frame or empty bounds. |
| `Origin` | - | Point | Screen position of the image's top-left (centred plus pan). |
| `DicomImageCanvas.ScreenToImage` / `ImageToScreen` | `p` | `PixelPoint` / `Point` | Coordinate conversions through `Origin` and `Scale`. |
| `DicomImageCanvas.Render` | `context` | void | Fills the viewport; draws the frame (nearest-neighbour when magnified, high quality when reduced), black-out preview, annotations when the frame is current else a dimmer and "Loading slice…"; otherwise the frame error or empty text; then image text, drop-target overlay and active border. |
| `DicomImageCanvas.EnsureBitmap` | `pane`; `frame` | void | When stale/new frame: `ImageRenderer.ToBgra` (window, invert, LUT) and either creates a bitmap (`DicomViewerViewModel.ToBitmap`) when size differs or copies rows into the locked existing bitmap. |
| `DicomImageCanvas.DrawBlackout` | `context`; `pane` | void | Fills or outlines each black-out preview rectangle (image coordinates). |
| `DicomImageCanvas.Measure` | `text`; `size`; `semibold` | `(double, double)` | Cached `FormattedText` size (cache cleared past 512 entries); the measure callback for the layout. |
| `DicomImageCanvas.BuildLabelRequests` | `pane` | `List<LabelRequest>` | One label request per annotation that has a label, in screen coordinates; empty while the slice is decoding. |
| `DicomImageCanvas.ImageTextUnit` | - | double | `FontSizeCaption` (fallback 16) over `ImageTextLayout.ReferenceTextSize`. |
| `DicomImageCanvas.DrawImageText` | `context`; `pane` | void | Arranges the text plan (corner blocks, letters, scale bar, colour bar when applicable, labels/leaders) and draws it: blocks, scale bar with under-stroke, colour bar one 1-px rectangle per row, then leaders and labels of unselected annotations before the selected one. |
| `DicomImageCanvas.DrawBlock` | `context`; `block` (TextBlockPlan?) | void | Draws the label box (radius 3 for accented, 4 otherwise), the 2-px accent edge and each text run via `FormattedText`. |
| `DicomImageCanvas.DrawCenteredMessage` | `context`; `text`; `brush` | void | Wrapped, centred 13-px message on a label box. |
| `DrawAnnotationsCore` / `DrawAnnotations` | `context`; `pane` | void | Partial hook implemented in the Tools file; wrapper. |
| `DicomImageCanvas.OnPointerWheelChanged` | `e` | void | No series: nothing. In a scrolling host: only Ctrl+wheel steps slices. Otherwise Ctrl+wheel zooms 1.15x about the cursor (a purely sideways wheel does nothing) (keeping the image point under it) and plain wheel steps a slice. |
| `Viewer` | - | `DicomViewerViewModel?` | DataContext of the nearest UserControl ancestor. |
| `DicomImageCanvas.OnSeriesDragEnter` / `OnSeriesDragOver` / `OnSeriesDragLeave` | `sender`, `e` | void | Show/clear the drop highlight; offer Copy for a series drag and claim the event. |
| `DicomImageCanvas.OnSeriesDrop` | `sender`, `e` | void | Clears the highlight; calls `Viewer.DropSeries(item, pane)` and focuses the canvas. |
| `DicomImageCanvas.OnPointerPressed` | `e` | void | Focuses. Right button starts a pan and a possible click; middle starts window/level drag; left with the Pan tool starts a pan; otherwise left goes to `OnToolPressed`. |
| `DicomImageCanvas.OnPointerMoved` | `e` | void | Window drag -> `pane.AdjustWindow`; pan drag (after the drag threshold for a right press) -> `pane.Pan`; else `OnToolMoved`. |
| `DicomImageCanvas.OnPointerReleased` | `e` | void | Ends window/pan drags; a right press that never moved past the threshold opens the context menu; else `OnToolReleased`. |
| `DicomImageCanvas.OnPointerCaptureLost` | `e` | void | Clears window drag, pan drag and right-press state, then `CancelTool` (a lost capture means no release will come). |
| `OnToolPressed` / `OnToolMoved` / `OnToolReleased` / `CancelTool` | - | - | Partial method declarations implemented in `DicomImageCanvas.Tools.cs`. |

### DicomImageCanvas.Menu.cs

`Controls/DicomImageCanvas.Menu.cs` · 72 lines

Partial class `DicomImageCanvas`: the viewer context menu opened by a right click that was not a drag. Entries come from `ViewerContextMenu.Build` and are turned into Avalonia `MenuItem`s (icon, shortcut text, radio check, "Destructive" class, submenus). Hosts without a `DicomViewerViewModel` ancestor (the black-out editor) have no menu.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `_menu`, `OpenMenuEntries`, `OpenMenu` | - | - | Last opened menu and its entries (internal, for tests). |
| `DicomImageCanvas.OpenContextMenu` | `at` (Point) - screen point in the canvas | void | Returns without a frame or viewer; hit-tests annotations within 6 screen px (6 / Scale in image pixels) and selects the one under the pointer; builds entries, closes any previous menu and opens a new `ContextMenu` on the canvas. |
| `DicomImageCanvas.MenuItems` | `entries` (IReadOnlyList<ViewerMenuEntry>) | `List<object>` | Items with a separator before each group start (not first), Lucide icon sized by `IconSizeSm`, shortcut, radio toggle for checked entries, children as submenus, otherwise a click handler invoking the entry's `Run`. |

### DicomImageCanvas.Tools.cs

`Controls/DicomImageCanvas.Tools.cs` · 163 lines

Partial class `DicomImageCanvas`: left-button measurement tools and annotation drawing. Pointer tool selects and drags an annotation; Zoom tool drags to zoom; other tools begin/update/end a shape through the pane view model. Also draws annotation shapes (lines, ellipses, polygons, crosses with a dark under-stroke) from `OverlayLayout.Shapes` and subscribes to the pane's `AnnotationsChanged`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| State fields | - | - | `_moving` (annotation being dragged), `_movedFrom` (its points when the move began), `_lastImagePoint`, `_drawingShape`, `_zoomDrag` (last screen point), `_annotationSource` (pane being watched). |
| `DicomImageCanvas.WatchAnnotations` | `pane` | void | Moves the `AnnotationsChanged` subscription from the old pane to the new. |
| `DicomImageCanvas.OnAnnotationsChanged` | `sender`, `e` | void | `InvalidateVisual`. |
| `DicomImageCanvas.OnToolPressed` | `e`; `at` (Point) | bool - handled | Without a frame false. Pointer tool: selects the annotation under the pointer (clears selection when none), starts a move (remembering its points) and captures the pointer if there is one. Zoom: remembers the point and captures. Other tools: `pane.BeginShape(Tool, image)`; null means nothing started; otherwise captures. |
| `DicomImageCanvas.OnToolMoved` | `e`; `at` | void | Moves the annotation by the image-space delta (`final:false`), or zooms by exp(-dy/200) with notification, or updates the shape being drawn. |
| `DicomImageCanvas.OnToolReleased` | `e`; `at` | void | Ends the shape at the point, finishes the move, clears the tool states and releases pointer capture. |
| `DicomImageCanvas.CancelTool` | - | void | After a lost capture: `pane.CancelShape()` for a stroke in progress, `pane.CancelMove(moved, _movedFrom)` for a move (back to where it was), and clears the tool states; finished measurements stay. Cancels nothing after a normal release (the states are already clear). |
| `DicomImageCanvas.DrawAnnotationsCore` | `context`; `pane` | void | Ensures the annotation watch is on this pane, draws unselected annotations then the selected one on top. |
| `DicomImageCanvas.DrawShapes` | `context`; `a` (Annotation) | void | For each `OverlayLayout` primitive picks a pen by highlight/dashed and strokes an under-stroke then the pen: lines, ellipses, polylines/polygons (StreamGeometry, closed when flagged), and four short cross ticks 2-8 px from the centre. |

### DispatcherDraftTimer.cs

`Controls/DispatcherDraftTimer.cs` · 31 lines

`DispatcherDraftTimer : IDraftTimer` wraps a UI-thread `DispatcherTimer` so draft editors autosave on the UI thread. Installed in `App.axaml.cs` as the `TimerFactory` of `SuiteDraftViewModel` and `TemplateDraftViewModel`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DispatcherDraftTimer` ctor | - | - | Creates a stopped timer whose tick raises `Tick`. |
| `DispatcherDraftTimer.Tick` | event Action | - | Raised each interval. |
| `DispatcherDraftTimer.Start` | `interval` (TimeSpan) | void | Stops, sets the interval and starts (restart semantics). |
| `DispatcherDraftTimer.Stop` | - | void | Stops the timer. |

### DragStart.cs

`Controls/DragStart.cs` · 31 lines

Static helper every view that starts a drag calls once its press has passed `DragThreshold`: the block canvas, the block palette, the board, the outline pane, the walkthrough steps panel and the viewer's series tab. Each view keeps its own press tracking. It has no catch: an exception from the drag reaches the crash handler (the callers are async void pointer handlers). Tested in `DragStartTests`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DragStart.RunAsync` | `press` (PointerPressedEventArgs), `data` (IDataTransfer), `effects` (DragDropEffects), `onEnded` (Action?, default null) | Task | Awaits `DragDrop.DoDragDropAsync(press, data, effects)`; in a `finally` runs `onEnded` (the view's drag-ended cleanup: drop line hidden, ghost disposed), also when the drag threw. |

### DragThreshold.cs

`Controls/DragThreshold.cs` · 21 lines

Static helper deciding when a press becomes a drag (used by all six drag-starting views).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DragThreshold.Pixels` | - | const double 4 | Drag distance in pixels. |
| `DragThreshold.Exceeded` | `start` (Point), `current` (Point) | bool | True when the Euclidean distance is greater than 4. |

### FloorplanCanvas.cs

`Controls/FloorplanCanvas.cs` · 568 lines

The core of `FloorplanCanvas : Control` (partial): declares `FloorplanTool` (enum) and the canvas's styled properties, view state (scale in px/m, offset, zoom limits 2-4000 px/m, default 40), model change tracking, theme-aware palette, rendering and the geometry/snap helpers. Rendering is delegated to `FloorplanRenderer`/`FloorplanMarkerRenderer`; a `FloorplanChangeTracker` redraws on any model change. Subscribes to `ThemeService.Changed` while attached. Used by the shielding design editor (editable) and the verification editor (read-only with markers).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FloorplanTool` (enum) | - | - | Select, Wall, Door, Window, Zone, Source, Pan, Insert, SetScale. |
| `FloorplanCanvas` (class) | - | - | CAD canvas. |
| Styled properties | - | - | `Model`, `Tool` (two-way), `SelectedItem` (two-way), `IsReadOnly`, `SnapToGrid` (true), `ShowDistances`, `ShowGrid`, `InsertKind`, `InsertImagePath`, `NewSourceKind` (X-ray tube), `MeasuredLength` (two-way double?), `Underlay` (IImage), `CursorText` (one-way-to-source), `Markers`, `SelectedMarkerTag` (two-way), `PickCommand`; direct property `ZoomPercent`; `Scale`. |
| Constants | - | - | `HandleRadius` 6, `HitTolerance` 7, `SnapPixels` 10, `MinScale` 2, `MaxScale` 4000, `DefaultScale` 40. |
| `DragMode` (enum, private) | - | - | None, Pan, NewWall, NewZone, MoveWall, WallStart, WallEnd, MoveZone, ZoneCorner, MoveSource, MoveItem, ResizeItem, RotateItem, MoveLabel, RotateLabel. |
| Static ctor | - | - | Registers render-affecting properties; makes the control focusable and clipping by default. |
| `FloorplanCanvas()` ctor | - | - | Registers the wheel handler (tunnel and bubble, handled too) and the theme-variant handler. |
| `FloorplanCanvas.OnThemeChanged` | - | void | Drops the cached palette and redraws. |
| `ToScreen` / `ToWorld` / `WorldToScreen` | point | Point | World (metres) <-> canvas pixel conversion by scale and offset; the last is public. |
| `FloorplanCanvas.ZoomToFit` | - | void | Ignores canvases smaller than 10 px; fits the content bounds (or a 12 x 8 m default) inflated by 1 m, clamped to the zoom limits, centred. |
| `FloorplanCanvas.ZoomBy` | `factor` (double); `anchor` (Point?) | void | Scales within limits keeping the anchor (default centre) fixed. |
| `ZoomIn` / `ZoomOut` / `SetZoomPercent` | - / `percent` | void | Zoom by 1.5x / 1/1.5x / to a percentage of the default scale. |
| `FloorplanCanvas.ViewChanged` | - | void | Updates `ZoomPercent` (rounded to 0.1) and redraws. |
| `FloorplanCanvas.OnPropertyChanged` | `change` | void | Model: replaces the `FloorplanChangeTracker` and fits the view if already sized. First sufficient Bounds: fits once. Tool leaving SetScale or `MeasuredLength` set to null: clears the measuring points. |
| `FloorplanCanvas.OnAttachedToVisualTree` / `OnDetachedFromVisualTree` | `e` | void | Attach: subscribe to `ThemeService.Changed`, reset the palette and recreate the tracker when missing. Detach: unsubscribe and dispose the tracker. |
| `Palette` | - | FloorplanPalette | Palette read from theme tokens, cached until the theme changes. |
| `FloorplanCanvas.Render` | `context` | void | Renders the model, markers, the set-scale line and the live crosshair for drawing tools (editable, not mid-drag). |
| `FloorplanCanvas.WallAt` | `screen` | `FloorplanWall?` | Topmost wall/door/window within 7 px (openings preferred). |
| `FloorplanCanvas.HitTest` | `screen` | object? | Sources (14 px), then items (symbols over walls), walls (openings first), then zones. |
| `FloorplanCanvas.UpdateCursor` | `screen` | void | Size-all while panning, hand for Pan tool, cross for drawing tools, hand over something pickable. |
| `FloorplanCanvas.DrawScaleLine` | `ctx`; `pal`; `a`; `b` | void | Accent line with X marks at both ends and a "n.nn m on the drawing" label. |
| `FloorplanCanvas.Snap` | `world`; `exclude` (FloorplanWall?) | Point | Snaps to the nearest wall end or zone corner within 10 px (excluding the given wall / the zone being dragged), else to the grid (model grid size or 0.25) when enabled. |
| `FloorplanCanvas.SnapGrid` / `SnapDelta` | `world` / `d` | Point / Vector | Grid-only snapping of a point / displacement. |
| `FloorplanCanvas.Orthogonal` | `anchor`; `p` | Point | Locks the point horizontally or vertically from the anchor (larger delta wins). |
| `FloorplanCanvas.ZoneCorners` | `z` | `Point[]` | Four corners TL, TR, BR, BL. |
| `FloorplanCanvas.SetZoneRect` | `z`; `ax`,`ay`,`bx`,`by` | void | Sets X/Y/Width/Height from two opposite corners (normalised). |

### FloorplanCanvas.Input.cs

`Controls/FloorplanCanvas.Input.cs` · 609 lines

Partial class `FloorplanCanvas`: all pointer and keyboard handling of the 2D CAD surface for shielding floorplans. Left button acts by `Tool` (draw wall/door/window, zone, source, set-scale, insert symbol, select/move/resize/rotate); middle/right button and the Pan tool pan; a read-only canvas picks markers/walls instead of editing. It edits the `FloorplanModel` directly (adds/removes walls, zones, sources, items) and tracks the active drag in `_drag` plus the original coordinates `_o1.._o4`. Pointer capture is taken for every drag via `BeginDrag`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FloorplanCanvas.OnPointerPressed` | `e` (PointerPressedEventArgs) | void | Reads position before focusing; remembers drag start (screen and world). Middle/right/Pan tool: pan drag. Left without a model: nothing. Read-only: hit-tests markers (sets `SelectedMarkerTag`), else runs `PickCommand` with a `FloorplanPick(world, wall under pointer)`, selects the hit item and pans. Editable: Wall/Door/Window adds a zero-length wall (snapped, default name) and starts a NewWall drag; Zone adds a zone ("Area n", the first free n from the count up) and starts NewZone; Source picks up an existing source or adds one of `NewSourceKind`; SetScale records the first/second point and computes `MeasuredLength` (cleared when under 1e-6); Insert calls `PlaceItem`; otherwise `BeginSelectDrag`. |
| `FloorplanCanvas.PlaceItem` | `world` (Point); `e` | void | Creates an item of `InsertKind` at the grid-snapped point with the symbol's default size; images need `InsertImagePath` and take their aspect ratio from the loaded image; fits text, adds it, selects it, starts a MoveItem drag; text and image tools revert to Select after one placement. |
| `FloorplanCanvas.BeginSelectDrag` | `screen` (Point); `e` | void | In priority: rotate/resize handles of the selected item; the selected wall's label-rotate handle, wall end handles; the selected zone's corners; dragging any wall's label (topmost first); else hit-tests (source, item, wall, zone) and starts the matching move; empty space pans. |
| `FloorplanCanvas.BeginDrag` | `mode` (DragMode); `e` | void | Sets the mode, remembers the pan offset, captures the pointer and marks the event handled. |
| `FloorplanCanvas.OnPointerMoved` | `e` | void | Updates hover (snapped world point), cursor text (metres and px/m, 3 decimals when zoomed in) and applies the active drag: pan; new wall / wall ends (Shift locks orthogonal); wall/zone/item move by snapped delta; zone corner resize keeping the visual corner; item resize in the item's rotated frame (min 0.05 m, aspect rules) and rotate (15 degree steps, 1 with Shift); label move/rotate; source move (moves a linked symbol too). Then refreshes cursor and redraws. |
| `FloorplanCanvas.OnPointerReleased` | `e` | void | Discards a click-sized new shape (`DiscardStubShape`), then ends the drag. |
| `FloorplanCanvas.OnPointerCaptureLost` | `e` | void | Discards a click-sized new shape (`DiscardStubShape`), then resets the drag mode and dragged wall/zone/item. A move keeps its partial result. |
| `FloorplanCanvas.DiscardStubShape` | - | void | A NewWall shorter than 0.05 m or a NewZone with a side under 0.05 m is removed from the model and the selection cleared (a click is not a drawing). Shared by release and capture-lost. |
| `FloorplanCanvas.EndDrag` | `pointer` (IPointer) | void | Resets drag state, releases capture, redraws. |
| `FloorplanCanvas.OnPointerExited` | `e` | void | Clears the hover crosshair. |
| `_lastWheel` | - | PointerWheelEventArgs? | Dedupes tunnel/bubble delivery of one wheel event. |
| `FloorplanCanvas.OnWheel` | `sender`, `e` | void | Zooms by 1.15^delta around the cursor (ignores zero delta and repeats), marks handled; registered tunnel+bubble with handled-events-too. |
| `FloorplanCanvas.OnKeyDown` | `e` | void | Esc: Select tool, and only when the tool is not already Select or a drag is running (otherwise Esc goes on to the dialog's Cancel). Delete/Backspace (editable): `DeleteSelected`. +/-: zoom in/out. Ctrl/Cmd+0: zoom to fit. R / Shift+R: rotate the selected item by 90 degrees. Ctrl/Cmd+D: duplicate the selected item and select the copy. |
| `FloorplanCanvas.RotateBy` | `item` (FloorplanItem); `degrees` (double) | void | Adds degrees to the rotation normalised to [0, 360). |
| `FloorplanCanvas.Duplicate` | `item` | `FloorplanItem?` | Clone offset by 0.5 m added to the model; null without a model. |
| `FloorplanCanvas.DeleteSelected` | - | void | Removes the selected wall, zone (and clears `AdjacentZoneId` on walls referencing it), source (`Model.RemoveSource`) or item, then clears the selection and redraws. No-op when read-only. |

### FloorplanItemRenderer.cs

`Controls/FloorplanItemRenderer.cs` · 459 lines

Static class drawing floorplan items (symbols, text boxes, images) in plan view. Each item is drawn in its own local frame (origin at the centre, x right, y toward the item's front), then mirrored, rotated and translated into screen space. Shared by the editor canvas (`FloorplanRenderer`), the PNG export and the reports. Owns a static in-memory cache of loaded images keyed by stored path (not thread-safe, never evicted, failed loads cached as null).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FloorplanItemRenderer` (class) | - | - | Static item renderer. |
| `RotateHandleOffset` | - | const 24 | Screen distance of the rotate handle above the item. |
| `ImageCache` | - | `Dictionary<string, Bitmap?>` | Path to loaded bitmap (or null for a failed load). |
| `FloorplanItemRenderer.LoadImage` | `path` (string?) - stored asset path | `Bitmap?` | Blank path: null. Otherwise cached; first load via `ImageService.TryLoad`; only a bitmap is stored, so an image missing once shows when the file appears. |
| `FloorplanItemRenderer.ResizeHandle` | `item`; `view` (FloorplanView) | Point | Screen position of the item's local bottom-right corner. |
| `FloorplanItemRenderer.RotateHandle` | `item`; `view` | Point | Point 24 px above the item's local top-edge centre, along the rotated "up" direction. |
| `FloorplanItemRenderer.Draw` | `ctx`; `item`; `view`; `pal` | void | Skips items under 0.5 px. Builds pens (custom colour from `item.Color` via `ColorParser`, else palette stroke/fill; width clamped 1-2.5), then draws a text box, an image (opacity clamped 0.05-1, or a dashed "Image not found" box) or a symbol (mirrored and rotated), then unmirrored captions ("TABLE", "BUCKY") when large enough and the label tag under the item. |
| `FloorplanItemRenderer.DrawSelection` | `ctx`; `item`; `view`; `pal`; `readOnly` | void | Dashed accent outline of the item's four corners; when editable also the rotate handle line and circle and the square resize handle. |
| `FloorplanItemRenderer.DrawSymbol` | `ctx`; `kind` (string); `b` (Rect local box); `pen`; `thin`; `dashed`; `fill`; `stroke` | void | Big switch over `FloorplanSymbols` kinds drawing each symbol (doors with swing arcs, windows, wall bucky, X-ray table/tube, CT gantry, couches, C-arms, shields, SPECT/PET gantries, chairs, dose calibrator/waste, L-block, fume hood, source safe, monitor, keyboard, desk, cabinet, person); unknown kinds get a plain rectangle. |
| `FloorplanItemRenderer.Jambs` | `ctx`; `pen`; `x0`,`x1`,`y` | void | Two short door jamb ticks. |
| `FloorplanItemRenderer.Arc` | `from`; `to`; `radius` (Size) | StreamGeometry | Clockwise elliptical arc used for door swings and C-arm. |
| `FloorplanItemRenderer.Caption` | `ctx`; `text`; `area` (Rect); `brush`; `size` | void | Centred semibold caption, dropped when it does not fit the area. |
| `FloorplanItemRenderer.DrawText` | `ctx`; `item`; `box`; `view`; `pal`; `brush` | void | Optional border box, then the item's text (or a muted "Text" placeholder when empty) wrapped to the box width at the zoomed font size. |

### FloorplanMarkers.cs

`Controls/FloorplanMarkers.cs` · 132 lines

Marker types and renderer for verification measurement points drawn over a floorplan, plus the pick record used by read-only canvases. Colours come from the `Result*Color` / `Result*ForegroundColor` theme tokens of the application, with fixed fallbacks when no theme is loaded.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FloorplanMarkerState` (enum) | - | - | Pending (grey), Pass, Fail, Warning (inconclusive/incomplete), Void (red cross). |
| `FloorplanMarker` (record) | `X`, `Y` (world metres), `Label`, `State`, `Tag` (caller object returned on click) | - | One marker. |
| `FloorplanPick` (record) | `World` (Point), `Wall` (FloorplanWall?) | - | What a click on a read-only canvas hit. |
| `FloorplanMarkerRenderer` (class) | - | - | Static marker renderer; `Radius` = 9. |
| `PassBrush`, `FailBrush`, `WarningBrush`, `PendingBrush` | - | IBrush | Token lookup with fallback on each access. |
| `FloorplanMarkerRenderer.BrushFor` | `state` | IBrush | Fill colour for a state (Void uses the fail colour). |
| `FloorplanMarkerRenderer.ForegroundFor` | `state` | IBrush | Matching label colour token. |
| `FloorplanMarkerRenderer.Token` | `key`; `fallback` | IBrush | Looks the resource up on `Application.Current` for its theme variant. |
| `FloorplanMarkerRenderer.Render` | `ctx`; `markers`; `view`; `pal`; `selectedTag` | void | For each marker draws a filled circle with outline and centred 10 px label, a selection ring when `Tag` is reference-equal to the selected tag; voids go to `RenderVoid`. |
| `FloorplanMarkerRenderer.RenderVoid` | `ctx`; `m`; `c`; `cross`; `crossOutline`; `ring`; `selectedTag`; `typeface`; `pal` | void | Red outlined X, selection ring and the label to the right on a background box. |
| `FloorplanMarkerRenderer.HitTest` | `markers`; `view`; `screen` | `FloorplanMarker?` | Topmost (last) marker whose centre is within radius + 2 px. |

### FloorplanPalette.cs

`Controls/FloorplanPalette.cs` · 127 lines

Defines `FloorplanView` (world-to-screen mapping: scale, offset, canvas size) and `FloorplanPalette` (the brush set for drawing a floorplan). Two fixed palettes exist: `Screen` (dark fallback) and `Print` (white, for exports/reports); `FromTheme` builds the on-screen palette from theme tokens, falling back per token to `Screen`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FloorplanView` (record struct) | `Scale`, `Offset` (Vector), `Size` | - | View mapping. |
| `FloorplanView.ToScreen` / `ToWorld` | point | Point | World (metres) to/from canvas pixels. |
| `FloorplanPalette` (class) | - | - | Required brushes: Background, GridMinor/Major, ZoneFill, ZoneFillControlled, ZoneBorder, Wall, WallPrimary, Text, TextMuted, Accent, Source, Distance, LabelBackground, SymbolStroke, SymbolFill; `ZoneTintOpacity` (0.2). |
| `FloorplanPalette.B` | `hex` | IBrush | Solid brush from a hex string. |
| `FloorplanPalette.FromTheme` | `host` (Control) | FloorplanPalette | Maps each role to a theme token (SurfaceInset, BorderColor30/60, Muted, PrimaryColor10, Outline, ForegroundLead, Foreground, Primary, CardBackground ...) for the host's theme variant, applying an opacity where noted; missing/non-solid tokens keep the `Screen` brush. |
| `FloorplanPalette.Screen` / `Print` | - | static palettes | Fixed dark fallback and fixed print-friendly colours (`Print` has ZoneTintOpacity 0.16). |

### FloorplanRenderer.cs

`Controls/FloorplanRenderer.cs` · 641 lines

Static class that draws a whole floorplan, shared by the on-screen `FloorplanCanvas` and the PNG export (`ExportService.RenderFloorplanPng`, reports). Layers, in order: background, underlay image, grid and scale bar, zones with labels, source-to-wall distance lines, junction fills and barrier outlines (walls mitred at shared ends, T-junction trimming, windows hollow), barrier labels with leaders, items, selection handles, sources. Also exposes barrier geometry used by hit-testing (`WallOutline`, `WallLabel`, `LabelContains`, `LabelRotateHandle`) and `RenderToBitmap` for exports.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FloorplanRenderer.ContentBounds` | `model`; `underlay` | `Rect?` | Union of all barrier, zone, item and source bounds and the underlay rectangle; null for no model or no content. |
| `FloorplanRenderer.UnderlayRect` | `model`; `underlay` | `Rect?` | World rectangle of the underlay (model's UnderlayWidth, height by the image aspect); null when width/size invalid. |
| `FloorplanRenderer.Render` | `ctx`; `model`; `view`; `pal`; `underlay`; `selected`; `showDistances`; `readOnly`; `drawGrid` | void | Draws all layers described above: background, underlay and grid, then `DrawZones`, `DrawDistanceLines`, `DrawBarriers`, `DrawBarrierLabels`, the items, the selected zone's handles and `DrawSources` (private static, each taking `ctx, model, view, pal, selected`). Zones use their own colour tint or controlled/uncontrolled fill and a 3-line label (name, "T = occupancy . Controlled/Uncontrolled", description). Distance lines: from the selected source to each wall that includes it, otherwise from the nearest included source of each wall, labelled "d = x.xx m". Selected items get halos/handles unless read-only. |
| `FloorplanRenderer.DrawGrid` | `ctx`; `view`; `pal`; `grid`; `drawLines`; `opacity` | void | Optional grid lines at the given opacity, always the scale bar. |
| `FloorplanRenderer.MajorSpacing` | `scale` (px per metre) | double | Major grid step: 1, 5, 25 ... m at least 40 px apart; 0.5/0.1/0.05/0.01 m when zoomed in. |
| `FloorplanRenderer.DrawGridLines` | `ctx`; `view`; `pal`; `grid` | void | Minor lines at the snap size (doubled while closer than 8 px) skipping major positions, then major lines; indexed loops avoid accumulated rounding. |
| `FloorplanRenderer.DrawScaleBar` | `ctx`; `view`; `pal` | void | Bottom-left bar one major spacing long with its label. |
| `FloorplanRenderer.DrawHandle` | `ctx`; `pal`; `p` | void | 10 px square handle. |
| `FloorplanRenderer.WallThickness` | `w`; `view` | double | Screen thickness: 4 px (primary 6 px, 1.3x factor) or 0.15 m scaled, max 18; doors 0.45x, windows 0.7x. |
| `Mid`, `Polygon` | points | Point / StreamGeometry | Midpoint; closed polygon geometry. |
| `FloorplanRenderer.WallOutline` | `w`; `all`; `view` | `Point[]?` | Four screen corners (start-left, end-left, end-right, start-right) of a barrier with each end shaped by `EndCorners`; null for zero-length (under 0.5 px). |
| `Perp`, `Cross`, `Dot` | vectors | Vector / double | Vector helpers. |
| `FloorplanRenderer.EndCorners` | `w`; `worldEnd`; `p`; `e`; `t`; `others`; `view` | `(Point Left, Point Right)` | Corners at one barrier end: one joined barrier gives a mitred corner (flat butt within 5 degrees or for very sharp angles); two or more joined: flat ends; ending on the middle of another barrier: trimmed to its centre line; free end: square cap for walls, flat for openings. |
| `FloorplanRenderer.DrawJunctionFills` | `ctx`; `model`; `view`; `pal`; `outlines` | void | Where three or more barrier ends meet fills the convex hull of their corners in the thickest wall's colour. |
| `FloorplanRenderer.ConvexHull` | `points` | `List<Point>` | Andrew's monotone chain hull, counter-clockwise. |
| `FloorplanRenderer.Intersect` | `p1`,`d1`,`p2`,`d2` | `Point?` | Line-line intersection, null when parallel. |
| `LabelGeometry` (record struct) | `Text`, `Center`, `Size`, `Angle` | - | A barrier label on screen. |
| `FloorplanRenderer.WallLabelText` | `w` | string | Name (or "Barrier") plus "(thickness material)" when a thickness is set. |
| `FloorplanRenderer.WallLabel` | `w`; `view` | LabelGeometry | Label centre at its stored offset from the wall midpoint, or beside the wall on its left normal; size from measured text; angle = `LabelRotation`. |
| `FloorplanRenderer.LabelContains` | `g`; `screen`; `slack` (3) | bool | Hit test in the label's rotated frame. |
| `FloorplanRenderer.LabelRotateHandle` | `g` | Point | Handle 14 px above the label's top edge. |
| `FloorplanRenderer.Rotate` | `v`; `degrees` | Vector | Rotates a vector clockwise (screen) by degrees. |
| `FloorplanRenderer.DrawTagAt` / `DrawTag` | `ctx`; `pal`; `center`; `text`; `bold` | void | Small text tag on a rounded label background (the public one forwards). |
| `FloorplanRenderer.DrawLabelBlock` | `ctx`; `pal`; `center`; `lines`; `maxWidth`; `bold` | void | Stacked single-line, ellipsised, centred text lines (first line larger). |
| `FloorplanRenderer.Text` | `s`; `size`; `brush`; `bold` | FormattedText | Formatted text in the default font (semibold when bold). |
| `FloorplanRenderer.RenderToBitmap` | `model`; `underlay`; `width`=1800; `height`=1200; `showGrid`; `markers` | `RenderTargetBitmap?` | Null when there is no content. Fits the content (inflated 1.2 m) onto a half-size logical canvas drawn at 2x, using the `Print` palette, no selection, distance lines on, then draws the markers. The caller disposes the bitmap. |

### FormulaEditor.axaml

`Controls/FormulaEditor.axaml` · 148 lines

Resource dictionary with the control themes for `FormulaEditor`. `FormulaEditorInputTheme` retemplates a `TextBox` into a bare scroll-less `TextPresenter` with transparent text/background (visible caret, selection brush from `PrimaryColor10`). The `FormulaEditor` theme builds a bordered panel (monospace 13 px, padding 8,6, inset surface, 1 px border that switches to `OutlineColor` when focus is within) containing, stacked in one `Panel`: `PART_Highlight` (a wrapped, hit-test-invisible `TextBlock` that draws the colour-coded runs), `PART_Input` (the real multi-line `TextBox`, same font/padding/wrap, transparent text, so the two layers coincide and need no scroll synchronisation), `PART_Completions` (a light-dismiss popup with a `ListBox` `PART_CompletionList` of `Completion` items showing Label in monospace and Detail muted/ellipsised) and `PART_ErrorPopup` (an error tooltip bordered in `FormulaErrorColor` with `PART_ErrorText` and an optional `PART_ErrorFix` line).

| Region / control | Bound to | Purpose |
|---|---|---|
| `PART_Border` | Background, BorderBrush, BorderThickness, CornerRadius (template bindings) | Frame; border colour changes on `:focus-within`. |
| `PART_Highlight` | Padding, FontFamily, FontSize, Foreground (template bindings); Inlines set in code | Colour-coded copy of the text. |
| `PART_Input` | Padding, FontFamily, FontSize (template bindings) with `FormulaEditorInputTheme`; `AcceptsReturn` | Invisible-text editing layer carrying caret and selection. |
| `PART_Completions` / `PART_CompletionList` | ItemsSource set in code; `Completion.Label`, `Completion.Detail` | Completion drop-down placed under the input. |
| `PART_ErrorPopup` / `PART_ErrorTip` / `PART_ErrorText` / `PART_ErrorFix` | set in code | Hover tooltip with the error message and "Click to replace..." hint. |

### FormulaEditor.cs

`Controls/FormulaEditor.cs` · 620 lines

`FormulaEditor : TemplatedControl` (sealed), a colour-coded formula text editor. A transparent `TextBox` (`PART_Input`) lies over a `TextBlock` (`PART_Highlight`) whose Runs are coloured from `FormulaEditorModel.HighlightWithErrors`; the text is never altered. Tokens are re-coloured on each keystroke, validation against `Context` runs 150 ms after typing stops (DispatcherTimer) and fills the output `Errors`. Keys: Ctrl+Space completions (also auto after `{` or `.`), Up/Down/Enter/Tab/Escape in the list, Ctrl+. applies the fix at the caret, Ctrl+Enter raises `FormulaChanged`. Hovering an error shows a tooltip; clicking it applies the replacement. Timers are stopped on detach.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FormulaEditor` (class) | - | - | Formula editor control with template parts Input, Highlight, Completions, CompletionList, ErrorPopup, ErrorTip. |
| `Text`, `Context`, `Errors` | string? (two-way), ValidationContext?, IReadOnlyList<FormulaError> (private set, output) | - | Source text, validation context for names/completions, validator problems for the current text. |
| `FormulaChanged` | event | - | Raised on Ctrl+Enter. |
| `FormulaEditor()` ctor | - | - | Registers tunnelling key-down and text-input handlers, a handled-too pointer-move handler, pointer-exit tip close, and a theme-variant rebuild. |
| `FormulaEditor.OnApplyTemplate` | `e` | void | Unhooks old parts, finds the new ones, syncs the input text, hooks input property changes, completion tap and error-tip pointer events, sets popup placement targets and rebuilds the highlight. |
| `FormulaEditor.OnAttachedToVisualTree` | `e` | void | Validates immediately when text exists (a pending validation lost to detach); rebuilds the highlight on `ThemeService.Changed` while attached. |
| `FormulaEditor.OnDetachedFromVisualTree` | `e` | void | Stops both timers, closes completions and the tip. |
| `FormulaEditor.OnPropertyChanged` | `change` | void | Text: `OnTextChanged`; Context: schedule validation. |
| `FormulaEditor.OnInputPropertyChanged` | `sender`, `e` | void | A typed text change (not caused by `SyncInputText`) is written to `Text`; a caret change rebuilds the highlight (bracket pair under caret). |
| `FormulaEditor.SyncInputText` | - | void | Copies `Text` to the input box under a re-entrancy flag. |
| `FormulaEditor.OnTextChanged` | - | void | Remembers whether exactly one character was added, syncs the input, recomputes error-free runs, rebuilds the highlight, closes the tip, schedules validation and posts `AfterEdit`. |
| `FormulaEditor.AfterEdit` | - | void | Refreshes an open completion list; after a single typed `{` or `.` with focus, opens completions. |
| `FormulaEditor.ScheduleValidation` | - | void | (Re)starts the 150 ms debounce timer (created lazily). |
| `FormulaEditor.ValidateNow` | - | void | Stops the timer, computes `FormulaEditorModel.ErrorsOf(text, Context)`, publishes `Errors`, recomputes runs with errors and rebuilds the highlight. |
| `FormulaEditor.RebuildHighlight` | - | void | Rebuilds `PART_Highlight.Inlines` from the runs (recomputing error-free runs if stale), splitting runs per character-style change (reference braces faded, bracket pair at the caret underlined). |
| `FormulaEditor.RunStyleKey` | `text`; `index`; `cls`; `match` | `(bool Brace, bool Matched)` | Whether a character is a reference brace of an input/test/unit/const run and whether it is part of the matched bracket pair. |
| `FormulaEditor.MakeRun` | `text`; `cls`; `brace`; `matched` | Run | Run with class brush (60 % alpha for braces), bold functions, italic strings, underline for errors and the matched bracket. |
| `FormulaEditor.Faded` | `brush` | IBrush | Solid brush copy at 0.6 of its opacity. |
| `FormulaEditor.BrushFor` / `FindBrush` | `cls` / `key` | IBrush? | Theme brush `Formula*Color` for a highlight class; null uses the foreground. |
| `FormulaEditor.HandleKey` | `key`; `modifiers` | bool | Test hook: runs `OnPreviewKeyDown` with a synthetic event and returns Handled. |
| `IsCompletionOpen`, `CompletionList` | - | bool / ListBox? | Test accessors. |
| `FormulaEditor.OnPreviewKeyDown` | `sender`, `e` | void | Handles Ctrl+Space (open, suppress typed space), Ctrl+Enter (close list, validate, raise `FormulaChanged`), Ctrl+. (apply fix), and while the list is open Down/Up (move selection), Enter/Tab (accept, handled only if accepted), Escape (close), Left/Right/Home/End (close); Escape also closes the error tip. |
| `FormulaEditor.OnPreviewTextInput` | `sender`, `e` | void | Swallows the space some platforms send with Ctrl+Space. |
| `FormulaEditor.OpenCompletions` | - | void | Asks `FormulaEditorModel.Completions(text, caret, Context)`; closes when empty, else shows them with the first selected. |
| `FormulaEditor.CloseCompletions` | - | void | Closes the popup. |
| `FormulaEditor.ScrollSelectionIntoView` | - | void | Scrolls the list to the selected item. |
| `FormulaEditor.OnCompletionTapped` | `sender`, `e` | void | Accepts the selected completion and refocuses the input, only when the tap landed on an entry (not the scroll bar or the empty padding). |
| `FormulaEditor.AcceptCompletion` | - | bool | Replaces the typed prefix (`PrefixStart`) with the selected item's `Insert`, moves the caret after it, and reopens completions after a trailing `.`; false (list closed) when nothing is selected. |
| `FormulaEditor.OnPreviewPointerMoved` | `sender`, `e` | void | Finds the error run under the pointer (via `CharacterIndexAt`) and shows its tip, otherwise schedules the tip to close. |
| `FormulaEditor.CharacterIndexAt` | `point` | `int?` | Character index under a point of the highlight text layout (padding removed); null outside the text or on failure. |
| `FormulaEditor.ShowTip` | `run` | void | Cancels the close timer, finds the matching `FormulaError`, fills the message and "Click to replace with ... (Ctrl+.)" line when a fix exists, sets a hand cursor and opens the popup. |
| `FormulaEditor.ScheduleTipClose` / `CloseTip` | - | void | Close after 400 ms unless the pointer is inside the tip / close at once and clear the tip state. |
| `FormulaEditor.OnErrorTipEntered` / `OnErrorTipExited` | `sender`, `e` | void | Track the pointer in the tip so it stays open; exit schedules the close. |
| `FormulaEditor.OnErrorTipPressed` | `sender`, `e` | void | Clicking the tip applies the fix of the tip's error when there is one. |
| `FormulaEditor.ApplyFixAtCaret` | - | void | Validates pending changes, then applies the fix of the first error with a fix containing the caret. |
| `FormulaEditor.ApplyFix` | `error` | void | Uses `FormulaEditorModel.ApplyFix`/`FixFor` to write the corrected text, puts the caret after the replacement, focuses the input and revalidates. |

### GantrySchematic.cs

`Controls/GantrySchematic.cs` · 287 lines

`GantrySchematic : Control` (sealed): the Instrument console's static 2D gantry drawing. Left half, front view: gantry ring (outer ring and bore), tube at the top, detector arc and dashed fan at the bottom, and around it a ring stepper with one arc per job stage (track in the line colour, filled part in accent/done/failed brush) and the state word in the bore. Right half, side view: gantry slab, table line, z ruler (ticks every 20 mm, long every 100 mm) sliding so the fixed scan plane sits at `ScanPlaneZ`, the slice thickness shaded around it, and a "z N mm" label. Height is half the width. It redraws only when a property changes. Also declares `GantrySchematicAutomationPeer` (internal) naming the control for screen readers.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GantrySchematic` (class) | - | - | Schematic control. |
| Styled properties | - | - | `Steps` (IReadOnlyList<StageStep>?), `ScanPlaneZ` (mm, NaN default), `SliceThickness` (mm, NaN default), `StateText`, brushes `LineBrush`, `AccentBrush`, `DoneBrush`, `FailedBrush`, `TextBrush`, `RangeBrush`, `FontSize` (12 default). |
| Constants | - | - | `AspectRatio` 0.5, `HalfWindowMm` 100, `TickMm` 20 (public); private geometry shares (radii, gaps, fan half-angle 25 degrees, tube size, side view levels, tick lengths and tolerance). |
| Static ctor | - | - | Marks all properties as affecting render and FontSize as affecting measure. |
| `ScanPlaneText` | - | string | "Scan plane at z N mm" (current culture, 0.#) or "Scan plane not set". |
| `Description` | - | string | "Gantry: scan plane ...; state" for screen readers. |
| `GantrySchematic.FillOf` | `step` (StageStep) | double | Share of a stage's arc filled: Done and Failed 1, Running its percent clamped to 0-1, else 0. |
| `GantrySchematic.TickPositions` | `z` (double) | IEnumerable<double> | The scanner z of each ruler tick in the window around `z`, one every 20 mm, counted by index so a huge z ends. |
| `GantrySchematic.OnPropertyChanged` | `change` | void | Re-sets the automation name when `ScanPlaneZ` or `StateText` change. |
| `GantrySchematic.OnCreateAutomationPeer` | - | AutomationPeer | Creates the image-type peer. |
| `GantrySchematic.MeasureOverride` | `availableSize` | Size | Width = available width (or 20 text heights when unbounded), height = width x 0.5. |
| `GantrySchematic.Render` | `context` | void | Splits the bounds into front and side halves and draws both (side deflated by half the font size). |
| `GantrySchematic.On` | `centre`; `radius`; `degrees` | Point | Point on a circle, 0 degrees at the top, clockwise. |
| `GantrySchematic.Arc` | `centre`; `radius`; `fromDeg`; `toDeg` | Geometry | Clockwise arc geometry (large-arc flag when over 180 degrees). |
| `GantrySchematic.DrawFront` | `context`; `area` | void | Ring, bore, tube, detector arc, dashed fan, stage stepper and the state text. |
| `GantrySchematic.DrawStages` | `context`; `centre`; `radius` | void | With no steps draws a full track circle; otherwise per step a track arc (6 degree gaps) and the filled arc in the brush for its state. |
| `GantrySchematic.DrawSide` | `context`; `area` | void | Slab, table line, optional slice band (thickness x mm-to-pixel scale, limited to the width), ruler ticks around the plane z, accent plane line and "z N mm" (or "z -") label. |
| `GantrySchematic.DrawText` | `context`; `text`; `at`; `brush`; `centred` | void | Draws FormattedText at a point, centred when asked. |
| `GantrySchematicAutomationPeer` | `owner` | - | Image-type peer whose name is `Description`. |

### GroupHeaderCell.cs

`Controls/GroupHeaderCell.cs` · 49 lines

Static factory for the first-column cell of a grouped `TreeDataGrid`: a `Border.GroupHeader` band for group header rows, plain text for item rows. On attach the cell marks its `TreeDataGridRow` with the class `GroupHeaderRow` (or clears it, since rows are recycled) and turns clipping off for the header's `TreeDataGridCell` so the header text can run across the row.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GroupHeaderCell` (class) | - | - | Static cell factory. |
| `HeaderClass`, `HeaderRowClass` | - | const string | "GroupHeader" and "GroupHeaderRow". |
| `GroupHeaderCell.Create` | `text` (string?); `isHeader` (bool) | Control | A vertically centred TextBlock (item) or a Border-wrapped one (header); both call `MarkRow` when attached. |
| `GroupHeaderCell.MarkRow` | `cell` (Visual); `isHeader` | void | Walks the ancestors: sets `ClipToBounds = !isHeader` on `TreeDataGridCell`s, sets/clears `GroupHeaderRow` on the first `TreeDataGridRow` and stops. |

### ListShortcuts.cs

`Controls/ListShortcuts.cs` · 175 lines

Attached-property behaviour (`ListShortcuts : AvaloniaObject`, private ctor) giving every list page the same keys: Ctrl/Cmd+N add, F2 edit, Delete delete, F5 reload, Enter or double-click on a row open, Ctrl/Cmd+F focus the filter box. Attach commands (and `FilterBox`) to the panel or list; the first time any is set, a tunnelling KeyDown and a DoubleTapped handler are installed once (flag `IsHooked`). Commands run only when `CanExecute(null)`. A closer control that sets the same shortcut wins for that shortcut. Editing keys (F2, Delete, Enter) are left alone on a focused `TextBox`, `Button`, `ToggleButton` (check box, radio button) or `ComboBox`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Attached properties | - | - | `AddCommand`, `EditCommand`, `DeleteCommand`, `ReloadCommand`, `OpenCommand` (ICommand?), `FilterBox` (Control?), private `IsHooked`; with Get/Set accessor pairs. |
| Static ctor | - | - | Calls `Hook` when any of the six public properties changes. |
| `ListShortcuts.Hook` | `owner` | void | Once per control, adds the tunnel KeyDown and bubble DoubleTapped handlers. |
| `ListShortcuts.OnKeyDown` / `OnDoubleTapped` | `sender`, `e` | void | Skip handled events; call `HandleKey` / `HandleDoubleTap` and mark handled when something ran. |
| `ListShortcuts.HandleKey` | `owner`; `key`; `modifiers`; `source` (Visual?) | bool | Ctrl/Cmd+F focuses (and selects all in) an enabled visible filter box unless a closer control sets its own; Ctrl/Cmd+N and F5 pick Add/Reload; F2/Delete/Enter pick Edit/Delete/Open when no modifier and the source is not inside a TextBox, Button, ToggleButton or ComboBox (`TakesEditingKeys`); runs the chosen command unless a closer control sets the same shortcut. |
| `ListShortcuts.HandleDoubleTap` | `owner`; `source` | bool | Runs the open command when no closer control sets it and the tap was on a row. |
| `ListShortcuts.IsOnRow` | `source`; `owner` | bool | True when the source is under a `TreeDataGridRow` or `ListBoxItem` of the owner and not under a Button, ToggleButton or TextBox first. |
| `ListShortcuts.IsSetCloser` | `shortcut` (AvaloniaProperty); `owner`; `source` | bool | True when a control between source and owner has a non-null value of that property. |
| `ListShortcuts.TakesEditingKeys` | `source`; `owner` | bool | True when the source is, or is inside, a TextBox, Button, ToggleButton or ComboBox between it and the owner (those controls keep Enter, Delete and F2). |
| `ListShortcuts.Run` | `command` | bool | Executes with a null parameter when it exists and can execute. |

### LoadErrorBanner.axaml

`Controls/LoadErrorBanner.axaml` · 26 lines

A `UserControl` (data type `LoadState`) placed as `<controls:LoadErrorBanner DataContext="{Binding Loading}" />`. Shows nothing until a load fails: then a warning callout (margin `SectionGap`) with the error text on the left (wrapped, body style) and an outline Retry button on the right.

| Region / control | Bound to | Purpose |
|---|---|---|
| Callout `Border` (Callout Warning) | `HasError` (visibility) | Banner frame, visible only while the load failed. |
| Message `TextBlock` | `Error` | What went wrong. |
| Retry `Button` | `RetryCommand` | Re-runs the failed load. |

### LoadErrorBanner.axaml.cs

`Controls/LoadErrorBanner.axaml.cs` · 12 lines

Code-behind of `LoadErrorBanner`: only the constructor.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LoadErrorBanner()` ctor | - | - | `InitializeComponent()`. |

### MathBlock.cs

`Controls/MathBlock.cs` · 152 lines

`MathBlock : Control` (sealed) shows a formula (Typst-like formula language) typeset as maths through `FormulaTypesetter.TypesetOrRaw` and `MathRenderer`. Unparsable formulas show as raw text in the error colour; measuring and rendering never throw. Colours come from the `Formula*Color` theme brushes, or the black print palette when `UseColors` is false. The typeset tree is cached and rebuilt when the formula, symbols or substitution flag change.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MathBlock` (class) | - | - | Formula typesetting control. |
| Styled properties | - | - | `Formula` (string?), `Symbols` (IFormulaSymbols?), `SubstituteValues` (show values instead of symbols), `FontSize` (14), `UseColors` (true). |
| `MathBlock()` ctor / static ctor | - | - | Redraw on theme-variant change; formula/symbols/substitute/font size affect measure and render. |
| `MathBlock.RenderedNode` | - | `MathNode` | Cached typeset tree (built lazily). |
| `MathBlock.OnPropertyChanged` | `change` | void | Clears the cached tree when Formula, Symbols or SubstituteValues change. |
| `MathBlock.OnAttachedToVisualTree` / `OnDetachedFromVisualTree` | `e` | void | Redraw on `ThemeService.Changed` while attached (a theme that keeps the variant). |
| `MathBlock.MeasureOverride` | `availableSize` | Size | `MathRenderer.Measure(tree, FontSize)`; zero size on any exception. |
| `MathBlock.Render` | `context` | void | Draws the tree at the origin; on exception draws the raw text. |
| `MathBlock.DrawRaw` | `context`; `palette` | void | Raw formula in the error colour (invariant culture), swallowing all exceptions. |
| `MathBlock.Palette` | - | `MathPalette` | Print palette, or a palette built from the six theme brushes with print fallbacks. |
| `MathBlock.FindBrush` | `key`; `fallback` | IBrush | Brush resource for the current theme variant or the fallback. |

### MathRenderer.cs

`Controls/MathRenderer.cs` · 661 lines

Draws the formula typesetter's `MathNode` tree (text, row, fraction, scripts, radical, bracket, overline, big operator, cases) with Avalonia `DrawingContext` and `FormattedText`. Layout is two-pass: `Layout`/`Compute` produce a `Box` (width, ascent, descent) per node and font size, cached per node instance in a `ConditionalWeakTable` (keyed by node reference, then by size); `Paint*` methods walk the tree again and draw relative to a baseline. A measured box carries a 1 px margin. All sizes are device-independent pixels. `RenderPng` rasterises a tree in print colours for PDF reports and must run on the UI thread. Declares `MathPalette` (brushes per `MathHue`) and the static `MathRenderer`. No persistence.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MathPalette` (sealed class) | - | - | One required brush per hue: Foreground, Input, Test, Unit, Const, Error. |
| `MathPalette.Print` | - | `MathPalette` - static, all black except Error (0xFFC0393C) | Palette used for printouts and PDFs. |
| `MathPalette.For` | `hue` (MathHue) | `IBrush` - brush for that hue | Switch over Input/Test/Unit/Const/Error; anything else returns Foreground. |
| `MathRenderer` (static class) | - | - | Layout and painting of math trees; holds spacing constants, the two typefaces (regular, italic) and the layout cache. |
| `MathRenderer.Measure` | `node` (MathNode) - tree; `fontSize` (double) - requested size | `Size` - ceil(width+2px), ceil(height+2px) | Lays out at the clamped font size. Null node or any exception returns `Size(0,0)`; never throws. |
| `MathRenderer.Draw` | `ctx` (DrawingContext); `node`; `origin` (Point) - top-left of the measured box; `fontSize`; `palette` (MathPalette) | void | Null-checks arguments (throws ArgumentNullException), lays out, then paints with baseline at origin.Y + margin + ascent. Callers catch exceptions. |
| `MathRenderer.RenderPng` | `node`; `fontSize`; `scale` (double, default 3) - pixels per DIP | `byte[]` - PNG | Verifies UI thread (throws InvalidOperationException otherwise). Bad scale becomes 1. Renders into a `RenderTargetBitmap` (min 1x1 px) filled white with the Print palette; a draw exception leaves the image blank; saves PNG with optimal compression. |
| `MathRenderer.Clamp` | `fontSize` (double) | double | 14 for NaN/infinite/<=0, otherwise at least MinSize (4). |
| `MathRenderer.Scaled` | `size`, `factor` (double) | double | size*factor, floored at MinSize. |
| `MathRenderer.Layout` | `node`; `size` (double) | `Box` | Looks up the per-node cache (under a lock), otherwise calls `Compute` and stores the result. |
| `MathRenderer.Compute` | `node`; `size` | `Box` | Type switch to the per-node box function; unknown node is a zero box. |
| `MathRenderer.Text` | `text`; `style` (MathStyle); `size`; `brush` (IBrush?) | `FormattedText` | Builds invariant-culture left-to-right FormattedText in the italic or regular typeface. |
| `MathRenderer.TextMetrics` | `text`; `style`; `size` | `Box` | Width including trailing whitespace, ascent = baseline, descent = height - baseline. |
| `MathRenderer.OperatorSpace` | `item` (MathNode); `index` (int) - position in row; `size` | double | Extra space on each side of a single-character Operator text: relation space (0.28 em) for `=≠<≤>≥`, binary space (0.22 em) for `+−-×·∧∨`; none at index 0 or for other items. |
| `MathRenderer.RowBox` | `row`; `size` | `Box` | Sums widths (plus operator spacing), maxima of ascent and descent. |
| `MathRenderer.FractionBox` | `f` (MathFraction); `size` | `Box` | Numerator/denominator at 0.8 size, centred on the maths axis (0.35 em) with a 1 px bar and gap; width = wider part + padding. |
| `MathRenderer.FractionGapFor` | `size` | double | Bar-to-content gap, never below 2 px. |
| `MathRenderer.ScriptsMetrics` | `s` (MathScripts); `size` | `ScriptsLayout` (base/sub/sup boxes, shifts, script X) | Scripts at 0.7 size; non-text bases raise/lower shifts to clear the base; when both scripts exist, enforces a minimum separation by pushing the subscript down. |
| `MathRenderer.ScriptsBox` | `s`; `size` | `Box` | Width = base + gap + wider script; ascent/descent extended by the shifted scripts. |
| `MathRenderer.RadicalMetrics` | `r` (MathRadical); `size` | `RadicalLayout` | Radicand box, sign width 0.6 em, overbar top, foot below baseline, optional index placed at the sign's tick with a lead-in if wider than half the sign. |
| `MathRenderer.BracketMetrics` | `b` (MathBracket); `size` | `BracketLayout` | Measures open/close glyphs and a "(" reference. If the content is about one line (height <= 1.35x glyph, ascent <= 1.25x) uses glyph brackets; otherwise a stretched layout symmetric about the axis with 0.4 em wide brackets (0 if empty string). |
| `MathRenderer.OverlineBox` | `o` (MathOverline); `size` | `Box` | Inner box with ascent raised by gap + bar + clearance. |
| `MathRenderer.BigOperatorMetrics` | `o` (MathBigOperator); `size` | `BigOperatorLayout` | Symbol at 1.6x size with ink centred on the axis, limits above/below at 0.7 size, body at right after a gap; computes column width, ascent, descent. |
| `MathRenderer.CasesMetrics` | `c` (MathCases); `size` | `CasesLayout` | Lays out each row's value and optional condition; column widths are the maxima; total height includes row gaps (min 1 em); box centred on the axis. |
| `MathRenderer.Rule` | `brush`; `thickness` | `IPen` | Round-cap round-join pen. |
| `MathRenderer.Stroke` | `size` | double | Rule thickness: max(1, 0.07*size). |
| `MathRenderer.Polyline` | `ctx`; `pen`; `points` (params Point[]) | void | Draws an open stream geometry through the points (needs at least one point). |
| `MathRenderer.Paint` | `ctx`; `node`; `x`, `baseline` (double); `size`; `p` (MathPalette) | void | Type switch that draws a node; for rows advances x by item width plus operator space each side. |
| `MathRenderer.PaintText` | `ctx`; `text`; `style`; `brush`; `x`; `baseline`; `size` | void | Draws the text so its baseline lies on `baseline`; empty text skipped. |
| `MathRenderer.PaintFraction` | `ctx`; `f`; `x`; `baseline`; `size`; `p` | void | Bar rectangle in Foreground, numerator and denominator centred above/below. |
| `MathRenderer.PaintScripts` | `ctx`; `s`; `x`; `baseline`; `size`; `p` | void | Base, then superscript raised and subscript lowered at ScriptX. |
| `MathRenderer.PaintRadical` | `ctx`; `r`; `x`; `baseline`; `size`; `p` | void | Draws the sign polyline, the overbar, the optional index and the radicand. |
| `MathRenderer.PaintBracket` | `ctx`; `b`; `x`; `baseline`; `size`; `p` | void | Glyph brackets as text or stretched brackets via `PaintStretched`, with the inner content between. |
| `MathRenderer.PaintStretched` | `ctx`; `bracket` (string); `x`; `width`; `top`; `bottom`; `size`; `p`; `opening` (bool) | void | Draws ( ) as a cubic Bezier, \| and ‖ as a single vertical line, [ ] floor and ceiling as polylines, { } via `Brace`, and any other string as a centred glyph. |
| `MathRenderer.Brace` | `ctx`; `pen`; `left`, `right`, `top`, `bottom` (double); `opening` (bool) | void | Curly brace as a seven-point polyline pointing left (opening) or right. |
| `MathRenderer.PaintOverline` | `ctx`; `o`; `x`; `baseline`; `size`; `p` | void | Fills a bar above the inner box and paints the inner content. |
| `MathRenderer.PaintBigOperator` | `ctx`; `o`; `x`; `baseline`; `size`; `p` | void | Draws the symbol glyph, centred limits above/below, then the body. |
| `MathRenderer.PaintCases` | `ctx`; `c`; `x`; `baseline`; `size`; `p` | void | Left brace, then each row's value and condition in two aligned columns on a common row baseline. |
| `Box`, `SizeCache`, `ScriptsLayout`, `RadicalLayout`, `BracketLayout`, `BigOperatorLayout`, `CasesLayout` | - | - | Private records/classes holding layout results (and the per-node dictionary of Boxes by size). |

### MiddleDragPan.cs

`Controls/MiddleDragPan.cs` · 70 lines

Static helper that lets a `ScrollViewer` be panned by holding the middle mouse button and dragging. Used by `DocumentViewerView` and `ReportPreviewPane`. Handlers are attached once and never removed; state is a captured `last` point.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MiddleDragPan` (static class) | - | - | Holder for the attach and pan maths. |
| `MiddleDragPan.Attach` | `scroll` (ScrollViewer) | void | Adds tunnelled PointerPressed (middle button: records position, captures pointer, SizeAll cursor, handles event), PointerMoved (if middle still down, sets Offset via `Pan`; if not, stops), PointerReleased (middle: stops) and a PointerCaptureLost handler. |
| `MiddleDragPan.Attach` / `Stop` (local) | `pointer` (IPointer?) | void | Clears the drag state and cursor and releases the capture if the scroll viewer holds it. |
| `MiddleDragPan.Pan` | `offset` (Vector); `drag` (Vector) - pointer movement; `extent`, `viewport` (Size) | `Vector` - new offset | offset minus drag, clamped to 0..(extent - viewport) per axis. Internal, unit tested. |

### NodeSlider.cs

`Controls/NodeSlider.cs` · 59 lines

A `Slider` subclass for Pipeline canvas nodes that keeps a numeric field held as text in sync. Uses the stock Slider template (`StyleKeyOverride`). Presentation only; the field validates range.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `NodeSlider` (sealed class : Slider) | - | - | Slider bound two-way to a text field. |
| `NodeSlider` ctor | - | - | Adds the `NodeSlider` style class and turns on snap-to-tick. |
| `NodeSlider.StyleKeyOverride` | - | `Type` - Slider | Makes the Slider style apply. |
| `NodeSlider.Text` / `TextProperty` | string? | - | Styled property, default two-way binding: the field's text as an invariant number. |
| `NodeSlider.OnPropertyChanged` | `change` (AvaloniaPropertyChangedEventArgs) | void | Re-entrancy guarded by `_syncing`. Text changed: parses invariant, finite value and sets Value clamped to Minimum..Maximum (unparsable text leaves Value). Value changed once initialised: writes Text as invariant "0.###". |

### NotebookCell.cs

`Controls/NotebookCell.cs` · 100 lines

A `StackPanel` for one numbered cell of the Simulation Notebook: a divider, then a heading grid with the number in the gutter and a column holding the upper-cased kind and a title that is an accessible heading (level 2), then the cell content from markup. Used in `NotebookWorkspaceView.axaml`. Spacing is bound to the `SpaceMd` resource.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `NotebookCell` (sealed class : StackPanel) | - | - | The cell container. |
| `NotebookCell` ctor | - | - | Binds Spacing to the resource, builds divider and heading grid, sets heading level, fills in text. |
| `NotebookCell.OnPropertyChanged` | `change` | void | Number/Kind/Title changes call `UpdateHeading`; ShowsHeading toggles visibility of divider and heading grid. |
| `NotebookCell.UpdateHeading` | - | void | Sets the number, upper-invariant kind and title text, and the automation name "number kind title" (blank parts skipped). |
| State properties | - | - | `Number`, `Kind`, `Title` (strings), `ShowsHeading` (bool, default true), `Heading` (the title TextBlock), constants `HeadingLevel` = 2 and `SpacingKey` = "SpaceMd". |

### OverlayPalette.cs

`Controls/OverlayPalette.cs` · 75 lines

Internal static class of shared brushes and pens for everything the DICOM image canvas draws over an image (measurements, selection, labels, scale bar, pane borders, drop-target wash, black-out editor). The values are theme-independent and each has a dark under-stroke or label box so it reads on black and bright areas. Colours for measurement and selection come from `OverlayColors` (Services.Imaging). All members are static readonly fields initialised once; no logic.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `OverlayPalette` (internal static class) | - | - | Holder of static brushes and pens. |
| Brush fields | - | `IBrush` | `Viewport`, `BlackoutFill` (black), `CornerText` (white), `HintText` (light grey), `ErrorText` (salmon), `LabelBackground` (black 69 %), `Dimmer` (black 63 %), `LabelText` (white), `LabelDimText` (white 80 %), `MeasurementAccent`, `SelectionAccent`, `DropTargetWash` (green 20 %). |
| Pen fields | - | `IPen` | `Measurement` 1.5 px, `Selection` 2 px, `MeasurementUnderStroke` 3 px, `SelectionUnderStroke` 4 px, `MeasurementDashed`, `SelectionDashed` (4,3 dash), `ScaleBar` 1.5 px white, `ScaleBarUnderStroke` 3.5 px, `LeaderUnderStroke` 2.5 px, `ActivePaneBorder` and `DropTargetBorder` (both 2 px green 4ADE80), `BlackoutOutline` (dashed salmon 1.5 px). |

### QcDayHeader.cs

`Controls/QcDayHeader.cs` · 87 lines

A `QcCanvas` that draws the column headings above the QC page's day grid on the same column grid as `QcDayStrip`: a week title for every 7 days (from `QcDayGrid.WeekTitle`, trimmed to one line) and under it each day's two-letter weekday and day number. Today is in the accent colour and weekend columns are shaded; a vertical rule separates weeks and a line closes the bottom. Input: `Days` (Monday-first list) and `Today`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `QcDayHeader` (sealed class : QcCanvas) | - | - | Header canvas. Static ctor registers Days/Today as render-affecting and Days as measure-affecting. |
| State properties | - | - | `Days` (IReadOnlyList<DateTime>?) the grid's days; `Today` (DateTime?) day shown in accent. |
| `QcDayHeader.LineHeight` | `size` (double) | double | Height of a line of text at that size, measured by formatting "Mo". |
| `QcDayHeader.TitleHeight` | - | double | Height of the week-title band: caption line plus MarkSize/3. |
| `QcDayHeader.MeasureOverride` | `availableSize` (Size) - ignored | `Size` | Width = day count x CellWidth; height = title band + caption line + small line + MarkSize/3. |
| `QcDayHeader.Render` | `context` (DrawingContext) | void | Returns if no days. For each day: weekend shading below the title band; at every 7th index a week rule (not at 0) and a centred, ellipsised week title spanning the 7 columns; weekday abbreviation (first 2 characters of current-culture "ddd") and bold day number, accent if the day equals Today (default `DateTime.Today`); finally a bottom border line. |

### QcDayStrip.cs

`Controls/QcDayStrip.cs` · 205 lines

A focusable `QcCanvas` that draws and handles all day cells of one check's row on the QC page: a QC mark per day (or one wide cell per week for weekly checks with a caption), weekend shading, week rules, an outline on today's column, a ring on the selected record's mark and a dashed keyboard-focus rectangle. Clicking or Left/Right/Home/End picks a cell and runs `SelectCommand` with the `QcDayCell`; the tooltip and accessible name show the cell's text. Cells come from `QcDayGrid.Cells`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `QcDayStrip` (sealed class : QcCanvas) | - | - | Row canvas; static ctor makes it focusable and registers Cells/Today/SelectedDay as render-affecting, Cells as measure-affecting. |
| State properties | - | - | `Cells` (IReadOnlyList<QcDayCell>?), `Today` (DateTime?), `SelectedDay` (DateTime?), `SelectCommand` (ICommand?). |
| `QcDayStrip.DayCount` | - | int | Max of Column+Span over cells (0 when none); LINQ per call. |
| `QcDayStrip.CellAt` | `x` (double) - pixels from left | int - cell index or -1 | Column = floor(x / CellWidth); linear search for the cell whose column span covers it. |
| `QcDayStrip.Pick` | `index` (int) | void | Ignores out-of-range indices and Future cells. Sets the keyboard focus index, tooltip and accessible name to the cell's text, runs SelectCommand if it can execute with the cell, repaints. |
| `QcDayStrip.OnPropertyChanged` | `change` | void | Resets the focus index to -1 when Cells changes. |
| `QcDayStrip.MeasureOverride` | `availableSize` | `Size` | DayCount x CellWidth by one CellWidth. |
| `QcDayStrip.OnPointerMoved` | `e` (PointerEventArgs) | void | Sets the tooltip to the hovered non-Future cell's text, or null. |
| `QcDayStrip.OnPointerPressed` | `e` (PointerPressedEventArgs) | void | Left button on a cell: focuses the control (pointer navigation), picks the cell, handles the event. |
| `QcDayStrip` ctor | - | - | Wires GotFocus to `OnFocusIn` and LostFocus to repaint. |
| `QcDayStrip.OnFocusIn` | - | void | If no focus cell, starts on the selected record's cell, else the last non-Future cell; sets the accessible name; repaints. |
| `QcDayStrip.OnKeyDown` | `e` (KeyEventArgs) | void | Unmodified Left/Right (clamped to 0..last non-Future), Home, End pick the target cell and mark the key handled; other keys ignored. |
| `QcDayStrip.Render` | `context` | void | Draws weekend shading (single-day cells), week separators (column % 7 = 0), today outline, each cell's mark via `QcMarks.Draw` with optional one-line ellipsised caption (lead colour with a record, muted without), selected-record ring and the dashed focus box when focused. |

### QcMarks.cs

`Controls/QcMarks.cs` · 190 lines

Holds the QC drawing palette and three types: `QcPalette` (brushes and sizes read from theme tokens), `QcCanvas` (abstract base control that caches a palette and repaints on theme change), `QcMarks` (draws the status marks) and `QcMarkIcon` (one mark as a control, for the legend). Each mark has its own icon, so colour is not the only cue. Missing tokens fall back to grey or fixed sizes.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `QcPalette` (sealed class) | - | - | Required brushes (PassFill/Ink, FailFill/Ink, RecordedFill/Ink, Missed, Due, NoRecord, Focus, Accent, AccentSoft, Weekend, Line, Text, Lead, Muted, Limit, LimitBand, Card) and sizes CellWidth, MarkSize, Caption, Small. |
| `QcPalette.FromTheme` | `host` (Control) | `QcPalette` | Looks up each token with `TryFindResource` in the host's actual theme variant (brush or Gray; double > 0 or the fallback 44 / 26 / 16 / 17). |
| `QcCanvas` (abstract class : Control) | - | - | Base for the QC drawn controls. |
| `QcCanvas` ctor | - | - | Hooks ActualThemeVariantChanged to `OnThemeChanged`. |
| `QcCanvas.Palette` | - | `QcPalette` | Lazily built per instance and kept until the theme changes. |
| `QcCanvas.Face` | `semibold` (bool) | `Typeface` | Default font family, semibold or normal weight. |
| `QcCanvas.Text` | `text`; `size` (double); `brush`; `semibold` (bool) | `FormattedText` | Current-culture left-to-right formatted text. |
| `QcCanvas.OnThemeChanged` | - | void | Drops the palette and invalidates measure and visual. |
| `QcCanvas.OnAttachedToVisualTree` | `e` | void | Subscribes to static `ThemeService.Changed` and refreshes. |
| `QcCanvas.OnDetachedFromVisualTree` | `e` | void | Unsubscribes from `ThemeService.Changed`. |
| `QcMarks` (static class) | - | - | Mark drawing. |
| `QcMarks.Draw` | `context`; `box` (Rect) - square to fill; `mark` (QcMark); `palette` | void | Future draws nothing. Pass: filled rounded square with a tick. Fail: filled square with an exclamation. Recorded: filled square with a dot. Missed: outlined square with a cross. Due: dashed outline with a clock. NoRecord: a short dash. Local `P` maps fractions to points; `Ink` makes a round-capped pen. |
| `QcMarks.DrawPolyline` | `context`; `pen`; `points` (params Point[]) | void | Draws consecutive line segments. |
| `QcMarkIcon` (sealed class : QcCanvas) | - | - | A single mark as a control; `Mark` (QcMark) property affects render. |
| `QcMarkIcon.MeasureOverride` | `availableSize` | `Size` | MarkSize square. |
| `QcMarkIcon.Render` | `context` | void | Draws the mark centred in the bounds at MarkSize. |

### QcTrendChart.cs

`Controls/QcTrendChart.cs` · 148 lines

A `QcCanvas` that draws the trend of one QC check: the last up to 30 values as a line over dates with three labelled value ticks and grid lines, dashed limit lines with the band between them shaded, failed values as larger points with their value, a line on the selected day and first/last date under the plot. Geometry comes from the pure `QcTrend` class; the control only draws and keeps the last layout (`LastLayout`) for hover hit testing.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `QcTrendChart` (sealed class : QcCanvas) | - | - | Chart canvas; static ctor registers all four properties as render-affecting. |
| State properties | - | - | `Records` (IReadOnlyList<QcRecord>?), `LowLimit`, `HighLimit` (double?), `SelectedDay` (DateTime?). |
| `QcTrendChart.LastLayout` | - | `QcTrendLayout?` | Layout from the last render; null before first render or with nothing to plot. |
| `QcTrendChart.OnPointerMoved` | `e` | void | Finds the plotted point nearest to the pointer within MarkSize (Manhattan distance) and sets the tooltip to "date · value · status", else null. |
| `QcTrendChart.Render` | `context` | void | Clears the layout; `QcTrend.Points` and `QcTrend.Scale` choose data and range (returns if none); reserves an area for tick labels and date row; `QcTrend.Layout`; draws band, grid lines with tick text, dashed limit lines with labels, selected-day line, polyline of points, then each point (accent dot or ringed fail dot with its value), then first and last date text. |

### ReadoutStepper.axaml

`Controls/ReadoutStepper.axaml` · 53 lines

Layout of the Instrument console's labelled spin control (`ReadoutStepper`): a framed `Border` (transparent border that turns the focus-ring colour when the control or a child has keyboard focus) containing a 2-column, 3-row grid. Row 0 is the label; row 1 holds the large readout (plain text and unit, or a ghost button with a chevron when the stepper has a flyout) on the left and the minus/plus buttons on the right; row 2 is an optional muted detail line. The control itself is focusable; the buttons are out of the Tab order.

| Region / control | Bound to | Purpose |
|---|---|---|
| `Frame` (Border) | style `:focus-within` sets BorderBrush to FocusRingColor | Focus ring around the whole stepper. |
| `LabelBlock` | set in code (`Label`) | The value's name, GroupLabel style. |
| `ReadoutPlain` with `ReadoutValue`, `ReadoutUnit` | set in code (`DisplayText`, `Unit`) | Plain readout used when there is no flyout. |
| `ReadoutButton` with `ButtonValue`, `ButtonUnit`, chevron | code; `Flyout` set from `ReadoutFlyout` | Same readout as a ghost button that opens the flyout (kernel picker); hidden by default. |
| `StepButtons` with `DecreaseButton`, `IncreaseButton` | Click handlers in code-behind | Mouse minus/plus; hidden when the stepper cannot step. |
| `DetailBlock` | set in code (`Detail`) | Muted hint line, visible only when there is text. |

### ReadoutStepper.axaml.cs

`Controls/ReadoutStepper.axaml.cs` · 237 lines

Code-behind of the readout stepper, a `UserControl` that holds no state of its own: `Value` is bound two-way (usually through the `NumberText` converter) to a set-up text field of the shared Set-up view model. Arrow keys step by `SmallChange`, Page Up/Down by `LargeChange` (10 small steps when NaN), Home/End jump to the range ends, Enter/Space open the flyout. It also exposes a screen-reader peer (spinner with a range) and the static converter between text and number. Declares `ReadoutStepper` and the internal `ReadoutStepperAutomationPeer`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReadoutStepper` (sealed partial class : UserControl) | - | - | The stepper control. |
| `ReadoutStepper` ctor | - | - | Initialises components, hooks the two buttons to `StepBy(-SmallChange)` / `StepBy(SmallChange)` and calls `Refresh`. |
| State properties | - | - | Styled: `Label`, `Unit`, `Value` (double, default NaN, two-way), `Minimum` (0), `Maximum` (1), `SmallChange` (1), `LargeChange` (NaN), `ValueText` (readout override), `Detail`, `IsReadOnly`, `ShowsStepButtons` (true), `ReadoutFlyout` (FlyoutBase?). Constants `DefaultLargeChangeFactor` = 10, `RoundingDigits` = 6, `NoValueText` = em dash. |
| `ReadoutStepper.EffectiveLargeChange` | - | double | LargeChange, or SmallChange x 10 when NaN. |
| `ReadoutStepper.CanStep` | - | bool | Not read-only and step buttons enabled. |
| `ReadoutStepper.DisplayText` | - | string | ValueText if set, else the em dash for NaN, else Value formatted "0.###" in the current culture. |
| `ReadoutStepper.AccessibleText` | - | string | "Label: value unit" with ", detail" appended; omits empty parts. |
| `ReadoutStepper.StepBy` | `delta` (double) | bool - true if the value changed | No-op when `CanStep` is false. Steps from Minimum when Value is NaN, rounds to 6 decimals, clamps to Minimum..Maximum, assigns Value only if different. |
| `ReadoutStepper.GoTo` | `end` (double) | void | Sets Value to the given end of the range when it can step and differs. |
| `ReadoutStepper.OpenFlyout` | - | bool - true when a flyout exists | Shows the ReadoutFlyout anchored at the readout button. |
| `ReadoutStepper.OnKeyDown` | `e` (KeyEventArgs) | void | Unmodified keys only: Up/Right step up, Down/Left step down, PageUp/PageDown large steps, Home/End go to ends, Enter/Space open the flyout (key left unhandled when there is none); all consumed keys are marked handled. A read-only stepper leaves the arrow, Page, Home and End keys unhandled so the parent can scroll (A03-14); Enter/Space still open a flyout. |
| `ReadoutStepper.OnPropertyChanged` | `change` | void | Copies ReadoutFlyout to the button's Flyout; refreshes the visuals for label, unit, value, text, detail, read-only, step-button and flyout changes; on Value change raises a RangeValue changed event on the automation peer if one exists. |
| `ReadoutStepper.Refresh` | - | void | Writes text to the label, readout (plain and button copies), unit, detail; shows plain readout or button, step buttons and detail line; sets accessible names and tooltips for the buttons, readout button and the control. |
| `ReadoutStepper.OnCreateAutomationPeer` | - | `AutomationPeer` | Creates `ReadoutStepperAutomationPeer`. |
| `ReadoutStepper.NumberText` | - | `IValueConverter` - static | Text to number (trim, invariant culture, NaN if not a finite number); number to text ("0.###" invariant, null when not finite). |
| `ReadoutStepperAutomationPeer` (internal sealed, IRangeValueProvider) | `owner` (ReadoutStepper) | - | Reports the control as a Spinner. |
| `ReadoutStepperAutomationPeer.GetAutomationControlTypeCore` | - | `AutomationControlType` | Spinner. |
| `ReadoutStepperAutomationPeer` range properties | - | - | `IsReadOnly` (= not CanStep), `Minimum`, `Maximum`, `Value`, `LargeChange`, `SmallChange` read from the stepper. |
| `ReadoutStepperAutomationPeer.SetValue` | `value` (double) | void | Ignored when it cannot step; otherwise clamps to range and assigns `Value`. |
| `ReadoutStepperAutomationPeer.RaiseValueChanged` | `oldValue`, `newValue` (double) | void | Raises the UIA RangeValue.Value property-changed event. |

### RibbonGroup.cs

`Controls/RibbonGroup.cs` · 13 lines

An empty `HeaderedContentControl` subclass that marks a titled group of the DICOM Viewer's ribbon; its look (centred content over a Hint-style header, divider after each group but the last) comes from the `controls|RibbonGroup` template in `Styles/DesktopControls.axaml`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RibbonGroup` (class : HeaderedContentControl) | - | - | Type used by `ViewerRibbonTabs.axaml` to get the group template; no members of its own. |

### SentenceEditor.cs

`Controls/SentenceEditor.cs` · 226 lines

A `Control` that shows a sentence with editable tokens for the Simulation Notebook's teaching set-up. `Sentence` is split on spaces; each `{key}` placeholder is replaced by the `SentenceToken` with that key (a token is placed at most once; unknown or repeated keys stay as text); words and tokens flow in a `WrapPanel`, with errors listed below in a `StackPanel`. It keeps the screen-reader names of every token editor in step ("label: value. whole sentence") and applies `IsReadOnly` to the editors. Holds no state of its own; the tokens' editors are bound to the shared Set-up view model.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SentenceEditor` (sealed partial class : Control) | - | - | The sentence control; `Tokens` is the content collection. |
| `SentenceEditor` ctor | - | - | Builds root stack, wrap line and error stack with spacing bound to theme tokens (`SpaceXs`, `SpaceSm`), adds them as logical/visual children, subscribes to Tokens changes. |
| State properties | - | - | `Sentence` (string?), `IsReadOnly` (bool), `Tokens` (AvaloniaList<SentenceToken>, [Content]), `SentenceText` (direct read-only: the sentence with each token's value), `ErrorTexts` (messages under the sentence), constants `WordSpacingKey`, `LineSpacingKey`. |
| `SentenceEditor.EditorName` | `label` (string?); `value` (string); `sentence` (string) | string | "label: value. sentence", or "value. sentence" when the label is blank. |
| `SentenceEditor.MeasureOverride` / `ArrangeOverride` | `availableSize` / `finalSize` | `Size` | Delegate to the root stack panel. |
| `SentenceEditor.OnPropertyChanged` | `change` | void | Sentence change triggers `Rebuild`; IsReadOnly change triggers `Refresh`. |
| `SentenceEditor.OnTokensChanged` | `sender`; `e` (NotifyCollectionChangedEventArgs) | void | Unsubscribes Changed/KeyChanged from removed tokens, subscribes to added ones, then rebuilds. |
| `SentenceEditor.OnTokenChanged` | `sender`; `e` | void | A token's value/label/error/content changed: `Refresh`. |
| `SentenceEditor.OnTokenKeyChanged` | `sender`; `e` | void | A token's key changed: `Rebuild`. |
| `SentenceEditor.Placeholder` | - | `Regex` (generated) | Matches `{word}` placeholders. |
| `SentenceEditor.Rebuild` | - | void | Clears chunks and the line, maps token keys (first token wins), splits the sentence into words, builds the parts of each word (a single part goes straight into the wrap panel; several go into a horizontal chunk panel so punctuation sticks to the token), then `Refresh`. |
| `SentenceEditor.Parse` | `word` (string); `byKey` (Dictionary); `placed` (HashSet<SentenceToken>) | `List<object>` - strings and tokens | Splits a word around placeholders; a token is used only the first time, otherwise the placeholder text is kept. |
| `SentenceEditor.Part` | `part` (object) | `Control` | Returns the token (vertically centred) or a new TextBlock for text. |
| `SentenceEditor.Refresh` | - | void | Recomputes `SentenceText` and the control's accessible name; clears and refills the error list; for each placed token sets text box read-only or choice hit-testability from `IsReadOnly`, and each editor's accessible name and help text (error message); adds "label: error" text blocks. |
| `SentenceEditor.Editors` | `token` (SentenceToken) | `IEnumerable<(Control Editor, string Value)>` | The focusable content itself, or its focusable ContentControl descendants (segmented choices) each with its own text as value. |

### SentenceToken.cs

`Controls/SentenceToken.cs` · 105 lines

A `ContentControl` that is one editable slot of a `SentenceEditor`. Its content is the editor (text box, combo box, check box or segmented choice); `Value` is the value as the sentence should read it, `Key` the placeholder name, `Label` the accessible label, `Error` a message to show under the sentence. It raises internal events so the parent re-reads or re-lays out. Uses the plain ContentControl style.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SentenceToken` (sealed class : ContentControl) | - | - | One token. |
| State properties | - | - | Styled: `Key`, `Label`, `Value` (object?), `OnText`, `OffText`, `Error`. |
| `SentenceToken.ValueText` | - | string | bool becomes OnText/OffText (else "True"/"False"); other IFormattable values use the current culture; other objects `ToString()`; null is empty. |
| `SentenceToken.HasError` | - | bool | `Error` is not blank. |
| `SentenceToken.Changed` / `KeyChanged` | - | internal events | Fired from `OnPropertyChanged`. |
| `SentenceToken.StyleKeyOverride` | - | `Type` | ContentControl. |
| `SentenceToken.OnPropertyChanged` | `change` | void | Key change raises KeyChanged; Value, OnText, OffText, Label, Error or Content change raises Changed. |

### SeriesDrag.cs

`Controls/SeriesDrag.cs` · 24 lines

Static helper defining the in-process drag-and-drop format used when an imported series is dragged from the viewer's series list to a pane.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SeriesDrag` (static class) | - | - | Format owner. |
| `SeriesDrag.Format` | - | `DataFormat<ImportedSeriesItem>` | In-process format "olympus.imported-series". |
| `SeriesDrag.Create` | `item` (ImportedSeriesItem) | `DataTransfer` | Packs the item itself into a transfer. |
| `SeriesDrag.TryGet` | `data` (IDataTransfer) | `ImportedSeriesItem?` | The dragged series, or null for other data (e.g. a file drop). |

### SeriesPicker.axaml

`Controls/SeriesPicker.axaml` · 79 lines

The viewer ribbon's series picker (DataContext `DicomViewerViewModel`): a 260x48 outline button showing the active pane's series thumbnail, title and detail (or "No series loaded") with a chevron. Its flyout is a 380-wide dropdown holding one virtualised `ListBox` over `PickerRows`, with two data templates: series rows (accent edge when the row is the active pane's series, the series row template, and a chevron button that expands/collapses the series) and slice rows (check icon when the slice is the active pane's current slice, and the slice label).

| Region / control | Bound to | Purpose |
|---|---|---|
| `PickerButton` | `ActiveSeriesItem.Thumbnail/Title/Detail` | Shows the active series; opens the flyout. |
| `PickerList` (ListBox) | `PickerRows` | One flat list of series rows and slice rows. |
| SeriesRow template: `PickerCurrentEdge` | `PairsEqual(Item, ActiveSeriesItem)` | Accent edge on the active series. |
| SeriesRow template: chevron button | `Item.IsExpanded`; Click `OnExpandClick` | Expand or collapse the series' slices. |
| SeriesRow template Grid | Tapped `OnSeriesRowTapped` | Open the series in the active pane. |
| SliceRow template check icon | `PairsEqual(Item, ActiveSeriesItem, Index, ActivePane.SliceIndex)` | Marks the slice shown. |
| SliceRow template Grid | `Label`; Tapped `OnSliceRowTapped` | Show that slice. |

### SeriesPicker.axaml.cs

`Controls/SeriesPicker.axaml.cs` · 77 lines

Code-behind of the series picker.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SeriesPicker` (partial class : UserControl) | - | - | The picker. |
| `SeriesPicker.PairsEqual` | - | `IMultiValueConverter` - static | True when values are equal in pairs (0=1, 2=3, ...). |
| `SeriesPicker` ctor | - | - | Initialises and scrolls the active series into view whenever the flyout opens. |
| `SeriesPicker.Vm` / `Flyout` | - | `DicomViewerViewModel?` / `FlyoutBase` | DataContext cast and the button's flyout. |
| `SeriesPicker.ScrollActiveSeriesIntoView` | - | void | Finds the series row whose Item is the active series and scrolls the list to it. |
| `SeriesPicker.OnExpandClick` | `sender`; `e` (RoutedEventArgs) | void | Runs `ToggleSeriesExpandedCommand` for the row's series; marks the click handled. |
| `SeriesPicker.OnSeriesRowTapped` | `sender`; `e` (TappedEventArgs) | void | Ignores taps that came from the chevron button; otherwise `OpenInPane(row.Item)`, hides the flyout and focuses the active pane of the ancestor `DicomViewerView`. |
| `SeriesPicker.OnSliceRowTapped` | `sender`; `e` | void | Runs `OpenSliceCommand` with the slice row; the dropdown stays open. |
| `PairsEqualConverter.Convert` | `values` (IList<object?>); `targetType`; `parameter`; `culture` | bool boxed | False for an empty or odd-length list, or if any left-hand value is null or a pair differs; true otherwise. |

### StageGraph.cs

`Controls/StageGraph.cs` · 69 lines

A `ListBox` subclass for the Pipeline canvas's stage graph: nodes are a focusable single-selection list in graph order with one node always selected. Arrow keys move the selection, Home/End jump, Enter or double-click raise `NodeActivated`. Look comes from the `BoardCards` list style plus a `StageGraph` class; item template, edges and names come from the hosting view.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StageGraph` (sealed class : ListBox) | - | - | Stage list. |
| `StageGraph` ctor | - | - | Adds classes `BoardCards` and `StageGraph`, sets Single + AlwaysSelected, hooks DoubleTapped (bubble) to raise `NodeActivated` and handle. |
| `StageGraph.StyleKeyOverride` | - | `Type` | ListBox. |
| `StageGraph.NodeActivated` | - | event EventHandler | Enter or double-click on the graph. |
| `StageGraph.OnKeyDown` | `e` | void | With no modifiers and items present: Left/Up = selected-1, Right/Down = selected+1, Home = 0, End = last (clamped, via `MoveTo`); Enter raises NodeActivated; both mark handled; then calls base. |
| `StageGraph.MoveTo` | `index` (int) | void | Ignores out-of-range; selects the node, scrolls it into view, focuses its container (directional focus). |

### StageStepper.cs

`Controls/StageStepper.cs` · 111 lines

Declares the stage stepper used by the simulation job strip and jobs flyout. `StageStepState` (Pending, Running, Done, Failed) and the record `StageStep(Name, State, Percent)` describe stages; `StageStepper` is an `ItemsControl` that shows them with a polite live-region accessible name that changes only when the stage changes, not when the percent does. Look comes from the `ItemsControl.StageStepper` style.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StageStepState` (enum) | - | - | Pending, Running, Done, Failed. |
| `StageStep` (sealed record) | `Name` (string); `State` (StageStepState); `Percent` (int?) | - | One stage. |
| `StageStep.Text` | - | string | Name, with " N %" (current culture) while running with a percent. |
| `StageStep.Icon` | - | `LucideIconKind` | Check, CircleDot, CircleX or Circle by state. |
| `StageStep.IsDone` / `IsRunning` / `IsFailed` | - | bool | State tests for styling. |
| `StageStep.Tip` | - | string | Tooltip: "name: done / running[, N %] / failed / not started". |
| `StageStepper` (sealed class : ItemsControl) | - | - | The stepper. |
| `StageStepper` ctor | - | - | Adds class `StageStepper`, sets the polite live setting. |
| `StageStepper.StyleKeyOverride` | - | `Type` | ItemsControl. |
| `StageStepper.Steps` / `StepsProperty` | IReadOnlyList<StageStep>? | - | The stages; replace the list to update. |
| `StageStepper.Announcement` | - | string | Last announced text. |
| `StageStepper.OnPropertyChanged` | `change` | void | On Steps change: sets ItemsSource, computes the announcement and, if it differs, stores it and sets the accessible name. |
| `StageStepper.AnnouncementFor` | `steps` (IReadOnlyList<StageStep>?) | string | Empty for none; "Stopped at X, stage i of n" for the first failed; "X, stage i of n" for the first running; "All n stages done"; else "Waiting for X, stage i of n" for the first not-done stage. Internal static. |

### StatusBadge.cs

`Controls/StatusBadge.cs` · 60 lines

The status chip as one control. Its template (`Styles/DesktopControls.axaml`, theme `StatusBadge`) has root `Border.StatusBadge` holding a 4 px spaced icon and text, so the `Border.StatusBadge.*` styles apply unchanged. Views place one per state in a `Panel` and bind each one's `IsVisible` to the view model's existing flag (used by the unit status header in Equipment Manager and Client Report Viewer, the CT protocol check, Follow-ups severity, and the QC page's unit, check and history chips).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StatusBadge` (class) | - | - | `TemplatedControl`; left/centre aligned by default, like the Border style. |
| `StatusBadge.Text` | string? | string? | The word in the chip. |
| `StatusBadge.Kind` | string? | string? | The style class: a `StatusBadgeCell` constant (default Neutral); added to the template root's classes and swapped when it changes. |
| `StatusBadge.Icon` | `LucideIconKind?` | `LucideIconKind?` | Overrides the icon; null takes `StatusBadgeCell.IconFor(Kind)` (none for Neutral and Accent). The icon is hidden when there is none. |
| `StatusBadge.OnApplyTemplate` | `e` | void | Finds `PART_Root` and `PART_Icon` and applies class and icon. |
| `StatusBadge.OnPropertyChanged` | `change` | void | Re-applies class and icon when `Kind` or `Icon` changes. |

### StatusBadgeCell.cs

`Controls/StatusBadgeCell.cs` · 64 lines

Static factory for the `Border.StatusBadge` pill used in grid cells so all grids show state like the detail panes. Pass, Fail, Warning and Pending badges have an icon; Neutral and Accent are text only.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StatusBadgeCell` (static class) | - | - | Factory and constants `Pass`, `Fail`, `Warning`, `Pending`, `Neutral`, `Accent`. |
| `StatusBadgeCell.Create` | `text` (string?); `badgeClass` (string?) - one of the constants; `toolTip` (string?) | `Control` | Empty `TextBlock` when text is blank; otherwise a left-aligned Border with classes `StatusBadge` and the normalised state, containing the text (and an icon in a 4 px spaced row for icon states), with tooltip if given. |
| `StatusBadgeCell.Normalize` | `badgeClass` (string?) | string | The class if it is Pass/Fail/Warning/Pending/Accent, else Neutral. Internal. |
| `StatusBadgeCell.IconFor` | `state` (string) | `LucideIconKind?` | CircleCheck, CircleX, TriangleAlert, Clock, or null. Internal. |

### ViewerImportButtons.axaml

`Controls/ViewerImportButtons.axaml` · 36 lines

The import controls in the DICOM Viewer side panel's Series tab (DataContext `DicomViewerViewModel`): a Primary "Import..." button (runs `ImportFilesCommand`) beside an outline "..." icon button whose menu flyout offers "Import files or a ZIP..." (`ImportFilesCommand`) and "Import a folder..." (`ImportFolderCommand`).

| Region / control | Bound to | Purpose |
|---|---|---|
| `ImportButton` | `ImportFilesCommand` | Primary import of DICOM files, a DICOMDIR or a ZIP. |
| `ImportMoreButton` with MenuFlyout | - | Opens the menu of both import ways. |
| MenuItem "Import files or a ZIP..." | `ImportFilesCommand` | Same as the primary button. |
| MenuItem "Import a folder..." | `ImportFolderCommand` | Import a folder, subfolders included. |

### ViewerImportButtons.axaml.cs

`Controls/ViewerImportButtons.axaml.cs` · 13 lines

Code-behind with only the constructor.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ViewerImportButtons` (partial class : UserControl) | - | - | Constructor calls `InitializeComponent`. |

### WorkspaceGlyph.cs

`Controls/WorkspaceGlyph.cs` · 89 lines

A small decorative `Control` that draws the outline layout of a simulation workspace (Pipeline, Instrument, Notebook, otherwise Ribbon) in the Workspace menu, scaled to its size and stroked in `Foreground`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WorkspaceGlyph` (sealed class : Control) | - | - | Glyph control; static ctor makes Layout and Foreground affect render. |
| State properties | - | - | `Layout` (SimulationLayout), `Foreground` (IBrush?); constants `StrokeThickness` = 1, `CornerShare` = 0.04. |
| `WorkspaceGlyph.RegionsOf` | `layout` (SimulationLayout) | `IReadOnlyList<Rect>` - rectangles in a unit square | Region rectangles for Pipeline (5 nodes + drawer), Instrument (gantry, readouts, filmstrip), Notebook (margin and 3 cells); any other value yields the Ribbon layout. |
| `WorkspaceGlyph.Render` | `context` | void | Returns if no foreground or the bounds are too small; draws every region as an outlined rounded rectangle scaled into the bounds. |

## Controls (Sim Med)

The Sim Med console's two drawn controls (D151). Overview per file.

| File | What it holds |
|---|---|
| SimScoreView.cs | The conductor's score: one lane per kind of event (phase, A to E, drugs, bleeding, decisions), six minutes behind the now line and four ahead; assessed findings as diamonds, decisions as squares, planned steps dashed. `Compact` draws the thin score strip (no labels). One label per stretch of a lane, so marks close together keep their dots but not overlapping text. Redraws when `DrawVersion` changes. |
| SimTrendView.cs | The Plan timeline's trend: heart rate, systolic and SpO2 over the last ten minutes, with dashed lines at actions. |
