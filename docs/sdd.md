# SDD harness for Claude Code

It requires Node 18 or later. On Windows, also Git Bash.

## Usage

Open this folder in Claude Code and type, in order:

| Step | Command | Result |
|---|---|---|
| Only once | `/sdd-init your idea` | Purpose, stack, principles and checks |
| 1 | `/sdd-spec feature` | `spec.md`, which you approve |
| 2 | `/sdd-plan` | `plan.md` and `tasks.md`, which you approve |
| 3 | `/sdd-implement` | Code and tests |
| 4 | `/sdd-verify` | Independent review and closing |

For small changes, ask for the quick path: it unlocks the code without a spec until it is closed.

## What the harness controls

- **Before editing code**: the spec and the plan must be approved. If they change afterwards, the approval is no longer valid.
- **When approving**: no `[CLARIFY]` points can remain and each criterion needs at least one task.
- **At the end of a turn with code changes**: the checks in `sdd.config.json` run. If they fail, Claude gets the error and keeps working.

The control covers Claude's editing tools, not files written from the terminal. It is a process guide, not a security barrier.

## Files

- `CLAUDE.md`: rules that Claude reads in every session
- `docs/constitution.md`: what applies to the whole project
- `specs/`: one folder per feature, plus the templates
- `sdd.config.json`: checks and paths that can be edited without a spec
- `tools/sdd.mjs`: status, approvals and hooks
- `.claude/`: skills, reviewer, permissions and hooks

Harness tests: `node --test tools/sdd.test.mjs`
