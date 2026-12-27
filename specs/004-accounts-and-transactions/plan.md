# Plan 004 · accounts and transactions

## Approach
Two new tables and REST endpoints that always filter by the person of the session. What belongs to others is not found, so it returns the same 404 as what does not exist. The principles of the constitution are respected and no new packages are needed.

## Components and files
- `Finances.Domain`: `Account` and `Transaction`, with the rules for name, type, currency, amount and description. Reuses `Money`.
- `Finances.Infrastructure`: tables `accounts` and `transactions`, with `numeric(14,2)` amounts, dates without time and a migration.
- `Finances.Api`: `Accounts.cs` and `Transactions.cs`, plus their OpenAPI documentation.

## Data and interfaces
- `/accounts`: `GET` and `POST`.
- `/accounts/{id}`: `GET`, `PUT` (name only) and `DELETE`.
- `/accounts/{id}/transactions`: `GET` (`from`, `to`, `page`, `pageSize`) and `POST`.
- `/accounts/{id}/transactions/{transactionId}`: `GET`, `PUT` and `DELETE`.

## Decisions
- **Numbered pages, not a cursor:** it is simpler and meets AC-7. If transactions are added while going through the pages, one may be repeated.
- **Order by date and then by identifier:** this keeps the order stable among transactions of the same day.
- **The database prevents deleting an account with transactions:** a foreign key guarantees it even if the requests arrive at once.
- **Date, amount and filters are validated by hand:** the automatic conversion of .NET returns 400 without naming the field and can round amounts with many decimals.
- **The amount travels as a JSON number:** the maximum allowed can be represented without losing cents.

## Risks
- A PostgreSQL error can copy the whole row to its logs: everything is validated before saving and T7 reviews those logs.
- A null character in a text would make the database fail with a 500: control characters are rejected with 400.
- Forgetting the filter by person in an endpoint: T6 tries every operation with another user.
