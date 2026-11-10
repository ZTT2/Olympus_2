# Test Suites page: design critique

Written as a senior designer reviewing a junior's deliverable: direct, but fair. Scope:
`Views/TestSuitesView.axaml`, `Views/Designer/*.axaml`, compared with
`Views/EquipmentManagerView.axaml` and `Views/AdminView.axaml`. Terms follow the glossary
(test suite, suite test, suite editor, formula, formula variable, input, reading, key image,
grouped list). The board's brief: everything is clumped with little contrast; one page holds
too much; split it so only ONE task is in focus at a time.

## 1. Summary verdict

The engineering is strong. The layout is not designed, it is accumulated: every capability
was added as one more button, expander or pane on the same surface. The user never gets a
"you are here, doing this" moment. The five biggest problems:

1. **Everything is visible at once, so nothing is in focus.** One page carries a suite list,
   a version list, a draft area, an outline, a suite test editor, a Problems strip, a scope
   view, and (in other tabs) releases and the library. Three navigation idioms nest: page
   tabs, Draft/Scope tabs, seven expanders.
2. **Fixed-height panes force a scroll inside a scroll.** The draft area is a literal
   `Height="760"` (`TestSuitesView.axaml:28`), the cards above shrink to 240 (`:17-19`), and
   the editor scrolls again inside (`TestEditorPane.axaml:18`). Three scrollbars compete.
3. **No visual hierarchy.** Almost every button is a plain default button. The one primary
   action (Publish) sits alone, top right, away from the work (`TestSuitesView.axaml:29-31`).
   The draft toolbar is nine equal buttons plus a shortcut hint (`SuiteDraftPane.axaml:11-26`).
4. **The same large editor is embedded three times**: suite draft (`SuiteDraftPane.axaml:47`),
   scope (`ScopePane.axaml:84`), library (`LibraryPane.axaml:78`), each squeezed into a
   different-sized column. The formula editing surface, which needs the most room, gets the
   least.
5. **Contrast between regions is near zero.** Panel, panel-in-panel and list rows share the
   same card surface and 1 px border (`Border.Panel`, `Controls.axaml:160-169`). Labels,
   titles and hints are barely different greys.

## 2. Findings by criterion

### 2.1 Hierarchy

- **No working-context header.** Once a draft is open, nothing on the page names the suite,
  version or layer being edited; the cue is a selected row in a list capped at 240 px
  (`TestSuitesView.axaml:17-19`).
- **The primary action is detached.** Publish floats above the sub-tabs
  (`TestSuitesView.axaml:29-31`); Save Draft is in another toolbar (`SuiteDraftPane.axaml:12`).
  Two "finish" controls, two places, the same weight as Undo.
- **Destructive and reversible actions are mixed.** Remove Test sits between Redo and Suite
  Header (`SuiteDraftPane.axaml:15`). The library does use `Destructive` for Delete
  (`LibraryPane.axaml:60`); the draft does not.
- **Seven expanders, six open by default** (`TestEditorPane.axaml:22,76,109,147,185`; only
  Live preview starts collapsed, `:206`). When everything is open nothing is a section: a
  long form with no landmarks.
- **Headings are not graded.** `SectionTitle` ("Suite header", `SuiteDraftPane.axaml:53`) and
  `FieldLabel` (`:56`) read at the same level. Problems appears twice for one draft: a strip
  (`SuiteDraftPane.axaml:91-93`) and an expander (`TestEditorPane.axaml:212`).

### 2.2 Contrast

- **Surface contrast.** Panels nest: `Panel` inside `Panel Padded` inside a tab
  (`SuiteDraftPane.axaml:30,45,91`; `ScopePane.axaml:50,78`). Card #151516 on card #151516
  with a #333337 line gives a grid of thin boxes, not zones. The raised surface #202023
  (`PanelHeader`, `Controls.axaml:171`) is used by the two top lists and the library list
  (`SuiteListPane.axaml:9`, `LibraryPane.axaml:16`) but not by the draft area, so the most
  important area has the weakest framing.
- **Text contrast.** Muted #7E7E84 on #151516 serves hints, field labels and every sub-line.
  Check it against 4.5:1 for 12 px text; it is borderline.
- **Selection.** Selected outline row, scope row and version row rely on the list's own
  highlight; there is no strong "current item" colour.
- **State colour is overloaded.** Blue and amber mean origin (make layer / model layer,
  `OutlinePane.axaml:13-20`, `ScopePane.axaml:14-21`) and must also carry selection, with no
  spare channel.

### 2.3 Density

- **Toolbar.** Nine buttons, an error line and a shortcut hint in one wrap panel
  (`SuiteDraftPane.axaml:11-26`); it wraps unpredictably.
- **Form.** Identity packs eight fields (`TestEditorPane.axaml:25-71`). Inputs is a
  six-column grid of text boxes per row (`:83-101`), so each cell is tiny in the narrow
  editor column; the reading text box (`:99`) is where a table of readings is squeezed in.
- **Five formula editors** (`ConditionEditor :60`, `FormulaTextEditor :125`, `LimitMinEditor`,
  `LimitMaxEditor`, `LimitPassEditor` at about `:167-177`) share one scroll with the typeset
  preview, a flyout reference and the quick-fill row.
- **Suite header** is a mini-form: two multi-line boxes and a constants list of five text
  boxes per row (`SuiteDraftPane.axaml:50-86`), shown only when no test is selected, so it is
  easy never to find it.
- **Dialogs are dense too.** `NewTestPatternView` `MinWidth="760"` (`:6`); `PublishSuiteView`
  is an eight-row grid with a 220 px inner scroller (`:6,31`).

### 2.4 Alignment and spacing

- **Literal sizes drive the grid**: 320 (`SuiteDraftPane.axaml:29`), 340
  (`LibraryPane.axaml:11`), `*,2*` (`TestSuitesView.axaml:23`, `ScopePane.axaml:49`), 760
  (`TestSuitesView.axaml:28`), 240, 260 (`ScopePane.axaml:80`), 420/640
  (`TestEditorPane.axaml:118`), 80, 140, 220 (`:153,154,193`). No two panes share a column,
  so edges do not line up between views.
- **Spacing mixes tokens and numbers.** Tokens (`SpaceSm/Md/Lg`) are used in most grids, but
  `ScopePane.axaml:52-56` hard-codes margins `0,0,8,8`, and `Spacing="4"` / `RowSpacing="8"`
  recur in the editor and dialogs (`TestEditorPane.axaml:26,31,36`, `PublishSuiteView.axaml:6`).
- **Baselines.** Add Layer is bottom-aligned to its labelled row (`ScopePane.axaml:46`): good.
  The library rename row mixes a labelled text box and three buttons with no shared baseline
  (`LibraryPane.axaml:54-61`).

### 2.5 Consistency with EquipmentManagerView and AdminView

- **They give each list a `PanelHeader` with an icon toolbar**
  (`EquipmentManagerView.axaml:209-230,281-303`). The draft area here has no header at all.
- **Button vocabulary.** Equipment uses `Outline IconButton`, `Destructive IconButton`,
  `Ghost IconButton` with tooltips. The designer toolbar uses bare buttons, no icons
  (`SuiteDraftPane.axaml:12-22`); `Outline` appears in nine designer files with no rule for
  which buttons get it (17 times in `WalkthroughEditorPane.axaml` alone).
- **Style debt.**
  - Inline `FontWeight="SemiBold"`: `SuiteListPane.axaml:16`, `VersionListPane.axaml:24`,
    `PublishSuiteView.axaml:36`, `SuiteDiffView.axaml:14`, `NewTestPatternView.axaml:15`
    (and `TestComparisonPane.axaml:16`). A text class is missing.
  - Classes used but undefined: `Reading` (`LivePreviewPane.axaml:29,62`), `StepCard` and
    `StepDropZone` (`WalkthroughEditorPane.axaml:77,80,127`).
  - Origin-row styles copied in two panes (`OutlinePane.axaml:9-20`, `ScopePane.axaml:10-21`).
- **Tabs.** Equipment has one tab control inside a detail panel
  (`EquipmentManagerView.axaml:349`). Test Suites nests tabs two deep
  (`TestSuitesView.axaml:14,32`) plus expanders.
- **Naming.** Tab "Test Library" vs pane title "Test library" (`LibraryPane.axaml:18`). The
  suite list shows the modality in bold and the suite name muted
  (`SuiteListPane.axaml:15-17`), inverting what a user scans for.

### 2.6 Flow

- **Open and edit are the same screen.** Choosing a suite only fills the version list; the
  draft area then appears below (`IsVisible="{Binding HasDraft}"`, `TestSuitesView.axaml:28`).
  It is a layout jump, not a step.
- **Scope is a sibling tab of Draft** and contains a second suite editor
  (`ScopePane.axaml:84`): the same suite test can be edited in two places.
- **Preview and try live in three places**: Live preview expander (`TestEditorPane.axaml:206`),
  Walkthrough preview frame (`:198`), Try Draft On Unit dialog (`SuiteDraftPane.axaml:22`).
- **The library depends on another tab.** Add To Suite is only useful with a draft open
  (`LibraryPane.axaml:62`).
- **Publish is in one tab, its result in another** (Releases, `TestSuitesView.axaml:44`).

## 3. User tasks and what gets in the way today

| Task | What gets in the way today, in this page |
|---|---|
| Find and open a suite | List is a half-width card, 240 px once a draft is open (`TestSuitesView.axaml:17-19`); rows lead with modality, not name (`SuiteListPane.axaml:15-17`); no filter; Import is the only list action (`:22`). Picking a suite does not open it: you still pick a version, then a draft. |
| Edit a test | Selection is in a fixed 320 px outline, editing in a seven-expander scroll (`SuiteDraftPane.axaml:29,47`); identity, inputs, calculation, limits and walkthrough all open at once; Problems twice; five formula editors in one scroll. |
| Reorder and group tests | Drag in a 320 px outline (`OutlinePane.axaml:58`); grouped list headers are inert rows (`:38-39`), so a group cannot collapse, rename or move. Section is a free-text field far away in Identity (`TestEditorPane.axaml:37-38`). |
| Set the scope | A sub-tab: four-control layer row, resolved list, comparison and a second suite editor (`ScopePane.axaml:24-89`); origin tint is the only cue; four equal buttons act on one selected test (`:53-56`). |
| Preview and try | Live preview is collapsed at the bottom of a long scroll (`TestEditorPane.axaml:206`); typeset formula sits inside Calculation (`:128`); Try Draft On Unit is one of nine buttons (`SuiteDraftPane.axaml:22`). No view where "see what the technologist sees" is the only thing on screen. |
| Publish | Button outside the draft toolbar (`TestSuitesView.axaml:29-31`); dialog is an eight-row grid with a diff scroller (`PublishSuiteView.axaml:6,31`); Problems only visible by scrolling. |
| Manage releases | Third page tab (`TestSuitesView.axaml:44`); five Outline buttons and a notes box on one pane (`ReleasesPane.axaml:34`); disabled controls instead of absent ones; template-file export/import share the surface. |
| Use the library | Another surface with a 340 px list plus the full suite editor (`LibraryPane.axaml:11,78`); a draft must be open elsewhere to add (`:62`); Suggest From Pattern is back in the draft toolbar (`SuiteDraftPane.axaml:17`). |

## 4. What to keep

Fairly: much of this is right.

- **Token discipline.** No hex colours and no literal `FontSize` in these files; spacing
  tokens are used in most grids. The base can be restyled through tokens, not rewritten.
- **Dialogs for one-shot jobs.** Publish, Try Draft and New Test Pattern already have their
  own focus. Keep the pattern and extend it.
- **The origin tint idea.** Blue for make layer, amber for model layer is a quick, readable
  signal; keep it, move it into one shared style, add a legend.
- **Empty states and hints** (`LibraryPane.axaml:41-46`, `ScopePane.axaml:90`) are clear.
- **The drop line** (`OutlinePane.axaml:58`) uses the primary colour and never takes the
  pointer: correct.
- **Typeset formula preview** (`MathBlock`, `TestEditorPane.axaml:128`) and the formula
  editor with its context and problem line are real strengths; they deserve more room.
- **Keyboard shortcuts** exist (`SuiteDraftPane.axaml:26`); move them into tooltips.
- **Equipment's `PanelHeader` plus icon toolbar** is the proven house pattern; reuse it.

## 5. Ten rules the redesign must meet

Each is checkable from a screenshot or the XAML.

1. **Only one task in focus.** At any moment the screen shows one task (pick a suite, edit
   one test, set the scope, preview, publish, releases, library). No view shows the list of
   one task beside the editor of another.
2. **One primary action per screen.** Exactly one accent button; everything else is Outline,
   Ghost or an icon button; Destructive is never adjacent to the primary one.
3. **No fixed-height panes.** No literal `Height` on a content region (the 760 and 240
   today). Regions fill the window; one scrollbar per view.
4. **Formula editing happens in a dialog or full-page focus.** Result formula, condition,
   limit minimum, limit maximum and pass condition each open wide enough to show the typeset
   preview and the formula variables beside the editor. The test form shows a read-only
   summary.
5. **The same editor is never embedded in three places.** One suite test editor, reached
   from the suite editor; scope and library open it, they do not host copies.
6. **Navigation shows where you are.** A header naming suite, version and (when relevant)
   layer, plus a way back; at most one level of tabs; no tabs inside tabs.
7. **Real contrast between regions.** Three distinct surface levels (page, panel, raised),
   a visible selection colour, secondary text at 4.5:1, and title, label and hint as three
   visibly different styles.
8. **A list is a list, with a header.** Every list sits under a `PanelHeader` with title and
   toolbar, supports a filter and shows the name first. A grouped list collapses its groups
   and reorders by drag and by keyboard.
9. **Styles are classes, not inline.** No inline `FontWeight`; `Reading`, `StepCard` and
   `StepDropZone` defined or removed; one shared origin-row style; no literal widths outside
   tokens (resizable splitters where a side column is needed).
10. **Every task has a named entry and exit.** Open, edit, scope, preview, publish, releases
    and library each have an obvious start control and a Done/Back; publish and try are one
    click from the editing view and return to the same place.

### Constraint: the input page (ADD-006)

ADD-006 adds an input page: a table of readings for a suite test, possibly shared by several
tests. The redesign must reserve a focused view of its own for it (a table gets a full page,
not a cell in a 340 px column). It must be reachable from a suite test and from the suite
editor's list, show which tests share it, and obey rules 1, 3, 5 and 10. Today's single
reading text box per input (`TestEditorPane.axaml:99`) is the part it replaces, so the new
layout should not build further on that grid.
