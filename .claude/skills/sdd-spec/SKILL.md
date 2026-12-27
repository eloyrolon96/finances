---
name: sdd-spec
description: Writes the specification of a new feature (what and why, with acceptance criteria). Use when asked to build or change a behavior and there is no spec for it.
---

Request: $ARGUMENTS

1. Read `docs/constitution.md` and run `node tools/sdd.mjs status`. If there is already a spec for this request, activate it with `node tools/sdd.mjs use <number>` and continue with it.
2. If it is new, create it: `node tools/sdd.mjs new "short title"`. If the request combines several independent features, suggest splitting it.
3. Fill in `spec.md`:
   - Describe what it does and why. The how goes in the plan.
   - Each criterion (AC-1, AC-2...) is an observable result that a test can pass or fail.
   - Cover the important errors and edge cases with their own criterion.
4. Do not make up what you do not know: leave it as `[CLARIFY: question]` and ask. Settle every point before going on.
5. Show a summary with the criteria and the assumptions you made, and ask whether they approve it.
6. Only with an explicit yes: `node tools/sdd.mjs approve <number> spec`. Then offer `/sdd-plan`.
