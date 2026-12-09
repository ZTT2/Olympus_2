# UI/UX unification: item status

One row per improvement. Workers set Status and Commit on their own rows only, in the same commit as the work.
Status: `todo` · `doing` (claimed in .agent-claims.md) · `done` · `skipped` (say why in Notes) · `blocked`.

Details of each page item: `findings/<page>.md`. Foundation items are defined in `plan.md`.

| Id | Wave | Page | Improvement | Size | Status | Commit | Notes |
|---|---|---|---|---|---|---|---|
| FND-01 | 1 | Shared | Shared PageHeader control and three header bars instead of nine (= SHL-08) | M | done | 04f5a866 | Bars: PageBar, PanelBar (.Tools), GroupBar (.Accent) in Styles/HeaderBars.axaml; old names are aliases that draw as before; Grid.TableHeader/BarrierHeader (Shielding, view-local) become GroupBar in wave 3. Proof: Sim Physics |
| FND-02 | 1 | Shared | One type ramp, five button roles, one tab style, one status pill (= SHL-09) | L | done | 99212ee9 | Ships as aliases: Outline = Secondary, SubTabs = Tabs, StatusBadge = Pill/StatusPill, RowTitle = ItemTitle, Hint = Caption; pages drop the old names in their wave |
| FND-03 | 1 | Shared | Docked SideSheet host: edit a record beside its list (S4) | M | done | 22469807 | Proof: Test Equipment's instrument editor (sheet takes the detail pane's place) |
| FND-04 | 1 | Shared | FilterBar control: search with 200 ms debounce, chips, Clear all, view switch, bulk-action bar (S2, S3) | M | done | 78474edc | `Controls/FilterBar` + `FilterBarState` (on/off chips before choice chips, sort, result count, `FilterAsync` off the UI thread, `CaptureInto`/`ApplyFrom` for saved views); Ctrl+F via `ListShortcuts.FilterBox`. No page converted; pages adopt it in their wave. |
| FND-05 | 1 | Shared | Feedback kit: Undo toast for any reversible action, page banner, skeleton, empty state (S7) | M | done | 1f4cded1 | `UndoOffers` + `ViewModelBase.DoWithUndo` (deletes' toast goes the same way), `controls:Banner` (LoadErrorBanner is now a Warn banner), `controls:Skeleton` + `LoadState.ShowsSkeleton`, `controls:EmptyState`, `controls:UpdatedNote` (the SHL-02 "Updated just now" note; proof: Dosimetry's list header). Pages adopt in their own wave; the sign-in skeleton stays with SHL wave 8. |
| FND-06 | 1 | Shared | Keep pages alive between visits, load tabs on first open, virtualised list helpers (= SHL-02, P1-P3) | M | done | 4d68984b | Opt-in `IKeptPage` (Dosimetry is the proof), `LazyTab<T>`/`LazyTabs`, `VirtualItemsControl`; pages adopt in their own wave. Not built: the "Updated just now" note and sign-in skeleton (FND-05 / SHL wave 8). |
| FND-07 | 1 | Shared | One key map (S10) and one verb per action in glossary.md (S12) | S | done | 0f7b3f4f | KeyMap + KeyMapTests (conflicts in the map and per view); verbs in glossary.md. Fixed Shielding Ctrl+N x2 (Start Verification is Ctrl+Shift+N) and the Test Suites Ctrl+P label; EQM Ctrl+N x4 waits for EQM-10 (listed in KeyMapTests.KnownPageClashes). |
| FND-08 | 1 | Shared | Shared editor frame for large editors: back, title, state pill, save state, stage primary (S11) | M | done | 02b1fe80 | Controls/EditorFrame.cs; proof: dose report editor |
| ADM-01 | 8 | Administration | Tabs grouped by job, with a page header | S | done | 3a56deec | Tabs Accounts (count), Practice, Backups and recovery, Security, Multi-user Sync, Maintenance; PageHeader whose Primary follows the tab; tab bodies in Views/Admin*Tab.axaml |
| ADM-02 | 8 | Administration | Edit accounts in a side sheet | M | done | 3a56deec | UserEditorFields shared by the dialog and the SideSheet; site search + "N of M sites"; IsDirty; Reset Password and Delete in the sheet menu |
| ADM-03 | 8 | Administration | One toolbar and row actions like every list | S | done | 3a56deec | FilterBar + row actions (pencil, key, ⋯ Delete) shown on hover/selection; F2/Enter/double-click edit, Del delete, Ctrl+N add; reload icon gone (F5 in header menu) |
| ADM-04 | 8 | Administration | Access and state as pills, with filter chips | S | done | 3a56deec | Access pill (Admin info, Physicist ok, others neutral); State pills: Must change password, No sites assigned, Not signed in for 90+ days (warn), "<release> pinned" (info); chips Needs attention (count) and Access |
| ADM-05 | 8 | Administration | The audit trail as a fast, filterable tab | M | done | 3a56deec | AdminAuditTrailViewModel: AuditTrail.Page (200, SQL filters), Load Older, chips User/Record/Date, Enter opens a site or unit in the hub; old AuditLogView dialog and its view model deleted in round 2 (uix-r2-misc) |
| ADM-06 | 8 | Administration | A data-protection summary at the top of Backups | S | done | 3a56deec | Four ProtectionTiles (database backup, asset backup, recovery key, sync) with one action each; stale after 7 days |
| ADM-07 | 8 | Administration | Restore shows what will be lost | M | done | 3a56deec | Question names kind/date/size and counts AuditTrail.ChangedSince by record kind; computer name not shown (not stored with a backup) |
| ADM-08 | 8 | Administration | Intervals and dose levels edit like one table | S | done | 3a56deec | Interval and dose level tables commit on leave/Enter with DoWithUndo; interval rows show units following them; brand Save/Cancel footer only while changed |
| ADM-09 | 8 | Administration | Load each tab when it is opened | S | done | 3a56deec | LazyTab per tab (accounts only at open); sync settings read once for the Sync tile. Page not made IKeptPage |
| ADM-10 | 8 | Administration | Destructive actions look and sit the same | S | done | 3a56deec | Danger Zone cards (Backups: three restores; Maintenance: Remove Demonstration Data), all Destructive; one Primary per tab in the header |
| SHL-01 | 8 | App shell | WORK group with a site switcher | M | done | 122650ea | Sidebar WORK / ACROSS ALL SITES; site switcher (Ctrl+Shift+S) with 5 recent sites, pins, All sites; `ShellPlacesStore` per account. Status dot on pinned units not built (handoffs) |
| SHL-02 | 1 | App shell | Keep pages alive between visits | M | done | 4d68984b | built as FND-06 |
| SHL-03 | 8 | App shell | Refresh the bell on a schedule, not on every page | S | done | 122650ea | Reads at a sign-in's first page, bell open, 5 min, after a sync run; on-save refresh not built (bell open reads fresh) |
| SHL-04 | 8 | App shell | Search that waits for you, and remembers | S | done | 122650ea | 150 ms pause + background search via the view's timer; "Searching documents…"; Recent group; index built after sign-in in the background |
| SHL-05 | 8 | App shell | Header: where you are, then search, then status | S | done | 122650ea | Breadcrumb (Site Workspace / site / unit), search, status cluster jobs, sync pill (moved from sidebar foot), bell |
| SHL-06 | 8 | App shell | Resolve sync conflicts from the flyout | S | done | 122650ea | Keep, Use This Version…, Rename, Open in Site Workspace (sites/units) via `SyncConflictsViewModel`; status pill; All conflicts and devices |
| SHL-07 | 8 | App shell | Sign-in errors where you are looking | S | done | 0dee410b | Inline error until typing, Caps Lock note, Signing in… / Checking with the sync service…, last username (`last-sign-in.txt`), Not you?; plus the sign-in skeleton left by FND-05/06 |
| SHL-08 | 1 | App shell | A shared PageHeader and three header bars instead of nine | M | done | 04f5a866 | built as FND-01 |
| SHL-09 | 1 | App shell | One type ramp, five button roles, one tab style, one badge | L | done | 99212ee9 | built as FND-02 |
| SHL-10 | 8 | App shell | Warn before the idle lock and say what is held | S | done | 0dee410b | Warning bar a minute before (Stay Signed In, any input), lock card lists kept page, simulations, sync |
| BRD-01 | 4 | Boards | A real page header, and tabs only for views | S | done | 8398ec34 | PageHeader: board picker, Plan Week, More menu (Edit columns, Add/Close board, Reload), New task; view tabs only. Left: count badges on tabs |
| BRD-02 | 4 | Boards | Kinds of planned work: Visit, Retest, Test due, Task | L | todo | |  |
| BRD-03 | 4 | Boards | "Needs planning" tray beside the board | M | todo | |  |
| BRD-04 | 4 | Boards | Cards open the work in the Site Workspace | M | done | 8398ec34 | Part: Open in Site Workspace in the task sheet; pipeline cards open the hub with a return chip. Left: Start Survey/Start Test kind actions and the hub "From Boards" band (need BRD-02) |
| BRD-05 | 4 | Boards | Edit tasks in a side sheet, not a modal | M | done | 8398ec34 | SideSheetState + Views/TaskEditorFields (shared with the dialog other pages still use); Delete in the sheet menu; entry points BoardsNavigator.OpenWeek/PlanWeek/OpenTask |
| BRD-06 | 4 | Boards | Swimlanes: group the board by site or by person | M | todo | |  |
| BRD-07 | 4 | Boards | Filter without rebuilding, and a virtualised archive | S | done | d8b0ae67 | Part: filter debounce (FilterBarState.SearchDelay), archive in a virtualising ListBox. Left: toggle card visibility instead of rebuilding, S3 archive table, filter chips |
| BRD-08 | 4 | Boards | Instant card moves with Undo | M | todo | |  |
| BRD-09 | 4 | Boards | One card anatomy and loading skeletons | S | todo | |  |
| BRD-10 | 4 | Boards | Two-week planning lane instead of the week strip | M | todo | |  |
| CBT-01 | 6 | CBT | Header in the shared order, with a key for Add | S | done | 9d81f062 | PageHeader: ⋯ (Edit Section, Delete Section, Reload F5) then Add last; Add opens the menu of kinds (click or Ctrl+N) instead of a split button (PageHeader has no split primary) |
| CBT-02 | 6 | CBT | One filter bar instead of three panels | S | done | 9d81f062 | FilterBar: search (Ctrl+F), This section toggle chip, Kind choice chip (a kind alone lists that kind), Page/Cards switch; Recently viewed = chips on the start page; the Add to this page bar dropped (header Add covers it) |
| CBT-03 | 6 | CBT | Browse as a rail beside the page | M | done | 9d81f062 | Browse rail with content counts, closes to a strip with the two library buttons (kept for the session); current page = the tree selection |
| CBT-04 | 6 | CBT | Search that waits for typing to stop and keeps an index | S | done | 9d81f062 | FilterBarState delay (200 ms, the shared P6 value) + plain-text index built off the UI thread per load/sync; search itself stays in-memory and synchronous (fast with the index), so no Searching… state; no match highlighting |
| CBT-05 | 6 | CBT | Draw pictures and Typst pages when they come into view | M | done | 4f0f3f43 | Pictures and Typst load within one screen of view (skeleton meanwhile), Typst pages cached for the session; virtualising panel not added (blocks have no measured heights yet) |
| CBT-06 | 6 | CBT | Edit in a side sheet that keeps the page in view | M | done | 4f0f3f43 | SideSheet (wide for text, 60 % of the page), edited row selected, Save Ctrl+S, Esc asks if dirty; left: Source/Preview as S6 tabs (the Edit Source toggle stays) and the dashed New text lands here line |
| CBT-07 | 6 | CBT | Row actions on hover, one selection model, keys | S | done | 9d81f062 | Selected in both views; actions (Edit, ⋯ with Add Addendum, Move Up/Down, Delete) on hover or selection; Enter/F2/Delete in the view tunnel handler, Alt+Shift+Up/Down and Ctrl+Shift+A key bindings |
| CBT-08 | 6 | CBT | Kind and availability as pills with words | S | done | 9d81f062 | Neutral kind pill with icon and word (Text · Typst, File · PDF) + Warn Not on this computer yet on Page rows, Cards rows and addenda; durations/page counts not shown (not stored) |
| CBT-09 | 6 | CBT | Done marks and progress for trainees | M | todo | | Left: needs a synced per-account table (SyncSchema 30) and a product call on New and video 90 %; see handoffs.md |
| CBT-10 | 6 | CBT | Exercise items that open Sim Rad and Sim Med | M | todo | | Left: new Exercise kind pairs with SRD-10 and SMD-09 (other pages); see handoffs.md |
| CDB-01 | 7 | Client Dashboard | "My site" page header with one primary action | S | done | d5312f0f | PageHeader: Request a Visit (Ctrl+N), Request a Retest (selected unit), site chip or site name as Scope, UpdatedNote |
| CDB-02 | 7 | Client Dashboard | "Waiting on you" list at the top | M | done | d5312f0f | Follow-ups to answer and sent reports to acknowledge. QC checks due today left to DQC-10 (Daily QC worker) |
| CDB-03 | 7 | Client Dashboard | Tiles become S2 filter chips | S | done | d5312f0f | FilterBar: Overdue, Due in 30 days, Visit booked, Open follow-up chips with counts; search Ctrl+F |
| CDB-04 | 7 | Client Dashboard | One tab set instead of five stacked panels | M | done | d5312f0f | Tabs Units, Visits, Follow-ups, Reports, Requests, At a glance with counts; Open buttons gone (Enter or double-click); Respond, Acknowledge, Withdraw always shown at row end |
| CDB-05 | 7 | Client Dashboard | Virtualise the lists and load charts when shown | M | done | d5312f0f | Virtualising ListBoxes; units flat, site named per row when several sites (no group headers); charts via LazyTab and ClientDashboard.LoadCharts |
| CDB-06 | 7 | Client Dashboard | Change site without reading the database again, with skeletons | S | done | d5312f0f | One read per load, ClientDashboardData.ForSite filters in memory; skeleton on first load only (LoadState), UpdatedNote on reload |
| CDB-07 | 7 | Client Dashboard | Plain-language status pills that say what happens next | S | done | d5312f0f | StatusPill on every row; Visit booked pill; requests Waiting for your physicist (Info), Declined: see note (Warn) |
| CDB-08 | 7 | Client Dashboard | Answer a follow-up in a side sheet | M | done | 22a52682 | SideSheet with the follow-up at the top (no recommendation: not part of the client read) |
| CDB-09 | 7 | Client Dashboard | Undo after Acknowledge and Withdraw | S | done | 7d07ab92 | Zack's choice: hold the write 10 s (PendingDeletes held write, `ClientHeldWrites`), Undo drops it, client write rules unchanged. Client Dashboard Acknowledge/Withdraw, Client Report Viewer summary and Test reports Acknowledge |
| CDB-10 | 7 | Client Dashboard | "Preview as" for staff | M | done | d5312f0f | Preview as drop-down of client accounts; buttons disabled, tooltip Preview only; no access change |
| CRV-01 | 7 | Client Report Viewer | Same "my site" header as the Client Dashboard | S | done | ef655ea5 | PageHeader: site switcher as the scope, Request a visit (Ctrl+N) primary and Request a retest of <unit> secondary for client accounts only; Contacts and All my sites in the overflow |
| CRV-02 | 7 | Client Report Viewer | Open "my site" straight away | S | done | ef655ea5 | The only site, else the last site opened (AppSettings per account), opens at once; the picker stays for several sites with none kept |
| CRV-03 | 7 | Client Report Viewer | Site-level S6 tabs replace the Units / Dose reports drop-down | S | done | ef655ea5 | Tabs Units, Dose reports, Requests (the site's requests with a state pill), Contacts (the old site band's facts + every contact), each with a count |
| CRV-04 | 7 | Client Report Viewer | S2 filter bar and S3 rows for the units list | M | done | ef655ea5 | FilterBar: search (Ctrl+F) and Modality, Overdue, Due soon, Open follow-up, Retired chips; Next due column beside the Status pill |
| CRV-05 | 7 | Client Report Viewer | Debounce the unit filter | S | done | ef655ea5 | The bar's 200 ms pause; NoUnitsMatch worked out once per filter change |
| CRV-06 | 7 | Client Report Viewer | Load each tab when it is opened, with skeletons | M | done | ef655ea5 | Test reports, Trends and Images read when opened; dose reports when their tab opens; skeletons while reading |
| CRV-07 | 7 | Client Report Viewer | Report rows with Acknowledge and View at the row end | S | done | ef655ea5 | Client rows Test, Tested, Result, Received pill; row-end View report (Enter) and Acknowledge, Export PDF in the row menu; banner for the oldest unacknowledged report |
| CRV-08 | 7 | Client Report Viewer | Request a retest in a side sheet that knows the context | M | done | ef655ea5 | SideSheet with the unit's open follow-ups to tick (added to the note: no schema change) and an info banner when the same request is open |
| CRV-09 | 7 | Client Report Viewer | Fewer, plain-language unit tabs | M | done | ef655ea5 | Overview, Test reports, Documents (reports + shielding designs), Images, Trends (Performance / Same model), Protocols. Counts only once known (Test reports after opening; Documents and Images show none): no greyed empty tabs |
| CRV-10 | 7 | Client Report Viewer | Plain-language status summary for the selected unit | S | done | ef655ea5 | What this means on Overview: due line, open follow-ups (action Request a retest; Respond stays on the Client Dashboard), unacknowledged reports (View report, Acknowledge) |
| DQC-01 | 7 | Daily QC | Client header: "Daily QC" with one primary action | S | done | 660e3e8a | Daily QC page (DailyQcView): title Daily QC, lead with site and date, site picker as scope, primary Start today's checks (Ctrl+N), secondary View last 4 weeks (opens the QC page) |
| DQC-02 | 7 | Daily QC | "Today" list: record due checks one after another | M | done | 660e3e8a | Today tab: every check of the site by unit; Enter records and the cursor moves to the next value box |
| DQC-03 | 7 | Daily QC | Record without reloading the whole site | S | done | 660e3e8a | Daily QC updates the row and totals in place from the returned record; the QC page's own Record (lens files) still reloads: handoffs.md |
| DQC-04 | 7 | Daily QC | Lighter first load for technologists | M | done | 660e3e8a | Technologists land on the Today list only (skeleton while it reads); the floor plan, rings and grid are built only when View last 4 weeks opens the QC page. QC grid virtualisation left to the QC page: handoffs.md |
| DQC-05 | 7 | Daily QC | Plain words for non-physicists | S | done | 660e3e8a | Plain words on Daily QC (Allowed range, Outside range, Logged, no range, Waiting for review); QC page texts unchanged (QC lens files): handoffs.md |
| DQC-06 | 7 | Daily QC | Show review state in the list and grid | M | done | 660e3e8a | Review pills on Today rows and My records, rejected banner with Record it again. Grid corner mark on the QC page not done (QC lens files): handoffs.md |
| DQC-07 | 7 | Daily QC | A next step after an out-of-range value | M | done | 660e3e8a | Inline bad banner with the next step; Tell my physicist opens the existing retest request (dialog) with the note naming check, value, date and QC record id. Side sheet comes with CRV-08 |
| DQC-08 | 7 | Daily QC | Missed is a warning, out of range is a problem | S | done | 660e3e8a | Daily QC totals and pills: Due info, Missed warn, Outside range bad, Done ok. QC page totals unchanged (QC lens files): handoffs.md |
| DQC-09 | 7 | Daily QC | No dead ends for technologists | S | done | 660e3e8a | Unit without checks: empty state with Ask my physicist to set up checks (visit request, note prefilled). QC page staff texts unchanged |
| DQC-10 | 7 | Daily QC | QC on the Client Dashboard, one client app | M | done | 660e3e8a | Daily QC has the client header, scope and tabs; QcToday.SummaryText gives "QC today: 5 of 12 done". The Client Dashboard row is left to CDB-02: handoffs.md |
| DSH-01 | 4 | Dashboard | Give the page a real header (S1) with Reload in it | S | done | d6bdddbe |  |
| DSH-02 | 4 | Dashboard | Scope chip: All sites, My units, or one physicist | M | done | d6bdddbe |  |
| DSH-03 | 4 | Dashboard | Lead with one compliance headline | S | done | d6bdddbe |  |
| DSH-04 | 4 | Dashboard | Tiles say their status in words and show a trend | S | done | d6bdddbe |  |
| DSH-05 | 4 | Dashboard | Tiles drill into the cross-site list, not an in-page filter | S | done | d6bdddbe |  |
| DSH-06 | 4 | Dashboard | Replace the Needs attention workbench with "Sites needing attention" | M | done | d6bdddbe |  |
| DSH-07 | 4 | Dashboard | One hand-off verb on every row: Open in Site Workspace | M | done | d6bdddbe |  |
| DSH-08 | 4 | Dashboard | Charts on the page as a grid, not a one-at-a-time flyout | M | done | d6bdddbe |  |
| DSH-09 | 4 | Dashboard | Click a bar, slice or point to drill in | M | done | d6bdddbe |  |
| DSH-10 | 4 | Dashboard | Chart detail with time range and filters | M | doing | 3324872d | VM/model side only, view not wired (see handoffs.md) |
| DSH-11 | 4 | Dashboard | A Table view and text labels for every chart | S | doing | 3324872d | VM/model side only, view not wired (see handoffs.md) |
| DSH-12 | 4 | Dashboard | Units by modality shows due state, not just size | S | done | d6bdddbe |  |
| DSH-13 | 4 | Dashboard | A 12-week due horizon that hands off to Boards | M | done | d6bdddbe |  |
| DSH-14 | 4 | Dashboard | The Schedule becomes a read-only "This week" strip; task editing moves to Boards | M | done | d6bdddbe |  |
| DSH-15 | 4 | Dashboard | Plan Week, Workload and the exports move to their homes | S | todo | | Boards side pending (handoffs.md) |
| DSH-16 | 4 | Dashboard | Physicist workload as a chart on the page | S | done | d6bdddbe |  |
| DSH-17 | 4 | Dashboard | My open drafts as progress bars that open in the hub | S | done | d6bdddbe |  |
| DSH-18 | 4 | Dashboard | Notification centre rows use the same hand-off and pills | S | done | 3324872d |  |
| DSH-19 | 4 | Dashboard | Keyboard parity across tiles and charts | S | todo | |  |
| DSH-20 | 4 | Dashboard | Charts follow the theme without rebuilding | S | done | d6bdddbe |  |
| DSH-21 | 4 | Dashboard | Read sites and units once per refresh | S | done | d6bdddbe |  |
| DSH-22 | 4 | Dashboard | Stage loading: tiles first, then charts, then the rest | M | done | d6bdddbe |  |
| DSH-23 | 4 | Dashboard | Compute only the charts on screen | S | doing | 3324872d | VM/model side only, view not wired (see handoffs.md) |
| DSH-24 | 4 | Dashboard | Let each person choose and order the cards | M | doing | 3324872d | VM/model side only, view not wired (see handoffs.md) |
| DSH-25 | 4 | Dashboard | Rebuild the worklist once, not five times | S | done | d6bdddbe |  |
| DSH-26 | 4 | Dashboard | Virtualise and cap the long lists | S | done | d6bdddbe |  |
| DSH-27 | 4 | Dashboard | Lightweight sparklines; full chart controls only in detail | M | doing | 3324872d | VM/model side only, view not wired (see handoffs.md) |
| DSH-28 | 4 | Dashboard | Open instantly from the last snapshot, refresh in the background | M | doing | 3324872d | VM/model side only, view not wired (see handoffs.md) |
| DSH-29 | 4 | Dashboard | Skeletons, never false zeros, while loading | S | done | d6bdddbe |  |
| DSH-30 | 4 | Dashboard | Per-card errors and honest empty states | S | doing | d6bdddbe | per-card errors partly done |
| DCM-01 | 5 | DICOM Viewer | Give the viewer the S1 page header and move Import into it | M | done | ea7969e5 | Import is the header primary (Ctrl+O); Save series in Secondary; Import folder/Export PNG/Pop out in the menu |
| DCM-02 | 5 | DICOM Viewer | Replace the one-line status text with S7 feedback | S | done | ea7969e5 | Success to toasts, problems to a Banner; the toast's Open in Site Workspace action waits for the SWS hand-off (handoffs.md) |
| DCM-03 | 5 | DICOM Viewer | Save to unit in a side sheet, not an XL modal | M | done | ea7969e5 | SideSheet takes the side panel's place; fields shared with the dialog via SaveSeriesFields |
| DCM-04 | 5 | DICOM Viewer | Hand a saved series off to the Site Workspace | S | blocked | ea7969e5 | Saved-series scope chip shipped; Open in Site Workspace and the hub pre-select wait for SWS (see handoffs.md) |
| DCM-05 | 5 | DICOM Viewer | Draw series thumbnails in parallel, visible rows first, with skeletons | S | done | ea7969e5 | Parallel (2-4 at once) with Skeleton rows; drawn in list order, not visible rows first |
| DCM-06 | 5 | DICOM Viewer | Stop the UI-thread pass over every slice when a series opens | S | done | ea7969e5 | SlicePositionIndex: one pass, warmed off the UI thread after import |
| DCM-07 | 5 | DICOM Viewer | Open saved series without a full rescan, with progress on the pane | M | done | ea7969e5 | SavedScanIndex in-session cache (not on disk); download/read progress and Cancel on the pane |
| DCM-08 | 5 | DICOM Viewer | Make the series list an S3 list with keys and row actions | S | done | ea7969e5 | Row actions, Enter opens, Del removes with undo, EmptyState |
| DCM-09 | 5 | DICOM Viewer | One tab style with counts for the side panel; skipped files as a pill | S | done | ea7969e5 | Tabs.Dense with counts; skipped files as a Pill.Warn toggle |
| DCM-10 | 5 | DICOM Viewer | Shortcuts for the image actions, shown on the buttons | S | done | ea7969e5 | 0 reset, K key image, B baseline, Ctrl+E/S/O; shown in tooltips and the context menu |
| DOS-01 | 3 | Dosimetry | All-sites lens with a scope chip | M | done | e05337a0 | |
| DOS-02 | 3 | Dosimetry | S1 page header | S | done | e05337a0 | |
| DOS-03 | 3 | Dosimetry | Edit the report in a wide side sheet | M | skipped | | Conflicts with S11/FND-08: the dose report editor is the EditorFrame worked example, sized to the page in three columns; a 640 px sheet would stack the worksheet and hide the Result. Needs a decision (handoffs.md) |
| DOS-04 | 3 | Dosimetry | Debounce filtering and stop rebuilding the chart per key | S | done | e05337a0 | |
| DOS-05 | 3 | Dosimetry | One action bar with a state-driven primary | S | done | 9d8c1d7b | Follow-up plan is its own field (DoseReports.FollowUpPlan, local only, SyncSchema 30) |
| DOS-06 | 3 | Dosimetry | Dose reports worked on in the Site Workspace | M | blocked | | Needs the hub side sheet (SWS-01, not started); see handoffs.md |
| DOS-07 | 3 | Dosimetry | View switch on the filter bar; chart only when shown | S | done | e05337a0 | |
| DOS-08 | 3 | Dosimetry | Tiles become filter chips | S | done | e05337a0 | |
| DOS-09 | 3 | Dosimetry | Level as a pill and patient details masked in lists | S | done | e05337a0 | |
| DOS-10 | 3 | Dosimetry | CT worksheet uses the unit's protocol | M | done | 9d8c1d7b | Protocol box (ComboBox, no search) on the CT and fetal CT worksheets; the protocol is not stored |
| EQM-01 | 2 | Equipment Manager | One register of all units | L | done | 2092749a | Unit register replaces the site picker on the Equipment Manager (Client Report Viewer keeps it); Show Unit Tabs keeps the older site view reachable |
| EQM-02 | 2 | Equipment Manager | The standard filter bar | M | done | 2092749a | FilterBar: search + chips Overdue, Open follow-ups, Site, Modality, Status, Service status, Primary physicist; List / By site; sort Site, Next due, Unit; saved views use the bar |
| EQM-03 | 2 | Equipment Manager | Rows open in the hub | S | done | 2092749a | Enter/double-click = SiteWorkspaceNavigator.Open(site, unit); Open Site in Site Workspace in the row menu. F2 still opens the unit editor dialog (the hub's unit side sheet is SWS work). Ctrl+Enter not bound (OpenInHubOrConfirm still reserved in KeyMap) |
| EQM-04 | 2 | Equipment Manager | Remove the duplicate site and unit actions | M | blocked | | Register has only cross-unit actions; the older site view (band, Plan Visit, unit tabs, testing dialog) stays until the hub has SWS-02..04, then delete it and the site-view guide sections |
| EQM-05 | 2 | Equipment Manager | Bulk changes to many units | M | done | 2092749a | Set Primary Physicist / Test Interval / Service Status (not Retired) / Export Selected; one transaction, audit row per changed unit, toast with count. Add to a visit waits for the hub's visits |
| EQM-06 | 2 | Equipment Manager | Fast first paint for the register | M | done | 2092749a | Virtualised TreeDataGrid, filter off the UI thread with 200 ms debounce, skeleton rows, no site photos in the register. Not one SQL query: rows built from the page's sites/units + TestIssues counts |
| EQM-07 | 2 | Equipment Manager | Faster testing screen | M | done | 77dfde31 | Walkthrough and Summary lists are VirtualItemsControls (scroll-to-step brings an unbuilt step into view first). Tests tab already builds one section; its list stays plain (Enter-to-next-reading and shared column widths need every card of the section built). Data Entry pages were already deferred; other tabs' lists build on first open. Time to first input not measured (no app runs this round) |
| EQM-08 | 2 | Equipment Manager | One footer order for the testing screen | S | done | 2092749a | Footer: status, keys, message + Close, Export PDF, Save Draft, Complete (Export PDF not moved to a header overflow) |
| EQM-09 | 2 | Equipment Manager | Status as one pill with a word | S | done | 2092749a | UnitStatusWord: one pill word + tone in the register's Status column; the older unit header shows one StatusPill instead of four badges |
| EQM-10 | 2 | Equipment Manager | Ctrl+N means one thing per page | S | done | 2092749a | Ctrl+N only Add Unit; Reports/Service Log/Components tabs lost Ctrl+N; KnownPageClashes line removed |
| FUP-01 | 3 | Follow-ups | Page header with scope chip and one primary | S | done | 1a9b7bde |  |
| FUP-02 | 3 | Follow-ups | One filter bar instead of three filter systems | M | done | 1a9b7bde | Group by site and Export list not carried over to the filter bar yet, see handoffs.md |
| FUP-03 | 3 | Follow-ups | A sortable table in the shared list style | M | done | 1a9b7bde |  |
| FUP-04 | 3 | Follow-ups | Rows open in the Site Workspace, with the same sheet | M | done | 1a9b7bde |  |
| FUP-05 | 3 | Follow-ups | One side sheet with one Save | M | done | 1a9b7bde |  |
| FUP-06 | 3 | Follow-ups | Select several and act once | M | done | 1a9b7bde |  |
| FUP-07 | 3 | Follow-ups | Start the retest from the follow-up | S | done | 1a9b7bde | Open Failed Test hands off to the hub Tests tab (Retest Failed there); retest from the row and Boards plan left, see handoffs.md |
| FUP-08 | 3 | Follow-ups | Patch the row instead of reloading everything | M | done | 1a9b7bde | Rows patched in place after edits; the writes still run on the UI thread, see handoffs.md |
| FUP-09 | 3 | Follow-ups | Debounced search and virtualised timeline | S | done | 1a9b7bde |  |
| FUP-10 | 3 | Follow-ups | Insights as a one-line strip, charts left to the Dashboard | S | done | 1a9b7bde |  |
| QC-01 | 3 | QC | A cross-site QC list as the page | L | done | 6bfdb987 | Lens replaces the site cards (QcLensView); Enter/double-click hands off to the hub QC tab, row menu Show Floor Plan Here; without the hub (technologist, tests) a row opens the site here; page is IKeptPage |
| QC-02 | 3 | QC | A QC tab in the Site Workspace | L | done | 6bfdb987 | Hub QC tab (site and unit) hosts QualityControlViewModel.ForSite: band, overview, floor plan, details bar, Record and checklist set-up; hub edits: enum value, two tab entries, ShowTab case, a ContentControl (SiteWorkspaceViewModel.Qc.cs); no count on the tab yet |
| QC-03 | 3 | QC | An Awaiting review queue across sites | M | done | 6bfdb987 | Awaiting review tab with tab count, tick + Mark Reviewed / Reject… (one note) via QualityControl.ReviewAll; no undo (needs an inverse review op); sidebar badge not added |
| QC-04 | 3 | QC | Record a unit's due checks in one pass | M | todo |  | See handoffs.md |
| QC-05 | 3 | QC | Out of limit can open a follow-up | M | todo |  | See handoffs.md |
| QC-06 | 3 | QC | Checks are added and edited in a side sheet | S | todo |  | See handoffs.md |
| QC-07 | 3 | QC | One tab style and one view switch | S | todo |  | See handoffs.md |
| QC-08 | 3 | QC | Record without re-reading the site | M | todo |  | See handoffs.md |
| QC-09 | 3 | QC | Query by site and virtualise | M | doing | 6bfdb987 | Done: one standing read for list + cards, site read asks for its units only (EquipmentManager.GetUnitsOfSite), list virtualised (ListBox). Left: virtualise the floor plan/day grid, lazy Week/Month, skeleton rows on the site view |
| QC-10 | 3 | QC | Status totals become filter chips | S | done | 6bfdb987 | Chips with counts on the lens (Due today, Missed, Out of limit, Awaiting review, No checklist; Site, Modality; any-of for state chips). Left: the same chips on the hub floor plan |
| RPT-01 | 5 | Report Templates | Use the shared designer frame | M | done | 93c5e2ab | Designer in EditorFrame; Ctrl+P stays bound by the page (KeyMap.Publish still reserved, shared with Test Suites) |
| RPT-02 | 5 | Report Templates | Templates and versions as one grouped S3 list | M | done | 93c5e2ab | Grouped list; no search box yet |
| RPT-03 | 5 | Report Templates | Messages as toasts and banners, not text lines over the canvas | S | done | 93c5e2ab | Toasts and read-only banner; no Undo on draft delete (not reversible) |
| RPT-04 | 5 | Report Templates | Load the preview's test sessions off the UI thread, and make them searchable | S | todo | |  |
| RPT-05 | 5 | Report Templates | Build the preview off the UI thread and show when it is stale | S | todo | |  |
| RPT-06 | 5 | Report Templates | One viewer toolbar for previews | S | doing | 93c5e2ab | Canvas zoom moved to the bar end in - % + order; page n of N, Fit width and the preview toolbar left |
| RPT-07 | 5 | Report Templates | Separate sample data from view mode on the canvas bar | S | done | 93c5e2ab | One Sample select |
| RPT-08 | 5 | Report Templates | Group block properties and put errors at the field | M | todo | |  |
| RPT-09 | 5 | Report Templates | Hand the previewed test off to the hub, and show where a version is used | S | doing | 93c5e2ab | Used by release names on version rows done; publish sheet where-used and Open in Site Workspace left |
| RPT-10 | 5 | Report Templates | One New template flow, shared with New suite | M | done | 93c5e2ab | New template side sheet; Test Suites adopting the same sheet shape is TST work |
| RES-01 | 5 | Resources | An S1 header with one Add action in both views | S | done | f27a598d | Add follows the tab's category; the other categories in a chevron menu beside it (PageHeader has no split button). No Import: Resources has no import today |
| RES-02 | 5 | Resources | One S2 filter bar shared by both views | M | todo | | Left for the next worker: see handoffs.md (uix-resources) |
| RES-03 | 5 | Resources | Edit records in a side sheet, keep the list and article visible | M | todo | | Left for the next worker: see handoffs.md (uix-resources) |
| RES-04 | 5 | Resources | Debounce search and filtering | S | done | f6940feb | Library search and Simple filter debounced; Library matched off the UI thread over a lower-case index |
| RES-05 | 5 | Resources | Virtualise the Library tree and search results | M | done | 80472056 | Tree is one flat VirtualItemsControl (TreeRows); results virtualised; Skeleton rows on first load |
| RES-06 | 5 | Resources | Show model completeness as status pills and a "Needs specs" filter | S | done | 477510fd | Specifications pill column, pills in overview and reading view, Needs specs chip with count (rail and Simple row until RES-02) |
| RES-07 | 5 | Resources | One document viewer toolbar, with page prefetch and a page strip | M | done | aaf74526 | Top toolbar (page box, zoom, Fit Width, Open in Default App), neighbours rendered ahead. Left: the lazy page strip and sharing the toolbar with the Report Templates preview |
| RES-08 | 5 | Resources | Clear, consistent names for reading a document | S | done | f27a598d | Read, Open in Default App, Show in Folder, Open Web Page in the footer, row menu and viewer |
| RES-09 | 5 | Resources | Site scope chip and linked units grouped by site | S | done | 05dd1b7f | Site filter is the header scope picker; linked units grouped by site with Open in Site Workspace per site and unit (SiteWorkspaceNavigator). Due-status pill per unit left for the hub's shared sites/units (P4); only Retired shows |
| RES-10 | 5 | Resources | Same detail sections in both views, as S6 tabs | S | done | 05dd1b7f | Views/ResourceModelTabs.axaml shared by both views; modality tabs show entry counts. Averages tab has no count (never 0 before known) |
| SET-01 | 8 | Settings | Section list on the left and a settings filter | M | done | 72b62952 |  |
| SET-02 | 8 | Settings | Say who each setting belongs to | S | done | 72b62952 |  |
| SET-03 | 8 | Settings | One way to save | M | done | 72b62952 |  |
| SET-04 | 8 | Settings | A live preview of the look | M | done | 72b62952 |  |
| SET-05 | 8 | Settings | Show the contrast of each look | S | done | 72b62952 |  |
| SET-06 | 8 | Settings | Load each section only when it is shown | S | done | 72b62952 |  |
| SET-07 | 8 | Settings | Password checks while you type | S | done | 72b62952 |  |
| SET-08 | 8 | Settings | Choose where Olympus starts | S | done | 72b62952 | pins list left to SHL-01 (handoffs) |
| SET-09 | 8 | Settings | Choose what the bell tells you | M | done | 72b62952 |  |
| SET-10 | 8 | Settings | Name sections by what they hold, and give Settings a key | S | done | 72b62952 |  |
| SHD-01 | 3 | Shielding | Cross-site lens of designs | M | done | 9706ec2b | Lens: all designs at all sites grouped by site, standard filter bar; site view kept behind Show Units and Designs |
| SHD-02 | 3 | Shielding | One Ctrl+N, one primary | S | done | 9706ec2b | Ctrl+N New Design everywhere, Start Verification Ctrl+Shift+N |
| SHD-03 | 3 | Shielding | One editor frame for design and verification | M | done | 4b4a3b5a | Both editors in Controls/EditorFrame (path back, pill, save-state line); editors keep their own Save/Discard question |
| SHD-04 | 3 | Shielding | Status pills for design and verification | S | done | 9706ec2b | ShieldingPills (design status, verification result, room state) |
| SHD-05 | 3 | Shielding | Thumbnail floorplan and compact barrier table | S | done | 9706ec2b | Services/FloorplanThumbnails + compact barrier table in the summary |
| SHD-06 | 3 | Shielding | Virtualise the barriers grid in the design editor | M | done | 4b4a3b5a | VirtualItemsControl in a fixed-height box under sticky headings; only the chosen method section is built |
| SHD-07 | 3 | Shielding | Room coverage view for a site | M | done | 9706ec2b | Rooms view: tile per shielded room for the Site chip |
| SHD-08 | 3 | Shielding | Verifications list and start sheet with instrument check | S | done | 9706ec2b, f33d4098 | Verifications list; Start Verification is a side sheet in place of the summary with method, check source and meter, each with its calibration pill on the survey date; a meter lapsed by then stops Start. The choices go into the editor |
| SHD-09 | 3 | Shielding | One banner and a chip for page-level notices | S | done | 9706ec2b | One banner with action + chip |
| SHD-10 | 3 | Shielding | Shielding work in the Site Workspace | M | done | 9706ec2b | Open in Site Workspace from lens rows (lens side only) |
| SMD-01 | 6 | Sim Med | One Primary in the console header that follows the run | S | done | 68010dd2 | PageHeader; Primary Start Scenario / End and Save Run / Debrief by `RunStage` (Ctrl+Shift+Enter); Debrief returns the Primary to Start Scenario. Ending a run saves it and frees the idle lock; the patient keeps running |
| SMD-02 | 6 | Sim Med | Keys for the workspaces and the order bar | S | done | 68010dd2 | Ctrl+1..6, Ctrl+B, Esc (only while the bay is open), Ctrl+L; tooltips name them. "/" not bound (it would eat typing). No key caps drawn |
| SMD-03 | 6 | Sim Med | One control per action, one verb per action | M | done | 68010dd2 | Verbs only: Send to Patient (vitals, rhythm, dose, patient), Log Decision, Open Images; FND-02 class names on every Sim Med view. Not done: one shared decision / imaging-order / pump component (see handoffs) |
| SMD-04 | 6 | Sim Med | Refresh only what is on screen | M | done | b832090c | Partial: Plan's live review rebuilds only while Plan is on screen or out. Not done: building each workspace on first open, gating Treat/Assess refresh (see handoffs) |
| SMD-05 | 6 | Sim Med | An event log that appends instead of rebuilding | S | done | 68010dd2 | Appends newest first, whole run, VirtualItemsControl, lane pill. No "N new events" pill |
| SMD-06 | 6 | Sim Med | Dark console surface while a run is live | S | done | 68010dd2 | ThemeVariantScope Dark on the page while Running; display setting SimMedDarkWhileLive (on), toggled in the header menu |
| SMD-07 | 6 | Sim Med | Scenarios as a standard list, edited in a side sheet | M | done | 7caffd5f | Partial: full-height list, New Scenario / Edit / Edit a Copy / Delete, Import/Export/libraries in the header menu, editor in a SideSheet (IsDirty asks on Esc). Not done: FilterBar with Built-in/Mine/system chips, row-end actions (see handoffs) |
| SMD-08 | 6 | Sim Med | Staged vitals that show what will change | S | done | 68010dd2 | "now N" warn pill per changed field, "N changes not on the monitor", Send to Patient (Ctrl+Enter) with the transition beside it |
| SMD-09 | 6 | Sim Med | End-of-run summary with CBT follow-up | M | todo | |  |
| SMD-10 | 6 | Sim Med | Live view of the Patient Monitor on the console | M | done | b832090c | Six traces at 5 Hz at the top of Run and a state pill in the header and Run. Not in the bay's Monitor item |
| SRD-01 | 6 | Sim Rad | One page header with one Primary per tab | S | done | 56f251e5 | PageHeader; Primary follows the tab (New Study, New Phantom from Selected, New Simulated Unit; none on Scanner, its console has Start Exam); ⋯ Open Cache Folder (no Settings link: the header has no route to a Settings section). Preview buttons are Secondary |
| SRD-02 | 6 | Sim Rad | One row-action model on all four tabs | S | done | 56f251e5 | Toolbar Deletes gone; Open/Edit and ⋯ at the end of the selected row (selection only, not hover); Built-in neutral pill; F2 Edit, Ctrl+D Duplicate / New from Selected on every tab |
| SRD-03 | 6 | Sim Rad | Filter bar with state chips and tab counts | S | done | 56f251e5 | FilterBar on Studies (state chips + Raw data not here), Phantoms and Units (Built-in, Mine; Units Modality) with counts; tabs show counts and a Running pill. No sort or List/Grid switch (lists are short) |
| SRD-04 | 6 | Sim Rad | Thumbnails decoded small, visible rows first, with skeletons | S | done | 56f251e5 | Bitmap.DecodeToWidth(96) on the thread pool, newest (top) rows first, skeleton tile while pending |
| SRD-05 | 6 | Sim Rad | Edit simulated units and phantoms in a side sheet | M | done | 1bc68771 | SideSheetState in place of the preview pane on Phantoms and Units; the dialogs host the same *Fields controls. Not done: "Used by n studies" (no unit/phantom key on studies to count by) and a read-only sheet for built-ins (Edit a Copy opens the copy form, as before) |
| SRD-06 | 6 | Sim Rad | Study header in the shared order, with the shortcut on the Primary | S | done | 73ca11ac | Order ⋯ · Workspace · Focus Image · Primary; Primary shows its KeyChip (Ctrl+Enter Acquire, Ctrl+R Reconstruct…; Export DICOM has no key); crumbs Sim Rad / Studies / name replace Back to Studies. Workspace stays a menu (not a segmented switch): it carries a description per workspace |
| SRD-07 | 6 | Sim Rad | One tab style inside the console | S | done | 73ca11ac | Side panel (Ribbon) and drawer (Pipeline) use Tabs.Dense with counts; Ground truth shows a Bad "n failed" pill; verdicts use Pill Ok/Bad/Neutral. Ribbon keeps its Strip tabs as the toolbar |
| SRD-08 | 6 | Sim Rad | GPU-aware estimate and a visible job queue | M | todo |  | Left: see handoffs.md (uix-sim-rad) |
| SRD-09 | 6 | Sim Rad | Acquire a series: one parameter swept over several studies | L | todo |  | Left: see handoffs.md (uix-sim-rad) |
| SRD-10 | 6 | Sim Rad | Add to CBT from a study | M | blocked |  | Needs CBT-10 (Exercise items that open Sim Rad) and CBT side sheets; see handoffs.md (uix-sim-rad) |
| SWS-01 | 2 | Site Workspace | Edit in place with side sheets | L | todo |  | Not started: needs SideSheet editors for site, unit, contact, document, follow-up, service call (see handoffs.md) |
| SWS-02 | 2 | Site Workspace | A complete unit page | L | todo |  | Not started: host the EQM unit tabs by reference (see handoffs.md) |
| SWS-03 | 2 | Site Workspace | Tests run inside the hub | M | doing | 809173da | Part: Start Test on Ctrl+T in the hub header; the testing dialog still opens over EQM (in-hub host and draft strip left) |
| SWS-04 | 2 | Site Workspace | One visit flow on the site | M | doing | 809173da | Part: Start Visit (Ctrl+Shift+V) is the site primary and opens the survey (still over EQM); Visits tab = completed tests by day. Left: in-hub survey, Choose units step, skipped units |
| SWS-05 | 2 | Site Workspace | Hand-off from every other page | M | done | 809173da | SiteWorkspaceRequest + SiteWorkspaceNavigator.Open(request), return chip; foundation-usage.md Hub hand-off. The hub details panes keep Open in Follow-ups/Dosimetry/Shielding until SWS-01 sheets replace them |
| SWS-06 | 2 | Site Workspace | One row of tabs with QC and Visits | M | done | 809173da | One row, fixed order, scrolls sideways instead of a More tab; Attached Reports in Documents with a Unit column (no Site/Unit chip yet); Dose Reports tab named Dosimetry; QC tab left for the QC wave (no site-scoped QC view to host) |
| SWS-07 | 2 | Site Workspace | Read only the tab on screen | M | doing | 809173da | Part: 150 ms selection pause, newest read wins, P4 sites/units read once and reused during tree moves. Left: per-tab lazy reads (LazyTab) and one query per kind for the whole site |
| SWS-08 | 2 | Site Workspace | Virtualise the long lists | S | doing | 809173da | Part: 200 ms tree filter pause (tree and row lists are ListBoxes, already virtualising). Left: drop Grid.IsSharedSizeScope for a fixed row-action column; floor plan ItemsRepeater |
| SWS-09 | 2 | Site Workspace | Keep your place while editing | S | done | 809173da | Tree never hides; Ctrl+B folds it to a rail of site initials with state dots, kept per account. Side sheet floating over the list comes with SWS-01 |
| SWS-10 | 2 | Site Workspace | A new site sets itself up | S | done | f8e1742b | Setup card on a site with no units; skeleton while the first record loads. Empty tabs keep their one-line hint (no action buttons yet) |
| TEQ-01 | 3 | Test Equipment | S1 page header with one primary | S | done | 258cd384 |  |
| TEQ-02 | 3 | Test Equipment | Calibration status chips replace the summary line and the Show retired box | S | done | 258cd384 |  |
| TEQ-03 | 3 | Test Equipment | Enter opens, F2 edits | S | done | 258cd384 |  |
| TEQ-04 | 3 | Test Equipment | Edit and record calibration in a side sheet | M | done | 258cd384 | Record Calibration side sheet; instrument and kit editors in the side sheet too |
| TEQ-05 | 3 | Test Equipment | Load the detail pane off the UI thread, by tab | M | done | 258cd384 | LazyTab per detail tab (Calibration, Constancy, Used in) with a skeleton |
| TEQ-06 | 3 | Test Equipment | Debounce the filter and keep retired in memory | S | done | 258cd384 | 200 ms debounce; retired read once and filtered in memory; progress line while loading |
| TEQ-07 | 3 | Test Equipment | One action bar on the detail pane | S | done | 258cd384 |  |
| TEQ-08 | 3 | Test Equipment | "Used in" list for a calibration recall | M | done | 258cd384 | Used in tab with Since last good calibration chip, CSV export, rows open in Site Workspace |
| TEQ-09 | 3 | Test Equipment | Calibration certificate file and history | M | done | 258cd384 | New synced table InstrumentCalibrations (SyncSchema 30), certificates in Assets/Instruments/Certificates/<id> |
| TEQ-10 | 3 | Test Equipment | Kits and bookings as views of the page | M | done | 258cd384 | Instruments / Kits / Bookings view switch; Kits dialog removed (kit editor in the side sheet) |
| TST-01 | 5 | Test Suites | One designer frame shared with Report Templates | M | done | d445ba7e | The draft screens sit in the shared EditorFrame (Back, name, Draft pill, save state; Undo/Redo, Save draft, problems pill, Preview F5, View switch, ⋯, Publish… Ctrl P as the one primary); Add test moved to the outline panel head. The Report Templates side is RPT's. |
| TST-02 | 5 | Test Suites | Fix the Ctrl+P clash and use one key map in both designers | S | done | d445ba7e | Ctrl+P Publish was already fixed by FND-07; added F5 Preview and Ctrl+S to the key map list and the keys on the buttons. Report Templates keys are RPT's. |
| TST-03 | 5 | Test Suites | Build only the screen on view | M | done | d445ba7e | One ContentControl + SuiteScreenTemplate builds only the screen on view (also a library test's Edit Test); views unhook from their view models when detached. No skeleton: each screen builds within one frame. |
| TST-04 | 5 | Test Suites | Virtualise the outline and the Problems list | S | done | a6977413 | Outline ListBox uses a VirtualizingStackPanel; Problems is one virtualised list (Errors, then Warnings, as headings with their pills; ProblemList). Go To Fix is a secondary button; Continue To Publish is secondary (Publish… is the frame's primary). |
| TST-05 | 5 | Test Suites | Re-work only what an edit touches | M | done | e63ab6cd | A test form edit works out only that test's sample and its readers' (SuiteFormulaGraph; the trial dialog holds just them and what they read); their chips say Checking… during the pause. Not done: per-test validation (SuiteValidator checks the resolved suite as a whole, cross-test codes); validation stays whole-suite after the 300 ms pause and in EnsureValidated |
| TST-06 | 5 | Test Suites | Status as S5 pills with words, the same in both designers | S | done | d445ba7e | State pill Draft vN (info), save state as text, problems pill bad/warn/ok with words. Suite list rows: see TST-07. |
| TST-07 | 5 | Test Suites | Suite list as the standard S2 filter bar and S3 list | S | done | 4b53863f | PageHeader over the tabs (New suite Ctrl N primary, Import and Reload F5 in ⋯), tab counts, FilterBar (search Ctrl F, Has a draft and Modality chips, Clear all), New suite form above the list, State pill per row, row-end Open and ⋯ › Versions. Not done: a problems pill per row (it would validate every suite on load) and Export / Try on unit in the row menu (they need a chosen version or an open draft). |
| TST-08 | 5 | Test Suites | Publish in a side sheet, the same flow as Report Templates | M | done | 19d138c5 | Publish… (Ctrl+P) saves the draft and opens a SideSheet in the designer frame beside the draft (title Publish {suite} as vN, one primary Publish vN, Cancel; after publishing Add To Release and Close, plus a Published toast). Leaving the screen closes an unpublished sheet. Ctrl+S / Ctrl+Enter inside the sheet press Publish vN (the SideSheet standard). |
| TST-09 | 5 | Test Suites | Try draft on unit with a scope chip and a hub link | S | done | df5fd924 | Try draft on unit opens a SideSheet beside the draft (TrySheet in the designer frame): units of the suite's modality only, recently tested first with Last tested in each row, FilterBar search plus a Site scope chip and a 'Showing units at' line, Start trial run as the sheet primary. Left: Open in Site Workspace after the run waits for the SWS hand-off (handoffs.md). |
| TST-10 | 5 | Test Suites | Drop the Save / Discard / Stay dialog when leaving Edit Test | S | done | ff37ea1d | Leaving any editing screen with edits saves them and shows 'Saved <test>' with Undo (reverts to the screen's baseline through the undo stack; refused once the draft changed again). A library test saves with a plain toast. The Save/Discard/Stay dialog shows only after a failed save. |
