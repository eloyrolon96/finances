# 002 · registration and login

## Problem

The app is going to store bank transactions, which are private data. Before storing the first one, it must know who makes each request, so that each person only accesses what is theirs. Today the API does not tell people apart.

## Expected behavior

A person creates their user account with email and password, logs in, views the data of their own user account and logs out whenever they want. They can have open sessions on several devices, and closing one does not affect the others.

Everything other than registering, logging in, checking the health of the API or reading its documentation requires a valid session.

Whoever evaluates the project finds these operations described in the OpenAPI documentation of the API.

## Acceptance criteria

- **AC-1**: Given an email without a user account and a valid password, when the person registers, then the user account is created and they can log in with those details.
- **AC-2**: Given an existing user account, when they log in with the correct email and password, then they get a session with which they can view their own user account and see their email.
- **AC-3**: Given two user accounts with open sessions, when each one views its user account, then each one sees only its own email.
- **AC-4**: Given a request without a session, or with a made-up, altered or expired session, when it asks for its user account, then it gets 401.
- **AC-5**: Given a person with two open sessions, when they close one, then that session gets 401 from the next request on and the other keeps working.
- **AC-6**: Given a session unused for 7 days, when it is used again, then it gets 401. A session in use expires anyway 30 days after it started.
- **AC-7**: Given a valid session, when the API restarts, then the session keeps working.
- **AC-8**: Given the API, when a new endpoint declares nothing about access, then it requires a session. A test fails if a public endpoint appears that is not on the allowed list: registration, login, health and documentation.
- **AC-9**: Given the OpenAPI documentation, when it is requested without a session, then it describes registration, login, logout and viewing the user account, with their error responses.

## Errors and edge cases

- **AC-10**: Given a user account with `alice@example.com`, when someone registers with `Alice@Example.com` or with surrounding spaces, then they get 409 and no other user account is created. Two are not created either if both registrations arrive at once.
- **AC-11**: Given an email with an invalid format, or a password with fewer than 12 or more than 128 characters, when registering, then the response is 400 with the failing field and the user account is not created.
- **AC-12**: Given a login with an unknown email and another with a wrong password, when the responses are compared, then they have the same code (401) and the same body.
- **AC-13**: Given 5 failed attempts in a row on the same email, whether or not the user account exists, when another attempt is made within 15 minutes, then it gets 429 even if the password is correct. After that time, they can log in.
- **AC-14**: Given a created user account and an open session, when the database and the logs are reviewed, then neither the password nor the session token appears in readable text, and the logs do not include the email either.

## Out of scope

- Verifying the email and recovering the password: they require sending emails and go in their own spec.
- Changing the email or the password and deleting the user account.
- Login with Google or other providers, and a second factor.
- Roles and user administration.
- Web interface.
- Limiting attempts by IP address.
