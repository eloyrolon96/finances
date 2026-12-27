import { useEffect, useRef, useState } from "react";
import { Link } from "react-router";
import { request, type Account } from "../api";
import { Form, SelectField, TextField } from "../components/Form";
import { Empty, ErrorMessage, Load } from "../components/Messages";
import { Title } from "../components/Title";
import { useAction, useLoad } from "../hooks";

const types = { bank: "Bank", card: "Card", cash: "Cash" };

export function AccountsPage() {
  const accounts = useLoad("accounts", (signal) => request<Account[]>("GET", "/accounts", undefined, { signal }));
  const [status, setStatus] = useState("");
  const change = (message: string, update: (accounts: Account[]) => Account[]) => {
    setStatus(message);
    accounts.setData(update);
  };
  return (
    <>
      <Title>Accounts</Title>
      <p className="hidden" role="status">
        {status}
      </p>
      <Load from={accounts}>
        {(list) => (
          <>
            {list.length === 0 ? (
              <Empty>
                <p>
                  <strong>Start by creating an account</strong> for each bank, card or wallet you use. Then import a statement to see your
                  transactions.
                </p>
              </Empty>
            ) : (
              <ul className="rows" aria-label="Your accounts">
                {list.map((account) => (
                  <AccountRow
                    key={account.id}
                    account={account}
                    onRenamed={(renamed) =>
                      change(`Renamed to ${renamed.name}.`, (all) => all.map((one) => (one.id === renamed.id ? renamed : one)))
                    }
                    onDeleted={() => change(`${account.name} was deleted.`, (all) => all.filter((one) => one.id !== account.id))}
                  />
                ))}
              </ul>
            )}
            <NewAccount onCreated={(created) => change(`${created.name} was created.`, (all) => [...all, created])} />
          </>
        )}
      </Load>
    </>
  );
}

function NewAccount({ onCreated }: { onCreated: (account: Account) => void }) {
  const { run, busy, error } = useAction(async (data: FormData, form: HTMLFormElement) => {
    onCreated(await request<Account>("POST", "/accounts", Object.fromEntries(data)));
    form.reset();
  });
  return (
    <section className="card">
      <h2>New account</h2>
      <Form error={error} onSubmit={run} label="New account">
        <div className="fields">
          <TextField label="Name" name="name" autoComplete="off" error={error?.fields.name} />
          <SelectField label="Type" name="type" error={error?.fields.type}>
            {Object.entries(types).map(([type, name]) => (
              <option key={type} value={type}>
                {name}
              </option>
            ))}
          </SelectField>
          <SelectField label="Currency" name="currency" error={error?.fields.currency}>
            {["EUR", "USD", "DKK"].map((currency) => (
              <option key={currency}>{currency}</option>
            ))}
          </SelectField>
        </div>
        <p className="hint">The type and the currency cannot be changed later.</p>
        <button className="main" disabled={busy}>
          Create account
        </button>
      </Form>
    </section>
  );
}

interface RowProps {
  account: Account;
  onRenamed: (account: Account) => void;
  onDeleted: () => void;
}

function AccountRow({ account, onRenamed, onDeleted }: RowProps) {
  const [renaming, setRenaming] = useState(false);
  const [deleting, setDeleting] = useState(false);
  const renameButton = useRef<HTMLButtonElement>(null);
  const finish = () => {
    setRenaming(false);
    // It does not exist until React shows it again.
    setTimeout(() => renameButton.current?.focus());
  };

  if (renaming) {
    return (
      <li>
        <Rename
          account={account}
          onCancel={finish}
          onRenamed={(renamed) => {
            onRenamed(renamed);
            finish();
          }}
        />
      </li>
    );
  }

  return (
    <li className="account">
      <div>
        <strong>{account.name}</strong>
        <span className="muted">
          {types[account.type]} · {account.currency}
        </span>
      </div>
      <div className="actions">
        <Link to={`/transactions?account=${account.id}`} aria-label={`Transactions of ${account.name}`}>
          Transactions
        </Link>
        <button ref={renameButton} onClick={() => setRenaming(true)} aria-label={`Rename ${account.name}`}>
          Rename
        </button>
        <button onClick={() => setDeleting(true)} aria-label={`Delete ${account.name}`}>
          Delete
        </button>
      </div>
      {deleting && <DeleteDialog account={account} onClose={() => setDeleting(false)} onDeleted={onDeleted} />}
    </li>
  );
}

function Rename({ account, onRenamed, onCancel }: { account: Account; onRenamed: (account: Account) => void; onCancel: () => void }) {
  const { run, busy, error } = useAction(async (data: FormData) => {
    onRenamed(await request<Account>("PUT", `/accounts/${account.id}`, Object.fromEntries(data)));
  });
  return (
    <Form error={error} onSubmit={run} label={`Rename ${account.name}`}>
      <TextField label="New name" name="name" autoComplete="off" defaultValue={account.name} error={error?.fields.name} autoFocus />
      <div className="actions">
        <button className="main" disabled={busy}>
          Save
        </button>
        <button type="button" onClick={onCancel}>
          Cancel
        </button>
      </div>
    </Form>
  );
}

function DeleteDialog({ account, onClose, onDeleted }: { account: Account; onClose: () => void; onDeleted: () => void }) {
  const dialog = useRef<HTMLDialogElement>(null);
  useEffect(() => {
    dialog.current?.showModal();
  }, []);
  const { run, busy, error } = useAction(async () => {
    await request("DELETE", `/accounts/${account.id}`);
    // The button that opened it disappears.
    document.getElementById("content")?.focus();
    onDeleted();
  });
  return (
    // Closing it, also with Escape, returns the focus to the button.
    <dialog ref={dialog} aria-labelledby="delete-title" onClose={onClose}>
      <h2 id="delete-title">Delete {account.name}?</h2>
      <p>This cannot be undone. Only accounts without transactions can be deleted.</p>
      <ErrorMessage error={error} />
      <div className="actions">
        <button className="danger" onClick={run} disabled={busy}>
          Delete
        </button>
        <button onClick={() => dialog.current?.close()}>Cancel</button>
      </div>
    </dialog>
  );
}
