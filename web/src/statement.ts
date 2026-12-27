const lines = 10;

/** The first lines of a file, read as the API does: in UTF-8, or in Windows-1252 if it is not valid. */
export function firstLines(content: ArrayBuffer): string[] {
  let text: string;
  try {
    text = new TextDecoder("utf-8", { fatal: true }).decode(content);
  } catch {
    text = new TextDecoder("windows-1252").decode(content);
  }

  const found = text.split(/\r\n|\r|\n/, lines + 1);
  if (found.at(-1) === "") {
    found.pop();
  }
  return found.slice(0, lines);
}
