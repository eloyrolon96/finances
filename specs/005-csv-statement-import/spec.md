# 005 · CSV statement import

## Problem

Entering transactions by hand works for a few, not for months of statements. Banks allow downloading them as CSV, but each one uses different columns, dates and decimals, and downloaded periods often overlap. They must be brought into the app without adapting them by hand and without duplicating transactions.

## Expected behavior

A person chooses one of their accounts, uploads the CSV from their bank and says how to read it:

- Which column has the date, which one the description and which one the amount. If the bank splits amounts into two columns, they give the outflow and the inflow columns.
- The date format, the column delimiter (comma, semicolon or tab) and the decimal separator (comma or dot).
- Which row has the column names, if it is not the first.
- Whether to invert the sign, for cards that show purchases as positive.

The app accepts the file and processes it in the background. The person checks the status: pending, completed or failed. A completed import says how many rows it read, how many transactions it added and how many it skipped because they were already there. A failed one says which rows have problems and adds nothing.

Imported transactions sit next to the ones entered by hand, and are viewed, corrected and deleted in the same way.

## Acceptance criteria

- **AC-1**: Given an own account and a valid CSV, when the person uploads it and says how to read it, then the import is accepted as pending and ends as completed. Each row appears as a transaction with its date, exact amount and description, and with the currency of the account.
- **AC-2**: Given files with each column delimiter, each decimal separator and each supported date format (`YYYY-MM-DD`, `DD/MM/YYYY`, `DD-MM-YYYY`, `DD.MM.YYYY` and `MM/DD/YYYY`), when they are imported with the matching options, then the data is read correctly. Also with a thousands separator (`1.234,56`), quoted texts that contain the delimiter and column names in a row after the first.
- **AC-3**: Given a file with an outflow column and an inflow column, when it is imported, then outflows end up negative and inflows positive, whether or not they have a sign in the file. Given a file with a single column and the option to invert the sign, then amounts end up with the opposite sign.
- **AC-4**: Given a file already imported, when it is imported again into the same account, then the second import completes with zero transactions added.
- **AC-5**: Given two files whose periods overlap, when they are imported one after the other, then each transaction is there only once. If a file has more transactions with the same date, amount and description than there already are in the account, only the difference is added.
- **AC-6**: Given a transaction entered by hand, when a file is imported with a row that has the same date, amount and description, then that row is skipped.
- **AC-7**: Given an imported transaction that the person corrected, when the same file is imported again, then it is not added again and the correction is kept. If the person deleted it, it is added again. The same applies to one entered by hand that a statement has already recognized.
- **AC-8**: Given an import, when the person views it, then they see its status, the date they uploaded it and, if it has ended, the result. They can also list the imports of an account, from newest to oldest.
- **AC-9**: Given an accepted import that has not ended, when the API restarts, then it is processed after the restart and the result is the same as without the interruption, with no repeated or missing transactions.
- **AC-10**: Given an account or an import of another person, when someone tries to import, view or list, then the response is 404, the same as for an identifier that does not exist, and nothing changes.
- **AC-11**: Given the OpenAPI documentation, when it is requested, then it describes how to upload a file and view the imports, with their error responses.

## Errors and edge cases

- **AC-12**: Given a file with at least one invalid row, when it is processed, then the import fails and no transaction is added. The result gives the row number, the field and the reason of each problem, up to the first 100, and the total number. A row is invalid if the date, the amount or the description is missing, if the date does not exist or is not in the given format, or if the amount does not follow the rules of spec 004. With two amount columns, also if both have a non-zero value. It is also invalid if it has more columns than the headers, even if the last one is empty, or a value after the last named column: this points to an unquoted delimiter inside a value, and the amount read would be false.
- **AC-13**: Given a file that is empty, without data rows, not a readable CSV, with more than 200 columns, or with a given column missing or repeated, when it is processed, then the import fails with a reason that explains it. Blank rows are ignored.
- **AC-14**: Given a request without a file, with incomplete or unknown options, or that assigns the same column to two values, when it is sent, then the response is 400 with the failing field and the import is not created.
- **AC-15**: Given a file over 5 MB, when it is sent, then the response is 413 and the import is not created. Given one with more than 10,000 data rows, the import fails with that reason. One with 10,000 valid rows completes.
- **AC-16**: Given a file in UTF-8, with or without a byte order mark, or in Windows-1252, when it is imported, then accents and letters such as ñ, æ, ø and å are kept.
- **AC-17**: Given a description with repeated spaces or line breaks, when it is imported, then each group becomes a single space, without spaces at the ends. If it is over 200 characters, it is saved cut to 200.
- **AC-18**: Given two imports of the same file sent at once into an account, when both end, then each transaction is there only once.
- **AC-19**: Given an account with a pending import, when someone tries to delete it, then the response is 409. Imports that have ended do not prevent deleting an account without transactions.
- **AC-20**: Given an import that has ended, successfully or not, when the database is reviewed, then the content of the file is no longer stored. The logs of the API and PostgreSQL do not include amounts, descriptions, content or the name of the file.

## Out of scope

- Excel, PDF, OFX and direct connection to banks.
- Recognizing the bank or guessing the columns, and remembering the options for next time.
- Preview before importing.
- Undoing a whole import: transactions are deleted one by one.
- Reading the currency from the file: amounts are taken in the currency of the account.
- Detecting as equal transactions with different descriptions.
- Recognizing an imported transaction through more than one statement: if it was recognized by its corrected data and is corrected again, importing that second statement again adds it.
- Detecting an unquoted delimiter when the row is also missing its last column: the number of columns matches. The README warns about it.
- Web interface.
