# PriceWatch Local

**********
## Decision

### Frontend: Next.js -> Vite

PriceWatch is a local web app and does not need server-side rendering or search engine indexing. Vite provides a simpler setup for developing and building the React frontend.

### Backend: Python -> C#

PriceWatch runs on Windows. The C# implementation integrates directly with Windows Task Scheduler and uses Windows Forms for desktop notifications. This removes the need for the separate PowerShell and batch scripts used by the previous implementation.

### UI: Custom React Components -> shadcn/ui

Reusable shadcn/ui components make common controls such as buttons, popovers, and pagination more consistent and easier to maintain.

**********

PriceWatch is a local price-tracking app. It monitors product prices, shows price history, and displays Windows desktop alerts when a new best price meets your target. The website and scraper share one SQLite database, so the scraper can run even when the website is closed.

## Tech Stack

| Part | Technology |
| --- | --- |
| Web app | Vite, React 19, React Router 8, TypeScript |
| Local web API | Node.js HTTP adapter with business rules in `logic/` |
| Styling | Tailwind CSS 4, with shared utility groups and readable multiline TSX |
| Database | SQLite (Node.js built-in `node:sqlite` and `Microsoft.Data.Sqlite`) |
| Scraper | C# (.NET 10), Microsoft.Playwright (NuGet), Firefox |
| Scrape orchestration | C# (SQLite, run locking and alert submission) |
| Notifications | C# Windows Forms `NotifyIcon` |
| Scheduling | Windows Task Scheduler, C# schedule manager and scrape launcher |

Vite's local server hosts the React frontend and the temporary Node.js API. The frontend calls same-origin `/api` endpoints. The server-side modules in `logic/` are the boundary for a later C# API migration.

The frontend now uses **Tailwind CSS 4**. The old `app/classic-*.css` files were removed. See [STYLE_GUIDE.md](STYLE_GUIDE.md) for the file layout, utility conventions, and examples.

## Getting Started

**Requirements:** Windows, Node.js 22.22 or later, the .NET 10 SDK, and the existing `pricewatch.sqlite3` database.

1. Extract the project into a new folder. Copy your latest SQLite database to `data/pricewatch.sqlite3`. Stop other programs writing to the database before copying it.
2. Open a terminal in the project folder and install dependencies:

   ```powershell
   npm install
   dotnet build scheduler -c Release
   dotnet scraper/PlaywrightWorker/bin/Release/net10.0/PlaywrightWorker.dll --install-browser
   .\scheduler\bin\Release\net10.0\ScheduleManager.exe check-worker
   ```

   Building the scheduler also builds the Playwright worker. Run the Firefox installation as the Windows user who runs the scraper and repeat it when the Playwright package version changes.

3. Check the database and start the website:

   ```powershell
   npm run check:db
   npm run dev
   ```

4. Open **http://127.0.0.1:3000**.

To preview the production build on this PC, run `npm run build` and `npm run start`. Vite writes the browser assets to `dist/`. The frontend build contains no local SQLite data. A static portfolio deployment would need its own demo data source.

After setup, run the browser, database, test, build and scheduler checks from the project folder.

```powershell
dotnet run --project scheduler -c Release -- verify
```

## Using PriceWatch

Use the tabs at the top of the website:

- **Products:** View, add, edit, and track products and their prices. In each item, restore archived sources, optionally enter manual prices, or exclude a suspicious record without erasing its audit trail.
- **Scrape runs:** Check recent scraping results and errors.
- **Notifications:** Test Windows desktop notifications and view the existing below-target alert history.
- **Schedule:** Install or update a daily/weekly Windows task and change its time, choose weekdays, run now, stop a running task, enable/disable the schedule, or delete the task. All from the website.


### Source restoration and suspicious prices (current behavior)

- A product can have one current source. In **Item Settings**, enter a store to add a source or edit the current source, then select **Save Changes**. Changing the store or product URL archives the previous source, stops automatic scraping for it, and keeps its price history.
- **Enable Tracking** controls scheduled scans for a product with a current source URL. **Comparison Quantity** is used to calculate both the target unit price and the unit price of future scans.
- In **Archived Sources**, use **Restore Source** when the product has no current source or **Replace with This Source** to archive the current one and switch back. Restoring a source pauses tracking. Turn on **Enable Tracking** in **Item Settings** and save to resume.
- A successfully parsed price that changes more than **80%** from that source's latest non-excluded price is marked **Suspicious** in **Recent Price History**, but is **saved immediately**, considered for the current lowest price, and eligible for the usual one-time target-price notification. An invalid/nonpositive price or a scraping failure is still rejected from price history and logged under **Scrape runs**. There is no Reviews approval page.
- **Delete** on a Suspicious row is a **soft deletion**. The row stays in `price_history` for audit; `scrape_results.review_status='Rejected'` and `reviewed_at` mark its exclusion (reusing the legacy rejected status for maximum database compatibility). It no longer counts as the active source price, the current lowest price is recalculated, and invalid snapshots are filtered from the lowest-price chart. Existing notification events are never removed or retracted, and this action never sends a notification.
- The existing database schema is unchanged, including prior pending/rejected reviews, which remain as historical scrape results. Older pending suspicious observations are **not retroactively approved**; the new rule applies to future scans.
- Manual price entry remains optional and does not send Windows notifications. There is no need to explain a failed scan or submit a replacement price.
- Back up `pricewatch.sqlite3` before switching releases. Stop both the local web app and scraper before copying the file.

### Run the Scraper Manually

```powershell
.\scheduler\bin\Release\net10.0\ScheduleManager.exe scrape
```

The C# entry point reads the configured SQLite database, sends jobs to the Playwright worker, and records the results. Pass a database path after `scrape` to run against a copy, or set `PRICEWATCH_SQLITE_PATH`. You can run it while the website is closed.

### Set Up Automatic Scraping (Windows)

For an existing installation, build with `dotnet build scheduler -c Release`. If the task still points to the old PowerShell launcher, open **Schedule** and select **Save schedule** to switch its action to C#. The manager recognizes the old definition and reuses its saved database path.

1. Start the website as your normal Windows user and open **Schedule**.
2. Choose **Every day** or **Selected weekdays**, choose the local Windows time, then select **Install schedule**.
3. Later, select **Save schedule** to change it. **Run now**, **Stop current run**, **Enable/Disable schedule** and **Delete scheduled task** are available from this page.

You no longer need to type any Task Scheduler commands. The scraper keeps running independently of the website once scheduled. The Windows user must be **signed in** under the default task setup. The site must run under the same user as the managed task, and the task is limited to `\PriceWatchLocalScraper`.

You can also save a daily schedule from the project folder.

```powershell
.\scheduler\bin\Release\net10.0\ScheduleManager.exe save 09:00 daily Monday
```

To change the database path, set `PRICEWATCH_SQLITE_PATH` before starting the website and save the schedule. To return to the default file, set it to `data/pricewatch.sqlite3` and save. Scheduled C# runs write stdout and stderr logs under `logs/` and return their exit code to Windows.

## Notes

- Data is stored in `data/pricewatch.sqlite3` by default. You can set `PRICEWATCH_SQLITE_PATH` to use another file.
- Schedule appears when the local API reports Windows scheduling support. Set `PRICEWATCH_SCHEDULER_ENABLED=0` and restart the local server to disable the tab and its API.
- Back up your SQLite file before upgrading or testing changes.
- The Email/SMTP/DPAPI code has been removed from this application. Any `local_email_settings` table from an older database is **left untouched but never read**; its password may remain in the database and older backups. You may remove it separately after backing up data if desired.
- The website binds to `127.0.0.1` and is intended for local use only. **Do not publish it over a reverse proxy, tunnel or LAN**: product and scheduler controls assume a trusted local user, not a multi-user login system.
- The local API checks the connection and `Host` and validates `Origin` for writes. The scheduler API launches a fixed C# executable, and the manager checks ownership before changing the PriceWatch task.
- Price alerts retain the original SQLite `price_alert_events` table and `best_price_state_id` unique constraint. Only newly scraped accepted best prices at or below the target produce notifications, at most once per best-price state. **Suspicious but valid prices are also accepted and can trigger the same Windows notification.** Previous Sent/Failed events are not resent and old prices are not backfilled. Manual price entries, source restoration and deletion/exclusion actions do not trigger notifications.
- Each scan with new eligible events submits **one summary Windows notification**, showing the first three items and a count of others. All alert events are listed in the **Notifications** tab. Notifications use the built-in Windows Forms `NotifyIcon`/Shell banner API (Windows 10 banner, Windows 11 may be transient); no SMTP, Windows App SDK, pywin32 or third-party PowerShell module is needed.
- Your Windows user must be signed in to an interactive desktop when the scheduled scraper runs. Windows Do Not Disturb/Focus Assist or per-app notification settings can suppress the banner; a successful call means submitted to Windows, **not guaranteed viewed**. Failed submissions are marked Failed and, as with the original mail behavior, are not automatically retried. Test with the **Send test notification** button before relying on alerts.
- The .NET worker checks every HTTP(S) redirect before fetching it, rejects local and non-public destinations and nonstandard ports, blocks Service Workers, WebSockets, downloads, images, media and fonts, and limits redirects, requests and response sizes. Each product source uses a fresh Firefox context. Check Scrape runs for errors after upgrading.
- These guards do **not** guarantee a hard OS network sandbox: a DNS rebinding race between validation and the actual HTTP connection is still possible. Prefer trusted public stores; for scraping hostile sites, add OS-level outbound firewall restrictions or a secure proxy.
- From the project folder, run `.\scheduler\bin\Release\net10.0\ScheduleManager.exe status` to check the task definition and status under the same Windows account as the website.
- See [DESIGN.md](DESIGN.md) for architecture and implementation details.

### Scheduler shows a task ownership mismatch

The Scheduler page checks that the Windows task named `PriceWatchLocalScraper` uses the expected launcher, working folder, signed-in Windows account, and non-elevated interactive logon. After saving a task, the page checks those details **before** showing success. The red notice includes a specific mismatch reason.

If a task created by an older version of PriceWatch shows a mismatch, first restart the local Vite server after updating the code and click **Refresh** on Schedule. If it still differs, open Windows Task Scheduler (`taskschd.msc`), locate `PriceWatchLocalScraper` in Task Scheduler Library, and verify its action and account. If it is indeed the old PriceWatch task, delete **only that task** from the Windows GUI, then use the Schedule page to install it again. This does not remove SQLite or scrape history. Do not delete an unfamiliar task solely because the name matches.

### Switching from Email to Windows notifications

1. Stop the local web server and any running scraper. Back up your existing SQLite database, then replace the source files without replacing `data/pricewatch.sqlite3` or your `.env`.
2. Start `npm run dev`; open **Notifications** and click **Send test notification** while logged into Windows. It does not add an alert event to SQLite.
3. Keep the existing Windows Schedule task or save it from **Schedule** to update the action. The scheduled scan submits the alert to the signed-in desktop. Check Windows notification settings if no banner appears.
4. Previously sent email events stay in `price_alert_events` and remain deduplicated; no new alert table or database migration is necessary. Prior `local_email_settings` data remains untouched but is not used.

To test from the Windows terminal:

```powershell
.\scheduler\bin\Release\net10.0\ScheduleManager.exe notification-test
```

The Windows Shell banner can be transient on Windows 11 and is not a guarantee of notification-center history. PriceWatch's Notifications page is the durable alert history.

### Tailwind refactor notes

- Tailwind 4 styling and readable multiline JSX are retained. This release also changes suspicious-price handling and source restoration as described above, without altering the existing SQLite schema or Windows Task Scheduler.
- `app/globals.css` declares Tailwind v4 and shared theme colors; `lib/ui.ts` contains repeated button, input, table and panel utility classes.
- `components/page-heading.tsx` centralizes recurring page headings. Individual pages keep their Tailwind utilities close to their JSX.
- Since styles are compiled during `npm run dev` / `npm run build`, **install Node dependencies first** (`npm install`); a network connection is required for the first install.

### Subscription feature removal

The Subscriptions page and item-type selector have been removed. Existing rows with `tracked_items.item_type='Subscription'` are preserved and now appear in the Products list, including their price history. New items are always stored as `Product`. The legacy `item_type` database column is retained for compatibility; no data migration is required.
