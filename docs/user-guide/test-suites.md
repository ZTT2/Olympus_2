# Test suites

**Who sees it:** Administrator only. A test suite holds the tests for one unit modality. A
**release** bundles one published suite version per modality, and each user's test sessions run
on a release: the **practice default** release, unless the user has a **release pin**. Words
follow the [glossary](../../glossary.md).

Open **Test Suites** from the PHYSICS TOOLS group of the sidebar. The page has three tabs: **Suites**,
**Releases** and **Test Library**.

## Seed banner and Try Again

The first start-up after the upgrade imports the existing test protocols as version 1 of each
suite and creates the **Imported protocols** release. If that could not finish, Admin shows a
banner that starts with "The test suites could not be set up". Read the message, fix its cause
(the message names it), and click **Try Again**. The banner goes when the set-up succeeds.

If the banner says the upgrade is postponed because the backup could not be taken, the upgrade
has changed nothing yet. Fix the cause in the message, then click **Try Again**.

## Suites tab

The Suites tab shows one full-page screen at a time. The breadcrumb trail at the top shows where you
are, and each crumb returns to that screen.

- **Page header.** Above the tabs: the page title, **New suite** (Ctrl+N) and **⋯** with **Reload**
  (F5) and **Import suite…**. Each tab shows how many it holds (Suites 9, Releases 3, Test Library 42).
- **Suite list.** The list shows each suite with its **Modality**, **Version** and a **State** pill
  (**Draft**, or **Published v3**). Above it is the filter bar: a search box (Ctrl+F), the **Has a
  draft** chip and the **Modality** chip, and **Clear all**. **New suite** opens a small form above the
  list: choose the **Modality**, type a **Name**, and click **Create suite** (or **Cancel**). Choose a
  suite in the list to see its **preview** on the right: its tests, input pages, scope, who uses it, a
  warning with **Go To Problems** if the draft has problems, and an **Outline** of its groups and
  tests. Then click **Open** at the end of its row, **Open Suite** in the preview, press **Enter** or
  double-click the suite: it always opens the suite's draft on the **Tests and Outline** screen. A
  suite with no draft gets one first, copied from its latest version, so you can edit straight away.
  The row's **⋯ › Versions** (or **Versions** in the preview) opens the list of the suite's versions.
- **Versions.** Each version is listed as Draft, Published or Retired. **Back To Suites** returns to
  the list.
- **Designer frame.** Every screen of an open draft sits in the same frame, the one large editors use
  (the Report Templates designer has the same). On the left: **Test Suites** (back to the list), the
  suite's name with its state pill (**Draft v3**: v3 is the number the draft gets when you publish it)
  and the save state ("Saved 10:42", or "Unsaved changes, last saved 10:42" until the draft saves
  itself). On the right: **Undo**, **Redo**, **Save draft** (Ctrl+S), the **Preview** switch (on Tests
  and Outline), the problems pill ("2 errors" in red, "3 warnings" in amber, "No problems" in green;
  click it to open the **Problems** screen), **Preview** (F5, opens Preview and try), the View switch,
  **⋯** (Tests and outline, Input pages, Scope, Preview and try, Versions, Suite header, Save selected
  test to library and Try draft on unit…) and **Publish…** (Ctrl+P), the one main button. While a draft
  is open the page tabs are hidden; **Test Suites** brings them back. See [Input Pages](#input-pages).

1. **New draft.** **Open Suite** makes one from the latest version when the suite has none. To start
   from another version, on the Versions screen select it and click **New Draft From…**. A suite has at
   most one draft. If one exists, the message says so; delete it with **Delete Draft** first (this
   cannot be undone).
2. **Edit tests.** Open Suite lands on **Tests and Outline** (see [Tests and Outline](#tests-and-outline)
   below). Set the equipment and general notes in the suite header (**⋯ › Suite header**). The problems pill in the
   designer frame shows how many errors and warnings the draft has. Errors stop publishing; warnings are worth checking. The
   full list is on the **Problems** screen (click the pill).
3. **Override layers.** A layer changes the tests for one make, or one make and model, without
   copying the suite. It can add, replace, remove or patch a test. The base tests stay as they are.
4. **Publish.** Click **Publish…** (Ctrl+P) in the designer frame. Olympus saves the draft and opens the **Publish**
   side sheet on the right, with the draft still in view beside it. It lists the draft's
   problems.
   - **Errors** (under "fix these before publishing") block publishing. Fix them in the draft.
   - **Warnings** must each be acknowledged before publishing.
   - Enter a **Change note**. The dialog lists the changes since the last published version.
   - A published version can no longer be changed. Publishing gives it the next version number.
   - Click **Publish vN** at the foot of the sheet. **Cancel** closes the sheet and keeps the draft as it is.
   - After publishing, the sheet stays open and a message confirms the new version. Click **Add To Release** to add it
     to a draft release, or **Close** to finish; Olympus then returns to the suite list.
5. **Retire.** Select a published version and click **Retire**, then confirm. The version stays
   readable for test sessions already on it, is never offered for new releases, and cannot be
   un-retired. It is refused while a published release includes it.
6. **Export.** Select a version and click **Export…**. Choose a file name; Olympus writes the version
   as a `.olympus-suite.json` file.
7. **Import.** Click **Import Suite…** on the suite list and choose a suite file. It becomes the suite's draft. If a draft
   exists, Olympus asks before replacing it. A file that cannot be read lists its problems, and
   nothing is imported.
8. **Compare.** Select a version, choose another in **Compare with**, and the differences between
   the two are shown.

## Tests and Outline

The **Tests and Outline** screen has the outline of the draft on the left and the selected test on the right.

- **Outline:** the groups and the tests in each group. Each test shows its **sample result**: the test
  worked out on sample readings (green Pass, red Fail, grey otherwise). It updates a moment after each edit;
  while you edit a test, its result and the results of the tests that read it say **Checking…** until then.
- **Editor:** click a test to edit it on the right, in one scroll: identity, input, calculation and limits.
  Its walkthrough is on the **Walkthrough** tab. **Full Screen** opens it on the Edit Test screen, with
  **Previous Test** and **Next Test**.
- **Input page:** under the formula, the editor shows one input page of the suite with sample values.
  Choose the page in **Input page**. Turn on **Pick From Page**, put the caret where you want a value in
  the formula, and click a column heading (the whole column), a cell (one row) or a page cell: its
  reference goes in at the caret.
- **View:** the switch at the right of the page header shows the draft as **Editor** (as above), **Graph**
  (what each test reads, and what reads it; click a test or a page value to see its links) or **Code**
  (the suite as text; the selected test's formula and limits can be edited there, with completions).
  The selected test stays the same in all three.
- **Preview:** turn on the **Preview** switch in the designer frame to see the selected test as the physicist sees it
  in the testing dialog, beside the editor.

### Groups

- Each group has a heading with its name and the number of its tests. Click the heading to
  **collapse** the group, and click it again to expand it. The tests of a collapsed group are hidden
  in the list.
- Click **Rename** on a group heading to change its name in place. Type the new name and confirm it,
  or cancel to keep the old name.

### Outline

- Click a test to edit it beside the outline. Groups and their tests are listed in order.
- **Add test** in the outline's head (Ctrl+N) adds a test to the group you are in: a **Blank test**, tests **From a pattern…**, or
  **Duplicate selected test** (Ctrl+D), which copies the selected test.
  **Remove**, under the selected test, deletes it. **New group** and **Rename group** are the two icon buttons above the outline.
- To move a test, drag it onto a new place, inside its section or into another one; a line shows
  where it will land. Or select it and press **Alt+Up** or **Alt+Down** to move it one place.
- The filter box at the top narrows the list to the tests that match what you type.

## Edit Test

Edit Test has three tabs: **Definition**, which holds the test editor, **Walkthrough** and **Preview**
(the test as the physicist will see it). The arrows at the top move to the **Previous Test** or **Next
Test** of the suite, in order. **Back To Tests and Outline** returns to the outline, and a library test has
**Back To Test Library** instead. **Save Test** saves the test.

### Definition

Each group can be collapsed by clicking its heading.

- **Identity**: the test's name, id and kind (numeric, checklist or informational).
- **Inputs**: the readings the tester enters. Press **Ctrl+Shift+I** for a new input. An input can
  take several readings.
- **Calculation**: the formula, shown typeset as you type. A problem in the formula is underlined
  in red; point at it to read the message. Press **Ctrl+Space** in the box to complete a word. The
  **Formula Reference** button opens the formula syntax and the list of functions.
- **Limits**: the pass and fail limits. **Within ± % Of Target** fills both limits at once: enter a
  target and a percentage, and the limits become the target minus and plus that percentage of it.
- **Regulatory limits**: limits a state, a country or another body sets, beside yours. **Add Regulatory
  Limit** adds a row: **Applies in** (a state, a country, or Everywhere), **Authority** (the name the
  verdict prints, filled in from the state), **Minimum** and **Maximum** (formulas, like your limits),
  **Citation**, and **Advisory** for a recommendation such as ACR's. A unit gets only the limits of its
  own state and country (its site's, or its own **Regulated in**). Each result shows **Meets**,
  **Marginal** (within 10 % of the limit) or **Does not meet** for each. A regulatory limit not met fails
  the result, and the result's limits become the stricter ones; an advisory one does not fail it. When
  a limit is not met, is close, or is only advisory, the physicist records a **Physicist's call** on
  the Summary tab (**Safe to use**, **Use with restrictions** or **Remove from service**, with a note)
  before signing. A unit whose site has no state gets only its country's limits, and the testing
  dialog says so.
- **For each**: makes the test repeat for every X-ray detector, transducer or collimator fitted to the unit. The choices are **None**, **Each X-ray detector**, **Each transducer** and **Each collimator**; a suite offers only the kind that fits its modality (detectors for X-ray, transducers for ultrasound, collimators for gamma cameras). When the test runs, the tester gets one row per fitted component, all in the same test, each named after the component and its serial number. A unit with none of that kind fitted gets one row, marked Not performed, with a note such as "No transducers fitted." In the formula, `{probe.…}` (transducer), `{detector.…}` or `{collimator.…}` reads the component's own values, for example `{probe.freqMax}`; type the prefix and a dot to see the list. A test marked for each cannot own an input page; it reads a shared page. The live preview uses sample component values.
- **Live preview**: the test as the tester will see it, with sample readings you type in. Results of
  other tests used in a formula appear in the **other results** table. Enter sample values for the
  unit details the test depends on to check which tests apply.
- **Problems**: the errors and warnings for the test. About 300 ms after you stop typing, Olympus checks
  this test and the tests that read it. The whole suite is checked again when you change screen, save or publish.

Each formula box (Condition, Formula, and the minimum, maximum and pass limits) has an **Edit in a
Larger Window** button beside it. It opens the **Edit Formula** window with the formula in a large
editor, the problems list, and the formula guide on the right, formatted in sections. **Apply** writes your changes back to
the box; **Cancel** (or Esc) discards them.

### Walkthrough

The **Walkthrough** tab of Edit Test holds the instructions the physicist reads while doing
the test. Each group can be collapsed by clicking its heading.

- **Purpose** and **Equipment**: a short text, and a list of the equipment the test needs. Add, remove
  and reorder equipment rows.
- **Steps**: one card for each step. Type the step text in the box. Press **Add Step** to add a card
  at the end, **Duplicate** to copy the selected card, and **Remove** to delete it. Drag a card to
  move it, or select it and press **Alt+Up** or **Alt+Down**.
- **Step picture**: press **Add Picture…** on a card and choose an image file (PNG, JPEG, BMP or WebP,
  up to 20 MB). You can also drop an image file on a card, or copy a picture and press **Ctrl+V** with
  the card selected. A large picture is made smaller automatically. Press **Replace** to change the
  picture, or **Remove Picture** to take it off the step.
- **Caption**: a short line under the picture. The caption box appears when the step has a picture.
- **Notes**: a list of notes that apply to the whole test.
- **Manufacturer notes**: a note for one make, and optionally one model. Choose **All models** or a
  model. The make and model boxes suggest the makes and models of your units, and you can type new ones.
- **Preview**: the step list as the physicist will see it. Choose a unit in the picker to show the
  manufacturer notes that apply to it. Turn on **Fit To Tablet Width** to see the preview at the width
  of a tablet (768 px).

If a picture file is missing from the asset folder, its step shows **Image missing**. Publishing then
stops with an error that names the step and the file, so fix or replace the picture before you publish.

### Undo and redo

- **Ctrl+Z** undoes and **Ctrl+Y** redoes, up to 100 steps back.
- Changes to the same field within one second count as one step, so typing a word is one undo.

### Saving

You do not need to click anything to keep your work. Autosaved changes are not "unsaved" (see
leaving a screen below). The draft is saved:

- when you leave the Test Suites page;
- when you select another suite or version;
- every 2 minutes while there are unsaved changes;
- when you exit Olympus.

If you leave an editing screen (Edit Test, Tests and Outline, Scope, Input Pages, or a library test) with
unsaved edits, Olympus saves them as you leave and says so, for example "Saved Tube output linearity",
with **Undo** for 10 seconds. **Undo** takes the draft back to how it was when you opened the screen
(once you edit the draft again, Undo no longer applies). A library test has no Undo. Only if the save
fails does Olympus ask what to do: **Save** tries again, **Discard** throws the edits away and leaves,
and **Stay** keeps you on the screen. **Ctrl+S** saves at once if you want to be sure. If a save is refused when you leave the page (for example you were signed out), Olympus shows
a message and keeps a copy of the draft in the `Recovery` folder of its data folder; leaving is not blocked.
A saved draft is not live: tests use a suite only after it is published (**Ctrl+P** opens the
**Publish** side sheet).

### Shortcuts

| Key | What it does |
|---|---|
| Ctrl+S | Save the draft now |
| Ctrl+N | Add a new test |
| Ctrl+Shift+I | Add a new input |
| F2 | Rename the selected test |
| Ctrl+D | Duplicate the selected test |
| Ctrl+P | Publish (opens the Publish side sheet beside the draft) |
| F5 | Preview and try the draft |
| Ctrl+Z | Undo |
| Ctrl+Y | Redo |
| Ctrl+Space | Complete a word in a formula box |
| Alt+Up, Alt+Down | Move the selected test up or down |

## Editing in a make or model layer

A layer changes the tests for one make, or one make and model. Open it from **⋯ › Scope** in the designer frame and
the test designer shows the layer: the tests the layer adds or changes are tinted in the Scope tab's list by where they come from (base, make layer or model layer).

- The **layer test** is shown side by side with the **base test** it changes, so you can see
  exactly what differs.
- **Add Test Here** adds a new test in this layer only.
- **Override This Test** makes a copy of the base test that you can change for this layer only.
  The base test is not changed.
- **Remove In This Scope** hides the base test for this layer only.
- **Revert To Base** removes this layer's change to the test, so the base test applies again.

## Suggest From Pattern

Click **Suggest From Pattern** in the test designer to start a new test from one of eight
patterns. Name the test, give its main input, unit, target and limits, and Olympus writes the
formula and limits. You can then change them as for any test.

- **Percent Error Vs Target**: the percent error of a reading against its target, within minus and
  plus a percent.
- **Coefficient Of Variation**: the variation of several readings as a percent, with a maximum.
- **Deviation Vs Target**: the difference from the target, within numeric limits in the result unit.
- **Within ± % Of Target**: the difference from the target, within a percent of the target on each side.
- **Linearity**: the linearity of an output against a setting, from several readings.
- **Interpolated Half-Value**: the half-value layer, interpolated from the thickness and the reading.
- **Checklist**: a checklist test with three placeholder items to rename.
- **Informational**: the average is recorded with no limits; its result is Recorded.

## Input Pages

An input page holds the tables and page cells that a test reads. The physicist types the values
on the input page during a test. Open **⋯ › Input pages** in the designer frame. The screen lists
each page, its owner or **Shared**, the tests that read it, and a count of its tables and page cells.

### Add a page

1. Open **⋯ › Input pages**.
2. Click **Add Input Page**. The new page is shared.
3. Click **Edit Page** to edit the page. Type the page name in **Page name**. **Back To Tests and Outline** returns to the outline.

### Tables and page cells

- **Add Table** adds a fixed table. Give it a **Table label**, then add its columns. Its rows are
  the **Row labels** you name.
- **Add Open Table** adds an open table. It has **Start rows** and **Max rows**. The physicist adds
  rows while testing.
- **Add Reading Cell** and **Add Calculated Cell** add a single value outside a table.
- Use the **Remove** buttons to delete a table, a column, a row, a cell or an item.

### Column kinds

- **Reading**: a number the physicist types. Use **Add Reading Column**. Set **Decimals** and the unit.
- **Choice**: one item from a list. Use **Add Choice Column**, then **Add Item** for each item.
  Set **Defaults (one per row)** if a row starts with an item.
- **Text**: free text of up to 1,000 characters. Use **Add Text Column**.
- **Calculated**: a formula over the cells of the same row. Use **Add Calculated Column**. Its value
  updates as the physicist types.
- **Yes / No**: a calculated column whose whole formula is a comparison. It shows **Yes** or **No**.
  No other formula can read it.

Choice and text columns are in tables only. Page cells are reading or calculated.

### Row statistics

On a reading column, tick **Statistics (mean, SD, min, max)**. A calculated column can then use
row statistics such as `{row.mean}`. Row statistics are used in a calculated column only.

### Rows and maxRows

- A fixed table always has the same rows. Its rows do not change while testing.
- An open table shows its **Start rows** at first. It adds one row each time the physicist enters
  a value on a new row. **Max rows** is the most rows the table can hold.

### Shared and owned pages

- A **shared** page belongs to no test. Any test can read it.
- An **owned** page belongs to one test. It is removed when that test is removed.
- Click **Make Shared** to make an owned page shared.
- Click **Make Owned By…** and choose a test. Olympus allows it only when that test is the one
  test that reads the page. Otherwise it refuses.
- A page that only one test reads gives warning W511. Make it that test's own page.
- A change to shared or owned status applies to sessions made under later versions.
  Sessions already made keep their form.

### Applies when (live)

In the test editor, the **Identity** group has **Applies when (live)**. Type a condition over
choice cells, for example `{data.<page>.<table>.<column>.1} = "None"`. The physicist sees the
test as **Not performed** when the condition is false. The static **when** is separate. It removes
the test when a session starts.

### Layers

- In an override layer, **Make Shared** and **Make Owned By...** are disabled.
- A layer can change a page's tables and columns, or add or remove a page.
- Click **Revert To Base** to remove the layer's change. The base page applies again.
  **Revert Table To Base** does the same for one table.

### Problems strip

The **Problems** strip lists the errors and warnings of the page. It refreshes about 300 ms after
you stop typing. Publishing stops on an error. Fix each error, then publish again.

## Test Library

The **Test Library** is a practice-wide collection of single tests, kept apart from any suite. It
is the **Test Library** tab of the Test Suites page.

- **Save To Library** saves a copy of a test from your draft into the library.
- **Add To Suite…** copies a library test into the draft you have open, with its own id.
- **Edit Test** opens a library test on the Edit Test screen, with **Back To Test Library** to return.
  **Save Test** saves the change to the library entry, not to any suite that holds a copy.
- Copies are independent. Changing a copy does not change the library entry or the copies in other
  suites, and deleting a library entry does not remove copies already in suites.
- Changes to the library are not recorded in the audit trail.

## Try Draft On Unit…

Use this to run a draft on a real unit before you publish it. With a draft open, click
**Try Draft On Unit…** (on the Preview screen, or **⋯ › Try draft on unit…** in the designer
frame). A side sheet opens beside the draft with the units of the suite's modality, recently tested
units first. Search by site, make, model or serial number, or pick one site with the **Site** chip
(the line under the search says which sites are shown). Choose the unit and click **Start trial run**:
the testing dialog opens on the draft as a **Trial run**. Its title reads "Trial run: nothing is saved".

A trial run writes nothing. No test session is saved and nothing is exported. Close the dialog
when you are done and the draft is as it was.

## Releases tab

1. **Publish a release.** Create a release from the published suite versions with **New Draft**, then click
   **Publish Release**. A published release can no longer be changed.
2. **Give one make its own report template.** In a draft release, under a modality's report template, click
   **Add Make Template**, type or pick the make (for example GE) and choose its template. Units of that make
   get it for their test reports; every other make gets the modality's report template. A make matches by
   brand, so GE also covers GE HealthCare and GE Medical Systems. Publishing checks that the template fits
   the suite with that make's tests. Remove one with the bin button.
3. **Set as practice default.** Select a published release and click **Practice Default**.
   Every user without a release pin uses it for new test sessions. Sessions already started keep
   the release they were started on.
4. **Retire.** Select a release and click **Retire Release**, then confirm.
5. **Export Release.** Select a published release and click **Export…**. Choose a file name;
   Olympus writes a `*.olympus-release.zip` release bundle holding the suite versions and template
   versions of the release.
6. **Import Release.** Click **Import…** and choose a release bundle. Its suite and template
   files come in as drafts, and Olympus lists what still has to be published. After publishing
   them, click **Check Again**, then **Create Release From Bundle** to make a draft release from
   the published versions.

## Pinning a user to a release

To give one user a different release from the practice default:

1. Go to **Administration**, open the **Accounts** tab, and open the user.
2. Under **TEST SUITE RELEASE**, choose a published release. Choose **None** to follow the practice
   default again.
3. Save. The pinned user tests with that release's suites from then on.

## For physicists

Physicists do not manage suites or releases; these pages are for administrators. Physicists see the
results of the suites and releases they are given, and the following pages describe what they see:

- [View a unit's test suite](equipment-manager.md#view-a-units-test-suite) shows the suite a unit gets
  for your account.
- [Calculations in the walkthrough](equipment-manager.md#calculations-in-the-walkthrough) shows the
  formula and limits of each test in the testing dialog.
- [What changed in your tests](equipment-manager.md#what-changed-in-your-tests) explains the window you
  see after a release change.

A **release** is the set of test versions your tests run on, one per modality. The **practice default
release** applies to everyone, unless an administrator has pinned you to another release. When the
default changes, the tests you start afterwards use the new versions. Tests you have already started
keep the release they began on. The first time you sign in after a change, Olympus shows what changed
in each modality you have units for, once.

Walkthrough steps can show a picture. In the testing dialog's **Testing Walkthrough** tab, and in
**View Suite**, each step shows its picture and caption. Click a picture to open it full size.

### Entering results on input pages

In the testing dialog, input pages are on the **Data Entry** tab (the first tab on the **Tests** tab), never on a test
card. Each table says which tests use it (**Used by:**). A test card shows the values it reads under **Readings used**;
click **Edit in Data Entry** to go to the table. **Side by side** shows Data Entry and a section's test cards together.

- **Type into a cell.** Click a reading cell and type the number. Tab moves to the next cell.
  Shift+Tab moves back. Enter moves down one cell, and Shift+Enter moves up one cell.
- **Keys.** Ctrl+Enter moves to the next new row of an open table. Delete clears a cell.
  Ctrl+Delete clears the row. Ctrl+Z undoes the last paste or import.
- **Paste from Excel.** Copy the block in Excel. Click the first target cell, then press Ctrl+V.
  The block fills right and down. A header row is dropped. Cells that do not fit are dropped and
  counted in a message.
- **Choice picker.** Click a choice cell to open the picker. Or type the first letters of an item.
- **Rows added while testing.** An open table adds a row when a value goes on a new row.
  A cleared row in the middle stays empty.
- **Calculated cells** update as you type. Do not type into them.
- **Fill From Previous and retest** keep the page data. A fixed row is copied only when its
  label is the same as before.
- **Import Meter File…** fills one table from a meter file. Map each file column in the preview.
  Cells that already hold a value stay unticked, so they do not change until you tick them.
  **Select All** and **Select None** tick every cell. Click **Apply** to change the ticked cells,
  or **Cancel** to change nothing. One Ctrl+Z undoes the whole import.
- **Not performed.** A test whose **Applies when** condition is false shows **Not performed**, with
  the reason. Its page stays on the Data Entry tab and can be edited. A page owned by a test you mark
  Not performed yourself stays there, locked.
- **Shared page conflict.** If two sessions changed the same shared page, the **Resolve the page
  conflict** screen opens. Click **Keep This** to keep this session's values, or **Keep Other** to
  use the other values.

**Export CSV…** on a table writes that one table to one CSV file, as it is shown on screen. The
export has the displayed rows and the page values only. **Export Input Pages…** on the session
writes every table of every input page to one folder, with one file for each table. If files
already exist in the folder, Olympus asks once: click **Replace All**, **Keep Both** or **Cancel**.
Cancel writes no file.

## Messages you may see

- "Published ... It can no longer be changed." The version or release is locked.
- "Delete this draft? It cannot be recovered." Deleting a draft is permanent.
- "Nothing was imported." The file had problems; see the list it shows.
- "The draft could not be saved." Check the message on screen, then try again.

Physicist messages on input pages:

- "Room temperature" is empty. The test is Incomplete until the cell has a value.
- Row 3 of "Exposures": "Exposure 2" is empty.
- No rows entered in "Exposures".
- Row 3 of "Exposures" has no readings entered.
- "Error", row 2, couldn't be calculated: Division by zero.
- "Filter", row 2, is not chosen.
- Not applicable: "Filter" is "None". The test is Not performed.
- "Text is limited to 1,000 characters."
- "2 cells weren't in the list." A pasted choice value did not match an item.
- "2 rows weren't copied: their labels changed."

Admin messages on input pages (Problems strip and Publish):

- Unknown page item {data.kvpRun.exposure.kv1} — did you mean exposures?
- {row.mean} can only be used in a calculated column.
- "Notes" is a text column and can't be used in a formula.
- "Matches" is a yes/no column and can't be used in a formula.
- 'kvpRun' belongs to 'kvpAccuracy'; 'hvl' can't read it.
- Page 'kvpRun' belongs to 'hvl', which isn't in this suite. Publishing stops.
- Page 'kvpRun' isn't read by any formula. This is a warning.
- Page 'shared1' is read by only one test; make it that test's own page? This is a warning.
- Choice column "Filter" lost the item "Al" that the published version has. This is a warning.
