# Project

What it is and what it is built with: see `docs/constitution.md`. If it still has `[CLARIFY]` points, suggest running `/sdd-init` before anything else.

## Language

Everything in the repository is written in English: code, comments, tests, API, documents, specs and commit messages. In the chat, answer in the language the user writes in.

## Workflow (SDD)

1. `/sdd-spec`: what is built and why. The user approves.
2. `/sdd-plan`: how it is built, split into tasks. The user approves.
3. `/sdd-implement`: code, task by task.
4. `/sdd-verify`: check against the acceptance criteria.

Current status: `node tools/sdd.mjs status`

## Rules

- A hook blocks code edits without an approved spec and plan. If it blocks you, follow the workflow. Do not get around it by writing files from the terminal.
- Run `approve` or `quick` only after the user explicitly agrees in the chat.
- If you find out while implementing that the spec or the plan is wrong, stop, fix the document and ask for a new approval.
- For small changes without design decisions (a typo, a style tweak, an obvious bug), offer the quick path: `node tools/sdd.mjs quick "reason"`, and close it with `node tools/sdd.mjs done`.
- Do not consider anything finished without having run `node tools/sdd.mjs check`.
