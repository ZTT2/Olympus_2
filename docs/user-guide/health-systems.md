# Site Groups

Site Groups puts your sites in a tree, such as health system, region and site. Each level shows how many of its units are up to date, and each list in Olympus can show one group.

## Who can see it

The page is in the sidebar for Administrator and Physicist accounts. A client account never sees a group: it still sees only its own sites. A group gives nobody more access.

## Make a group

1. Open **Site Groups** and click **Add Site Group…**.
2. Type the name. You can also choose what the group is: **Health system**, **Region**, **Network** or your own word.
3. Choose the group to put it in, or leave it at the top.
4. Tick its sites and click **Add Site Group**.

To make a group inside another one, open that group and click **Add Group Inside…**. A site is in one group at most, and a group is in one group at most. There can be five levels.

## Give a group a picture

A picture, such as a logo, helps you find a group quickly.

1. Right-click the group in the Site Workspace and choose **Set Picture…**. You can also click **Edit or Move…** on this page.
2. Choose a PNG, JPEG, WebP, BMP or GIF file. In the dialog you can also drop a file or paste a picture.

Olympus keeps a small copy and never changes your file. The picture shows on the cards, in the tree, in the path, in the Site group filter and on this page. A transparent picture gets a light background, so a dark logo can be read in the dark theme.

To take it away, choose **Remove Picture**. Olympus cannot read an SVG file: save it as a PNG first. Only staff see the pictures.

## Put many sites in a group at once

1. Open the group and click **Assign Sites…**.
2. Type a few letters of the name or the town. The list shows where each site is now.
3. Tick the sites, or click **Tick all shown**. Type the next letters: your ticks stay.
4. Click **Assign Sites**. All the sites go to the group in one step.

You can do the same from the Equipment Manager: select units in the list and choose **Assign to Site Group…**.

## Move or delete a group

Click **Edit or Move…** and choose another group to move it, with all that is in it. Olympus refuses a group inside itself.

Deleting a group never deletes a site. Its sites and the groups in it go up to the group above, and the dialog says so before you confirm.

## Read the compliance

The large figure is the share of scheduled units that are up to date, over all sites of the group and of the groups in it. Units with no test interval do not count. The figure is rounded down, so 100 % means every unit.

Under it, each group and each site has its own share with the units due soon and overdue, the open follow-ups and the next due date, lowest first. Click a group to go down one level; the names above the title take you up again. Click a site to open it in the Site Workspace. Archived sites are left out, and the page says how many there are.

## Reports and exports

- **Annual Summary…** makes one PDF for the year: the totals first, then a subtotal for each group and each site's summary.
- **Export › Capital Plan…** lists every unit of the group with its age, end of support and replace-by year ([Agreements](agreements.md#capital-plan)).
- **Export** saves the compliance by site with the subtotals, every unit or every test result of the group as a spreadsheet (CSV).

## Show one group in a list

Choose **Site group** in the filters of a page. The page then shows the sites of that group and of the groups in it, also the sites that you add later. You find it on the Dashboard, Equipment Manager, Site Workspace, Follow-ups, QC, Dosimetry, Shielding, Boards, Messages and Resources, and in Plan Week, the Site Map and the Billing, Mileage and calendar exports. A saved view keeps the group. On the Dashboard the tiles, cards, calendar and charts count the group, and a list that you open from them shows the same group. Test equipment belongs to no site, so its numbers say **All sites**. My Day, the wrap-up of your visit day and the team's capacity stay whole. The search box (**Ctrl+K**) finds a group by its name.

## Two computers

Each computer can change the groups offline. When two changes do not fit together, such as a group put inside itself, the sync service keeps the first one. The Sync Conflicts list then says what happened, and your other changes to the group are kept.

## Email a report of a group on a schedule

The site summary and the weekly QC digest can be of a site group. Choose the group in the dialog that schedules the report.
Each email has the sites that are in the group on that day. If you delete the group, nothing is sent and you get a notice.
