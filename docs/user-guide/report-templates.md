# Report templates

**Who sees it:** Administrator only. A **test report template** decides how a test report looks:
which blocks it has, in what order, with which text and tables. The **report designer** is the
editor on this page. Physicists and clients never see it; they only get the PDFs it produces.
Words follow the [glossary](../../glossary.md).

Open **Report Templates** from the PHYSICS TOOLS group of the sidebar, below Test Suites.

## The template list

The page opens on one list of every template with its template versions under it, newest first.
Each template row shows its name and its scope, either **Any** or one modality. A template with a
modality scope may name that modality's tests and sections in its blocks; a template with scope Any
may not. **Standard** is the built-in template; it reproduces the report Olympus made before
templates existed.

Each version row shows its number (or **Draft**), a pill with its state (Draft, Published or
Retired), its change note and the releases that use it, for example "Used by Release 2026-Q4 (CT)".

- **Open** (or **Enter**, or a double click) opens the version in the report designer. Published and
  retired versions open read-only.
- The **⋯** at the end of a version row offers **New draft from this version** (published and
  retired versions) or **Delete draft** (a draft). **Delete** on a draft row deletes it too.
- The **⋯** on a template row offers **New draft** (an empty draft) and **Delete template**.
- **Import…** at the top reads a template file into the draft of the template it names.

A template has at most one draft. Results such as "Draft deleted." show as a short message in the
corner.

## A new template

Click **New template** (or press **Ctrl+N**). A sheet opens at the right with:

- **Name** and **Scope**.
- **Start from**: **Standard** (the built-in layout), **An existing version** (copies the blocks of
  any published or retired version) or **A template file** (choose a `.olympus-template.json` or
  `.zip` file; it is checked first).

Click **Create and open draft** (or press **Ctrl+Enter**): the template and its draft are made and
the draft opens in the designer. **Esc** closes the sheet.

## The report designer

The designer shows one template version. Its bar at the top has **Templates** (back to the list,
after saving the draft), the template's name with a state pill, and the save state ("Saved",
"Unsaved changes"). At the right: **Undo** and **Redo**, a pill with the problems ("No problems" or
a count of errors and warnings), **Preview** (**F5**), the **⋯** menu and **Publish…**
(**Ctrl+P**). The **⋯** menu has **Export…**, **Compare…**, **New draft from** (a read-only
version), **Retire** (a published version) and **Delete draft** (a draft). A read-only version
shows a blue note under the bar with **New draft from v1** to start a draft of it.

The **Design** tab has three columns:

- **Blocks** (left): every block type, then **presets** (ready-made blocks such as an info panel of
  the site rows, a page number footer, or a summary table of failed tests only).
- **The page canvas** (centre): the report drawn on paper as it will print, page by page, with the
  sample data. The bar above it has the **Sample** select (which modality's sample test and which
  case: Typical, All pass, Nothing recorded or Long text), the view (**Pages**, **Spread** for every
  page side by side, or **Client and internal** for the two copies side by side), **Redline** (the
  margins and each block's size in points), **Add page** and the zoom. Click a block on the page to
  select it: it is outlined, and its properties show at the right.
- **Properties** (right): **Duplicate** and **Remove** for the selected block, then its
  properties. With nothing selected it shows the page settings (size, orientation, margins, font,
  base size) and the style settings (accent colour, striped tables). Every block uses the same
  form.

The **Preview** tab draws the real PDF for a test session you pick.

## Building a template

1. Start a draft: **New template** for a new template, or **New draft from this version** on a
   published version. Published and retired versions cannot be changed.
2. Add blocks: drag an entry from the Blocks list onto the page, or select a block and
   double-click (or press Enter on) an entry to insert it after the selected block. A drop line
   shows where the block will land. A placement the block type does not allow is refused with a
   short message in the corner, for example a page break in the header.
3. Rearrange: drag a block to a new place on the page, or into a column of a **columns** block.
   From the keyboard: **Up** and **Down** move the selection, **Alt+Up** and **Alt+Down** move the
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

On the **Design** tab, the zoom buttons at the right end of the bar above the page make the sheets
smaller or larger (50 % to 200 %). On the **Preview** tab, the zoom buttons beside the page buttons do the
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

Click **Publish…** (or press **Ctrl+P**) to open **Publish Template Version**.

- **Problems.** Errors block publishing: fix them in the draft. Warnings are for you to read, for
  example a block that names a test the suite does not have (an error for a template with scope
  Any) or a font that is not installed on this computer (Lato is used instead).
- The dialog shows the changes since the previous published version, for example "2 added, 1
  removed, 3 changed; page: margins".
- Enter a **Change note** and confirm. The version gets the next number and can no longer be
  changed.

**Retire** (in the **⋯** menu of an open published version, then confirm) hides a version from new releases. A
version that a published release uses cannot be retired. **Compare** shows the differences
between the open version and another version of the template, beside the page.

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
