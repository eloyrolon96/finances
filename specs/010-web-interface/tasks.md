# Tasks 010 · web interface

Each one starts with its test and ends with the checks passing.

- [x] T1. Base: web project, served by the API, image, headers, checks and CI (covers: AC-1, AC-20, AC-23; checked with: addresses of the page and of the API, headers and a first test in the browser)
- [x] T2. API client, amounts and errors (covers: AC-4, AC-13, AC-16, AC-17, AC-18; checked with: unit tests for the maximum amount, an expired session, no connection and sending twice)
- [x] T3. Registration, login and logout (covers: AC-2, AC-3, AC-4, AC-16, AC-21; checked with: reloading, going back, an expired session and two people in the same browser)
- [x] T4. Accounts (covers: AC-2, AC-5, AC-18, AC-19; checked with: creating, renaming, deleting with confirmation and an empty list)
- [x] T5. Import (covers: AC-6, AC-7, AC-16; checked with: preview in both encodings, result and errors by row)
- [x] T6. Transactions (covers: AC-8, AC-9, AC-19; checked with: pages, filters that stay when reloading, and a category change that fails)
- [x] T7. Reports (covers: AC-10, AC-11, AC-13, AC-19; checked with: numbers equal to those of the API, separate currencies and an evolution of 12 months)
- [x] T8. Alerts (covers: AC-12, AC-19; checked with: both types, dismissing, restoring and the notice in the menu)
- [x] T9. General review: phone, keyboard, accessibility, texts with code and logs (covers: AC-14, AC-15, AC-20, AC-22; checked with: axe and 360 pixels on every page, and a search for data in the logs)
- [x] T10. README with screenshots, constitution, and complete walkthrough in the checks and in CI (covers: AC-1, AC-23; checked with: `node tools/sdd.mjs check`)
