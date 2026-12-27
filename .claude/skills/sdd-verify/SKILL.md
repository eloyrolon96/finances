---
name: sdd-verify
description: Checks the implementation against each acceptance criterion with an independent reviewer and closes the spec. Use when the tasks are finished.
---

Spec: $ARGUMENTS (if empty, the active one)

1. Run `node tools/sdd.mjs check`. If it fails, fix it before going on.
2. Launch the `sdd-verifier` subagent with the path of the spec. Do not give it your conclusions in advance: its value is looking without your context.
3. Fix what does not pass and verify again. If you disagree with a finding, show both arguments to the user.
4. When every criterion passes, run `node tools/sdd.mjs done`.
5. Report the result for each criterion, including what could not be checked.
