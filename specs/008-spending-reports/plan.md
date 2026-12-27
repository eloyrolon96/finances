# Plan 008 · spending reports

## Approach

PostgreSQL adds up the transactions in a single query, grouped by month, currency, category and, for the ones without a category, sign. The domain turns those groups into summaries with the counting rules of the spec. The summary of a period and each month of the evolution use the same code, so they cannot disagree.

## Components and files

- `Finances.Domain`: `SpendingSummary`, which receives the groups and decides what is spending, what is income, what is left out and the order. `Category` gets the exclusion mark, and knows that Transfers starts with it.
- `Finances.Infrastructure`: `SpendingReports` (the query), the new column and a migration that marks the Transfers category of existing users.
- `Finances.Api`: new `Reports.cs`; the mark in `Categories.cs`; the initial categories in `Users.cs`. The reading of dates in `Transactions.cs` is shared.

## Data and interfaces

- `GET /reports/summary?from=2027-01-01&to=2027-01-31&account=<id>`: `account` is optional. Returns 200, 400 or 401.
- `GET /reports/evolution?from=2027-01&to=2027-12&account=<id>`: a list of months, each with its summary. Returns 200, 400 or 401.
- Each summary has a list `currencies`, with: `currency`, `spending`, `income`, `difference`, `excludedTransactions`, and the lists `spendingByCategory` and `incomeByCategory`. Each element has `categoryId`, `name`, `amount` and `transactions`. Without a category, `categoryId` and `name` are `null`.
- Spending is given as a positive number; `difference` is income minus spending.
- `excludedFromReports` in categories: always shown, optional when creating and changing.
- New column `categories.excluded_from_reports`, `false` by default.

## Decisions

- **Adding up in the database and not in C#:** the API receives a few groups instead of tens of thousands of transactions (AC-21). The rules stay in the domain, where they are tested without a database.
- **Calculated on each request, without stored totals:** they are always up to date (AC-13) and there is nothing to keep in sync. If it became slow, it could be reviewed in another spec.
- **A single query for the whole evolution:** all months come from the same moment, even if something changes meanwhile.
- **Two endpoints and not one with a grouping option:** one takes dates and the other months, and each has its own validation.
- **A category that cancels out goes in the spending list, with zero:** it has to be in one of them (AC-2).
- **No new index:** the one by account and date already serves these queries. T5 measures it.

## Risks

- The two sides of a transfer in different categories would still inflate the totals: the README explains how to avoid it.
- The monthly spending may not add up to that of the whole period, because the net is calculated per month: the README and the documentation of the API say so.
- Measuring time can fail on a slow machine: the test uses a wide limit, and the 2 seconds are checked on the development machine and noted in the task.
