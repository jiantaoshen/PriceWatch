# System architecture

[Home](../README.md) · [Setup](setup.md) · [Price tracking](pricewatch.md) · [AI chat](ai-chat.md) · [Decisions](decisions.md)

One React application serves two independent local services. PriceWatch owns product data, scheduled checks, and notifications. The AI service owns conversations, model inference, and inference telemetry. Each service writes to its own SQLite file.

## Local processes

```mermaid
flowchart TD
    UI["React and Vite · 127.0.0.1:3000"]
    Price["PriceWatch API · 127.0.0.1:5057"]
    AI["AI API · 127.0.0.1:5191"]
    Task["Windows Task Scheduler"]
    Runner["ScheduleManager.exe · scrape runner"]
    Worker["Playwright worker · Firefox"]
    Prices[("pricewatch.sqlite3")]
    Chat[("ai-avatar.sqlite3")]
    UI -->|/api| Price
    UI -->|/ai| AI
    Price --> Prices
    Price -->|register or control task| Task
    Task -->|launch-scrape| Runner
    Runner <-->|UTF-8 JSON| Worker
    Runner --> Prices
    Runner --> Alerts["Windows desktop alerts"]
    AI --> Chat
    AI --> Model["LLamaSharp · local GGUF"]
```

[The TypeScript launcher](../scripts/serve.mts) runs directly in Node.js, builds both .NET projects in Release mode and starts the two APIs. It polls `/api/capabilities` and `/health` before starting Vite. Model loading happens later, on the first inference request. If a managed backend exits, the launcher stops the other processes.

[Vite](../vite.config.ts) forwards `/api` unchanged to PriceWatch and strips the `/ai` prefix before forwarding to the AI API. For example, `GET /ai/health` reaches `GET /health` on port 5191. The scheduled runner and browser worker can operate while Vite and both APIs are stopped.

## Routes and feature ownership

[main.tsx](../app/main.tsx) mounts React. [routes.tsx](../app/routes.tsx) maps URLs to [pages](../app/pages). [layout.tsx](../app/layout.tsx) owns the shared header, main content container, demo banner, and capability lookup.

| Route | Feature | Responsibility |
| --- | --- | --- |
| `/` | [chat](../features/chat) | Conversation archive, log, composer, and request lifecycle |
| `/product` | [products](../features/products) | Add items, filter, search, sort, and compare prices |
| `/items/:id` | [products](../features/products/components) | Item settings, archive and restore, lowest-price chart, and paginated history |
| `/runs` | [runs](../features/runs) | Scrape summaries and individual results |
| `/notifications` | [notifications](../features/notifications) | Alert history and local test notification |
| `/schedule` | [schedule](../features/schedule) | Task status, controls, recurrence, and time settings |

### Frontend conventions

- Keep page composition in `app/pages/`. Group business components, hooks, and API types under `features/<feature>/`. Use kebab-case filenames, PascalCase component names, `@/` for cross-module imports, and relative paths for nearby files.
- Keep shared controls in [components/ui](../components/ui). [Global CSS](../app/globals.css) defines the cool background, pale blue borders, and `#5576a3` brand color. Primary actions such as **Send** and **Run now** use the shared [Button](../components/ui/button.tsx) brand variant. Feature layouts use local Tailwind classes.
- [lib/http.ts](../lib/http.ts) handles HTTP status codes, JSON and Problem Details responses, cancellation signals, and JSON POST options. The raw response helper supports empty responses such as a successful conversation deletion.
- [lib/api.ts](../lib/api.ts) provides PriceWatch queries and demo refresh subscriptions. [MutationForm](../components/mutation-form.tsx) submits form data and checks the origin of the returned redirect. [Chat requests](../features/chat/api.ts) use the same HTTP helpers with a separate base URL.
- [Shared contracts](../lib/contracts.ts) cover pagination, capabilities, IDs, and decimal values. Tracker queries return decimal text from SQLite while sample fixtures can use numbers. Define domain fields in each feature's `types.ts`.

### Schedule example

[ScheduleControl](../features/schedule/schedule-control.tsx) composes [ScheduleStatus](../features/schedule/schedule-status.tsx) and [ScheduleForm](../features/schedule/schedule-form.tsx). [useSchedule](../features/schedule/use-schedule.ts) owns the draft, validation, task state, and operation feedback. A revision counter prevents an earlier status request from overwriting a later change. [The schedule client](../features/schedule/api.ts) reads and writes `/api/scheduler`.

The CLI and HTTP API share [schedule validation](../backend/Api/Scheduling/ScheduleCommand.cs) and the C# 15 [ScheduleResult union](../backend/Api/Scheduling/ScheduleResult.cs). A status query returns the task state even when the task is missing or belongs to another installation. For writes, the API returns Problem Details with HTTP 400 for invalid input, 404 when a required task is missing, or 409 when the task is unmanaged or changed during setup. The CLI writes these errors to standard error and exits with code 1. Windows, file, XML, and worker failures propagate as exceptions to the calling interface.

## Backend boundaries

| Area | Entry points and responsibilities |
| --- | --- |
| PriceWatch API | [Program.cs](../backend/Api/Program.cs) selects web, CLI, or verification mode. [LocalApi.cs](../backend/Api/LocalApi.cs) registers routes, checks requests, and dispatches operations. |
| Tracker storage | [Data](../backend/Api/Data) contains initialization, SQL queries, mutations, transactions, and price calculations. [The schema](../backend/Api/Data/SqliteSchema.sql) defines the eight business tables and their indexes. |
| Scheduling | [Scheduling](../backend/Api/Scheduling) validates task definitions and operations, registers the managed Windows task, and submits desktop notifications. |
| Scraping | [Scraping](../backend/Api/Scraping) locks a run, selects sources, launches the worker, records results, and evaluates alerts. The [worker](../backend/PlaywrightWorker) owns Firefox, request filtering, and extraction. |
| AI API | [Program.cs](../backend/AiAvatar.Backend/Program.cs) registers services and migrations. [Endpoints](../backend/AiAvatar.Backend/Endpoints) handle HTTP. [Services](../backend/AiAvatar.Backend/Services) own validation, context selection, concurrency, generation, and persistence. |

### Storage and compatibility

PriceWatch uses `Microsoft.Data.Sqlite` with parameterized values, foreign keys, short write transactions, and a 15-second default timeout. A separate lock file prevents overlapping scrapes of the same database. The tracker does not enable WAL. The AI service uses EF Core migrations and enables WAL for its own database.

[PriceMutations](../backend/Api/Data/PriceMutations.cs) commits a form or chat write only when it returns `MutationSucceeded`. Invalid input, missing records, and conflicts roll back the entire write and return HTTP 400, 404, or 409.

Both APIs return `application/problem+json` for HTTP errors. Use `status`, `title`, and `detail` for the public error and `traceId` to correlate it with diagnostics. The [PriceWatch handler](../backend/Api/Infrastructure/ApiExceptionHandler.cs) and [AI handler](../backend/AiAvatar.Backend/Infrastructure/ApiExceptionHandler.cs) log unexpected exceptions and return a generic message for HTTP 500. The AI API reports recognized model failures as HTTP 503 and inference deadlines as HTTP 504.

| PriceWatch tables | Contents |
| --- | --- |
| `tracked_items`, `item_sources` | Product settings, targets, current and archived sources |
| `scrape_runs`, `scrape_results` | Execution summaries and individual attempts, including failed checks |
| `price_history` | Recorded prices, quantities, units, and observation times |
| `best_price_states`, `best_price_state_sources` | Best unit prices and the sources behind each state |
| `price_alert_events` | Notification claims and delivery outcomes |

Migrated databases can also contain `local_email_settings` and `migration_audit`. The app leaves legacy email settings alone. The migration audit describes the original export and does not track later edits.

### Local access and worker limits

The shared launcher binds the frontend and both services to loopback. PriceWatch checks the connection address and Host, validates the Origin for writes, and limits request sizes. The AI service permits the configured local frontend origins on port 3000.

The worker creates a browser context per source, blocks service workers, WebSockets, and downloads, and limits requests, redirects, and response sizes. [GuardedRoutes](../backend/PlaywrightWorker/GuardedRoutes.cs) sets `MaxRedirects = 0` for manual redirect handling. [PublicNetworkGuard](../backend/PlaywrightWorker/PublicNetworkGuard.cs) checks addresses at each hop. DNS resolution and the eventual network connection are separate operations, so an address can change between them.

## Static demo

Demo mode disables the Vite API proxies. [PriceWatch fixtures](../lib/demo) support in-memory product changes and read-only scheduling. [Product creation examples](../features/chat/demo.ts) share a [fictional catalog](../lib/demo/catalog.ts) with Products so each confirmation links to its sample listing. The demo has no connection to a visitor's local services. Refreshing the page recreates the sample state.

When adding a route, update the router, navigation, and [Vercel rewrites](../vercel.json). Check [.vercelignore](../.vercelignore) if adding a new top-level source directory. Update the ownership table and [verification guide](setup.md#verify) when a module or test moves.
