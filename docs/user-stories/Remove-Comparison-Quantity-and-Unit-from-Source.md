### Title: Remove `Comparison Quantity` and `Unit` from Source

**User Story:**
> **As a** user,  
> **I want to** remove the `Comparison Quantity` and `Unit` fields from Source,  
> **So that** the interface and data model stay clean, since each Source only has one Quantity (changes can be handled by creating a new Source).

**Acceptance Criteria:**
- Remove `Comparison Quantity` and `Unit` from the UI and ensure the layout adjusts cleanly.
- Remove all related validation, payload fields, and database columns.
- Existing Source creation, viewing, and usage flows continue to work without issues.

**Notes for Dev/QA:**
- Remove these fields from both the **database** and **UI** (as well as APIs/code) to keep the codebase lean and avoid technical debt. These fields are outside the scope of current requirements and can be re-introduced if needed in the future.