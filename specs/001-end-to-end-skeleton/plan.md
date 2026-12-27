# Plan 001 · end-to-end skeleton

## Approach

An ASP.NET Core API on .NET 10 and PostgreSQL in Docker Compose. A single step applies the migrations before the API starts, and the API only checks whether the schema is up to date.

Requirements on the development machine: .NET 10 SDK and Docker running.

## Components and files

- `src/Finances.Domain`: `Money` type (amount and currency), without dependencies.
- `src/Finances.Infrastructure`: `FinancesDbContext`, initial migration and database check.
- `src/Finances.Api`: configuration, health endpoints and `migrate` mode.
- `tests/Finances.UnitTests`: money and architecture rules.
- `tests/Finances.IntegrationTests`: API against a real PostgreSQL with Testcontainers.
- Root: solution, `global.json`, `Dockerfile`, `compose.yaml` and product README. The harness guide moves to `docs/sdd.md`.

## Data and interfaces

- `Money`: `decimal` amount and currency; adds amounts in the same currency.
- `GET /health/live`: 200 if the process responds; it does not query the database.
- `GET /health/ready`: 200 if the database responds and there are no pending migrations; otherwise, 503. The body only reports statuses, without internal details.
- `migrate` mode of the API: applies the migrations and exits.
- `ConnectionStrings__Finances` variable: required.

## Decisions

- **Migrations in a separate step**, not when the API starts: it prevents several instances from migrating at once and allows detecting an outdated schema (AC-5).
- **First migration without tables:** it only creates the EF Core history. Tables arrive with the spec that needs them.
- **Default password in Compose, for local use only:** it allows starting with one command. The database does not publish its port, and the demo will use an environment variable.
- **`Money` rejects different currencies with an exception:** mixing currencies is a programming error, not invalid input.

## Risks

- Integration tests fail if Docker is stopped: the README says so.
- The hook runs the checks at the end of every turn with changes: until T4, the integration check will fail because there are no tests. That is why T1 to T4 go in the same turn.
