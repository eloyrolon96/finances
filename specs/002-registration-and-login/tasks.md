# Tasks 002 · registration and login

Each task says which criteria it covers and how it is checked.
- [x] T1. `Email`, `User` and `Session` in the domain (AC-6, AC-10, AC-11). Check: unit tests for format, normalization and expiry.
- [x] T2. Tables, unique email index and migration (AC-10). Check: test that inserts the same email twice, and repeated migration.
- [x] T3. Registration (AC-1, AC-10, AC-11). Check: tests for creation, invalid data, duplicates and simultaneous registrations.
- [x] T4. Login, authentication and own user account (AC-1, AC-2, AC-3, AC-4, AC-7, AC-12). Check: tests with two users, altered tokens and a second instance of the API on the same database.
- [x] T5. Logout and session expiry (AC-5, AC-6). Check: tests with two sessions and a simulated clock.
- [x] T6. Block after failed attempts (AC-13). Check: tests with a simulated clock, an unknown email and simultaneous attempts.
- [x] T7. Access closed by default and OpenAPI documentation (AC-8, AC-9). Check: test that goes through the endpoints and compares the public ones with the allowed list; another that reads the documentation.
- [x] T8. Review of sensitive data (AC-14). Check: test that looks for password, token and email in the logs, and for password and token in every table.
- [x] T9. README and full walkthrough with Docker Compose (AC-1, AC-2, AC-5, AC-7). Check: registration, login, API restart and logout; checks passing.
