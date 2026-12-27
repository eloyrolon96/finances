---
name: sdd-implement
description: Implements the tasks of the active spec, one by one and with tests. Use when the spec and the plan are approved.
---

Scope: $ARGUMENTS (if empty, all pending tasks)

1. Run `node tools/sdd.mjs status`. If code is not unlocked, resolve what is missing with the matching skill.
2. Read `spec.md`, `plan.md` and `tasks.md` of the active spec.
3. For each pending task, in order:
   - Write the test for the criterion it covers first and check that it fails for the expected reason. If the task does not lend itself to a test, use the check it gives.
   - Implement the minimum to make it pass.
   - Run `node tools/sdd.mjs check`.
   - Tick the box in `tasks.md` only when everything passes.
4. If the plan does not work or a task is missing, stop and explain the problem. Editing the plan or the spec voids its approval and it must be requested again.
5. Do not weaken or delete tests to make them pass, and do not add things outside the spec.
6. When finished, continue with `/sdd-verify`.
