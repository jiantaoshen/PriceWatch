### Title: Replace `Recent Price History` Table with Summary Price Metrics

**User Story:**
> **As a** user,\
> **I want to** view `Current price`, `Previous price`, and `Lowest price` in a single summary card,\
> **So that** I can see the latest price change and the historical low at a glance.

**Acceptance Criteria:**
- Remove the `Recent Price History` table and its pagination from the product details page.
- Show one card with three equally spaced columns on desktop and mobile. From left to right, display `Current price`, `Previous price`, and `Lowest price`.
- Show `—` for each unavailable price.
- Store `current_price`, `previous_price`, and `lowest_price` on `tracked_items` and return them through the existing product details API.
- Show the latest valid price for the product's current store and URL. If either changes, show `—` for `Current price` until the next successful scrape.
- Show the price immediately before the most recent price change as the previous price. Repeated observations of the same price preserve this value.
- Keep the lowest price across the product's entire recorded history, including prices from previous stores and URLs.
- Preserve all three metrics when a scrape fails.
- Keep the `Lowest Price History` chart and existing price alert behavior.
- Remove the separate recent price history endpoint, its frontend and backend code, and obsolete tests.

**Notes for Dev/QA:**
- Add a nullable `lowest_price` column using the same storage type and precision as the other prices. Provide a standalone SQL script to populate it from `best_price_states` for existing products.
- Update the metrics in the same transaction that records the scrape. Read them directly from the item without scanning history on the client or issuing additional queries for the card.
- Continue using `best_price_states` for the chart and alert deduplication. Preserve price history, best-price states and notification records.
- Test new products, repeated prices, increases, decreases, and failed scrapes. For prices of 120, 100, 100 and 110, the card should show 110, 100 and 100. A subsequent failed check should keep those values.
- Change the store or URL and verify that the card shows `—`, 100 and 100 until a successful scrape. Archiving and restoring the product should preserve all three values.
