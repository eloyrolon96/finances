---
name: sdd-init
description: Defines the purpose, stack, principles and checks of a new project. Use when starting the project or if docs/constitution.md has [CLARIFY] points.
---

Initial idea: $ARGUMENTS

1. Read `docs/constitution.md` and look at what is in the repo.
2. Ask for what is missing about purpose, users, stack and limits, a few questions at a time. If the user has no preference for a stack, recommend one and explain why in one sentence.
3. Fill in `docs/constitution.md`. Principles must be checkable: "clean code" is no good.
4. Fill in `checks` in `sdd.config.json` with the commands of the stack, from fastest to slowest. Format: `{ "name": "tests", "command": "npm test" }`. They must end on their own, without watch mode.
5. Show a summary and propose as the first spec a minimal skeleton that works end to end, including the checks. It is created with `/sdd-spec`.

Do not write product code in this step.
