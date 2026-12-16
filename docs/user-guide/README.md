# Olympus user guide

How to use each page of Olympus. One guide per sidebar page; each says what the page is for, who
can see it, the main tasks step by step, and the messages you may meet. Words follow the
[glossary](../../glossary.md): on screen a test session is called a **test**.

## Sign in and out

1. Start Olympus. Enter your **Username** and **Password** and click **Sign In** (or press Enter;
   Esc exits). On a computer that has joined a sync service, a password this computer does not accept is
   checked with the sync service; if it is right, it is stored here and works offline from then on (see
   [Multi-user sync](multi-user-sync.md)). While Olympus checks, the button reads **Signing in…**, and
   **Checking with the sync service…** while the sync service is asked; if it has not answered after 10 seconds,
   **Cancel** (in place of **Exit**) stops waiting. The last username signed in on this
   computer is filled in ("Remembered on this computer.") and the cursor starts in **Password**; **Not you?**
   forgets it. A sign-in that fails says why under **Password** ("Incorrect username or password") and the
   message stays until you type. **Caps Lock is on** shows under the password while Caps Lock is on.
2. If your account must change its password, the screen asks you to **Choose a new password**:
   enter **New password** and **Confirm new password** and click **Save and Sign In**. The password
   needs at least 5 characters, no spaces at the start or end, and must differ from the current one.
   **Back** returns to the sign-in step without changing anything.
3. To sign out, open the account menu at the bottom of the sidebar (it shows your name and role) and
   choose **Sign out** (Ctrl+Shift+Q). The same menu has **Settings** (Ctrl+,), **Administration** (administrators
   only), **User Guide** (F1), **Keyboard Shortcuts** (Ctrl+/) and **Exit Olympus…**.
4. To close Olympus, choose **Exit Olympus…** or close the window (the X button or Alt+F4). Olympus asks
   "Exit Olympus?" and closes only when you click **Exit Olympus**. **Cancel** or Esc keeps it open. On the
   sign-in screen, **Exit** (or Esc) asks "Exiting Application".

Administrators and physicists start on the [Dashboard](dashboard.md); client accounts start on the
[Client Report Viewer](client-report-viewer.md). The header search box ("Search sites, units, tests,
actions… (Ctrl+K)") finds sites, units and tests in the sites you can see. Below them, under
**Actions**, it lists what you can do from there:

- **Go to** any page you can open, for example type "dosim" for **Go to Dosimetry**.
- **Add Site**, **New task** and **Sign out** (clients get the pages and Sign out only).
- For a site you typed: **Plan Visit at …**, **Start survey at …** (both open Start Visit in the Site Workspace, see [Visit a site](site-workspace.md#visit-a-site)) and **Open … in Site Workspace**.
- For a unit you typed (a serial number, room or model): **New Test for …** (opens the unit's Test
  Results tab and starts a test) and **Open … in Equipment Manager**.

Up and Down move through the list, Enter runs the highlighted row, Esc closes it.

The search starts when you pause typing. Sites, units, tests and actions show first; **Searching documents…**
shows at the foot of the list until the Documents group arrives. Click in the empty box to see **Recent**: the
last five sites, units and tests you opened on this computer.

## Where you are, your sites and status

The header reads left to right: where you are, the search box, then the status of the computer.

- **Where you are**: the page name. In the Site Workspace it is a trail, for example "Site Workspace / Cedar
  Ridge Imaging / CT 2": click **Site Workspace** for the site cards, or the site to open the site.
- **Status**, always in this order: the simulation jobs (while a simulation runs), the sync status (on a
  computer that syncs: "Synced 10:42", "Offline", "Sync problem", with the number of conflicts) and the bell.
  The bell's count is read when you sign in, when you open the bell, every 5 minutes, after each sync run and
  a few seconds after you save a change.
- Click the sync status for **Sync Now** and your sync conflicts. Each conflict has its actions in place:
  **Keep** (take it off the list; the record stays as it is here), **Use This Version…** for a lost change
  (asks first), **Rename** for a duplicate site or unit (type the new name above it) and **Open in Site
  Workspace** for a site or unit. **All conflicts and devices** opens Multi-user Sync (Administration for
  administrators, Settings for everyone else).

Under **Site Workspace** in the sidebar, the site switcher shows the site you last opened there. Click it, or
press **Ctrl+Shift+S**, for your five most recent sites and the sites and units you pinned; each opens in the
Site Workspace. A pinned unit shows its status as a pill (Overdue, Due in 30 days, Current…), read when the
switcher opens. The pin button beside a recent site pins it or takes the pin away. **All sites…** opens the
site cards. Recent places and pins are kept for your account on this computer.

When nothing has been used for a while, Olympus locks (the time is set in Administration). A minute before,
a bar says "Olympus locks in 60 s because nothing has been used for 14 minutes": any key or click, or **Stay
Signed In**, keeps it unlocked. The lock card lists what is kept while locked (the open page, running
simulations, sync), so whoever chooses **Sign Out Instead** sees what it costs first.

## Help and keyboard shortcuts

Press **F1** on any page to open that page's guide inside Olympus (in the testing dialog, F1 opens the section about
testing). Press **Ctrl+/** for the list of every keyboard shortcut, grouped by where it works. Both are also in the
account menu: **User Guide** and **Keyboard Shortcuts**.

Press **Ctrl+Space** or **Ctrl+Shift+P** to open the command bar, and type what to do: "open settings", "sign out",
"dark". You can leave letters out ("opset"). **Up** and **Down** choose a row, **Enter** runs it, and **Esc** or a click
outside closes the bar. With nothing typed, the commands you used last come first. The bar runs commands only; to find a
site, unit or test, use the search box (**Ctrl+K**). On a Mac use **Cmd+Space** or **Cmd+Shift+P** (macOS normally keeps
Cmd+Space for Spotlight). In a formula box, on a board card and in the testing dialog Ctrl+Space keeps its own job:
use Ctrl+Shift+P there. The bar does not open over a dialog or in a page you popped out.

The keys mean the same on every page: **Ctrl+N** adds (the page's main create), **Ctrl+Shift+N** is the page's second
add where it has one, **F2** edits, **Delete** deletes, **Enter** opens, **F5** reloads and **Ctrl+F** goes to the
filter box. On one page a key has one meaning only. **Ctrl+W** closes the record tab on screen, or a page you popped out into its own window.

| Message | What to do |
|---|---|
| The new passwords don't match. | Type the same new password in both boxes. |
| The new password could not be saved. Please try again. | Try again; if it repeats, ask an administrator. |

## Keys and filters in lists

The lists on the Equipment Manager, Shielding, Dosimetry, Test Equipment, Daily QC, Resources and
Follow-ups pages share the same keys. They act on the list you last clicked in, and only where the
matching toolbar button is available to you:

| Key | What it does |
|---|---|
| Ctrl+N | Add (the **Add** or **+** button) |
| F2 | Edit the selected row |
| Delete | Delete the selected row (you are asked to confirm) |
| F5 | Reload the list |
| Enter, or a double-click on a row | Open the row: edit it, or view it where the row is a report or resource |
| Ctrl+F | Go to the list's filter box |

Type in a filter box to narrow a list; the placeholder names what it searches. If nothing matches,
the list says so and offers **Clear Filter**. Drag the edge of a column header to change a column's
width, and click a header to sort by it.

## Pages

| Sidebar page | Guide | Who sees it |
|---|---|---|
| Dashboard | [dashboard.md](dashboard.md) — counts, due dates, calibrations, QC and the schedule | Administrator, Physicist |
| Equipment Manager | [equipment-manager.md](equipment-manager.md) — sites, units, tests, reports, images, site visits | Administrator, Physicist |
| Site Workspace | [site-workspace.md](site-workspace.md) — everything stored about one site or unit, read-mostly | Administrator, Physicist |
| Shielding | [shielding.md](shielding.md) — shielding designs and shielding verifications | Administrator, Physicist |
| QC | [daily-qc.md](daily-qc.md) — daily and weekly QC checks | Administrator, Physicist |
| Follow-ups | [follow-ups.md](follow-ups.md) — failed results and barriers until resolved | Administrator, Physicist |
| Site Groups | [health-systems.md](health-systems.md) — health systems, regions and other groups of sites, with their compliance | Administrator, Physicist |
| Agreements | [agreements.md](agreements.md) — what each client pays for, quotes, invoices, visit expenses and the capital plan | Administrator, Physicist (prices only when allowed) |
| Boards | [boards.md](boards.md) — task boards, My tasks, the unit pipeline and the archive | Administrator, Physicist |
| Dosimetry | [dosimetry.md](dosimetry.md) — patient dose reports | Administrator, Physicist |
| DICOM Viewer | [dicom-viewer.md](dicom-viewer.md) — view, measure and save image series | Administrator, Physicist |
| Simulation | [simulation.md](simulation.md) — simulate CT studies of synthetic phantoms and check them against ground truth | Administrator, Physicist |
| Sim Med | [sim-med.md](sim-med.md) — run a patient monitor on a second screen for teaching | Administrator, Physicist |
| CBT | [cbt.md](cbt.md) — the Medical and Physics training library: sections, text, videos, pictures, files and links | Administrator, Physicist, Trainee (read-only) |
| Compliance | [compliance.md](compliance.md) - credentials, aprons, notices, badge doses, training, inspections, standards and skills | Administrator, Physicist (trainee: Logbook) |
| Test Equipment | [test-equipment.md](test-equipment.md) — instruments, calibrations, check sources | Administrator, Physicist |
| Resources | [resources.md](resources.md) — reference models and resources | Administrator, Physicist |
| Client Dashboard | [client-dashboard.md](client-dashboard.md) - what is overdue, booked and waiting on your site | Everyone (clients: assigned sites only) |
| Client Report Viewer | [client-report-viewer.md](client-report-viewer.md) — read-only view of sites and units | Everyone (clients: assigned sites only) |
| Test Suites | [test-suites.md](test-suites.md) — suites, drafts, the test designer, walkthroughs, the test library, trial runs, releases (export and import as release bundles) and pinning users to a release | Administrator |
| Report Templates | [report-templates.md](report-templates.md) — the report designer: building, previewing and publishing test report templates, page markers, exporting and importing template files | Administrator |
| Settings | [settings.md](settings.md) — mode, colours, style, density, text size, own profile and password | Everyone |
| Admin | [admin.md](admin.md) — accounts, backups, test intervals, audit trail, demonstration data | Administrator |
| Multi-user Sync | [multi-user-sync.md](multi-user-sync.md) — share records between computers: connect, first sync, status, conflicts, devices | Administrator, Physicist |

The sidebar's groups are WORK (Dashboard, Boards, Site Workspace and its site switcher), ACROSS ALL SITES
(Equipment Manager, QC, Follow-ups, Test Equipment, Shielding, Dosimetry), PHYSICS TOOLS (DICOM Viewer,
Resources, and for administrators Test Suites and Report Templates), EDUCATION AND TRAINING and CLIENT
APPLICATIONS (Client Dashboard, Client Report Viewer). Settings,
Administration, Sign out and Exit Olympus… are in the account menu. Client accounts can't change anything.
If a page has unsaved work (for example a shielding design open in its editor), choosing another page asks
whether to save, discard or stay.

---

Guides were written from the code on 8 November 2026. When a page changes, update its guide in the
same change.
