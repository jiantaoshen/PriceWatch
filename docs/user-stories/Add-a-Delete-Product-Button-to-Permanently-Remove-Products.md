### Title: Add a `Delete Product` Button to Permanently Remove Products

**User Story:**
> **As a** user,  
> **I want to** have a `Delete` button on a product (in addition to `Archive Item`),  
> **So that** I can permanently remove products that are no longer needed or were created by mistake, instead of only being able to archive them.

**Acceptance Criteria:**
- Add a `Delete` button to the product detail/edit view with clear visual distinction from `Archive Item` (destructive action styling).
- Clicking `Delete` prompts a confirmation dialog warning the user that the deletion is permanent (and clarifying whether related data such as sources, price history, and alerts will also be removed).
- Upon confirmation, the product is deleted from the database, and the user is redirected back to the product list.
- Deleting a product removes or cascades its dependent records cleanly without leaving orphaned data or breaking foreign key constraints.
- If the user cancels the confirmation dialog, no changes are made.

**Notes for Dev/QA:**
- Decide and implement the exact foreign key/cascade behavior for related records (e.g., `item_sources`, `scrape_results`, `price_history`, `best_price_states`, `price_alert_events`) to ensure database integrity.