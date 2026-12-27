# Plan 009 · anomaly alerts

## Approach

Each change to the transactions leaves a pending review in PostgreSQL, within the same operation. A background process takes the pending ones, analyzes the whole account with the rules of the domain and adjusts the alerts: it adds the missing ones and deletes the ones that no longer apply.

## Components and files

- `Finances.Domain`: `AnomalyDetector`, which receives the charges of an account and returns duplicates and increases. It includes the comparison of merchants.
- `Finances.Infrastructure`: tables `alerts` and `pending_reviews`, a migration that leaves pending every account that already has transactions, and `AccountReviewer`, which does one review.
- `Finances.Api`: `ReviewWorker` (background, with the same scheme as `ImportWorker`) and `Alerts.cs`. `Transactions.cs` and `ImportProcessor.cs` record the pending review.

## Data and interfaces

- `GET /alerts`: active ones, or dismissed ones with `status=dismissed`. Accepts `account`, `page` and `pageSize`. Returns 200, 400 or 401.
- `GET /alerts/{id}`: an alert with its transactions. Returns 200, 401 or 404.
- `PUT /alerts/{id}/dismissal` dismisses it and `DELETE` on the same path restores it. Repeating them changes nothing. Return 200, 401 or 404.
- Table `alerts`: account, type, whether it is dismissed and the identifiers of its two or three transactions. They are unique together.
- Table `pending_reviews`: account and, if it failed, when to retry.

## Decisions

- **Analyzing the whole account each time:** it is simpler and safer than calculating only what changed. In exchange, each change reads the account again; T7 measures the time with 50,000 transactions.
- **The alert keeps identifiers, not amounts or texts:** it always shows the current data. It is recognized by its type and its transactions, so a dismissed one does not come back.
- **Pending reviews are rows that are only added:** several changes at once do not wait for each other, and a restart loses none.
- **One review per account at a time, with its own lock:** it does not hold back imports or entries, not even with two instances of the API.
- **If a review fails with an unexpected error:** only the type of error is logged, it is retried in an hour or with the next change, and the other accounts go on.

## Risks

- Deadlocks when deleting a transaction during a review: the review always locks the transactions before the alerts. T5 tests it.
- The first import of a long history can give many old alerts: they are sorted by date and can be dismissed.
