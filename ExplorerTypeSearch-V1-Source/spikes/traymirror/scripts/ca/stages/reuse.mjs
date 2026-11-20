// Reuse: every new exported function, class or constant is listed in the project's registry of existing code (the
// ledger), so the next agent's search finds it instead of writing a second one; and a new export whose name means
// the same as an existing one (`patchSavedJson` beside `mergeSavedJson`) fails until it reuses that one or the
// registry line says why it differs. ca-gate.json: "reuse": { "registry": "AI_LEDGER.md", "synonyms": [[...]] }.
// shortcut: names are compared by meaning-groups of words, so two names for one concept with unrelated words
// (`formatINR`, `toIndianCurrency`) pass; the Step 1.3 intent pass and the reviewer catch those.
import { existsSync } from 'node:fs';
import { baseText, fileDiff, readText } from '../lib.mjs';

export const name = 'reuse';

// Words that mean the same thing in a function name; the first word of each group stands for the group.
const SYNONYMS = [
  ['money', 'inr', 'rupee', 'rupees', 'currency', 'amount', 'amt', 'paise'],
  ['update', 'merge', 'patch', 'change', 'edit', 'modify', 'apply'],
  ['get', 'fetch', 'find', 'lookup', 'load', 'read', 'select', 'query'],
  ['save', 'write', 'store', 'persist', 'put'],
  ['create', 'add', 'insert', 'new', 'make', 'build'],
  ['remove', 'delete', 'drop', 'erase'],
  ['format', 'display', 'render', 'show', 'print', 'label'],
  ['parse', 'decode', 'extract'],
  ['calc', 'calculate', 'compute', 'calculation'],
  ['check', 'validate', 'verify', 'is', 'ensure', 'assert'],
  ['date', 'day', 'dt'],
  ['fy', 'financialyear'],
  ['list', 'all', 'many', 'items'],
];
const FILLER = new Set(['to', 'from', 'of', 'for', 'by', 'with', 'the', 'a', 'an', 'and', 'or', 'on', 'in', 'at', 'as', 'do', 'use', 'run', 'handle', 'helper', 'util', 'utils', 'fn']);
const EXPORT = /^\s*export\s+(?:default\s+)?(?:async\s+)?(?:function\*?|const|let|var|class)\s+([A-Za-z_$][\w$]*)/;
const PY_DEF = /^(?:async\s+)?(?:def|class)\s+([A-Za-z][\w]*)/;

function exportsIn(lines, path) {
  const re = path.endsWith('.py') ? PY_DEF : EXPORT;
  return lines.map((line) => line.match(re)?.[1]).filter(Boolean);
}

export function meaning(name, groups = SYNONYMS) {
  const head = new Map(groups.flatMap((group) => group.map((word) => [word, group[0]])));
  const words = name.replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/([A-Z]+)([A-Z][a-z])/g, '$1 $2').toLowerCase().split(/[^a-z0-9]+/);
  return new Set(words.filter((w) => w && !FILLER.has(w)).map((w) => head.get(w) ?? w));
}

function alike(a, b) {
  if (!a.size || !b.size) return false;
  const shared = [...a].filter((w) => b.has(w)).length;
  return shared / new Set([...a, ...b]).size >= 0.6 && shared >= Math.min(2, a.size, b.size);
}

export function run({ config, change, files }) {
  const opts = config.reuse;
  if (!opts) return [];
  const registryPath = opts.registry ?? 'AI_LEDGER.md';
  const registry = existsSync(registryPath) ? readText(registryPath) : '';
  const groups = [...SYNONYMS, ...(opts.synonyms ?? [])];
  const production = (path) => config.isProduction(path) && /\.(m?[jt]sx?|py)$/.test(path) && existsSync(path);
  const fresh = [];
  for (const path of change.files.filter(production)) {
    const before = new Set(exportsIn(baseText(change, path).split(/\r?\n/), path));
    for (const id of exportsIn(fileDiff(change, path).added, path)) if (!before.has(id)) fresh.push({ id, path });
  }
  if (!fresh.length) return [];
  const freshIds = new Set(fresh.map((f) => f.id));
  const existing = [];
  for (const path of files.filter(production)) {
    for (const id of exportsIn(readText(path).split(/\r?\n/), path)) if (!freshIds.has(id)) existing.push({ id, path });
  }
  const failures = [];
  const lineOf = (id) => registry.split(/\r?\n/).find((line) => new RegExp(`\\b${id.replace(/\$/g, '\\$')}\\b`).test(line));
  for (const { id, path } of fresh) {
    const entry = lineOf(id);
    if (!entry) failures.push(`\`${id}\` (${path}) is new: add it to ${registryPath} with one line saying what it is for, so the next search finds it.`);
    const mine = meaning(id, groups);
    for (const old of existing) {
      if (!alike(mine, meaning(old.id, groups))) continue;
      if (entry && new RegExp(`differs from \`?${old.id}\\b`, 'i').test(entry)) continue;
      failures.push(`\`${id}\` (${path}) looks like the existing \`${old.id}\` (${old.path}): reuse or widen that one; if they really differ, end its ${registryPath} line with "differs from ${old.id}: <why>".`);
    }
  }
  return failures;
}
