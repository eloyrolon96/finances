import { test, beforeEach, afterEach } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";

const REPO = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
let dir;

const p = (...x) => path.join(dir, ...x);
const write = (f, t) => fs.writeFileSync(p(f), t);
const sdd = (args, input) => {
  const r = spawnSync(process.execPath, [p("tools/sdd.mjs"), ...args], { encoding: "utf8", input: input && JSON.stringify(input) });
  return { code: r.status, out: r.stdout + r.stderr };
};
const guard = (f) => sdd(["hook-guard"], { tool_input: { file_path: p(f) } });
const checks = (command) => write("sdd.config.json", JSON.stringify({ exempt: ["specs/", "docs/"], checks: [{ name: "t", command }] }));
const ok = (r) => assert.equal(r.code, 0, r.out);
const no = (r, re, code = 1) => { assert.equal(r.code, code, r.out); assert.match(r.out, re); };

const S = "specs/001-cafe-orders";
function approved() {
  ok(sdd(["new", "Café orders"]));
  write(`${S}/spec.md`, "- **AC-1**: a\n- **AC-2**: b\n");
  write(`${S}/plan.md`, "Approach\n");
  write(`${S}/tasks.md`, "- [ ] T1. (covers: AC-1)\n- [ ] T2. (covers: AC-2)\n");
  ok(sdd(["approve", "001", "spec"]));
  ok(sdd(["approve", "001", "plan"]));
}

beforeEach(() => {
  dir = fs.mkdtempSync(path.join(os.tmpdir(), "sdd-"));
  for (const d of ["tools", "specs"]) fs.mkdirSync(p(d));
  fs.copyFileSync(path.join(REPO, "tools/sdd.mjs"), p("tools/sdd.mjs"));
  fs.cpSync(path.join(REPO, "specs/_templates"), p("specs/_templates"), { recursive: true });
  checks("exit 0");
});
afterEach(() => fs.rmSync(dir, { recursive: true, force: true }));

test("without a spec it blocks code but not documents or external files", () => {
  no(guard("src/a.js"), /There is no active spec/, 2);
  ok(guard("docs/a.md"));
  ok(guard("../other/a.js"));
});

test("an unfilled template cannot be approved", () => {
  ok(sdd(["new", "Café orders"]));
  no(sdd(["approve", "001", "spec"]), /CLARIFY/);
  no(guard("src/a.js"), /spec pending/, 2);
});

test("the plan requires an approved spec and every criterion covered", () => {
  approved();
  ok(sdd(["approve", "001", "spec"]));
  no(guard("src/a.js"), /plan pending/, 2);
  write(`${S}/tasks.md`, "- [ ] T1. (covers: AC-1)\n");
  no(sdd(["approve", "001", "plan"]), /AC-2/);
  write(`${S}/spec.md`, "- **AC-1**: other\n");
  no(sdd(["approve", "001", "plan"]), /spec must be approved/);
});

test("ticking tasks keeps the approval; changing the spec voids it", () => {
  approved();
  ok(guard("src/a.js"));
  write(`${S}/tasks.md`, "- [x] T1. (covers: AC-1)\r\n- [x] T2. (covers: AC-2)\r\n");
  ok(guard("src/a.js"));
  write(`${S}/spec.md`, "- **AC-1**: different\n");
  no(guard("src/a.js"), /modified after approval/, 2);
});

test("approvals and state cannot be edited by hand", () => {
  approved();
  no(guard(`${S}/approvals.json`), /Only tools\/sdd\.mjs writes/, 2);
  no(guard("specs/.active"), /Only tools\/sdd\.mjs writes/, 2);
});

test("stop runs the checks only after code edits and does not loop", () => {
  checks("exit 1");
  ok(sdd(["hook-stop"], {}));
  approved();
  ok(guard("src/a.js"));
  no(sdd(["hook-stop"], {}), /"t" failed/, 2);
  ok(sdd(["hook-stop"], { stop_hook_active: true }));
  checks("exit 0");
  ok(sdd(["hook-stop"], {}));
  assert.equal(fs.existsSync(p("specs/.dirty")), false);
});

test("check shows the whole output of a failure and stop only its end", () => {
  approved();
  ok(guard("src/a.js"));
  write("long.cjs", "console.log('CAUSE' + 'x'.repeat(100000) + 'END'); process.exitCode = 1;");
  checks("node long.cjs");
  no(sdd(["check"]), /CAUSEx+END/);
  const stop = sdd(["hook-stop"], {});
  no(stop, /xEND/, 2);
  assert.doesNotMatch(stop.out, /CAUSE/);
});

test("done requires finished tasks and passing checks", () => {
  approved();
  no(sdd(["done"]), /0\/2/);
  write(`${S}/tasks.md`, "- [x] T1. (covers: AC-1)\n- [x] T2. (covers: AC-2)\n");
  checks("exit 1");
  no(sdd(["done"]), /failed/);
  checks("exit 0");
  ok(sdd(["done"]));
  no(guard("src/a.js"), /There is no active spec/, 2);
});

test("the quick path unlocks code until it is closed", () => {
  no(sdd(["quick"]), /Usage/);
  ok(sdd(["quick", "fix", "typo"]));
  ok(guard("src/a.js"));
  ok(sdd(["done"]));
  no(guard("src/a.js"), /There is no active spec/, 2);
});
