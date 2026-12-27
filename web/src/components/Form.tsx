import { useEffect, useId, useRef, type ComponentProps, type ReactNode, type SubmitEvent } from "react";
import type { ApiError } from "../api";
import { ErrorMessage } from "./Messages";

interface FormProps {
  children: ReactNode;
  error: ApiError | null;
  onSubmit: (data: FormData, form: HTMLFormElement) => void;
  label?: string;
}

/** A form whose data the API checks. After an error, the focus goes to the first wrong field. */
export function Form({ children, error, onSubmit, label }: FormProps) {
  const form = useRef<HTMLFormElement>(null);
  useEffect(() => {
    if (error) {
      form.current?.querySelector<HTMLElement>("[aria-invalid=true]")?.focus();
    }
  }, [error]);

  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault();
    onSubmit(new FormData(event.currentTarget), event.currentTarget);
  };
  return (
    <form ref={form} onSubmit={submit} noValidate aria-label={label}>
      <ErrorMessage error={error} />
      {children}
    </form>
  );
}

interface FieldProps {
  label: string;
  error?: string | undefined;
  hint?: string;
  children: (attributes: { id: string; "aria-invalid": boolean; "aria-describedby": string | undefined }) => ReactNode;
}

export function Field({ label, error, hint, children }: FieldProps) {
  const id = useId();
  const described = [error && `${id}-error`, hint && `${id}-hint`].filter(Boolean).join(" ");
  return (
    <div className="field">
      <label htmlFor={id}>{label}</label>
      {children({ id, "aria-invalid": !!error, "aria-describedby": described || undefined })}
      {error && (
        <p className="field-error" id={`${id}-error`}>
          {error}
        </p>
      )}
      {hint && (
        <p className="hint" id={`${id}-hint`}>
          {hint}
        </p>
      )}
    </div>
  );
}

type Named = { label: string; name: string; error?: string | undefined; hint?: string };

export function TextField({ label, error, hint, ...input }: Named & ComponentProps<"input">) {
  return (
    <Field label={label} error={error} {...(hint && { hint })}>
      {(attributes) => <input type="text" {...input} {...attributes} />}
    </Field>
  );
}

export function SelectField({ label, error, hint, children, ...select }: Named & ComponentProps<"select">) {
  return (
    <Field label={label} error={error} {...(hint && { hint })}>
      {(attributes) => (
        <select {...select} {...attributes}>
          {children}
        </select>
      )}
    </Field>
  );
}
