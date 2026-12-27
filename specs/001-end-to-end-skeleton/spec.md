# 001 · end-to-end skeleton

## Problem

The project has no code yet. Before building features, it must be shown that the API, the database and the tests work together, so that every later stage starts from something that already runs. Besides, whoever evaluates the project must be able to start it without knowing it.

## Expected behavior

A person who clones the repo and has Docker running starts the API and PostgreSQL with a single command, without installing .NET or preparing the database by hand. Then they query two addresses: one says whether the API is alive and the other whether it is ready to work, that is, whether it reaches the database and its schema is up to date.

A developer runs the project's four checks and gets a reliable result on build, format, unit tests and integration tests.

The domain starts with a single concept, money: an amount with its currency.

## Acceptance criteria

- **AC-1**: Given the freshly cloned repo, Docker running and no previous data, when the single start command given in the README is run, then `GET /health/ready` returns 200 within 60 seconds of the containers starting.
- **AC-2**: Given the running API, with or without a database available, when `GET /health/live` is requested, then it returns 200.
- **AC-3**: Given a reachable database with all migrations applied, when `GET /health/ready` is requested, then it returns 200 and the body says that the database is healthy.
- **AC-4**: Given the running API and the database down, when `GET /health/ready` is requested, then it returns 503 in under 5 seconds; when the database comes back, it returns 200 without restarting the API.
- **AC-5**: Given a reachable database with migrations not applied, when `GET /health/ready` is requested, then it returns 503.
- **AC-6**: Given an empty database, when the migrations are applied twice in a row, then both runs end without errors and none is left pending.
- **AC-7**: Given two amounts of money, when they are added, then the result is exact if they share a currency (0.10 + 0.20 = 0.30) and the operation is rejected with an error if the currencies differ.
- **AC-8**: Given the domain, when it exposes a `float` or a `double`, or references EF Core, ASP.NET Core or another project of the solution, then an architecture test fails.
- **AC-9**: Given Docker running, when `node tools/sdd.mjs check` is run, then the four checks pass and each test project runs at least one test.

## Errors and edge cases

- **AC-10**: Given a configuration without a connection string, when the API starts, then it exits with a non-zero code and a message that names the missing variable.
- **AC-11**: Given a failed connection to the database, when `GET /health/ready` returns 503, then the body does not include the password, the connection string or the stack trace.
- **AC-12**: Given data saved in the database, when the environment is stopped and started again with the start command, then the data is still there.

## Out of scope

- Registration, login and any personal data.
- Imports, categories, reports and alerts.
- Web interface and deployment of the public demo.
- Continuous integration on an external server.
- Conversion between currencies and other operations with money.
