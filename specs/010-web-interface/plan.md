# Plan 010 · web interface

## Approach

A React application with TypeScript in `web/`, which is compiled into static files inside the Docker image and served by the API itself. There is no other server and no other address, and the page only uses the current endpoints.

## Components and files

- `web/`: pages to log in, accounts, import, transactions, reports and alerts; a single client of the API, and shared components for forms, messages and bars.
- `Finances.Api`: new `WebInterface.cs`, which serves the files, answers the addresses of the page and adds the security headers. The endpoints do not change.
- Project: `Dockerfile` with a Node stage, `sdd.config.json` with the new checks, CI, README and the stack in the constitution.

## Data and interfaces

- The root leads to `/app`, and every page hangs from it: `/app/login`, `/app/register`, `/app/accounts`, `/app/import`, `/app/transactions`, `/app/reports` and `/app/alerts`. `/accounts` and `/alerts` already belong to the API, and reloading would confuse them.
- Filters go in the address, only with dates and identifiers: never amounts, descriptions or names.

## Decisions

- **Dependencies:** React and React Router for the page; Vite, TypeScript, ESLint, Vitest, Testing Library, Playwright and axe only for development. No library of components, state or charts: the bars are HTML and CSS.
- **The session is kept in `localStorage`:** it is still open after reloading and in another tab. A cookie that JavaScript cannot read would be safer, but it requires changing the API, which is out of scope. It is made up for with a policy that only allows the page's own code.
- **Amounts are read as text, not as numbers:** JavaScript rounds very large totals. The page formats them but never adds them up.
- **Browser tests against Docker Compose:** in a project, port and volume of their own, deleted at the end. They test the same thing that whoever evaluates starts, and do not touch local data.

## Risks

- The checks will take longer: the browser tests reuse a single start of Docker, and T10 measures the total.
- npm dependencies age: their versions are fixed in the lock file.
- The first time, Chromium has to be downloaded for Playwright, a few hundred MB: the README explains it.
