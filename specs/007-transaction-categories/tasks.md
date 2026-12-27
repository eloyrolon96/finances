# Tasks 007 · transaction categories

Each one starts with its test and ends with the checks passing.

- [x] T1. Domain: validation, initial categories and matching (covers: AC-9, AC-15, AC-18; checked with: unit tests)
- [x] T2. Tables, migration and initial categories when registering (covers: AC-1; checked with: migrating a database that already has users)
- [x] T3. Category endpoints (covers: AC-2, AC-3, AC-15, AC-16, AC-19; checked with: simultaneous duplicates, limit of 100 and deletion in use)
- [x] T4. Rule endpoints (covers: AC-6, AC-15, AC-16, AC-17, AC-19; checked with: the same, with the limit of 500)
- [x] T5. Category in transactions: creation, change and filter (covers: AC-4, AC-5, AC-8, AC-12, AC-17; checked with: correcting without losing it, and filter with period and pages)
- [x] T6. Rules when importing (covers: AC-7, AC-11, AC-20; checked with: importing again and deleting a category during the import)
- [x] T7. Applying on demand (covers: AC-10, AC-20; checked with: several accounts, zero the second time, simultaneous deletion and time with 10,000 transactions and 500 rules)
- [x] T8. Isolation, OpenAPI and logs (covers: AC-13, AC-14, AC-21; checked with: 404 for another person in every operation and search for data in the logs)
- [x] T9. README, walkthrough with Docker Compose and checks (covers: AC-7, AC-10; checked with: `node tools/sdd.mjs check`)
