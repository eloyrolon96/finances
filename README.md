# Finances

[![CI](https://github.com/eloyrolon96/finances/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/eloyrolon96/finances/actions/workflows/ci.yml?query=branch%3Amain)

A personal finance backend, under construction. The goal is to import statements from different banks, categorize transactions and detect anomalous charges.

For now you can register, create accounts, enter transactions by hand, import them from a bank's CSV, categorize them with your own rules, see what you spend by period and get alerts about duplicate charges and subscriptions that went up. There is no web interface yet.

## Getting started

You only need Docker running:

```
docker compose up --build -d
```

Then open `http://localhost:8080/health/ready`. It should return `{"database":"healthy"}`. The first time takes longer, because it downloads and builds the images.

| Address | What it tells you |
|---|---|
| `/health/live` | The API is running |
| `/health/ready` | The API reaches the database and there are no pending migrations; otherwise it returns 503 |

To stop it, run `docker compose down`. The data is kept in a volume.

The default PostgreSQL password is for local use only, and the database does not publish its port. To use another one, set `POSTGRES_PASSWORD` before the first start, using only letters, numbers and hyphens: characters such as `;` break the connection string.

## Using it

The OpenAPI documentation is at `http://localhost:8080/openapi/v1.json`.

| Operation | What it does |
|---|---|
| `POST /users` | Creates a user with email and password (12 to 128 characters) |
| `POST /sessions` | Logs in and returns a token |
| `GET /users/me` | Shows the user of the session |
| `DELETE /sessions/current` | Logs out |
| `GET` and `POST /accounts` | Lists your accounts or creates one: `bank`, `card` or `cash`, in EUR, USD or DKK |
| `GET`, `PUT` and `DELETE /accounts/{id}` | Shows, renames or deletes an account; only accounts without transactions can be deleted |
| `GET` and `POST /accounts/{id}/transactions` | Lists transactions, with optional `from`, `to`, `category`, `page` and `pageSize`, or adds one |
| `GET`, `PUT` and `DELETE /accounts/{id}/transactions/{id}` | Shows, corrects or deletes a transaction |
| `PUT /accounts/{id}/transactions/{id}/category` | Assigns a category to a transaction, or removes it with `null` |
| `GET` and `POST /categories` | Lists your categories or creates one; you start with 13 |
| `GET`, `PUT` and `DELETE /categories/{id}` | Shows, renames, excludes from reports or deletes a category |
| `GET` and `POST /rules` | Lists your categorization rules or creates one |
| `GET`, `PUT` and `DELETE /rules/{id}` | Shows, changes or deletes a rule |
| `POST /rules/apply` | Applies the rules to the transactions without a category |
| `GET /reports/summary` | Adds up spending and income between two dates (`from` and `to`), with optional `account` |
| `GET /reports/evolution` | The same for each month between two, up to 36, with optional `account` |
| `GET /alerts` | Lists the active alerts, with optional `status=dismissed`, `account`, `page` and `pageSize` |
| `GET /alerts/{id}` | Shows an alert with its transactions |
| `PUT` and `DELETE /alerts/{id}/dismissal` | Dismisses an alert or restores it |
| `GET` and `POST /accounts/{id}/imports` | Lists the imports of an account or uploads a CSV statement |
| `GET /accounts/{id}/imports/{id}` | Shows the status, the result and the errors of an import |

All of them except the first two require the token in the `Authorization: Bearer <token>` header. An example with Bash:

```
curl -X POST localhost:8080/users -H "Content-Type: application/json" -d '{"email":"alice@example.com","password":"a nice long password"}'
curl -X POST localhost:8080/sessions -H "Content-Type: application/json" -d '{"email":"alice@example.com","password":"a nice long password"}'
curl localhost:8080/users/me -H "Authorization: Bearer <token>"
curl -X POST localhost:8080/accounts -H "Authorization: Bearer <token>" -H "Content-Type: application/json" -d '{"name":"My bank","type":"bank","currency":"EUR"}'
curl -X POST localhost:8080/accounts/<id>/transactions -H "Authorization: Bearer <token>" -H "Content-Type: application/json" -d '{"date":"2027-01-15","amount":-12.34,"description":"Groceries"}'
curl "localhost:8080/accounts/<id>/transactions?from=2027-01-01&to=2027-01-31" -H "Authorization: Bearer <token>"
```

A negative amount is money going out and a positive one is money coming in, also on cards.

### Importing a statement

There is a fictional statement in `docs/examples/sample-statement.csv`. Each bank uses different columns, so you say how to read the file when you upload it:

```
curl -X POST localhost:8080/accounts/<id>/imports -H "Authorization: Bearer <token>" -F file=@docs/examples/sample-statement.csv -F dateColumn=Date -F descriptionColumn=Details -F amountColumn=Amount -F dateFormat=DD/MM/YYYY -F delimiter=semicolon -F decimalSeparator=comma -F headerRow=2
```

The import is processed in the background. Get the result with the `id` it returns.

- **Duplicates:** if the same statement is imported twice, or two periods overlap, transactions are not duplicated.
- **Errors:** if a row is invalid, none is imported, and the result says which ones to fix.
- **Dates:** check the format carefully. If `DD/MM/YYYY` is confused with `MM/DD/YYYY`, some dates may be saved wrong without an error, and a whole import cannot be undone yet.
- **Delimiters inside a value:** they must be quoted, such as `"-2,50"` in a comma-delimited file. If a row has extra columns, the file is rejected. If it is also missing its last column, this cannot be detected and the amount would be saved wrong.
- **Limits:** 5 MB, 10,000 rows and 200 columns per file, in UTF-8 or Windows-1252.

For statements with two amount columns, use `outflowColumn` and `inflowColumn` instead of `amountColumn`. For cards that show purchases as positive, add `invertSign=true`.

### Categorizing transactions

A rule gives a category to the transactions whose description contains a text:

```
curl localhost:8080/categories -H "Authorization: Bearer <token>"
curl -X POST localhost:8080/rules -H "Authorization: Bearer <token>" -H "Content-Type: application/json" -d '{"text":"supermarket","categoryId":"<id>"}'
curl -X POST localhost:8080/rules/apply -H "Authorization: Bearer <token>"
curl "localhost:8080/accounts/<id>/transactions?category=none" -H "Authorization: Bearer <token>"
```

- **New transactions:** the rules apply on their own when importing, and when entering a transaction without a category.
- **Existing ones:** they only change with `POST /rules/apply`, and only if they have no category. This includes the ones you left without a category on purpose.
- **Matching:** uppercase and lowercase are equal, but accents are not. If several rules match, the longest text wins; between texts of the same length, the first one alphabetically.
- **Deleting a category:** its rules are deleted too, and its transactions remain without a category.
- **Limits:** 100 categories and 500 rules per person.

### Seeing what you spend

```
curl "localhost:8080/reports/summary?from=2027-01-01&to=2027-01-31" -H "Authorization: Bearer <token>"
curl "localhost:8080/reports/evolution?from=2027-01&to=2027-12" -H "Authorization: Bearer <token>"
```

Each currency is added up separately, without conversions, and spending is shown as a positive number.

- **Refunds:** they reduce the spending of their category. If a category has more refunds than purchases, it counts as income.
- **Without a category:** what goes out and what comes in are added up separately, because they can be unrelated.
- **Transfers between your accounts and card payments:** give both sides the Transfers category, for example with a rule. It is excluded from reports, so they do not count as spending or income. `excludedTransactions` says how many were left out. You can exclude other categories with `"excludedFromReports": true`.
- **Months and periods:** refunds are netted within each month. If you buy in January and get the refund in February, the months do not add up to the spending of the whole period, but the difference does.

### Alerts

The app reviews each account on its own, a few seconds after its transactions change. It compares charges from the same account and merchant: the descriptions must have the same letters, whatever the numbers and symbols.

- **`duplicate`:** two charges for the same amount, up to 3 days apart. Usual expenses are left out: there are at least 5 other equal charges in the previous 30 days.
- **`increase`:** a charge repeated for the same amount a month apart (26 to 35 days) and then went up. If the old amount is still being charged, it does not alert.

```
curl localhost:8080/alerts -H "Authorization: Bearer <token>"
curl -X PUT localhost:8080/alerts/<id>/dismissal -H "Authorization: Bearer <token>"
```

A dismissed alert does not come back for the same transactions. If you correct or delete them and there is nothing strange anymore, the alert disappears. Alerts are hints: two equal charges can be two real purchases.

A session expires after 7 days without use, or 30 days after it started. Five failed logins in a row block that email for 15 minutes. A forgotten password cannot be recovered yet.

## Development

It requires the .NET 10 SDK, Node 18 or later and Docker running, because the integration tests create a real PostgreSQL.

```
node tools/sdd.mjs check
```

That command builds, checks the format and runs the unit and integration tests. To add a migration:

```
dotnet tool restore
dotnet ef migrations add Name --project src/Finances.Infrastructure --startup-project src/Finances.Infrastructure
```

## Structure

- `src/Finances.Domain`: business rules, without external dependencies
- `src/Finances.Infrastructure`: PostgreSQL access and migrations
- `src/Finances.Api`: HTTP API; with the `migrate` argument, it applies the migrations and exits
- `tests/`: unit, architecture and integration tests

The project is built from specifications: each feature has its own in `specs/`. The principles are in `docs/constitution.md` and the workflow in `docs/sdd.md`.
