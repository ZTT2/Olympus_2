# Test suites

**Who sees it:** Administrator only. A test suite holds the tests for one unit modality. A
**release** bundles one published suite version per modality, and each user's test sessions run
on a release: the **practice default** release, unless the user has a **release pin**. Words
follow the [glossary](../../glossary.md).

Open **Test Suites** from the button at the foot of the sidebar. The page has three tabs: **Suites**,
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

- **Suite list.** Choose a suite on the left. Click **Open**: a suite with a draft opens its **suite
  home**; any other suite opens its **Versions** screen.
- **Versions.** Each version is listed as Draft, Published or Retired.
- **Suite home.** One card for each part of the draft: **Tests and Outline**, **Input Pages**,
  **Scope**, **Preview and Try**, **Problems** and **Publish**. The Input Pages card is greyed out
  with "Coming with input pages" until input pages are available.

1. **New draft.** On the Versions screen, select a version and click **New Draft**. A suite has at
   most one draft. If one exists, the message says so; delete it with **Delete Draft** first (this
   cannot be undone).
2. **Edit tests.** Open the **Tests and Outline** card (see [Tests and Outline](#tests-and-outline)
   below). Set the equipment and general notes in the suite header. The **Problems** card shows how
   many errors and warnings the draft has. Errors stop publishing; warnings are worth checking. The
   full list is on the **Publish** screen.
3. **Override layers.** A layer changes the tests for one make, or one make and model, without
   copying the suite. It can add, replace, remove or patch a test. The base tests stay as they are.
4. **Publish.** Click the **Publish** card to open the **Publish** screen. It lists the draft's
   problems.
   - **Errors** (under "fix these before publishing") block publishing. Fix them in the draft.
   - **Warnings** must each be acknowledged before publishing.
   - Enter a **Change note**. The dialog lists the changes since the last published version.
   - A published version can no longer be changed. Publishing gives it the next version number.
   - After publishing, the screen stays open. Click **Add To Release…** to add the new version to a release, or **Close** to finish.
5. **Retire.** Select a published version and click **Retire**, then confirm. The version stays
   readable for test sessions already on it, is never offered for new releases, and cannot be
   un-retired. It is refused while a published release includes it.
6. **Export.** Select a version and click **Export**. Choose a file name; Olympus writes the version
   as a `.olympus-suite.json` file.
7. **Import.** Click **Import** and choose a suite file. It becomes the suite's draft. If a draft
   exists, Olympus asks before replacing it. A file that cannot be read lists its problems, and
   nothing is imported.
8. **Compare.** Select a version, choose another in **Compare with**, and the differences between
   the two are shown.

## Tests and Outline

The **Tests and Outline** screen lists the groups of the draft and the tests in each group. Click a
test, or select it and click **Edit Test**, to open it on the Edit Test screen.

### Groups

- Each group has a heading with its name and the number of its tests. Click the heading to
  **collapse** the group, and click it again to expand it. The tests of a collapsed group are hidden
  in the list.
- Click **Rename** on a group heading to change its name in place. Type the new name and confirm it,
  or cancel to keep the old name.

### Outline

- Click a test to open it on the Edit Test screen. Groups and their tests are listed in order.
- **Add Test** adds a test to the group you are in. **Duplicate** copies the selected test.
  **Remove** deletes it.
- To move a test, drag it onto a new place, inside its section or into another one; a line shows
  where it will land. Or select it and press **Alt+Up** or **Alt+Down** to move it one place.
- The filter box at the top narrows the list to the tests that match what you type.

## Edit Test

Edit Test has two tabs: **Definition**, which holds the test editor, and **Walkthrough**. The arrows
at the top move to the **Previous Test** or **Next Test** of the suite, in order. **Preview This
Test** opens the Preview screen for this test. **Back To Suite** returns to the suite home, and a
library test has **Back To Test Library** instead. **Save Test** saves the test.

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
- **Live preview**: the test as the tester will see it, with sample readings you type in. Results of
  other tests used in a formula appear in the **other results** table. Enter sample values for the
  unit details the test depends on to check which tests apply.
- **Problems**: the errors and warnings for the test. They are checked again about 300 ms after you
  stop typing.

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

You do not need to click anything to keep your work. Autosaved changes are not "unsaved" (see the
leave check below). The draft is saved:

- when you leave the Test Suites page;
- when you select another suite or version;
- every 2 minutes while there are unsaved changes;
- when you exit Olympus.

If you leave an editing screen (Edit Test, or a library test) with unsaved edits, Olympus asks what to
do. **Save** saves the edits and leaves. **Discard** throws the edits away and leaves. **Stay** keeps
you on the screen. **Ctrl+S** saves at once if you want to be sure. If a save is refused when you leave the page (for example you were signed out), Olympus shows
a message and keeps a copy of the draft in the `Recovery` folder of its data folder; leaving is not blocked.
A saved draft is not live: tests use a suite only after it is published (**Ctrl+P** opens the
**Publish** screen).

### Shortcuts

| Key | What it does |
|---|---|
| Ctrl+S | Save the draft now |
| Ctrl+N | Add a new test |
| Ctrl+Shift+I | Add a new input |
| F2 | Rename the selected test |
| Ctrl+D | Duplicate the selected test |
| Ctrl+P | Publish (opens the Publish screen) |
| Ctrl+Z | Undo |
| Ctrl+Y | Redo |
| Ctrl+Space | Complete a word in a formula box |
| Alt+Up, Alt+Down | Move the selected test up or down |

## Editing in a make or model layer

A layer changes the tests for one make, or one make and model. Open it from the **Scope** card and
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

## Try This Draft On Unit…

Use this to run a draft on a real unit before you publish it. With a draft open, click
**Try This Draft On Unit…**, choose the unit, and the testing dialog opens on the draft as a
**Trial run**. Its title reads "Trial run: nothing is saved".

A trial run writes nothing. No test session is saved and nothing is exported. Close the dialog
when you are done and the draft is as it was.

## Releases tab

1. **Publish a release.** Create a release from the published suite versions, then click
   **Publish Release**. A published release can no longer be changed.
2. **Set as practice default.** Select a published release and click **Set As Practice Default**.
   Every user without a release pin uses it for new test sessions. Sessions already started keep
   the release they were started on.
3. **Retire.** Select a release and click **Retire Release**, then confirm.
4. **Export Release.** Select a published release and click **Export Release**. Choose a file name;
   Olympus writes a `*.olympus-release.zip` release bundle holding the suite versions and template
   versions of the release.
5. **Import Release.** Click **Import Release** and choose a release bundle. Its suite and template
   files come in as drafts, and Olympus lists what still has to be published. After publishing
   them, click **Check Again**, then **Create Release From Bundle** to make a draft release from
   the published versions.

## Pinning a user to a release

To give one user a different release from the practice default:

1. Go to **Admin**, open **Users**, and open the user.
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

## Messages you may see

- "Published ... It can no longer be changed." The version or release is locked.
- "Delete this draft? It cannot be recovered." Deleting a draft is permanent.
- "Nothing was imported." The file had problems; see the list it shows.
- "The draft could not be saved." Check the message on screen, then try again.
