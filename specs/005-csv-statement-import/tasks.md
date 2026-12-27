# Tasks 005 · CSV statement import

Each one starts with its test and ends with the checks passing.

- [x] T1. Reading rules in the domain: dates, amounts, sign, descriptions and rows still to be added (AC-2, AC-3, AC-5, AC-12, AC-17). Check: unit tests for each format, thousands, two columns and repeated rows.
- [x] T2. CSV reader (AC-2, AC-12, AC-13, AC-15, AC-16). Check: tests with quotes, delimiters, encodings, missing or repeated columns, unreadable files and the row limit.
- [x] T3. `imports` table, source fingerprint and migration (AC-8, AC-20). Check: test against PostgreSQL and repeated migration.
- [x] T4. Upload and view imports (AC-8, AC-14, AC-15). Check: tests for invalid options, maximum size, status and order of the list.
- [x] T5. Background processing (AC-1, AC-3, AC-12, AC-13, AC-15, AC-16). Check: completed and failed imports end to end, and one of 10,000 rows.
- [x] T6. Duplicates and resuming (AC-4, AC-5, AC-6, AC-7, AC-9, AC-18). Check: same file twice, overlapping periods, manual, corrected and deleted transactions, simultaneous imports and a stop in the middle of an import.
- [x] T7. Deleting accounts with imports and isolation between people (AC-10, AC-19). Check: 409 with a pending one, deletion with ended ones, and another person gets the same 404 in every operation.
- [x] T8. OpenAPI documentation and private data (AC-11, AC-20). Check: documentation test, content erased at the end, and search for data and the file name in the logs.
- [x] T9. README, fictional sample CSV and walkthrough with Docker Compose (AC-1, AC-4, AC-9). Check: import twice and restart the API; checks passing.
