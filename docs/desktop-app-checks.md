# Checking work in the running app — Desktop only

Read this only when `CLAUDE.md` §5 sends you here: you are about to run the dev build to
check behaviour the tests can't reach. The rules on when to run the app, how to launch it
and the standing sign-in permission are in `CLAUDE.md` §5; this file holds the detail.

## Getting Olympus in front

- Launch from Rider's Run button (just left of the bug icon, top right). The computer-use
  `open_application` call can start a second copy of Olympus, so don't use it on Olympus.
- If an access approval leaves the desktop in front of Olympus, stop and re-run from Rider.
- If PowerToys Command Palette, Notepad or the desktop sits in front: click into Olympus,
  or call `open_application` on Rider.
- Close the app when the check is done, so the next command-line build isn't locked.

## Test accounts

Dev database, no forced password change; the shared password is in the working notes
(`claude/olympus-working-notes.md`, not in this repo).

| Username | Access |
|---|---|
| `test.physicist` | Physicist |
| `client.provtest` | Prov Test |
| `client.pic` | Providence Imaging Center |
| `client.both` | both sites |
| `client.none` | no sites |

## Demonstration data

Admin › Demonstration Data adds five made-up facilities (with photos) and about 206 DEMO-
units of every modality (with photos), linked to reference models, with about 410 tests on
the practice suites (about 8 % with a failing result, a few still in progress, most signed),
plus test equipment, follow-ups, QC, dosimetry, contacts, calendar tasks, shielding designs
and verifications. It takes about 10 s plus the image series. Remove deletes exactly those
(and the facilities once they are empty). A new database has no test suites (D380), so its demonstration
units get no tests until suites are released. An installation that has the older demonstration
data (units at Prov Test) should Remove it first, then Add again.

## Input pages

Only an agent in a Claude Desktop session with Rider can run this. Codex or any agent without Rider cannot. ADD-006 stays fixed until it is done; only the user sets verified.

Before you start:

1. Launch the dev build from Rider's Run button only (CLAUDE.md §5).
2. Sign in as `Admin`. This uses the standing permission of CLAUDE.md §5. Find the password on the credentials line of the working notes (`claude/olympus-working-notes.md`, not in this repo). Do not read the whole file. If you cannot reach the notes, ask the user to sign in.
3. If "Choose a new password" appears, click **Back**. Do not set a new password.

### 1. Designer

1. Click **Test Suites**. Open a suite and its draft.
2. On the suite home, check that the **Input Pages** card is on. Its text is not "Coming with input pages".
3. Click **Open** on the card, then **Add Input Page**. Name it "kVp accuracy run", id `kvpRun`.
4. Add a fixed table "Exposures" with five row labels (60, 70, 80, 100, 120 kVp).
5. Add a reading column "Set kVp" and three reading columns "Measured 1" to "Measured 3". Add a calculated column "Mean" with `mean({row.…})`.
6. Add a choice column "Filter" with items "None" and "Cu 0.1 mm". Add a calculated yes/no column "Within 5 %".
7. Expected: the **Live preview** shows the same table. The **Problems** strip is empty.
8. Break a formula on purpose. Expected: an F-code appears in the **Problems** strip within a second. Fix the formula.
9. Click **Make Owned By...** on a page that two tests read. Expected: the F221 message, and no change.
10. Expected: in one test's **Edit Test** screen, the Input Page panel shows the page read-only with **Edit in Input Pages**.
11. In that test, set **Applies when (live)** to `{data.kvpRun.exposures.filter.1} = "None"`. Type a number to see F225.
12. Click **Publish**. Expected: the suite publishes. No S425 error appears.

### 2. Entry

1. Start a test on a unit that has the published suite.
2. Press **Tab** and **Enter**. Expected: the cursor moves as in E§5.2.
3. Type "Cu" in the **Filter** cell. Expected: the choice picker selects "Cu 0.1 mm".
4. Set **Applies when (live)** to false, or to a value that gives false. Expected: the test shows **Not performed**.

### 3. Paste

1. In Excel, copy a 5 x 3 block of numbers.
2. In the page, click the first cell of **Measured 1**. Press **Ctrl+V**.
3. Expected: the block fills 5 rows x 3 columns. **Mean** and **Within 5 %** update.
4. Press **Ctrl+Z**. Expected: the paste is undone and the cells are empty again.

### 4. Meter import

Use the two sample files of the P4 check. The first is `C:\Temp\kvp-test.csv`. The second is the suite JSON with one input page and a fixed table.

1. In the testing dialog, find the table. Type `65` into row T1 `kVp`.
2. Click **Import Meter File…** and choose `C:\Temp\kvp-test.csv`.
3. Expected: the **Import Meter File** preview maps Technique to row label, kVp to kVp and Exposure to Exposure. It warns once about `abc` (line 5).
4. Expected: the list shows T1 kVp, old `65`, new `70`, unticked.
5. Click **Apply** with nothing ticked. Expected: T1 stays `65`. T2 gets 80 and 2.5.
6. Press **Ctrl+Z**. Expected: T1 shows only `65`.
7. Import again. Click **Select All**, then **Apply**. Expected: T1 kVp becomes 70.
8. Import again. Click **Cancel**. Expected: nothing changes.

### 5. Report

1. Click **Save Test** to save the session.
2. Make a report with the **Standard** template.
3. Expected: the page prints under its test as a table.
4. Expected: a table with 9 columns splits into two groups. Each group repeats the row label.
5. Expected: a session without pages prints as before.

### 6. CSV export

1. Open a session with an open table. Type `1.5` in a reading cell in row 1. Type `a,"b"` in a text cell.
2. Click **Export CSV…** in the table header. Save to `C:\Temp\t1.csv`.
3. Open the file in Notepad. Expected: one header row. `1.5` uses a point. The text is in quotes with a doubled quote. Only displayed rows appear. Yes/no columns show Yes or No.
4. Type `=1+1` in a text cell and `-2.1` in a reading cell. Export again.
5. Expected in Notepad: the text is `'=1+1`. The number is `-2.1`. The file starts with a BOM.
6. Click **Export Input Pages…** in the session. Choose an empty folder.
7. Expected: one file per table named `<test id>-<page>-<table>.csv`, and one `<test id>-<page>-cells.csv`.
8. Click **Export Input Pages…** again. Choose the same folder. Expected: the existing-files dialog shows **Replace All**, **Keep Both** and **Cancel**.
9. Click **Cancel**. Expected: no file is written. Repeat and click **Keep Both**. Expected: `-2` copies appear. Repeat and click **Replace All**. Expected: files are overwritten.

### End

1. Close Olympus.
2. Run `grep "\[ERROR\]"` on today's file `Olympus2\Logs\olympus-yyyy-MM-dd.log` (CLAUDE.md §6). Expected: no new `[ERROR]` lines.
