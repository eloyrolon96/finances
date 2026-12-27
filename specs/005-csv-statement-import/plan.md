# Plan 005 · CSV statement import

## Approach

When a file is uploaded, the API validates the options and stores it in PostgreSQL as a pending import. A `BackgroundService` takes pending ones one at a time. In a single database transaction it reads the file, adds the missing transactions, saves the result and erases the content. If the API stops midway, the database discards everything and the import is still pending.

## Components and files

- `Finances.Domain`: `StatementImport` (status and result), `ReadingOptions`, reading of dates and amounts in bank formats, normalization of descriptions and the rule that decides which rows are missing. Reuses the rules of `Transaction`.
- `Finances.Infrastructure`: `CsvStatementReader` (encoding, columns and rows), `ImportProcessor` (the database transaction), table `imports` and a migration.
- `Finances.Api`: `Imports.cs` (endpoints), `ImportWorker.cs` (background) and the documentation. Deletion changes in `Accounts.cs`.

## Data and interfaces

- `POST /accounts/{id}/imports`: `multipart/form-data` form with the file and the options. Returns 202, 400, 401, 404 or 413.
- `GET /accounts/{id}/imports`: list with status and counts. Returns 200, 401 or 404.
- `GET /accounts/{id}/imports/{importId}`: adds the error details. Returns 200, 401 or 404.
- Form fields: `file`, `dateColumn`, `descriptionColumn`, `amountColumn` or the pair `outflowColumn` and `inflowColumn`, `dateFormat`, `delimiter`, `decimalSeparator`, `headerRow` (optional, 1) and `invertSign` (optional, no).
- Table `imports`: account, status, upload date, options, content (empty once ended), counts and errors.
- New column `transactions.source_fingerprint`: hash of the original date, amount and description. It is empty in transactions entered by hand until a statement recognizes them.

## Decisions

- **Fingerprint of the original data:** it allows recognizing an imported transaction even if the person corrected it (AC-7). The ones whose fingerprint does not match are compared by their current data. Each transaction matches a single row.
- **One database transaction per import:** it is what guarantees all or nothing and resuming (AC-9, AC-12). An "in progress" status is not needed: while it is processed, it shows as pending.
- **The account is locked while importing:** two simultaneous imports into the same account go one after the other (AC-18). A manual entry in that account waits until it ends.
- **CsvHelper to split columns and quotes:** it is a new dependency, but it avoids writing and maintaining a reader of our own. The rules for dates, amounts and errors are ours.
- **Rows with extra columns are invalid:** files that add a delimiter at the end of each row but not in the headers are rejected too. It is better than saving false amounts.
- **Encoding is detected:** if the file is not valid UTF-8, it is read as Windows-1252. The person is not asked.
- **Row number equal to the line of the file:** this makes it easy to find when opening it in an editor.
- **In-memory signal plus a periodic check:** a new import starts right away, and the ones left from before a restart are found too.
- **Deleting an account becomes a database transaction:** it checks that there are no pending imports and deletes the ended ones together with the account.

## Risks

- A file that causes an unexpected error could be retried forever and block the others: it is marked as failed with a generic reason. It is only retried if the connection to the database fails.
- An error message can contain data from the file: the logs only record the type of error, and T8 checks it.
- Uploaded files can be left in a temporary folder of the server: they are read in memory, with the 5 MB limit.
- A large import can take too long: T5 measures one of 10,000 rows.
- `DD/MM` and `MM/DD` can be confused without giving an error: it is out of scope, and the README warns about it.
