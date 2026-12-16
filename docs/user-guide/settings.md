# Settings

Settings is where you choose how Olympus looks on this computer, edit your own profile and password, and choose where Olympus starts and what the bell tells you.

Open it from the account menu at the foot of the sidebar, or press **Ctrl+,** from anywhere.

## Who can see it

Every account sees Settings, whatever its access level (Administrator, Physicist, Trainee or Client). **Start page**, **Notifications** and **Simulation on this computer** show for physicists and administrators. **Multi-user Sync** shows for every account but an administrator (administrators have it in Administration).

## Find a setting

The list on the left shows the sections in two groups:

- **Your account**: **Profile and signature**, **Password**, **Start page**, **Notifications** and **Multi-user Sync**.
- **This computer**: **Appearance**, **Text size and window**, **Simulation on this computer** and **About Olympus**.

Click a section to show it on the right. Type in **Filter settings** (or press **Ctrl+F**) to narrow the list: for example "scale" finds **Text size and window**, "gpu" finds **Simulation on this computer**.

Each section's heading has a chip that says where its settings are kept:

| Chip | Kept |
|---|---|
| **Your account** | With your account: they follow you to every computer you sign in to (profile, signature, password). |
| **Your account, this computer** | For your account on this computer only (start page, notifications, the sync connection). |
| **This computer** | For this computer, whoever signs in (mode, colours, text size, simulation). |

## How changes are saved

- **Choices** (mode, colours, style, density, start page, notification switches) apply and are saved at once. A notice at the foot of the window says what changed, with **Undo** for a few seconds.
- **Forms** (your profile, the password boxes, the text size) wait. While something is unsaved, a bar at the foot of the section says what (for example "Unsaved · 2 changes: Email, Phone") with **Discard** and **Save** (or **Change Password**, or **Apply**). **Ctrl+S** presses that button.
- If you leave Settings with something unsaved, Olympus asks first: **Discard Changes** leaves, **Stay** keeps the page.

## Change the mode, colours and style

1. Open **Appearance**.
2. Choose a **Mode**: **Dark**, **Light** or **System**. **System** follows your operating system's light or dark setting.
3. Under **Colours**, click a card to pick a colour family. Each card shows three sample colours, the family's name and a pill with the contrast of body text on a card in those colours: **AAA** (7:1 or more), **AA** (4.5:1 or more, little to spare) or **Low**. **Reading Room** is marked "For dim rooms".
4. Under **Colour coding**, choose how much colour marks places, status and modalities:

   | Colour coding | What it looks like |
   |---|---|
   | **Off** | No colour coding: teal is the only accent. |
   | **Quiet** | Each sidebar icon in its page's colour and each section label in its section's colour; a thin coloured line and a faint drawing on the page header. Status pills stay soft. |
   | **Balanced** (the default) | Sidebar icons in coloured chips; the page header drawn in the page's colour with a drawing of its section; attention tiles filled by their status and status pills drawn solid. |
   | **Bold** | Balanced, and the current page in the sidebar and the panel headers in the page's colour; modality tags filled. |

   Each sidebar section has its own colour (Work teal, Across all sites indigo, Physics tools purple, Education and training magenta, Client applications sky), and each page a shade of it. A modality is shown as a short code in an outline of its own colour (**CT**, **MR**, **MG** …): never a status. A status always keeps its word, and teal stays the colour of the main button, the focus ring and the selected row. The key under the buttons shows the colours. Colour coding is kept for your account on this computer. (It is not the **Bold** style below.)
5. Under **Style**, click a card to choose how panels, buttons and fields are drawn. Each card shows a small picture of the style in your colours.

   | Style | What it looks like |
   |---|---|
   | **Modern** | The standard look: flat surfaces, thin lines and a soft shadow. |
   | **Glass** | Translucent panels over a soft backdrop tinted by the accent. Tick **Reduce transparency** (shown under the cards while Glass, Deep Glass or Crystal is chosen) for solid panels with the same shapes; Olympus does this by itself over Remote Desktop. |
   | **Deep Glass** | Glass panels that float high over the backdrop on a deep shadow, with lighter glass tiles inside them. |
   | **Crystal** | The clearest glass: panels with a frosted rim and a sheen in the top corner, over a backdrop that glows in the accent and info colours. |
   | **Skeuomorphic** | Raised panels, convex buttons and inset fields, like an instrument console. |
   | **High Contrast** | Solid surfaces and a strong edge on everything. Marked "For projectors": for bright rooms, projectors and tired eyes. |
   | **Flat** | No shadows or outlines. The lightest to draw: a good choice on a slow or shared computer. |
   | **Classic** | Square corners and hard bevels. |
   | **Soft** | Surfaces shaped by soft shadows. |
   | **Bold** | Hard edges and hard offset shadows in the accent. |

   A style never changes a colour, the layout, the text size, images, reports or charts. In a colour family with little contrast to spare, a style is toned down where text would otherwise be hard to read; its card then says so, for example "Toned down in Synthwave".
6. Under **Density**, choose **Comfortable** (the standard spacing) or **Compact** (lower rows and smaller gaps, so more fits on a small screen).

The **Live preview** beside the choices draws a slice of Olympus (a header, two rows with status pills, a field and buttons) in the look you chose, and at a Text size you have not applied yet.

The **Reading Room** colours are the Olympus dark colours at low brightness, for dim rooms. They are dark only: in **Light** mode the Olympus light colours are used. The section also shows the folder where you can add your own colours as a theme file (restart Olympus afterwards).

## Change the text size and window

1. Open **Text size and window**.
2. Drag the **Text size** slider. The percentage beside the label shows the value, and the line under the slider shows the **Current scale**.
3. Choose **UI scale**: **Automatic (fit the screen)** (the slider goes from 70 to 150 %, on top of a size Olympus fits to your screen) or **Fixed size** (the slider goes from 50 to 200 %; 100 % is the size Olympus was designed at).
4. Tick **Full screen (no window frame)** if you want Olympus to start that way.
5. Click **Apply** in the bar at the foot of the section (or press **Ctrl+S**). The bar shows what waits, for example "Not applied · Text size 100 % → 110 %". Nothing changes while you drag, so the page does not resize under the slider.

**Reset to Defaults** goes back to automatic scaling at 100 % with full screen, and applies it.

## Edit your profile

1. Open **Profile and signature**.
2. Change **Title**, **First name**, **Last name**, **Role** (your job title), **Email**, **Phone** or **Office**, and your signature picture.
3. Click **Save** in the bar at the foot of the section (or press **Ctrl+S**). **Discard** puts the fields back.

Your **Username** and access level cannot be changed here. An administrator changes usernames on the [Admin](admin.md) page.

## Add your certificate

With your own certificate, the PDF of a test that you signed gets a certificate signature. A PDF reader then shows who signed it, and whether the file was changed.

1. Open **Profile and signature** and find **Certificate signature**.
2. Click **Choose Certificate…** and choose your PFX or P12 file. Type its password and click **Save Certificate**.
3. Look at the name, the issuer and the end date. Olympus warns 30 days before the end.

The certificate stays on this computer, for your sign-in only: add it again on another computer. The time in the signature is this computer's time. Such a PDF is not marked as PDF/A. A copy locked with a password has no certificate signature. When the certificate can't sign, the report is made without it and says so. If another person also signed or amended the test, or if you signed it in another name than the name of your account, its report has no certificate signature. A signed test with changes that are not saved can't be exported: save the amendment first.

## Change your password

1. Open **Password**.
2. Enter your **Current password**, a **New password**, and the new one again in **Confirm new password**.
3. The rules under the boxes tick as you type: **At least 5 characters**, **No space at the start or end**, **Different from your current password** and **Passwords match**. Tick **Show passwords** to see what you typed.
4. Click **Change Password** in the bar at the foot of the section. It is available once every rule is met.

If your account is using a default or temporary password, a warning across the top of Settings says so, and Settings opens on **Password**; **Go to Password** brings you back to it (see the [README](README.md) for signing in).

## Use Windows Hello

On a Windows computer with Windows Hello, your face, finger or Windows PIN can unlock Olympus and confirm your signatures.

1. Open **Settings › Password** and go to **Windows Hello**.
2. Type your password, then press **Turn On Windows Hello**.
3. Confirm in the Windows window.

After the idle lock, press **Use Windows Hello**. When you press **Sign and Lock**, Windows asks you to confirm that one signature. Competency sign-offs and approvals do not ask. **Sign All** asks once for each test. Your password works in each place too.

- To sign in, you always need your password.
- Twelve hours after you last gave your password, Olympus asks for it once more.
- To turn it off, give your password or confirm with Windows Hello.
- It turns off by itself when your password, your account, the Windows user or the computer changes.
- Do not turn it on when other people can open your Windows account.

## Keep records in tabs

Tabs along the top of the window keep sites, units and tests at hand.

1. Open a site, unit or test.
2. Press the pin in the header (**Keep as Tab**, Ctrl+Shift+T).

- Ctrl+Tab goes to the next tab. Ctrl+Shift+Tab goes back.
- Ctrl+W or a middle click closes a tab. If the record has unsaved work, Olympus asks first.
- To give each record a tab by itself, turn on **Open each site, unit and test in a tab of its own** in **Settings › Start page**.
- The tabs come back when you sign in again on this computer. A record that is deleted, or that you may not see any more, has no tab.
- There are at most 12 tabs. One more takes the place of the tab that you did not use for the longest time.

## Use Olympus from the taskbar and from other programs

These choices are for Windows. Find them in **Settings › Start page**.

- **Quick capture from any program:** press Win+Alt+O in any program. Olympus comes to the front with the Quick capture box open. You can choose another key, or **Off**. If another program has the key, Olympus tells you once.
- If Olympus is locked, unlock it first. The box opens after that.
- **Show the units I opened last on the taskbar button's menu:** off at first. Right-click the Olympus button on the taskbar to see the units. Everybody at this computer can read that menu, so the names go when Olympus locks, when you sign out and when you close Olympus.
- The menu always has **New follow-up**.

## Choose where Olympus starts

Open **Start page** and choose **Start on**: **Dashboard** (the default), **Boards** or **Site Workspace**. Olympus opens that page each time you sign in on this computer.

Under it, **Pinned in the sidebar** lists the sites and units you pinned in the site switcher under **Site Workspace** in the sidebar, in the order the switcher shows them. Use the up and down arrows to change the order, or **Unpin** to take one off. Each change applies at once, with **Undo** for a few seconds; the switcher shows the new order on the next page you open. To pin a site or unit, use the pin in the site switcher.

**Show site groups first** opens the lists of sites in the Site Workspace with your site groups (see [Choose a site by its group](site-workspace.md#choose-a-site-by-its-group)). It shows once there is a site group.

## Choose what the bell tells you

Open **Notifications**.

- **Daily summary** turns the once-a-day notice (from 07:00) on or off.
- The table has one row per kind of notice (overdue units, units due this week, test equipment calibration, escalated follow-ups, site documents, my tasks due, QC out of limit, sync conflicts). **Show in bell** puts that kind in the bell; **In daily summary** counts it in the summary.

Changes apply at once and can be undone from their notice. The bell shows them the next time it reads (when you open a page).

## Simulation on this computer

Physicists and administrators see **Simulation on this computer**:

- **Compute**: **Run on** **Auto** runs simulated acquisitions and reconstructions on the GPU when this computer has one that works; **CPU only** always uses the CPU. The line under it shows the GPU's state, and **Try the GPU Again** checks it again. See [Simulation › GPU or CPU](simulation.md#gpu-or-cpu).
- **Default workspace**: the workspace studies open in.
- **Reference data**: the radionuclide data file and how it was read. **Reload** reads it again after you fix or remove it. (Accounts without this section find it under **About Olympus**.)
- **Cache**: where the simulation cache is, its size with how long ago it was measured ("measured 3 min ago"; **Measure Again** works it out again), the **Quota** and **Stage cache cap**, **Open Folder** and **Clear Cache**.

## Multi-user sync

Every account but an administrator sees **Multi-user Sync** in the list. Use it to connect your own account to the sync service, sync now, see your devices and sync conflicts, and disconnect. Your changes are sent only by your own account's sync. An administrator sets up the service, saves its address and does the first sync. See [Multi-user sync](multi-user-sync.md).

## Find the data folder and version

Under **About Olympus** you can read the **Version**, the **Data folder**, the **Database** file and the **Display settings** file. Click **Open Data Folder** to open the data folder in your file manager (also in the header's **⋯** menu), or **Take the Tour Again**.

## Messages and problems

| Message | What it means | What to do |
|---|---|---|
| Display settings applied | Your display choices were saved. | Nothing. |
| Applied, but the settings file could not be saved | The new size works now but will be lost on restart. | Check that the data folder is writable, then click **Apply** again. |
| Profile saved | Your profile changes were saved. | Nothing. |
| Enter your current password. / The current password is incorrect. | Shown under **Current password**. | Type your current password. |
| Does not match the new password yet. | Shown under **Confirm new password**. | Retype it. |
| Password changed | Done. | Nothing. |
| Leave Settings without saving? | You are leaving with unsaved changes. | **Stay** and save them, or **Discard Changes**. |
| The start page could not be saved. / The notification setting could not be saved. | The data folder could not be written. | Check that the data folder is writable and try again. |
| The data folder could not be opened. | Olympus could not start your file manager. | Open the folder by hand using the path shown. |

## Related pages

- [Admin](admin.md) — administrators create accounts and reset passwords.
- [Multi-user sync](multi-user-sync.md) — connecting your account to the sync service.
- [README](README.md) — signing in and the forced password change.
