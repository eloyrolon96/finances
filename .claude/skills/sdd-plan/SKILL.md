---
name: sdd-plan
description: Turns an approved spec into a technical plan and a task list. Use after approving the spec and before writing code.
---

Spec: $ARGUMENTS (if empty, the active one)

1. Run `node tools/sdd.mjs status`. If the spec is not approved, go back to `/sdd-spec`.
2. Read the spec, `docs/constitution.md` and the code that will be touched. Reuse what already exists.
3. Fill in `plan.md` with the simplest approach that meets every criterion. If it does not respect a principle of the constitution, say so.
4. Fill in `tasks.md`:
   - Small, ordered tasks, each one checkable on its own.
   - Each one says which criteria it covers (AC-n) and which test or command checks it.
   - Every criterion has at least one task; `approve` enforces it.
5. Show the approach, the debatable decisions and the tasks, and ask whether they approve it.
6. Only with an explicit yes: `node tools/sdd.mjs approve <number> plan`. Then offer `/sdd-implement`.
