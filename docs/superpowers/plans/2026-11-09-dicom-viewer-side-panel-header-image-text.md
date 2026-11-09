# DICOM Viewer: Series tab, Header tab and image text Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** In the DICOM Viewer, move the series list into the side panel as a Series tab with joined tab headers, make the Header tab open on a summary with the tag list on demand, and lay out the image text (corner text, measurement labels, orientation letters, scale bar) by one shared layout used on screen, in exported PNGs and in report images.

**Architecture:** Shared data records and a pure layout (`Models/Imaging/ImageText.cs`, `ImageTextLayout.cs`) are written first, so every later task compiles against fixed types. Shared files are split first (`DicomViewerViewModel.Header.cs`, `ViewerHeaderTab`, `ViewerSeriesTab`), so tasks own disjoint files and run in parallel. The canvas (Avalonia) and the renderer (SkiaSharp) both draw an `ImageTextPlan`; neither places text itself.

**Tech Stack:** .NET 10, Avalonia 11 with compiled bindings, ShadUI, CommunityToolkit.Mvvm, fo-dicom, SkiaSharp, xunit with Avalonia.Headless.

**Spec:** `docs/superpowers/specs/2026-11-09-dicom-viewer-side-panel-header-image-text-design.md`

## Global Constraints

- Glossary terms only: **pane** (never viewport), **side panel**, **series list**, **imported series**, **image series** (saved only), **window/level**, **annotation**, **image text**, **corner text**, **measurement label**, **orientation letters**, **scale bar**, **header summary**, **tag list**.
- Pure code in `Models/Imaging/` uses no Avalonia and no SkiaSharp type. fo-dicom calls only in `Services/Dicom/`.
- Views use style classes and tokens (`Hint`, `Secondary`, `Body`, `GroupLabel`, `EmptyState`, `Outline`, `Ghost`, `IconButton`, `StatusBadge`, `SpaceXs/Sm/Md`, `PanelPadding`); no hard-coded colours or font sizes in XAML. Compiled bindings with `x:DataType`.
- No new colour keys in `Styles/Theme.axaml` or `Themes/*.json`.
- Tests: xunit; `[AvaloniaFact]` for anything that creates a control or a `DicomViewerViewModel`, `[Fact]` otherwise; data from `SyntheticDicom` and `TempFolder`, never real patient files.
- Docked side panel width 400. Side panel tabs in order: Series, Measurements, Profile, Header.
- Build target: 0 errors, 0 warnings. Full suite passes at the end.
- Known pitfalls that apply (`CODEBASE.md` §14.3): `DragDrop.DoDragDropAsync` needs the `PointerPressedEventArgs` of the press; a binding on the element that sets `DataContext="{Binding X}"` resolves against X's type; `Button.Segment.Active` does not match a `ToggleButton`.

## Review Focus

Inputs the spec implies but its listed tests do not exercise. Each has a test in the task named.

1. **An image with no geometry** (secondary capture, RGB, a single image): no orientation letters, no scale bar, an empty position, counter "1 / 1", and nothing throws. → Tasks 8, 12.
2. **A pane of zero or tiny size** (before first layout, a minimised window): `Arrange` returns an empty plan and nothing throws. → Task 8.
3. **Very long text** (a 200-character series description or note): the title is trimmed, and no block is wider than the pane. → Task 8.
4. **A comma-decimal culture** (de-DE): DICOM values are parsed with a point and shown with a comma. → Task 2.
5. **A large, deeply nested tag list** (sequences three deep, private groups): depth and group are right at every level, and indentation stops growing after four levels. → Tasks 4, 15.

## Execution model

**Roles.** The lead is the main session. Implementers are subagents on cheaper models: **haiku** for mechanical or table-driven tasks with fixed tests, **sonnet** for XAML, view models and the layout algorithm. The lead writes no task code except Task 18.

**Waves.** Tasks in a wave own disjoint files and are dispatched together in one message. A wave starts only after the previous wave's gate passes.

| Wave | Tasks (model) |
|---|---|
| 0 | 1 Moves (haiku) · 2 Contracts (haiku) |
| 1 | 3 Joined tabs (sonnet) · 4 Tag rows and header fields (haiku) · 5 Header summary (haiku) · 6 Orientation letters (haiku) · 7 Label lines and shapes (haiku) · 8 Image text layout (sonnet) · 9 Side panel view model (sonnet) |
| 2 | 10 Side panel views (sonnet) · 11 Header tab view model (sonnet) · 12 Pane image text and the switch (sonnet) |
| 3 | 13 Canvas and page wiring (sonnet) · 14 Renderer and report images (sonnet) · 15 Header tab view (sonnet) · 16 Docs (haiku) · 17 Previews (haiku) |
| Final | 18 Clean-up and verification (lead) |

**Rules for implementers** (the lead pastes this block at the top of every brief, then the task's section and the Global Constraints):

```
You are implementing one task of a larger plan in the Olympus_2 repository (C#, Avalonia).
- Work only in the files your task lists. If you need a change elsewhere, do not make it: report it.
- Do NOT run dotnet build or dotnet test, and do NOT commit. The lead builds and tests.
- Do NOT open CODEBASE.md, glossary.md or architecture.md. Everything you need is in this brief.
- Read only the files and line ranges the task names, plus one neighbouring test file for style if needed.
- Use the exact names, signatures and strings given. If one cannot work, keep going with the closest
  working name and report the difference.
- Write the tests exactly as named. Do not weaken or skip an assertion.
- XML <summary> comments on new public members, in plain English, using the glossary terms given.
- Reply in at most 10 lines: files changed, anything you could not do, any name you changed.
```

**Gate after each wave** (lead, from the worktree root):

1. `git status --short`: only files owned by the wave's tasks changed.
2. New files normalised to CRLF.
3. `dotnet build Olympus_2.sln -nologo -v q -clp:ErrorsOnly;Summary` — 0 errors, 0 warnings.
4. `dotnet test Olympus_2.sln --no-build -nologo --logger "console;verbosity=minimal" --filter "FullyQualifiedName~Imaging|FullyQualifiedName~Views|FullyQualifiedName~ViewerRibbon|FullyQualifiedName~ThemeService"` — all pass.
5. Each test name the wave's tasks list exists (`Grep`).
6. Commit with the wave's message (below).

**When a task fails the gate.** Send the compiler or test message to the same subagent once (`SendMessage`, it keeps its context). If it fails again: a haiku task is re-dispatched on sonnet; a sonnet task is finished by the lead. A fix under about 20 lines is made by the lead directly.

**Commit messages.** Wave 0 `Viewer: split the header code and add image text contracts` · Wave 1 `Viewer: joined tabs, header data, image text layout, side panel tabs` · Wave 2 `Viewer: Series tab, Header tab view model, pane image text` · Wave 3 `Viewer: image text on screen and in exports, Header tab view, docs` · Final `Viewer: remove the old overlay text path`.

## File structure

| File | Task | Responsibility |
|---|---|---|
| `ViewModels/DicomViewerViewModel.Header.cs` (new) | 1, 11 | Header tab: summary, tag list, lazy tag read. |
| `Views/ViewerHeaderTab.axaml(.cs)` (new) | 1, 15 | Header tab view. |
| `Models/Imaging/ImageText.cs` (new) | 2 | Records shared by layout, canvas, renderer, view models. |
| `Services/Dicom/TechniqueFormat.cs` (new) | 2 | Units, number format and corner captions of technique values. |
| `Models/Imaging/SidePanelMode.cs`, `Styles/Theme.axaml` | 2 | `SidePanelTab`; docked width 400. |
| `Styles/Controls.axaml` | 3 | Joined tabs for `TabControl.Strip`. |
| `Services/Dicom/DicomFileReader.cs`, `DicomHeader.cs` | 2, 4 | Tag row depth, group, binary flag; lossy flag; Patient Orientation. |
| `Services/Dicom/DicomHeaderSummary.cs` (new) | 5 | Summary sections from a header. |
| `Models/Imaging/ImageGeometry.cs` | 6 | `EdgeLettersOf`. |
| `Models/Imaging/Annotation.cs` | 7, 18 | `LabelLines`, `Shapes`, `LabelRequestFor`. |
| `Models/Imaging/ImageTextLayout.cs` (new) | 8 | `Arrange`, `ScaleBarLengthMm`. |
| `ViewModels/DicomViewerViewModel.Panels.cs`, `.cs`, `.Sync.cs`, `.Saved.cs` | 9, 12, 14 | Selected tab and auto-switch (9); `ShowImageText` (12); `BuildPng` (14). |
| `Views/ViewerSeriesTab.axaml(.cs)` (new), `Views/ViewerFileDrop.cs` (new), `Views/ViewerSidePanelView.axaml(.cs)`, `Views/DicomViewerView.axaml(.cs)`, `Views/ViewerSidePanelWindow.axaml.cs` | 9, 10, 13 | Series tab, tab row buttons, status line, file drops (10); canvas binding, ribbon button, key T (13). |
| `ViewModels/ViewerPaneViewModel.cs`, `ViewerRibbonLayout.cs` | 9, 12 | Empty-pane wording (9); `ImageText`, ribbon entry (12). |
| `Controls/DicomImageCanvas*.cs`, `OverlayPalette.cs`, `Views/BlackoutEditorView.axaml` | 13 | Draw the plan; `ShowImageText`. |
| `Services/Imaging/ImageRenderer.cs`, `ReportImages.cs` | 14 | Draw the plan in exports. |

---

## Wave 0

### Task 1: Moves (haiku) — no behaviour change

**Files:**
- Create: `ViewModels/DicomViewerViewModel.Header.cs`, `Views/ViewerHeaderTab.axaml`, `Views/ViewerHeaderTab.axaml.cs`
- Modify: `ViewModels/DicomViewerViewModel.Panels.cs`, `Views/ViewerSidePanelView.axaml:70-90`

**Interfaces:**
- Produces: partial class file `DicomViewerViewModel.Header.cs`; `UserControl` `Olympus_2.Views.ViewerHeaderTab` (`x:DataType="vm:DicomViewerViewModel"`, data context inherited); `private void HeaderViewChanged() { }` (empty) in `Header.cs`.

- [ ] **Step 1:** Create `DicomViewerViewModel.Header.cs` (`namespace Olympus_2.ViewModels; public sealed partial class DicomViewerViewModel`). Move into it, verbatim, from `Panels.cs`: the fields `_allHeaderRows` and `_headerPath`; `HeaderRows`, `HasNoHeaderRows`, `HeaderFilter`; `HeaderReader`, `HeaderTask`; and the whole `// --- header` region (`_headerDelay`, `RefreshHeader`, `DelayedHeaderAsync`, `LoadHeaderAsync`, `OnHeaderFilterChanged`, `ApplyHeaderFilter`). Copy the `using` lines they need. Add at the end: `/// <summary>Called when the side panel's selected tab changes.</summary> private void HeaderViewChanged() { }`.
- [ ] **Step 2:** Create `ViewerHeaderTab` as a `UserControl` whose content is the `Grid` now inside `<TabItem Header="Header">` in `ViewerSidePanelView.axaml`, with the same `xmlns` prefixes it uses (`vm`, `dicom`). Code-behind: constructor calling `InitializeComponent()` only.
- [ ] **Step 3:** In `ViewerSidePanelView.axaml` add `xmlns:views="clr-namespace:Olympus_2.Views"` and replace that `Grid` with `<views:ViewerHeaderTab />`.

No new tests: the gate's existing tests prove nothing changed.

### Task 2: Contracts (haiku)

**Files:**
- Create: `Models/Imaging/ImageText.cs`, `Services/Dicom/TechniqueFormat.cs`, `Tests/Olympus_2.Tests/Imaging/TechniqueFormatTests.cs`
- Modify: `Models/Imaging/SidePanelMode.cs`, `Styles/Theme.axaml:391`, `Services/Dicom/DicomHeader.cs`, `Services/Dicom/DicomFileReader.cs:14`, `Tests/Olympus_2.Tests/Imaging/SidePanelLayoutTests.cs:12`

**Interfaces — Produces:**

- [ ] **Step 1:** Create `Models/Imaging/ImageText.cs` with exactly these declarations (add `<summary>` comments):

```csharp
namespace Olympus_2.Models.Imaging;

public sealed record LabelLine(string Caption, string Value);
public sealed record EdgeLetters(string Left, string Right, string Top, string Bottom);

public readonly record struct TextRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public bool Intersects(TextRect o) => X < o.Right && o.X < Right && Y < o.Bottom && o.Y < Bottom;
}

public enum TextAccent { None, Measurement, Selection }
public sealed record TextRun(string Text, double X, double Y, double FontSize, bool Semibold = false, bool Dim = false);
public sealed record TextBlockPlan(TextRect Box, IReadOnlyList<TextRun> Runs, TextAccent Accent = TextAccent.None);
public sealed record LeaderPlan(double X1, double Y1, double X2, double Y2, TextAccent Accent);
public sealed record ScaleBarPlan(double X1, double X2, double Y, double TickHeight, double LengthMm);
public sealed record LabelRequest(TextRect ShapeBounds, string? Name, IReadOnlyList<LabelLine> Lines, bool Selected);
public delegate (double Width, double Height) MeasureText(string text, double fontSize, bool semibold);

public sealed record ImageTextContent
{
    public string Title { get; init; } = string.Empty;
    public string StudyDate { get; init; } = string.Empty;
    public IReadOnlyList<string> Markers { get; init; } = Array.Empty<string>();
    public string SliceCounter { get; init; } = string.Empty;
    public string WidestSliceCounter { get; init; } = string.Empty;
    public string Position { get; init; } = string.Empty;
    public IReadOnlyList<string> Technique { get; init; } = Array.Empty<string>();
    public string Window { get; init; } = string.Empty;
    public string? PresetName { get; init; }
    public string? Zoom { get; init; }
    public EdgeLetters? Letters { get; init; }
    public double? MmPerPixel { get; init; }
    public bool ShowText { get; init; } = true;
}

public sealed record ImageTextPlan
{
    public TextBlockPlan? TopLeft { get; init; }
    public TextBlockPlan? TopRight { get; init; }
    public TextBlockPlan? BottomLeft { get; init; }
    public TextBlockPlan? BottomRight { get; init; }
    public IReadOnlyList<TextBlockPlan> Letters { get; init; } = Array.Empty<TextBlockPlan>();
    public ScaleBarPlan? ScaleBar { get; init; }
    public TextBlockPlan? ScaleBarLabel { get; init; }
    /// One entry per label request, in the same order; null where the request has no label.
    public IReadOnlyList<TextBlockPlan?> Labels { get; init; } = Array.Empty<TextBlockPlan?>();
    public IReadOnlyList<LeaderPlan> Leaders { get; init; } = Array.Empty<LeaderPlan>();
    public static readonly ImageTextPlan Empty = new();
}
```

- [ ] **Step 2:** `SidePanelMode.cs`: add `public enum SidePanelTab { Series, Measurements, Profile, Header }`; change `Docked` to `400`. `Theme.axaml`: `SidePanelWidth` to `400`. `SidePanelLayoutTests.cs`: `[InlineData(700, 360)]` becomes `[InlineData(700, 400)]`.
- [ ] **Step 3:** `DicomHeader.cs`: add to `DicomHeader` `public bool IsLossy { get; init; }` and `public string? TransferSyntaxName { get; init; }`; give `DicomImageInfo` a body `{ public string? PatientOrientation { get; init; } }`. `DicomFileReader.cs`: give `DicomTagRow` a body with `public int Depth { get; init; }`, `public string Group { get; init; } = "Other";`, `public bool IsBinary { get; init; }`, `public bool IsSequence { get; init; }`. Declarations only; Task 4 fills them.
- [ ] **Step 4:** Write `TechniqueFormatTests.cs` (`[Fact]`, class `TechniqueFormatTests`):

```csharp
[Theory]
[InlineData("kVp", "120.0", "120 kV")]
[InlineData("mA", "250", "250 mA")]
[InlineData("Exposure (mAs)", "200", "200 mAs")]
[InlineData("Slice thickness", "5.00", "5 mm")]
[InlineData("Flip angle", "90", "90°")]
[InlineData("Field strength", "1.5", "1.5 T")]
[InlineData("Kernel", "Hr40", "Hr40")]
[InlineData("kVp", "abc", "abc")]
public void Value(string name, string raw, string expected) => Assert.Equal(expected, TechniqueFormat.Value(name, raw));

[Theory]
[InlineData("kVp", "120", "120 kV")]
[InlineData("Slice thickness", "5", "Slice 5 mm")]
[InlineData("Flip angle", "90", "Flip 90°")]
[InlineData("TR", "500", "TR 500 ms")]
[InlineData("CTDIvol", "12.3", "CTDIvol 12.3 mGy")]
[InlineData("Pitch", "0.8", "Pitch 0.8")]
[InlineData("Sequence", "SE", "SE")]
public void Corner(string name, string raw, string expected) => Assert.Equal(expected, TechniqueFormat.Corner(name, raw));

[Fact]
public void A_comma_decimal_culture_shows_a_comma()   // set CultureInfo.CurrentCulture to de-DE inside try/finally
    => Assert.Equal("120,5 kV", TechniqueFormat.Value("kVp", "120.5"));

[Fact]
public void Corner_order_starts_with_kvp_and_has_every_technique_entry()
{
    Assert.Equal("kVp", TechniqueFormat.CornerOrder[0]);
    Assert.Equal(15, TechniqueFormat.CornerOrder.Count);
}
```

- [ ] **Step 5:** Implement `public static class TechniqueFormat` in `Services/Dicom/`:
  - `public static readonly IReadOnlyList<string> CornerOrder` = kVp, mA, Exposure (mAs), Sequence, TR, TE, TI, Flip angle, Kernel, Slice thickness, CTDIvol, Pitch, FOV, Field strength, Coil.
  - `public static string Unit(string name)`: kVp `kV`; mA `mA`; Exposure (mAs) `mAs`; CTDIvol `mGy`; Slice thickness, FOV `mm`; TR, TE, TI `ms`; Flip angle `°`; Field strength `T`; otherwise empty.
  - `public static string Value(string name, string raw)`: parse `raw` with `CultureInfo.InvariantCulture`; if it parses, format `"0.###"` in the current culture, then a space and the unit (no space before `°`, nothing when the unit is empty); if it does not parse, return `raw`.
  - `public static string Corner(string name, string raw)`: `Value` with a caption in front — none for kVp, mA, Exposure (mAs), Kernel, Sequence, Coil, Field strength; `Slice` for Slice thickness; `Flip` for Flip angle; the name itself for the rest.

---

## Wave 1

### Task 3: Joined tabs (sonnet)

**Files:**
- Modify: `Styles/Controls.axaml:272-310`
- Test: `Tests/Olympus_2.Tests/Views/SharedStyleTests.cs`, `Tests/Olympus_2.Tests/Services/ThemeServiceTests.cs`

**Interfaces:** Consumes nothing. Produces the look of every `TabControl Classes="Strip"` (the ribbon and the side panel); no new class names.

- [ ] **Step 1:** Tests in `SharedStyleTests.cs`, using its `Show`, `Token` and `Colour` helpers and a `TabControl` with `Classes="Strip"` and three `TabItem`s inside a `Border Classes="Panel"`:
  - `Selected_strip_tab_joins_the_content`: the selected item's inner template border (name it `PART_TabBorder`) has `Background == Token("CardBackgroundColor")`, `BorderBrush` colour `== Token("PrimaryColor")`, `BorderThickness == new Thickness(0, 2, 0, 0)`; its outer template border (name it `PART_TabSides`) has `BorderBrush` colour `== Token("BorderColor")` and `BorderThickness == new Thickness(1, 0, 1, 0)`; the item's `Foreground` colour `== Token("ForegroundColor")`.
  - `Unselected_strip_tab_is_muted`: an unselected item's `PART_TabBorder.Background` is null or transparent and its `Foreground` colour `== Token("MutedForegroundColor")`.
  - `Strip_tabs_keep_their_width_when_the_selection_changes`: record each item's `Bounds.Width`, select another tab, run jobs, widths are equal.
- [ ] **Step 2:** Test in `ThemeServiceTests.cs`, `Strip_tab_text_has_enough_contrast_in_every_theme`: for each built-in theme (the file's existing loop over `BuiltIn` with `ThemeService.Build`), the WCAG contrast ratio of `ForegroundColor` on `CardBackgroundColor` and of `MutedForegroundColor` on `SurfaceInsetColor` is at least 4.5. Add a private `Contrast(Color a, Color b)` helper (relative luminance, `(L1 + 0.05) / (L2 + 0.05)`).
- [ ] **Step 3:** In `Controls.axaml`, change the `TabControl.Strip` template: put the tab strip's `ScrollViewer` inside a `Panel` whose first child is a `Border` with `Background="{DynamicResource SurfaceInsetColor}"`, `BorderBrush="{DynamicResource BorderColor}"`, `BorderThickness="0,0,0,1"`, so the line is drawn under the headers. Add `Style Selector="TabControl.Strip TabItem"` with its own `ControlTemplate`: an outer `Border Name="PART_TabSides"` (`BorderThickness="1,0,1,0"`, transparent brush) around an inner `Border Name="PART_TabBorder"` (`BorderThickness="0,2,0,0"`, transparent brush and background, padding `{DynamicResource PanelHeaderPadding}`) around a `ContentPresenter` for `Header`. `Foreground` is `MutedForegroundColor` and `FontWeight` is the same in every state. `:pointerover` sets `Foreground` to `ForegroundColor`. `:selected` sets `PART_TabBorder` `Background` to `CardBackgroundColor` and its `BorderBrush` to `PrimaryColor`, `PART_TabSides` `BorderBrush` to `BorderColor`, and `Foreground` to `ForegroundColor`. `:focus-visible` keeps a focus ring.

Gate note for the lead: if Step 2 fails for a theme, apply the spec's fallback (inactive `Foreground` `ForegroundColor`) and change the two assertions that name `MutedForegroundColor`.

### Task 4: Tag rows and header fields (haiku)

**Files:**
- Modify: `Services/Dicom/DicomFileReader.cs:86-162` (`BuildHeader`, `ImageInfo`) and `:201-250` (`ReadTags`, `AddRows`, `ValueText`)
- Test: `Tests/Olympus_2.Tests/Imaging/DicomFileReaderTests.cs`

**Interfaces:**
- Consumes: the properties declared in Task 2 Step 3.
- Produces: `DicomTagRow.Tag` is `"(gggg,eeee)"` with no `"> "` prefix; `Depth`, `Group`, `IsBinary`, `IsSequence` filled; binary values read `"Binary, N bytes"` (N with the current culture's thousands separator, format `"N0"`); `DicomHeader.IsLossy`, `TransferSyntaxName`; `DicomImageInfo.PatientOrientation` from `DicomTag.PatientOrientation`. Group names, exactly: `File information` (0002), `Identification` (0008), `Patient` (0010), `Acquisition` (0018), `Position` (0020), `Image` (0028), `Pixel data` (7FE0), `Private` (odd group number), `Other`. A nested element takes the group of its top-level sequence.

- [ ] **Step 1:** Tests (write a CT dataset with `SyntheticDicom.CtSlice()`, add to it a private element `(0009,1001)`, and a sequence `DicomTag.ReferencedImageSequence` holding one item that holds a second sequence with one item, then save and read):
  - `ReadTags_gives_depth_and_group`: KVP row `Depth == 0`, `Group == "Acquisition"`; the inner item's element `Depth == 2` and `Group == "Identification"`; no `Tag` starts with `">"`.
  - `ReadTags_marks_private_and_binary`: the private row `Group == "Private"`; the Pixel Data row `IsBinary` and `Value.StartsWith("Binary, ")`; the sequence row `IsSequence` and `Value == "1 item(s)"`.
  - `Header_has_transfer_syntax_and_patient_orientation`: a dataset with `PatientOrientation` `"L\\F"` gives `Image.PatientOrientation == "L\\F"`; `IsLossy == false` and `TransferSyntaxName` not empty for the default syntax.
- [ ] **Step 2:** Implement. `AddRows` gains a `string? group` parameter (null at depth 0, then the top-level sequence's group). `IsLossy` and the name come from the file's `DicomTransferSyntax` (`IsLossy`, `UID.Name`).

### Task 5: Header summary (haiku)

**Files:**
- Create: `Services/Dicom/DicomHeaderSummary.cs`, `Tests/Olympus_2.Tests/Imaging/DicomHeaderSummaryTests.cs`
- Read first: `Services/Dicom/DicomHeader.cs`, `Services/Dicom/DicomTagMap.cs` (units of the quantities)

**Interfaces:**
- Consumes: `TechniqueFormat.Value` (Task 2); `DicomHeader.IsLossy`, `TransferSyntaxName` (Task 2).
- Produces:

```csharp
public sealed record HeaderSummaryRow(string Label, string Value, bool IsWarning = false);
public sealed record HeaderSummarySection(string Title, IReadOnlyList<HeaderSummaryRow> Rows);
public static class DicomHeaderSummary
{
    public static IReadOnlyList<HeaderSummarySection> Build(DicomHeader header, int sliceNumber, int sliceCount, string positionText);
    public static string ToText(IReadOnlyList<HeaderSummarySection> sections);   // title line, then "Label\tValue" lines
}
```

Sections and row labels, in order (a row with no value is left out; a section with no rows is left out):
**Series** — Description, Modality, Study date (`yyyy-MM-dd`), Study, Series number, Image (`"n of N"`). **Device** — Model (`Manufacturer` and `Model` joined by a space), Station, Serial number. **Technique** — every `Image.Technique` entry except `CTDIvol`, label = its name, value = `TechniqueFormat.Value`. **Dose** — CTDIvol, KAP, Organ dose, Entrance dose, Exposure time, Compression force, Body part thickness, Radionuclide, Administered activity (numbers `"0.###"`, current culture, with the unit `DicomTagMap` uses). **Image** — Matrix (`"columns × rows"`), Pixel spacing (`"r × c mm"`), Slice position (`positionText`), Bits stored, Rescale (`"slope s, intercept i (type)"`, type left out when null), Photometric, Transfer syntax (warning when `IsLossy`), Burned-in annotation (warning when `"YES"`). Never the patient name or ID.

- [ ] **Step 1:** Tests (header from `DicomFileReader.Read` of a saved `SyntheticDicom.CtSlice()`):
  - `Ct_summary_has_technique_dose_and_image`: Technique has `("kVp", "120 kV")`; Dose has a `CTDIvol` row starting `"12.3"`; Technique has no `CTDIvol` row; Image has `("Matrix", "64 × 64")` and `("Pixel spacing", "0.5 × 0.5 mm")`; Series has `("Image", "2 of 4")` for `Build(h, 2, 4, "")`.
  - `Empty_rows_and_sections_are_left_out`: `h with { Manufacturer = null, Model = null, StationName = null, DeviceSerial = null }` has no `Device` section; `positionText` empty gives no `Slice position` row.
  - `Lossy_and_burned_in_rows_are_warnings`: `h with { IsLossy = true, TransferSyntaxName = "JPEG Baseline", BurnedInAnnotation = "YES" }` gives both rows `IsWarning`.
  - `Patient_fields_are_never_in_the_summary`: `h with { PatientName = "DOE^JOHN", PatientId = "123" }`: no row's value contains `"DOE"` or equals `"123"`.
  - `A_header_without_an_image_has_no_image_section_and_does_not_throw`: `h with { Image = null }`.
  - `ToText_lists_sections_and_tab_separated_rows`: contains `"Technique"` on its own line and `"kVp\t120 kV"`.
- [ ] **Step 2:** Implement.

### Task 6: Orientation letters (haiku)

**Files:**
- Modify: `Models/Imaging/ImageGeometry.cs`
- Create: `Tests/Olympus_2.Tests/Imaging/EdgeLettersTests.cs`

**Interfaces:** Consumes `EdgeLetters` (Task 2). Produces `public static EdgeLetters? EdgeLettersOf(double[]? orientation, string? patientOrientation)`.

Rule: with a 6-value `orientation`, the right edge is the direction of values 0–2 (row vector), the bottom edge the direction of values 3–5 (column vector). Axis letters: +x `L`, −x `R`, +y `P`, −y `A`, +z `H`, −z `F`. The letter of the largest component comes first; a second letter is added when its component's size is at least 0.5. Left and top are the opposites letter by letter (`L`↔`R`, `A`↔`P`, `H`↔`F`). Without `orientation`, `patientOrientation` is two values split by `\`: the first is the right edge, the second the bottom edge; each must be made only of those six letters. Otherwise null.

- [ ] **Step 1:** Tests:

```csharp
[Fact] public void Axial() => Assert.Equal(new EdgeLetters("R", "L", "A", "P"), ImageGeometry.EdgeLettersOf(new double[] { 1, 0, 0, 0, 1, 0 }, null));
[Fact] public void Sagittal() => Assert.Equal(new EdgeLetters("A", "P", "H", "F"), ImageGeometry.EdgeLettersOf(new double[] { 0, 1, 0, 0, 0, -1 }, null));
[Fact] public void Coronal() => Assert.Equal(new EdgeLetters("R", "L", "H", "F"), ImageGeometry.EdgeLettersOf(new double[] { 1, 0, 0, 0, 0, -1 }, null));
[Fact] public void Oblique_has_two_letters() => Assert.Equal(new EdgeLetters("RA", "LP", "AL", "PR"), ImageGeometry.EdgeLettersOf(new double[] { 0.8, 0.6, 0, -0.6, 0.8, 0 }, null));
[Fact] public void Patient_orientation_is_used_without_image_orientation() => Assert.Equal(new EdgeLetters("R", "L", "H", "F"), ImageGeometry.EdgeLettersOf(null, "L\\F"));
[Fact] public void Image_orientation_wins() => Assert.Equal("L", ImageGeometry.EdgeLettersOf(new double[] { 1, 0, 0, 0, 1, 0 }, "A\\F")!.Right);
[Theory] [InlineData(null)] [InlineData("")] [InlineData("X\\Y")] [InlineData("L")]
public void Unknown_orientation_gives_none(string? text) => Assert.Null(ImageGeometry.EdgeLettersOf(null, text));
```

- [ ] **Step 2:** Implement.

### Task 7: Label lines and shapes (haiku)

**Files:**
- Modify: `Models/Imaging/Annotation.cs`
- Create: `Tests/Olympus_2.Tests/Imaging/MeasurementLabelTests.cs`
- Read for style: `Tests/Olympus_2.Tests/Imaging/OverlayAndRendererTests.cs:1-60` (its `Make` and `Disc` helpers; copy them)

**Interfaces:**
- Consumes: `LabelLine`, `LabelRequest`, `TextRect` (Task 2).
- Produces, all additive (`OverlayLayout.Build`, `OverlayText`, `ValueText`, `DetailText` stay unchanged):
  - `Annotation.LabelLines` (`IReadOnlyList<LabelLine>`, empty by default): set at the end of `Measure`, emptied in `ClearMeasurement`.
  - `public sealed record OverlayCross(PixelPoint Centre, bool Highlighted) : OverlayPrimitive(Highlighted);`
  - `bool Dashed = false` as a last optional parameter of `OverlayLine`, `OverlayEllipse`, `OverlayPolygon`.
  - `public static IReadOnlyList<OverlayPrimitive> Shapes(Annotation a)` on `OverlayLayout`: as `Build` without the `OverlayText`; a probe is one `OverlayCross`; every shape of an annotation with `MirrorOf` set has `Dashed = true`.
  - `public static LabelRequest? LabelRequestFor(Annotation a, Func<PixelPoint, (double X, double Y)> toScreen)` on `OverlayLayout`: null when `a.Points` or `a.LabelLines` is empty; `ShapeBounds` is the bounding box of the mapped points; `Name` is `a.Label` when it is not blank and the kind is not `Text`, else null; `Selected` is `a.IsSelected`.

Lines per kind: Distance `("", "<value>")`; Angle `("", "90.0°")`; Ellipse, Rectangle, Freehand `("Mean", "<mean><units>")`, `("SD", "<sd>")`, `("Area", "<area> mm²")` when the area is known, then `("Δ", <the text of Suffix after "Δ", trimmed>)` when `Suffix` is not null; with no pixels one line `("", "No pixels")`; Profile `("Length", "<length> <unit>")`, `("FWHM", "<w> <unit>")` or `("FWHM", "—")`; Probe `("", <ValueText>)`; Text `("", Label)`. Values use the formats `Measure` already uses.

- [ ] **Step 1:** Tests:
  - `Roi_has_mean_sd_and_area_lines`: ellipse `(4,4)-(8,8)` measured on `Disc()`: captions are `Mean`, `SD`, `Area` in that order.
  - `Mirrored_roi_has_a_delta_line`: `Suffix = "  Δ 1.2"` before `Measure`: last line is `new LabelLine("Δ", "1.2")`.
  - `Distance_angle_probe_and_note_have_one_line_without_a_caption`.
  - `Clearing_a_measurement_clears_its_lines`.
  - `Shapes_has_no_text_and_a_cross_for_a_probe`: `Shapes(probe)` is a single `OverlayCross`; `Shapes(ellipse)` holds no `OverlayText`.
  - `Shapes_of_a_mirrored_roi_are_dashed`.
  - `Label_request_has_the_name_and_the_screen_bounds`: `Label = "Water"`, `toScreen = p => (p.X * 2, p.Y * 2)`, ellipse `(4,4)-(8,8)`: `Name == "Water"`, `ShapeBounds == new TextRect(8, 8, 8, 8)`.
  - `A_note_has_no_name_line` and `An_unmeasured_annotation_has_no_label_request`.
- [ ] **Step 2:** Implement.

### Task 8: Image text layout (sonnet)

**Files:**
- Create: `Models/Imaging/ImageTextLayout.cs`, `Tests/Olympus_2.Tests/Imaging/ImageTextLayoutTests.cs`

**Interfaces:**
- Consumes: every type of Task 2 Step 1.
- Produces:

```csharp
public static class ImageTextLayout
{
    public static ImageTextPlan Arrange(ImageTextContent content, IReadOnlyList<LabelRequest> labels,
        double width, double height, double pixelsPerImagePixel, double unit, MeasureText measure);
    public static double? ScaleBarLengthMm(double paneWidth, double pixelsPerMm, double unit);
}
```

`unit` is 1 on screen and the export scale in exports; every length below is multiplied by it, and every width or height threshold is compared with `width / unit` or `height / unit`.

Rules (spec §6.2–6.5), with these constants: inset 8; gap between blocks 12; box padding 6 across, 4 down; text 12, title 13 semibold; label gap 8; label edge inset 4; minimum title width 96; compact pane width 320; tiny pane 200 wide or 140 high; scale bar at most 25 % of the width and at least 40 long; tick height 6.

1. `!content.ShowText`, or `width <= 0`, or `height <= 0`: return `ImageTextPlan.Empty`.
2. **Corner blocks.** Top-left: the title (semibold 13), then one line of `StudyDate` and `Markers` joined by two spaces (left out when both are empty). Top-right: `SliceCounter`, then `Position` (left out when empty); its box is at least as wide as `WidestSliceCounter` measures. Bottom-left: `Technique` items joined with `" · "`, packed in order into at most 3 lines, each at most 45 % of `width`; an item that fits on no line is dropped with all after it. Bottom-right: `Window`, then `" · " + PresetName` when not null; then `Zoom` when not null. Right-hand blocks are right-aligned. A block with no lines is null.
3. **Narrow panes.** While the left and right blocks of a row are closer than the gap, or a top block and a bottom block overlap, apply the next step: (a) trim the title with `…` to no less than 96; (b) technique lines 3 → 2 → 1 → none; (c) drop the preset name; (d) drop the scale bar; (e) drop the study date, keeping markers; (f) tiny pane: only the title and the slice counter.
4. **Letters.** With `content.Letters`: one block per edge, semibold 12, centred on the edge, inset 8. A letter block that intersects a corner block is left out.
5. **Scale bar.** With `MmPerPixel`: `ScaleBarLengthMm(width, pixelsPerImagePixel / MmPerPixel, unit)` — the largest of 1, 2, 5, 10, 20, 50, 100, 200, 500 whose bar is at most 25 % of `paneWidth`, null when that bar is shorter than 40. The bar is centred at the bottom, inset 8; its label `"<n> mm"` is centred above it; the bottom letter moves above the label.
6. **Labels,** for each request in order. Lines: `Name` (semibold) first when not null, then each `LabelLine` (caption `Dim`, values in a second column aligned across lines; a line with an empty caption spans both columns). Compact pane: only the name and the first line. A box wider than `width − 2 × 4` has its runs trimmed with `…` to fit. A request whose `ShapeBounds` does not intersect the pane gives null. Places tried, with `B = ShapeBounds`: right (`B.Right + 8`, `B.Y`), below (`B.X`, `B.Bottom + 8`), above (`B.X`, `B.Y − 8 − height`), left (`B.X − 8 − width`, `B.Y`). Take the first that lies inside the pane (4 in) and intersects no corner block, letter, scale bar label or earlier label. If none, take the first place moved inside the pane. `Accent` is `Selection` when `Selected`, else `Measurement`.
7. **Leaders.** When a label is not at the first place unmoved: one `LeaderPlan` from the point of the label box nearest to `B` to the point of `B` nearest to the label box, with the label's accent.

- [ ] **Step 1:** Tests, with `static readonly MeasureText M = (t, size, _) => (t.Length * size * 0.5, size * 1.25);` and a helper `Content()` returning title `"CT · Head 5 mm"`, study date `"2026-11-03"`, counter `"12 / 40"`, widest `"40 / 40"`, position `"z = -42.5 mm"`, technique `["120 kV", "250 mA", "Hr40", "Slice 5 mm"]`, window `"W 400  L 40"`, preset `"Soft tissue"`, zoom `"Zoom 120 %"`, letters `("R", "L", "A", "P")`, `MmPerPixel = 0.5`:
  - `All_four_corners_and_no_overlaps_in_a_large_pane` (900 × 700): the four corner blocks are not null; no two of corners, letters, scale bar label intersect; every box lies inside `0..width`, `0..height`.
  - `[Theory] No_overlaps_at_common_pane_sizes` — `(1560, 900)`, `(770, 900)`, `(770, 440)`, `(330, 300)`, `(288, 500)`: no two blocks intersect.
  - `Narrow_pane_drops_technique_before_the_preset_name`: for every width from 900 down to 210 in steps of 10 (height 500): whenever no run of `BottomRight` contains `"Soft tissue"`, `BottomLeft` is null; and at 900 both are present.
  - Unless a test says otherwise, a label request has the lines `[new LabelLine("", "42.5 mm")]`, no name, not selected.
  - `Tiny_pane_keeps_only_title_and_counter` (180 × 120): `BottomLeft`, `BottomRight`, `ScaleBar` null; `TopLeft` has one run; `TopRight` has one run.
  - `Counter_block_keeps_its_width` : `TopRight.Box.Width` is equal for counters `"1 / 40"` and `"40 / 40"` with position empty.
  - `Text_hidden_or_empty_pane_gives_the_empty_plan`: `ShowText = false`; width 0; height 0 → `Same(ImageTextPlan.Empty, plan)`.
  - `No_geometry_gives_no_letters_and_no_scale_bar`: `Letters = null`, `MmPerPixel = null`, `Position = ""`: `Letters` empty, `ScaleBar` null, `TopRight` has one run; no exception.
  - `A_very_long_title_is_trimmed_and_stays_inside_the_pane`: title of 200 characters at 600 × 400: `TopLeft.Box.Right <= 600`, first run ends with `"…"`.
  - `[Theory] Scale_bar_length` — `(800, 2.0, 1) → 100`, `(800, 0.5, 1) → 200`, `(800, 10, 1) → 20`, `(100, 2.0, 1) → null`, `(1600, 4.0, 2) → 100`.
  - `Label_goes_right_of_its_shape_without_a_leader`: one request, `ShapeBounds (300, 300, 60, 40)`, pane 900 × 700: `Labels[0].Box.X == 368`, `Box.Y == 300`, `Leaders` empty.
  - `Label_moves_below_when_the_right_is_off_the_pane`: `ShapeBounds (840, 300, 50, 40)`: `Box.Y == 348`, one leader.
  - `Second_label_avoids_the_first`: two requests with the same `ShapeBounds`: the boxes do not intersect.
  - `Label_avoids_the_corner_text`: `ShapeBounds (2, 2, 4, 4)`: the label does not intersect `TopLeft.Box`.
  - `Selection_does_not_move_labels`: two requests; flipping `Selected` on either gives the same boxes; the selected one has `TextAccent.Selection`.
  - `Compact_pane_shortens_the_label` (300 × 300): a request with name and three lines gives 2 lines of runs (name, first line).
  - `A_shape_outside_the_pane_has_no_label`: `ShapeBounds (-200, -200, 50, 50)` → `Labels[0]` null.
  - `A_label_wider_than_the_pane_is_trimmed`: a 200-character note at 300 × 300: `Box.Width <= 292`.
- [ ] **Step 2:** Implement.

### Task 9: Side panel view model (sonnet)

**Files:**
- Modify: `ViewModels/DicomViewerViewModel.Panels.cs:69-70,103-105`, `ViewModels/DicomViewerViewModel.cs:119-176,248-261`, `ViewModels/DicomViewerViewModel.Sync.cs:105-107`, `ViewModels/DicomViewerViewModel.Saved.cs:46`, `ViewModels/ViewerPaneViewModel.cs:105`, `Views/ViewerSidePanelView.axaml:34-35`
- Create: `Tests/Olympus_2.Tests/Imaging/SidePanelTabTests.cs`
- Modify test: `Tests/Olympus_2.Tests/Imaging/ViewerPolishTests.cs:250-271`
- Read for patterns: `ViewerPolishTests.cs:156-168` (`Viewer`), `Tests/Olympus_2.Tests/Views/DicomViewerWindowTests.cs:1-60` (a hosted view model)

**Interfaces:**
- Consumes: `SidePanelTab` (Task 2); `HeaderViewChanged()` (Task 1).
- Produces on `DicomViewerViewModel`: `SidePanelTab SelectedSideTab` (observable; default `Series`; set to `Measurements` in the hosted constructor after `IsHosted = true`); `int SelectedSideTabIndex` (get `(int)SelectedSideTab`; set ignores negative values); `bool HasNoSeries` (raised when `Series` changes); `SidePanelWindowTitle` = `"<pane title> · Side panel"` or `"Side panel"`. `ViewerPaneViewModel.Title` with no series: `"Drag a series here from the Series tab, or double-click it."`.

Behaviour: `OnSelectedSideTabChanged`: when `IsHosted` and the value is `Series`, set `Measurements` and return; otherwise raise `SelectedSideTabIndex` and call `HeaderViewChanged()`. `ImportPathsAsync` sets `Series` right after `IsImporting = true` and again after the series are added when `result.Series.Count > 0`. `OnAnnotationCompleted`, before its existing guard: when the sender is `ActivePane` and `a.MirrorOf` is null, set `Profile` for `AnnotationKind.Profile`, else `Measurements`. In `ViewerSidePanelView.axaml`: bind `SelectedIndex` to `SelectedSideTabIndex` and add `<TabItem Header="Series" IsVisible="{Binding !IsHosted}" />` as the first tab (Task 10 fills it).

- [ ] **Step 1:** Tests in `SidePanelTabTests.cs` (`[AvaloniaFact]`; copy the `Viewer` helper):
  - `The_page_opens_on_the_series_tab`; `A_viewer_window_opens_on_measurements_and_never_shows_series` (set `Series`, still `Measurements`).
  - `An_import_shows_the_series_tab`: set `Header`, import, `Series`.
  - `An_import_that_reads_nothing_still_shows_the_series_tab` (an empty folder).
  - `A_finished_measurement_shows_measurements`: set `Header`; `pane.BeginShape(ViewerTool.Distance, new PixelPoint(5, 5)); pane.EndShape(new PixelPoint(20, 5));` → `Measurements`.
  - `A_finished_profile_shows_profile`.
  - `A_shape_too_small_to_keep_changes_nothing`: begin and end at the same point, tab stays `Header`.
  - `Opening_a_series_selecting_a_measurement_and_changing_pane_change_nothing`.
  - `A_mirrored_roi_does_not_change_the_tab_again`: two synchronised panes, draw an ellipse in pane 0, set `Header`, then `await` pane 1's `LoadTask`: still `Header`.
  - `Has_no_series_follows_the_series_list`; `Side_panel_window_title_ends_with_side_panel`.
- [ ] **Step 2:** Update `The_side_panel_is_one_control_and_its_tab_is_kept_on_the_view_model`: `vm.SelectedSideTab = SidePanelTab.Profile; Assert.Equal(2, tabs.SelectedIndex); tabs.SelectedIndex = 3; Assert.Equal(SidePanelTab.Header, vm.SelectedSideTab);`.
- [ ] **Step 3:** Implement.

---

## Wave 2

### Task 10: Side panel views (sonnet)

**Files:**
- Create: `Views/ViewerSeriesTab.axaml`, `Views/ViewerSeriesTab.axaml.cs`, `Views/ViewerFileDrop.cs`, `Tests/Olympus_2.Tests/Views/ViewerSidePanelViewTests.cs`
- Modify: `Views/ViewerSidePanelView.axaml`, `Views/DicomViewerView.axaml:16-21,27-30,308-392`, `Views/DicomViewerView.axaml.cs`, `Views/ViewerSidePanelWindow.axaml.cs`
- Modify tests: `Tests/Olympus_2.Tests/Views/DicomViewerWindowTests.cs`, `Tests/Olympus_2.Tests/Imaging/ViewerPolishTests.cs:273-300`

**Interfaces:**
- Consumes: Task 9's members; `ImportFilesCommand`, `ImportFolderCommand`, `CancelImportCommand`, `IsImporting`, `ImportProgress`, `Series`, `SelectedSeries`, `ActiveSeriesItem`, `HasSkipped`, `SkippedHeader`, `Skipped`, `ClearSkippedCommand`, `StatusText`, `OpenInPane`, `ImportDroppedAsync`; `SeriesPicker.PairsEqual` and the `Rectangle.PickerCurrentEdge` style (`Controls/SeriesPicker.axaml:24-31`).
- Produces: `UserControl` `ViewerSeriesTab` holding `ListBox x:Name="SeriesList"`; `TextBlock x:Name="StatusLine"` in the ribbon's grid; `PageBody` with `ColumnDefinitions="*,Auto"`; `internal static class ViewerFileDrop { public static void Attach(Control target, Func<DicomViewerViewModel?> viewModel); }`.

- [ ] **Step 1:** Tests in `ViewerSidePanelViewTests.cs` (`[AvaloniaFact]`; copy `Viewer` and `Show` from `ViewerPolishTests`):
  - `Tab_headers_are_series_measurements_profile_header`.
  - `The_series_list_is_in_the_series_tab_and_nothing_is_left_of_the_panes`: the `ListBox` named `SeriesList` has a `ViewerSeriesTab` ancestor; `PageBody.ColumnDefinitions.Count == 2`; `Grid.GetColumn(PanesColumn) == 0`.
  - `A_viewer_window_hides_the_series_tab`.
  - `The_tab_row_fits_at_the_docked_width`: after layout at 1200 × 800, the strip's `ScrollViewer` has `Extent.Width <= Viewport.Width`, and the right edge of the Header tab is left of the Expand button's left edge.
  - `The_status_line_shows_the_status_text`: `vm.StatusText = "x"` → `StatusLine.Text == "x"`, on the page and in a hosted view.
  - `The_series_in_the_active_pane_has_the_accent_edge`: exactly one visible `Rectangle` with class `PickerCurrentEdge` inside `SeriesList`.
  - `Double_clicking_a_series_opens_it_in_the_active_pane`.
  - `An_empty_series_list_shows_its_empty_state`.
- [ ] **Step 2:** Update the pop-out tests in `DicomViewerWindowTests.cs` (the series list moves with the side panel; the window title ends `"· Side panel"`). `ViewerPolishTests` expand test: unchanged assertions must still hold with the new grid.
- [ ] **Step 3:** `ViewerSeriesTab`: `Grid RowDefinitions="Auto,Auto,*,Auto,Auto"` as spec §4.2 (two `Outline` buttons with icon and text; progress row; `SeriesList` with `ImportedSeriesRowTemplate` wrapped so each row has the `PickerCurrentEdge` rectangle bound with `PairsEqual` to the row and `ActiveSeriesItem`; `EmptyState` bound to `HasNoSeries`, icon `Images`, "No series imported", hint "Import files or a folder, or drop them onto a pane."; skipped expander; hint line "Double-click a series to open it in the active pane, or drag it onto a pane."). Move to its code-behind, unchanged in behaviour, from `DicomViewerView.axaml.cs`: `_seriesPress`, `_seriesPressAt`, `_seriesPressItem`, the four `SeriesList.AddHandler` lines, `OnSeriesPointerPressed`, `OnSeriesPointerMoved`, `OnSeriesPointerEnded`, `ClearSeriesPress`, `OnSeriesDoubleTapped`; and the `ListBox#SeriesList > ListBoxItem` tooltip style.
- [ ] **Step 4:** `ViewerSidePanelView.axaml`: put `<views:ViewerSeriesTab />` in the Series tab; make the root one cell and move the four buttons (Expand, Restore width, Pop out, Dock back) to the top-right of that cell over the tab row.
- [ ] **Step 5:** `DicomViewerView.axaml`: delete the series `Border` (column 0); `PageBody` columns `*,Auto` (panes 0, `SidePanelHost` 1); add `StatusLine` to the ribbon's grid: `Classes="Hint"`, right-aligned, top, to the left of the hide-ribbon button, `TextTrimming="CharacterEllipsis"`, `MaxWidth="480"`, `ToolTip.Tip` and `Text` bound to `StatusText`.
- [ ] **Step 6:** `ViewerFileDrop.Attach` holds the page's `OnDragOver` and `OnDrop` logic; the page and `ViewerSidePanelWindow` call it (the window passes its `DataContext`).

### Task 11: Header tab view model (sonnet)

**Files:**
- Modify: `ViewModels/DicomViewerViewModel.Header.cs`
- Create: `Tests/Olympus_2.Tests/Imaging/HeaderTabTests.cs`
- Modify tests: `Tests/Olympus_2.Tests/Imaging/MeasurementToolTests.cs:160-176`, `Tests/Olympus_2.Tests/Imaging/ReviewFixTests.cs:147-163`

**Interfaces:**
- Consumes: `DicomHeaderSummary`, `HeaderSummarySection` (Task 5); `DicomTagRow.Depth`, `Group`, `IsSequence` (Task 4); `SelectedSideTab`, `HeaderViewChanged()` call (Task 9); `ActivePane`, `StatusText`.
- Produces on `DicomViewerViewModel`:
  - `IReadOnlyList<HeaderSummarySection> HeaderSummary` (observable; empty with no image), `bool HasHeaderSummary`, `string HeaderSummaryText` (`DicomHeaderSummary.ToText`), `void NotifySummaryCopied()` (sets `StatusText = "Summary copied."`).
  - `bool ShowAllTags` (observable), `ToggleAllTagsCommand`, `bool IsTagListShown` (`ShowAllTags` or a non-blank `HeaderFilter`), `bool IsTagListOnScreen` (`SelectedSideTab == SidePanelTab.Header && IsTagListShown`).
  - `ObservableCollection<HeaderItem> HeaderItems`; `public abstract record HeaderItem; public sealed record HeaderGroupItem(string Title, int Count, bool IsExpanded) : HeaderItem; public sealed record HeaderTagItem(DicomTagRow Row, bool IsExpanded) : HeaderItem;`
  - `ToggleHeaderGroupCommand` (parameter: `HeaderGroupItem`), `ToggleHeaderSequenceCommand` (parameter: `HeaderTagItem`).
  - `string HeaderCountText`: `"214 tags"` without a filter, `"12 of 214 tags"` with one.
  - `HeaderRows` stays: the tag rows that match the filter (all rows without one).

Behaviour: the summary is rebuilt in `HeaderViewChanged()` and on active pane, series or slice change, only while `SelectedSideTab == Header`, from `ActivePane.Series.FrameAt(slice).Header`, `SliceIndex + 1`, `SliceCount`, `ActivePane.PositionText`. `RefreshHeader` returns without reading unless `IsTagListOnScreen`; `HeaderViewChanged`, `OnShowAllTagsChanged` and `OnHeaderFilterChanged` call it, so the tags of the slice shown are read when the tag list comes on screen. `HeaderItems`: per group in first-seen order a `HeaderGroupItem` (count of its depth-0 rows), then, when expanded, its rows; a row with `Depth > 0` is listed only when every sequence above it is expanded. `Private` starts collapsed, other groups expanded, sequences collapsed. With a filter: every matching row, groups with matches only, all expanded.

- [ ] **Step 1:** Tests in `HeaderTabTests.cs` (`[AvaloniaFact]`; a 4-slice CT series imported, `HeaderReader` wrapped to count reads):
  - `The_summary_is_built_without_reading_the_file`: select `Header`: `HasHeaderSummary`, Technique has `kVp`, reads `== 0`.
  - `The_summary_follows_the_slice`: `Step(1)` → the Series section's `Image` row is `"2 of 4"`.
  - `The_summary_is_not_built_on_other_tabs`: on `Measurements`, `Step(1)`, `HeaderSummary` unchanged (same instance).
  - `Tags_are_read_only_while_the_tag_list_is_on_screen`: `Header` selected, `await HeaderTask`, reads `== 0`; `ShowAllTags = true`, `await HeaderTask`, reads `== 1`, `HeaderRows` not empty; select `Measurements`, `Step(1)`, `await HeaderTask`, reads `== 1`; select `Header`, `await HeaderTask`, reads `== 2`.
  - `Typing_a_filter_shows_the_tag_list_and_clearing_it_returns_to_the_summary`.
  - `Header_items_group_the_tags_with_counts_and_private_collapsed` (use a `HeaderReader` returning fixed rows: two Acquisition rows, one Private row, one sequence with one child): items are `Acquisition (2, expanded)`, its 2 rows, `Identification (1, expanded)`, the sequence row (collapsed, child absent), `Private (1, collapsed)`.
  - `Expanding_a_sequence_and_a_group_shows_their_rows`.
  - `A_filter_lists_matches_under_their_groups_and_counts_them`: `HeaderCountText == "1 of 5 tags"`.
  - `Copying_the_summary_reports_in_the_status_line`.
- [ ] **Step 2:** In the two existing tests, add `vm.SelectedSideTab = SidePanelTab.Header; vm.ShowAllTags = true;` after the import and before the first `await vm.HeaderTask`. In `Header_is_read_once_after_fast_scrolling`, keep the assertion `reads == 1`.
- [ ] **Step 3:** Implement.

### Task 12: Pane image text and the switch (sonnet)

**Files:**
- Modify: `ViewModels/ViewerPaneViewModel.cs`, `ViewModels/ViewerPaneViewModel.Saved.cs`, `ViewModels/DicomViewerViewModel.Panels.cs`, `ViewModels/ViewerRibbonLayout.cs:51-55`
- Create: `Tests/Olympus_2.Tests/Imaging/PaneImageTextTests.cs`
- Modify test: `Tests/Olympus_2.Tests/ViewModels/ViewerRibbonTests.cs`

**Interfaces:**
- Consumes: `ImageTextContent`, `EdgeLetters` (Task 2); `TechniqueFormat.CornerOrder`, `Corner` (Task 2); `ImageGeometry.EdgeLettersOf` (Task 6); `DicomImageInfo.PatientOrientation` (Task 4).
- Produces: `ViewerPaneViewModel.ImageText` (`ImageTextContent`; a new instance, with `PropertyChanged`, whenever one of its inputs changes; a default instance with no series). `DicomViewerViewModel.ShowImageText` (observable, default true), `ToggleImageTextCommand`. `ViewerRibbonLayout`: `nameof(DicomViewerViewModel.ToggleImageTextCommand)` in the Layout tab's Panes group. `TechniqueText` stays for now (the canvas still reads it until Task 13); Task 18 removes it.

Content: `Title` = `Title`; `StudyDate` = the series' study date `yyyy-MM-dd` or empty; `Markers` = `"★ Key image"` when `IsKeyImage`, `"Baseline"` when `SavedSeries?.IsBaseline == true`; `SliceCounter` = `SliceText`; `WidestSliceCounter` = `"{SliceCount} / {SliceCount}"`; `Position` = `PositionText`; `Technique` = for each name of `CornerOrder` present in the slice's `Image.Technique`, `TechniqueFormat.Corner(name, value)`; `Window` = `WindowText`; `PresetName` = `Presets.FirstOrDefault(p => p.Value == Window)?.Name`; `Zoom` = `"Zoom {Zoom * 100:0} %"` (current culture); `Letters` = `EdgeLettersOf(Image.Orientation, Image.PatientOrientation)`; `MmPerPixel` = `Image.ColumnSpacingMm`. Inputs that rebuild it: `Series`, `SliceIndex`, `SliceText`, `PositionText`, `Window`, `Zoom`, `IsKeyImage`, `SavedSeries`, and `RefreshPresets`.

- [ ] **Step 1:** Tests (`[AvaloniaFact]`, a loaded CT pane as in `ViewerPaneTests`):
  - `Content_has_title_counter_position_technique_window_and_zoom`: `Technique` contains `"120 kV"`; `SliceCounter == "1 / 4"`; `WidestSliceCounter == "4 / 4"`; `Letters == new EdgeLetters("R", "L", "A", "P")`; `MmPerPixel == 0.5`; `Zoom == "Zoom 100 %"`.
  - `Content_changes_with_slice_window_and_zoom`: after each of `Step(1)`, `SetWindow(...)`, `SetZoom(2, notify: false)` the instance is new and `PropertyChanged` named `ImageText`.
  - `A_window_matching_a_preset_names_it` and `A_custom_window_names_none`.
  - `An_image_without_geometry_has_no_letters_spacing_or_position`: a series of `SyntheticDicom.RgbSlice()`: `Letters` null, `MmPerPixel` null, `Position` empty, `SliceCounter == "1 / 1"`.
  - `A_pane_without_a_series_has_default_content`.
  - `Image_text_is_on_by_default_and_the_command_toggles_it`.
- [ ] **Step 2:** In `ViewerRibbonTests`, add `"ToggleImageTextCommand"` to the expected names of `Ribbon_hosts_every_former_toolbar_command_exactly_once`.
- [ ] **Step 3:** Implement.

---

## Wave 3

### Task 13: Canvas and page wiring (sonnet)

**Files:**
- Modify: `Controls/DicomImageCanvas.cs:143-258`, `Controls/DicomImageCanvas.Tools.cs:89-127`, `Controls/OverlayPalette.cs`, `Views/BlackoutEditorView.axaml:28`, `Views/DicomViewerView.axaml` (the Layout tab's Panes group, and the pane `DataTemplate`), `Views/DicomViewerView.axaml.cs:224-242`
- Create: `Tests/Olympus_2.Tests/Imaging/CanvasImageTextTests.cs`

**Interfaces:**
- Consumes: `ImageTextLayout.Arrange` (Task 8); `OverlayLayout.Shapes`, `LabelRequestFor`, `OverlayCross`, `Dashed` (Task 7); `ViewerPaneViewModel.ImageText`, `DicomViewerViewModel.ShowImageText`, `ToggleImageTextCommand` (Task 12).
- Produces: `DicomImageCanvas.ShowImageTextProperty` (`StyledProperty<bool>`, default true; a change redraws).

Drawing order in `Render`, after the image and black-out: shapes of unselected annotations, then of the selected one (`OverlayLayout.Shapes`; under-stroke then pen; `Dashed` uses a 4-3 dash; `OverlayCross` is four 6 px arms leaving a 2 px gap at the centre, in screen pixels); then, from `ImageTextLayout.Arrange(pane.ImageText with { ShowText = ShowImageText }, requests, Bounds.Width, Bounds.Height, Scale, 1, Measure)`: leaders, label blocks, corner blocks, letters, scale bar and its label; then the active pane border. Labels and leaders are not drawn while `!pane.IsFrameCurrent` (as annotations today); corner blocks are. A block is a `LabelBackground` box (radius 4), a 2 px left edge in the accent colour when the accent is not `None`, and its runs (white; `Dim` runs at 80 % white). The scale bar is a white line with end ticks over the dark under-stroke. `Measure` uses `FormattedText` and caches results in a dictionary keyed by text, size and weight, cleared when it holds more than 512 entries. The empty-pane message becomes "Drag a series here from the Series tab, or double-click it."

- [ ] **Step 1:** Tests (`[AvaloniaFact]`):
  - `The_canvas_has_image_text_on_by_default_and_follows_the_page`: every `DicomImageCanvas` of the page has `ShowImageText == true`; after `vm.ShowImageText = false`, false.
  - `Key_t_toggles_image_text_and_is_ignored_in_a_text_box` (use the `Press` helper pattern of `ViewerPolishTests.cs:322`).
  - `The_layout_tab_has_an_image_text_toggle`: a `ToggleButton` whose content text is `"Image text"` exists in the ribbon and its `IsChecked` follows `ShowImageText`.
  - `The_black_out_editor_draws_no_image_text`: the `DicomImageCanvas` in a `BlackoutEditorView` has `ShowImageText == false`.
  - `A_pane_renders_with_and_without_image_text`: show the page with a loaded series, add a distance, an ellipse and a probe, call `window.CaptureRenderedFrame()` with text on and off; neither throws and both frames are not null.
  - `A_pane_without_geometry_renders`: the same with an `RgbSlice` series.
- [ ] **Step 2:** Implement the canvas. `OverlayPalette`: add `LabelText` (white), `LabelDimText` (white at 80 %), `MeasurementDashed`, `SelectionDashed`, `ScaleBar` and its under-stroke.
- [ ] **Step 3:** Page: bind `ShowImageText` on the pane template's canvas to `$parent[UserControl].((vm:DicomViewerViewModel)DataContext).ShowImageText`; add a `ToggleButton` "Image text" (icon `Type`, `IsChecked` two-way to `ShowImageText`, tooltip "Show or hide the text over the images (T)") to the Layout tab's Panes group, styled like that group's other toggles; in `OnKeyDown` add `case Key.T: vm.ShowImageText = !vm.ShowImageText; break;`. `BlackoutEditorView.axaml`: `ShowImageText="False"` on its canvas.

### Task 14: Renderer and report images (sonnet)

**Files:**
- Modify: `Services/Imaging/ImageRenderer.cs:65-125`, `Services/Imaging/ReportImages.cs:98-111`, `ViewModels/DicomViewerViewModel.Sync.cs:200-207`
- Modify tests: `Tests/Olympus_2.Tests/Imaging/OverlayAndRendererTests.cs:120-129` and any other caller of `RenderPng` in `Tests/` (find with `Grep`)

**Interfaces:**
- Consumes: Tasks 7, 8, 12 as Task 13 does; `ImageGeometry.EdgeLettersOf` (Task 6).
- Produces: `public static byte[] RenderPng(ImageFrame f, WindowLevel wl, bool invert, IReadOnlyList<Annotation> annotations, ImageTextContent content, int scale = 1)`. The old overload taking `IReadOnlyList<string> cornerText` is deleted.

Drawing: as Task 13's order, with `width = f.Width * scale`, `height = f.Height * scale`, `pixelsPerImagePixel = scale`, `unit = scale`, a measurer over `SKFont` (semibold through `SKFontStyle.Bold` typeface), every length multiplied by `scale`. `BuildPng`: `pane.ImageText with { Zoom = null, ShowText = ShowImageText }`. `ReportImages.Render`: `new ImageTextContent { Title = s.ScanSetting, SliceCounter = <"Slice n / N" as today>, WidestSliceCounter = <the same>, Window = WindowText(window), Letters = EdgeLettersOf(header.Image?.Orientation, header.Image?.PatientOrientation), MmPerPixel = header.Image?.ColumnSpacingMm }`. The caption is unchanged.

- [ ] **Step 1:** Tests in `OverlayAndRendererTests.cs`:
  - Update `RenderPng_produces_png_of_expected_size` to pass `new ImageTextContent { SliceCounter = "1 / 1" }`; size still 40 × 40.
  - `Rendered_labels_sit_on_a_dark_box`: a 200 × 200 frame of one bright value, window so it renders white, one measured distance: with `ShowText = true` some pixel has red below 128; with `ShowText = false` none has.
  - `A_probe_is_drawn_as_a_cross_at_any_scale`: renders at scale 1 and 3 without throwing; at scale 3 more pixels differ from the bare image than at scale 1.
  - `An_export_has_no_zoom_line`: `vm.BuildPng()` is not null for a loaded pane, and the content passed has `Zoom == null` (assert through a small internal seam: `internal ImageTextContent ExportImageText()` on `DicomViewerViewModel`, used by `BuildPng`).
- [ ] **Step 2:** Implement.

### Task 15: Header tab view (sonnet)

**Files:**
- Modify: `Views/ViewerHeaderTab.axaml`, `Views/ViewerHeaderTab.axaml.cs`
- Create: `Tests/Olympus_2.Tests/Views/HeaderTabViewTests.cs`

**Interfaces:** Consumes Task 11's members and `HasNoHeaderRows`, `HeaderFilter`.

Layout (spec §5.1, §5.2, §5.4): `Grid RowDefinitions="Auto,*,Auto"`.
- Row 0: the filter `TextBox` (placeholder "Filter by tag, name or value") with `HeaderCountText` in `Hint` style beside it, the count visible when `IsTagListShown`.
- Row 1, `x:Name="SummaryView"`, visible when `!IsTagListShown`: a `ScrollViewer` with `Grid.IsSharedSizeScope="True"` over `HeaderSummary`: section title in `GroupLabel`; each row a two-column grid (`SharedSizeGroup="SummaryLabel"`), label `Secondary`, value a wrapping `SelectableTextBlock` in `Body`, and a `StatusBadge Warning` reading "Check" when `IsWarning`. Empty state when `!HasHeaderSummary`: icon `FileText`, "No header to show", hint "Open an image."
- Row 1, `x:Name="TagList"`, visible when `IsTagListShown`: a `ListBox` over `HeaderItems` with two data templates. `HeaderGroupItem`: a full-width `Ghost` button (chevron right or down, `Title` in `GroupLabel`, `Count` in `Hint` at the right) running `ToggleHeaderGroupCommand`. `HeaderTagItem`: one line — a chevron button for a sequence row (`ToggleHeaderSequenceCommand`), `Row.Tag` in `Hint` with a monospace font family, `Row.Name` trimmed with an ellipsis, `Row.Value` trimmed with an ellipsis and the full value as tooltip (`Hint` style when `Row.IsBinary`); left margin `min(Row.Depth, 4) × 12` through a converter in the code-behind; the selected `ListBoxItem` shows the value wrapped in a `SelectableTextBlock` on a second line. Empty state when `HasNoHeaderRows`: "No header tags to show", hint "Open an image, or change the filter."
- Row 2 (pinned footer, top border): in the summary view a `Ghost` button "Copy summary" (left) and an `Outline` button "Show all tags" (right, `ToggleAllTagsCommand`); in the tag list view an `Outline` button "Back to summary" (right, same command), visible only when `ShowAllTags`.
- Code-behind: the Copy button's click puts `HeaderSummaryText` on `TopLevel.GetTopLevel(this)?.Clipboard` when there is one, then calls `NotifySummaryCopied()`.

- [ ] **Step 1:** Tests (`[AvaloniaFact]`; the page shown with a loaded series and `SelectedSideTab = Header`):
  - `The_header_tab_opens_on_the_summary`: `SummaryView` visible, `TagList` not.
  - `Show_all_tags_shows_the_tag_list_and_back_returns`.
  - `Typing_in_the_filter_shows_the_tag_list`.
  - `Copy_summary_reports_in_the_status_line_without_a_clipboard`: raise the button's `Click`; `vm.StatusText == "Summary copied."`.
  - `Indentation_stops_at_four_levels`: the converter gives 48 for depth 4 and for depth 7.
  - `An_empty_pane_shows_the_empty_state`.
- [ ] **Step 2:** Implement.

### Task 16: Docs (haiku)

**Files:** Modify `glossary.md`, `CODEBASE.md` (§8.17 rows only), `docs/user-guide/dicom-viewer.md`, `architecture.md` (decision record only)

- [ ] **Step 1:** `glossary.md`: add the eight rows of spec §3 after the "Mirrored ROI" row; edit the rows it lists as edited; add the "Series tab" line under "Overloaded words" and the `Annotation.Label` line under "Known drift". Touch no other row; do not reflow.
- [ ] **Step 2:** `CODEBASE.md` §8.17: in the `DicomViewerViewModel` row add `.Header` and "header summary, tag list (read on demand), image text switch"; in the `SeriesDrag` row replace `DicomViewerView.axaml.cs` by `ViewerSeriesTab.axaml.cs`; add rows for `ImageTextLayout` / `ImageTextContent` / `ImageTextPlan` ("one layout of the image text for the screen and exports"), `DicomHeaderSummary` / `TechniqueFormat`, `ViewerSeriesTab` / `ViewerHeaderTab` / `ViewerFileDrop`, and `SidePanelTab`. In §14.3 change the file named in the `DoDragDropAsync` pitfall to `ViewerSeriesTab.axaml.cs`.
- [ ] **Step 3:** `docs/user-guide/dicom-viewer.md`: step 2 of importing now reads "On the **Series** tab of the side panel, use **Import files…** … or **Import folder…** …"; add short sections "The Header tab" (summary, Show all tags, filter, Copy summary), "Text over the image" (four corners, orientation letters, scale bar, **Image text** switch and the T key) and one sentence that images in test reports are drawn with the same text.
- [ ] **Step 4:** `architecture.md` decision record: one row with the next number, dated 2026-11-09: "One pure layout (`ImageTextLayout`, `Models/Imaging/`) places the image text; the canvas and the PNG renderer only draw its plan, each supplying its own text measurer." Reason: "Screen and exports had drifted because each placed text itself."

### Task 17: Previews (haiku)

**Files:**
- Create: `Tests/Olympus_2.Tests/Views/ViewerPreviewTests.cs`
- Read first: `Tests/Olympus_2.Tests/Views/SharedStyleTests.cs:120-200` (the `OLYMPUS_PAGE_PREVIEW` test and its `Save` helper; copy the helper)

- [ ] **Step 1:** One `[AvaloniaFact]` `Preview_png_of_the_viewer` that returns at once unless `OLYMPUS_PAGE_PREVIEW` is set. For the themes "Dark" and "Light" it saves: the page with two imported CT series on the Series tab (2200 × 1300); four panes with a distance, an ellipse, a profile and a probe drawn on pane 0 (2200 × 1300); the same with eight ellipses crowded within 80 pixels of each other; the Header tab on the summary, and on the tag list; the page at 720 × 600. Restore the theme in `finally`.

---

## Final

### Task 18: Clean-up and verification (lead)

- [ ] **Step 1:** Delete `OverlayLayout.Build` and `OverlayText` from `Annotation.cs`; replace the test `Layout_for_ellipse_has_shape_and_label` by an assertion on `OverlayLayout.Shapes` and `LabelLines`. Delete `ViewerPaneViewModel.TechniqueText` and its assignment; `ViewerPaneTests.cs:114` becomes `Assert.Contains("120 kV", pane.ImageText.Technique);`. `Grep` for `OverlayText`, `TechniqueText`, `cornerText` and `InspectorWidth` in `*.cs` and `*.axaml`: no use is left (the `InspectorWidth` token itself stays in `Theme.axaml`).
- [ ] **Step 2:** `dotnet build Olympus_2.sln -nologo -v q --no-incremental` — 0 errors, 0 warnings. `dotnet test Olympus_2.sln --no-build -nologo --logger "console;verbosity=minimal"` — all pass. Report counts.
- [ ] **Step 3:** Run `ViewerPreviewTests` with `OLYMPUS_PAGE_PREVIEW` set to a scratch folder; inspect every image against the spec's success criteria; delete the folder.
- [ ] **Step 4:** Anonymiser check (spec §9): read `Services/Dicom/DicomAnonymiser.cs` and report whether saved copies keep Patient Orientation (0020,0020). Change nothing.
- [ ] **Step 5:** Running app (user's permission needed to launch): drag a series from the popped-out side panel window onto a pane; drop a file on that window.
- [ ] **Step 6:** Commit. Report the short hashes of the five commits and the test counts.
