import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, expect, test, vi } from "vitest";
import { ApiError } from "../api";
import { Load } from "./Messages";

afterEach(cleanup);

test.each([0, 200, 429, 500])("what failed with a %i can be retried", async (status) => {
  const reload = vi.fn();
  render(<Load from={{ data: undefined, error: new ApiError(status, "Failed."), reload }}>{() => null}</Load>);

  await userEvent.click(screen.getByRole("button", { name: "Try again" }));

  expect(reload).toHaveBeenCalledTimes(1);
});

test.each([400, 404])("a %i would give the same error again", (status) => {
  render(<Load from={{ data: undefined, error: new ApiError(status, "Failed."), reload: () => {} }}>{() => null}</Load>);
  expect(screen.queryByRole("button")).toBeNull();
});
