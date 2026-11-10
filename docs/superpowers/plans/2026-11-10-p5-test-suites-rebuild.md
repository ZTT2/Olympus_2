# P5 · CHG-006 part 2: rebuild the Test Suites page: step plan

Date: 2026-11-10. Written by task 5.1 (wave 0). Form: a phase section of
`2026-11-10-backlog-swarm-plan.md` (the "swarm plan"). Sections 1 (Facts), 2 (Board decisions B1-B9)
and 3 (Rules for every phase: lead duties, model ladder, waves, briefs, **rules block 1-9**, checks,
version and docs, branches) of that plan apply unchanged and are referenced by number, not copied.
Branch: `backlog/p5-suites-rebuild` from an up-to-date `master` (swarm plan section 3, Branches).
Target design: `docs/design/test-suites-redesign/mockup-final.html` (mock-up C, approved for version 1).
Requirements: the ten rules of `docs/design/test-suites-redesign/critique.md` section 5.

The lead posts this plan for the board's OK (questions in section 7) before wave 1.

## 1. Scout summary (read-only, 2026-11-10)

**What exists.** `Views/TestSuitesView.axaml` (53 lines): `TabControl PageTabs` (Suites, Releases,
Test Library) over `shadUi:DialogHost DialogLayer`. The Suites tab is a `ScrollViewer` holding
`SuiteListPane` + `VersionListPane` (both `DataContext="{Binding List}"`, forced to Height 240 once a
draft is open) over a `Grid Height="760"` with a Publish button and a nested `TabControl DraftTabs`
(Draft = `SuiteDraftPane`, Scope = `ScopePane`). `SuiteDraftPane` hosts `OutlinePane` (fixed 320 column)
beside either `TestEditorPane` (when `Editor` is set) or the suite header editor (description and
suite constants). `TestEditorPane` (255 lines) is seven `Expander`s (Identity, Inputs, Calculation,
Limits, Walkthrough, Live preview, Problems) and hosts `WalkthroughEditorPane` and `LivePreviewPane`;
five `controls:FormulaEditor` boxes, each with a `Ghost IconButton` bound to `ExpandFormulaCommand`
(`TestEditorViewModel.ExpandFormula`, opens P1's `FormulaDialogView`). The same `TestEditorPane` is also
embedded by `ScopePane` (`Editor`, plus `TestComparisonPane`) and by `LibraryPane` (`Editor`).
Dialogs registered on `TestSuitesViewModel.Dialog`: `PublishSuiteView`, `NewTestPatternView`,
`FormulaDialogView`; `TryDraftView` is shown from the draft.
`TestSuitesView.axaml.cs` keeps the keyboard shortcuts (Ctrl+S/P/Z/Y/N/D, Alt+Up/Down) and reads
`PageTabs.SelectedIndex` and `DraftTabs.SelectedIndex` (`onDesigner`); the shell task must replace the
`DraftTabs` read.
View models (`ViewModels/Designer/`): `TestSuitesViewModel` (properties `Dialog`, `List`, `Releases`,
`Draft`, `Scope`, `Library`, `HasDraft`; commands `PublishCommand`, `SuggestFromPatternCommand`,
`SaveSelectedToLibraryCommand`), `SuiteListViewModel`, `VersionListViewModel`, `SuiteDraftViewModel`
(`Outline`, `SelectedTest`, `Editor`, `Problems`, `ErrorCount`, `HasNoProblems`, `SaveCommand`,
undo/redo), `OutlineViewModel`, `TestEditorViewModel` (`Preview`, `Walkthrough`, `ExpandFormulaCommand`),
`ScopeViewModel` (`Editor`, `Comparison`), `LivePreviewViewModel`, `TryDraftViewModel`,
`PublishSuiteViewModel` (closes through `DialogManager.Close`), `FormulaDialogViewModel`
(`GuideMarkdown` = `FormulaGuide.Markdown`, shown as raw text in a `SelectableTextBlock`: P1 defect).
There is no Markdown renderer package in the project.

**Hard-coded literals in `Views/Designer/*.axaml` (the checklist; every item goes to the owning task).**
Counts by attribute value; `ColumnDefinitions` widths listed separately.

| File | Literals |
|---|---|
| `FormulaDialogView.axaml` | MinWidth 900, MinHeight 600, MinHeight 320 (editor), MaxHeight 160 (problems), Spacing 8 ×2, RowSpacing 8, RowSpacing 12, Margin `0,0,0,4`; column `2*,16,*` |
| `LibraryPane.axaml` | Width 1100, Height 600, Spacing 8 ×2, 4, 2; column `340,*` |
| `LivePreviewPane.axaml` | Margin `0,2` ×2, Spacing 4; uses undefined class `Reading` (lines ~29, 62) |
| `NewTestPatternView.axaml` | Spacing 4 ×13, Spacing 2, MinWidth 760, MinHeight 40, MaxHeight 640, Margin `0,0,12,0`, FontWeight SemiBold; column `260,*` |
| `OutlinePane.axaml` | Margin `0,8,0,0`, Height 2 (drop line); origin-row styles copied here |
| `PublishSuiteView.axaml` | Spacing 4 ×5, Spacing 8, RowSpacing 8, MinWidth 560, MinHeight 60, MaxHeight 640, MaxHeight 220 (diff scroller), Margin `0,0,0,4`, FontWeight SemiBold |
| `ReleasesPane.axaml` | Spacing 8 ×6, 6, 4, Margin `0,2` ×2, Width 1100, Height 600, MinHeight 60; columns `300,*` and `180,*,*` ×3 |
| `ScopePane.axaml` | Margin `0,0,8,8` ×4, `0,0,0,8` ×2, `16,0,0,0`, Spacing 4 ×3, MaxHeight 260; origin-row styles copied here |
| `SuiteDiffView.axaml` | RowSpacing 8, Margin `0,0,0,6`, FontWeight SemiBold |
| `SuiteDraftPane.axaml` | Spacing 4 ×5, MinHeight 64 ×2, MaxHeight 160 ×2, 240, 180; column `320,*` |
| `SuiteListPane.axaml` | FontWeight SemiBold |
| `TestComparisonPane.axaml` | Margin `6,0,0,0` ×2, `6,6,0,0`, `6,4,6,0`, Spacing 2; columns `120,*,*` ×2 |
| `TestEditorPane.axaml` | Spacing 4 ×17, Width 80, MinWidth 220, MinWidth 140, MinHeight 64, MaxWidth 640, MaxHeight 420 |
| `TryDraftView.axaml` | Spacing 8, 4, ColumnSpacing 8 ×2, RowSpacing 8 and 4, MinWidth 560, MinHeight 180, MaxHeight 560, Margin `12,0` |
| `VersionListPane.axaml` | FontWeight SemiBold |
| `WalkthroughEditorPane.axaml` | Spacing 4 ×5, Margin `0,2` ×3, Height 12 ×2, Background Transparent ×2, MinHeight 64, MinHeight 56, MaxWidth 480, MaxHeight 240; uses undefined `StepCard`, `StepDropZone` |
| `SuiteSeedBanner.axaml` | none (and it is not on this page: used by `AdminView`, `HomeView`; no task) |
| `Views/TestSuitesView.axaml` | Height 760, Height 240 (style), Margin `0,0,0,8`, `*,2*` columns (not in `Views/Designer/`, still removed) |

No hex colours and no literal `FontSize` exist (critique section 4); the colours and sizes work is
inline `FontWeight`, spacing, margins, fixed heights/widths and columns. Existing tokens (Theme.axaml):
`SpaceXs` 4, `SpaceSm` 8, `SpaceMd` 12, `SpaceLg` 16, `SpaceXl` 24, `Space2Xl` 32, `CardPadding`,
`PanelPadding`, `PanelHeaderPadding`, `IconButtonSize`, `SurfaceRaisedColor`, `SelectionColor`,
`AccentColor`, `BorderColor`. Existing classes (Controls.axaml): `Border.Panel`, `Panel.Padded`,
`Border.PanelHeader`, `Border.Callout`, `StackPanel.EmptyState`, `TabControl.Strip`, `TabControl.SubTabs`,
`Border.StatusBadge`, `Button.IconButton`, text classes `PageTitle Title SectionTitle PanelTitle FieldLabel
Hint Body Secondary ItemTitle ErrorText`, plus ShadUI `Outline`, `Ghost`, `Destructive`.

**Tests (names only).** Layout-asserting (to be rewritten in task 5.25, never weakened):
`Designer/TestSuitesViewRenderTests` (`The_page_draws_its_tabs_and_panes_when_shown`,
`The_draft_editor_gets_a_usable_height_at_a_laptop_window_size`,
`Without_a_draft_the_suite_cards_use_the_available_height`),
`Designer/TestSuitesAssemblyTests` (`The_page_has_the_Suites_Releases_and_Test_Library_tabs_and_the_library_tab_draws`,
`The_draft_toolbar_shows_the_new_buttons_and_enables_them_by_the_selection`,
`The_draft_keeps_a_usable_height_with_the_extra_toolbar_buttons`). View-bound, must stay green:
`Views/OutlinePaneTests` (filter box, three buttons, Alt+Up/Down, drop position: control names and
`OutlinePane` internals), `Views/WalkthroughEditorPaneTests`, `Designer/DesignerShortcutTests` (reads the
page's shortcuts), `ViewModels/PageOpeningTests` (opens `TestSuitesViewModel` through `new
TestSuitesViewModel()`), `ViewModels/FormulaDialogTests`, `Views/PageLayoutGuardTests` (page list; does
not name this page), `Views/FormulaEditorTests`. All other `Tests/Olympus_2.Tests/Designer/*` tests drive view
models and stay unchanged. Style-test pattern: `Views/SharedStyleTests.cs` (`[AvaloniaFact]`, headless
`Window`, `TryFindResource`).

## 2. Requirements: the ten critique rules, mapped to tasks

| Rule | Requirement (short) | Satisfied by |
|---|---|---|
| 1 | One task in focus; no list of one task beside the editor of another | 5.4, 5.5 (router shows one screen), 5.9, 5.12, 5.14; Suite header sits beside the outline (Q4) |
| 2 | One primary (accent) button per screen; Destructive never next to it | 5.7, 5.8, 5.9, 5.11, 5.12, 5.14, 5.17, 5.18 (each header names its one primary), 5.23, 5.24 |
| 3 | No fixed-height panes; one scrollbar per view | 5.5 (760 and 240 go), 5.10, 5.12, 5.18, 5.23, 5.24, 5.26 (test) |
| 4 | Formula editing in a dialog or focus; the form shows a summary | Board decision 2 amends it: short formulas stay inline, each with Expand and the P1 dialog; 5.10 (read-only Input summary, inline formula boxes), 5.6 (dialog with typeset preview, variables and rendered guide beside the editor) |
| 5 | The same editor is never embedded in three places | 5.14 (scope drops its embedded editor, opens Edit Test), 5.11 + 5.10 (one Edit Test screen), 5.4 (`ActiveEditor`); Library keeps one embed (Q7) |
| 6 | Header names suite, version and layer, plus a way back; at most one tab level | 5.4 (`Breadcrumbs`), 5.5 (breadcrumb bar; `DraftTabs` removed; page tabs stay the only level), 5.9 |
| 7 | Three surface levels, selection colour, 4.5:1 secondary text, title/label/hint distinct | 5.2 (classes and tokens), 5.7 to 5.14 (use them); 5.26 asserts the classes exist |
| 8 | A list has a `PanelHeader`, filter, name first; grouped list collapses and reorders by keyboard | 5.7 (name first, filter), 5.13, 5.8, 5.23; **group collapse/rename deferred** (Q5); keyboard reorder already exists (`OutlinePaneTests`) |
| 9 | Styles are classes; `Reading`, `StepCard`, `StepDropZone` defined; one origin-row style; no literal widths outside tokens | 5.2 (defines all), 5.7 to 5.24 (remove literals), 5.26 (test with allow-list) |
| 10 | Every task has a named entry and exit; publish and try return to the same place | 5.4 (`GoBackCommand`, `PreviousScreen`), 5.9 (cards = entries), headers of 5.11/5.12/5.14/5.17/5.18 (Back To Suite) |
| ADD-006 constraint | Reserve a focused view for the input page | `SuiteScreen.InputPages` reserved (5.3), card behind a flag (Q1) |

## 3. Navigation model (tasks 5.3 stubs, 5.4 logic, 5.5 shell)

**Vocabulary (glossary checked: "Overloaded words" and the Testing area).** "task" is overloaded
(Calendar task) and "page" means a sidebar page, so the code and the docs say **screen** for one full-page
step inside the Test Suites page, and **suite home** for the card screen. "Home" alone is taken by
`HomeViewModel` (the main window), so every new name starts `Suite…`. "Test designer" in the glossary
means the old three-pane editor and is replaced by the screens below. New glossary rows (task 5.27):
Suite home, Suite screen, Breadcrumb (suite), Home card. "Problems" stays the suite problem list
(`SuiteProblem`); "status" is never used bare.

**New types (all NEW, `ViewModels/Designer/`).**
- `SuiteScreen` enum: `SuiteList, Versions, Home, Outline, EditTest, Scope, Preview, InputPages, Publish`.
  `InputPages` is reserved for P6 and has no view in this phase.
- `BreadcrumbItem` record: `Text`, `Target` (`SuiteScreen?`; null for the current, unlinked crumb).
- `SuiteHomeCardViewModel`: `Title`, `Summary`, `Screen`, `IconName`, `Tone` (None, Attention, Blocked),
  `IsAvailable`, `OpenCommand`.
- `SuiteHomeViewModel`: `Cards` (ordered: Tests and Outline, Input Pages, Scope, Preview and Try, Problems,
  Publish), `InputPagesAvailable` (bool, `false` in this phase), rebuilt from the open draft
  (`Draft.Tests.Count`, section count, `Scope` summary, `Draft.ErrorCount`, warning count,
  `Draft.HasNoProblems`). Problems card Tone = Attention when problems exist; Publish card Tone = Blocked
  while `ErrorCount > 0`.

**Changes to existing view models (navigation only unless marked).**
- `TestSuitesViewModel`: adds `Screen`, `PreviousScreen`, `IsSuiteListScreen, IsVersionsScreen,
  IsHomeScreen, IsOutlineScreen, IsEditTestScreen, IsScopeScreen, IsPreviewScreen, IsPublishScreen`
  (one bool per screen, each notified from `Screen`; views bind `IsVisible` to them: compiled bindings stay
  simple), `Home`, `Breadcrumbs`, `ActiveEditor` (`TestEditorViewModel?`: `Scope.Editor` while editing a
  layer test, otherwise `Draft.Editor`), `EditingLayerName`, `Publishing` (`PublishSuiteViewModel?`).
  Commands: `ShowScreenCommand(SuiteScreen)`, `OpenSuiteCommand` (list row: a draft goes to `Home`; a suite with
  only released versions goes to `Versions`, Q2), `BackToSuiteCommand` (to `Home`), `BackToListCommand` (to
  `SuiteList`, calls the existing flush/save path `FlushOpenDraft`), `GoBackCommand` (to `PreviousScreen`),
  `NavigateToCrumbCommand(BreadcrumbItem)`, `OpenTestCommand(SuiteTest)` (select, then `EditTest`),
  `PreviewThisTestCommand` (select, then `Preview`, `PreviousScreen = EditTest` so Back returns to the same
  test), `EditLayerTestCommand` (from Scope, `PreviousScreen = Scope`). `PublishCommand` now sets
  `Screen = Publish` and creates `Publishing` instead of showing a dialog.
  `PatternDialog`, `FormulaDialogView`, `NewTestPatternView` stay dialogs on `Dialog`.
- `PublishSuiteViewModel`: **navigation-only**: a second constructor takes an `Action<bool>` close callback
  (success flag); `Cancel` calls the callback when hosted as a screen, otherwise `DialogManager.Close` as
  today. The dialog constructor and all of `PublishSuiteTests`, `PublishDismissTests` stay valid.
- `SuiteDraftViewModel`: adds only `SelectedTestPosition` (read-only text such as "Image quality, test 1 of
  6" for the Edit Test header). Not navigation; the one display property added. No other member changes.
- `SuiteListViewModel`: adds `FilterText` and a filtered rows view (critique rule 8). New behaviour,
  additive, Q6.
- Unchanged: `OutlineViewModel`, `TestEditorViewModel`, `ScopeViewModel`, `LivePreviewViewModel`,
  `TryDraftViewModel`, `VersionListViewModel`, `LibraryViewModel`, `ReleasesViewModel`,
  `FormulaDialogViewModel` (except the guide, task 5.6).

**Breadcrumb and back.** `Breadcrumbs` is recomputed whenever `Screen`, the open suite, version or layer
changes. Text: `Test Suites › <suite name>` then per screen: Home: `<suite> v3 Draft` (no further crumb);
Outline: `… › Tests & Outline`; EditTest: `… › Tests & Outline › Edit Test` (the extra link keeps the
two-click quick fix short, Q11); Scope, Preview, Publish: `… › <screen name>`; while editing a layer test
`… › Scope › Edit Test (<layer>)`. Crumbs with a `Target` are `Button.Crumb`; the last is
`TextBlock.CrumbCurrent`. Every screen header also has one `Back To Suite` button (`BackToSuiteCommand`),
except Home (`Back To Suite List`, `BackToListCommand`). `Screen` starts at `SuiteList`; a draft that
loads at construction (`LoadDraft`) does **not** change `Screen`, so `PageOpeningTests` and the view-model
tests see no new behaviour. Leaving a screen never blocks: the draft autosaves (existing
`DispatcherDraftTimer`), and `BackToListCommand` flushes it (Q10).

**Reaching existing view models.** Each screen host in `TestSuitesView.axaml` sets its `DataContext`:
list and Versions: `List`; Home: `Home`; Outline: `Draft` (hosts `SuiteDraftPane`, which hosts
`OutlinePane` with `Draft.Outline`); EditTest: `ActiveEditor` via `EditTestScreen`; Scope: `Scope`;
Preview: `ActiveEditor.Preview` through `PreviewScreen`; Publish: `Publishing`. Screens reach page-level
commands with `$parent[views:TestSuitesView].((vm:TestSuitesViewModel)DataContext)`, the pattern
`SuiteDraftPane.axaml` already uses (lines 18-20). The Releases and Test Library tabs are untouched
structurally: they keep `PageTabs` items 1 and 2 (restyled `TabControl.Strip`) with `Releases` and
`Library`.

**Keyboard.** The shortcuts move from `DraftTabs` to the screen: `onDesigner` = `Screen` is `Outline` or
`EditTest`; Ctrl+S saves on any draft screen; Ctrl+P runs `PublishCommand` (navigates); nothing happens
on `SuiteList`/`Versions`. `DesignerShortcutTests` must stay green unchanged.

**Input Pages card (board decision 6).** Chosen: **hidden behind one flag**, `SuiteHomeViewModel.InputPagesAvailable`
(false). Reason: a visible card that does nothing is the "disabled control instead of an absent one" the
critique names (section 2.5, Releases), and a first release should not promise a feature to administrators
who cannot use it. The flag costs nothing to flip. P6 fills it by (a) setting the flag to true when its
view model exists, (b) adding `InputPagesScreen` NEW (a full-page view bound to the screen
`SuiteScreen.InputPages`, already reserved in the enum, in `Breadcrumbs` and in the router's visibility
bools via one added `IsInputPagesScreen`), with no change to the home layout: `SuiteHomeView` lays cards
out in a wrapping grid from `Cards`, so six cards or five render without edits. A test in 5.4 sets the flag
true and asserts six cards in order.

## 4. Shared style classes and tokens (contracts, task 5.2)

Added to `Styles/Controls.axaml` and `Styles/Theme.axaml`; names fixed here so later tasks compile against
them. Values reuse existing tokens and `*Color` resources only (no new literal colour); where a token
replaces a literal, set it to that literal's value so nothing moves until a view is restyled.

**Classes** (Controls.axaml):
- Surfaces: `Border.Panel.Raised` (`SurfaceRaisedColor`, same border), `Border.ScreenHeader` (title and
  actions row: `SurfaceRaisedColor`, bottom border, `PanelHeaderPadding`), `Border.HomeCard` with
  `:pointerover`, `Border.HomeCard.Attention`, `Border.HomeCard.Blocked` (border tone from `WarningColor`,
  `ErrorColor`), selected row uses `SelectionColor` (a `ListBoxItem:selected` rule for lists inside
  `Border.Panel`, checked against `SharedStyleTests`).
- Navigation: `StackPanel.Breadcrumb`, `Button.Crumb` (ghost, link-like), `TextBlock.CrumbSeparator`,
  `TextBlock.CrumbCurrent`.
- Text: `:is(TextBlock).RowTitle` (replaces every inline `FontWeight="SemiBold"`), `:is(TextBlock).CardCount`.
- Origin: `Border.OriginRow.Make`, `Border.OriginRow.Model` (one copy for `OutlinePane` and `ScopePane`;
  colours from `AccentColor` / `WarningColor` as the existing copies use), `Border.OriginKey` (legend chip).
- Editing: `Rectangle.DropLine` (the 2 px outline drop line), `Border.StepCard`, `Border.StepDropZone`,
  `Reading` (the element type at `LivePreviewPane.axaml` lines ~29 and 62; the task looks it up and defines
  the class for that type, or the contracts task removes it if it has no effect).
- Layout: `StackPanel.StackXs / StackSm / StackMd` (Spacing `SpaceXs / SpaceSm / SpaceMd`),
  `Grid.GridSm` (RowSpacing and ColumnSpacing `SpaceSm`), `:is(Control).GapBottomXs / GapBottomSm /
  GapTopSm / GapRightSm` (Margin from tokens), `GridSplitter.Side` (a visible, keyboard-reachable splitter
  between a side column and its content, rule 9).

**Tokens** (Theme.axaml, `x:Double`): `DialogWidthMd` 560, `DialogWidthLg` 760, `DialogWidthXl` 900,
`DialogBodyMaxHeight` 640, `SideColumnWidth` 320, `SideColumnMinWidth` 240, `LabelColumnWidth` 180,
`FormEditorMinHeight` 320, `ListHeightSm` 160, `ListHeightMd` 240, `ListHeightLg` 420, `FieldMinWidth` 140.
Use them in `MinWidth`, `MaxHeight` etc. (`{DynamicResource …}`) only where a dialog or scroller needs a
bound; a content region never gets a literal or token `Height` (rule 3).

## 5. Waves

Models: **H** = Haiku (swarm plan B2 ladder), **S-start** = Sonnet first, reason stated. "Rules" lists the
items of the rules block (swarm plan section 3) that matter for the task; the brief pastes the whole block
anyway. All tasks apply rule 1 (named files only), 2 (Edit tool, CRLF) and 9. No task builds, tests or
commits (swarm plan "Waves"); "Check" is what the lead runs after the wave. Every view task also receives
the section 1 literals row for its file and the section 4 class list, pasted.

Wave filter F = `FullyQualifiedName~Designer|FullyQualifiedName~Suites|FullyQualifiedName~PageOpening|FullyQualifiedName~SharedStyle`.

### Wave 1 · contracts (parallel, disjoint files)

| Task | Model | Owned files | What | Rules | Check |
|---|---|---|---|---|---|
| 5.2 | H | `Styles/Controls.axaml`, `Styles/Theme.axaml` | Add every class and token of section 4; nothing else; no existing selector changed. | 4 | build; `SharedStyleTests` |
| 5.3 | H | NEW `ViewModels/Designer/SuiteScreen.cs`, NEW `BreadcrumbItem.cs`, NEW `SuiteHomeViewModel.cs`, NEW `SuiteHomeCardViewModel.cs`, `ViewModels/Designer/TestSuitesViewModel.cs`, NEW stub views `Views/Designer/SuiteHomeView.axaml(.cs)`, `Views/Designer/EditTestScreen.axaml(.cs)`, `Views/Designer/PreviewScreen.axaml(.cs)` | Create the types and members named in section 3 with **empty bodies** (commands do nothing, bools return false, `Cards` empty) and add them to `TestSuitesViewModel` (partial class, `[ObservableProperty]`, `[RelayCommand]` as in the file). Stub views are an empty `UserControl` with `x:Class`, `x:DataType` (`SuiteHomeViewModel`, `TestEditorViewModel`, `TestEditorViewModel`) and a code-behind constructor. No behaviour change: `Screen` stays `SuiteList`. | 3, 4, 5 | build `-warnaserror`; F (all green unchanged) |

### Wave 2 · logic, shell, formula dialog (parallel, disjoint files)

| Task | Model | Owned files | What | Rules | Check |
|---|---|---|---|---|---|
| 5.4 | **S-start** | `ViewModels/Designer/TestSuitesViewModel.cs`, `SuiteHomeViewModel.cs`, `SuiteHomeCardViewModel.cs`, `PublishSuiteViewModel.cs`, `SuiteDraftViewModel.cs` (only `SelectedTestPosition`), NEW `Tests/Olympus_2.Tests/Designer/SuiteNavigationTests.cs` | Implement section 3: screen state and bools, breadcrumbs, all commands, `ActiveEditor`, `Publishing` with the callback constructor, cards with counts and tones, flag. Tests: each command's screen and breadcrumb; Open with a draft vs released-only; PreviewThisTest then GoBack returns to EditTest; flag true gives six cards; publish success reloads and returns to Home. **Reason S-start:** it is a state machine woven through the existing draft loading (`LoadDraft`, `OnListChanged`, `FlushOpenDraft`, `CloseDraft`), the weak-reference open page, the scope view model's lifetime and publish/dialog closing; a Haiku attempt would almost certainly break the existing 30 designer tests. | 3, 5, 7 | build; F, with the known-red list K (below) excluded |
| 5.5 | **S-start** | `Views/TestSuitesView.axaml`, `Views/TestSuitesView.axaml.cs` | Router shell: `TabControl.Strip` `PageTabs` (Suites, Releases, Test Library, structure kept); inside Suites one host per screen with `IsVisible` bound to the `Is…Screen` bools, each hosting its view (`SuiteListPane`, `VersionListPane`, `SuiteHomeView`, `SuiteDraftPane`, `EditTestScreen`, `ScopePane`, `PreviewScreen`, `PublishSuiteView`); breadcrumb bar (`Breadcrumb`, `Button.Crumb`) above the screens; remove the 760 and 240 heights, the draft `ScrollViewer` and `DraftTabs`; code-behind: `onDesigner` from `Screen`, drop the `DraftTabs` reference, keep `IsDialogOpen` and every shortcut. **Reason S-start:** one file that wires every other task's view and the focus/shortcut code; Haiku would almost certainly mis-bind or drop shortcuts (`DesignerShortcutTests`). | 4, 3 | build; F with K excluded; `DesignerShortcutTests` |
| 5.6 | H | `Views/Designer/FormulaDialogView.axaml`, `ViewModels/Designer/FormulaDialogViewModel.cs`, NEW `Models/Testing/Suites/Formulas/FormulaGuideSections.cs`, NEW `Tests/Olympus_2.Tests/Designer/FormulaGuideSectionsTests.cs` | Board decision 2. (a) `FormulaGuideSections.Parse(string markdown)` returns `GuideSection(Title, Lines)` records: `#`/`##` headings become titles, `-` items and table rows become lines without markers, fenced code blocks keep their text as a code line; pure, no Avalonia (rule 5), no change to `FormulaGuide`. (b) `FormulaDialogViewModel.GuideSections` (keep `GuideMarkdown` and `Examples`). (c) The view shows the sections as `SectionTitle` + `Body` lines in a scroller beside the editor, replacing the raw `SelectableTextBlock`; remove the hard-coded spacing: `Spacing`/`RowSpacing`/`Margin`/`MinWidth`/`MinHeight`/`MaxHeight` become `StackSm`, `GridSm`, `GapBottomXs`, `DialogWidthXl`, `FormEditorMinHeight`, `ListHeightSm`, and the `16` column becomes a `SpaceLg` `GridSplitter.Side`. Keep `ExpandFormulaCommand`, Apply/Cancel, Title, Context, Errors. Tests: sections for a sample, the real guide yields at least the headings of `docs/formula-language.md`, empty text gives none. | 3, 4, 5, 7 | build; `FormulaDialogTests`, `FormulaGuideSectionsTests`, `FormulaEditorTests` |

**K (known-red list for waves 2 to 4, excluded from F until 5.25):** the six layout tests named in section 1.

### Wave 3 · the flow screens (parallel, disjoint files)

| Task | Model | Owned files | What | Rules | Check |
|---|---|---|---|---|---|
| 5.7 | H | `Views/Designer/SuiteListPane.axaml(.cs)`, `ViewModels/Designer/SuiteListViewModel.cs` | Suite list screen: `PanelHeader` with title "Test Suites", filter box (shared search icon, `PageLayoutGuardTests` pattern), Import Suite (Outline) and New Suite if the command exists (else report it); rows show the **suite name first**, modality muted, version and a `StatusBadge` ("Draft"/"Released" labels as the mock-up); one Open button per row (`OpenSuiteCommand` from the page); `RowTitle` replaces SemiBold; `EmptyState` for no suites; add `FilterText` and the filtered view (additive). | 3, 4, 5, 6, 7 | build; `SuiteListTests` + F |
| 5.8 | H | `Views/Designer/VersionListPane.axaml(.cs)` | Versions screen: `ScreenHeader` with suite name, existing commands kept (create draft, retire, etc.), `RowTitle`, `Back To Suite List`; no card height. | 3, 4 | build; F |
| 5.9 | H | `Views/Designer/SuiteHomeView.axaml(.cs)` | The suite home of the mock-up: `ScreenHeader` (suite name, "Version N draft, saved HH:mm", Versions button, `Back To Suite List`), then `ItemsControl` of `Cards` in a wrapping layout (`HomeCard`, title `ItemTitle`, summary `Hint`/`CardCount`, one Open/Review button per card, tones); the Publish card has the one accent button. | 3, 4 | build; `SuiteNavigationTests` + F |
| 5.10 | **S-start** | `Views/Designer/TestEditorPane.axaml(.cs)` | The one suite test editor, split and flattened: replace the seven `Expander`s with headed sections (`SectionTitle`); Identity (name, group, frequency and the rest of today's identity fields) in a wrapping grid; **Input**: read-only summary of each input and its readings (the current six-column grid is the part ADD-006 replaces: do not build on it) plus "Edit In Input Pages" only when the flag is on; **Calculation and Limits**: the five formula boxes (`ConditionEditor`, `FormulaTextEditor`, `LimitMinEditor`, `LimitMaxEditor`, `LimitPassEditor`) stay editable inline with the typeset preview and valid/invalid line, **each keeps its `ExpandFormulaCommand` button**; Walkthrough kept as a section hosting `WalkthroughEditorPane`; Live preview and Problems groups removed (preview moves to `PreviewScreen`, problems to Home and Publish). Keep all `x:Name`s any test or code-behind finds (check `TestEditorPane.axaml.cs`, `TestEntryCardTests`, `Designer` tests by grep first). Must lay out at the narrow Library host and at full page width. Remove all literals in section 1. **Reason S-start:** 255 lines, five formula editors with bindings, converters and named controls shared with the Library and Scope hosts and the walkthrough; a mechanical edit by Haiku would almost certainly drop a binding or a name a test relies on. | 3, 4, 6 | build; `TestEditorCalculationTests`, `TestEditorSchemaTwoTests`, `TestSuitesWalkthroughTests`, `FormulaDialogTests` + F |
| 5.11 | H | `Views/Designer/EditTestScreen.axaml(.cs)` | Edit Test screen: `ScreenHeader` with test name, `SelectedTestPosition`, **Preview This Test** (Outline button, `PreviewThisTestCommand`), `Back To Suite`, and the one accent button **Save Test** (`Draft.SaveCommand` via the page); body hosts `TestEditorPane` on `ActiveEditor` in one `ScrollViewer`; layer chip when `EditingLayerName` is set. | 3, 4 | build; F |
| 5.12 | H | `Views/Designer/SuiteDraftPane.axaml(.cs)` | Tests and Outline screen: `ScreenHeader` ("Tests & Outline", hint with Alt+Up/Down in a tooltip, `Back To Suite`, accent **Add Test**); toolbar as icon buttons with tooltips (Undo, Redo, Duplicate, Remove Test (Destructive, apart from Add Test), Suite Header toggle, Suggest From Pattern, Save To Library) bound to the commands that exist today; `OutlinePane` fills the width; Suite header editor (description, constants) in a `Side` splitter column shown when no test is selected (Q4); "Try Draft On Unit" and Publish are not here (they are on Home and Preview). Remove 320/240/180/160/64 literals; use `StackXs`. | 2, 3, 4 | build; `DraftEditorTests`, `DesignerShortcutTests` + F |
| 5.13 | H | `Views/Designer/OutlinePane.axaml(.cs)` | Restyle only: `PanelHeader` with title and filter (names kept: `OutlinePaneTests` find them), the three buttons kept, origin rows use `Border.OriginRow.Make/Model` (delete the local copy), `Rectangle.DropLine` replaces Height 2 and the margin, legend `OriginKey` ("Make", "Model"), "Edit Test" button per row calling `OpenTestCommand`. Do not change drag or keyboard code. | 3, 4 | build; `OutlinePaneTests`, `OutlineTests` |

### Wave 4 · scope, preview, publish (parallel, disjoint files)

| Task | Model | Owned files | What | Rules | Check |
|---|---|---|---|---|---|
| 5.14 | H | `Views/Designer/ScopePane.axaml(.cs)` | Scope screen (suite level only): `ScreenHeader` (`Back To Suite`), layer row, resolved list with `OriginRow` classes (delete local copies), `TestComparisonPane` beside it; **remove the embedded `TestEditorPane`**: the selected row gets an "Edit In Layer" button (`EditLayerTestCommand`); literals in section 1 gone (`MaxHeight 260`, the four `Margin 0,0,8,8`). | 3, 4 | build; `ScopeTests`, `ScopeComparisonTests` + F |
| 5.15 | H | `Views/Designer/TestComparisonPane.axaml(.cs)` | Restyle: label column `LabelColumnWidth`, margins via `Gap…` classes, changed cells as today. | 4 | build; `ScopeComparisonTests` |
| 5.16 | H | `Views/Designer/LivePreviewPane.axaml(.cs)` | Restyle: `Reading` class defined (5.2), spacing classes. | 4 | build; `LivePreviewTests` |
| 5.17 | H | `Views/Designer/PreviewScreen.axaml(.cs)` | Preview and Try screen: `ScreenHeader` (test name, `Back` via `GoBackCommand` text "Back" and `Back To Suite`, accent **Try Draft On Unit**); body hosts `LivePreviewPane` (`ActiveEditor.Preview`) in one scroller; a test picker when entered from the home card (reuse the Outline's `SelectedTest`). Walkthrough preview frame stays where `LivePreviewPane` shows it. | 3, 4 | build; `LivePreviewTests`, `TryDraftTests` |
| 5.18 | H | `Views/Designer/PublishSuiteView.axaml(.cs)` | Publish **screen** (no longer a dialog): `ScreenHeader` with accent **Publish** and `Back To Suite`; **Problems list first** (errors block; warnings each acknowledged, as today), then change note and the changes since the last version via `SuiteDiffView`; remove MinWidth 560, MaxHeight 640 and the 220 scroller (one scrollbar); keep every binding and command (`PublishSuiteTests`, `PublishDismissTests`). | 3, 4 | build; `PublishSuiteTests`, `PublishDismissTests` + F |
| 5.19 | H | `Views/Designer/SuiteDiffView.axaml(.cs)` | Restyle: `RowTitle`, spacing classes. | 4 | build; `PublishSuiteTests` |
| 5.20 | H | `Views/Designer/TryDraftView.axaml(.cs)` | Dialog restyle only: `DialogWidthMd`, `DialogBodyMaxHeight`, spacing classes; keeps its dialog role. | 4 | build; `TryDraftTests` |

### Wave 5 · dialogs, other tabs, layout tests (parallel, disjoint files)

| Task | Model | Owned files | What | Rules | Check |
|---|---|---|---|---|---|
| 5.21 | H | `Views/Designer/NewTestPatternView.axaml(.cs)` | Dialog restyle: 13× `Spacing 4` to `StackXs`, `DialogWidthLg`, `DialogBodyMaxHeight`, `RowTitle`, `SideColumnWidth` for the `260` column. | 4 | build; `NewTestPatternTests` |
| 5.22 | H | `Views/Designer/WalkthroughEditorPane.axaml(.cs)` | Restyle: `StepCard`, `StepDropZone` (now defined), spacing classes, `Height 12` and `MaxHeight 240` etc. to classes/tokens; `Background="Transparent"` stays (allow-list). | 4 | build; `WalkthroughEditorPaneTests`, `WalkthroughEditorTests` |
| 5.23 | H | `Views/Designer/LibraryPane.axaml(.cs)` | Test Library tab, structure kept (list and editor; Add To Suite): `PanelHeader` on the list, filter if one exists, `GridSplitter.Side` replaces the `340` column, **Width 1100 and Height 600 removed** (fills the window), spacing classes; keeps its one embedded `TestEditorPane` (Q7); Add To Suite is the one accent button. | 2, 3, 4 | build; `LibraryTabTests` |
| 5.24 | H | `Views/Designer/ReleasesPane.axaml(.cs)` | Releases tab, structure kept: **Width 1100 and Height 600 removed**, `LabelColumnWidth` for the three `180` columns, `SideColumnWidth` for `300`, spacing classes, one accent button, Destructive apart. | 2, 3, 4 | build; `ReleasesTabTests`, `ReleasePinTests`, `ReleaseTemplateColumnTests` |
| 5.25 | H | `Tests/Olympus_2.Tests/Designer/TestSuitesViewRenderTests.cs`, `Tests/Olympus_2.Tests/Designer/TestSuitesAssemblyTests.cs` | Rewrite only the six layout tests (section 1) to the same intent on the new screens, **never weakening**: the page draws its three tabs and the list screen; after opening a draft (`ShowScreenCommand(Outline)`) the outline fills the window with no fixed 760 height (assert `Bounds.Height` follows the window at a laptop size); the Outline toolbar buttons exist and enable by selection; the suite list uses the available height; the library tab draws. Use `[AvaloniaFact]`, headless window as the current tests do. | 7 | build; F **without K** |

### Wave 6 · style test, version and docs (parallel, disjoint files)

| Task | Model | Owned files | What | Rules | Check |
|---|---|---|---|---|---|
| 5.26 | H | NEW `Tests/Olympus_2.Tests/Views/DesignerStyleTests.cs` | `[Fact]` scan of `Views/Designer/*.axaml` and `Views/TestSuitesView.axaml` (path from the test assembly's repo root as `SharedStyleTests`-style tests locate files; if none does, walk up to the `.sln`): no `FontWeight=`, no literal `Height=`/`Width=` on content (MinWidth/MaxHeight only as `{DynamicResource …}`), no literal `Spacing`/`RowSpacing`/`ColumnSpacing`/`Margin`, no `#hex`, no `FontSize=` numeric, no numeric `ColumnDefinitions`/`RowDefinitions` widths other than `*`, `Auto`, `n*`; allow-list as one dictionary `file -> reason` (start: `Background="Transparent"`, `Height="12"` none expected, `FormulaDialogView` splitter width) with a second test that every allow-list entry still matches (so it cannot rot); plus an `[AvaloniaFact]` that the section 4 class names resolve (`TryFindResource` for tokens, a `Style` search for classes). Names `Sentence_style_names`. | 7 | build; the new tests + F |
| 5.27 | H | `Olympus_2.csproj`, `Packaging/macOS/Info.plist` (both strings), `glossary.md`, `CODEBASE.md`, `docs/user-guide/test-suites.md` | Patch version +1 in the csproj and both Info.plist strings (never below `SyncOptions.MinimumAppVersion`; if `master` already has the number take the next). Glossary: add Suite home, Suite screen, Breadcrumb (suite), Home card; edit rows "Test Suites page" (tabs, screens) and "Test designer" (now the Tests & Outline and Edit Test screens), "Publish dialog" (now the Publish screen; the dialog wording removed); record any drift. `CODEBASE.md` §8.20 and §8.21 only (by line range: `grep -n "^###"`), and the test-count line if present. User guide: the new screens, Preview This Test, Edit Formula dialog, where Problems are. The lead sets backlog `CHG-006` Status and archives it only after the board's visual check. | 3 | none (docs, csproj, plist); lead runs the end-of-phase checks |

## 6. Filters, checks and file counts

**Per wave, the lead runs** (swarm plan section 3 Checks): iterate build
`dotnet build Olympus_2.sln -nologo -v q "-clp:ErrorsOnly;Summary"`, then
`dotnet test Olympus_2.sln --no-build -nologo --logger "console;verbosity=minimal" --filter "<filter>"`.

| Wave | Filter | Lead's wave-end checks |
|---|---|---|
| 1 | F | build green; F unchanged green; `git diff --stat` shows only the owned files; read the stub signatures against section 3 |
| 2 | F minus K, plus `FullyQualifiedName~FormulaDialog|FullyQualifiedName~FormulaGuideSections|FullyQualifiedName~SuiteNavigation|FullyQualifiedName~DesignerShortcut` | read 5.4 and 5.5 hunks fully (S tasks); confirm `PageOpeningTests` and `PublishSuiteTests` unchanged and green; open nothing in the app yet |
| 3 | F minus K, plus the named tests of 5.7 to 5.13 | read the 5.10 hunks fully; grep `Views/Designer` for `Expander` (none left in `TestEditorPane`); one accent button per screen header (grep `Classes="` of header buttons) |
| 4 | F minus K | confirm no `TestEditorPane` embed in `ScopePane`; Publish screen binding names equal to the old dialog's |
| 5 | F (K now rewritten, must pass) | grep `Width="1100"`, `Height="600"`, `Height="760"` return nothing in `Views/` |
| 6 | F | end of phase: `dotnet build … --no-incremental -warnaserror`, then the full `dotnet test` **twice** (swarm plan section 3); report counts only; then the board's visual check (section 9) |

**Tasks per model:** 26 tasks (5.2 to 5.27): **H = 23**, **S-start = 3** (5.4, 5.5, 5.10). Task 5.1 (this plan) is S-start by the swarm plan and not counted.

**Files owned per wave (axaml, code-behind and `.cs` counted once; NEW marked):** wave 1: 13 files
(2 style, 11 new or stub); wave 2: 9; wave 3: 10; wave 4: 9; wave 5: 9; wave 6: 6 (the csproj, plist, glossary, CODEBASE, guide and one new test).
**Ownership check:** within each wave no path appears twice. `TestSuitesViewModel.cs` is owned by 5.3 (wave 1) then
5.4 (wave 2); `SuiteHomeView`, `EditTestScreen`, `PreviewScreen` are stubbed by 5.3 and filled by 5.9, 5.11, 5.17
(different waves); `Styles/*` only by 5.2; `FormulaDialogViewModel.cs` only by 5.6; `PublishSuiteViewModel.cs` only
by 5.4; `SuiteListViewModel.cs` only by 5.7; the two layout test files only by 5.25.

## 7. Questions for the board

Each has a proposed default; the plan assumes the default unless the board says otherwise.

1. **Input Pages card** (decision 6, made here): hidden behind `SuiteHomeViewModel.InputPagesAvailable` (false) rather than shown as "coming". Default: hidden. OK?
2. **Open on a suite with no draft** (only released versions): go to a Versions screen (list of versions with Create Draft, Retire, etc.) instead of Home? Default: yes.
3. **Versions** have no card in the mock-up: reached from a Versions button in the home header and from Open on a released-only suite. Default: yes.
4. **Suite header** (description and suite constants): the mock-up has no card for it. Default: a side column on the Tests & Outline screen, shown when no test is selected. Alternative: a seventh home card.
5. **Grouped list** (critique rule 8, mock-up group rows with collapse and Rename): groups do not collapse or rename today (`OutlineViewModel`). Default: **not in this phase**; the pane is restyled only and a backlog entry is added. OK?
6. **Suite list filter** (rule 8) needs a new `FilterText` on `SuiteListViewModel`. Default: add it (additive).
7. **Test Library** keeps its own embedded `TestEditorPane` (one embed beyond the Edit Test screen), because decision 4 keeps its structure. Default: allowed exception to rule 5.
8. **Walkthrough editor**: stays as a section at the foot of Edit Test (the mock-up does not show it). Default: yes, no sub-tab.
9. **Problems card** opens the Publish screen with the problems list at its top (decision 3: full list on Publish). Default: yes; no separate Problems screen.
10. **Leaving a screen with unsaved edits**: never blocks; the existing autosave and a flush on Back To Suite List cover it. Default: yes.
11. **Edit Test breadcrumb** includes a Tests & Outline link (one more than the mock-up) so moving between tests is one click. Default: yes.
12. **Previous/next test arrows** on Edit Test (the header only says "test 1 of 6" in the mock-up)? Default: no.

## 8. Risks

- **`PageOpeningTests`** builds `new TestSuitesViewModel()` and opens the page: the new members must not need a draft, a dialog or a window (5.3, 5.4); `Screen` starts at `SuiteList`.
- **Layout tests** (six, K) fail on purpose between waves 2 and 5; they are rewritten in 5.25, not weakened. The old `DraftTabs` and `Height="760"` assumptions live only there and in the code-behind.
- **AvaloniaFact needs:** any test that creates a view or a view model that makes controls (`TestEditorViewModel` previews, `ScopeViewModel`, `PublishSuiteViewModel` hosted) is `[AvaloniaFact]`; `SuiteNavigationTests` mixes both and must mark each correctly (rule 7).
- **`OutlinePaneTests`** find controls by name and drive pointer and key events: 5.13 keeps every name and does not touch the drag code.
- **`TestEditorPane` reuse:** it is hosted by Edit Test, Scope (via `EditLayerTestCommand`) and Library at different widths; 5.10 must not assume the full-page width.
- **Publish as a screen:** the dialog and screen share one view model; the callback constructor must keep the dialog path byte-for-byte (success flag, `HasPublished`), or `PublishDismissTests` fail.
- **Shortcuts** depend on focus and `IsDialogOpen`; a screen host that is hidden (`IsVisible=false`) still exists, so the tunnel handler must test `Screen`, not visual presence.
- **Hidden hosts** keep all screens constructed (compiled bindings against null `DataContext`): each screen's view must tolerate a null view model (the existing `OutlinePaneTests` has such a case, `A_pane_without_a_view_model_does_not_throw`).
- **Formula dialog guide:** the guide's Markdown is the embedded `docs/formula-language.md`; the parser must not throw on any line (5.6 test over the real text).
- **Style test false positives:** shipped ShadUI/Avalonia attributes (`Background="Transparent"`) are on the allow-list with a reason; the second test keeps the list honest.
- **Size:** 23 Haiku tasks in five waves; a Sonnet failure stops the wave (swarm plan B2) and is reported to the board.

## 9. Not covered by tests

Whether it looks right: contrast between the three surfaces, the weight of the primary button, card and
breadcrumb spacing, the splitter feel, light and dark themes, the Edit Formula dialog layout at a small
window, and the Input Pages flag-on layout. The lead asks the board to look at **each screen in the app**
(suite list, Versions, suite home with five cards, Tests & Outline, Edit Test, Edit Formula dialog, Scope,
Preview and Try, Publish with problems, Releases, Test Library; light and dark; a 1366 x 768 window)
before the phase is called done and before `CHG-006` is archived. App launch and sign-in follow `CLAUDE.md`
section 5 (Rider's Run button, dev Admin account). The style test (5.26) and the rewritten layout tests
(5.25) cover only the absence of fixed sizes and literals, not appearance.
