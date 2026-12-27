import { expect, test } from "vitest";
import { firstLines } from "./statement";

const bytes = (...values: number[]) => new Uint8Array(values).buffer;

test("reads UTF-8, with or without its mark, and otherwise Windows-1252", () => {
  expect(firstLines(bytes(0xc3, 0xa9))).toEqual(["é"]);
  expect(firstLines(bytes(0xef, 0xbb, 0xbf, 0x61))).toEqual(["a"]);
  expect(firstLines(bytes(0xe9, 0x80))).toEqual(["é€"]);
});

test("gives up to 10 lines, with any line ending", () => {
  const text = (value: string) => new TextEncoder().encode(value).buffer;
  expect(firstLines(text("a\r\nb\nc\rd\n"))).toEqual(["a", "b", "c", "d"]);
  expect(firstLines(text("\na"))).toEqual(["", "a"]);
  expect(firstLines(text("x\n".repeat(12)))).toHaveLength(10);
  expect(firstLines(text(""))).toEqual([]);
});
