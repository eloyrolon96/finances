# 008 · spending reports

## Problem

A person has their transactions together and categorized, but still cannot answer the basic question: how much do I spend, and on what? Adding up by hand is slow and easy to get wrong: refunds hide in the list, and moving money between own accounts looks like spending and income.

## Expected behavior

A person asks for the summary of a period and gets, for each currency they used, how much they spent, how much came in, the difference, and the detail by category. Currencies are never mixed or converted.

They can also ask for the evolution between two months: the same summary for each month, to see how spending changes.

Both cover all their accounts, or only one if they say so.

**How it is counted**

- The amounts of a category are added together, so a refund reduces what was spent: -100 and +20 in Shopping are 80 spent.
- If the result of a category is negative, it is spending; if it is positive, it is income. The totals add up the categories.
- Transactions without a category are not netted, because they can be unrelated: the ones going out count as spending and the ones coming in as income.
- A category can be marked as excluded from reports. Its transactions do not count, and the summary says how many were left out. Transfers starts out marked, so that moving money between own accounts or paying a card does not count twice.

## Acceptance criteria

- **AC-1**: Given transactions in several categories, when the person asks for the summary of a period, then they get the spending, the income and the difference, and for each category its amount and number of transactions. The totals are exactly the sum of the detail.
- **AC-2**: Given a category with purchases and refunds, when it is in a summary, then its amount is the net one. If refunds exceed purchases, it counts as income. If they cancel out, it appears with zero.
- **AC-3**: Given transactions without a category, when they are in a summary, then the ones going out are added to spending and the ones coming in to income, separately, and they are shown as having no category.
- **AC-4**: Given transactions in several currencies, when a summary is requested, then there is one block for each currency with transactions in the period, and no amount mixes two of them.
- **AC-5**: Given a period, when the summary is requested, then only the transactions between both dates count, with both ends included.
- **AC-6**: Given an excluded category, when a summary is requested, then its transactions are in neither the totals nor the detail, and each currency says how many were left out.
- **AC-7**: Given an own category, when the person marks or unmarks it as excluded, then they see it in their categories and the following reports respect it, also for past periods. Renaming it without mentioning the mark keeps the mark. New categories are not excluded unless stated.
- **AC-8**: Given a new person, when they list their categories, then only Transfers is excluded. People registered before this feature get it marked too, if they still have a category with that name.
- **AC-9**: Given a first and a last month, when the person asks for the evolution, then they get every month between them, in order and with both included, also those without transactions. Each month is equal to the summary of that month.
- **AC-10**: Given several accounts, when a summary or an evolution is requested for one, then only its transactions count. Without an account, those of all the person's accounts do.
- **AC-11**: Given two people with transactions, when one asks for a report, then nothing of the other's is counted.
- **AC-12**: Given the detail of a summary, when it is received, then spending goes from the highest to the lowest amount, and so does income. Ties are resolved by name.
- **AC-13**: Given a transaction that is added, corrected, categorized or deleted, when the report is requested again, then it reflects the change right away.
- **AC-14**: Given the OpenAPI documentation, when it is requested, then it describes both reports and the mark of the categories, with their error responses.

## Errors and edge cases

- **AC-15**: Given a request without one of the dates or months, with one that does not exist or has another format, or with an end before the start, then the response is 400 with the failing field.
- **AC-16**: Given an evolution of more than 36 months, when it is requested, then the response is 400 with the failing field. One of 36 works.
- **AC-17**: Given an account that does not exist or belongs to another person, when a report is requested for it, then the response is 400 with the failing field, the same in both cases.
- **AC-18**: Given a period without transactions, when the summary is requested, then the response is 200 without any currency block. If all of them are excluded, the currency appears with zero totals and the number left out.
- **AC-19**: Given the largest allowed amounts, when they are added, then the result is exact, without rounding or errors.
- **AC-20**: Given a mark that is not true or false, when a category is created or changed, then the response is 400 with the failing field and nothing is saved.
- **AC-21**: Given 50,000 transactions, when an evolution of 36 months is requested, then it takes less than 2 seconds on the development machine.
- **AC-22**: Given the use of the reports, when the logs of the API and PostgreSQL are reviewed, then no amounts or category names appear.

## Out of scope

- Conversion between currencies.
- Account balances and budgets.
- Comparing with the previous period, averages and forecasts.
- Weekly or yearly evolution: a summary accepts any period.
- Recognizing on its own which transactions are transfers.
- Excluding a single transaction from the reports.
- Charts, and exporting to CSV or PDF.
- Alerts: spec 009.
- Web interface.
