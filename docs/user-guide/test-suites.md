# Test suites

**Who sees it:** Administrator only. A test suite holds the tests for one unit modality. A
**release** bundles one published suite version per modality, and each user's test sessions run
on a release: the **practice default** release, unless the user has a **release pin**. Words
follow the [glossary](../../glossary.md).

Open **Test Suites** from the button at the foot of the sidebar. The page has two tabs: **Suites**
and **Releases**.

## Seed banner and Try Again

The first start-up after the upgrade imports the existing test protocols as version 1 of each
suite and creates the **Imported protocols** release. If that could not finish, Admin shows a
banner that starts with "The test suites could not be set up". Read the message, fix its cause
(the message names it), and click **Try Again**. The banner goes when the set-up succeeds.

If the banner says the upgrade is postponed because the backup could not be taken, the upgrade
has changed nothing yet. Fix the cause in the message, then click **Try Again**.

## Suites tab

Choose a suite on the left. Its versions list shows each version as Draft, Published or Retired.

1. **New draft.** Select a version and click **New Draft**. A suite has at most one draft. If one
   exists, the message says so; delete it with **Delete Draft** first (this cannot be undone).
2. **Edit tests.** In the draft editor, click **Add Test**, then edit its id, kind, inputs, formula
   and limits. Use **Move Up**, **Move Down** and **Remove** to order and clean up the tests. Set
   the equipment and general notes, and click **Save Draft**. The **Problems** list shows what
   stops publishing (errors) and what to check (warnings).
3. **Override layers.** A layer changes the tests for one make, or one make and model, without
   copying the suite. It can add, replace, remove or patch a test. The base tests stay as they are.
4. **Publish.** Click **Publish** to open **Publish Suite Version**.
   - **Errors** (under "fix these before publishing") block publishing. Fix them in the draft.
   - **Warnings** must each be acknowledged before publishing.
   - Enter a **Change note**. The dialog lists the changes since the last published version.
   - A published version can no longer be changed. Publishing gives it the next version number.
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

## Releases tab

1. **Publish a release.** Create a release from the published suite versions, then click
   **Publish Release**. A published release can no longer be changed.
2. **Set as practice default.** Select a published release and click **Set As Practice Default**.
   Every user without a release pin uses it for new test sessions. Sessions already started keep
   the release they were started on.
3. **Retire.** Select a release and click **Retire Release**, then confirm.

## Pinning a user to a release

To give one user a different release from the practice default:

1. Go to **Admin**, open **Users**, and open the user.
2. Under **TEST SUITE RELEASE**, choose a published release. Choose **None** to follow the practice
   default again.
3. Save. The pinned user tests with that release's suites from then on.

## Messages you may see

- "Published ... It can no longer be changed." The version or release is locked.
- "Delete this draft? It cannot be recovered." Deleting a draft is permanent.
- "Nothing was imported." The file had problems; see the list it shows.
- "The draft could not be saved." Check the message beside **Save Draft**, then try again.
