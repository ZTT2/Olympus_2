# Dashboard

The Dashboard is the first page administrators and physicists see after signing in. It answers one question: how up to date are your units, and where should you look first. It is an overview; you do the work in the [Site Workspace](site-workspace.md) and plan it on [Boards](boards.md).

## Who can see it
- Administrators and physicists. It is their starting page.
- Client accounts do not see it; they start on the [Client Report Viewer](client-report-viewer.md).

## The header
- The page title, when it was last updated, **Reload** (F5), and **Open Site Workspace** (Ctrl+Shift+W).
- The scope chip: **All sites**, **My units** (units where you are the physicist), or one physicist. Every number on the page follows it.
- The **⋯** menu holds **Customise Cards**, **Export to Calendar (.ics)**, **Billing Export**, **Mileage Export**, **Plan Week on Boards** (opens [Boards](boards.md) with Plan Week), **Site Map** (see [Site Map](#site-map)) and, for administrators, **Physicist Workload** (with Reassign).
- **Mileage Export** also lists the [visit expenses](agreements.md#visit-expenses) of the months you choose.
- When you open the page it shows the numbers from your last visit at once, marked "Updated 08:42, refreshing…", then swaps in fresh ones. While the page stays open it reads again every 10 minutes.

## The headline and the tiles
- The headline gives the share of your scheduled units that are up to date ("120 of 130 units up to date"). Click it to list the units that are not.
- Four tiles follow: **Overdue units**, **Due in 30 days**, **Open follow-ups** and **Calibration expired**. Each says its status in words (for example "Overdue" or "Expired"), not only in colour. On **All sites** each tile also has a small line of the last 12 weeks and says how it changed since a month ago ("3 more than a month ago"). The trend is kept on this computer from your own visits, so it fills in over the first weeks.
- Click a tile (or Tab to it and press Enter) to open the matching list across all sites.

## Sites needing attention
The sites with overdue or soon-due units, open follow-ups or expiring documents, worst first. Each row has one action, **Open in Site Workspace**. When nothing needs attention, the page says that all units are up to date. With no sites yet, it offers to add your first site.

## Charts
- The charts sit on the page as a grid of cards: units by modality (split by due state), tests and failed results per month, physicist workload, and more.
- Click a bar, slice or point to open the units or results behind it.
- Click a card's title (or press Space on it) to open the chart full width. There you can pick the time range (**3 months**, **6 months**, **12 months**, **Year to date**) for the per-month charts, see the total against the period before, and switch between **Chart** and **Table**. The table has the same numbers in words, and its rows open the same lists. **Charts** or Esc goes back to the grid.
- **Customise Cards** (in the **⋯** menu) lets you move each card up or down, hide it, show a hidden card again, or reset to the default cards. Hidden cards are not worked out at all, so the page loads faster. The layout is kept for your account on this computer.
- The charts follow the light or dark theme straight away.

## The 12-week horizon and This week
- The horizon shows how many units fall due in each of the next 12 weeks, by modality. Click a week to open [Boards](boards.md) on that week to plan it.
- **This week** is a read-only strip of the next seven days. Click a day to open Boards on its week, or a task name to open that task on Boards. To add, edit, complete or approve a task, use Boards; **Open Boards** is at the top of the strip.

## Your open drafts
Reports you started and have not finished show as progress bars. Click one to carry on.

## While it loads
The tiles come first, then the charts, then the lists. Cards still loading show a grey placeholder, never a false zero. If one part cannot load, it says so in place ("Couldn't load overdue units") with **Retry**, and the rest of the page still works.

## What a site reports

- **Reported down**: a contact marked a unit down or back in use. You see who and when. The unit's test stays due until you answer. Click **Answer…**: "The unit is down" sets it Out of service and its due date waits; "The unit is not down" removes the mark.
- **Is it out of service?**: you answered that the unit works, but the register says Out of service. Say which is right.
- **Unit added, replaced or removed**: click **Accept** to change the unit register in one step. Olympus then offers to plan the acceptance test. **Decline…** asks for a reason that the site sees.
- **Visit Ratings…** in the ⋯ menu shows what the contacts said about the visits. An administrator sees the figures of each physicist; a physicist sees only their own.

## Keyboard
- Tab reaches every tile, site row, chart card and bar; Enter opens it.
- The arrow keys move between the tiles, between the site rows and across the chart cards.
- Space on a chart card opens it full width; Esc goes back (and leaves Customise).
- F5 reloads the page.

## Notifications
Rows in the notification centre use the same status pills as the Dashboard, and open the unit or follow-up in the Site Workspace.

## Site Map

**⋯ › Site Map** opens a map of your sites in a window of its own. You can make it larger or maximise it. Administrators and physicists see it.

- Each pin is a site, in the colour of its most urgent unit. Click a pin to open the site in the [Site Workspace](site-workspace.md).
- A round mark with a number stands for several sites that are close together. Click it to see them apart.
- Turn the mouse wheel to zoom at the pointer. Drag the map to move it. Double-click to zoom in.
- The three buttons at the top left are **Zoom in**, **Zoom out** and **Fit all sites**.
- With the keyboard: the arrow keys move the map, **+** and **−** zoom, **N** and **P** go to the next and the previous site, **Enter** opens it and the menu key shows its menu.
- **Plan a Route** suggests an order for a trip to several sites.

### Place a site on the map

1. Open **Sites without a location** under the map and click **Add Location** at a site.
2. Click the map where the site is. Drag the marker to correct it. You can also type the latitude and longitude, or click **Find from Address**: only then is the address sent to OpenStreetMap.
3. Click **Save Location**. **Cancel** or Esc changes nothing.

Olympus then offers the next site without a location. To correct a site that is already on the map, right-click its pin and choose **Move Pin**. After a save you can take it back with **Undo**.

## Related pages
- [Site Workspace](site-workspace.md): open a site and do the work.
- [Boards](boards.md): plan the week and edit tasks.
- [Follow-ups](follow-ups.md): open items from failed tests.
- [Test Equipment](test-equipment.md): calibration dates.
- [Admin](admin.md): standard test intervals and client site access.
