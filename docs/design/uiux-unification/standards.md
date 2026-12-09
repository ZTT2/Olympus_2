# Olympus UI/UX unification: shared standards (v2)

These are the rules every page follows after the review. They came from the brief's S1-S10 plus the patterns all
eight page reviews found independently. Each page's improvements point at them.

## How work is split between pages
- **Dashboard is for seeing.** Tiles, charts and ranked lists. Nothing on it edits. Every tile, bar and row opens the
  thing it counts, in the Site Workspace or in a cross-site list. Its one primary button is Open Site Workspace.
- **Boards is for planning.** Visits, retests and tasks are planned there. A card opens its work in the Site Workspace.
- **Site Workspace is for doing.** Everything physics on one site or unit happens there: units, tests, visits,
  follow-ups, QC, shielding, dosimetry, documents, contacts.
- **Cross-site lenses** (Equipment Manager, QC, Follow-ups, Shielding, Dosimetry, and Test Equipment for instruments)
  list records across all sites. Their rows open in the hub. They use the same side sheets as the hub, so a record
  is edited the same way wherever you meet it.
- **Tool and education pages** (DICOM Viewer, Resources, Test Suites, Report Templates, Sim Rad, Sim Med, CBT) stay
  separate but share every pattern below. Where they touch a site or unit they link to the hub.

## The Site Workspace hub
1. **Left:** the Sites and units tree. It never hides itself. It can be collapsed to a rail of site initials with
   status dots (Ctrl+B).
2. **Site tabs, one row, fixed order:** Overview, Units, Visits (new), Tests, Follow-ups (Open / Resolved / All),
   QC (new), Shielding, Dosimetry, Documents (absorbs Attached Reports), Contacts. Extra tabs go under More when narrow.
3. **Unit tabs:** Overview (with a strip for any draft in progress), Tests, Follow-ups, Performance, Images, Service
   Log, Components, Documents, Tasks, Reference Model. These move over from the Equipment Manager.
4. **Header:** one primary. On a site: Start Visit (Ctrl+Shift+V), which merges Plan Visit and the survey. On a unit:
   Start or Continue Test (Ctrl+T). Edit (F2) and Add (Ctrl+N) are secondary. The rest goes in the ⋯ menu.
5. **Tests and visits run inside the hub**, under a crumb back to the site or unit. Close returns there, not to the
   Equipment Manager.
6. **All editing in one docked side sheet** (site, unit, contact, document, follow-up, service call, dose report,
   QC check). The sheet pushes the content aside instead of covering it.
7. **Hand-off contract:** every cross-site row has Open in Site Workspace (Enter on the lens, or Ctrl+Enter). It
   lands on the right site, tab and row with its sheet open, and a return chip goes back to the source page with its
   filters kept.
8. **The "Open in Equipment Manager / Follow-ups / Dosimetry / Shielding" buttons leave the hub.**

## Layout and look
- **S1 Page header.** Every page has a title and a one-line lead. Today only 18 of 118 views have a PageTitle; Boards,
  Follow-ups and QC leave it out on purpose. Actions sit on the right in fixed order: ⋯ overflow (with Refresh F5),
  secondary buttons, then **exactly one primary** with its shortcut on the button. Today several pages have two or
  more primaries, or none.
- **S2 Filter bar.** Under the header: search (Ctrl+F, 200 ms debounce) on the left, filter chips, then view switch
  and sort on the right. Active filters are removable chips with Clear all. Count tiles and clickable chart bars on
  list pages become count chips in this bar; the charts themselves live on the Dashboard.
- **S3 One list style.** Selected row has the teal edge and tint. Row actions show on hover or selection at the row
  end. Multi-select swaps the filter bar for a bulk-action bar.
- **S4 Side sheet for editing.** Records are edited in a docked right-hand sheet. Footer order: status on the left,
  then Cancel, then secondary actions, then the one primary (Save Ctrl+S, or Ctrl+Enter). Destructive actions go in
  the sheet's ⋯ menu, never as a bare icon beside Edit. Modal dialogs only for confirmations and one-question steps.
- **S5 Status pills.** Status is always a pill with a word. One tone set app-wide: ok, warn, bad, info, neutral
  (today Pass/Warning/Fail sits beside Warn/Bad, and there are two badge mechanisms). Fixed meanings: overdue or
  failed = bad, due soon = warn, open request or waiting = info, current or done = ok.
- **S6 Tabs.** One underline tab style with count badges for sections; segmented control only for view modes.
  Ctrl+1..n switches tabs and the keys show in tooltips. Today there are three tab patterns (SubTabs, TabControl,
  Segmented used as a section switch).
- **S7 Feedback.** Toasts with Undo for reversible actions (including Acknowledge and Withdraw, not only deletes).
  Banners for page-level problems; errors next to the field or card that failed, with Retry. Skeletons while
  loading. Never show 0 before the real number is known. Empty states name the one next step.
- **S8 Scope chip.** Every cross-site page shows a scope chip: All sites, one site, My units, or one physicist.
  Settings shows its own scope: Your account, This computer, or Practice.
- **S9 Hand-off.** See the hub's hand-off contract above. Education pages cross-link the same way (Sim Rad to CBT,
  Sim Med debrief to CBT, a CBT exercise that opens a study or scenario).
- **S10 One key map.** Ctrl+N is the page primary's create; Ctrl+Shift+N the secondary create (Shielding today binds
  Ctrl+N to two actions, and the Equipment Manager to four). F2 edit, Delete delete (with Undo), Enter open, Ctrl+Enter
  open in hub or confirm a sheet, Ctrl+S save, Ctrl+P publish (Test Suites today uses it for Preview), F5 refresh,
  Esc close.
- **S11 One editor frame** for large editors (shielding design and verification, dose report, Test Suites and Report
  Templates designers, testing dialog): Back with the path, title and status pill, a save-state line ("Unsaved
  changes, last saved 14:02"), and one primary that follows the stage (Save, Sign, Publish).
- **S12 One verb per action.** Today the same action is called Apply, Set, Use, Log, Open or Show on different
  pages. Pick one per action and record it in glossary.md.
- **S13 Console mode.** Live pages (a running Sim Med scenario, the DICOM viewport) may go dark and use bigger
  targets, but keep the header order, pills and verbs.

## Performance rules
- **P1 Keep pages alive.** Each page's view model is recreated on every visit (HomeViewModel.cs:100, 371), so every
  page reloads and loses its filters and scroll. Keep the page and refresh it in the background.
- **P2 Load a tab the first time it is opened**, off the UI thread, with a skeleton. The Equipment Manager already
  does this; the Site Workspace, Admin, Settings and Client Report Viewer load everything up front.
- **P3 Virtualise long lists.** No view in the app uses a virtualising panel. ItemsControl inside a ScrollViewer is
  everywhere (53 lists in the Site Workspace alone).
- **P4 Read once per refresh.** The Dashboard makes 13 database reads on open and reads the units table 5 times. Each
  page should read sites and units once and share them.
- **P5 Update in place.** Boards moves, follow-up saves and QC records write on the UI thread and then reload the
  whole page. Update the changed row, write in the background, show a toast with Undo.
- **P6 Debounce typing** by about 200 ms and search a prebuilt index (CBT re-parses every text on each keystroke).
- **P7 Decode images at the size shown**, rows in view first (Sim Rad thumbnails decode full size; the shielding
  floor plan decodes on the UI thread).
- **P8 Build only the view on screen.** Sim Med keeps six workspaces in the visual tree and refreshes them ten times
  a second.

## Style drift to consolidate (Styles/Controls.axaml, 118 view files)
- 9 header-bar classes for one job (PanelHeader 75 uses, SectionHeader 48, ScreenHeader 17, and 6 more). Target 3.
- 9 title styles; ItemTitle and RowTitle are identical. 7 label styles; FieldLabel equals the Secondary text style,
  and FormLabel is used 9 times with no style defined.
- Secondary buttons drawn two ways: Secondary (138 uses) and Outline (638). 21 Button selectors.
- 3 tab patterns, 2 status-badge mechanisms, 5 panel or note patterns (Panel, Callout, SectionBody, FormCard, and
  PhotoFrame used as a warning notice).

## User guides that are out of date
client-report-viewer.md (no Acknowledge or requests), daily-qc.md (technologists now see it; the page is titled QC),
dosimetry.md (no levels, timeline, tiles), report-templates.md (still calls the WYSIWYG canvas block cards), follow-ups.md (old grid), sim-med.md (first monitor page only),
simulation.md (no Scanner tab, wrong sidebar group).

## What the running app showed (dark theme, demo data, 2026-12-08)
- **Four copies of "pick a site, then a unit".** Equipment Manager, Site Workspace, QC, Shielding and the Client Report
  Viewer all open on the same grid of site cards. After a site is picked, Equipment Manager, QC, Shielding and the
  Client Report Viewer each show the same SITE band (photo, address, contact) above their own unit list. Dosimetry
  picks the site with a drop-down chip instead. This is the strongest case for the hub: one site picker, in the
  Site Workspace, and the lens pages become cross-site lists that open into it.
- **The create button moves around.** Add Task is top right on Boards; Add Unit, Add Instrument, Add Report and New
  Design sit in a panel header; New Study sits inside the Studies panel; Test Suites puts it in the side pane;
  Report Templates and the DICOM Viewer use ribbons. S1 fixes this.
- **Titles live in the top bar** on most pages, while Sim Rad and CBT repeat them in the page. S1 makes this one rule.
- **Double-click on a unit row opens Edit Unit as a modal** that covers the unit's details and tabs. S4 replaces it
  with the docked sheet; Enter or double-click should open, F2 should edit.
- **The Dashboard is a worklist** with Start test, Schedule and Open buttons on each row, as the Dashboard review says.
- You run the dark theme. Every mockup now has a Dark theme button (or add #dark to its address); its colours come
  from Themes/dark.json.
