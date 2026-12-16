# Client Dashboard

The Client Dashboard shows your site's staff, at a glance, what is overdue, what is booked and what your medical physicist is waiting for from you. Client accounts start on this page.

## Who can see it
- Everyone. Client accounts see only the sites assigned to them ("Sites this client can view" in the [Admin](admin.md) page).
- Administrators and physicists see every site. To see the page exactly as one client sees it, pick the account in the **Preview as** drop-down at the top ("Every site (staff view)" goes back). In a preview the client's buttons are greyed out; their tooltip says "Preview only".

## The top of the page
- The title **Client Dashboard**, and beside it your site's name, or a site drop-down when your account has more than one site ("All my sites" shows them all). Changing the site is instant.
- **Request a Visit** (Ctrl+N) asks your medical physicist for a visit to the site shown. With several sites, pick one first.
- **Request a Retest** asks for a retest of the unit selected on the **Units** tab.
- The **...** menu has **Reload** (F5). "Updated n min ago" says how fresh the numbers are. While the page first loads, grey bars stand in for the rows.

## Waiting on you
The short list under the header holds what needs your site, one row each with its button:
- a follow-up your physicist told you about that you haven't answered: **Respond**;
- a report that was sent to you and that you haven't acknowledged: **Acknowledge**;
- for an account that can enter Daily QC, a site whose QC is not finished today, for example "QC today: 5 of 12 done · 1 outside range": **Open Daily QC**. The pill is red when a value is outside its range, amber when a check was missed, blue otherwise. A site whose checks are all done and inside their range has no row.

When the list is empty it says "Nothing is waiting on you."

## Tell your physicist about a unit or a visit

- **Mark Down** on a unit's row: say what is wrong. Your physicist sees it at once, with your name and the time. The next test stays due until the physicist confirms that the unit is out of service. **Mark Back** says that the unit works again.
- **Report a Unit Change…** in the ⋯ menu: you added, replaced or removed a unit. Your list of units changes when your physicist accepts the report.
- **Rate** a visit on the **Reports** tab, after you acknowledged its report: 1 to 5 stars and one line. You can change it for 7 days. Your medical physicist's practice sees it with your name.
- **Download Signed Reports…** in the ⋯ menu: the signed reports of a year, or of one unit, as PDF files in one ZIP file with a list.

If your practice limited your account to some modalities, you see only those units here, and only their reports, visits and messages.

## The tabs
Each tab shows a count. Double-click a row (or select it and press Enter) to open it in the [Client Report Viewer](client-report-viewer.md).
- **Units**: your units, overdue first. The pill says the state in words ("12 days overdue", "Due in 12 days", "Up to date", "Awaiting service"), and a second pill says when a visit is already booked ("Visit booked Tue 14 Jan"). Search with the box (Ctrl+F) or click the chips **Overdue**, **Due in 30 days**, **Visit booked** and **Open follow-up** to show only those units; click a chip again or **Clear all** to show every unit.
- **Visits**: the visits planned in the next 90 days: the day, the site and the units (or "Whole site").
- **Follow-ups**: faults found in testing that your site was told about, with their severity and "Needs your answer" or "Answered". **Respond** opens a panel on the right: the follow-up stays at the top, then choose **Service booked** or **Fixed**, the **Date** and a **Note**, and click **Send Response** (Ctrl+S). Esc closes the panel (it asks first if you typed something). Your physicist closes the follow-up once the fix is confirmed.
- **Reports**: your signed reports of the last 12 months, with their result and when they were sent or acknowledged. **Acknowledge** records today as the day your site received the report. The row shows it at once, and for 10 seconds a message offers **Undo**; after that (or when you leave the page) it is saved and can't be undone.
- **Requests**: the visits and retests your site asked for. "Waiting for your physicist" means it is not scheduled yet; "Declined: see note" shows the note in its tooltip. **Withdraw** cancels your own open request. Like **Acknowledge**, it waits 10 seconds with **Undo** before it is saved.
- **At a glance**: charts about your units (due states, due dates ahead, tests and results, follow-ups, dose reports), one at a time with arrows. They are read when you first open the tab.
