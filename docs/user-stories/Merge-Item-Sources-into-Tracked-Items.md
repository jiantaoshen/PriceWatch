### Title: Merge `item_sources` into `tracked_items`

**User Story:**
> **As a** user,\
> **I want to** manage the store, URL, and note directly on each product,\
> **So that** I can change where I track a product without managing separate sources or losing its price history.

**Acceptance Criteria:**
- Each product has at most one current store, URL, and note. Product creation, editing, search, and chat use these fields directly.
- Only unarchived products with a usable URL are eligible for automated scraping. Archiving and restoring a product preserves its listing.
- Changing the store or URL clears the current price until a successful scrape. Preserve the previous price, lifetime low, and chart history. Editing only the name, target, or note keeps the current price.
- Ignore results from a listing replaced during a scrape. They must not update prices or trigger alerts.
- Keep all historical prices, scrape runs and results, chart points, and alert events, including records from archived sources. Past run details retain the store recorded during migration or scraping.
- Remove separate source management, source identifiers, and the `item_sources` table.

**Notes for Dev/QA:**
- Back up the database and run the standalone SQL script manually with the application stopped. Use the unarchived source for each product. Leave listing fields empty when none exists and reject ambiguous listings.
- Retired URLs and notes are no longer managed separately. Preserve historical result IDs, price links, timestamps, and alert deduplication even when a run contains multiple results for one product.
- Check that editing a listing, failed scrapes, unchanged prices, and archive/restore do not erase history or send duplicate alerts.
