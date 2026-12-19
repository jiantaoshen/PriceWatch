# PriceWatch Local

**********
## Decision

### Frontend: Next.js -> Vite

PriceWatch is a local web app and does not need server-side rendering or search engine indexing. Vite provides a simpler setup for developing and building the React frontend.

### Backend: Python -> C#

PriceWatch runs on Windows. The C# implementation integrates directly with Windows Task Scheduler and uses Windows Forms for desktop notifications. This removes the need for the separate PowerShell and batch scripts used by the previous implementation.

### UI: Custom React Components -> shadcn/ui

Reusable shadcn/ui components make common controls such as buttons, popovers, and pagination more consistent and easier to maintain.

### Switching from Email to Windows Notifications

PriceWatch runs scheduled scrapes on your Windows PC while you’re signed in. When a tracked price reaches or falls below its target, PriceWatch displays a notification directly on your desktop. This keeps price alerts on the same device that runs the scraper and eliminates email setup.

**********

PriceWatch is a local price-tracking app. It monitors product prices, shows price history, and displays Windows desktop alerts when a new best price meets your target. The website and scraper share one SQLite database, so the scraper can run even when the website is closed.

## Tech Stack

| Part | Technology |
| --- | --- |
| Web app | Vite 8, React 19, React Router 8, TypeScript 7|
| Local web API | ASP.NET Core (.NET 11), with business rules in `backend/Api/` |
| Styling | Tailwind CSS 4, with shared utility groups and readable multiline TSX |
| Database | SQLite via `Microsoft.Data.Sqlite` |
| Scraper | C# (.NET 11), Microsoft.Playwright (NuGet), Firefox |
| Scrape orchestration | C# (SQLite, run locking and alert submission) |
| Notifications | C# Windows Forms `NotifyIcon` |
| Scheduling | Windows Task Scheduler, C# schedule manager and scrape launcher |

Vite serves the frontend on `127.0.0.1:3000` and proxies same-origin `/api` requests to ASP.NET Core on `127.0.0.1:5057`. The API reads and writes the existing SQLite file and manages the Windows scheduled task. The Playwright worker lives in `backend/PlaywrightWorker/` and runs in its own process.

The home page (`/`) loads the chat from `app/pages/chat.tsx`. Open **Products** in the header to go to the price tracker at `/product`. The chat API runs separately in `backend/AiAvatar.Backend/` on `http://localhost:5191`. Start it with `npm run dev:ai` in a second terminal alongside `npm run dev`. The chat API creates `data/ai-avatar.sqlite3` on startup, while PriceWatch uses `data/pricewatch.sqlite3`.

Set `LLamaSharp__ModelPath` to an absolute path to your GGUF model before starting the chat API, or place the default model at `tools/llm/models/qwen3-4b-instruct-2507-q4_k_m.gguf`. The frontend checks `/health` for the configured model name and uses `telemetry.model` on new replies. Archived replies expose the original model name when available. Set `VITE_API_BASE_URL` in the root `.env.local` if the chat API runs at a different address. Run the chat frontend tests with `npm run test:chat`.

The frontend now uses **Tailwind CSS 4**. The old `app/classic-*.css` files were removed. See [STYLE_GUIDE.md](STYLE_GUIDE.md) for the file layout, utility conventions, and examples.

## Getting Started

**Requirements:** Windows, Node.js 22.22 or later, the .NET 11 SDK, and the existing `pricewatch.sqlite3` database.

1. Extract the project into a new folder. Copy your latest SQLite database to `data/pricewatch.sqlite3`. Stop other programs writing to the database before copying it.
2. Open a terminal in the project folder and install dependencies:

   ```powershell
   npm install
   dotnet build backend/Api -c Release
   dotnet backend/PlaywrightWorker/bin/Release/net11.0/PlaywrightWorker.dll --install-browser
   .\backend\Api\bin\Release\net11.0\ScheduleManager.exe check-worker
   ```

   Building the API also builds the Playwright worker. Run the Firefox installation as the Windows user who runs the scraper and repeat it when the Playwright package version changes.

3. Check the database and start the website:

   ```powershell
   npm run check:db
   npm run dev
   ```

4. Open **http://127.0.0.1:3000**. `npm run dev` starts both the backend and Vite. Restart it after editing C# code.

To preview the local app's production build on this PC, run `npm run build` and `npm run start`. Vite writes the browser assets to `dist/`.

After setup, run the browser, database, test, build and scheduler checks from the project folder.

```powershell
dotnet run --project backend/Api -c Release -- verify
```

## Portfolio Demo

Run `npm ci` and `npm run dev:demo`, then open **http://127.0.0.1:3000**. The demo uses sample products, price history, scrape runs, and alerts. Visitors can search, sort, add, edit, archive and restore products, and exclude suspicious sample prices. Edits live in the current page's memory and reset on reload. Scraping, scheduling, desktop notifications, and permanent saving are available in the local app.

Run `npm run build:demo` and `npm run preview:demo` to try the static production build. For Vercel, import the repository with its root as the project directory. [vercel.json](vercel.json) selects the demo build, serves `dist-demo/`, and handles direct links to frontend pages. The Vercel project needs no environment variables, database, or .NET runtime.

## Using PriceWatch

Use the tabs on the price tracker:

- **Chat:** Return to the avatar chat home page.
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
.\backend\Api\bin\Release\net11.0\ScheduleManager.exe scrape
```

The C# entry point reads the configured SQLite database, sends jobs to the Playwright worker, and records the results. Pass a database path after `scrape` to run against a copy, or set `PRICEWATCH_SQLITE_PATH`. You can run it while the website is closed.

### Set Up Automatic Scraping (Windows)

For an existing installation, open **Schedule** and select **Save schedule** to update a task that still points to the previous C# or PowerShell launcher. The manager recognizes both older definitions and reuses the saved database path and enabled state.

1. Start the website as your normal Windows user and open **Schedule**.
2. Choose **Every day** or **Selected weekdays**, choose the local Windows time, then select **Install schedule**.
3. Later, select **Save schedule** to change it. **Run now**, **Stop current run**, **Enable/Disable schedule** and **Delete scheduled task** are available from this page.

You no longer need to type any Task Scheduler commands. The scraper keeps running independently of the website once scheduled. The Windows user must be **signed in** under the default task setup. The site must run under the same user as the managed task, and the task is limited to `\PriceWatchLocalScraper`.

You can also save a daily schedule from the project folder.

```powershell
.\backend\Api\bin\Release\net11.0\ScheduleManager.exe save 09:00 daily Monday
```

To change the database path, set `PRICEWATCH_SQLITE_PATH` before starting the website and save the schedule. To return to the default file, set it to `data/pricewatch.sqlite3` and save. Scheduled C# runs write stdout and stderr logs under `logs/` and return their exit code to Windows.


