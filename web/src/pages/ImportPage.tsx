import { useEffect, useRef, useState } from "react";
import { Link, useSearchParams } from "react-router";
import { ApiError, request, type Account, type Import } from "../api";
import { Field, Form, SelectField, TextField } from "../components/Form";
import { Load } from "../components/Messages";
import { NoAccounts } from "../components/NoAccounts";
import { Title } from "../components/Title";
import { useAction, useLoad } from "../hooks";
import { firstLines } from "../statement";

const maxFileSize = 5 * 1024 * 1024;

const columns: Record<string, string> = {
  dateColumn: "Date column",
  descriptionColumn: "Description column",
  amountColumn: "Amount column",
  outflowColumn: "Money out column",
  inflowColumn: "Money in column",
};

export function ImportPage() {
  const [params, setParams] = useSearchParams();
  const accounts = useLoad("accounts", (signal) => request<Account[]>("GET", "/accounts", undefined, { signal }));
  const [account, id] = [params.get("account"), params.get("import")];
  return (
    <>
      <Title>Import</Title>
      <Load from={accounts}>
        {(list) =>
          list.length === 0 ? (
            <NoAccounts />
          ) : (
            <>
              {account && id && <Result key={id} account={account} id={id} />}
              <ImportForm
                accounts={list}
                account={account ?? list[0]!.id}
                onSent={(to, sent) => setParams({ account: to, import: sent })}
              />
            </>
          )
        }
      </Load>
    </>
  );
}

interface FormProps {
  accounts: Account[];
  account: string;
  onSent: (account: string, id: string) => void;
}

function ImportForm({ accounts, account, onSent }: FormProps) {
  const [preview, setPreview] = useState<string[]>([]);
  const [twoColumns, setTwoColumns] = useState(false);
  const { run, busy, error } = useAction(async (data: FormData) => {
    const to = data.get("to") as string;
    data.delete("to");
    data.delete("amounts");
    const file = data.get("file") as File;
    if (file.name === "") {
      data.delete("file");
    } else {
      await check(file);
    }
    const sent = await request<Import>("POST", `/accounts/${to}/imports`, data, { timeout: 120_000 });
    onSent(to, sent.id);
  });
  const fields = error?.fields ?? {};

  const show = async (file: File | undefined) => {
    try {
      setPreview(file && file.size <= maxFileSize ? firstLines(await file.arrayBuffer()) : []);
    } catch {
      // When sending it, the error is explained.
      setPreview([]);
    }
  };
  return (
    <section className="card">
      <h2>Choose a statement</h2>
      <Form error={error} onSubmit={run} label="Import a statement">
        <div className="fields">
          <SelectField label="Account" name="to" defaultValue={account}>
            {accounts.map((one) => (
              <option key={one.id} value={one.id}>
                {one.name}
              </option>
            ))}
          </SelectField>
          <Field label="File" error={fields.file} hint="A CSV of up to 5 MB and 10,000 rows.">
            {(attributes) => (
              <input
                type="file"
                name="file"
                accept=".csv,.txt,text/csv"
                {...attributes}
                onChange={(event) => void show(event.target.files?.[0])}
              />
            )}
          </Field>
        </div>
        {preview.length > 0 && (
          <section className="preview" aria-label="First lines of the file" tabIndex={0}>
            <ol>
              {preview.map((line, index) => (
                <li key={index}>{line}</li>
              ))}
            </ol>
          </section>
        )}

        <h3>Names of the columns</h3>
        <p className="hint">Exactly as they are in the file.</p>
        <div className="fields">
          <TextField label={columns.dateColumn!} name="dateColumn" autoComplete="off" error={fields.dateColumn} />
          <TextField label={columns.descriptionColumn!} name="descriptionColumn" autoComplete="off" error={fields.descriptionColumn} />
        </div>
        <fieldset>
          <legend>Where are the amounts?</legend>
          <label className="choice">
            <input type="radio" name="amounts" checked={!twoColumns} onChange={() => setTwoColumns(false)} />
            One column
          </label>
          <label className="choice">
            <input type="radio" name="amounts" checked={twoColumns} onChange={() => setTwoColumns(true)} />
            Two columns, one for money going out and another one for money coming in
          </label>
        </fieldset>
        {twoColumns ? (
          <div className="fields">
            <TextField
              key="outflow"
              label={columns.outflowColumn!}
              name="outflowColumn"
              autoComplete="off"
              // If both are missing, the API says that the single one is.
              error={fields.outflowColumn ?? fields.amountColumn}
            />
            <TextField key="inflow" label={columns.inflowColumn!} name="inflowColumn" autoComplete="off" error={fields.inflowColumn} />
          </div>
        ) : (
          <div className="fields">
            <TextField key="amount" label={columns.amountColumn!} name="amountColumn" autoComplete="off" error={fields.amountColumn} />
            <label className="choice">
              <input type="checkbox" name="invertSign" value="true" />
              Purchases are positive, as in some cards
            </label>
          </div>
        )}

        <h3>How it is written</h3>
        <div className="fields">
          <Options label="Date format" name="dateFormat" error={fields.dateFormat} hint="Check it: 01/02 can be two different days.">
            {["YYYY-MM-DD", "DD/MM/YYYY", "DD-MM-YYYY", "DD.MM.YYYY", "MM/DD/YYYY"].map((format) => [format, format])}
          </Options>
          <Options label="Delimiter" name="delimiter" error={fields.delimiter} hint="What separates the columns.">
            {[
              ["comma", "Comma (,)"],
              ["semicolon", "Semicolon (;)"],
              ["tab", "Tab"],
            ]}
          </Options>
          <Options label="Decimal separator" name="decimalSeparator" error={fields.decimalSeparator}>
            {[
              ["comma", "Comma (1.234,50)"],
              ["dot", "Dot (1,234.50)"],
            ]}
          </Options>
          <TextField
            label="Row with the column names"
            name="headerRow"
            inputMode="numeric"
            defaultValue="1"
            error={fields.headerRow}
            hint="The number of the line, as shown above."
          />
        </div>
        <button className="main" disabled={busy}>
          {busy ? "Sending…" : "Import"}
        </button>
      </Form>
    </section>
  );
}

/** What the browser would only report as a connection error. */
async function check(file: File): Promise<void> {
  if (file.size > maxFileSize) {
    throw new ApiError(413, "", { file: "The file is over 5 MB." });
  }

  try {
    await file.arrayBuffer();
  } catch {
    throw new ApiError(0, "", { file: "The file has changed since you chose it. Choose it again." });
  }
}

interface OptionsProps {
  label: string;
  name: string;
  error: string | undefined;
  hint?: string;
  children: string[][];
}

const Options = ({ children, ...field }: OptionsProps) => (
  <SelectField {...field}>
    <option value="">Choose…</option>
    {children.map(([value, name]) => (
      <option key={value} value={value}>
        {name}
      </option>
    ))}
  </SelectField>
);

function Result({ account, id }: { account: string; id: string }) {
  const result = useLoad(id, (signal) => request<Import>("GET", `/accounts/${account}/imports/${id}`, undefined, { signal }));
  const { data, error, reload } = result;
  const section = useRef<HTMLElement>(null);
  const pending = data?.status === "pending" && !error;
  useEffect(() => {
    if (pending) {
      // Each answer is a different object, so it goes on until it ends.
      const timer = setTimeout(reload, 1000);
      return () => clearTimeout(timer);
    }
  }, [pending, data, reload]);
  useEffect(() => {
    // With braces: in some browsers it returns a promise, and React would take it as the function to clean up.
    void section.current?.scrollIntoView({ block: "nearest" });
  }, []);

  return (
    <section ref={section} className="card" aria-label="Result">
      <h2>Result</h2>
      <div role="status">
        <Load from={result}>
          {(done) => {
            switch (done.status) {
              case "pending":
                return <p>Importing… You can leave this page: it goes on by itself.</p>;
              case "completed":
                return (
                  <>
                    <p>
                      {done.rowsRead} rows read: <strong>{done.added} added</strong> and {done.skipped} skipped because they were already in
                      the account.
                    </p>
                    <p>
                      <Link to={`/transactions?account=${account}`}>See the transactions</Link>
                    </p>
                  </>
                );
              case "failed":
                return (
                  <p>
                    <strong>{withNames(done.reason ?? "")}</strong> Nothing was imported.
                  </p>
                );
            }
          }}
        </Load>
      </div>
      {data && data.errors.length > 0 && <RowErrors result={data} />}
    </section>
  );
}

/** With the names of the form instead of the ones of the API. */
const withNames = (reason: string) =>
  Object.entries(columns).reduce((text, [name, label]) => text.replaceAll(name, `“${label}”`), reason);

const RowErrors = ({ result }: { result: Import }) => (
  <>
    {result.totalErrors > result.errors.length && (
      <p>
        These are the first {result.errors.length} of {result.totalErrors} errors.
      </p>
    )}
    <div className="scroll" tabIndex={0} role="group" aria-label="Errors of the file">
      <table>
        <thead>
          <tr>
            <th scope="col">Row</th>
            <th scope="col">Field</th>
            <th scope="col">Reason</th>
          </tr>
        </thead>
        <tbody>
          {result.errors.map((error, index) => (
            <tr key={index}>
              <td>{error.row}</td>
              <td>{error.field}</td>
              <td>{error.reason}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  </>
);
