import { execFileSync } from "node:child_process";
import { fileURLToPath } from "node:url";

export const address = "http://localhost:18081";

const root = fileURLToPath(new URL("../..", import.meta.url));

/** Runs Docker Compose on the copy for the tests. It does not touch the project started with the README. */
export function compose(...args: string[]): string {
  return execFileSync(
    "docker",
    ["compose", "-p", "finances-e2e", "-f", "compose.yaml", "-f", "web/e2e/compose.yaml", ...args],
    { cwd: root, encoding: "utf8", stdio: ["ignore", "pipe", "pipe"], maxBuffer: 64 * 1024 * 1024 },
  );
}

const clean = () => compose("down", "--volumes", "--remove-orphans");

export default async function start(): Promise<() => void> {
  clean();
  compose("up", "--build", "-d");
  for (const deadline = Date.now() + 60_000; ; ) {
    const response = await fetch(`${address}/health/ready`).catch(() => null);
    if (response?.ok) {
      return clean;
    }
    if (Date.now() > deadline) {
      const logs = compose("logs");
      clean();
      throw new Error(`The API did not start:\n${logs}`);
    }
    await new Promise((resolve) => setTimeout(resolve, 500));
  }
}
