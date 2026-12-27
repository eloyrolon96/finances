# Tasks 001 · end-to-end skeleton

Each task says which criteria it covers and how it is checked.

- [x] T1. Solution, projects and common configuration; finding zero tests counts as a failure (covers: AC-9; checked with: build and format)
- [x] T2. `Money` and its addition (covers: AC-7; checked with: unit tests)
- [x] T3. Architecture rules (covers: AC-8; checked with: reflection tests, confirming that they fail when a `double` is added on purpose)
- [x] T4. Context, initial migration and `migrate` mode (covers: AC-6; checked with: test that migrates an empty database twice)
- [x] T5. Clear error if `ConnectionStrings__Finances` is missing (covers: AC-10; checked with: test that runs the API and reviews exit code and message)
- [x] T6. Health endpoints, with a time limit and a response without internal details (covers: AC-2, AC-3, AC-4, AC-5, AC-11; checked with: tests with the database healthy, not migrated, paused and resumed)
- [x] T7. Image, Compose with a persistent volume and README (covers: AC-1, AC-12; checked with: timed start from scratch, and saving a value, stopping, starting and reading it)
- [x] T8. Full checks (covers: AC-9; checked with: `node tools/sdd.mjs check` with all four passing)
