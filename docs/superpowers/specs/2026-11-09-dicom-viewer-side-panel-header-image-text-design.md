# DICOM Viewer: Series tab, Header tab and image text — design

Status: **design agreed in chat 2026-11-09, awaiting review of this written spec.** Nothing is built.
The repo's `CLAUDE.md`, `architecture.md` and `glossary.md` rules apply to every part.
Builds on `2026-11-07-dicom-viewer-image-series-design.md` (sub-projects A and B) and the plan
`docs/superpowers/plans/2026-11-08-dicom-viewer-ribbon-dragdrop-panels.md`.

## 1. Purpose and success criteria

**Goal.** Make the DICOM Viewer page cleaner and its important information easier to read:
(A) the series list becomes a tab of the side panel, with tab headers that show clearly which tab
is active; (B) the Header tab opens on a short summary, with every tag one click away; (C) the text
drawn over the image is laid out in four corners, measurement labels are stacked and never collide,
and the same layout is used on screen, in exported PNGs and in test-report images.

**What the user asked for**
- The series pane grouped with the right pane, its header to the left of "Measurements"; a clean
  result with more contrast in the headers to show which is active.
- A cleaner presentation of the DICOM header tab.
- A cleaner layout of the annotations on the image.
- Aesthetics and ease of viewing important information come first.

**Decisions made with the user (2026-11-09)**

| # | Decision |
|---|---|
| U1 | Active tab header: **joined tab** (inset strip; the active tab takes the panel's background and joins the content). |
| U2 | The joined-tab look applies to **both tab rows**: the ribbon and the side panel. |
| U3 | The side panel changes tab on its own **after an import and after drawing** (§4.3). |
| U4 | "Annotations on the image" means **both** the corner text and the measurement labels. |
| U5 | Header tab: **summary, with all tags on demand**. |
| U6 | Pane information text: **four corners** over the image. |
| U7 | Additions: **orientation letters, scale bar, a show/hide switch**. |
| U8 | The new look applies to the **screen, exported PNGs and test-report images**. |
| U9 | Measurement labels: **stacked values** beside the shape. |

**Assumptions (not asked; the user may change them at review)**
- A1. In a viewer window the Series tab is hidden, as the series list is today.
- A2. The Series tab moves with the side panel when it is expanded or popped out.
- A3. Patient name and ID are **not** in the header summary. They remain under all tags.
- A4. Exported PNGs follow the Image text switch; report images always include the text.

**Success criteria**
- The page body is panes plus side panel; no control of the page lies left of the panes.
- At the docked width the side panel's four tab headers and its two buttons fit with no sideways
  scrolling.
- In every one of the 8 themes, active and inactive tab text has a contrast of at least 4.5:1
  against its background, and the active tab differs from the strip by more than colour of text.
- Status messages are visible on every side panel tab and in a viewer window.
- The Header tab shows the summary with no file read; a file is opened for tags only while the tag
  list is on screen.
- No two blocks of image text overlap, in 1, 2 and 4 panes, down to a 720 px wide viewer window,
  except a measurement label for which no free place exists (§6.5).
- The screen, an exported PNG and a report image of the same slice place the same blocks by the
  same rules.
- Build at 0 errors and 0 warnings; the full suite passes.

## 2. Parts and order

| # | Part | Depends on |
|---|---|---|
| A | Side panel: Series tab, joined tabs, status line, docked width, auto-switch | — |
| B | Header tab: summary, all tags on demand | A (the tab control and its selected tab) |
| C1 | Image text: shared layout, corner text, measurement labels, orientation letters, scale bar, the Image text switch (screen) | — |
| C2 | Image text in exported PNGs and report images | C1 |
| D | Docs: glossary, `CODEBASE.md`, user guide, `architecture.md` decision row | A–C2 |

The parts are built in waves of tasks that own separate files (see the implementation plan). Each
wave builds with 0 warnings and passes the viewer's tests before the next starts, and is one commit
(`Viewer: …`); the full suite runs at the end.

## 3. Glossary terms

New rows (DICOM Viewer section):

| Term | Definition | On screen | Code |
|---|---|---|---|
| Series tab (side panel) | The side panel's first tab: import buttons, import progress, the series list, skipped files. Not in a viewer window. | Series | `SidePanelTab.Series`, `ViewerSidePanelView` |
| Header summary | The Header tab's default view: the values of the slice shown that are usually needed, in sections (Series, Device, Technique, Dose, Image), from the DICOM header in memory. | Header tab; "Back to summary" | `DicomHeaderSummary`, `HeaderSummarySection`, `HeaderSummaryRow`, `DicomViewerViewModel.HeaderSummary` |
| Tag list | The Header tab's view of every element of the file, one line per tag under collapsible groups. Read from the file only while it is on screen. | "Show all tags" | `DicomTagRow`, `HeaderItems`, `DicomViewerViewModel.ShowAllTags` |
| Image text | Everything written over an image in a pane or an exported image: corner text, measurement labels, orientation letters and the scale bar. *Avoid:* overlay (alone), annotations (for corner text). | Image text (ribbon switch) | `ImageTextContent`, `ImageTextLayout`, `ImageTextPlan`, `DicomViewerViewModel.ShowImageText` |
| Corner text | The four blocks of image text in a pane's corners: what the image is, where the slice is, how it was acquired, how it is displayed. | | `ImageTextContent`, `CornerBlock` |
| Measurement label | The block of image text beside an annotation: its name, if it has one, then its values on short lines. Not `Annotation.Label` (see Known drift). | | `Annotation.LabelLines`, `ImageTextLayout` |
| Orientation letters | R, L, A, P, H, F at the middle of a pane's edges, from Image Orientation (Patient) or Patient Orientation. | | `ImageGeometry.EdgeLetters` |
| Scale bar | A ruler with a round length in mm at the bottom centre of a pane; follows the zoom. | | `ScaleBar`, `ImageTextLayout.ScaleBarLengthMm` |

Edited rows: **Side panel** (tabs are now Series, Measurements, Profile, Header; docked width
400), **Side panel window** (title "<series> · Side panel"), **Imported series** (label
"Series tab"), **Annotation** (label: Measurements tab; measurement label on the image),
**Viewer window** (no Series tab).

Overloaded words: add **Series tab** — the ribbon's Series tab (commands: Import, Series picker)
and the side panel's Series tab (the series list). Docs say which one each time.

Known drift: add **`Annotation.Label`** — in code "label" is the name the user gives a measurement;
on screen and in docs "measurement label" is the block drawn beside the shape.

## 4. Part A — side panel

### 4.1 Layout

```
┌ Ribbon ──────────────────────────────────────────────────────────────┐
│ ┌Home┐ Series  Layout  Image        Imported 2 series (7 images).  ⌃ │
│ │    └────────────────────────────────────────────────────────────── │
└──────────────────────────────────────────────────────────────────────┘
┌ Panes ──────────────────────────────┐ ┌ Side panel (424 px) ─────────┐
│                                     │ │ ┌Series┐ Measurements Profile Header ‹ ↗ │
│                                     │ │ │      └───────────────────── │
│                                     │ │ [Import files…] [Import folder…] │
│                                     │ │ ▌▣ CT · Head 5 mm             │
│                                     │ │  ▣ CT · ACR low contrast      │
│                                     │ │ ▸ 2 files skipped             │
│                                     │ │ Double-click or drag onto a pane │
└─────────────────────────────────────┘ └──────────────────────────────┘
```

- The page body grid becomes `ColumnDefinitions="*,Auto"`: panes, side panel. The left series panel
  and its column are removed.
- `ViewerSidePanelView` has four tabs in this order: **Series**, **Measurements**, **Profile**,
  **Header**. The Series tab is not visible when `IsHosted`.
- **Expand / Restore width** and **Pop out / Dock back** move from their own row into the right end
  of the tab row (the same cell as the tab strip, right-aligned, as the ribbon does with its hide
  button). The side panel then has one header row.
- **Docked width** changes from 360 to 424 (four tab headers end at 338 px and the two buttons need 76 px): `SidePanelLayout.Docked` and the theme token
  `SidePanelWidth`. `MinPanes` (480) and the 45 % rule are unchanged. The token `InspectorWidth`
  stays (it is in the token list) but this page no longer uses it.

### 4.2 Series tab content

Top to bottom, in a `Grid RowDefinitions="Auto,Auto,*,Auto,Auto"`:

1. A row of two `Outline` buttons with icon and text: **Import files…** (`ImportFilesCommand`,
   tooltip "Import DICOM files, a DICOMDIR or a ZIP") and **Import folder…**
   (`ImportFolderCommand`, tooltip "Import a folder (subfolders included)").
2. The import progress row, visible while `IsImporting`: "Reading files… N" and **Cancel**.
3. The series list (`x:Name="SeriesList"`, the shared `ImportedSeriesRowTemplate`). The row of the
   series shown in the active pane (`ActiveSeriesItem`) has the accent left edge, as in the series
   picker. Empty state (`HasNoSeries`): icon `Images`, "No series imported", hint "Import files or a
   folder, or drop them onto a pane."
4. The skipped-files expander, visible when `HasSkipped` (unchanged content).
5. A `Hint` line: "Double-click a series to open it in the active pane, or drag it onto a pane."

The drag source (press, 4 px threshold, `DragDrop.DoDragDropAsync` with the press arguments), the
double-click handler and the `ListBox#SeriesList > ListBoxItem` tooltip style move from
`DicomViewerView` to `ViewerSidePanelView` unchanged in behaviour.

File and folder drops: the page's handler is kept. `ViewerSidePanelWindow` gets the same handler
(shared static helper), so files dropped on the popped-out side panel are imported too.

### 4.3 Selected tab and auto-switch (U3)

- New enum `SidePanelTab { Series, Measurements, Profile, Header }` in `Models/Imaging/` beside
  `SidePanelMode`. `DicomViewerViewModel.SelectedSideTab` becomes this enum; the view binds
  `SelectedIndex` to `SelectedSideTabIndex` (an `int` bridge over the enum).
- When `IsHosted`, `SelectedSideTab` can never be `Series`: setting it is coerced to `Measurements`.
- Initial tab: `Series` on the page, `Measurements` in a viewer window.
- The view model sets the tab in exactly these cases:

| Event | Tab |
|---|---|
| An import starts (`ImportPathsAsync`, any route) | Series |
| An import finishes having read at least one series | Series |
| `AnnotationCompleted` on the active pane, kind Profile | Profile |
| `AnnotationCompleted` on the active pane, any other kind | Measurements |

- It is **not** changed by: selecting or moving an existing annotation, a mirrored ROI being added,
  a shape discarded as too small, opening or dragging a series, changing the active pane, changing
  slice.
- Setting the tab from the view model does not move keyboard focus; the pane keeps it.

### 4.4 Status line

`StatusText` moves out of the series panel to the right end of the ribbon's tab row: one line,
`Hint` style, right-aligned to the left of the hide-ribbon button, trimmed with an ellipsis, the
full text in its tooltip. It is visible on every tab and in a viewer window (where it has never
been shown). The import progress row stays on the Series tab.

### 4.5 Joined tabs (U1, U2)

Style `TabControl.Strip` in `Styles/Controls.axaml`, used by the ribbon and the side panel:

- **Strip:** background `SurfaceInsetColor`; a 1 px `BorderColor` line along its bottom, drawn
  *under* the tab headers.
- **Inactive tab:** transparent background, text `ForegroundLeadColor`. Pointer over: text
  `ForegroundColor`.
- **Active tab:** background `CardBackgroundColor` (the panel's own), 1 px `BorderColor` on its left
  and right, a 2 px `PrimaryColor` top edge, text `ForegroundColor`, no bottom border. Being opaque
  it covers the strip's bottom line, so it joins the content.
- The same font weight for active and inactive tabs, so headers do not move when the selection
  changes. Three cues mark the active tab: background, top edge, text strength.
- The keyboard focus ring is kept.
- Existing colour tokens only; no new keys in `Theme.axaml` or the 8 `Themes/*.json`.
- Inactive tabs use the lead text colour (the colour of `Secondary` text), not the muted one: muted
  text on the inset strip is about 4.2:1 in the Light theme, below the 4.5:1 target. Tab headers use
  `InsetRowPadding`, so four tabs and the two buttons fit the docked width.

`TabControl.Strip TabItem` has its own small control template in `Controls.axaml`, so the look does
not depend on ShadUI's `TabItem` template.

### 4.6 Other changes in part A

- `SidePanelWindowTitle`: "<series> · Side panel" (or "Side panel" with no series).
- The empty-pane message becomes "Drag a series here from the Series tab, or double-click it." and
  `ViewerPaneViewModel.Title` with no series follows the same wording.

## 5. Part B — Header tab (U5)

### 5.1 Structure

```
 [ Filter by tag, name or value        ]      [ Filter…                    ]  12 of 214 tags
                                              v ACQUISITION                       24
 SERIES                                         (0018,0050)  Slice Thickness   5.0
  Description   Head 5 mm                       (0018,0060)  KVP               120
  Study date    2026-11-03                    > IMAGE                             18
 DEVICE                                       > PRIVATE                           41
  Model         Siemens Somatom go.Top
 TECHNIQUE
  kVp           120 kV
 IMAGE
  Matrix        512 × 512
 ───────────────────────────────────────      ───────────────────────────────────────
 [Copy summary]      [Show all tags]                              [Back to summary]
        summary view                                    tag list view
```

`Grid RowDefinitions="Auto,*,Auto"`: the filter box; the content (summary or tag list); a pinned
footer that does not scroll.

- The tab opens on the **summary**.
- Footer in the summary view: **Copy summary** (left) and **Show all tags** (right; no count, because the number of tags is known only once the file is read). In the tag
  list view: **Back to summary** (right).
- Typing in the filter shows the tag list at once, filtered. Clearing the filter returns to the view
  chosen with the footer button.
- State: `ShowAllTags` (bool). The tag list is on screen when
  `SelectedSideTab == Header && (ShowAllTags || HeaderFilter is not empty)`.
- Empty state (no image in the active pane): icon `FileText`, "No header to show", hint "Open an
  image."

### 5.2 Summary

Built by `DicomHeaderSummary.Build(DicomHeader header, int sliceNumber, int sliceCount)` in
`Services/Dicom/`: pure over the header already in memory, no file access. It returns sections of
rows `(Label, Value, IsWarning)`. A row with no value is omitted; a section with no rows is omitted.

| Section | Rows (label: source) |
|---|---|
| Series | Description: `SeriesDescription` · Modality · Study date (`yyyy-MM-dd`) · Study: `StudyDescription` · Series number · Image: "n of N" |
| Device | Model: `Manufacturer` + `Model` · Station: `StationName` · Serial number: `DeviceSerial` |
| Technique | Every entry of `DicomImageInfo.Technique` except CTDIvol, with its unit (§5.3) |
| Dose | CTDIvol · KAP · Organ dose · Entrance dose · Exposure time · Compression force · Body part thickness · Radionuclide · Administered activity, with the units `DicomTagMap` gives |
| Image | Matrix: "columns × rows" · Pixel spacing: "r × c mm" · Slice position (`ImageGeometry.PositionLabel`) · Bits stored · Rescale: "slope s, intercept i (type)" · Photometric · Transfer syntax: name, with **warning** when lossy · Burned-in annotation: value, with **warning** when YES |

- Patient name and ID are not in the summary (A3).
- `DicomHeader` gains `IsLossy` and `TransferSyntaxName`, set by `DicomFileReader` (fo-dicom calls
  stay in `Services/Dicom/`).
- The summary is rebuilt when the Header tab is selected, and on each change of active pane, series
  or slice while it is selected.

Presentation: section headings in the `GroupLabel` style; each row a two-column grid with a shared
label column sized to the longest label (`Grid.IsSharedSizeScope`), label in the `Secondary` style,
value a `SelectableTextBlock` in the `Body` style that wraps. A warning row shows a
`StatusBadge Warning` after its value.

**Copy summary** puts the visible summary on the clipboard as text, one "Label<TAB>Value" line per
row under each section title, and sets `StatusText` to "Summary copied."

### 5.3 Units and number format of technique values

DICOM text values are shown as numbers in the current culture with trailing zeros removed (a value
that is not a number is shown as it is), followed by the unit of its tag:

| Technique entry | Unit |
|---|---|
| kVp | kV |
| mA | mA |
| Exposure (mAs) | mAs |
| CTDIvol | mGy |
| Slice thickness, FOV | mm |
| TR, TE, TI | ms |
| Flip angle | ° |
| Field strength | T |
| Kernel, Pitch, Sequence, Coil | none |

One table (`TechniqueFormat` in `Services/Dicom/`) serves the summary and the corner text (§6.2).

### 5.4 Tag list

- `DicomTagRow` gains `Depth` (0 for top-level), `Group` (the heading it belongs to) and `IsBinary`.
  `Tag` no longer carries the "> " prefix; it stays "(gggg,eeee)".
- Groups, by the tag's group number: 0002 **File information** · 0008 **Identification** · 0010
  **Patient** · 0018 **Acquisition** · 0020 **Position** · 0028 **Image** · 7FE0 **Pixel data** ·
  odd group numbers **Private** · anything else **Other**. A nested element belongs to the group of
  its top-level sequence.
- `HeaderRows` stays the filtered list of tag rows. `HeaderItems` is the flat list the `ListBox`
  shows: a heading item per group (title, count of its top-level tags, expanded or not) followed by
  its visible rows. The list stays virtualised.
- **Private** starts collapsed; the others start expanded. A sequence row shows "n items" and starts
  collapsed; expanding it shows its children indented by `Depth`. Collapse state lasts while the
  page is open.
- A row is one line: tag (monospace, `Hint`), name (trimmed with an ellipsis), value (trimmed with
  an ellipsis, full value in the tooltip). The selected row wraps its value in full, as a
  `SelectableTextBlock`.
- A binary value reads "Binary, 1 024 bytes" in the `Hint` style. A tag with no dictionary name
  reads "Private tag" in the `Hint` style.
- With a filter, only matching rows are listed, under the headings of the groups that have matches,
  all expanded; the filter box shows "12 of 214 tags" beside it. The match is on tag, name or value,
  case-insensitive, as today.
- A file that cannot be read shows one row, "Could not read the header", with the reason.

### 5.5 Reading tags lazily

`RefreshHeader` reads the file (after the existing 150 ms pause) only while the tag list is on
screen (§5.1). When the tag list comes on screen, the tags of the slice shown are read if they are
not the ones held. Leaving the tag list keeps the last rows in memory; they are refreshed when it is
next shown.

## 6. Part C — image text (U4, U6, U7, U8, U9)

### 6.1 One shared layout

New pure code in `Models/Imaging/` (no Avalonia, no SkiaSharp), beside `OverlayLayout`:

- `ImageTextContent`: what to write for one image — the four corner blocks' lines, the orientation
  letters, millimetres per image pixel (or none), the widest slice counter text, and flags
  (`ShowText`; `Zoom` is null in exports).
- `ImageTextLayout.Arrange(content, labels, width, height, pixelsPerImagePixel, unit, measure)`: returns an
  `ImageTextPlan` in screen coordinates — positioned blocks (rectangle, lines, alignment, accent
  colour kind), leader lines, the scale bar and the letters.
  - `viewport` is the pane's size on screen, or the image's size × scale for an export.
  - `measure(text, fontSize, semibold)` returns the text's width and height. The canvas supplies it
    with Avalonia `FormattedText`; the renderer with `SKFont`.
- `DicomImageCanvas.Render` and `ImageRenderer.RenderPng` draw the plan. Neither places text itself.
- `OverlayLayout.Shapes` returns the shapes, with `OverlayCross` (a probe, §6.5) and a
  `Dashed` flag on shape primitives (mirrored ROIs). `OverlayLayout.Build` and `OverlayText` are removed.

`ViewerPaneViewModel` builds the `ImageTextContent` of its pane (`ImageText` property, raised with
the properties the corner text depends on). `ReportImages` builds one for each report image.

### 6.2 Corner text (U6)

```
┌───────────────────────────────────────────────────┐
│ CT · Head 5 mm             A              12 / 40 │
│ 2026-11-03  Key image               z −42.5 mm  │
│                                                   │
│ R                                               L │
│                                                   │
│ 120 kV · 250 mA            P    W 400  L 40 · Soft tissue │
│ Hr40 · Slice 5 mm     ├─ 50 mm ─┤      Zoom 120 % │
└───────────────────────────────────────────────────┘
```

| Corner | Lines |
|---|---|
| Top-left: what it is | 1. Title (`Modality · Description`), 13 px semibold. 2. Study date, then the markers "Key image" (`IsKeyImage`) and "Baseline" (the pane's saved series is the baseline). |
| Top-right: where | 1. Slice counter "n / N". 2. Position text. |
| Bottom-left: how acquired | Technique items in priority order, joined with " · ", packed into at most 3 lines, each at most 45 % of the pane's width. Items that do not fit are left out (they are in the header summary). |
| Bottom-right: how displayed | 1. "W w  L l", then " · <preset name>" when the window matches a preset. 2. "Zoom z %" (not in exports). |

- Technique priority: kVp, mA, Exposure (mAs), Sequence, TR, TE, TI, Flip angle, Kernel, Slice
  thickness, CTDIvol, Pitch, FOV, Field strength, Coil. Each is formatted by `TechniqueFormat`
  (§5.3), which also gives the short caption used in the corner: none for kVp, mA, Exposure (mAs),
  Kernel, Sequence, Coil and Field strength (the value and unit say what it is: "120 kV", "Hr40",
  "1.5 T"); "Slice" for Slice thickness; "Flip" for Flip angle; the entry's own name for CTDIvol,
  Pitch, FOV, TR, TE and TI ("Slice 5 mm", "TR 500 ms").
- **Style:** one box per corner (not per line): `OverlayPalette.LabelBackground`, radius 4, padding
  6 × 4, 8 px from the pane's edges. Text white, 12 px. Right-hand corners are right-aligned.
- **Steady counter:** the top-right block is at least as wide as the widest counter of the series
  ("N / N"), so it does not change width while slices change.
- **Narrow panes.** Steps apply only to the row that collides: the top row uses steps 1 and 5, then trims its second line; the bottom row uses steps 2 to 4. Beside a scale bar the technique lines are no wider than the space left of the bar, so they wrap before any is removed. If the left and right blocks of a row would come within 12 px of each other, or
  top and bottom blocks would overlap, these steps are applied in order until they fit:
  1. Trim the title with an ellipsis, down to 96 px (further only when the slice counter leaves less room, so the two never touch).
  2. Remove technique lines: 3 → 2 → 1 → none.
  3. Remove the preset name.
  4. Hide the scale bar.
  5. Remove the study date (markers stay).
  6. Below 200 px wide or 140 px high: only the title and the slice counter.

### 6.3 Orientation letters (U7)

`ImageGeometry.EdgeLetters(orientation, patientOrientation)` returns the letters for the left,
right, top and bottom edges, or none.

- From Image Orientation (Patient): the right edge is the direction of the row vector, the bottom
  edge the direction of the column vector; left and top are their opposites. Patient axes: +x L,
  −x R, +y P, −y A, +z H, −z F. The letter of the largest component comes first; a second letter is
  added when its component is at least 0.5 in size ("AL").
- Otherwise from Patient Orientation (0020,0020), read into `DicomImageInfo.PatientOrientation`:
  its first value is the right edge, its second the bottom edge.
- Neither present: no letters.
- Drawn 12 px semibold, white, on the label box, centred on each edge, 8 px in. The bottom letter
  sits above the scale bar. A letter that would touch a corner block is not drawn.

### 6.4 Scale bar (U7)

- Shown when the horizontal pixel spacing is known (the spacing the Distance tool uses, so both
  agree).
- Length: the largest of 1, 2, 5, 10, 20, 50, 100, 200, 500 mm whose bar is at most 25 % of the
  pane's width. Not shown if that bar is shorter than 40 px.
- A horizontal line with end ticks, white with the dark under-stroke, at the bottom centre 8 px
  from the edge, its length ("50 mm") above its middle.

### 6.5 Measurement labels (U9)

`Annotation.LabelLines` (set in `Measure`, cleared in `ClearMeasurement`) holds the label's value
lines as `(Caption, Value)`. `ValueText` and `DetailText` are unchanged (the Measurements tab, saved
annotations and existing tests use them).

| Kind | Lines |
|---|---|
| Distance | "42.5 mm" |
| Angle | "90.0°" |
| Ellipse, Rectangle, Freehand | Mean · SD · Area (when known) · Δ (a mirrored ROI) |
| Profile | Length · FWHM |
| Probe | "(x, y): value" |
| Text | the note |

- The **name** (`Annotation.Label`) is the first line, semibold, when it is not empty and the kind
  is not Text.
- **Style:** white 12 px text on `LabelBackground`, radius 3, padding 6 × 4, with a 2 px left edge
  in the shape's colour (measurement yellow; selection blue when selected). Captions and values are
  two aligned columns.
- **Placement.** For each annotation in list order, with `B` the shape's bounding box on screen and
  a gap of 8 px, try: right of `B` (tops aligned), below (left edges aligned), above, left of `B`.
  Take the first place that lies inside the pane (4 px in) and touches no corner block, orientation
  letter, scale bar or label already placed. If none is free, use the first place moved inside the
  pane; it may then overlap.
- The order of placement is the list order and does not depend on selection, so labels do not move
  when the selection changes. The selected annotation's shape and label are drawn last (on top).
- **Leader line:** when the label is not at the first place, a 1 px line in the shape's colour, with
  the under-stroke, from the label's nearest edge to the nearest point of `B`.
- A shape wholly outside the pane has no label.
- **Small panes:** a tiny pane (§6.2 step 6) has no measurement labels, only the shapes. In a pane narrower than 320 px a label is its name (if any) and its first value
  line.
- **Probe:** `OverlayCross` is drawn in screen pixels: four 6 px arms with a 2 px gap at the centre,
  so the probed pixel stays visible at any zoom. In exports the lengths are multiplied by the scale.
- **Mirrored ROI:** dashed outline (4 on, 3 off).
- No resize handles: annotations can be moved but not resized, so handles would promise something
  that does not exist.

### 6.6 Image text switch (U7)

- `DicomViewerViewModel.ShowImageText` (default true, not saved between sessions) and
  `ToggleImageTextCommand`.
- Ribbon: a toggle button **Image text** in Layout › Panes (added to `ViewerRibbonLayout`), tooltip
  "Show or hide the text over the images (T)".
- Key **T**, ignored while an input control has focus, like the other pane keys.
- Off: corner text, measurement labels, orientation letters and the scale bar are not drawn, in
  every pane. Shapes are still drawn. Nothing is deleted.
- `DicomImageCanvas.ShowImageText` (styled property, default true) carries it to each pane.
- The **black-out editor** sets it to false on its canvas, so no image text can hide burned-in
  text that must be blacked out.

### 6.7 Exports (U8)

- `ImageRenderer.RenderPng(frame, window, invert, annotations, ImageTextContent content, scale)`
  replaces the `cornerText` list. It arranges with the same `ImageTextLayout`, viewport = image size
  × scale, font sizes and lengths × scale.
- **Export PNG** passes the active pane's content with `Zoom = null`; `ShowText` follows the
  Image text switch (A4).
- **Report images** (`ReportImages`): top-left the scan setting, top-right "Slice n / N",
  bottom-right the window; orientation letters and the scale bar when the header has the data;
  `ShowText` always true. The values printed are the ones printed today.
- Exports gain the label boxes, so labels are legible on bright image areas.

## 7. Files

| File | Part | Change |
|---|---|---|
| `Views/ViewerSidePanelView.axaml(.cs)`, `ViewerSeriesTab.axaml(.cs)` (new), `ViewerHeaderTab.axaml(.cs)` (new), `ViewerFileDrop.cs` (new) | A, B | Buttons in the tab row; the Series tab with the drag source and double-click; the Header tab; file drops. |
| `Views/DicomViewerView.axaml(.cs)` | A, C1 | Remove the left panel; status line; remove the drag source; Image text button; key T. |
| `Views/ViewerSidePanelWindow.axaml.cs` | A | File and folder drops. |
| `Views/BlackoutEditorView.axaml` | C1 | Image text off on its canvas. |
| `Styles/Controls.axaml`, `Styles/Theme.axaml` | A | Joined tabs; `SidePanelWidth` 424. |
| `Models/Imaging/SidePanelMode.cs` | A | `Docked` 424; `SidePanelTab`. |
| `ViewModels/DicomViewerViewModel*.cs` | A, B, C1 | Selected tab and auto-switch; `HasNoSeries`; window title; summary, tag list, lazy read; `ShowImageText`. |
| `ViewModels/ViewerPaneViewModel*.cs` | A, C1 | Empty-pane wording; `ImageText`. |
| `ViewModels/ViewerRibbonLayout.cs` | C1 | Image text in Layout › Panes. |
| `Services/Dicom/DicomFileReader.cs`, `DicomHeader.cs` | B, C1 | Tag row depth, group, binary flag; `IsLossy`, `TransferSyntaxName`; `PatientOrientation`. |
| `Services/Dicom/DicomHeaderSummary.cs`, `TechniqueFormat.cs` (new) | B | Summary sections; units and number format. |
| `Models/Imaging/ImageText.cs` (new), `ImageTextLayout.cs` (new), `Annotation.cs`, `ImageGeometry.cs` | C1 | Shared layout; `LabelLines`; `OverlayCross`, `Dashed`; `EdgeLetters`. |
| `Controls/DicomImageCanvas*.cs`, `OverlayPalette.cs` | C1 | Draw the plan; `ShowImageText`. |
| `Services/Imaging/ImageRenderer.cs`, `ReportImages.cs` | C2 | Draw the plan in exports. |
| `glossary.md`, `CODEBASE.md` §8.17 and token line, `docs/user-guide/dicom-viewer.md`, `architecture.md` | D | §3 rows; viewer rows; guide steps; decision row "one image text layout for screen and exports". |

## 8. Tests

**Part A**
- The page has no series panel; the side panel's tab headers are Series, Measurements, Profile,
  Header, and `SeriesList` is inside the Series tab.
- In a viewer window the Series tab is not visible, Measurements is selected, and setting
  `SelectedSideTab = Series` leaves Measurements.
- One test per row of the auto-switch table (§4.3), and one per "not changed by" case.
- At the docked width the side panel's tab row does not scroll (extent ≤ viewport).
- A selected `Strip` tab has the card background and the primary top edge; an unselected one is
  transparent with muted text; for the ribbon and the side panel.
- For each of the 8 themes: contrast of `ForegroundColor` on `CardBackgroundColor` and of
  `ForegroundLeadColor` on `SurfaceInsetColor` is at least 4.5:1.
- The status line shows `StatusText` in a viewer window.
- Update: the side panel tab test (enum), the expand and layout width tests (424), the pop-out
  tests (the series list moves with the panel; window title).

**Part B**
- `DicomHeaderSummary`: CT, MR and a projection image from `SyntheticDicom` give the expected
  sections; empty rows and sections are left out; lossy and burned-in rows carry the warning; no
  patient name or ID.
- `TechniqueFormat`: units, trailing zeros, a non-numeric value.
- `ReadTags`: depth and group of nested and private elements; binary flag; no "> " prefix.
- Lazy read: `HeaderReader` is not called while the summary is shown or another tab is selected; it
  is called once when the tag list is shown; typing a filter shows the tag list; clearing it returns.
- `HeaderItems`: headings with counts; Private collapsed; expanding a sequence shows its children;
  a filter lists matches under their headings.
- Update `MeasurementToolTests` and `ReviewFixTests`, which assume tags are read on every slice
  change: they show the tag list first.

**Part C**
- `ImageTextLayout` (pure, with a fixed-width measurer): no two blocks intersect for 1, 2 and 4
  panes at 1920 × 1080 and at a 720 px viewer window; each narrow-pane step is applied in order; the
  top-right block keeps its width from slice 1 to slice N.
- Labels: each of the four places is chosen when the ones before it are blocked; a label never
  leaves the pane; a leader line exists exactly when the label is not at the first place; changing
  the selection moves no label; a small pane shortens the label; a shape outside the pane has none.
- `Annotation.LabelLines` per kind, with and without a name, and for a mirrored ROI.
- `ImageGeometry.EdgeLetters`: axial, sagittal, coronal, an oblique slice, Patient Orientation
  only, neither.
- Scale bar: the chosen length at several zooms and spacings; hidden with no spacing and when
  shorter than 40 px.
- `ShowImageText` off: the plan has no blocks; the shapes are still built. Key T toggles it; the
  ribbon layout lists it; the black-out editor's canvas has it off.
- `RenderPng`: the PNG's size is unchanged; with text on, pixels of the label box are present at
  the planned place; with text off they are not.
- Update `OverlayAndRendererTests` (`OverlayText` is gone; the label is asserted on `LabelLines`).

**By eye.** The existing preview test renders the page to PNG. Add previews for: a bright phantom, a
dark image, four panes, a 720 px viewer window, a slice with eight crowded measurements, the Header
summary and the tag list, in a light and a dark theme. They are inspected before each part is called
done.

**In the running app** (not reachable by tests): dragging a series from the popped-out side panel
window onto a pane.

## 9. Risks

| Risk | Handling |
|---|---|
| ShadUI's `TabItem` template may change in a later version. | `Strip` tabs have their own template (§4.5), and tests check the selected and unselected looks. |
| A drag between two windows cannot be tested headless. | One check in the running app (§8). |
| Report images change look. A signed report generated again later draws its images the new way; values do not change. | Accepted by the user (U8). Stated in the user guide. |
| Avalonia and SkiaSharp measure text slightly differently, so a line may wrap a pixel apart on screen and in an export. | The rules are identical; tests assert rules, not pixels. |
| Saved (anonymised) copies keep Image Orientation (Patient); it is not confirmed that they keep Patient Orientation (0020,0020). | Check in part C1 and report. The anonymiser is not changed without the user's decision. |
| Labels can shift when two shapes are moved close together. | Placement in list order limits it; accepted. |
| Two existing tests rely on tags being read on every slice change. | Updated in part B (§8). |
| `CODEBASE.md` §14.3: `DoDragDropAsync` needs the press arguments. | The drag source moves unchanged (§4.2). |

## 10. Out of scope

Resize handles on annotations; flipping or rotating the image; saving the Image text switch or the
Header tab's view between sessions; a per-pane Image text switch; highlighting filter matches;
patient fields in the summary; marking values that vary across a series; changes to the anonymiser.
