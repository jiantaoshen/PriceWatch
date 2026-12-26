### Title: Remove `Suspicious` from Product Scraping Results

**User Story:**
> **As a** user,  
> **I want to** see only `Success` or `Failed` for each product price check,  
> **So that** I can quickly tell whether the scraper retrieved a valid price.

**Acceptance Criteria:**
- Record `Success` whenever the scraper retrieves a valid price, even if it rises or falls by more than 80%. Save the price and apply the existing lowest-price and target-price alert rules.
- Record `Failed` when the request or extraction fails, or when the price is missing, invalid, zero or negative. Show the failure reason and leave price history unchanged.
- Show successful automated checks as `Success` in product price history and scrape results. Remove `Suspicious` badges, explanations and counts from the UI and demo.
- Convert existing `Suspicious` results to `Success` and add each run's previous suspicious count to its success count. Preserve run totals, recorded prices, existing exclusions and alert history.
- Remove the price-change threshold, suspicious reasons and counters from the scraping logic, API responses and database.

**Notes for Dev/QA:
- The two statuses apply to individual automated checks. Keep run-level statuses such as `Running` and `Partial` unchanged. Manual prices and historical exclusions are separate from scrape outcomes.
- Test large price changes in both directions, a failed extraction and a run with mixed results. Confirm that migrating historical results does not resend alerts.
