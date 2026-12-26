# Engineering decisions

[Home](../README.md) · [Current architecture](architecture.md) · [Historical benchmarks](benchmarks.md)

These notes explain how the price tracker and the earlier AI avatar project became one Windows application. The [setup guide](setup.md) lists the dependencies used today.

## Frontend

### Next.js to React and Vite

Both projects originally used Next.js. The local interfaces had no requirement for search indexing or server-side rendering. Vite simplified the development server and production build. React Router now owns navigation. The same frontend can also be published as a static demo, with route rewrites for direct links.

### Shared interface and feature folders

Chat and PriceWatch initially had separate frontend setups. A single Vite project now owns the header, routing, page width, theme, and development command. Chat occupies `/` and the product list moved to `/product`. The two backend services retained separate URLs and storage.

As the app grew, feature-specific hooks and types ended up in different parts of the tree. Grouping them under `features/` makes a change to one domain easier to follow. The Schedule refactor separated task state and requests from the status panel and form. Files have focused responsibilities without a fixed line-count limit.

Both APIs use Problem Details. The HTTP helpers also accept the legacy `error` field and hide raw proxy diagnostics. Explicit domain types replaced the frontend's generic `Row` dictionary so TypeScript can catch misspelled fields. Shared types still account for decimal text returned by SQLite and numbers used by the demo.

### Custom controls to shadcn/ui and Tailwind CSS

The earlier interface had custom React controls and five `app/classic-*.css` files. Repeated button, table, popover, and pagination styles made updates difficult to coordinate. Tailwind CSS 4 and shared shadcn/ui components replaced those stylesheets. The `@tailwindcss/vite` plugin compiles [the shared theme and utilities](../app/globals.css) for both the local app and static demo.

Chat now uses the same cool white background, light blue borders, and blue-gray brand palette as PriceWatch. **Send** and **Run now** use `bg-brand` through the shared button. Secondary and destructive actions keep distinct visual treatments.

### Static portfolio demo

The public demo must work on a visitor's computer without Windows services, a private database, or a downloaded model. Product changes stay in memory and disappear on reload. Chat demonstrates product creation with read-only examples and makes no requests to local services.

Schedule briefly simulated task execution and updated scrape history. The current demo keeps the local layout and disables all task controls. The sample status and history can be inspected without suggesting that a scrape actually ran.

## PriceWatch

### Python and helper scripts to C#

The original Windows workflow used Python with PowerShell and batch helpers. Moving orchestration to C# lets the API manage Task Scheduler directly and use Windows Forms for desktop alerts. Firefox automation remains in a separate Playwright worker. The scheduler launches a C# executable, so the website can close between runs.

PriceWatch manages only tasks that run this installation's .NET 11 executable with a single database path. The app checks the working directory, Windows account and privileges before allowing changes. Tasks with a different launch action remain under Windows Task Scheduler's control.

### Email to Windows desktop notifications

Price checks run on the user's own Windows machine. Desktop notifications removed the need to configure an email service. The trade-off is that the default task requires a signed-in user and Windows can suppress banners.

The original event table remains in use. A unique claim for each best-price state covers historical email events as well as desktop submissions. This prevents duplicate alerts for a previously processed state, including one whose desktop submission failed.

### Immediate recording of suspicious prices

An earlier workflow held suspicious observations for review. A large discount can be genuine and short-lived. The current rule records a valid price immediately, flags a unit-price change greater than 80%, and allows eligible alerts. Invalid prices remain failures. Historical pending reviews are preserved, and excluded observations retain an audit trail. The details page shows status without a per-row action column.

### Separate databases and first launch

The tracker and scraper share a file so the scheduled executable can work independently. Chat has its own EF Core database and migration lifecycle. This keeps inference telemetry and conversations separate from product records.

The original tracker installation required a preexisting SQLite file. The web API now initializes a missing database from the embedded schema and publishes the completed file without overwriting an existing one. A scheduled job still reports a missing database as an error. This distinction helps reveal a moved database or stale task path.

## Local AI

### Ollama to LLamaSharp

The project kept the Qwen3 4B Instruct 2507 Q4_K_M GGUF and moved inference into the .NET backend. LLamaSharp ships through NuGet, eliminating a separate Ollama installation and service. The [provider measurements](benchmarks.md#raw-inference) show trade-offs across cold load, first text, and throughput. Simpler deployment was the primary reason for the change.

### Reusing the prompt prefix

The first LLamaSharp version retained weights but created a new inference context on every turn. It recomputed the system prompt and conversation history. Ollama reused the shared prompt prefix, which exposed a substantial follow-up latency regression.

The generator now keeps one native context and reuses matching tokens only after the previous turn commits. In the [recorded prompt experiment](benchmarks.md#prompt-reuse), reusing **583 of 611 tokens** reduced time to first token from **11.49 s to 0.77 s** with the model already loaded. The current [cache policy](ai-chat.md#context-and-cache-behavior) also handles cancellation and shifting history windows.

### Model output and application control

Ordinary chat generates plain text. Removing the avatar controls shortens the system prompt and frees more of the context window for conversation history. Product creation still uses a separate JSON grammar to extract requested edits. The application validates those edits and requires confirmation before saving. Stable turn IDs and atomic commits let a client retry after a lost response. The frontend keeps a newer draft if the previous request fails.

### Speech synthesis

The earlier avatar interface prioritized low latency for spoken replies. [Kokoro measured a median real-time factor of 0.287, compared with 2.507 for CosyVoice3](benchmarks.md#speech-synthesis). Preset voices and small speaking-rate adjustments provided enough expression for that prototype.

CosyVoice3 offered reference-audio voice cloning, explicit emotion instructions, and languages beyond English and Chinese. Those capabilities were outside the prototype's requirements. Choosing Kokoro removed the separate CosyVoice3 Python inference service and its dependencies.

The project later moved to a text-only conversation log and removed the illustrated dialogue view, speech generation, and playback. The historical [four-turn playback measurements](benchmarks.md#four-turn-dialogue-and-playback) remain available for comparison. Current setup requires no speech engine.
