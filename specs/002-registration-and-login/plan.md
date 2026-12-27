# Plan 002 · registration and login

## Approach

At login, the API hands out a random token that is sent in each request as `Authorization: Bearer`. PostgreSQL only stores its hash, so logging out ends the session instantly and a restart does not affect it.

## Components and files
- `Finances.Domain`: `Email` (format and normalization), `User` and `Session` (7 and 30 day rules).
- `Finances.Infrastructure`: tables `users`, `sessions` and `login_attempts`, with their migration.
- `Finances.Api`: endpoints, token authentication and access closed by default.

## Data and interfaces
- `POST /users`: registration. Returns 201, 400 or 409.
- `POST /sessions`: login. Returns 200 with the token, 400, 401 or 429.
- `DELETE /sessions/current`: logout. Returns 204 or 401.
- `GET /users/me`: own user account. Returns 200 or 401.
- `GET /openapi/v1.json`: documentation, public.

## Decisions
- **Token stored in the database, not a JWT:** a JWT stays valid until it expires and makes immediate logout harder (AC-5). The cost is one query per request.
- **No full ASP.NET Core Identity:** it brings many tables and features that the spec does not ask for. Only its password hashing component is used, without any cryptography of our own.
- **"User" in the code, not "account":** "account" is kept for the bank accounts of spec 004.
- **Last use is recorded once a minute at most:** it avoids a write on every request. A session can expire up to a minute before the 7 days.
- **Attempts are counted in the database, by hash of the email:** the block survives restarts and does not store emails of people without a user account.

## Risks
- An unknown email could respond faster and give itself away: a password hash is computed in that case too.
- A duplicate email error can reach the logs with the data: the test in T8 covers it.
- The token travels in every request: the public demo will need HTTPS, to be settled in the deployment spec.
