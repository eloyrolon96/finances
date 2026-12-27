import { act, renderHook, waitFor } from "@testing-library/react";
import { expect, test, vi } from "vitest";
import { ApiError } from "./api";
import { useAction, useLoad } from "./hooks";

test("an action that is already running is not repeated", async () => {
  let finish!: () => void;
  const action = vi.fn(() => new Promise<void>((resolve) => (finish = resolve)));
  const { result } = renderHook(() => useAction(action));

  act(() => {
    // Before React shows the button as disabled.
    result.current.run();
    result.current.run();
  });
  expect(result.current.busy).toBe(true);
  expect(action).toHaveBeenCalledTimes(1);

  await act(async () => finish());
  expect(result.current.busy).toBe(false);
  act(() => result.current.run());
  expect(action).toHaveBeenCalledTimes(2);
});

test("an action that fails gives its error and can be repeated", async () => {
  const action = vi.fn().mockRejectedValueOnce(new ApiError(400, "Wrong.", { name: "Too long." })).mockResolvedValue(undefined);
  const { result } = renderHook(() => useAction(action));

  await act(async () => result.current.run());
  expect(result.current.error?.fields).toEqual({ name: "Too long." });

  await act(async () => result.current.run());
  expect(result.current.error).toBeNull();
});

test("loads again when the address changes, without mixing the answers", async () => {
  const answers = new Map<string, (value: string) => void>();
  const load = (key: string) => () => new Promise<string>((resolve) => answers.set(key, resolve));
  const { result, rerender } = renderHook(({ key }) => useLoad(key, load(key)), { initialProps: { key: "a" } });
  expect(result.current.loading).toBe(true);

  rerender({ key: "b" });
  await act(async () => answers.get("b")!("of b"));
  await act(async () => answers.get("a")!("of a, late"));

  expect(result.current).toMatchObject({ data: "of b", loading: false, error: null });
});

test("a load that fails can be retried", async () => {
  const load = vi.fn().mockRejectedValueOnce(new ApiError(0, "No connection.")).mockResolvedValue("data");
  const { result } = renderHook(() => useLoad("a", load));
  await waitFor(() => expect(result.current.error?.message).toBe("No connection."));

  act(() => result.current.reload());

  await waitFor(() => expect(result.current).toMatchObject({ data: "data", error: null, loading: false }));
});
