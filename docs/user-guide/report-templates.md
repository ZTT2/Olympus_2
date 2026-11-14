# Report templates

**Who sees it:** Administrator only. A **test report template** decides how a test report looks:
which blocks it has, in what order, with which text and tables. The **report designer** is the
editor on this page. Physicists and clients never see it; they only get the PDFs it produces.
Words follow the [glossary](../../glossary.md).

Open **Report Templates** from the PHYSICS TOOLS group of the sidebar, below Test Suites.

## The panes

- **Templates** (left): every template and its template versions, each Draft, Published or
  Retired. **Standard** is the built-in template; it reproduces the report Olympus made before
  templates existed. A template has a scope, either **Any** or one modality. A template with a
  modality scope may name that modality's tests and sections in its blocks; a template with scope
  Any may not.
- **Canvas** (centre): a page-shaped surface with a header, a body and a footer. Each block is a
  card showing its type, a one-line summary taken from the chosen test session, and its tags. A
  **columns** block shows its columns side by side with their own cards.
- **Palette**: every block type, then **presets** (ready-made blocks such as an info panel of the
  site rows, a page number footer, or a summary table of failed tests only).
- **Properties**: the properties of the selected block. With nothing selected it shows the page
  settings (size, orientation, margins, font, base size) and the style settings (accent colour,
  striped tables). Every block uses the same form; there is no separate form for each type.
- **Preview**: draws the real PDF for a test session you pick.

## Building a template

1. Select a template and a version, then click **New Draft From…** on the **Version** tab of the ribbon (or
   **New Template** on the **Template** tab for a new template: type a **Name**, choose the
   **Modality** and click **Create Template**). A template has at most one draft. Published and retired
   versions open read-only and cannot be changed.
2. Add blocks: drag an entry from the palette onto the canvas, or select a block and
   double-click (or press Enter on) a palette entry to insert it after the selected block. A drop
   line shows where the block will land. A placement the block type does not allow is refused
   with a message, for example a page break in the header.
3. Rearrange: drag a card to a new place, or into a column of a **columns** block. From the
   keyboard: **Up** and **Down** move the selection, **Alt+Up** and **Alt+Down** move the
   selected block one place, **Ctrl+D** duplicates it and **Delete** removes it.
4. Edit the properties of the selected block. Text fields accept **tokens** such as
   `{unit.serial}`; an unknown token is reported when you publish, with a suggestion. A value that
   is out of range, or the wrong kind, is refused with a message and the old value stays.
5. **Condition.** The *When* box shows a block only when a condition about the test session holds.
6. **Internal.** The **Internal** tick leaves the block out of the client copy (see below). It
   stays in the internal copy.

**Ctrl+Z** and **Ctrl+Y** undo and redo, even inside a text box. **Ctrl+S** saves. The draft also
saves by itself every two minutes and when you leave it.

## Zoom

On the **Design** tab, the buttons in the bottom-right corner of the canvas make the sheets smaller
or larger (50 % to 200 %). On the **Preview** tab, the zoom buttons beside the page buttons do the
same for the page (25 % to 300 %). Holding **Ctrl** and turning the mouse wheel over the canvas or
the page zooms too. On the **Preview** tab, hold the middle mouse button and drag to pan a zoomed page. The percentage button goes back to 100 %. The zoom stays as you set it while
you move between template versions.

## Preview, page markers and the client copy

Choose a test session in the Preview pane (only Complete test sessions of the template's modality,
newest first) and click **Refresh Preview**. The PDF is made the way a real report is. The
**Client Copy** tick, on by default, leaves out the blocks marked Internal; untick it to see the
internal copy.

After a refresh, the canvas shows **Page 2**, **Page 3** and so on above the first block of each
page, and "continues on page 3" on a block that runs over a page break. These page markers turn
grey as soon as you change the draft; click **Refresh Preview** again to make them current. A
block that is hidden by its condition, or left out of a client copy, has no marker.

If the preview cannot be made, the Preview pane shows the reason. A block that fails to draw
appears as a visible box in the PDF; it never stops the report.

## Input pages in a report

A **readings** block prints input pages. The block property **Show input pages** controls this.
It is on by default. Turn it off to hide the pages.

With the property on, each input page prints under its test:

- Each **page table** prints as one table. The row label comes first. Then each column prints,
  with its unit in the header.
- A **calculated column** prints at its decimals. A **yes/no column** prints as Yes or No.
- A **choice column** or **text column** prints its text. Text wraps inside its column. Text is
  never cut.
- Only used rows print. A value in a row that is not used stays stored. It does not print.
- **Page cells** print as a two-column list. The left column is the label. The right column is
  the value.

Wide tables:

- Each reading, calculated, choice or yes/no column is at least 60 pt (points) wide, including
  its padding. Each text column is at least 12 % of the table width.
- When the columns do not fit the page width, the table splits into column groups. Each group
  prints below the one before it. The columns split as evenly as possible.
- Each column group repeats the row label.
- Table headers repeat on each PDF page.

Shared pages:

- A **shared page** prints once. It prints under the first test, in suite order, that reads it.
  That test must also pass the block's **Sections** filter.
- A shared page that no test in the block reads does not print.

## Publishing

Click **Publish** (or press **Ctrl+P**) to open **Publish Template Version**.

- **Problems.** Errors block publishing: fix them in the draft. Warnings are for you to read, for
  example a block that names a test the suite does not have (an error for a template with scope
  Any) or a font that is not installed on this computer (Lato is used instead).
- The dialog shows the changes since the previous published version, for example "2 added, 1
  removed, 3 changed; page: margins".
- Enter a **Change note** and confirm. The version gets the next number and can no longer be
  changed.

**Retire** (select a published version, then confirm) hides a version from new releases. A
version that a published release uses cannot be retired. **Compare** shows the differences
between two versions of a template.

## Using a template in a release

On the **Releases** tab of Test Suites, each release item (one per modality) has a **Template**
column and a picker. Without a choice the item uses **Standard** version 1. Publishing a release
checks that the chosen template version fits the suite version in the item. New test sessions are
stamped with the template of their release; a retest uses the template of the test session it
repeats, so an old report keeps looking the same.

**Export** on a template's versions writes one template version to a `*.olympus-template.json` file
(or a `.zip` for a large template). **Import** reads a template file into that template's draft,
so the imported layout can be checked and published like any other draft. A release can also be
carried to another practice as a release bundle; see [Test suites](test-suites.md#releases-tab).
