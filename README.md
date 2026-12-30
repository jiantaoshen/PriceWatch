# PriceWatch Local

> [!NOTE]
> **Development is on hold.** The main reason is that requiring keywords like `newitem:` doesn't fit how I want to use AI chat. I want a conversational workflow like Codex. I describe what I need, the assistant asks follow-up questions when necessary, and it uses the conversation so far to decide which tools to call and what arguments to pass.
>
> For example, I should be able to say “Lower the target for my hiking shoes by 20%.” The assistant would look up matching products, ask which pair I mean if several match, and show me the new target before I confirm the change.
>
> In the [LLamaSharp CPU benchmark](docs/qwen-tool-calling.md), Qwen3.5 4B passed 24 of 40 requests and Qwen3.5 9B passed 26. Neither model asked for clarification on any of the four ambiguous requests. That's too unreliable for edits and permanent deletions.
>
> My GTX 1650 has only 4 GB of VRAM, which limits my ability to test larger local models at interactive speeds. I'll revisit PriceWatch when I can try a more capable small model on this hardware, such as a 4B version of Qwen4 if one becomes available.

PriceWatch tracks product prices on Windows and includes a local AI chat. You can compare listed prices, schedule checks in Firefox, and get a desktop alert when a new best price meets your target. Chat runs a GGUF model on your computer and keeps conversations in a separate SQLite database.

Use [`newitem:`](docs/newitem.md) in Chat to preview a product and confirm it before saving. Chat cannot query your tracked products or run the scraper.

## Try the demo

With **Node.js 22.22 or later** and npm, run these commands from the repository root.

```sh
npm ci
npm run dev:demo
```

Open [PriceWatch](http://127.0.0.1:3000/). Follow the **Create a product** example from `newitem:` to confirmation. Select **View product** to inspect the sample lamp or change its target. The other examples show how to supply a missing name and adjust a price. Reloading resets demo edits.

| Feature | Static demo | Local Windows app |
| --- | --- | --- |
| Chat | Explore three read-only product creation examples | Chat with a local model and create products with `newitem:` |
| Products | Edit in-memory sample data | Save products, store details, targets, and history in SQLite |
| Scrape runs | Inspect sample results | Review real checks and errors by product |
| Notifications | Browse sample alerts | Test desktop notifications and review delivery history |
| Schedule | Preview a weekly task with disabled controls | Install, edit, run, stop, disable, or remove a Windows task |

## Run on Windows

On **Windows 11 x64**, install **Node.js 22.22+** and the **.NET 11 SDK x64**. Follow the [Windows setup guide](docs/setup.md) to prepare Firefox for scraping. For chat, place your [Qwen3.5 4B GGUF](docs/setup.md#model-for-local-chat) in `tools/llm/`. PriceWatch does not download model files automatically. You can explore product management before setting up either one.

```powershell
npm ci
npm run dev
```

The launcher starts Vite and both APIs. Open [Chat](http://127.0.0.1:3000/) or [Products](http://127.0.0.1:3000/product). The APIs create their databases on first launch. Press `Ctrl+C` to stop the local servers. Installed Windows tasks run independently while the task owner is signed in.

## Technology

| Area | Implementation |
| --- | --- |
| Frontend | React 19, React Router 8, Vite 8, TypeScript 7, Tailwind CSS 4, shadcn/ui, Base UI |
| Local services | C# and ASP.NET Core on .NET 11 |
| Price tracking | Microsoft.Data.Sqlite, Microsoft Playwright for Firefox, Windows Task Scheduler, Windows Forms notifications |
| Text chat | LLamaSharp, Qwen3.5 4B Q4_K_M GGUF by default, EF Core with SQLite |
| Tests | Node.js test runner and xUnit |

## Documentation

| Guide | What you will find |
| --- | --- |
| [Setup and troubleshooting](docs/setup.md) | Install dependencies, choose a model, configure storage, run tests, and deploy the demo |
| [System architecture](docs/architecture.md) | Service boundaries, routes, data flow, and where to change the code |
| [Price tracking](docs/pricewatch.md) | Prices, stores, scrape results, alerts, and scheduled checks |
| [Local AI chat](docs/ai-chat.md) | API contract, conversation history, retries, prompt caching, and regression tests |
| [Create a product from chat](docs/newitem.md) | Use `newitem:`, review a draft, confirm a save, or retry safely |
| [Engineering decisions](docs/decisions.md) | Why the stack changed and which trade-offs shaped the current design |
| [Qwen tool-calling benchmark](docs/qwen-tool-calling.md) | Accuracy, response times, failure cases, and a comparison of three chat architectures |
| [Historical benchmarks](docs/benchmarks.md) | Inference, prompt reuse, and speech experiments with hardware and test conditions |
