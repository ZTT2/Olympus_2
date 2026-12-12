# Calendar app registration (BRD.19)

Olympus can keep each person's planned visits and tasks in step with **Outlook / Microsoft 365**
and **Google Calendar**. Each service first needs an *app registration*: a record at Microsoft
or Google that names Olympus as an app that may ask a user for calendar access. You make it
once for the practice. Until you do, Settings › Calendar shows "Not set up — an administrator
adds the app registration" and nothing connects.

You do **not** need a registration for the **calendar feed** (Settings › Calendar › Calendar
feed). The feed needs only the sync server.

Do this when the sync server is online. Each part takes about 15 minutes.

## What Olympus asks for

| | Microsoft 365 / Outlook | Google Calendar |
|---|---|---|
| Kind of app | Public client (mobile and desktop) | Desktop app |
| Redirect | `http://localhost` (Olympus uses `http://127.0.0.1` and a free port) | none to enter: loopback is allowed for desktop apps |
| Permissions (scopes) | `Calendars.ReadWrite`, `offline_access` (delegated) | `https://www.googleapis.com/auth/calendar.events` |
| Sign-in | Authorization code with PKCE, in the system browser | Authorization code with PKCE, in the system browser |
| What Olympus keeps | Client ID, tenant (synced to the practice's computers) | Client ID, client secret (synced) |

Each user's own sign-in (their tokens) stays on their computer, in the device secret store
(Windows DPAPI or the macOS Keychain). It is never synced, backed up or logged.

## Part 1: Microsoft Entra (Microsoft 365 / Outlook)

1. Open <https://entra.microsoft.com> and sign in with the practice's Microsoft 365 administrator account.
2. Go to **Identity › Applications › App registrations**.
3. Click **New registration**.
4. Fill in the form:
   1. **Name:** `Olympus`.
   2. **Supported account types:** choose **Accounts in this organizational directory only**
      if everyone uses the practice's Microsoft 365. Choose **Accounts in any organizational
      directory and personal Microsoft accounts** if some people use Outlook.com.
   3. **Redirect URI:** choose the platform **Public client/native (mobile & desktop)** and
      type `http://localhost`.
5. Click **Register**.
6. On the app's **Overview** page, copy these two values:
   1. **Application (client) ID**.
   2. **Directory (tenant) ID** (only if you chose "this organizational directory only").
7. Go to **Authentication**:
   1. Under **Mobile and desktop applications**, click **Add URI** and add `http://127.0.0.1`.
      Microsoft ignores the port for these loopback addresses.
   2. Click **Save**.
8. Go to **API permissions**:
   1. Click **Add a permission › Microsoft Graph › Delegated permissions**.
   2. Tick **Calendars.ReadWrite** and **offline_access**. Click **Add permissions**.
   3. Optional: click **Grant admin consent for <practice>**, so users are not asked one by one.
9. Do **not** make a client secret. Olympus is a desktop app and uses PKCE instead.

## Part 2: Google Cloud (Google Calendar)

1. Open <https://console.cloud.google.com> and sign in with the practice's Google account.
2. At the top, open the project list and click **New project**. Name it `Olympus`. Click **Create**,
   then select the new project.
3. Go to **APIs & Services › Library**. Find **Google Calendar API** and click **Enable**.
4. Go to **APIs & Services › OAuth consent screen** (in newer consoles: **Google Auth Platform**):
   1. **User type:** **Internal** if the practice uses Google Workspace; otherwise **External**.
   2. **App name:** `Olympus`. Fill in the support and developer email addresses.
   3. **Scopes (Data access):** click **Add or remove scopes** and add
      `https://www.googleapis.com/auth/calendar.events`.
   4. For **External**: add each person who will connect as a **Test user**, or publish the app.
   5. Save.
5. Go to **APIs & Services › Credentials**:
   1. Click **Create credentials › OAuth client ID**.
   2. **Application type:** **Desktop app**. **Name:** `Olympus desktop`.
   3. Click **Create**.
6. Copy the **Client ID** and the **Client secret**. Google says a desktop app's secret is not
   confidential; Olympus keeps it in the practice settings so every computer can use it.
7. You enter no redirect: Google allows `http://127.0.0.1` with any port for desktop apps.

## Part 3: Enter the values in Olympus

1. Sign in to Olympus as an administrator.
2. Open **Settings › Calendar**.
3. Under **APP REGISTRATION · ADMINISTRATORS**, fill in:
   1. **Microsoft client ID**: the Application (client) ID from Part 1.
   2. **Microsoft tenant**: the Directory (tenant) ID, or leave it empty (`common`).
   3. **Google client ID** and **Google client secret**: from Part 2.
   4. **Redirect**: leave it empty (`http://127.0.0.1`).
4. Click **Save Registration**. The values sync to the practice's other computers.

## Part 4: Each person connects

1. Open **Settings › Calendar**.
2. Click **Connect** beside Outlook / Microsoft 365 or Google Calendar.
3. The browser opens. Sign in and click **Accept** (or **Allow**).
4. The browser says "Olympus has your answer". Close the window.
5. Click **Sync Now**. Your open planned visits and tasks for the next year go on your calendar.
6. When someone moves or cancels one of these events in the calendar, the next **Sync Now** shows
   it under **CHANGES TO REVIEW**. Click **Accept** to change the task, or **Dismiss** to put the
   task's own time back on the calendar. A task never changes on its own.

**Disconnect** forgets the sign-in on this computer. The events already added stay in the calendar.

## The calendar feed (no registration)

1. Connect the computer to the sync server (Settings › Multi-user Sync).
2. Open **Settings › Calendar** and click **Reset Address**.
3. Click **Copy Address**. Subscribe to it:
   - Outlook: **Add calendar › Subscribe from web**.
   - Google Calendar: **Other calendars › + › From URL**.
   - Apple Calendar: **File › New Calendar Subscription**.
4. The feed is read-only and holds no patient details. Anyone with the address can read it:
   click **Reset Address** to end an address that was shared by mistake.

## If something fails

| Message | What to do |
|---|---|
| Not set up — an administrator adds the app registration | Do Parts 1 to 3. |
| The calendar service refused the sign-in | Check the client ID and tenant. For Google "External", add the person as a test user. |
| The calendar sign-in has ended. Connect again. | The person's access was removed or expired. Click Connect. |
| Needs a Multi-user Sync connection | Connect to the sync server first (feed only). |
