# Setup and troubleshooting

[Home](../README.md) · [Architecture](architecture.md) · [Price tracking](pricewatch.md) · [Local AI chat](ai-chat.md)

Run commands from the repository root in PowerShell. Choose the [static demo](#static-demo) to explore the interface with sample data, or the [Windows app](#windows-app) to keep data and use local services.

## Static demo

Install Node.js 22.22 or later with npm. Start the development server and open [the demo](http://127.0.0.1:3000/).

```powershell
npm ci
npm run dev:demo
```

The demo uses in-memory product data. Chat and Schedule are read-only. You can run it without .NET, SQLite files, Firefox, or a model. Stop the development server with `Ctrl+C` before previewing the production build on the same port.

```powershell
npm run build:demo
npm run preview:demo
```

For Vercel, use the repository root as the project directory. [vercel.json](../vercel.json) selects `npm run build:demo`, publishes `dist-demo/`, and rewrites deep links to the React app. [.vercelignore](../.vercelignore) includes the frontend feature directories. The static deployment needs no backend services or environment variables.

## Windows app

### Prerequisites

Use Windows 11 x64, the .NET 11 SDK x64, and Node.js 22.22 or later with npm. Git is useful for cloning and updating the repository. Check the installed tools and install frontend dependencies from the lockfile.

```powershell
dotnet --version
node --version
npm --version
git --version
npm ci
```

The launcher builds both backends and restores NuGet packages on the first run. For product management alone, continue to [storage](#storage) and [startup](#startup). Scraping needs Firefox and local inference needs a GGUF file.

### Firefox for scraping

Build the PriceWatch API, install the Playwright-managed Firefox binary, and check the worker. Use the same Windows account that will run scheduled checks.

```powershell
dotnet build backend/Api -c Release
dotnet backend/PlaywrightWorker/bin/Release/net11.0/PlaywrightWorker.dll --install-browser
.\backend\Api\bin\Release\net11.0\ScheduleManager.exe check-worker
```

Building the API also builds the worker. Repeat the browser installation when the Microsoft.Playwright package version changes. [Scheduling instructions](pricewatch.md#schedule-a-check) cover the Windows task itself.

### Model for local chat

Download [Qwen3 4B Instruct 2507 Q4_K_M GGUF](https://huggingface.co/fzhnk/qwen3-4b-instruct-2507-gguf/blob/main/qwen3-4b-instruct-2507-q4_K_M.gguf). Create the model directory if needed and save the file at the following path relative to the repository root.

```text
tools/llm/qwen3-4b-instruct-2507-q4_K_M.gguf
```

To use an existing model elsewhere, set its absolute path in the PowerShell session that will launch the app.

```powershell
$env:LLamaSharp__ModelPath = 'C:\models\qwen3-4b-instruct-2507-q4_K_M.gguf'
```

LLamaSharp loads the weights on the first chat request. The [health endpoint](http://127.0.0.1:3000/ai/health) reports whether the configured file exists. A successful health response alone does not establish that inference will succeed.

### Storage

| Default file | First launch and subsequent starts |
| --- | --- |
| `data/pricewatch.sqlite3` | The PriceWatch web API creates a missing database from the [embedded schema](../backend/Api/Data/SqliteSchema.sql). Initialization leaves any existing file untouched. |
| `data/ai-avatar.sqlite3` | The AI API creates its database and applies pending EF Core migrations. |

Existing trackers must match the [current schema](../backend/Api/Data/SqliteSchema.sql) before you start the app or run the scraper.

To reuse an existing tracker, stop the app and scraper before copying a consistent backup to the default location, or configure the original file path **before starting the app**. A typo in a missing path can cause the API to create an empty database there. Standalone and scheduled scrapes fail if their configured file is missing.

Keep the two files separate. Back them up before upgrades. Stop writers and use a SQLite-aware backup when journal or WAL files are present. Keep databases, models, and local configuration out of Git.

The AI service normally handles migrations. With the EF Core CLI installed, you can also apply chat migrations manually.

```powershell
dotnet ef database update --project backend/AiAvatar.Backend
```

### Configuration

Use [.env.example](../.env.example) as a reference. Set overrides in the shell or a root `.env.local` before running `npm run dev` or `npm run start`.

| Variable | Behavior |
| --- | --- |
| `PRICEWATCH_SQLITE_PATH` | Selects the tracker database. Relative paths resolve from the project root. Save the Windows schedule again to change its stored path. |
| `PRICEWATCH_SCHEDULER_ENABLED` | Set to `0` to hide Schedule and disable its local API. An already registered Windows task keeps its own enabled state. |
| `LLamaSharp__ModelPath` | Overrides the model path in [appsettings.json](../backend/AiAvatar.Backend/appsettings.json). Use an absolute path for this override. |
| `LLamaSharp__EnableThinking` | Qwen3.5 chat defaults to Thinking off. Set to `true` to use the model's default Thinking behavior. Reasoning counts toward the output limit. Product intent extraction keeps Thinking off. |
| `ChatModel__SystemPrompt` | Overrides the [default text chat instructions](../backend/AiAvatar.Backend/Options/ChatModelOptions.cs). The backend reserves space for this prompt when selecting history. Product extraction has separate instructions. |
| `VITE_API_BASE_URL` | Overrides the chat service URL in the local frontend. The default `/ai` goes through Vite. Values with the `VITE_` prefix are visible to the browser. |

The launcher reads `.env.local`. Standalone database checks and direct .NET commands read process environment variables. Set `$env:PRICEWATCH_SQLITE_PATH` in the terminal running those commands when using a custom database. Standalone `npm run dev:ai` starts just the AI API and also bypasses the shared launcher.

### Startup

```powershell
npm run dev
```

Open [Chat](http://127.0.0.1:3000/) or [Products](http://127.0.0.1:3000/product). The [launcher](../scripts/serve.mts) waits for both APIs before starting Vite. Stop all three processes with `Ctrl+C`. Restart after changing C# or service configuration.

To preview the production frontend from `dist/` with both local APIs, stop the development server first.

```powershell
npm run build
npm run start
```

## Verify

Run the frontend checks and the three .NET test projects. The chat unit tests also run separately with `npm run test:chat`. The [chat regression matrix](ai-chat.md#regression-matrix) explains what those tests protect.

```powershell
npm run typecheck
npm run test:frontend
npm run build
npm run build:demo
dotnet run --project tests -c Release
dotnet run --project backend/PlaywrightWorker.Tests -c Release
dotnet run --project backend/AiAvatar.Backend.Tests -c Release
```

After the first local startup on Windows, both npm commands run the [C# database verifier](../backend/Api/Data/DatabaseVerifier.cs) from the repository root and open the tracker database read-only.

- `npm run check:db` runs `ScheduleManager.exe check-db` to check integrity, foreign keys, and row counts for the eight tracker tables.
- `npm run smoke:db` runs `ScheduleManager.exe smoke-db` to create a temporary SQLite backup including committed WAL changes. It creates a test product with a store and URL, saves a simulated scrape on that copy, checks the result and foreign keys, then removes the copy.

For an integrated Windows check, stop the local app and ensure the tracker database and Firefox are present.

```powershell
dotnet build backend/Api -c Release
.\backend\Api\bin\Release\net11.0\ScheduleManager.exe verify
```

The [verifier](../backend/Api/ProjectVerifier.cs) checks the worker, runs the worker and tracker tests, checks the database, builds the local frontend, checks TypeScript, and verifies that any installed task belongs to the current user and uses the [.NET 11 launcher](pricewatch.md#how-windows-runs-the-task). Run the AI tests, frontend tests, and demo build separately.

## Troubleshooting

| Symptom | Next check |
| --- | --- |
| Port 3000 is busy | Stop the other local or demo server. Vite uses a fixed port. Check ports 5057 and 5191 if the launcher reports an API failure. |
| Chat shows `no ai model connected` | Check `modelInstalled` and `modelMessage` in [AI health](http://127.0.0.1:3000/ai/health), verify the path, and read the AI backend logs. |
| Products appear empty after a move | Verify the resolved database path before adding data. Check the path stored in the Windows task too. |
| Schedule cannot save | Run `check-worker`, check the database path, and confirm the signed-in user owns the task. |
| Frontend dependencies are inconsistent | Run `npm ci` to recreate the installed dependencies from [package-lock.json](../package-lock.json). |
