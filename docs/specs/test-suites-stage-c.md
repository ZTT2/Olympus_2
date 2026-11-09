# Test suites — Stage C design spec: walkthrough editor and images

Date: 2026-11-09 · Status: **Draft 1, awaiting board approval** · Follows Stage B (`docs/specs/test-suites-stage-b.md`)

Stage C lets an administrator write illustrated step-by-step instructions for each test: ordered
steps with text, a picture and a caption, edited in the test designer and shown to the physicist in
the testing dialog. It replaces the plain lists of Stage B's Walkthrough group.

It is the Stage C cut of `docs/superpowers/specs/2026-11-07-test-suite-designer-design.md` (§3.2
images, §6 Walkthrough group). Departures are in §9.

> Wording follows `glossary.md`: **walkthrough**, **manufacturer note**, **test designer**,
> **testing dialog**. A picture in a walkthrough is a **step image**, never a "key image" (report
> images from an image series) or an "attachment".

## Board decision already taken (2026-11-09)

| # | Question | Decision |
|---|---|---|
| C-Q1 | Manufacturer notes: walkthrough content or override layers? (Stage A Q5, revisited) | **Walkthrough content.** No data change; the walkthrough editor edits them per make and model. Override layers can still patch a walkthrough. |

## 1. Definition format: schema version 3

`walkthrough.steps` changes from text to objects. Everything else in the walkthrough is unchanged.

| Path | Type | Default / range |
|---|---|---|
| `…walkthrough.steps[]` | `{ text, image, caption }` | `[]` |
| `…steps[].text` | string | absent allowed when `image` is set |
| `…steps[].image` | string (stored asset path, §2) | absent = no picture |
| `…steps[].caption` | string | absent; only with `image` |

* **Reading older definitions.** `SuiteJson` reads schema 1, 2 and 3 and writes 3. A string step
  `"…"` is read as `{ "text": "…" }`. Published rows are never rewritten: the upgrade happens in
  memory, and the content hash still covers the stored text (Stage A §5).
* Code: `TestWalkthrough` is one class shared by the legacy `TestDefinition` and `SuiteTest`
  (`SuiteDefinition.cs:77`), and it stays one class. `Steps` becomes `List<WalkthroughStep>`
  (`Text`, `Image`, `Caption`) with a `WalkthroughStepConverter` that reads a string or an object
  and writes an object, so legacy protocol files and schema 1–2 definitions still load. Nothing
  serialises a legacy protocol back to disk (`TestProtocolService` writes the embedded text), so no
  legacy file changes shape.
* **Override layers** keep Stage A's rule: a patch replaces `walkthrough.steps` whole.
* **Diff**: steps are compared by position; a change reports text, image and caption separately
  ("step 3: image changed"). `Summary()` counts them under "walkthrough N".

## 2. Step image storage

* Folder `Assets/TestSuites/images/` in the asset folder, so the stored value is a portable
  relative path (`GlobalConfig.ToStoredAssetPath`, `architecture.md` §5.5) and the asset backup
  already covers it.
* **File name = content.** A picture is saved as `<first 32 hex of the SHA-256 of its PNG bytes>.png`.
  A file is never overwritten or edited, so every published version keeps its pictures; the same
  picture used twice, or imported twice, is stored once.
* **Adding a picture**: from a file (`ImageService.PickImageAsync`, converted with
  `ExportService.ToPng`), by dropping an image file on a step, or by pasting from the clipboard (a
  copied bitmap or a copied image file; anything else does nothing). Source files up to 20 MB (PNG,
  JPEG, BMP, WebP). The picture is decoded, scaled down to at most 1600 px on its longer side,
  encoded as PNG and written, all on the thread pool; the step shows a placeholder until it is
  ready. A file that is too large or can't be decoded gives a toast and changes nothing.
* `ContentImageStore` (`Services/ContentImageStore.cs`), one instance per folder so Stage D reuses
  it for report template pictures:

  ```csharp
  public sealed class ContentImageStore
  {
      public ContentImageStore(string assetSubfolder, int maxPixels = 1600);  // "TestSuites/images"
      public Task<string?> AddAsync(byte[] sourceBytes, CancellationToken ct); // stored path; null when unreadable or over 20 MB
      public Task<string?> AddStoredAsync(byte[] pngBytes, CancellationToken ct); // import: written as-is under its own hash
      public string? Resolve(string? storedPath);                            // absolute path, null when missing
      public bool Exists(string? storedPath);
      public byte[]? ReadBytes(string? storedPath);
      public int Sweep(IReadOnlySet<string> referenced, DateTime olderThan);  // deletes unreferenced files
  }
  ```

* **Orphan sweep** at start-up, after the schema step, on the pool: files in the folder that no
  suite version (any state) and no test library entry names, and that are older than 30 days, are
  deleted, and the count is logged. The age limit keeps pictures that Undo, an open draft on another
  computer, or a just-restored backup may still need.
* A missing file never throws: the designer and the testing dialog show "Image missing", and
  publish reports it (§5).

## 3. Walkthrough editor (test designer)

The Walkthrough group of the test editor becomes:

* **Purpose**: multi-line text.
* **Equipment**: a list of rows (add, remove, reorder).
* **Steps**: ordered cards, each with text (multi-line), an optional picture with Replace and
  Remove, and a caption box shown when there is a picture. Add Step, Duplicate, Remove; drag a card
  to reorder (drop indicator) or Alt+Up / Alt+Down; Ctrl+V on a selected step pastes a picture; an
  image file dropped on a card sets its picture, dropped between cards adds a step.
* **Notes**: a list of rows.
* **Manufacturer notes**: rows of make, model ("All models" or a model) and note. The make and
  model boxes offer the makes and models of existing units of the suite's modality and of the
  draft's override layers, and accept new text.
* **Preview**: the testing dialog's own walkthrough entry (§4), with a **Fit To Tablet Width**
  toggle that sets the preview to 768 px wide, and a unit picker so the manufacturer notes that
  apply are shown as the physicist will see them.

In a layer scope (Stage B §8.2) the group edits the resolved walkthrough; the derived patch replaces
`walkthrough.steps` whole when any step differs, and the side-by-side view marks changed steps.

Steps are plain text. No rich text, links or markup.

View models (`ViewModels/Designer/`): `WalkthroughEditorViewModel`, `WalkthroughStepViewModel`,
`ManufacturerNoteRowViewModel`. They hold no Avalonia type; pictures are passed as bytes and stored
paths, and the view loads bitmaps.

## 4. Testing dialog and View Suite

* The walkthrough entry template moves out of `TestSessionEditorView` into
  `Views/WalkthroughEntryView.axaml`, used by the testing dialog, the designer preview and View
  Suite.
* Each step shows its number, text, picture (scaled to the entry width, at most 480 px tall) and
  caption. Clicking a picture opens it full size in the existing document viewer.
* Pictures are loaded on the thread pool when the Testing Walkthrough tab is first shown, newest
  request wins (`LatestOnly<T>`, as the DICOM Viewer does), and are released when the dialog closes.
* `WalkthroughEntryViewModel.Steps` becomes a list of `WalkthroughStepDisplay(Number, Text,
  ImagePath, Caption)`.

## 5. Validation at publish

| Code | Kind | Message (example) |
|---|---|---|
| S410 | error | `Step 3 of 'kvpAccuracy' names a picture that is missing: 3fa2….png` |
| S411 | error | `'kvpAccuracy' needs at least one walkthrough step` |
| S412 | error | `Step 2 of 'kvpAccuracy' has no text and no picture` |

S411 applies to every kind of test (all 87 seeded tests already have steps). Problems show in the
designer's Problems strip while editing and block publish.

## 6. Import and export

* A suite export embeds its pictures: the envelope gains
  `"images": { "TestSuites/images/<name>.png": "<base64>" }`. When the JSON would exceed 20 MB the
  export is a ZIP instead (`*.olympus-suite.zip`: `suite.json` plus `images/<name>.png`).
* Import accepts both forms. Each picture is stored through `ContentImageStore.AddStoredAsync`:
  the PNG bytes are written unchanged under the name computed from them, so importing the same file
  twice stores nothing new. A step that names a picture under another name (a hand-edited file) is
  pointed at the computed name. A step whose picture is absent from the file is imported without it
  and listed as a warning. A picture whose bytes don't decode is refused with its path.
* `ExportEnvelope` (`Models/Testing/Suites/ExportEnvelope.cs`) holds the shared envelope reading
  and writing (format name, schema version, images map, JSON-or-ZIP choice) so Stage D's template
  export uses the same code.

## 7. Cross-cutting

* **Access**: the editor is part of the test designer (administrators). Physicists see pictures in
  the testing dialog and View Suite. Clients see nothing new.
* **Audit**: unchanged; the publish diff summary includes walkthrough changes.
* **Transactions**: a picture is written before the draft that names it is saved, so a saved draft
  never names a file that was not written. A file left behind by a failed save is removed by the
  sweep.
* **Threading**: decoding, scaling, hashing and writing run on the pool; bitmaps are created on the
  UI thread from the stored bytes.
* **Sync**: step images are asset files and follow the asset rules of the sync design; this stage
  adds no table.
* **Docs**: glossary rows (step image, walkthrough step, walkthrough editor); `architecture.md`
  §5.5 gains the step image folder and the content-named rule, with a decision row; `CODEBASE.md`
  designer section and §8.7; user guide page for the Test Suites page.

## 8. Steps

| Step | Delivers | Spec |
|---|---|---|
| **C1. Format and storage** | Schema 3 with the in-memory upgrade; `WalkthroughStep`; `ContentImageStore` with sweep; S410–S412; diff of steps; export and import with pictures (`ExportEnvelope`). (~35 unit tests) | §1, §2, §5, §6 |
| **C2. Editor and display** | `WalkthroughEntryView` moved out; walkthrough editor with drag, paste and drop; preview with Fit To Tablet Width; pictures in the testing dialog and View Suite; docs. (~25) | §3, §4, §7 |

## 9. Departures from the 2026-11-07 design

| Design | Stage C | Why |
|---|---|---|
| GUID file names under `TestSuites/images/` in the data folder | Content-hash names under `Assets/TestSuites/images/` | No duplicates, repeatable import, and the asset folder is already portable and backed up |
| Manufacturer notes become `patch` ops | They stay walkthrough content (C-Q1) | Board decision; behaviour identical to today |
| Orphan sweep at start-up (no age limit) | Only files older than 30 days | Undo, other computers and restores may still need a recent file |

## 10. Risks

| Risk | Mitigation |
|---|---|
| Large pictures slow the testing dialog | Scaled to 1600 px when added; loaded off the UI thread when the tab is first shown |
| The sweep deletes a picture still in use | It reads every suite version in every state and the test library; 30-day age limit; the count and names are logged; the asset backup holds a copy |
| A hand-edited export names pictures it doesn't carry | Import warns per step and still imports the text |
| Drag, drop and paste behave differently per platform | The view model takes bytes and positions only; each gesture has a keyboard or button alternative |
