# 006 · english codebase

## Problem

The project is written in Spanish: code, API, database, documents and commits. It is about to be published on GitHub, where the people evaluating it for a .NET backend role may not read Spanish. Nothing has been published yet, so names and history can still change without breaking anyone.

## Expected behavior

Someone who opens the repository finds everything in English: code, comments, tests, API, error messages, database, README, specs, development workflow and history. The project is called Finances.

The application does exactly what it did before. Only names and texts change, following this glossary.

**Routes**

| Before | After |
|---|---|
| `/usuarios`, `/usuarios/yo` | `/users`, `/users/me` |
| `/sesiones`, `/sesiones/actual` | `/sessions`, `/sessions/current` |
| `/cuentas/{id}` | `/accounts/{id}` |
| `/cuentas/{id}/movimientos/{id}` | `/accounts/{id}/transactions/{id}` |
| `/cuentas/{id}/importaciones/{id}` | `/accounts/{id}/imports/{id}` |

**Fields and values**

| Where | Before | After |
|---|---|---|
| Users and sessions | `contrasena`, `credencial`, `venceComoMaximoEn` | `password`, `token`, `expiresAt` |
| Accounts | `nombre`, `tipo`, `moneda` | `name`, `type`, `currency` |
| Account types | `bancaria`, `tarjeta`, `efectivo` | `bank`, `card`, `cash` |
| Transactions | `fecha`, `importe`, `descripcion` | `date`, `amount`, `description` |
| Transaction list | `desde`, `hasta`, `pagina`, `tamano`, `hayMas` | `from`, `to`, `page`, `pageSize`, `hasMore` |
| Import form | `archivo`, `columnaFecha`, `columnaDescripcion`, `columnaImporte` | `file`, `dateColumn`, `descriptionColumn`, `amountColumn` |
| Import form | `columnaSalidas`, `columnaEntradas`, `invertirSigno` | `outflowColumn`, `inflowColumn`, `invertSign` |
| Import form | `formatoFecha`, `separador`, `separadorDecimal`, `filaEncabezados` | `dateFormat`, `delimiter`, `decimalSeparator`, `headerRow` |
| Date formats | `AAAA-MM-DD`, `DD/MM/AAAA`, ... | `YYYY-MM-DD`, `DD/MM/YYYY`, ... |
| Separators | `coma`, `puntoYComa`, `tabulacion`, `punto` | `comma`, `semicolon`, `tab`, `dot` |
| Import result | `estado`, `subidaEn`, `filasLeidas`, `agregados`, `omitidos` | `status`, `uploadedAt`, `rowsRead`, `added`, `skipped` |
| Import result | `motivo`, `totalDeErrores`, `errores`, `fila`, `campo` | `reason`, `totalErrors`, `errors`, `row`, `field` |
| Import status | `pendiente`, `completada`, `fallida` | `pending`, `completed`, `failed` |
| Health | `base`: `sana`, `no disponible` | `database`: `healthy`, `unavailable` |

**Tables**: `users`, `sessions`, `login_attempts`, `accounts`, `transactions` and `imports`.

## Acceptance criteria

- **AC-1**: Given the files tracked by Git, when their names and contents are reviewed, then no Spanish remains. The exceptions are this glossary and sample data that is in another language on purpose, such as accented text or bank column names in tests.
- **AC-2**: Given the running API, when the routes, fields and values of the glossary are used, then they work, and the OpenAPI document describes only the new names. The old routes do not exist.
- **AC-3**: Given the test suite before the change, when it is compared with the new one, then every test has an English equivalent that checks the same thing, none was removed or weakened, and all of them pass.
- **AC-4**: Given an empty database, when the migrations run, then the tables and columns have English names, and running them again changes nothing.
- **AC-5**: Given the README, when its steps are followed on a clean machine with Docker, then the API starts, and the sample statement can be imported twice without duplicates.
- **AC-6**: Given the development workflow, when its commands, checks and hooks are used, then they work as before and answer in English. The translated specs 001, 002, 004 and 005 keep the same criteria and remain approved.
- **AC-7**: Given the repository, when its history is reviewed, then `main` has a single commit, with an English message, and no Spanish content can be reached from any branch or tag.

## Errors and edge cases

- **AC-8**: Given the previous history, when the new one replaces it, then a complete backup already exists outside the project, and restoring it into another folder has been checked to give the same 16 commits.
- **AC-9**: Given the local Docker volume `finanzas_datos`, when the new version runs, then it uses a different, empty volume and the old one is not modified or deleted.
- **AC-10**: Given any error response, when it is returned, then its message is in English and the status code and failing field are the same as before, with the names of the glossary.

## Out of scope

- New features and behavior changes, including the known limits listed in spec 005.
- Support for several languages.
- Renaming the local folder `C:\dev\finanzas`.
- Publishing to GitHub: it is done afterwards.
