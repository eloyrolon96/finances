# Tasks 004 · accounts and transactions

Each one starts with its test and ends with the checks passing.
- [x] T1. Rules of `Account` and `Transaction` in the domain (AC-11, AC-12). Check: unit tests for limits, decimals and control characters.
- [x] T2. Tables, foreign keys and migration (AC-4, AC-13). Check: exact maximum amount and rejection when deleting an account with transactions.
- [x] T3. Create, list, view, rename and delete accounts (AC-1, AC-2, AC-3, AC-11). Check: integration tests for each operation and for invalid data.
- [x] T4. Add, view, correct and delete transactions (AC-4, AC-5, AC-12, AC-13, AC-15). Check: exact amounts, duplicates, and adding while the account is deleted.
- [x] T5. List by period and pages (AC-6, AC-7, AC-14). Check: ends included, repeated dates across pages and invalid parameters.
- [x] T6. Isolation between people (AC-8, AC-9). Check: another person tries every operation, gets the same 404 and nothing changes.
- [x] T7. OpenAPI documentation and logs (AC-10, AC-16). Check: documentation test and search for data in the logs of the API and PostgreSQL.
- [x] T8. README and full walkthrough with Docker Compose (AC-1, AC-4, AC-6). Check: create an account, add, list and correct; checks passing.
