# Price tracking

[Home](../README.md) · [Windows setup](setup.md#windows-app) · [Architecture](architecture.md)

Use **Products** to record what you want to buy, where to check it, and how much you want to pay per unit. The local scraper checks active sources even when the website is closed. The static demo uses sample prices and resets edits on reload.

## Track a product

1. Open **Products** and expand **Add Item**. Enter the product name, currency, optional target price, comparison quantity, and unit.
2. Enter a store and product URL for automatic checks. Select **Enable Tracking**, then **Add**.
3. Open the product and expand **Item Settings** to edit it. Select **Save Changes**. Changing the store or URL archives the previous source and keeps its history.
4. Use **Below target**, **Price drops**, or **Price increases** to narrow the list. Open the product to compare its **Lowest Price History** chart with the individual observations under **Recent Price History**.

**Lowest Price History** shows the complete history of eligible lowest unit prices. The line steps when the price changes. If the last recorded price is still current, the line continues horizontally to **Today**. The dot marks the last actual record. Hover over the endpoint to see when that price was recorded. Archived items and items without a current price end at the last record. The dashed line marks your current target per unit.

### Compare equivalent quantities

Enter the target for the entire package. PriceWatch divides the target and each future scraped price by **Comparison Quantity**. Use the same unit across packages you want to compare.

| Coffee package | Comparison quantity in kg | Package price | Price per kg |
| --- | ---: | ---: | ---: |
| 500 g | 0.5 | 119 SEK | 238 SEK |
| 750 g | 0.75 | 165 SEK | 220 SEK |

For the first package, a target of 120 SEK translates to 240 SEK/kg. A new qualifying automatic price of 238 SEK/kg can trigger an alert. Changing the comparison quantity affects future checks. Earlier records keep their recorded quantities.

### Archive and restore

The editor manages one current source per product. Archived sources retain history and no longer contribute to the current best price. **Archive Item** pauses tracking. To bring an item back, open **Archived**, select the item, and choose **Restore item**. Re-enable tracking explicitly when ready.

The local API also supports restoring a source, replacing the current source with an archived one, recording a manual price, and excluding a suspicious price. These operations remain in [PriceMutations](../backend/Api/Data/PriceMutations.cs). The current item page has no buttons for them. Restoring a source leaves tracking off. Manual prices do not send desktop alerts.

## Schedule a check

Prepare [Firefox](setup.md#firefox-for-scraping) first. Use the Windows account that will own the task.

1. Open **Schedule** in the local app.
2. Choose **Every day** or **Selected weekdays**. For a weekly schedule, choose at least one day. Enter the local Windows time.
3. Choose **Install schedule**. Use **Save schedule** for later changes. The manager checks the database, worker, Firefox installation, and task ownership before registering or updating the task.
4. Select **Run now** to request a check. Use **Refresh** to read the Windows task state and **Scrape runs** to inspect actual results.

**Stop current run** can leave partial work. **Disable schedule** pauses automatic launches. **Delete scheduled task** removes the task and preserves the database. Demo controls are disabled and cannot launch or modify a task.

### How Windows runs the task

The managed task is `\PriceWatchLocalScraper`. Windows uses the current user's interactive session, least privilege, and the `IgnoreNew` policy for overlapping launches. The owner must be signed in. Closing the website does not stop future scheduled runs.

The task runs `backend/Api/bin/Release/net11.0/ScheduleManager.exe` from the project root with the arguments `launch-scrape "<absolute database path>"`. The launcher records stdout, stderr, and exit status under `logs/` and returns the exit code to Windows. Check `logs/scheduler.log` when Windows reports a failed launch.

**Save schedule** preserves the enabled state and the stored database path unless `PRICEWATCH_SQLITE_PATH` overrides the path. To switch paths, set the variable, restart the local app, and save again. To switch back, explicitly set `data/pricewatch.sqlite3` and save.

If the existing task uses a different launcher, arguments, working directory or Windows account, PriceWatch shows the mismatch and blocks changes. Review the task in Windows Task Scheduler. If it belongs to an earlier installation, record its schedule and database path before replacing it. The app cannot upgrade it in place.

### Optional command line

Run commands from the repository root after a Release build. The following command uses the configured database. To check a copy instead, append the path to the existing copy after `scrape`. A manual scrape can send real desktop alerts.

```powershell
.\backend\Api\bin\Release\net11.0\ScheduleManager.exe scrape
```

The following example registers or updates a daily 09:00 task. The parser requires a weekday argument even for daily schedules. For a weekly schedule, use `weekly Monday,Wednesday,Friday` in place of `daily Monday`.

```powershell
.\backend\Api\bin\Release\net11.0\ScheduleManager.exe save 09:00 daily Monday
```

## Understand scrape results

[ScrapeRunner](../backend/Api/Scraping/ScrapeRunner.cs) selects unarchived, tracked products with active source URLs. With no eligible sources it exits without adding a run. Otherwise, open **Scrape runs** and select a run to see outcomes by source.

| Source result | What PriceWatch records |
| --- | --- |
| `Success` | A valid price enters history and updates the best-price calculation. |
| `Suspicious` | A valid unit price changed by **more than 80%** from that source's latest eligible unit price. PriceWatch saves it immediately and includes it in price calculations and possible alerts. Exactly 80% does not trigger this flag. |
| `Failed` | The request failed, extraction failed, or the price was invalid or nonpositive. The result records the failure without adding a history price. |

A completed run with accepted and failed prices ends as `Partial`. Suspicious prices count as accepted. A run with only failures ends as `Failed`. If the worker fails or times out, each source records the batch failure. `Worker returned no result` means a valid worker response omitted that source.

If processing stops before the summary is saved, PriceWatch tries to mark the run as `Failed` and record its finish time. It keeps committed prices and counts unfinished sources as failed, even when their individual results could not be saved. If SQLite also rejects the summary update, the run may still show `Running`. Check the scrape stderr log for both errors. Notification or logging failures after the summary is saved leave the recorded run status unchanged.

[PriceStore](../backend/Api/Data/PriceStore.cs) compares prices against each source's latest non-excluded observation. A historical exclusion uses `scrape_results.review_status = 'Rejected'` and `reviewed_at`. The **Excluded** row stays visible for audit. The current price and lowest-price chart use eligible records. Exclusion preserves earlier alerts. Legacy pending reviews stay in scrape results without retroactive approval.

## Desktop notifications

After a scrape, [PriceAlerts](../backend/Api/Scraping/PriceAlerts.cs) checks the latest automatic best-price state created during that run. The item must still be active and tracked, its current unit price must match the state, and that price must be **at or below** its target unit price.

PriceWatch claims each eligible `best_price_state_id` once with `INSERT OR IGNORE`. A new claim starts as `Pending`. Existing claims, including historical email events and failed submissions, prevent duplicate alerts for that state.

Windows receives at most one summary per run. It lists up to three products with prices and targets. `Sent` means the app submitted the notification through `NotifyIcon.ShowBalloonTip`. Windows can suppress banners, including during Do Not Disturb. A delivery error records `Failed` and preserves the scrape results.

Open **Notifications** to inspect history or choose **Send test notification**. The test uses the same desktop mechanism without adding a database event. The equivalent CLI command is `.\backend\Api\bin\Release\net11.0\ScheduleManager.exe notification-test`.

The notification form displays a delivery failure inline. Scrape and notification history show public messages, including for older records that contain raw exceptions. For diagnostics, check the terminal or the scheduled run's stderr log. Existing database records are left unchanged.
