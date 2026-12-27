import { Link, useLocation, useNavigate } from "react-router";
import type { LoginState } from "../App";
import { ApiError, request } from "../api";
import { Form, TextField } from "../components/Form";
import { Title } from "../components/Title";
import { useAction } from "../hooks";
import { session } from "../session";

async function logIn(credentials: object): Promise<void> {
  const { token } = await request<{ token: string }>("POST", "/sessions", credentials, { anonymous: true });
  // The application shows the page the person was going to.
  session.start(token);
}

export function LoginPage() {
  const state = useLocation().state as (LoginState & { registered?: boolean }) | null;
  const { run, busy, error } = useAction(logIn);
  return (
    <main className="narrow">
      <Title>Log in</Title>
      {state?.expired && <p className="message">Your session has expired. Log in to continue where you were.</p>}
      {state?.registered && <p className="message">Your user was created. Log in to start.</p>}
      <Form error={error} onSubmit={(data) => run(Object.fromEntries(data))}>
        <Credentials error={error} password="current-password" />
        <button className="main" disabled={busy}>
          Log in
        </button>
      </Form>
      <p>
        Are you new? <Link to="/register">Register</Link>
      </p>
    </main>
  );
}

export function RegisterPage() {
  const navigate = useNavigate();
  const { run, busy, error } = useAction(async (credentials: object) => {
    try {
      await request("POST", "/users", credentials, { anonymous: true });
    } catch (error) {
      // The API does not say which field it is about, because it can only be this one.
      throw error instanceof ApiError && error.status === 409 ? new ApiError(409, error.message, { email: error.message }) : error;
    }
    try {
      await logIn(credentials);
    } catch {
      // The user already exists: registering again would fail.
      await navigate("/login", { state: { registered: true } });
    }
  });
  return (
    <main className="narrow">
      <Title>Register</Title>
      <Form error={error} onSubmit={(data) => run(Object.fromEntries(data))}>
        <Credentials error={error} password="new-password" hint="From 12 to 128 characters." />
        <button className="main" disabled={busy}>
          Register
        </button>
      </Form>
      <p>
        Do you already have a user? <Link to="/login">Log in</Link>
      </p>
    </main>
  );
}

function Credentials({ error, password, hint }: { error: ApiError | null; password: string; hint?: string }) {
  return (
    <>
      <TextField label="Email" name="email" type="email" autoComplete="username" error={error?.fields.email} />
      <TextField
        label="Password"
        name="password"
        type="password"
        autoComplete={password}
        error={error?.fields.password}
        {...(hint && { hint })}
      />
    </>
  );
}
