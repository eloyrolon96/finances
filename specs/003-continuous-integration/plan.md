# Plan 003 · continuous integration

## Approach

A single GitHub Actions file with two parallel jobs: one runs the checks and the other tests the start with Docker. The code of the application does not change.

## Components and files

- `.github/workflows/ci.yml`: new, with both jobs.
- `tests/Finances.IntegrationTests/Postgres.cs`: shared function that waits for the logs to arrive. The three tests that search for private data use it.
- `README.md`: status badge.
- `.editorconfig`: new, sets the line endings that Git already uses (LF).
- `tools/sdd.mjs` and its tests: `check` and `done` show the whole output of the check that failed.
- `sdd.config.json`: unchanged; GitHub uses the same checks.

## Data and interfaces

Not applicable: neither the API nor the database changes.

## Decisions

- **Waiting with a marker:** each test writes a unique marker at the end and waits up to 30 seconds to see it in the logs. This also prevents a test from passing only because the logs did not arrive.
- **Start:** the images are built first, then the command of the README is run and it has 60 seconds to respond.
- **Cancellation only outside `main`:** on `main` each commit has its own group, because GitHub discards waiting runs that share one.
- **Only official GitHub actions:** to download the code and install .NET and Node. Read-only permission.
- **Whole output on failure:** the last 4000 characters can leave out the cause of an integration test failure. The hook that runs when Claude finishes still shows only the end.
- **Time limit on each long step, shorter than that of the job:** GitHub marks a job that reaches its limit as cancelled, but a step that does as failed.
- **Line endings declared for the formatter:** without this, `dotnet format` expects Windows line endings on Windows and the format check fails on a fresh clone.
- **No package cache:** simpler; it is added if the runs turn out to be slow.

## Risks

- Something may work on Windows and fail on Linux: the first run shows it, and it is fixed before closing.
- The configuration can only be really checked on GitHub: test branches must be pushed. A temporary branch, `ci-test`, is used and deleted at the end.
