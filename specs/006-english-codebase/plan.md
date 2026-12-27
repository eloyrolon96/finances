# Plan 006 · english codebase

## Approach

Translate in place, layer by layer, starting from the domain, so that the compiler points out every name that is still pending. The tests are translated together with the code they check and are the proof that behavior did not change. The history is replaced last, once everything passes and has been reviewed.

## Components and files

- **Solution**: `Finances.slnx`, `src/Finances.*` and `tests/Finances.*`, with `Dockerfile`, `compose.yaml` and `sdd.config.json` updated.
- **Domain**: `Money`, `User`, `Session`, `Account`, `Transaction`, `StatementImport`, `ReadingOptions`, `StatementRow`, `RowReader` and `StatementMatcher`.
- **Infrastructure**: `FinancesDbContext`, `LoginAttemptGuard`, `CsvStatementReader`, `ImportProcessor` and one new initial migration.
- **API**: `Users`, `Sessions`, `Accounts`, `Transactions`, `Imports`, `ImportWorker`, `SessionAuthentication` and `ApiDocumentation`.
- **Workflow**: `CLAUDE.md`, `.claude/`, `docs/`, `specs/` and `tools/sdd.mjs` with its tests. The marker for open questions is translated too.

## Data and interfaces

The names are those of the glossary in the spec. The connection string is now `ConnectionStrings__Finances`. The Compose project is `finances`, with its own volume, `finances_data`.

## Decisions

- **Migrations rebuilt as a single initial one**: the old ones have Spanish names and there is no data to keep.
- **Test inventory before and after**: the number of test cases per class is recorded first and compared at the end, so none can be lost while renaming.
- **Translated by meaning, not word by word**: comments and messages keep the reason they explain.
- **History replaced through a new root commit**: `main` moves to it only after the backup has been restored and checked. The unreachable Spanish commits stay on this machine until Git cleans them up, and are never pushed.
- **The local folder keeps its name**: renaming it would break the open session and Claude's saved memory.

## Risks

- A Spanish word may go unnoticed: a search for accents and common Spanish words covers every tracked file and file name, and the independent reviewer repeats it.
- Import fingerprints and stored values depend on texts such as the status: the database starts empty, and the import tests cover them.
- A failure while editing the workflow tool could disable its own checks: its tests run before and after, and it is changed in a single step.
- The backup could be incomplete: it is restored into another folder and compared commit by commit before touching `main`.
