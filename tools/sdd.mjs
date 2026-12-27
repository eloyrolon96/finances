#!/usr/bin/env node
// Engine of the SDD workflow: status, approvals and Claude Code hooks. No dependencies.
import fs from "node:fs";
import path from "node:path";
import { createHash } from "node:crypto";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const SPECS = path.join(ROOT, "specs");
const ACTIVE = path.join(SPECS, ".active");
const DIRTY = path.join(SPECS, ".dirty");
const QUICK = "quick:";
// Files covered by each approval.
const STAGES = { spec: ["spec.md"], plan: ["plan.md", "tasks.md"] };

class SddError extends Error {}
const fail = (msg) => { throw new SddError(msg); };
const read = (f) => (fs.existsSync(f) ? fs.readFileSync(f, "utf8").replace(/\r\n/g, "\n") : "");
const config = () => JSON.parse(read(path.join(ROOT, "sdd.config.json")) || "{}");
const active = () => read(ACTIVE).trim();

function listSpecs() {
  if (!fs.existsSync(SPECS)) return [];
  return fs.readdirSync(SPECS).filter((d) => /^\d{3}-/.test(d)).sort();
}

function resolveSpec(id) {
  if (!id) fail("The spec number is missing, for example: 001");
  return listSpecs().find((d) => d === id || d.startsWith(`${id}-`)) ?? fail(`Spec "${id}" does not exist.`);
}

// Ticking tasks as done does not void the approval; any other change does.
function hash(spec, stage) {
  const h = createHash("sha256");
  for (const f of STAGES[stage]) {
    h.update(`${f}\n${read(path.join(SPECS, spec, f)).replace(/^(\s*- )\[[ xX]\]/gm, "$1[ ]")}\n`);
  }
  return h.digest("hex");
}

const approvals = (spec) => JSON.parse(read(path.join(SPECS, spec, "approvals.json")) || "{}");

function stageStatus(spec, stage) {
  const a = approvals(spec)[stage];
  if (!a) return "pending";
  return a.hash === hash(spec, stage) ? "approved" : "modified after approval";
}

const criteria = (text) => new Set(text.match(/\bAC-\d+\b/g) ?? []);

function tasks(spec) {
  const t = read(path.join(SPECS, spec, "tasks.md"));
  return {
    total: (t.match(/^\s*- \[[ xX]\]/gm) ?? []).length,
    done: (t.match(/^\s*- \[[xX]\]/gm) ?? []).length,
  };
}

function validate(spec, stage) {
  for (const f of STAGES[stage]) {
    const text = read(path.join(SPECS, spec, f));
    if (!text.trim()) fail(`specs/${spec}/${f} is missing.`);
    if (text.includes("[CLARIFY")) fail(`specs/${spec}/${f} still has [CLARIFY] points.`);
  }
  const acs = criteria(read(path.join(SPECS, spec, "spec.md")));
  if (!acs.size) fail("The spec has no acceptance criteria (AC-1, AC-2...).");
  if (stage === "plan") {
    if (stageStatus(spec, "spec") !== "approved") fail("The spec must be approved first.");
    if (!tasks(spec).total) fail("tasks.md has no tasks with a checkbox.");
    const covered = criteria(read(path.join(SPECS, spec, "tasks.md")));
    const missing = [...acs].filter((ac) => !covered.has(ac));
    if (missing.length) fail(`Criteria without any task: ${missing.join(", ")}`);
  }
}

// Returns null if code can be written, or the reason for the block.
function blockReason() {
  const a = active();
  if (a.startsWith(QUICK)) return null;
  if (!a) return "There is no active spec. Create one with /sdd-spec.";
  for (const stage of Object.keys(STAGES)) {
    const s = stageStatus(a, stage);
    if (s !== "approved") return `Spec ${a}: ${stage} ${s}. The user must approve it before any code is touched.`;
  }
  return null;
}

function runChecks({ quiet = false } = {}) {
  for (const { name, command } of config().checks ?? []) {
    const r = spawnSync(command, { cwd: ROOT, shell: true, encoding: "utf8", maxBuffer: 64 * 1024 * 1024 });
    if (r.status !== 0) {
      const output = `${r.stdout ?? ""}${r.stderr ?? ""}${r.error ?? ""}`;
      return `"${name}" failed (${command}):\n${quiet ? output.slice(-4000) : output}`;
    }
    if (!quiet) console.log(`OK  ${name}`);
  }
  return null;
}

const commands = {
  new(...words) {
    const title = words.join(" ").trim();
    const slug = title.normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase()
      .replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, "").slice(0, 50);
    if (!slug) fail('Usage: new "feature title"');
    const num = String(Math.max(0, ...listSpecs().map((d) => +d.slice(0, 3))) + 1).padStart(3, "0");
    const spec = `${num}-${slug}`;
    fs.mkdirSync(path.join(SPECS, spec));
    for (const f of Object.values(STAGES).flat()) {
      const t = read(path.join(SPECS, "_templates", f));
      fs.writeFileSync(path.join(SPECS, spec, f), t.replaceAll("{{ID}}", num).replaceAll("{{TITLE}}", () => title));
    }
    fs.writeFileSync(ACTIVE, spec);
    console.log(`Created and active: specs/${spec}`);
  },
  use(id) {
    const spec = resolveSpec(id);
    fs.writeFileSync(ACTIVE, spec);
    console.log(`Active spec: ${spec}`);
  },
  approve(id, stage) {
    const spec = resolveSpec(id);
    if (!Object.hasOwn(STAGES, stage ?? "")) fail("Usage: approve <number> spec|plan");
    validate(spec, stage);
    const a = approvals(spec);
    a[stage] = { hash: hash(spec, stage), date: new Date().toISOString() };
    if (stage === "spec") delete a.plan; // a new spec means the plan must be reviewed
    fs.writeFileSync(path.join(SPECS, spec, "approvals.json"), JSON.stringify(a, null, 2) + "\n");
    console.log(`Approved: ${spec} (${stage})`);
  },
  quick(...words) {
    const reason = words.join(" ").trim();
    if (!reason) fail('Usage: quick "reason for the small change"');
    fs.writeFileSync(ACTIVE, `${QUICK} ${reason}`);
    console.log(`Quick path open: ${reason}. Close it with: done`);
  },
  status() {
    console.log(`Active: ${active() || "none"}`);
    for (const s of listSpecs()) {
      const t = tasks(s);
      console.log(`${s} | spec: ${stageStatus(s, "spec")} | plan: ${stageStatus(s, "plan")} | tasks: ${t.done}/${t.total}`);
    }
    console.log(`Code: ${blockReason() ?? "unlocked"}`);
  },
  check() {
    if (!config().checks?.length) fail("There are no checks in sdd.config.json. Define them with /sdd-init.");
    const error = runChecks();
    if (error) fail(error);
  },
  done() {
    const a = active();
    if (!a) fail("Nothing is active.");
    const reason = blockReason();
    if (reason) fail(reason);
    if (!a.startsWith(QUICK)) {
      const t = tasks(a);
      if (t.done !== t.total) fail(`There are unfinished tasks: ${t.done}/${t.total}.`);
    }
    commands.check();
    fs.rmSync(ACTIVE);
    fs.rmSync(DIRTY, { force: true });
    console.log(`Closed: ${a}`);
  },
  // PreToolUse: exiting with 2 blocks the edit and shows the reason to Claude.
  "hook-guard"() {
    const { tool_input: t = {} } = JSON.parse(fs.readFileSync(0, "utf8"));
    const target = t.file_path ?? t.notebook_path;
    if (!target) return;
    const rel = path.relative(ROOT, path.resolve(ROOT, target)).replaceAll("\\", "/");
    if (rel.startsWith("../") || path.isAbsolute(rel)) return;
    if (/^specs\/(\.active|\.dirty|[^/]+\/approvals\.json)$/i.test(rel)) {
      fail("Only tools/sdd.mjs writes this file.");
    }
    if ((config().exempt ?? []).some((e) => (e.endsWith("/") ? rel.startsWith(e) : rel === e))) return;
    const reason = blockReason();
    if (reason) fail(`SDD blocked the edit of ${rel}. ${reason}`);
    fs.writeFileSync(DIRTY, "");
  },
  // Stop: if code was edited, runs the checks before letting the turn end.
  "hook-stop"() {
    const { stop_hook_active: repeated } = JSON.parse(fs.readFileSync(0, "utf8"));
    if (repeated || !fs.existsSync(DIRTY)) return;
    const error = runChecks({ quiet: true });
    if (error) fail(`${error}\nFix it, or explain why it stays like this.`);
    fs.rmSync(DIRTY, { force: true });
  },
};

const [cmd, ...args] = process.argv.slice(2);
try {
  if (!Object.hasOwn(commands, cmd ?? "")) fail("Commands: new, use, approve, quick, status, check, done");
  commands[cmd](...args);
} catch (e) {
  console.error(e instanceof SddError ? e.message : `SDD error: ${e.message}`);
  process.exit(cmd?.startsWith("hook-") ? 2 : 1);
}
