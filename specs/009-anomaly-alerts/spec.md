# 009 · anomaly alerts

## Problem

A duplicate charge or a subscription that went up is easy to miss among hundreds of transactions, above all with several banks. Finding them means comparing statements by hand, month by month, and whoever does not do it pays more than they should without knowing.

## Expected behavior

The app reviews the transactions on its own after each import and each change, and keeps a list of alerts. Each one says what was found and which transactions it is about, so that the person can decide whether to complain.

It detects two situations, only in money going out and within the same account:

- **Possible duplicate charge**: two charges from the same merchant, for the same amount and at most 3 days apart.
- **Subscription that went up**: a charge that repeated every month for the same amount and arrives with a higher one.

The person can dismiss an alert they have already reviewed, see the dismissed ones and restore them. An alert disappears on its own if its transactions are corrected or deleted and there is nothing strange anymore.

**How it is decided**

- **Same merchant**: the descriptions have the same letters, ignoring case, numbers, symbols and spaces. `NETFLIX.COM 0123` and `Netflix.com 0456` are the same. If a description has no letters, it is compared in full.
- **Duplicate**: each charge is compared with the closest previous equal one. Three equal charges in a row give two alerts. A usual expense, such as a daily coffee, does not alert: that is when there are at least 5 other equal charges in the 30 days before the first of the pair.
- **Every month**: between 26 and 35 days apart.
- **Went up**: the charge is higher than the one of the previous month, which was equal to the one of the month before. It does not alert if the same higher amount was also charged the previous month, or if the old amount is still being charged: those are two different subscriptions, or a separate purchase.

## Acceptance criteria

- **AC-1**: Given two charges in an account from the same merchant, for the same amount and 0, 1 or 3 days apart, when they are reviewed, then there is one duplicate alert with both. With 4 days there is none.
- **AC-2**: Given two charges close in time with another amount, another merchant or in another account, or two equal amounts coming in, when they are reviewed, then there is no duplicate alert.
- **AC-3**: Given descriptions that only differ in case, numbers, symbols or spaces, when they are compared, then they are the same merchant. Two without letters are the same only if they are equal in full.
- **AC-4**: Given three equal charges on consecutive days, when they are reviewed, then there are two alerts, each one with a charge and the previous one.
- **AC-5**: Given a charge with at least 5 equal ones in the 30 days before the first of the pair, when it is reviewed, then there is no duplicate alert. With 4 there is.
- **AC-6**: Given two equal charges a month apart and a third one a month later with a higher amount, when they are reviewed, then there is one alert for the subscription, with the previous amount, the new one and the three charges. Both 26 and 35 days count as a month; 25 and 36 do not.
- **AC-7**: Given a monthly charge that goes down, stays the same, or whose two previous amounts were different, when it is reviewed, then there is no subscription alert.
- **AC-8**: Given two subscriptions of the same merchant with different amounts, or a subscription and a separate higher purchase, when the old amount is still charged, then there is no subscription alert.
- **AC-9**: Given an import that ends or a transaction that is added, corrected or deleted, when a few seconds go by, then the alerts of that account match its current transactions, without the person asking for it. An import does not take longer to complete because of this.
- **AC-10**: Given an alert whose transactions are corrected or deleted so that the situation no longer exists, when they are reviewed, then it disappears, whether or not it was dismissed. If the situation still exists, the alert is the same one and shows the current data.
- **AC-11**: Given an active alert, when the person dismisses it, then it moves from the active list to the dismissed one, and new reviews do not activate it again. When they restore it, it goes back to the active list. Repeating either action changes nothing and is not an error.
- **AC-12**: Given alerts, when the person lists them, then they get the active ones, or the dismissed ones if they ask for them, from the most recent charge to the oldest. They can ask for a single account and for pages, with the limits of spec 004. Going through the pages gives each alert once.
- **AC-13**: Given an alert, when the person views it, then they see its type, account, whether it is dismissed, and the date, amount, currency and description of each of its transactions.
- **AC-14**: Given a person with transactions from before this feature, when the app is updated, then their accounts are reviewed without them doing anything.
- **AC-15**: Given an alert of another person, when someone tries to view it, dismiss it or restore it, then the response is 404, the same as for an identifier that does not exist, and nothing changes. The lists only show own alerts.
- **AC-16**: Given the OpenAPI documentation, when it is requested, then it describes all the alert operations, with their error responses.

## Errors and edge cases

- **AC-17**: Given a pending review, when the API restarts or the connection to the database is lost, then the review is done afterwards and no alert is missing or repeated.
- **AC-18**: Given several changes in an account at once, or two instances of the API, when the reviews end, then each situation has a single alert and the result matches the final transactions. Dismissing during a review is not lost.
- **AC-19**: Given an account whose review fails with an unexpected error, when there are others pending, then the others are reviewed, and imports and transactions keep working.
- **AC-20**: Given a list request with an unknown status, an account that does not exist or belongs to another person, or a page out of range, then the response is 400 with the failing field.
- **AC-21**: Given an account with 50,000 transactions, when it is reviewed, then it takes less than 10 seconds on the development machine.
- **AC-22**: Given an account that is deleted, when it has no transactions, then its pending reviews do not prevent it.
- **AC-23**: Given the reviews and the use of the alerts, when the logs of the API and PostgreSQL are reviewed, then no amounts or descriptions appear.

## Out of scope

- Sending emails or notifications: alerts are seen by asking for them.
- New subscriptions, unusual spending, and subscriptions that are weekly or yearly.
- Subscriptions whose amount changes every month, such as electricity.
- Duplicates between different accounts.
- Muting a merchant, and changing the days or the other limits.
- Marking an alert as claimed or refunded, and recognizing the refund of a duplicate.
- Leaving out transfers or excluded categories: alerts do not depend on the category.
- Web interface.
