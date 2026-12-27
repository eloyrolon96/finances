# 010 · web interface

## Problem

Everything the app does can only be used by sending requests to the API by hand. A person with accounts at several banks cannot use it that way, and whoever evaluates the project has to copy commands and read JSON to see that it works. A simple web page is needed that covers the main path from the statement to the result.

## Expected behavior

When opening the address of the app in a browser, a person registers or logs in. From there they can:

- **Accounts**: see them, create, rename and delete them.
- **Import**: choose an account, a CSV and how to read it. The page shows the first lines of the file, to see the names of the columns, and then the result or the errors by row.
- **Transactions**: see those of an account by pages, filter them by period and by category, and change the category of each one.
- **Reports**: see what they spent and what came in during a period, by category and currency, and the evolution by month, with bars and numbers.
- **Alerts**: see the possible duplicate charges and the subscriptions that went up, dismiss them and restore them.

The interface is in English, works on a computer and on a phone, and only uses the existing API. It does not decide anything about money: it shows what the API calculates.

## Acceptance criteria

- **AC-1**: Given the project started with the README command, when the person opens the root address in a browser, then they see the page, without installing or starting anything else. The addresses of the API keep working the same.
- **AC-2**: Given a new person, when they register with a valid email and password, then they are logged in and see the accounts page, which tells them how to start.
- **AC-3**: Given a logged-in person, when they reload the page or open one of its addresses directly, then they are still logged in and on that page. When they log out, the session ends in the API too, and going back in the browser does not show their data.
- **AC-4**: Given a session that has expired, when the person does something, then they are taken to the login page with an explanation, and after logging in they return to where they were.
- **AC-5**: Given the accounts page, when the person creates, renames or deletes an account, then the list shows it without reloading. Before deleting, they are asked to confirm.
- **AC-6**: Given a CSV chosen by the person, when they see the import form, then its first 10 lines are shown, with accents read correctly in UTF-8 and Windows-1252. The file is not sent until they confirm.
- **AC-7**: Given an import that was sent, when it ends, then the page shows on its own how many rows it read, added and skipped, with a link to the transactions. If it failed, it shows the reason and the row, field and reason of each error.
- **AC-8**: Given an account with transactions, when the person views them, then they see date, description, category and amount with its currency, from newest to oldest, and can go through all the pages. The period and category filters, also for the ones without a category, can be combined and stay when reloading.
- **AC-9**: Given a transaction, when the person changes or removes its category, then it is saved right away and the page shows it. If it cannot be saved, it goes back to the previous one and says so.
- **AC-10**: Given a period, when the person views the summary, then they see for each currency the spending, the income, the difference, the detail by category and how many transactions were left out, the same as the API gives. It starts with the current month, and an account can be chosen.
- **AC-11**: Given the evolution, when the person views it, then they see the last 12 months with bars of spending and income for each currency, and the same numbers in a table. They can change the first and the last month.
- **AC-12**: Given alerts, when the person views them, then each one explains in one sentence what was found, with the transactions it is about. They can dismiss it, see the dismissed ones and restore them. The menu shows that there are active alerts.
- **AC-13**: Given amounts, when they are shown, then they have two decimals, thousands separators and the currency, and are exactly those of the API, also the largest one allowed.
- **AC-14**: Given a screen 360 pixels wide, when any page is used, then everything can be read and done without scrolling the whole page sideways.
- **AC-15**: Given a person who uses the keyboard or a screen reader, when they go through the main path, then every field has a name, the focus is visible, errors are announced, and nothing depends only on color. An automatic accessibility check finds no serious problems on any page.

## Errors and edge cases

- **AC-16**: Given data rejected by the API, when a form is sent, then the message appears next to the field and what was written is not lost. This includes a wrong password, a repeated email and a blocked login.
- **AC-17**: Given that the API does not respond or gives an unexpected error, when the person does something, then they see a message they can understand and can retry. The page is never left blank or waiting forever.
- **AC-18**: Given a button that saves or sends, when it is pressed twice in a row, then the action is done once.
- **AC-19**: Given lists without data, a period without transactions or an address that does not exist, when they are viewed, then the page says so and offers what to do next.
- **AC-20**: Given descriptions, names or file contents with HTML or code, when they are shown, then they appear as text and nothing is executed. The page does not load anything from other sites, and the server forbids it.
- **AC-21**: Given two people who use the same browser one after the other, when the second one logs in, then nothing of the first one is shown.
- **AC-22**: Given the logs of the server, when the page is used, then no amounts, descriptions, names of files or tokens appear in them, nor in the addresses of the page.
- **AC-23**: Given the project checks, when `node tools/sdd.mjs check` is run, then they include the build and the tests of the interface, also a complete walkthrough in a real browser, and the same is done in continuous integration.

## Out of scope

- Entering, correcting or deleting transactions by hand, and managing categories and rules: they stay in the API.
- New operations in the API and changes in the existing ones.
- Guessing the columns of the CSV, and remembering the options for next time.
- Interactive charts, dark theme and other languages.
- Changing or recovering the password: it goes in its own spec.
- Working without a connection, installing it as an application and notifications.
- Old browsers: the current versions of Chrome, Edge, Firefox and Safari. The automatic walkthrough uses Chromium.
- Publishing the demo: spec 011.
