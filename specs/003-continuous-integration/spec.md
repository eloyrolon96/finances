# 003 · continuous integration

## Problem

The project is public on GitHub, but its checks only run on the developer's machine. Whoever evaluates it has no visible proof that it builds and that its tests pass, and a change that only works on that machine could be published without anyone noticing.

## Expected behavior

Every time a change reaches GitHub, the project is built and checked on a clean machine, with the same checks used in development. The result appears next to the commit, and the README shows whether the latest version of `main` passes.

If something fails, the developer sees which check failed and why, without having to reproduce it first.

It is also checked that the project starts with the single command given in the README, because that is the first thing an evaluator will try.

## Acceptance criteria

- **AC-1**: Given a push to any branch or a pull request to `main`, when it reaches GitHub, then the checks run on their own and the commit shows whether they passed.
- **AC-2**: Given a run, when it checks the code, then it uses `node tools/sdd.mjs check`, the same command as in development, with integration tests against a real PostgreSQL. The tests of the workflow tool run too.
- **AC-3**: Given a clean machine, when the start command of the README is run, then `GET /health/ready` returns 200 within 60 seconds of the containers starting. Building the images does not count towards that time.
- **AC-4**: Given the README, when someone opens it on GitHub, then it shows a badge with the result of the latest run on `main`, which links to the runs.
- **AC-5**: Given the test that searches the logs for private data, when the database logs take a few seconds to arrive, then the test waits for them instead of failing. If private data appears in the logs, it still fails.

## Errors and edge cases

- **AC-6**: Given a change that breaks the build, the format or a test, when it is pushed, then the run is marked as failed and its log names the check that failed and shows its output.
- **AC-7**: Given a run that hangs, when 20 minutes have passed, then it is stopped and marked as failed.
- **AC-8**: Given a new push to a branch other than `main` while its previous run is still in progress, then the previous run is cancelled. On `main`, every commit keeps its result.
- **AC-9**: Given a run, including one from a pull request by someone else, when it executes, then it only has permission to read the repository and uses no secrets.

## Out of scope

- Deploying the application or publishing its Docker image: spec 011.
- Preventing pushes to `main` when the checks fail: today a single person works on the project, directly on `main`.
- Automatic dependency updates, code coverage and security analysis.
- Running on Windows or macOS: the application is deployed on Linux.
