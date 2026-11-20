// Shared helpers for the CA gate scripts: config, git, file lists, globs and diffs.
// Dependency-free on purpose: the scripts are copied into any repo that has Node, whatever its own stack.
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, readdirSync, statSync, writeFileSync } from 'node:fs';
import { join, relative, sep } from 'node:path';

export const STATE_DIR = '.ca';
export const CONFIG_FILE = 'ca-gate.json';

export const norm = (path) => path.split(sep).join('/');

export function git(args, options = {}) {
  return execFileSync('git', args, { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'], maxBuffer: 64 * 1024 * 1024, ...options }).trimEnd();
}

export function tryGit(args) {
  try { return git(args); } catch { return null; }
}

export function readJson(path, fallback = null) {
  return existsSync(path) ? JSON.parse(readFileSync(path, 'utf8')) : fallback;
}

export function writeState(name, value) {
  mkdirSync(STATE_DIR, { recursive: true });
  writeFileSync(join(STATE_DIR, name), JSON.stringify(value, null, 2));
}

export function readState(name, fallback = null) {
  return readJson(join(STATE_DIR, name), fallback);
}

// `**` crosses folders, `*` stays inside one, `?` is one character.
export function globToRegex(glob) {
  let out = '';
  for (let i = 0; i < glob.length; i++) {
    const c = glob[i];
    if (c === '*' && glob[i + 1] === '*') { out += glob[i + 2] === '/' ? '(?:.*/)?' : '.*'; i += glob[i + 2] === '/' ? 2 : 1; }
    else if (c === '*') out += '[^/]*';
    else if (c === '?') out += '[^/]';
    else out += c.replace(/[.+^${}()|[\]\\]/g, '\\$&');
  }
  return new RegExp(`^${out}$`);
}

export function matcher(globs = []) {
  const res = globs.map(globToRegex);
  return (path) => res.some((re) => re.test(path));
}

const DEFAULT_IGNORE = ['**/node_modules/**', '**/.git/**', '**/dist/**', '**/build/**', '**/coverage/**', '**/.next/**', '**/bin/**', '**/obj/**', `${STATE_DIR}/**`, 'scripts/ca/**']; // scripts/ca: the installed gate itself

export function loadConfig() {
  if (!existsSync(CONFIG_FILE)) {
    throw new Error(`No ${CONFIG_FILE} in ${process.cwd()}. Run the skill's scripts/install.mjs first (see references/gates.md).`);
  }
  const config = readJson(CONFIG_FILE);
  config.ignore = [...DEFAULT_IGNORE, ...(config.ignore ?? [])];
  config.isIgnored = matcher(config.ignore);
  config.isSource = matcher(config.source ?? ['src/**']);
  config.isTest = matcher(config.tests ?? ['**/*.test.*', '**/*.spec.*', '**/test_*.py', '**/*_test.*', '**/__tests__/**', 'tests/**', 'test/**']);
  config.isProduction = (path) => config.isSource(path) && !config.isTest(path) && !config.isIgnored(path);
  config.isDoc = matcher(config.docs ?? ['**/*.md']);
  return config;
}

// Every file git knows or would add (tracked plus untracked, minus ignored), as repo-relative paths.
export function repoFiles(config) {
  const listed = git(['ls-files', '--cached', '--others', '--exclude-standard']).split('\n').filter(Boolean);
  return listed.filter((path) => !config.isIgnored(path) && existsSync(path) && statSync(path).isFile());
}

export function hashFile(path) {
  try { return createHash('sha1').update(readFileSync(path)).digest('hex'); } catch { return null; }
}

export function readText(path) {
  try { return readFileSync(path, 'utf8'); } catch { return ''; }
}

// The slice being checked: what changed since the checkpoint (default), what is staged (`--staged`),
// or everything since the branch left `base` (`--range=<ref>`).
export function changeSet(mode = {}) {
  const checkpoint = readState('checkpoint.json');
  let base;
  let names;
  let status;
  if (mode.staged) {
    base = tryGit(['rev-parse', 'HEAD']) ?? '4b825dc642cb6eb9a060e54bf8d69288fbee4904';
    names = git(['diff', '--cached', '--no-renames', '--name-only']).split('\n').filter(Boolean);
    status = git(['diff', '--cached', '--no-renames', '--name-status']);
  } else {
    base = mode.range ?? checkpoint?.snapshot ?? tryGit(['rev-parse', 'HEAD']) ?? '4b825dc642cb6eb9a060e54bf8d69288fbee4904';
    const tracked = git(['diff', '--no-renames', '--name-only', base]).split('\n').filter(Boolean);
    // Range mode (the hand-over) checks tracked work only; handover.mjs refuses stray untracked files.
    const untracked = mode.range ? [] : git(['ls-files', '--others', '--exclude-standard']).split('\n').filter(Boolean);
    const earlier = mode.range ? [] : checkpoint?.untracked ?? [];
    const known = new Map(earlier.map((u) => [u.path, u.hash]));
    const changedUntracked = untracked.filter((path) => !known.has(path) || known.get(path) !== hashFile(path));
    const now = new Set(untracked);
    // An untracked file that was there at the checkpoint and is gone now was deleted (or moved) by this slice.
    const goneUntracked = earlier.map((u) => u.path).filter((path) => !now.has(path) && !existsSync(path));
    names = [...new Set([...tracked, ...changedUntracked, ...goneUntracked])];
    status = git(['diff', '--no-renames', '--name-status', base]);
    if (goneUntracked.length) status += `\n${goneUntracked.map((path) => `D\t${path}`).join('\n')}`;
  }
  const deleted = [];
  const renamed = [];
  for (const line of status.split('\n').filter(Boolean)) {
    const [code, a, b] = line.split('\t');
    if (code.startsWith('D')) deleted.push(a);
    if (code.startsWith('R')) renamed.push({ from: a, to: b });
  }
  return { base, staged: !!mode.staged, files: names.filter((path) => !mode.isIgnored?.(path)), deleted, renamed };
}

// Lines this change adds and removes in one file, read from git (a new untracked file adds every line).
export function fileDiff(change, path) {
  const tracked = tryGit(['cat-file', '-e', `${change.base}:${path}`]) !== null;
  if (!tracked) return { added: readText(path).split(/\r?\n/), removed: [] };
  const args = change.staged ? ['diff', '--cached', '--unified=0', '--', path] : ['diff', '--unified=0', change.base, '--', path];
  const out = tryGit(args) ?? '';
  const added = [];
  const removed = [];
  let inHunk = false; // `--- a/x` and `+++ b/x` headers come before the first @@; content lines may start with ++ or --
  for (const line of out.split('\n')) {
    if (line.startsWith('@@')) { inHunk = true; continue; }
    if (!inHunk) continue;
    if (line.startsWith('+')) added.push(line.slice(1));
    else if (line.startsWith('-')) removed.push(line.slice(1));
  }
  return { added, removed };
}

export function baseText(change, path) {
  return tryGit(['show', `${change.base}:${path}`]) ?? '';
}

export function rel(path) {
  return norm(relative(process.cwd(), path));
}
