# Client Report Viewer

The Client Report Viewer lets you look at your sites, their units, test reports, documents, saved images and dose reports, and ask your medical physicist for a visit or a retest.

## Who can see it
- Everyone. Client accounts start on this page.
- Client accounts see only the sites assigned to them ("Sites this client can view" in the [Admin](admin.md) page), and only completed tests. Drafts are never shown.
- Administrators and physicists see every site here, so they can check what a client sees. The page then says "You're seeing every site. Client accounts see only the sites assigned to them on the Admin page." They do not see **Request a visit**, **Request a retest** or **Acknowledge**.
- Nothing about your units can be changed here. The only things a client account sends from this page are requests and acknowledgements.

## Open your site
1. If your account has one site, the page opens on it straight away. If you have several, it opens on the site you used last; the first time, you see a card for each site. Click a card to open it.
2. At the top, the page header shows **Client Report Viewer** with your site beside it. Click the site name (tooltip "Change site") to switch to another of your sites.
3. The **...** button at the right of the header holds **Refresh** (F5), **Contacts** and, if you have several sites, **All my sites** (back to the site cards).

## The site's tabs
Under the header, the site has four tabs. Each shows a count.
- **Units**: the site's units and the selected unit (see below).
- **Dose reports**: the site's dose reports. They are read when you open the tab.
- **Requests**: every visit or retest your site asked for, newest first, with its state (**Open**, **Scheduled**, **Declined** with the reason, or **Withdrawn**). The count is the open ones.
- **Contacts**: the site's photo, **Address**, **Contact**, **Facility** and **Phone** (click **Site details** for **Shortcode**, **Site test status**, **Primary physicist** and the units at the site), then every contact with role, phone and email.

## Find a unit
1. On **Units**, type in the search box ("Search units, rooms or serials"; Ctrl+F) to narrow the list. The list updates when you stop typing.
2. Click a chip to narrow it further: **Modality** (pick one), **Overdue**, **Due soon**, **Open follow-up** or **Retired** (retired units are hidden unless this is on). Click **Clear all** to remove every filter.
3. Each unit shows its **Status** (for example "12 days overdue", "Due in 30 days" or "Up to date") and **Next due** date. Click a unit to open it on the right.

## Look at a unit
The selected unit shows its make and model, its room and site, and its status. Its tabs are:
- **Overview**: **What this means** says in a few sentences what the unit's status means and what to do: when it was last tested and when the next test is due, an open follow-up, and a report you have not acknowledged yet. Each sentence has its one action (**Request a visit**, **Request a retest**, **View report**, **Acknowledge**). Below it are the unit's details: make, model, **Serial no.**, **Room**, **Last tested**, **Next due**, **Test interval** and the notes.
- **Test reports**: the unit's completed tests, one row each with **Test**, **Tested**, **Result** and **Received** ("Received 4 Dec", "Not acknowledged yet" or "Not sent yet"). At the end of each row: **View report** (or press Enter, or double-click the row), **Acknowledge** while a sent report waits for it, and **...** with **Export PDF…**. A banner above the list names the oldest report you have not acknowledged; its **Acknowledge** button acknowledges that one.
- **Documents**: **Reports** (files your physicist attached, such as an annual survey or service report; select one and click **View report**) and **Shielding designs** (select one and click **View design report**).
- **Images**: saved image series. Select a series, then click **Open**, **Compare with baseline** or **Download DICOM (ZIP)** (downloads by client accounts are logged).
- **Trends**: **Performance** (how the unit's results change over time) and **Same model** (how it compares with other units of the same make and model; results 2 or more standard deviations from the model average are flagged "Unusual for this model").
- **Protocols**: the unit's clinical protocols, where your physicist keeps them.

Test reports, Trends and Images are read when you open them, so the count on **Test reports** appears once it has been opened.

## Acknowledge a report
Acknowledging tells your physicist that the report reached your site.
1. Open the unit's **Test reports** tab (or use **Acknowledge** in **What this means** on **Overview**).
2. Click **Acknowledge** at the end of the report's row. Its **Received** column changes to "Received" and today's date.
3. Changed your mind? Click **Undo** in the message at the bottom within 10 seconds. After that, or once you leave the page, the acknowledgement is saved and can't be taken back.

## Ask for a visit or a retest
1. Click **Request a visit** (Ctrl+N) at the top right to ask for a visit to the site. To ask for a retest of one unit, select the unit and click **Request a retest of** *the unit*.
2. The request opens in a panel at the right; the page stays in view. If you already asked for the same thing and it is still open, a note says so ("You asked for a visit on ... It is waiting for your physicist. Send another only if something changed.").
3. For a retest, tick the open follow-up the retest is for, if any (**What is the retest for?**).
4. Enter **Preferred from** and **Preferred to** dates if you have them, and a **Note**.
5. Click **Send request** (Ctrl+S). Press Esc or click **Cancel** to close without sending. Your physicist schedules it or tells you why not; you see the answer on the **Requests** tab and on the Client Dashboard, where you can withdraw it while it is open.

## View dose reports
1. Open the **Dose reports** tab.
2. Select a report in the list. Each entry shows the exam, the patient and a result summary.
3. The **Dose report** panel shows its details. Click **Export PDF** to save a copy.

## Messages and problems
| Message | What it means | What to do |
|---|---|---|
| No sites have been assigned to your account yet. Please contact your medical physicist. | Your account is not linked to any site. | Ask your physicist or an administrator to assign your sites. |
| No sites yet | There is nothing for you to see. | Same as above. |
| Select a unit | No unit is selected. | Click a unit. |
| No units match the filters | The search or chips match no unit. | Click **Clear filters**. |
| This site has no units yet | The site has no units. | Ask your physicist. |
| No completed tests have been recorded for this unit. | There are no completed tests yet. | Nothing to do; ask your physicist. |
| No reports yet / No shielding designs for this unit | Nothing is attached to the unit. | Nothing to do. |
| No images have been shared for this unit yet. | Your physicist has not shared images. | Nothing to do. |
| No dose reports for this site / Select a report to see it | The site has no dose reports, or none is selected. | Pick a report from the list. |
| No requests for this site | Nobody at the site has asked for a visit or a retest. | Click **Request a visit** if you need one. |
| The preferred dates can't be in the past. | A preferred date is before today. | Change the date and send again. |
| This unit isn't linked to a reference model. … | The unit cannot be compared with its make and model. | Ask your physicist. |

## Related pages
- Client Dashboard: your units' state, follow-ups to answer, and your requests.
- [Equipment Manager](equipment-manager.md): the editable version used by your physicist to manage sites and units.
- [Dosimetry](dosimetry.md): where dose reports are created.
- [Shielding](shielding.md): where shielding designs are created.
- [Settings](settings.md): your account and display options.
- [Guide index](README.md): signing in and an overview.
