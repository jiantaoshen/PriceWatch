### Title: Add a `Delete Product` Button to Permanently Remove Products

**User Story:**
> **As a** user,  
> **I want to** have a `Delete` button on a product (in addition to `Archive Item`),  
> **So that** I can permanently remove products that are no longer needed or were created by mistake, instead of only being able to archive them.

**Acceptance Criteria:**
- Add a `Delete` button to the product detail/edit view with clear visual distinction from `Archive Item` (destructive action styling).
- Clicking `Delete` opens a confirmation dialog explaining that deletion permanently removes the product, its scrape results, price history, lowest price records, and alerts.
- Upon confirmation, the product is deleted from the database, and the user is redirected back to the product list.
- Deleting a product removes or cascades its dependent records cleanly without leaving orphaned data or breaking foreign key constraints.
- If the user cancels the confirmation dialog, no changes are made.

**Notes for Dev/QA:**
- In one transaction, delete the product's rows from `price_alert_events`, `best_price_states`, `price_history`, and `scrape_results` before deleting the product from `tracked_items`. Verify that shared scrape runs, their original totals, and other products' records remain intact.
