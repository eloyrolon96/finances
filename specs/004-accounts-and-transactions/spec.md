# 004 · accounts and transactions

## Problem

A person with accounts at more than one bank has their transactions scattered. The API already knows who makes each request, but it does not store anything about their finances yet. A place is needed to bring accounts and transactions together before they can be imported, classified and analyzed in the following specs.

## Expected behavior

A logged-in person registers their accounts: bank accounts, cards or cash. Each one has a name, a type and a currency: EUR, USD or DKK. They can see the list, change the name and delete the ones without transactions.

In each account they enter transactions by hand, with date, amount and description. A negative amount is money going out and a positive one is money coming in, also on cards: a purchase is negative. The currency is always the one of the account. They can view them by period, correct them and delete them.

Nobody sees or modifies the accounts and transactions of another person, nor can they find out whether they exist.

## Acceptance criteria

- **AC-1**: Given a logged-in person, when they create an account with a valid name, type and currency, then the account appears in their list with that data.
- **AC-2**: Given an own account, when the person changes its name, then they see it with the new name. The type and the currency cannot be changed.
- **AC-3**: Given an own account without transactions, when the person deletes it, then it no longer appears in the list and requesting it returns 404.
- **AC-4**: Given an own account, when the person enters a transaction with a valid date, amount and description, then requesting it shows that data unchanged, with the exact amount and the currency of the account.
- **AC-5**: Given an own transaction, when the person corrects its date, amount or description, then they see the new data. When they delete it, it no longer appears in the list and requesting it returns 404.
- **AC-6**: Given an account with transactions, when the person lists them, then they get them from newest to oldest. If they give a from or a to date, they get only the ones in that period, with both ends included.
- **AC-7**: Given an account with more transactions than fit on a page, when the person goes through all the pages with no changes in between, then they get each transaction exactly once, even if several have the same date. A page has 50 transactions, or the requested number between 1 and 100.
- **AC-8**: Given two people with accounts and transactions, when each one lists theirs, then none of the other's appears.
- **AC-9**: Given an account or a transaction of another person, when someone tries to view it, modify it, delete it or add a transaction to it, then the response is 404, the same as for an identifier that does not exist, and the data does not change.
- **AC-10**: Given the OpenAPI documentation, when it is requested, then it describes all account and transaction operations, with their error responses.

## Errors and edge cases

- **AC-11**: Given a name that is empty or over 100 characters, an unknown type or a currency other than EUR, USD and DKK, when an account is created, then the response is 400 with the failing field and nothing is created. The same applies to the name when changing it.
- **AC-12**: Given a transaction without a date or with a nonexistent date, with a zero amount, with more than two decimals or above 999,999,999,999.99 in absolute value, or with a description that is empty or over 200 characters, when it is created or corrected, then the response is 400 with the failing field and nothing is saved. Amounts are not rounded.
- **AC-13**: Given an account with at least one transaction, when someone tries to delete it, then the response is 409 and the account and its transactions are still there. If a transaction is added while the account is being deleted, a transaction confirmed as saved is never lost.
- **AC-14**: Given a list request with an invalid date, a period that ends before it starts or a page size out of range, then the response is 400 with the failing field.
- **AC-15**: Given two transactions with the same date, amount and description in an account, when they are entered by hand, then both are saved: they may be two equal real purchases.
- **AC-16**: Given the normal use and the errors of this spec, when the logs of the API and PostgreSQL are reviewed, then no amounts, transaction descriptions or account names appear.

## Out of scope

- Importing statements: spec 005.
- Balances, totals and conversion between currencies.
- Categories, reports and alerts: specs 007 to 009.
- Linking transfers between own accounts, or a card payment with the account it is paid from.
- Account numbers, IBANs or card numbers: they are neither requested nor stored.
- Moving a transaction from one account to another.
- Archiving accounts and recovering deleted data.
- Web interface.
