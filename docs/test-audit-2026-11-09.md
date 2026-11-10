# Test-suite audit, 2026-11-09 (backlog CHG-004)

Every test file was read by an agent (8 areas, about 37,000 lines) and each test classified as
keep, fix, merge, delete or speed up; coverage gaps were noted and filled where a test could reach
them. Commits `9d50384`, `27d1742`, `c6320bd`.

## Result

| | Before (after merging `master`) | After |
|---|---|---|
| App tests (`Olympus_2.Tests`) | 2,164 | 2,220 (3 skipped by design) |
| Sync service tests | 42 | 46 |
| App test run time | 1 min 47 s | 58 s to 1 min 1 s (two runs) |
| Failures | 1 intermittent | 0 in two consecutive full runs |

## What changed

- **Set-up shared by every test** (`Infrastructure/TestEnvironment.cs`, `Data/Db.cs`): test
  connections run `PRAGMA synchronous = OFF` through `Db.TestConnectionPragma` (null in the app);
  each `TestDatabase` deletes its file on dispose; suite databases copy the plain template and seed
  on top (`fromEmpty: true` for the three tests about a new database).
- **App bug found by a test:** a PDF closed while it was still opening stayed locked
  (`DocumentViewerViewModel`). Fixed; `LoadTask` lets tests wait for the load.
- **App change for tests:** `DemoDataService.Add(includeImages: false)` skips the synthetic image
  series (default unchanged).
- **Tests that could not fail** now assert what their names say (header filter, render tests,
  weekly QC "Missed", site visit plan, sign dialog, back-fill, catch-count ratchet, and others).
- **Hidden failures:** the empty `catch` around save commands is gone at 9 sites.
- **Slow tests:** demonstration data tests merged or run without images; fixture migration tests
  read the class fixture's migrated databases; floorplan canvas tests merged 14 → 6.
- **Preview tests** that returned at once without an environment variable now report as skipped.

## Tests added (about 75 cases)

Client write refusal for 24 more write methods and the demo-removal refusal · database integrity
check (healthy, damaged) · failed backup does not stop an upgrade · Uid fallbacks and joined
database values · sync service limits and blank fields · document viewer dispose during load ·
Dosimetry command guards · floorplan canvas editing (duplicate, delete, read-only, keys, insert
image) · ROI/profile edge cases · drag threshold · shielding: cross-table preshielding, steel,
mammography note, CT isocentre on the barrier, nuclear medicine cases, structural checks of the
NCRP fits · formula argument and arity errors · suite pin replace · mapper edge cases.

## Tests removed (all folded into another test unless marked)

`Demo_series_are_anonymised` · `Demo_remove_deletes_series_rows_and_folders` ·
`Partial_files_never_remain_after_success` · `Importing_the_same_series_twice_does_not_duplicate_it` ·
the old header-filter test in `MeasurementToolTests` ·
`Expanded_width_never_squeezes_the_panes_below_their_minimum` ·
`Patient_position_of_pixel_centre_zero_is_image_position` · `Marking_a_key_image_puts_it_in_the_report` ·
`Layout_flags_follow_the_layout` · `Expand_toggles_between_docked_and_expanded` ·
`Key_6_applies_sixth_preset` · `A_key_press_makes_its_preset_current` ·
`Duplicate_models_are_reported_in_the_editor` · `Shielding_retry_of_a_plain_reload_…` ·
`Hosted_viewer_has_no_save_to_unit` · `CountRows_counts` · `TryCountRows_is_false_for_a_missing_table` ·
`The_old_table_really_lacks_the_new_columns` · `A_missing_reading_is_incomplete` ·
`Client_Report_Viewer_view_shows_the_load_error_banner…` · `ClearFilter_restores_the_list` ·
`Home_search_finds_nothing_but_does_not_crash…` · eight floorplan canvas interaction tests and a
few strip-tab, header-tab, side-panel, legacy-JSON and symbol-catalogue tests (merged) ·
`Item_colour_is_used_for_symbols` (**deleted**: a strict subset of the every-symbol colour test).

## Not done (backlog CHG-005)

- **NCRP 147 values without an independent check:** every Table A.1 fit except 5 spot rows, 8 of 9
  Table 4.7 distributions, one Table 4.5 row. Needs the published tables; not to be filled from
  an agent's memory. The structural checks added (transmission falls with thickness, harder beam
  transmits more, totals near the sum of parts) use ranges the agent chose.
- **Calculation paths still untested:** `ArcherCalculator` with no kVp (constants-file fit), CT
  140 kVp fallback, nuclear medicine "no practical thickness", combined-source preshielding.
- **"Does nothing" guard tests** in the QC, Resource, Dosimetry list and Shielding shortcut tests
  still only assert state the command would never change; they need the dialog-capture helper the
  Equipment Manager tests use.
- **Empty `catch` around saves** remains in the Q–Z view-model tests (removed in A–P).
- **Smaller items skipped:** corrupt assets-ZIP restore, `RunDeferred` catch branch, `ShowDistances`
  rendering, the five Not-performed propagation tests (merge), resets not in `finally` in the
  backup/photo/logo tests, several `[AvaloniaFact]` → `[Fact]` candidates.
- **Engine difference noticed:** the formula editor's `round()` rounds half away from zero; the
  suite and legacy engines round half to even. Each is tested for its own rule.
