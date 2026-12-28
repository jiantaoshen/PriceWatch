### Title: Replace Product Filter Buttons with `Below target` and `Archived` Checkboxes

**User Story:**
> **As a** user,\
> **I want to** filter active or archived products by whether they meet my target price,\
> **So that** I can quickly find products within my budget, including ones I previously archived.

**Acceptance Criteria:**
- Replace the row of filter buttons and counts with two independent checkboxes, `Below target` and `Archived`, between the search field and the sort dropdown.
- Leave both checkboxes unchecked by default. Apply each change immediately without requiring a click on `Apply`. Keep the search text and sort order, and return to the first page.
- Show products matching the current search and the selected combination.

| Below target | Archived | Products shown |
| --- | --- | --- |
| Unchecked | Unchecked | All active products |
| Checked | Unchecked | Active products at or below their target price |
| Unchecked | Checked | All archived products |
| Checked | Checked | Archived products at or below their target price |

- When `Below target` is checked, exclude products missing either a current price or a target price.
- Keep both selections when paging through results. Restore them from the URL on refresh and browser back or forward navigation.
- Remove the `Price drops` and `Price increases` filters. Keep the `Previous` column and its percentage change for both rising and falling prices.

**Notes for Dev/QA:**
- Apply both filters before pagination in the local API and the demo. When both are checked, send `filter=below&filter=archived` and accept either order.
- Remove obsolete filter counts, SQL queries, and button-specific tests. Keep coverage for price changes, scraping, and alerts.
- Verify all four combinations, including prices exactly equal to the target, missing prices, and searches with no matches. Check that the controls remain usable on narrow screens.
- Filtering only changes the list view. It must leave product archive status, price history, and automated scraping unchanged.
