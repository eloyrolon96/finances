# Tasks 009 · anomaly alerts

Each one starts with its test and ends with the checks passing.

- [x] T1. Detection in the domain (covers: AC-1, AC-2, AC-3, AC-4, AC-5, AC-6, AC-7, AC-8; checked with: unit tests with the limits of days, merchants, usual expenses and two subscriptions)
- [x] T2. Tables and migration (covers: AC-14, AC-22; checked with: a database with previous data and deleting an account with pending reviews)
- [x] T3. Background review (covers: AC-9, AC-10, AC-14; checked with: importing, entering, correcting and deleting)
- [x] T4. Viewing, listing, dismissing and restoring (covers: AC-10, AC-11, AC-12, AC-13, AC-20; checked with: pages, filters and repeated actions)
- [x] T5. Restarts, simultaneity and errors (covers: AC-17, AC-18, AC-19; checked with: a stop in the middle of a review, two instances, dismissing during a review and an account that fails)
- [x] T6. Isolation, OpenAPI and logs (covers: AC-15, AC-16, AC-23; checked with: 404 for another person in every operation and search for data in the logs)
- [x] T7. Times (covers: AC-9, AC-21; checked with: an account with 50,000 transactions, and importing without waiting for a review in progress)
- [x] T8. README, walkthrough with Docker Compose and checks (covers: AC-1, AC-6, AC-9; checked with: `node tools/sdd.mjs check`)
