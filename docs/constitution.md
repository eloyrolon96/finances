# Project constitution

What applies to every spec. It is filled in with `/sdd-init`.

## Purpose

A personal finance backend. Each person registers, imports the statements of their accounts and cards, and gets their transactions categorized, their spending by period and alerts about anomalous transactions (for example, a duplicate charge or a subscription that went up).

Problem it solves: transactions are scattered across banks, in different formats, and putting them together by hand takes time and hides undue charges.

It has two audiences:

- **Who uses it**: a person with accounts at more than one bank.
- **Who evaluates it**: someone hiring for a .NET backend role. They must be able to try the demo and start the project locally following only the README.

There is no deadline. The project moves forward in stages, and each finished stage must be presentable on its own.

## Stack

- **Language and framework**: C# with ASP.NET Core on .NET 10 (LTS).
- **Database**: PostgreSQL, with EF Core and migrations versioned in the repo.
- **Background processes**: .NET `BackgroundService`, with pending work stored in PostgreSQL. No message broker until a spec justifies it.
- **Tests**: xUnit. Integration tests use a real PostgreSQL with Testcontainers, so they need Docker running. The web interface uses Vitest, and Playwright against the project started with Docker Compose.
- **API**: REST, documented with OpenAPI.
- **Web interface**: React with TypeScript, compiled with Vite into static files that the API itself serves. It only uses the public API, and does no calculations with money.
- **Deployment**: Docker image, runnable locally with Docker Compose and published as a demo with fictional data. The provider is decided in the deployment spec.

Structure: a monolith with `src/Finances.Domain`, `src/Finances.Infrastructure` and `src/Finances.Api`, the web interface in `web/`, and the tests in `tests/` and `web/`.

## Principles

1. **Money never uses floating point.** Amounts are `decimal` in C# and `numeric` in PostgreSQL, always together with their currency. A test fails if `Finances.Domain` exposes a `float` or a `double`.
2. **The domain does not depend on the infrastructure.** `Finances.Domain` does not reference EF Core, ASP.NET Core or other projects of the solution. An architecture test checks it.
3. **Each person only accesses their own data.** Every endpoint that receives the identifier of a personal resource has an integration test in which another user requests it and gets 404.
4. **Importing is idempotent.** Every import format has a test that imports the same file twice and checks that the second time adds no transactions.
5. **Persistence is tested against a real PostgreSQL.** No test uses the EF Core InMemory provider or SQLite.
6. **There is no real data and there are no secrets in the repo.** Sample statements are fictional and secrets arrive through environment variables. Logs do not include transaction amounts or descriptions.

## Out of scope

- Connecting to banks or storing bank credentials: data only comes in through imported files.
- Moving money, making payments or giving investment advice.
- Sharing accounts or budgets between people.
- Native mobile app.
- Microservices.
