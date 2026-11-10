# P5 · CHG-006 part 2: rebuild the Test Suites page: step plan

Date: 2026-11-10. Written by task 5.1 (wave 0); **revised the same day after the board's answers** (section 7).
Form: a phase section of `2026-11-10-backlog-swarm-plan.md` (the "swarm plan"). Its sections 1 (Facts),
2 (Board decisions B1-B9) and 3 (Rules for every phase: lead duties, model ladder, waves, briefs, **rules
block 1-9**, checks, version and docs, branches) apply unchanged and are referenced by number, not copied.
Branch: `backlog/p5-suites-rebuild` from an up-to-date `master`. Target design:
`docs/design/test-suites-redesign/mockup-final.html` (mock-up C). Requirements: the ten rules of
`docs/design/test-suites-redesign/critique.md` section 5.

## 1. Scout summary (read-only, 2026-11-10)

**What exists.** `Views/TestSuitesView.axaml` (53 lines): `TabControl PageTabs` (Suites, Releases, Test
Library) over `shadUi:DialogHost DialogLayer`. The Suites tab is a `ScrollViewer` holding `SuiteListPane` +
`VersionListPane` (both `DataContext="{Binding List}"`, forced to Height 240 once a draft is open) over a
`Grid Height="760"` with a Publish button and a nested `TabControl DraftTabs` (Draft = `SuiteDraftPane`,
Scope = `ScopePane`). `SuiteDraftPane` hosts `OutlinePane` (fixed 320 column) beside `TestEditorPane` (when
`Editor` is set) or the suite header editor. `TestEditorPane` (255 lines) is seven `Expander`s (Identity,
Inputs, Calculation, Limits, Walkthrough, Live preview, Problems) and hosts `WalkthroughEditorPane` and
`LivePreviewPane`; five `controls:FormulaEditor` boxes (`ConditionEditor`, `FormulaTextEditor`,
`LimitMinEditor`, `LimitMaxEditor`, `LimitPassEditor`), each with a `Ghost IconButton` bound to
`ExpandFormulaCommand` (`TestEditorViewModel.ExpandFormula`, opens P1's `FormulaDialogView`). The same
`TestEditorPane` is also embedded by `ScopePane` (`Editor`) and by `LibraryPane` (`Editor`, a
`LibraryViewModel` property with its own `_editingEntry` and dirty flag). Dialogs on
`TestSuitesViewModel.Dialog`: `PublishSuiteView`, `NewTestPatternView`, `FormulaDialogView`; `TryDraftView`
is shown from the draft; Yes/No questions go through `ConfirmAsync`.
`TestSuitesView.axaml.cs` holds the shortcuts (Ctrl+S/P/Z/Y/N/D, Alt+Up/Down) and reads
`PageTabs.SelectedIndex` and `DraftTabs.SelectedIndex` (`onDesigner`).

**Draft saving today.** `SuiteDraftViewModel` wraps `DraftEditorViewModel<SuiteDefinition>` (`Core`):
every edit marks `IsDirty` and starts a timer (`AutosaveInterval` 2 minutes, `IDraftTimer`,
`SuiteDraftViewModel.TimerFactory` for tests); `Flush()` / `SaveCommand` write to the database and clear
`IsDirty`; undo/redo keep whole-definition snapshots; `TestSuitesViewModel.FlushOpenDraft()` and
`Dispose()` save when the page is left; `ReportUnsavedEdits`/`WriteRecoveryCopy`/`LeaveNotice` cover a
failed save. So today nothing is ever "unsaved for long": the autosave is the safety net.

**Group name in the suite definition.** `SuiteTest.Section` (`Models/Testing/Suites/SuiteDefinition.cs`
line 71, a string, default "General") is the only place a group exists; there is no group record. So **a
group name is persistable** (rename = set `Section` on every test of the group, no format change), but **an
empty group cannot be stored**. `OutlineViewModel` builds `OutlineSectionViewModel` rows from `Section`
values (`BuildSections`, `Groups`, `NormalizeSection`); group header rows are inert today.

**Hard-coded literals in `Views/Designer/*.axaml` (the checklist; every item goes to the owning task).**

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
| `SuiteSeedBanner.axaml` | none (not on this page: used by `AdminView`, `HomeView`; no task) |
| `Views/TestSuitesView.axaml` | Height 760, Height 240 (style), Margin `0,0,0,8`, columns `*,2*` (removed with the shell) |

No hex colours and no literal `FontSize` exist; the work is inline `FontWeight`, spacing, margins, fixed
heights/widths and columns. Existing tokens (Theme.axaml): `SpaceXs` 4, `SpaceSm` 8, `SpaceMd` 12, `SpaceLg` 16,
`SpaceXl` 24, `Space2Xl` 32, `CardPadding`, `PanelPadding`, `PanelHeaderPadding`, `IconButtonSize`,
`SurfaceRaisedColor`, `SelectionColor`, `AccentColor`, `BorderColor`. Existing classes (Controls.axaml):
`Border.Panel`, `Panel.Padded`, `Border.PanelHeader`, `Border.Callout`, `StackPanel.EmptyState`,
`TabControl.Strip`, `TabControl.SubTabs`, `Border.StatusBadge`, `Button.IconButton`, text classes `PageTitle
Title SectionTitle PanelTitle FieldLabel Hint Body Secondary ItemTitle ErrorText`, ShadUI `Outline`, `Ghost`,
`Destructive`.

**Tests (names only).** Layout-asserting, rewritten in task 5.27 and never weakened:
`Designer/TestSuitesViewRenderTests` (`The_page_draws_its_tabs_and_panes_when_shown`,
`The_draft_editor_gets_a_usable_height_at_a_laptop_window_size`,
`Without_a_draft_the_suite_cards_use_the_available_height`), `Designer/TestSuitesAssemblyTests`
(`The_page_has_the_Suites_Releases_and_Test_Library_tabs_and_the_library_tab_draws`,
`The_draft_toolbar_shows_the_new_buttons_and_enables_them_by_the_selection`,
`The_draft_keeps_a_usable_height_with_the_extra_toolbar_buttons`); `Designer/LibraryTabTests` only if it finds
the embedded editor (task 5.27 checks and records why). Saving/autosave tests (**must stay green unchanged**,
because autosave timing is kept, section 3): `Designer/DraftEditorTests`, `Designer/SuiteDraftSaveTests`,
`Designer/TestEditorCalculationTests`, `Designer/WalkthroughLifecycleTests`, `Designer/LibraryTabTests`,
`Designer/TestSuitesAssemblyTests.Flushing_the_open_page_saves_a_pending_library_edit_too`. View-bound, stay
green: `Views/OutlinePaneTests` (filter, three buttons, Alt+Up/Down, drop position, no-view-model case),
`Views/WalkthroughEditorPaneTests`, `ViewModels/PageOpeningTests`
(`new TestSuitesViewModel()`), `ViewModels/FormulaDialogTests`, `Designer/OutlineTests`,
`Views/PageLayoutGuardTests`, `Views/FormulaEditorTests`. Style-test pattern: `Views/SharedStyleTests.cs`.

## 2. Requirements: the ten critique rules, mapped to tasks

| Rule | Requirement (short) | Satisfied by |
|---|---|---|
| 1 | One task in focus | 5.4, 5.5 (router shows one screen), 5.10, 5.13, 5.16; Suite header beside the outline (Q4) |
| 2 | One primary button per screen; Destructive never beside it | headers of 5.8, 5.9, 5.10, 5.12, 5.13, 5.16, 5.19, 5.20, 5.25, 5.26 |
| 3 | No fixed-height panes; one scrollbar per view | 5.5 (760 and 240 go), 5.11, 5.13, 5.20, 5.25, 5.26, 5.28 (test) |
| 4 | Formula editing in a dialog or focus | Board decision 2 amends it: short formulas inline with Expand and the P1 dialog; 5.11 (inline boxes, read-only Input summary), 5.6 (dialog: preview, variables and a rendered guide beside the editor) |
| 5 | The same editor is never embedded in three places | **one editor everywhere**: the Edit Test screen (5.12) serves suite tests, scope layer tests (5.16, 5.4 `EditSource`) and library tests (5.25, 5.4); no pane embeds `TestEditorPane` any more except `EditTestScreen` |
| 6 | Header names suite, version, layer, plus a way back; at most one tab level | 5.4 (`Breadcrumbs`), 5.5 (breadcrumb bar; `DraftTabs` removed; the page tabs are hidden while Edit Test is open so Definition/Walkthrough is the only visible tab level), 5.10 |
| 7 | Three surface levels, selection colour, 4.5:1 text, three text grades | 5.2, 5.8 to 5.15 use them; 5.28 asserts the classes exist |
| 8 | List with header, filter, name first; **groups collapse, rename, reorder by drag and keyboard** | 5.8 (name first, filter), 5.7 (group collapse and rename behaviour), 5.14 (group header rows), 5.9, 5.25 |
| 9 | Styles are classes; `Reading`, `StepCard`, `StepDropZone` defined; one origin-row style; no literal widths | 5.2, 5.8 to 5.26 (remove literals), 5.28 (test, allow-list) |
| 10 | Named entry and exit; publish and try return to the same place | 5.4 (`GoBackCommand`, `PreviousScreen`), 5.10 (cards are entries), headers of 5.12/5.13/5.16/5.19/5.20 |
| ADD-006 | Reserve a focused view for the input page | `SuiteScreen.InputPages` reserved (5.3); home card shown disabled (5.10) |

## 3. Navigation model (stubs 5.3, logic 5.4 and 5.7, shell 5.5)

**Vocabulary (glossary "Overloaded words" and Testing area checked).** "task" is overloaded (Calendar
task) and "page" is a sidebar page, so code and docs say **screen** for one full-page step inside the Test
Suites page and **suite home** for the card screen. "Home" alone is `HomeViewModel`, so new names start
`Suite…` or say what they are. "Test designer" in the glossary is replaced by the screens. New glossary rows
(5.29): Suite home, Suite screen, Breadcrumb (suite), Home card, Leave check, Group (suite test group =
`SuiteTest.Section`; never "section" in the UI: the on-screen word is "Group").

**New types (all NEW, `ViewModels/Designer/` unless noted).** `SuiteScreen` enum: `SuiteList, Versions, Home,
Outline, EditTest, Scope, Preview, InputPages, Publish` (`InputPages` reserved for P6, no view). `SuiteEditSource`
enum: `Suite, Layer, Library`. `BreadcrumbItem` record: `Text`, `Target` (`SuiteScreen?`), `PageTab` (`int?`: a
crumb that returns to a page tab, used by the library crumb). `SuiteHomeCardViewModel`: `Title`, `Summary`,
`Screen`, `IconName`, `Tone` (None, Attention, Blocked), `IsAvailable`, `UnavailableText`, `OpenCommand`.
`SuiteHomeViewModel`: `Cards` in order Tests and Outline, Input Pages, Scope, Preview and Try, Problems, Publish;
`InputPagesAvailable` (false now; **P6 sets it true to enable the card**), rebuilt from the open draft. `LeaveChoice`
enum (`Save, Discard, Stay`) and `LeaveScreenViewModel` (`Prompt`, three commands, result) for the leave check.

**Input Pages card (answer 1).** Shown on the home between Tests and Outline and Scope, **disabled**, with the
label "Coming with input pages" (`UnavailableText`), no Open button enabled. `IsAvailable` = `InputPagesAvailable`.
P6 flips the one switch, adds `InputPagesScreen` NEW and `IsInputPagesScreen`; the home layout needs no edit
(`SuiteHomeView` lays out whatever `Cards` holds).

**`TestSuitesViewModel` additions (navigation unless marked).** `Screen`, `PreviousScreen`, `PageTab` (int, bound
to `PageTabs.SelectedIndex`), `EditSource`, `IsLibraryEdit`, `ShowSuiteLinks` (= `EditSource != Library`: Preview
link, Tests & Outline crumb, prev/next, position text), one visibility bool per screen (`IsSuiteListScreen`,
`IsVersionsScreen`, `IsHomeScreen`, `IsOutlineScreen`, `IsEditTestScreen`, `IsScopeScreen`, `IsPreviewScreen`,
`IsPublishScreen`), `Home`, `Breadcrumbs`, `ActiveEditor` (Library: `Library.Editor`; Layer: `Scope.Editor`; Suite:
`Draft.Editor`), `EditingLayerName`, `Publishing`, `ActiveSaveCommand` (suite/layer: the draft's save; library:
the library entry's save), `PendingEdits`. Commands (all `async`, all through the leave check):
`ShowScreenCommand(SuiteScreen)`, `OpenSuiteCommand`, `BackToSuiteCommand`, `BackToListCommand`, `GoBackCommand`,
`NavigateToCrumbCommand(BreadcrumbItem)`, `OpenTestCommand(SuiteTest)`, `PreviousTestCommand`, `NextTestCommand`
(outline order, group by group, skipping nothing: collapsed groups are only a view state), `PreviewThisTestCommand`,
`EditLayerTestCommand`, `EditLibraryTestCommand(entry)` (sets `EditSource = Library`, `Screen = EditTest`,
`PreviousScreen` kept, `PageTab = 2`), `BackToLibraryCommand`, `PublishCommand` (now sets `Screen = Publish`, creates
`Publishing`; no dialog). `PatternDialog`, `FormulaDialogView`, `NewTestPatternView`, `LeaveScreenView` stay dialogs.

**Other view models (navigation-only unless marked).** `PublishSuiteViewModel`: second constructor with an
`Action<bool>` close callback (the dialog constructor and `PublishSuiteTests`/`PublishDismissTests` stay valid).
`SuiteDraftViewModel`: **marked, not navigation**: `SelectedTestPosition` text, `HasPendingEdits`,
`MarkEditBaseline()`, `DiscardToBaseline()` (leave check, below). `LibraryViewModel`: **marked**: `HasPendingEdits`,
`DiscardEditor()`, a save method the page can call (its Save already exists inside the editor; the task reads
`LibraryViewModel` around the `_dirty` / line 253 save path and wraps it, no behaviour change). `SuiteListViewModel`:
**marked**: `FilterText` (answer 6, additive). `OutlineViewModel`: **marked, task 5.7**: group collapse and rename
(below). Unchanged: `TestEditorViewModel`, `ScopeViewModel`, `LivePreviewViewModel`, `TryDraftViewModel`,
`VersionListViewModel`, `ReleasesViewModel`, `WalkthroughEditorViewModel`, `FormulaDialogViewModel` (except 5.6).

**Breadcrumb and back.** Recomputed when `Screen`, suite, version, layer or `EditSource` change. Suite flow:
`Test Suites › <suite>`, then Home: `<suite> v3 Draft`; Outline: `… › Tests & Outline`; EditTest:
`… › Tests & Outline › Edit Test` (answer 11); Scope, Preview, Publish: `… › <screen>`; layer test:
`… › Scope › Edit Test (<layer>)`. Every screen header has `Back To Suite`; Home has `Back To Suite List`.

**Edit Test for a library test (answer 7): what differs.** A library test has no suite, version, layer, outline
or scope. The same `EditTestScreen` shows it with `ShowSuiteLinks = false`: breadcrumb `Test Suites › Test Library ›
<test name>` where the `Test Library` crumb has `PageTab = 2` and returns to the Test Library tab (`BackToLibraryCommand`,
header button `Back To Test Library`); **hidden**: Preview This Test, previous/next arrows, the position text and the
Tests & Outline crumb; the Walkthrough tab stays (library tests carry step lists); the one accent button is `Save
Test` bound to `ActiveSaveCommand` (the library save); the leave check uses `LibraryViewModel.HasPendingEdits`;
Discard reloads the entry. In the Test Library tab, `LibraryPane` keeps the list and its toolbar and gains an
**Edit Test** button per selected entry (`EditLibraryTestCommand`); its embedded editor column is removed.
While `Screen == EditTest` (any source) the shell hides `PageTabs` and shows one `EditTestScreen` over the
page body, so the tab strip and the Edit Test tabs never show together.

**Edit Test tabs (answer 8).** `EditTestScreen` hosts a `TabControl.Strip` with two items, **Definition**
(`TestEditorPane`: Identity, Input summary, Calculation and Limits, all inline formula boxes with Expand) and
**Walkthrough** (`WalkthroughEditorPane` on `ActiveEditor.Walkthrough`); `TestEditorPane` no longer hosts either
the walkthrough, the Live preview or Problems. Previous/next arrows (answer 12) sit in the header next to the
position text.

**Leave check (answer 10), designed in task 5.4.** Facts: today every edit autosaves after 2 minutes and
`Flush()` saves at once. Design:
- *Editing screens* = Outline, EditTest (any source), Scope. On entering one, `MarkEditBaseline()` stores a
  snapshot of the draft (the same whole-definition snapshot undo uses) and zeroes a pending-edit counter; for a
  library edit the baseline is the entry's saved text.
- `HasPendingEdits` = edits since the baseline that were not saved **explicitly** (Save Test, Ctrl+S, the leave
  prompt's Save). **Autosave is kept exactly as it is** (it writes to the draft row every 2 minutes as crash
  protection) and does **not** clear `HasPendingEdits`; `DraftEditorViewModel`, its timer and every autosave
  test are unchanged.
- **Discard** = `DiscardToBaseline()`: restore the baseline snapshot (rebuild outline and editor, as Undo does),
  then `Flush()` so the draft row also returns to the baseline (this overwrites anything autosave wrote since
  entry). So Discard restores the state the screen had when it was opened. After Save, the baseline is retaken.
- Every navigation command goes through `RequestScreenAsync` (leave check): no pending edits = no prompt; with
  pending edits show `LeaveScreenView` (Save, Discard, Stay): Save flushes and goes; Discard restores and goes;
  Stay changes nothing (screen and edits kept). Previous/next test arrows, crumbs, `Back To …`, Preview This
  Test, Edit In Layer, Publish and Ctrl+P all use it. Switching a page tab (Suites to Releases) is not a screen
  change and does not ask: the edits stay pending in memory.
- **Closing the page or the app** with pending edits: not prompted (a dialog cannot be relied on while the page
  disposes); they are **saved**, as today (`FlushOpenDraft`, `Dispose`, library flush), because dropping them
  would lose work. A test asserts this (Q13).
- Prompt UI: `Views/Designer/LeaveScreenView.axaml(.cs)` NEW (a small dialog on the page's `DialogManager`,
  registered in the `TestSuitesViewModel` constructor beside the others; width `DialogWidthMd`; accent button Save;
  Discard is `Destructive`, apart; Stay is Outline).

**Group collapse, rename (answer 5), task 5.7.** `OutlineSectionViewModel` gains `IsExpanded` (view state, default
true, kept in a name-keyed dictionary on `OutlineViewModel` so it survives rebuilds; **not persisted**, not
in the definition; an active filter expands the groups that match), `IsRenaming`, `EditName`, `TestCount`.
`OutlineViewModel` gains `ToggleGroupCommand(group)`, `BeginRenameCommand`, `CommitRenameCommand`,
`CancelRenameCommand`, `AddGroupCommand`. **Persistence:** rename sets `Section` on every `SuiteTest` of the
group through the existing change callback (so Undo, autosave, the leave check and publish all see it); no
format change. A rename to an empty text is refused; a rename to an existing group name is refused with a
message (no silent merge). **Add Group** creates a new test in a new group ("New group n"), because **an empty group
has no place in the definition format**; if the board wants empty groups kept, that is a definition-format change
which is **not in this phase**: task 5.7 STOPs and reports to the lead instead of changing
`SuiteDefinition.CurrentSchemaVersion`. Keyboard: `Alt+Up/Down` and the visible-test walk
(`OutlineViewModel` around line 233) skip tests of collapsed groups but still move a test across them; Left/Right
collapse and expand the group of the selected test; Enter or F2 on a group renames it. Drag of a group
header is **not** added (dragging tests between groups exists).

**Reaching existing view models.** Screen hosts set `DataContext`: list and Versions: `List`; Home: `Home`;
Outline: `Draft`; EditTest: the page (`TestSuitesViewModel`, it binds `ActiveEditor` and the flags above);
Scope: `Scope`; Preview: the page (binds `ActiveEditor.Preview`); Publish: `Publishing`. Screens reach page
commands with `$parent[views:TestSuitesView].((vm:TestSuitesViewModel)DataContext)` (the pattern at
`SuiteDraftPane.axaml` lines 18-20). Releases and Test Library keep their tab positions and view models.

**Keyboard.** `onDesigner` = `Screen` is Outline or EditTest; Ctrl+S runs `ActiveSaveCommand` (explicit Save, so
it rebaselines); Ctrl+P runs `PublishCommand` through the leave check; nothing on SuiteList or Versions.
The ten tests in K (section 5) that open a suite and look for controls, among them five of `DesignerShortcutTests`, are rewritten by 5.27; the rest of `DesignerShortcutTests` stays green unchanged.

## 4. Shared style classes and tokens (contracts, task 5.2)

Added to `Styles/Controls.axaml` and `Styles/Theme.axaml`; names fixed here. Values reuse existing tokens and
`*Color` resources only; where a token replaces a literal it takes that literal's value.

**Classes:** `Border.Panel.Raised`; `Border.ScreenHeader` (title and actions row: raised surface, bottom border,
`PanelHeaderPadding`); `Border.HomeCard` with `:pointerover`, `.Attention`, `.Blocked`, `.Unavailable` (muted, no
hover); a `ListBoxItem:selected` rule using `SelectionColor` for lists in `Border.Panel` (checked against
`SharedStyleTests`); `StackPanel.Breadcrumb`, `Button.Crumb`, `TextBlock.CrumbSeparator`, `TextBlock.CrumbCurrent`;
`:is(TextBlock).RowTitle` (replaces inline `FontWeight`), `:is(TextBlock).CardCount`; `Border.OriginRow.Make`,
`Border.OriginRow.Model`, `Border.OriginKey`; `Border.GroupRow` (group header row, collapsible, with
`:pointerover`) and `Button.Chevron`; `Rectangle.DropLine`; `Border.StepCard`, `Border.StepDropZone`; `Reading`
(the element type at `LivePreviewPane.axaml` lines ~29 and 62; the task looks it up); `StackPanel.StackXs/StackSm/StackMd`;
`Grid.GridSm`; `:is(Control).GapBottomXs/GapBottomSm/GapTopSm/GapRightSm`; `GridSplitter.Side`.
**Tokens (`x:Double`):** `DialogWidthMd` 560, `DialogWidthLg` 760, `DialogWidthXl` 900, `DialogBodyMaxHeight` 640,
`SideColumnWidth` 320, `SideColumnMinWidth` 240, `LabelColumnWidth` 180, `FormEditorMinHeight` 320,
`ListHeightSm` 160, `ListHeightMd` 240, `ListHeightLg` 420, `FieldMinWidth` 140. A content region never gets
a literal or token `Height` (rule 3).

## 5. Waves

Models: **H** = Haiku (B2 ladder), **S-start** = Sonnet first, reason stated. "Rules" lists the rules-block items
(swarm plan section 3) that matter; the brief pastes the whole block. All tasks apply rules 1, 2, 9. No task
builds, tests or commits; "Check" is what the lead runs after the wave. Every view task also gets its section 1
literals row and the section 4 class list, pasted. Wave filter
F = `FullyQualifiedName~Designer|FullyQualifiedName~Suites|FullyQualifiedName~PageOpening|FullyQualifiedName~SharedStyle`.
**K** (known-red until 5.27) = these 10 existing tests, which open a suite and then look for controls on a page that now lands on the suite home: `TestSuitesAssemblyTests` (`Suggest_From_Pattern_opens_the_dialog…`, `Save_To_Library_puts_the_selected_test…`, `The_draft_keeps_a_usable_height_with_the_extra_toolbar_buttons`, `The_draft_toolbar_shows_the_new_buttons_and_enables_them_by_the_selection`), `TestSuitesDraftLayoutTests.The_draft_editor_gets_a_usable_height_at_a_laptop_window_size`, `DesignerShortcutTests` (`Ctrl_Shift_I_adds_an_input_to_the_selected_test`, `F2_opens_the_rename_panel_of_a_published_test`, `New_test_duplicate_undo_redo_and_save_work_from_the_keyboard`, `The_draft_area_shows_the_outline_the_test_editor_and_the_suite_header_editor`, `The_Suite_Header_button_shows_the_suite_header_editor_again`). The three `TestSuitesViewRenderTests` and `The_page_has_the_Suites_…tabs…` of section 1 are rewritten by 5.27 too. **Joining K after wave 3** (red by design, rewritten in 5.27 with the same intent and assertions, only setup or host changed, never weakened): all 6 tests of `Views/WalkthroughEditorPaneTests`, `TestEditorCalculationTests.The_pane_draws_its_groups_with_the_formula_editor_and_the_typeset_preview`, and `PublishDismissTests.Escape_after_a_publish_still_refreshes_the_page` (and maybe `The_close_button_after…`). Exclude K from F by name until 5.27. After 5.4 the lead also watches `PublishDismissTests`: assertions about a Publish dialog after `PublishCommand` (still green) join 5.27's list if they go red later.

### Wave 1 · contracts (parallel, disjoint)

| Task | Model | Owned files | What | Rules | Check |
|---|---|---|---|---|---|
| 5.2 | H | `Styles/Controls.axaml`, `Styles/Theme.axaml` | Add every class and token of section 4; no existing selector changed. | 4 | build; `SharedStyleTests` |
| 5.3 | H | NEW `ViewModels/Designer/SuiteScreen.cs`, `SuiteEditSource.cs`, `BreadcrumbItem.cs`, `SuiteHomeViewModel.cs`, `SuiteHomeCardViewModel.cs`, `LeaveChoice.cs`, `LeaveScreenViewModel.cs`; `ViewModels/Designer/TestSuitesViewModel.cs`; NEW stub views `Views/Designer/SuiteHomeView.axaml(.cs)`, `EditTestScreen.axaml(.cs)`, `PreviewScreen.axaml(.cs)`, `LeaveScreenView.axaml(.cs)` | Create the types and members of section 3 with **empty bodies** (commands do nothing, bools false, `Cards` empty) and add them to `TestSuitesViewModel` (partial class, `[ObservableProperty]`, `[RelayCommand]` as in the file). Stub views: empty `UserControl`, `x:Class`, `x:DataType` (`SuiteHomeViewModel`; `TestSuitesViewModel` for `EditTestScreen` and `PreviewScreen`; `LeaveScreenViewModel`), code-behind constructor. `Screen` stays `SuiteList`; no behaviour change. | 3, 4, 5 | build `-warnaserror`; F unchanged and green |

### Wave 2 · logic, shell, formula dialog, outline groups (parallel, disjoint)

| Task | Model | Owned files | What | Rules | Check |
|---|---|---|---|---|---|
| 5.4 | **S-start** | `ViewModels/Designer/TestSuitesViewModel.cs`, `SuiteHomeViewModel.cs`, `SuiteHomeCardViewModel.cs`, `LeaveScreenViewModel.cs`, `PublishSuiteViewModel.cs`, `SuiteDraftViewModel.cs` (the four marked members only), `LibraryViewModel.cs` (the marked members only), NEW `Tests/Olympus_2.Tests/Designer/SuiteNavigationTests.cs`, NEW `Tests/Olympus_2.Tests/Designer/LeaveCheckTests.cs` | Implement section 3: screens, breadcrumbs (suite, layer and library variants), every command through `RequestScreenAsync`, `ActiveEditor`/`EditSource`/`ActiveSaveCommand`, prev/next in outline order, `Publishing` with the callback constructor, cards (Input Pages disabled with its label, flag), leave check with baseline, `DiscardToBaseline`, library variants, registration of `LeaveScreenView`. Tests: each command's screen and crumbs; Open with a draft vs released-only suite; Preview This Test then Back returns to EditTest; prev/next order and none for a library test; library edit crumbs and `Back To Test Library`; flag false gives a disabled Input Pages card, true an enabled one; **leave check: no edits = no prompt; Save keeps the edits and rebaselines; Discard restores the entry state and the draft row (including after an autosave tick fired through `TimerFactory`); Stay keeps screen and edits; pending edits are saved when the page is disposed or `FlushOpenDraft` runs**; library Discard reloads the entry. **Reason S-start:** a state machine woven through `LoadDraft`, `OnListChanged`, `FlushOpenDraft`, `CloseDraft`, the scope view model's lifetime, publish closing, dialog results and the snapshot machinery; Haiku would almost certainly break existing designer tests or the autosave. | 3, 5, 7 | build; F minus K plus `SuiteNavigation`, `LeaveCheck`, the six saving tests of section 1 |
| 5.5 | **S-start** | `Views/TestSuitesView.axaml`, `Views/TestSuitesView.axaml.cs` | Router shell: a top row with the breadcrumb bar (`Breadcrumb`, `Button.Crumb`); below it a grid with `TabControl.Strip` `PageTabs` (Suites, Releases, Test Library, structure kept; `SelectedIndex` bound two-way to `PageTab`; `IsVisible` false while `IsEditTestScreen`) and a single `EditTestScreen` overlay shown while `IsEditTestScreen`; inside Suites one host per screen bound to the `Is…Screen` bools hosting `SuiteListPane`, `VersionListPane`, `SuiteHomeView`, `SuiteDraftPane`, `ScopePane`, `PreviewScreen`, `PublishSuiteView`; `DialogHost` kept; remove the 760 and 240 heights, the draft `ScrollViewer`, `DraftTabs`. Code-behind: `onDesigner` from `Screen`, drop `DraftTabs`, keep `IsDialogOpen` and every shortcut, Ctrl+S via `ActiveSaveCommand`. **Reason S-start:** one file wires every other task's view and holds the focus and shortcut code; Haiku would almost certainly mis-bind or drop shortcuts (`DesignerShortcutTests`). | 3, 4 | build; F minus K (the shortcut tests in K are rewritten by 5.27; the others in `DesignerShortcutTests` must pass) |
| 5.6 | H | `Views/Designer/FormulaDialogView.axaml`, `ViewModels/Designer/FormulaDialogViewModel.cs`, NEW `Models/Testing/Suites/Formulas/FormulaGuideSections.cs`, NEW `Tests/Olympus_2.Tests/Designer/FormulaGuideSectionsTests.cs` | Board decision 2. `FormulaGuideSections.Parse(string)` returns `GuideSection(Title, Lines)` (headings to titles, list and table rows to lines without markers, code blocks as code lines); pure; `FormulaGuide` untouched. `FormulaDialogViewModel.GuideSections` (keep `GuideMarkdown`, `Examples`). View: sections as `SectionTitle` + `Body` in a scroller, replacing the raw `SelectableTextBlock`; literals replaced (`StackSm`, `GridSm`, `GapBottomXs`, `DialogWidthXl`, `FormEditorMinHeight`, `ListHeightSm`, the `16` column a `GridSplitter.Side`). Keep `ExpandFormulaCommand`, Apply/Cancel, Title, Context, Errors. Tests: sample, the real guide yields its headings, empty text yields none, no line throws. | 3, 4, 5, 7 | build; `FormulaDialogTests`, `FormulaGuideSectionsTests`, `FormulaEditorTests` |
| 5.7 | **S-start** | `ViewModels/Designer/OutlineViewModel.cs` (includes `OutlineSectionViewModel`), NEW `Tests/Olympus_2.Tests/Designer/OutlineGroupTests.cs` | Group collapse and rename of section 3 (`IsExpanded` dictionary, rename commands writing `Section` through the change callback, `AddGroupCommand`, keyboard walk skipping collapsed groups, filter expands matches). Tests: collapse hides tests from `Sections`' visible list but keeps them in the definition; rename changes `Section` of every test, is undoable, refused when empty or taken; collapse state survives a rebuild; Alt+Down across a collapsed group; Add Group makes one test in a new group. **STOP and report to the lead** if the task finds it needs an empty group persisted or any change to `SuiteDefinition`/schema version. **Reason S-start:** it interleaves with the undo snapshot, `_shownKey` rebuild suppression, selection and the visible-order walk that `OutlinePaneTests` and `OutlineTests` pin; Haiku would almost certainly break the keyboard reorder. | 3, 5, 7 | build; `OutlineTests`, `OutlineGroupTests`, `OutlinePaneTests` |

### Wave 3 · the flow screens (parallel, disjoint)

| Task | Model | Owned files | What | Rules | Check |
|---|---|---|---|---|---|
| 5.8 | H | `Views/Designer/SuiteListPane.axaml(.cs)`, `ViewModels/Designer/SuiteListViewModel.cs` | Suite list screen: `PanelHeader` "Test Suites", filter box (shared search icon, as `PageLayoutGuardTests` requires), Import Suite (Outline), New Suite if the command exists (else report); rows **name first**, modality muted, version and `StatusBadge`; one Open button per row (`OpenSuiteCommand`); `RowTitle`; `EmptyState`; add `FilterText` and the filtered view (additive). | 3, 4, 5, 6, 7 | build; `SuiteListTests` + F minus K |
| 5.9 | H | `Views/Designer/VersionListPane.axaml(.cs)` | Versions screen: `ScreenHeader` with suite name, existing commands kept, `RowTitle`, `Back To Suite List`; no card height. | 3, 4 | build; F minus K |
| 5.10 | H | `Views/Designer/SuiteHomeView.axaml(.cs)` | Suite home: `ScreenHeader` (suite name, "Version N draft, saved HH:mm", Versions button, `Back To Suite List`), wrapping `ItemsControl` of `Cards` (`HomeCard`, `ItemTitle`, `Hint`/`CardCount`, tones); one Open/Review button per card, **disabled with `UnavailableText` "Coming with input pages" when `IsAvailable` is false**; the Publish card has the one accent button. | 3, 4 | build; `SuiteNavigationTests` + F minus K |
| 5.11 | **S-start** | `Views/Designer/TestEditorPane.axaml(.cs)` | The **Definition** content only: replace the seven `Expander`s with headed sections (`SectionTitle`): Identity (name, group, frequency and today's other identity fields; "Group" labels), Input (read-only summary of inputs and readings; the six-column grid is the part ADD-006 replaces, do not build on it), Calculation and Limits (the five formula boxes inline, typeset preview and valid line, **each keeps its `ExpandFormulaCommand` button**). Removed from the pane: Walkthrough (now the tab), Live preview (now `PreviewScreen`), Problems (Home and Publish). Keep every `x:Name` a test or code-behind finds (grep `TestEditorPane.axaml.cs` and `Tests` first). Remove every section 1 literal. Must lay out at full page width only (no other host remains). **Reason S-start:** 255 lines, five formula editors with bindings and named controls, and the removal of two hosted panes; Haiku would almost certainly drop a binding or a name a test relies on. | 3, 4, 6 | build; `TestEditorCalculationTests`, `TestEditorSchemaTwoTests`, `TestSuitesWalkthroughTests`, `FormulaDialogTests` + F minus K |
| 5.12 | H | `Views/Designer/EditTestScreen.axaml(.cs)` | Edit Test screen (DataContext the page): `ScreenHeader` with test name, `SelectedTestPosition`, previous/next arrow buttons (`PreviousTestCommand`, `NextTestCommand`), Preview This Test (Outline), `Back To Suite` (or `Back To Test Library` when `IsLibraryEdit`), the one accent button **Save Test** (`ActiveSaveCommand`); suite links hidden when `ShowSuiteLinks` is false; layer chip when `EditingLayerName` is set; body: `TabControl.Strip` with **Definition** (`TestEditorPane` on `ActiveEditor`) and **Walkthrough** (`WalkthroughEditorPane` on `ActiveEditor.Walkthrough`), one scroller per tab. | 3, 4 | build; F minus K |
| 5.13 | H | `Views/Designer/SuiteDraftPane.axaml(.cs)` | Tests and Outline screen: `ScreenHeader` ("Tests & Outline", `Back To Suite`, accent **Add Test**); icon-button toolbar with tooltips for the commands that exist today (Undo, Redo, Duplicate, Remove Test (Destructive, apart from Add Test), Suite Header, Suggest From Pattern, Save To Library) and shortcut hints in tooltips; `OutlinePane` fills the width; Suite header editor (description, constants) in a `GridSplitter.Side` column shown when no test is selected (Q4); `TestEditorPane` is **no longer hosted here**. Literals 320/240/180/160/64 and `Spacing 4` gone. | 2, 3, 4 | build; `DraftEditorTests` + F minus K |
| 5.14 | **S-start** | `Views/Designer/OutlinePane.axaml(.cs)` | `PanelHeader` with title and filter (names kept for `OutlinePaneTests`), the three buttons, origin rows via `Border.OriginRow.*` (local copy deleted), `DropLine`, legend `OriginKey`, an "Edit Test" button per row (`OpenTestCommand`), and **interactive group header rows** (`Border.GroupRow`: chevron toggling `IsExpanded`, name, count, Rename (inline `TextBox` bound to `EditName`, Enter commits, Esc cancels), Left/Right/F2 keys), collapsed groups hidden from drag and keyboard targets. Drag and Alt+Up/Down code kept; only adapt it to the new row structure. **Reason S-start:** the code-behind hit-tests rows for the drop position and focus; adding collapsible headers changes that structure and Haiku would almost certainly break the drop-position and focus tests. | 3, 4, 6 | build; `OutlinePaneTests`, `OutlineTests`, `OutlineGroupTests` |
| 5.15 | H | `Views/Designer/LeaveScreenView.axaml(.cs)` | The leave prompt dialog bound to `LeaveScreenViewModel`: `PanelTitle` "Save changes?", a `Body` line naming the screen, buttons Save (accent), Discard (`Destructive`, separated), Stay (Outline); `DialogWidthMd`; no literals. | 3, 4 | build; `LeaveCheckTests` |

### Wave 4 · scope, preview, publish (parallel, disjoint)

| Task | Model | Owned files | What | Rules | Check |
|---|---|---|---|---|---|
| 5.16 | H | `Views/Designer/ScopePane.axaml(.cs)` | Scope screen (suite level only): `ScreenHeader` (`Back To Suite`), layer row, resolved list with `OriginRow` classes (local copies deleted), `TestComparisonPane` beside it; **remove the embedded `TestEditorPane`**; the selected row gets an accent-free "Edit In Layer" button (`EditLayerTestCommand`); literals gone. | 3, 4 | build; `ScopeTests`, `ScopeComparisonTests` + F minus K |
| 5.17 | H | `Views/Designer/TestComparisonPane.axaml(.cs)` | Restyle: `LabelColumnWidth`, `Gap…` classes. | 4 | build; `ScopeComparisonTests` |
| 5.18 | H | `Views/Designer/LivePreviewPane.axaml(.cs)` | Restyle: `Reading` defined, spacing classes. | 4 | build; `LivePreviewTests` |
| 5.19 | H | `Views/Designer/PreviewScreen.axaml(.cs)` | Preview and Try screen (DataContext the page): `ScreenHeader` (test name, `Back` via `GoBackCommand`, `Back To Suite`, accent **Try Draft On Unit**), `LivePreviewPane` on `ActiveEditor.Preview` in one scroller, a test picker when entered from the home card. | 3, 4 | build; `LivePreviewTests`, `TryDraftTests` |
| 5.20 | H | `Views/Designer/PublishSuiteView.axaml(.cs)` | Publish **screen**: `ScreenHeader` with accent **Publish** and `Back To Suite`; **Problems list first** (errors block, warnings each acknowledged), then change note and `SuiteDiffView`; MinWidth/MaxHeight/220 scroller removed (one scrollbar); every binding and command kept. | 3, 4 | build; `PublishSuiteTests`, `PublishDismissTests` + F minus K |
| 5.21 | H | `Views/Designer/SuiteDiffView.axaml(.cs)` | Restyle: `RowTitle`, spacing classes. | 4 | build; `PublishSuiteTests` |
| 5.22 | H | `Views/Designer/TryDraftView.axaml(.cs)` | Dialog restyle: `DialogWidthMd`, `DialogBodyMaxHeight`, spacing classes. | 4 | build; `TryDraftTests` |

### Wave 5 · dialogs, other tabs, layout tests (parallel, disjoint)

| Task | Model | Owned files | What | Rules | Check |
|---|---|---|---|---|---|
| 5.23 | H | `Views/Designer/NewTestPatternView.axaml(.cs)` | Dialog restyle: 13× `Spacing 4` to `StackXs`, `DialogWidthLg`, `DialogBodyMaxHeight`, `RowTitle`, `SideColumnWidth` for `260`. | 4 | build; `NewTestPatternTests` |
| 5.24 | H | `Views/Designer/WalkthroughEditorPane.axaml(.cs)` | Restyle for the Walkthrough tab: `StepCard`, `StepDropZone`, spacing classes, remaining sizes to classes/tokens; `Background="Transparent"` stays (allow-list). | 4 | build; `WalkthroughEditorPaneTests`, `WalkthroughEditorTests` |
| 5.25 | H | `Views/Designer/LibraryPane.axaml(.cs)` | Test Library tab, structure kept (list, Add To Suite, Rename, Delete, Save To Library as today) minus the editor column: `PanelHeader` on the list, `GridSplitter.Side`/token replaces `340`, **Width 1100 and Height 600 removed**, an **Edit Test** button for the selected entry (`EditLibraryTestCommand`, the one accent button; Add To Suite becomes Outline), `EmptyState` when nothing is selected, **no `TestEditorPane` embed**; Delete stays `Destructive`, apart. | 2, 3, 4 | build; `LibraryTabTests` |
| 5.26 | H | `Views/Designer/ReleasesPane.axaml(.cs)` | Releases tab, structure kept: **Width 1100 and Height 600 removed**, `LabelColumnWidth` ×3, `SideColumnWidth`, spacing classes, one accent button, Destructive apart. | 2, 3, 4 | build; `ReleasesTabTests`, `ReleasePinTests`, `ReleaseTemplateColumnTests` |
| 5.27 | H | `Tests/Olympus_2.Tests/Designer/TestSuitesViewRenderTests.cs`, `Tests/Olympus_2.Tests/Designer/TestSuitesAssemblyTests.cs`, `Tests/Olympus_2.Tests/Designer/DesignerShortcutTests.cs`, `Tests/Olympus_2.Tests/Designer/TestSuitesDraftLayoutTests.cs`, `Tests/Olympus_2.Tests/Designer/PublishDismissTests.cs` (now certain: `Escape_after_a_publish_still_refreshes_the_page` and maybe `The_close_button_after…`; Publish is a screen, so the same intent is: after publish, leaving the Publish screen by Back or Escape refreshes the page once and the draft is gone), `Tests/Olympus_2.Tests/Views/WalkthroughEditorPaneTests.cs` (6 tests: host the Walkthrough tab on `EditTestScreen`, i.e. `WalkthroughEditorPane` and its preview block, instead of `TestEditorPane`), `Tests/Olympus_2.Tests/Designer/TestEditorCalculationTests.cs` (`The_pane_draws_its_groups_with_the_formula_editor_and_the_typeset_preview`: the Live preview, Walkthrough and Problems groups left `TestEditorPane`; assert the remaining groups there and the live preview on `PreviewScreen`), `Tests/Olympus_2.Tests/Designer/LibraryTabTests.cs` (only the assertions that need the old embedded library editor; the reason is written in the reply) | Rewrite the ten K tests (plus the four layout tests of `TestSuitesViewRenderTests`/`TestSuitesAssemblyTests` listed in section 1) with **the same intent and the same assertions; only the setup changes**: navigate with `ShowScreenCommand(SuiteScreen.Outline)` or `OpenTestCommand(test)` to the screen that now hosts the control (the test editor is on Edit Test; the suite-header editor is in the Outline side column; toolbar buttons on Outline), **never weakening**. Layout intents: three tabs and the list screen draw; after `ShowScreenCommand(Outline)` the outline fills the window with no fixed 760 height (assert `Bounds.Height` follows the window at a laptop size); toolbar buttons exist and enable by selection; the list uses the available height; the library tab draws, `EditLibraryTestCommand` shows the Edit Test screen with the library crumb and no Preview link. `[AvaloniaFact]` as the current tests. | 7 | build; F **without K** |

### Wave 6 · style test, version and docs (parallel, disjoint)

| Task | Model | Owned files | What | Rules | Check |
|---|---|---|---|---|---|
| 5.28 | H | NEW `Tests/Olympus_2.Tests/Views/DesignerStyleTests.cs` | `[Fact]` scan of `Views/Designer/*.axaml` and `Views/TestSuitesView.axaml` (locate the repo as other file-reading tests do, else walk up to the `.sln`): no `FontWeight=`, no literal `Height=`/`Width=` on content, `MinWidth`/`MaxHeight` only as `{DynamicResource …}`, no literal `Spacing`/`RowSpacing`/`ColumnSpacing`/`Margin`, no `#hex`, no numeric `FontSize=`, no numeric column/row widths other than `*`, `Auto`, `n*`; allow-list as `file -> reason` (start: `Background="Transparent"`) plus a second test that every allow-list entry still matches; plus an `[AvaloniaFact]` that the section 4 tokens and classes resolve; **no `TestEditorPane` is hosted outside `EditTestScreen`** (text scan). `Sentence_style_names`. | 7 | build; the new tests + F |
| 5.29 | H | `Olympus_2.csproj`, `Packaging/macOS/Info.plist` (both strings), `glossary.md`, `CODEBASE.md`, `docs/user-guide/test-suites.md` | Patch version +1 (csproj and both plist strings; next number if `master` has it; never below `SyncOptions.MinimumAppVersion`). Glossary: add the rows of section 3; edit "Test Suites page", "Test designer", "Publish dialog" (now the Publish screen), "Formula dialog" (rendered guide); record any drift. `CODEBASE.md` §8.20 and §8.21 only (by line range), plus the test-count line if present. User guide: screens, groups (collapse, rename), Edit Test tabs and arrows, library test editing, the Save/Discard/Stay prompt, Edit Formula dialog, Problems. The lead sets the `CHG-006` Status after the board's visual check. | 3 | none; lead runs the end-of-phase checks |

## 6. Filters, checks and counts

Per wave the lead runs (swarm plan section 3 Checks): `dotnet build Olympus_2.sln -nologo -v q "-clp:ErrorsOnly;Summary"`,
then `dotnet test Olympus_2.sln --no-build -nologo --logger "console;verbosity=minimal" --filter "<filter>"`.

| Wave | Filter | Lead's wave-end checks |
|---|---|---|
| 1 | F | build green; F unchanged green; `git diff --stat` shows only owned files; stub signatures against section 3 |
| 2 | F minus K, plus `FormulaDialog|FormulaGuideSections|SuiteNavigation|LeaveCheck|OutlineGroup|DesignerShortcut` and the six saving tests | read the 5.4, 5.5, 5.7 hunks fully; confirm `PageOpeningTests`, `PublishSuiteTests`, `DraftEditorTests`, `SuiteDraftSaveTests` unchanged and green |
| 3 | F minus K plus the named tests | read the 5.11 and 5.14 hunks fully; grep `Expander` (none in `TestEditorPane`); one accent button per header |
| 4 | F minus K | grep: `TestEditorPane` hosted only in `EditTestScreen`; Publish bindings equal the old dialog's |
| 5 | F (K rewritten, must pass) | grep `Width="1100"`, `Height="600"`, `Height="760"` return nothing in `Views/` |
| 6 | F | end of phase: `dotnet build … --no-incremental -warnaserror`, full `dotnet test` **twice**; counts only; then the board's visual check (section 9) |

**Waves:** 6. **Tasks:** 28 (5.2 to 5.29): **H = 23, S-start = 5** (5.4, 5.5, 5.7, 5.11, 5.14); 5.1 (this plan) is not counted.
**Files owned per wave** (axaml + code-behind + `.cs` once, NEW included): wave 1: 17; wave 2: 13; wave 3: 15; wave 4: 11; wave 5: 11; wave 6: 6.
**Ownership check:** no path appears twice in a wave. Across waves: `TestSuitesViewModel.cs` 5.3 then 5.4;
`SuiteHomeView`, `EditTestScreen`, `PreviewScreen`, `LeaveScreenView` stubbed by 5.3, filled by 5.10, 5.12, 5.19, 5.15;
`LeaveScreenViewModel.cs` 5.3 then 5.4; `OutlineViewModel.cs` only 5.7; `SuiteListViewModel.cs` only 5.8; `LibraryViewModel.cs`
only 5.4; `Styles/*` only 5.2; `FormulaDialogViewModel.cs` only 5.6; `PublishSuiteViewModel.cs` only 5.4; layout test files only 5.27.

## 7. Questions for the board

**Answered 2026-11-10** (the plan above implements them): 1 Input Pages card shown, disabled, "coming with input pages",
one switch `InputPagesAvailable`; 2 Open on a released-only suite goes to Versions; 3 Versions via a header button;
4 Suite header in a side column of Tests and Outline; 5 group collapse and rename built now (persisted in
`SuiteTest.Section`, no format change; empty groups cannot exist, Add Group makes a group with its first test);
6 suite list filter added; 7 library test opens in the same Edit Test screen, no embedded editor anywhere else;
8 Walkthrough is a tab inside Edit Test; 9 Problems card opens Publish with the list on top; 10 leave check
Save, Discard or Stay (section 3); 11 Edit Test crumb includes Tests and Outline; 12 previous/next arrows on Edit
Test, not for a library test.

**Open (defaults assumed unless the board says otherwise):**

13. **Closing the page or the app with pending edits** cannot show a prompt reliably: default, the edits are **saved** (as today), not discarded and not asked. OK?
14. **The leave check runs on every screen change**, including Tests & Outline to Edit Test, prev/next and Preview This Test, so a user who edits then previews is asked each time. Default: as you said, no exemptions; say so if Preview and Try should be exempt.
15. **Add Group** creates a group with a new first test because the definition format cannot store an empty group. Default: yes. (Storing empty groups needs a format change, outside this phase.)
16. **Group header drag** (moving a whole group) is not added; only tests drag. Default: not added.

## 8. Risks

- **Leave check vs autosave:** Discard must restore the baseline in memory and in the draft row; an autosave tick between entry and Discard would otherwise persist edits. Covered by a `LeaveCheckTests` case that fires the timer through `SuiteDraftViewModel.TimerFactory`. Autosave tests are listed as must-stay-green in section 1; none is rewritten.
- **`PageOpeningTests`** builds `new TestSuitesViewModel()`: the new members must not need a draft, dialog or window; `Screen` starts at `SuiteList`; a draft loaded at construction does not change `Screen`.
- **Library tests lose their embedded editor:** `LibraryTabTests` may assert it; 5.27 updates only those assertions with the reason in its reply; library save/flush behaviour is unchanged.
- **One `EditTestScreen` for three sources:** `ActiveEditor` must switch cleanly (the form being replaced is disposed by `OnEditorChanging`); layer and library editors are separate instances, so no shared disposal. A test covers switching Suite to Library and back.
- **Collapsed groups and the keyboard walk** (5.7, 5.14): the visible-order walk and the drop-position hit test are pinned by `OutlinePaneTests`; both are S-start for this reason.
- **K tests** (ten, section 5) fail on purpose in waves 2 to 4 and are rewritten in 5.27 (same assertions, new setup), not weakened; `PublishDismissTests` is watched for the same reason after 5.4.
- **AvaloniaFact:** anything that makes controls or a view model that makes controls is `[AvaloniaFact]`; `SuiteNavigationTests` and `LeaveCheckTests` mix both and mark each (rule 7).
- **Publish as a screen** shares one view model with the dialog: the callback constructor must keep the dialog path unchanged or `PublishDismissTests` fail.
- **Shortcuts** depend on focus and `IsDialogOpen`; hidden hosts still exist, so the handler tests `Screen`, not visual presence; `Ctrl+S` now means an explicit Save and rebaselines.
- **Hidden screens stay constructed:** every screen view must tolerate a null view model (see `OutlinePaneTests.A_pane_without_a_view_model_does_not_throw`).
- **Formula guide parser** must not throw on any line of `docs/formula-language.md` (tested over the real text).
- **Style test false positives:** the allow-list carries reasons; its second test keeps it honest.
- **Behaviour loss the board must accept:** input editing in `TestEditorPane` is read-only until P6 (task 5.11 removed Add Input / Remove Input and the editable input list; the Input section is a summary). Inputs of existing suite tests can still be changed only through the definition tests drive today (the view models keep their commands), not from the screen.
- **Size:** 28 tasks in six waves; a Sonnet failure stops the wave (B2) and goes to the board.

## 9. Not covered by tests

Whether it looks right: contrast between the three surfaces, weight of the primary button, card and breadcrumb
spacing, the disabled Input Pages card, group header rows and inline rename, the Edit Test tabs and arrows,
the look of the leave prompt, splitter feel, light and dark themes, the Edit Formula dialog at a small window.
The lead asks the board to look at **each screen in the app** (suite list, Versions, suite home with the
disabled Input Pages card, Tests & Outline with a collapsed and a renamed group, Edit Test Definition and
Walkthrough tabs, a library test in Edit Test, Edit Formula dialog, the Save/Discard/Stay prompt, Scope,
Preview and Try, Publish with problems, Releases, Test Library; light and dark; a 1366 x 768 window) before the
phase is called done and `CHG-006` is archived. Launch and sign-in follow `CLAUDE.md` section 5. **Known gaps for the board's visual check:** the suite home lacks "Version N draft, saved HH:mm" and the per-card
counts (the view model has none yet); there is no New Suite button (no command exists); the Publish card's
button reads "Open" (per-card text not yet specific). The style test
(5.28) and the rewritten layout tests (5.27) cover only the absence of fixed sizes and literals, not appearance.
