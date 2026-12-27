# 007 · transaction categories

## Problem

A person can already bring months of transactions together, but they are a flat list of bank descriptions: it does not say what the money goes on. Classifying hundreds of imported rows one by one is not realistic. Transactions need a category, assigned automatically when possible, before spending can be reported (spec 008).

## Expected behavior

Each person has their own categories. They start with a basic list, in English: Groceries, Eating out, Housing, Utilities, Transport, Health, Shopping, Entertainment, Subscriptions, Travel, Income, Transfers and Other. They can create, rename and delete categories, including the initial ones.

A transaction has one category or none. The person can assign it, change it or remove it by hand.

They can also create rules: "if the description contains this text, use this category". Rules apply on their own to each new transaction, whether imported or entered by hand without a category. Uppercase and lowercase are treated as equal; accents are not. If several rules match, the one with the longest text wins, because it is the most specific.

Creating or changing a rule does not touch existing transactions. When the person asks for it, the rules are applied to all their transactions without a category, in every account. Those that already have one never change.

They can list the transactions of an account that have a given category, or none.

## Acceptance criteria

- **AC-1**: Given a new person, when they list their categories, then they get the 13 initial ones. People registered before this feature get them too.
- **AC-2**: Given a logged-in person, when they create a category with a valid name or rename one, then they see it with that name in their list, and the transactions and rules that use it are still linked to it.
- **AC-3**: Given a category with transactions and rules, when the person deletes it, then its rules are deleted, its transactions remain without a category and the rest of their data does not change. Deleted initial categories do not come back.
- **AC-4**: Given an own transaction, when the person assigns, changes or removes its category, then viewing it and listing it show the new state, and its date, amount and description do not change.
- **AC-5**: Given a transaction with a category, when the person corrects its date, amount or description without mentioning the category, then it keeps the category and the rules are not applied again.
- **AC-6**: Given an own category, when the person creates a rule with a valid text, then it appears in their list of rules. They can change its text and its category, and delete it. None of this changes the category of existing transactions.
- **AC-7**: Given a rule, when a statement is imported, then the transactions added whose description contains the text, in uppercase or lowercase, get its category. Those that match no rule have none.
- **AC-8**: Given a rule, when a matching transaction is entered by hand without a category, then it gets the one of the rule. If the person gives a category, that one is kept.
- **AC-9**: Given several rules that match a description, when they are applied, then the one with the longest text wins.
- **AC-10**: Given transactions with and without a category in several accounts, when the person applies the rules, then only the ones without a category that match get one, and the response says how many changed. Applying them again right away changes zero.
- **AC-11**: Given a transaction with a category, when the statement that contains it is imported again, then it is not duplicated and its category does not change.
- **AC-12**: Given an account with transactions, when the person lists them by a category or asks for those without one, then they get only those, and it can be combined with the period and the pages of spec 004.
- **AC-13**: Given a category or a rule of another person, when someone tries to view it, modify it or delete it, then the response is 404, the same as for an identifier that does not exist, and nothing changes. Applying rules never affects the transactions of another person.
- **AC-14**: Given the OpenAPI documentation, when it is requested, then it describes all the operations of categories and rules, and the category in transactions, with their error responses.

## Errors and edge cases

- **AC-15**: Given a category name that is empty or over 50 characters, or a rule text that is empty or over 200 characters, when it is saved, then the response is 400 with the failing field and nothing is saved. Spaces at the ends are removed before checking.
- **AC-16**: Given a category name or a rule text that the person already has, ignoring uppercase and lowercase, when they save another one equal, then the response is 409 and nothing is saved, even if both requests arrive at once. Two people can use the same ones.
- **AC-17**: Given a category that does not exist or belongs to another person, when it is used in a transaction, a rule or a list filter, then the response is 400 with the failing field, the same in both cases, and nothing changes.
- **AC-18**: Given a rule text with characters such as `%`, `_`, `\`, `*` or `.`, when it is applied, then they are matched literally.
- **AC-19**: Given a person with 100 categories or 500 rules, when they create one more, then the response is 409 with the reason and it is not created.
- **AC-20**: Given a category that is deleted while a statement is imported or the rules are applied, when both end, then the import is not lost and no transaction is left with a category that does not exist.
- **AC-21**: Given the normal use and the errors of this spec, when the logs of the API and PostgreSQL are reviewed, then no category names, rule texts, amounts or descriptions appear.

## Out of scope

- Totals and reports by category: spec 008. Alerts: spec 009.
- Subcategories, several categories per transaction, colors and icons.
- Rules by amount, sign, date or account, and regular expressions.
- Learning from corrections or suggesting categories, with or without AI.
- Protecting a transaction left without a category on purpose: applying the rules can assign it one.
- Undoing an application of the rules, and changing the category of several transactions at once.
- Merging categories, and translating the initial ones.
- Web interface.
