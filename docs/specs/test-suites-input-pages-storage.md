# Test suites — Input pages, part S: storage, import/export, diff and sync

Date: 2026-11-10 · Status: **Draft 2, board answers incorporated** · Follows Stages B, C and D (`docs/specs/test-suites-stage-b.md`, `-stage-c.md`, `-stage-d.md`) · Part of the input pages spec (index: `docs/specs/test-suites-input-pages.md`)

> **Links.** This spec has four files: the index (`test-suites-input-pages.md`, "Index §n") and three parts that each own their rules: **definition** (`test-suites-input-pages-definition.md`, "D§n"), **entry** (`test-suites-input-pages-entry.md`, "E§n") and **storage** (`test-suites-input-pages-storage.md`, "S§n"). A bare "§n" in a part is in that same part. Every rule lives in exactly one part; the others link to it. "§9" is the tests table at the end of each part, which holds only the rows for that part's rules. Wording follows the note headed "Wording follows `glossary.md`" in the index.

This part owns how readings are stored (`TestResults.InputData` keys, `#n` and `#rev`), what an old session shows, how test kinds and Not performed affect stored pages, copies across sessions, import and export, library rows, the diff, the schema and the sync contract.

## 6. Storage

### 6.0 Where it changes in the code

| Concern | Today | Change |
|---|---|---|
| Keys | `ReadingKeys.cs:11-73` (`<id>#n`, `<id>:target`) | New static class `PageKeys` next to it (§6.1). `ReadingKeys.TryParse` (`:29-46`) today rejects keys that contain `:`, empty keys and a `#` followed by a non-numeric or zero index (so `@<page>#rev` and `@p.t.c#0` are already rejected), but accepts `@p.cell` (index 1) and `@p.t.c#3` as inputs. **P1** adds a rule that `TryParse` rejects any key starting with `@`, with a test; the same rule also keeps page keys out of the other reader of that form, `Services/Reporting/Blocks/TableBlocks.cs:53` (`Contains('#')` plus `TryParse`). `CopyReadings` (`Models/Testing/TestSessionFactory.cs:304-319`) copies, per input, the keys whose `TryParse` input id equals the input id (case-insensitive) with index at most the limit (1 for a single input, else `FixedReadingCount` or 50), plus the `id:target` key; everything else is dropped, so page `@` keys are dropped today and stay dropped after P1. Its callers are `:119` (Start from last) and `:176` (`CreateRetest`, for retested tests that did not fail). **Fill From Previous** is a separate path: `TestSessionEditorViewModel.FillFromPrevious()` (`ViewModels/TestSessionEditorViewModel.cs:447`) calls `FillFrom(TestResult)` (`:1106`), which matches by input id and reading index through the input view models and never calls `CopyReadings`. **P3** adds the page-key copy (E§5.5: the label rule, no `#rev`) next to each of the three paths, outside `TryParse`, with a §9 test (page keys are not copied before P3, and pages cannot be published before P5). `TestResult.InputsFromJson` (`TestSession.cs:146`) keeps every key unchanged, so page keys round-trip. |

### 6.1 `TestResults.InputData`

`TestResult.Inputs` stays `Dictionary<string, string?>` (`TestSession.cs:128`, `TestManager.cs:54`
`InputData TEXT`, `:140`, `:314`). Page values are further flat keys, in the style of Stage B §3:

| Key | Holds |
|---|---|
| `@<page>.<cell>` | a page cell's reading |
| `@<page>#rev` | the revision of this copy of a page, owned or shared (below) |
| `@<page>.<table>.<column>#<n>` | one entry cell of a table (reading, choice or text); `n` = 1-based row position |

* `@` and `.` can't occur in an id, so no key collides with `<id>`, `<id>#n` or `<id>:target`. The separators of a page key are `.` and `#` only; page ids follow `^[A-Za-z][A-Za-z0-9_]*$` (D§1, P-Q24), so an underscore and a capital first letter are ordinary id characters (`@Kvp_Run.Exposures.kv1#2` is a valid key) and `_` has no role as a separator.
  After the P1 change to `ReadingKeys.TryParse` (§6.0) the readers that enumerate keys through it (`TableBlocks.cs:53`, `CopyReadings`) skip page keys, while `InputsFromJson` keeps them. The results CSV export (`CsvWriter.Results`) does not read page keys at all; page values are exported through E§5.7. Tests: each of those readers is run on a session that holds page keys.
* A number is written with a point decimal as parsed (`12.5`), like readings. A **choice value is
  stored as the item's text**, not its position, so reordering the list never changes data. A text
  value is stored trimmed, otherwise as entered (up to 1,000 characters; a table's text cells up to 100,000 characters in all).
* **Size.** The text limits bound `InputData`: at most 100,000 characters of text per table, so a page of 10 tables is at most about 1 million characters, and a shared page is copied into each reading test's result (P-Q1), so multiply by its readers. That is far above real use (a comment per row is about 100 characters, so a few KB). `TestResults.InputData` and the sync payload are TEXT as before: no column or table change; the sync row simply grows with the text.
* A cleared cell has no key; an empty string is never stored. Fixed rows are stored by position (`#n`); copies across versions follow the label rule of E§4.3. A save keeps stray `@` keys that the resolved page lacks unchanged (they stay shown read-only, §6.2); `@<page>#rev` included.
* **Calculated columns and cells are not stored.** They are recomputed from the readings and the
  definition stamped on the session, so they cannot drift. Row statistics likewise.
* **Where**: an owned page is stored in its owning test's `TestResult`. A **shared page is stored in
  every test result that reads it** (one copy per reader result, P-Q1; the write, revision and conflict rule follows).
  **Copies and revisions (one rule).** A page's data is the session's, not any one test's. Every save of a page, **owned or shared**, except while a conflict is unresolved (below), writes the page as the dialog holds it to the copy in the result of every **reader**, creating the keys where a result has none (a retest result, an imported session), whatever the reader's own state (marked Not performed, E307, E311, E320); a page hidden with a marked test is still loaded and written unchanged, including its revision (no bump). An owned page has its owning test as its one reader. A **reader** is a test in the resolved suite for that unit; a left-out test normally has no result, because the unit attributes are snapshotted at session creation (Stage B §5) and the layers come from the stamped version (Stage A §6 step 4); one exists only by import or hand-edit, the rules about left-out results are for that case, and such a result is never written (§6.2a). A retest is a new session: its results hold their own copies from revision 0 (E§5.5), and the original session's copies are never written. Copies are therefore identical after every save that writes them, and marking a reader can lose nothing, including marking the last unmarked one. Every written copy also carries the revision key `@<page>#rev` (an integer, no dot, so it can't collide with a cell key), set on every save to **one more than the highest revision the dialog has loaded or written for that page across all copies in the session** (the dialog tracks it), so repeated saves in one dialog give n+1, n+2, n+3…; a copy with no `#rev` counts as revision 0. **`#rev` is never dropped or reset:** Make Shared, Make Owned By, re-sharing and a reader becoming left out change nothing about keys or revisions; the former readers' copies stay as keys with their old revisions and take part in the load rule below like any other copy, losing by their lower revisions. The revision is only a **conflict detector** for sync, not a merge. **On load**, over **all** copies of the page in the session's results (left-out and former-reader copies included), the page is the copy with the highest revision. If **two or more copies share the highest revision and their content differs**, copies differ within this database (a sync brought in two versions of a copy): that is a **conflict**, and nothing is guessed. The dialog opens the page read-only with a side-by-side view of the versions with one **Keep** button per distinct version (copies with identical content are grouped; labelled by the time and computer when known; with two versions the buttons read Keep This / Keep Other); no save writes the page's keys while a conflict is unresolved (the rest of the session saves normally); the tests that read the conflicted page show Incomplete with the notice "Resolve the page conflict" (no result is computed from either version), the report shows no result for them, and Complete is blocked until it is resolved. The choice writes the chosen content at one more than the highest revision to every copy of the written readers; left-out copies keep their old, now lower revisions. **Stated limitation:** this detects only equal-revision differences within one database and does not merge cell by cell. Two computers that each save the page once from the same start normally overwrite the same result rows (last-writer-wins row sync, §8.3), leave every copy equal and raise no conflict. If one computer saved twice and the other once from the same start, the longer chain has the higher revision and wins without notice, and the other computer's single edit is lost; this is the same row-level behaviour `TestResults` sync has today (§8.3), and a per-cell merge is not attempted (board decision P-Q21).
* The value of `rows` for an open table = the highest `n` of a used row (D§1), as `"n"` readings count the highest filled index. It is not the number of displayed rows: the display rule is E§5.4 only.

### 6.2 What an old session shows

* A session made under a schema 1–3 version has no `@` keys and its definition has no pages: it
  renders and amends exactly as before (a test re-saves the seeded sessions byte-identically in
  `InputData`).
* A session made under a schema-4 version keeps resolving through its stamped version and layer keys
  (Stage A §6 step 4; Stage B §5 for unit attributes; Stage D §5.2 for the template version), so its
  pages are always as designed then, whatever later versions do to the page. A retest or a
  Fill From Previous that moves values onto a newer version copies by key with the label rule (E§5.5, E§4.3), never copying `@<page>#rev` (E§5.5).
* `@` keys whose page, table or column the resolved test doesn't have (an imported or hand-edited
  file, or a retest resolved on a newer version): shown read-only under the test as "Recorded data not in this version's pages", with the raw
  key and value; never dropped, never an error.
* **A choice change after publish.** Items may be added, reordered or removed in a later version
  (removal or an item edited in place is W512). A stored choice value is text, so a value that is no
  longer an item still shows, marked "not in list", counts as entered, prints in the report as stored,
  and can only be changed by picking an item. Old sessions are untouched because they resolve
  through their stamped version.
* An older **app build** receiving a schema-4 version over sync can't read it (§8.3).

### 6.2a Test kinds, Not performed and `when`

* An informational test (Stage B §4) may own or read a page: Recorded when it has a value.
* **What is shown and stored for each cause of Not performed**, for the test's owned input pages
  (a shared page is the session's, not the test's: it is drawn once, on its **page home**, the first reader in suite order that is not marked Not performed, else the first reader (on a marked page home only in the expanded view); every other reader shows a link line, "Readings on “page” are entered under “test”", with Go To; its copies are written as §6.1 says. Changed 2026-11-13 (X-ray room suite, about 25 readers of one page froze the dialog); the PDF report and the CSV export already place a shared page under its first reader):

  | Cause | Owned pages shown | Stored |
  |---|---|---|
  | **Marked** Not performed by the physicist (Stage A N5) | owned pages hidden with the card; shared pages stay reachable in the card's expanded view, so with every reader marked the page can still be filled in | owned pages: what was already entered is **kept** in the result and returns if the mark is removed, nothing new is added; shared pages: written like every other reader's copy (§6.1) |
  | **E311**: it reads a test that `when` or a layer left out of the suite (Stage B §5); **E307**: it reads a test that is Not performed (marked, propagated, or E320) | shown and fillable | stored as normal (the physicist may enter the data; only the result isn't computed) |
  | **E320**: its `applies` is false (board decision P-Q20: stays listed as Not performed) | shown and fillable (the choice that would make it apply again may be on its own page) | stored as normal |
  | Left out by `when` (Stage B §5) or by a layer | the test's own card and pages are not shown (a stray key is shown under the test's results row as "Recorded data not in this version's pages", §6.2) | a left-out test normally has no result; one that exists (by import or hand-edit) is never written and its copy still counts in the revision rule of §6.1; if a result that already exists ever resolves without its test (a hand-edited or imported session), its keys are kept untouched and shown as §6.2 says, never dropped (§6.2's rule on stray keys concerns results that exist); D§2.1 says the same: an owned page leaves the resolved list with its test, and no stored data is involved |

  **Precedence:** a marked test is not evaluated for `applies` at all (the mark wins; removing the mark evaluates it again). So only the physicist's own mark freezes a page; the computed causes (E311, E307, E320) never hide the cells that
  can lift them, and a left-out test shows nothing because it is not in the unit's suite at all.


## 7. Import and export, library rows, diff (this part holds §7.2, §7.2a, §7.3)

### 7.2 Import and export

* A suite export (`ExportEnvelope.cs:61`, `:116`) carries `pages` and the layer ops `patchPage`, `addPage` and `removePage` inside the
  definition: no new envelope field. New and saved drafts are written as schema 4 (the writer always writes the current schema). **Export of a published or retired version keeps that version's own `schemaVersion` (1–4) and writes the definition in its canonical form** (`SuiteJson.Export`, `SuiteJson.cs:92-116`, through `CanonicalNode`); this feature adds nothing to that form for a schema 1–3 version (an empty `Pages` writes nothing), but the exported definition is `CanonicalNode(…, true)` (steps as objects, `SuiteJson.cs:114`) while `ContentHash` is over `Canonical()` (`:79`): the file hashes to `ContentHash` only after the reader re-canonicalises it on import, which recomputes the hash; the file's bytes differ from the stored text (the envelope adds fields). Export of a draft is written as 4. The reader accepts 1–4.
* Import creates drafts: Stage A §8.1 ("import always creates a draft suite version"); Stage D §7.3 says the same for template and release-bundle import. A release bundle's content hashes (`ReleaseBundle.cs:241`, `Read`) match the hash of the stored suite text as before, so a schema-4 suite matches itself after a round trip.
* A schema-4 file offered to an older build is refused by that build's reader with its existing
  message (`SuiteJson.cs:282`). Choice items and meter mappings are plain definition text and need no
  special handling.

### 7.2a Test library rows (amends Stage B §8.4)

A library row never holds a page or `applies` before P5: the E§4.3 guard refuses to save a test that owns or reads a page or has `applies` until P5, because an older build's lenient reader would drop what it does not know and its `Update` would write the loss back; the release's `MinimumAppVersion` rise (§8.3) then keeps older builds from ever receiving wrapper rows (and a bare row with `applies`). Stage B §8.4 gives `TestLibrary.Definition` as one test in the schema of Stage B §7 (the test properties of D§2 apply from schema 4). A test that **owns pages** needs them with it, so:

* A library row for a test that **reads no page and owns none** is unchanged: `Definition` is the bare test JSON, written byte-for-byte as today (a test with `applies` and no page can't be saved before P5, the guard of E§4.3; from P5 it is a bare row). Existing rows read unchanged. (From P5, a test that reads only a shared page is saved with an independent owned copy of it, E§4.3, so it has owned pages in the entry and uses the wrapper; before P5 it is refused.)
* Library writes need `ClientAccess.EnsureAdministrator`, as `TestLibrary.Save`, `Update`, `Rename` and `Delete` do today; wrapper rows change nothing about that.
* A library row for a test **with** owned pages holds a small wrapper: `{ "schemaVersion": 4, "test": { …the test… }, "pages": [ …its owned pages… ] }`. The reader tells the two apart by the wrapper's `schemaVersion` and `test` properties (a bare test has `id` and `name` and no `test`). The library reader stays as lenient as today (plain `System.Text.Json`, unknown keys ignored); the library is not an exchange format, and suite import/export keep their strict reader.
* **Every reader and writer of `TestLibrary.Definition`** (grep of the repo; each changes or is confirmed unchanged):
  * `TestLibrary.cs` today: `LibraryEntry` has `Test` only; `ReadEntry`/`ParseTest` (`:169`/`:176`) deserialise a bare test; `Save` takes a test; `Update` (`:105-116`) writes `ToJson(test)` as a **bare** test, which would overwrite a wrapper and lose its pages; `CopyInto` (`:148-162`) returns a `SuiteTest` that the caller adds; `Rename` (`:118-130`) touches only `Name` and stays unchanged.
  * Changes: `LibraryEntry` gains `Pages` (`List<SuitePage>`); `ParseTest` becomes `ParseDefinition`, which detects the wrapper and fills `Test` and `Pages`; `ToJson` writes the wrapper only when there are pages; `Save` gains an overload taking the pages; **`Update` gains an optional `pages` parameter: null keeps the pages already stored in the row (so the existing four-argument callers keep working and can never drop them), a list replaces them (the library editor passes the entry's `Pages`)**; `CopyInto` returns a `LibraryCopy(SuiteTest Test, List<SuitePage> Pages)` with test and page ids made unique and references rewritten (E§4.3).
  * `ViewModels/Designer/LibraryViewModel.cs`: `List` (`:165`, `:301`), `Update` in `Flush` (`:255`, passes `entry.Pages`), `Save` (`:291`, passes the owned pages), `CopyInto` (`:327`, adds the test and the pages to the draft), `Rename` (`:361`) and `Delete` (`:383`) unchanged.
  * **`SuiteManager.ReferencedImages` (`SuiteManager.cs:383-385`)** reads each library `Definition` as a bare `SuiteTest`; with a wrapper it would not see the step images of the wrapper's `test`, and the orphan sweep (Stage C §2) could delete them. It must use `TestLibrary.ParseDefinition` (and keep its rule that an unreadable entry makes the caller delete nothing). The "Library wrapper rows" row of §9 tests it.
  * `TestLibrary.Get(int)` (`:78-82`) goes through `ReadEntry`, so it returns the entry with its `Pages` and needs no separate change. `SuiteSeeder.cs:264` (`CreateTable`) and `SyncSchema.cs:292` (column list) are unchanged. No other reader exists.
  * **Existing tests that must keep passing or adapt:** `TestLibraryTests.cs:99` and `LibraryTabTests.cs` call `Update` with four arguments (they keep working because `pages` is optional) and `Get` (they read `.Test`); `ImageSweepTests.cs:145` writes an unparseable `Definition` (`[1,2`) to check that an unreadable entry makes the sweep delete nothing (it must keep passing) and `TestLibraryMigrationTests.cs:39` inserts a bare row (`{}`) (bare rows stay valid and read unchanged).
* **Storage and sync:** no new table or column (`Definition` is TEXT, `SyncSchema.cs:292` lists it already); migration: none. An older build reading a wrapper row would not fail: its lenient reader (`TestLibrary.cs:176`) would silently return an empty test, and its `Update` would overwrite the row with a bare test and lose the pages. Old builds can't be changed, so the protection is the sync gate and nothing else: wrapper rows are first written by step P5, so the **one release of P1 to P5b** (§8.3) carries the one `MinimumAppVersion` rise; a computer on an older build is refused sync and never receives a wrapper row. **What remains:** a wrapper row can exist only on builds of P5 or later; an administrator who works on a computer that was never synced cannot damage anything else; nothing guards a build older than P5 that is offline and later force-synced, which the gate prevents by refusing it.

### 7.3 Diff

`SuiteDiff.cs:107`, `:333-351` gain a `pages` section and report layer ops (P-Q9). Pages, tables,
columns and page cells carry ids, so they are matched **by id** (exact text, so `Kvp_Run` and `KvpRun` are two pages; page ids may hold an underscore and a capital first letter, D§1); added, removed and changed are
reported with the changed property. Things without ids are compared **by position**, as Stage C §1
compares walkthrough steps: fixed row `labels`, `defaults` and `demo`, and a column's place in the
table ("moved 2 → 4"). Choice `items` are the one exception: an item is its own identity (it is what
is stored), so they are compared **by text** ("item added: Cu 0.1 mm; item removed: Al") and a pure
reorder is reported as "items reordered" (P-Q12). `statColumns` and `import.columns` are compared by column id (ids added or removed; for an import mapping, a column's header names by text). A layer's page ops are reported as
"layer Acme: page kvpRun: table exposures: row labels replaced; column set defaults replaced; column
kv3 removed", "layer Beta: page extra added", "layer Acme: page kvpRun removed". `Summary()` adds "pages N" and the per-property phrases.


## 8. Schema and sync (this part holds §8.2, §8.3)

### 8.2 Schema

No table is added, no column is added. Pages live in `TestSuiteVersions.Definition` (TEXT) and
readings in `TestResults.InputData` (TEXT). `TestSuiteVersions.SchemaVersion` accepts 4.

### 8.3 Sync contract

`Olympus.Sync.Contracts.SyncSchema` (`SyncSchema.cs:116-283`) lists tables and columns and needs **no
additive column** for this feature. The contract that matters (P-Q8):

* The writer always writes the current schema, so **from the release of this feature every suite
  version this app saves is schema 4, whether or not it has pages** (published and retired rows already stored are never rewritten, D§2; their export is §7.2). Steps P1 to P5b reach practices as **one app version** (board decision P-Q22; the steps still merge one by one), so there is **one** rise of `SyncOptions.MinimumAppVersion`, not one per step: it is set to that release's `<Version>` (`Olympus_2.csproj`; P5 raises the patch number and sets it; P5b follows with its own patch bump and no `MinimumAppVersion` change, P-Q28; the default in `Olympus.SyncService/SyncOptions.cs:24` is 2.0.0) when the release ships, and S425 keeps every page and `applies` unpublishable until then. The plain consequence: **every installed
  copy of the app, on every computer that syncs, must be updated to that version before it can sync
  again; a computer left on an older version stops syncing (it is refused, not corrupted) until it
  is updated.** This applies to every practice, including one that never creates an input page.
* **Drafts sync too.** `TestSuiteVersions` is a sync root (`SyncSchema.cs:282-283`; published rows are append-only, a draft follows the editable-records rules), so a draft that holds `pages` or, from P2, `applies` reaches every computer that passes the gate. A P1 build knows pages but not `applies`: opening such a draft there gives the existing unknown-property errors and the draft can't be opened or published until the build is updated; nothing is lost, and real sessions never use drafts (a draft is otherwise only edited, diffed, exported and published; its one session-like use is Stage B §8.4's Try This Draft On Unit, a trial run that saves nothing), so a P1 build that can't read such a draft loses only that trial run. Published suites cannot hold pages or `applies` before P5 (S425), so no session is affected.
* **Draft sync today and the requirement on the sync client (the one statement of this point).** Sync is not built: `Olympus.SyncService` push and pull are 501 stubs (`SyncEndpoints.cs:127-128`) and no client sync code exists. The multi-user sync design (`docs/superpowers/plans/2026-11-08-multi-user-sync-design.md:506-508`) says Draft against Draft is last-write-wins and a signed version beats a draft. The service only reports `minimumAppVersion` in `/sync/hello` (`SyncEndpoints.cs:117`); nothing compares it with `<Version>`. So nothing enforces today that a computer on an older build leaves a draft alone. This spec does **not** hold `applies` back: `applies` ships in P2 as written above, and the following is recorded as a **requirement on the future sync client (Stage 2b)**: a client keeps a draft row it cannot parse unchanged and never re-serialises it, and it checks `MinimumAppVersion` before it pulls. (P-Q28: this rule is also recorded in `architecture.md` §12, in `docs/superpowers/plans/2026-11-08-multi-user-sync-design.md` and as a line the Stage 2b spec must carry.) Until the sync client exists, no draft crosses computers, so the requirement costs nothing now.
* A sync schema test asserts that `TestResults` still lists `InputData` and `TestSuiteVersions` still
  lists `Definition` and `SchemaVersion`, that no column named `Pages*` exists, and that
  `MinimumAppVersion` equals the release's `<Version>` once, in the build that ships the release (the P5 build, which first writes library wrapper rows, §7.2a, and first lets pages be published); there is no second rise, and a computer on any older build must update before it can sync again.
* Conflict handling is per `TestResults` row as today; copies of a shared page in several rows follow the write, revision and conflict rule of §6.1 (the limitation is stated there).


## 9. Tests (rows for this part)

Every step: 0 errors, 0 warnings, the whole suite green (CLAUDE.md §0a). The step in brackets after each row's name is the one of Index §10 that writes its tests. This file holds only the rows for the rules it owns.

| Area | Tests |
|---|---|
| Storage (P3) | key format (number, choice text, text); an `@` key whose page the test lacks is shown read-only under "Recorded data not in this version's pages" and kept; a test marked Not performed keeps its owned-page entries and shows them again when unmarked; readers in E311, E307 or E320 are written like any other reader, and a result of a left-out test is not written and keeps its keys as they were; shared page: every save writes all readers' copies, marked ones too, creating keys for a reader with none (layer-added reader, retest result); marking the last unmarked reader and closing keeps the edits; every page's copies, owned or shared, carry `@<page>#rev` (none = 0) and it is never dropped or reset;  a left-out reader that returns with an older copy never wins over a newer one, because the highest `#rev` across all copies decides; after a simulated sync that leaves copies at different revisions the highest is the page and a save makes all copies equal; two copies at the same revision with different content open the conflict view read-only, no save writes the shared keys until a Keep button is chosen, and the choice writes the chosen content at revision + 1 to every copy of the written readers (left-out and former-reader copies keep their lower revisions, §6.1); Fill From Previous, Start from last and retest copy the loaded page without `#rev`, and `CopyReadings` copies `@` page keys by the label rule rather than through `ReadingKeys.TryParse`; history with a page session; shared page copies identical after every save that wrote them (none while a conflict is unresolved); seeded old sessions re-save byte-identically |
| Export/import/diff (P1) | export of a published schema-3 version keeps `schemaVersion` 3 and its exported definition, re-canonicalised on read, hashes to the stored `ContentHash` (the file bytes differ from the stored text), export of a draft says schema 4; export and import of a published schema-3 version: the imported file becomes a draft that saves as schema 4 (its hash differs by design) and the bundle still matches the content hash of the stored text; bundle matches content hash; diff by id, by position (row labels, defaults), by text (items; an insertion is "item added", a pure reorder is "items reordered", P-Q12) and for a layer `patchPage`; older-build refusal message; `DiffPageIdUnderscoreAndCapital`: pages `Kvp_Run` and `KvpRun` are matched by id, not merged |
| Sync (P5) | `SyncSchemaTests` per §8.3; `MinimumAppVersion` equals the release's `<Version>` in the P5 build (relative, so the test hard-codes no number); no earlier step changes it |
| Page keys (P1) | after the P1 rule, `ReadingKeys.TryParse` rejects `@` keys, so `TableBlocks.cs:53` skips page keys (`CopyReadings` already drops them, §6.0); history ignores page keys while `InputsFromJson` keeps them; the results CSV export is unchanged on a session with page keys (page values export through E§5.7); `PageKeyUnderscoreAndCapital`: `@Kvp_Run.cell` and `@Kvp_Run.Exposures.kv1#2` parse in `PageKeys` and round-trip |
| Library wrapper rows (P5) | a wrapper library row with an unknown key is read leniently; `Update` of an entry that has pages keeps them; `SuiteManager.ReferencedImages` sees step images in a wrapper's `test` and the sweep keeps them; a test that reads no page, owns none and has no `applies` stays a bare row, byte-identical and old rows read unchanged, a wrapper row for a test with pages round-trips; `CopyInto` makes page ids unique and rewrites formulas, limits, `applies` and calculated columns; a shared page is copied independently; a test with `applies` and no page is refused by Save To Library before P5 and stored as a bare row with `applies` in P5; `SyncSchema` still lists `TestLibrary` unchanged |
| Make Shared / Make Owned By (P5) | an owned page that is re-shared keeps the highest revision; Make Owned By then reopening shows no conflict (the former readers' older copies lose by revision) |
