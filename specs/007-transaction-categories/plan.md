# Plan 007 · transaction categories

## Approach

Rules are evaluated in a single place of the domain, in C#. Importing, entering by hand and applying on demand all use it. PostgreSQL stores the data and guarantees that no transaction points to a category that does not exist.

## Components and files

- `Finances.Domain`: `Category` (with the 13 initial ones), `CategoryRule` and `CategoryMatcher` (literal text, ignoring case, the longest wins).
- `Finances.Infrastructure`: tables `categories` and `category_rules`, optional column `transactions.category_id`, and a migration that also gives the 13 initial categories to existing users. `ImportProcessor` applies the rules.
- `Finances.Api`: new `Categories.cs` and `Rules.cs`; changes in `Transactions.cs` and in `Users.cs` (initial categories when registering).

## Data and interfaces

- `GET` and `POST /categories`; `GET`, `PUT` and `DELETE /categories/{id}`. The same in `/rules`.
- `POST /rules/apply`: returns how many transactions changed.
- `PUT /accounts/{id}/transactions/{id}/category`: assigns a category, or removes it with `null`.
- Transactions show `categoryId`, creating one accepts it as optional, and the list filters with `category=<id>` or `category=none`.

## Decisions

- **Own endpoint for the category:** the current `PUT` of a transaction does not touch it. A client that does not know about categories cannot erase one by accident (AC-5).
- **Matching in C# and not in SQL:** there is a single definition of "matches", and `%` or `_` are not special. In exchange, applying on demand reads the transactions without a category into memory.
- **Deletion in the database:** deleting a category deletes its rules in cascade and leaves its transactions at `null`.
- **Locks:** importing, entering and applying hold the categories until they end, and a simultaneous deletion waits. Creating and renaming lock the user, so limits and duplicates hold with simultaneous requests.

## Risks

- Deadlocks: categories are always locked before touching transactions. T6 and T7 test it.
- PostgreSQL errors can include names: duplicates are detected before inserting, and T8 checks the logs.
