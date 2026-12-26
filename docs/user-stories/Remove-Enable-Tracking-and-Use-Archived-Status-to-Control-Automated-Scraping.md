### Title: Remove `Enable Tracking` and use `Archived` Status to Control Automated Scraping

**User Story:**
> **As a** user,  
> **I want to** remove the `Enable Tracking` checkbox and rely solely on the `Archived` status (`Archive Item`) to control automated scraping,  
> **So that** there is a single, clear way to pause or stop scraping without duplicate controls.

**Acceptance Criteria:**
- Remove the `Enable Tracking` checkbox from the UI and ensure the layout adjusts cleanly.
- Remove all related validation, API payload fields, and database columns for `tracking`.
- Automated scraping runs only for non-archived items and stops when an item is archived via `Archive Item`.
- Existing items with tracking disabled are migrated to the `Archived` status (or confirmed with product if they should remain active).

**Notes for Dev/QA:**
- Remove the `tracking` flag from both the **database** and **UI** (as well as APIs/scheduler logic) to keep the codebase lean and avoid technical debt. Maintaining both `tracking` and `archived` introduces redundant state for the same behavior.