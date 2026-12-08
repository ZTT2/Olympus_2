# Site Workspace

The Site Workspace shows everything Olympus stores about one site, or one unit of it, in one place: its units and when
they are due, its completed tests, open follow-ups, dose reports, shielding designs, attached reports, site documents and contacts. Apart
from site documents (kept on its Documents tab) it only reads: to change something, its buttons open the same dialogs as the Equipment Manager, or the page that owns the
record. The [Equipment Manager](equipment-manager.md) stays the place to add, edit and delete sites and units.

## Who can see it

The page is in the sidebar group PHYSICS TESTING, after Equipment Manager, and is shown to Administrator and Physicist
accounts only. Client and trainee accounts never see it.

## Open a site or unit

1. Open **Site Workspace** from the sidebar. It opens on the site or unit you looked at last (the first site the first
   time).
2. The **Sites and units** list on the left shows each site with its unit count and red and amber chips for overdue
   units and open follow-ups. Click the arrow beside a site to show or hide its units.
3. Type in "Filter by site, unit, room or serial number" to narrow the list. Tick **Needs attention only** to keep only
   units that are overdue, due within 30 days, or have an open follow-up. If nothing matches, click **Clear Filter**.
4. Click a site or a unit to open it.

You can also open the workspace from:

- the Equipment Manager: **Open in Site Workspace** on the open site's band (it opens the selected unit, or the site);
- the search box (Ctrl+K): a site or unit result opens its workspace. A test result still opens the unit's Test Results
  tab in the Equipment Manager.

## The record header

The header names the record (a unit shows its site above the name; click the site to go back to it) and shows chips
such as "2 overdue", "1 due in 30 days", "1 open follow-up" or "All tests current". Click a chip to see what it counts.

- A site's main button is **Add Unit…** (the unit editor). Beside it, **Start Survey** opens the survey of the site's
  visit over the Equipment Manager (see [Survey a site](equipment-manager.md#survey-a-site-one-screen-for-the-whole-visit)).
  The **...** menu has **Edit Site…**, **Contacts…** and **Open in Equipment Manager**.
- A unit's main button is **Start Test**, which opens the testing dialog on a new test of the unit, over its Test Results tab in the Equipment Manager (**Cancel** leaves you on that tab). The **...**
  menu has **Edit Unit…** and **Open in Equipment Manager**.

## Tabs

A site has **Overview**, **Units**, **Tests**, **Follow-ups**, **Dose Reports**, **Shielding**, **Attached Reports**, **Documents** and
**Contacts**. A unit has **Overview**, **Tests**, **Follow-ups**, **Attached Reports** and **Reference Model**.

- **Overview** shows cards: the next due tests, recent dose reports, open follow-ups, shielding, the primary contact and
  the latest activity for a site; the unit details, its attached reports, its test history, open follow-ups and activity for a
  unit. Click a line to open it on its tab; **View All** opens the whole tab.
- **Units** lists the site's units, the most urgent first.
- **Tests** lists completed tests with "x of y passed" (results that are only recorded are not counted). A site shows
  the last 2 years; a unit shows all of its tests.
- **Follow-ups** lists the open follow-ups only. Resolved ones stay on the [Follow-ups](follow-ups.md) page.
- **Dose Reports**, **Shielding** and **Contacts** list the site's records.
- **Attached Reports** lists the reports attached to the units (attach them on the unit's Reports tab in the Equipment Manager).
- **Documents** lists the documents of the whole site: certificates, summaries, shielding reports and letters (see below).
- **Reference Model** shows the unit's reference model, its core fields and the other units that use it.

Select a row to open its details beside the list. The list gets narrower, so every column stays in view. The details
end with buttons such as **Open Unit Record**, **Open in Follow-ups**, **Open in Dosimetry**, **Open in Shielding** or
**Open Report**. Click the X to close the details.

## The Activity card

Activity is built from what is already stored: tests completed and signed, reports sent and acknowledged, follow-ups
opened, told to the site and resolved, service calls opened and closed, the unit's installation, acceptance test,
reference model and software version changes, retirement and replacement, and (for a site) dose reports by exam date
and documents added. The newest 10 are shown.

On a unit, **View Timeline** opens every event of the unit, newest first and grouped by year. The chips at the top
(All, Unit, Tests, Reports, Follow-ups, Service) keep one kind of event. Click an event to open it: a test or a
follow-up opens on its tab, a service call opens the unit's Service Log in the Equipment Manager.

## Site documents

A site's **Documents** tab keeps the documents of the whole site, such as a state registration certificate, an
accreditation certificate, a physics summary, a shielding report or a letter. A report about one unit stays an attached
report of that unit.

1. Open the site and choose the **Documents** tab.
2. Click **Add Document…**. Click **Choose File** and pick the file; Olympus copies it in.
3. Type a **Title**, choose the **Type** (Registration certificate, Accreditation certificate, Physics summary, Shielding
   report, Correspondence or Other) and, if you know it, the **Document date**. Add **Notes** if they help.
4. Click **Add Document**.

Select a document to see its details. **Open Document** shows the file, **Edit…** changes the title, type, date and
notes (to replace the file, add the new one and delete the old one), and **Delete…** removes the document and its file
after you confirm. Every change is written to the audit trail. Client accounts do not see site documents.

A site that still has documents cannot be deleted on the Equipment Manager: delete its documents first.
