# Tasks 008 · spending reports

Each one starts with its test and ends with the checks passing.

- [x] T1. Counting rules in the domain (covers: AC-1, AC-2, AC-3, AC-4, AC-6, AC-12, AC-18, AC-19; checked with: unit tests for refunds, zero, no category, exclusions, order and maximum amounts)
- [x] T2. Exclusion mark: column, migration and category endpoints (covers: AC-7, AC-8, AC-20; checked with: migrating a database with users, renaming without losing the mark and invalid values)
- [x] T3. Summary of a period (covers: AC-1, AC-2, AC-3, AC-4, AC-5, AC-6, AC-7, AC-10, AC-13, AC-15, AC-17, AC-18, AC-19; checked with: tests against PostgreSQL with several accounts and currencies, dates at both ends and changes between requests)
- [x] T4. Monthly evolution (covers: AC-9, AC-10, AC-15, AC-16, AC-17; checked with: comparing each month with its summary, empty months, change of year and limit of 36)
- [x] T5. Isolation, OpenAPI, logs and time (covers: AC-11, AC-14, AC-21, AC-22; checked with: two people, documentation test, search for data in the logs and 50,000 transactions)
- [x] T6. README, walkthrough with Docker Compose and checks (covers: AC-1, AC-9; checked with: `node tools/sdd.mjs check`)
